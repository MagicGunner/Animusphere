using System.Reflection;
using System.Runtime.InteropServices;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Cufsm.Loading;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal sealed class InternalFsmAnalysisService(WindowsG3Backend backend) : IInternalFsmAnalysisService, IInternalFsmLoadingPreviewService
{
    private const string Scope = "K2-R3 Windows x64 internal verification, sharp lipped C, S-S m=1 centroidal loading";
    private readonly SemaphoreSlim _workerSlot = new(1, 1);

    public OperationResult<FsmLoadingPreview> PrepareLoading(SectionMesh mesh, FsmLoadingRequest request) =>
        K2LoadingPreparation.Prepare(mesh, request);

    public AnalysisAdmissionDecision EvaluateAdmission(AnalysisInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var m = input.Material;
        string? reason = null;
        if (input.SignatureSweep is not { } sweep || !K2VerificationDomain.MatchesSweep(sweep.HalfWavelengthsMm))
            reason = "Select 2 to 16 strictly increasing half-wavelengths from 40 to 6000 mm.";
        else if (m.UnitSystem != UnitSystemId.CanonicalMillimeterNewtonMpa ||
            m.Model != MaterialModel.IsotropicLinearElastic || m.ExMpa != 210000 || m.EyMpa != 210000 ||
            m.NuX != 0.3 || m.NuY != 0.3 || Math.Abs(m.ShearModulusMpa - 210000 / 2.6) > 1e-10)
            reason = "The verified material requires E=210000 MPa, nu=0.30 and derived G.";
        else if (!input.Precision.IncludeClusterCompletion)
            reason = "Complete boundary clusters are required.";
        else if (!K2VerificationDomain.MatchesEditorMesh(input.Mesh, m.Id))
            reason = "Mesh is outside the K2-R2 sharp lipped C geometry, subdivision or mesh identity limits.";
        else if (!K2LoadingPreparation.IsNormalized(input.Mesh, input.Loading, input.FixedAxialForceN))
            reason = "Invalid centroidal load or normalization for the selected path.";
        else if (input.InputHash != EditorInputFingerprint.Compute(input.CaseId, input.CaseOrigin, m, input.Mesh,
            input.Loading, input.AnalysisType, sweep, null, input.Precision, input.Source, input.FixedAxialForceN))
            reason = "Frozen editor input identity mismatch.";

        if (reason is not null) return Decision(input, "K2.NotSupported", reason);
        var (code, detail) = backend.CheckDeployment();
        return code is null
            ? new(true, AnalysisInvocationOrigin.DirectServiceCall, "K2.Ready", Scope, [])
            : Decision(input, "K2.Blocked", $"{code}: {detail}");
    }

    private static AnalysisAdmissionDecision Decision(AnalysisInput input, string code, string reason) =>
        new(false, AnalysisInvocationOrigin.DirectServiceCall, code, reason,
            [Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.InputValidation, reason, input.CaseId)]);

    public Task<AnalysisExecutionResponse> RunSingleAnalysisAsync(AnalysisInput input,
        IProgress<AnalysisProgressReport>? progress = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => Run(input, progress, cancellationToken));

    private AnalysisExecutionResponse Run(AnalysisInput input, IProgress<AnalysisProgressReport>? progress, CancellationToken caller)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(caller);
        var token = deadline.Token;
        var limits = new G3BudgetV1();
        deadline.CancelAfter(limits.BatchTimeoutMs);
        bool acquired = false;
        bool opened = false;
        try
        {
            token.ThrowIfCancellationRequested();
            var admission = EvaluateAdmission(input);
            if (!admission.IsAllowed) return Response(ExecutionStatus.Failed, null, admission.Diagnostics);
            _workerSlot.Wait(token);
            acquired = true;
            using var session = backend.Open();
            opened = true;
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
            var points = new List<LengthAnalysisPointResult>();
            ReferenceStressResult? reference = null, fixedStress = null;
            var lengths = input.SignatureSweep!.HalfWavelengthsMm;
            for (int i = 0; i < lengths.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                double a = lengths[i];
                progress?.Report(new(AnalysisStage.Assembly, (double)i / lengths.Count, "K2.Assembly", $"a={a} mm"));
                var assembled = GlobalMatrixAssembler.Assemble(input.Mesh, input.Material, input.Loading,
                    LongitudinalExpansionSpec.ForHalfWavelength(a), cancellationToken: token);
                token.ThrowIfCancellationRequested();
                if (assembled.Value is not { } system) return Response(assembled.Status, null, assembled.Diagnostics);
                reference ??= system.ReferenceStress;
                if (Math.Max(system.ReducedSystem.ReducedElasticSymmetry.RelativeFrobeniusAsymmetry,
                    system.ReducedSystem.ReducedGeometricSymmetry.RelativeFrobeniusAsymmetry) > input.Precision.SymmetryTolerance)
                    throw new InvalidDataException($"Original pencil exceeds requested symmetry tolerance at a={a} mm.");
                progress?.Report(new(AnalysisStage.EigenSolve, (i + 0.5) / lengths.Count, "K2.EigenSolve", $"a={a} mm"));
                AssembledSystemMatrices? preload = null;
                if (input.FixedAxialForceN is double n0)
                {
                    var fixedAssembly = GlobalMatrixAssembler.Assemble(input.Mesh, input.Material,
                        K2LoadingPreparation.Axial(n0), LongitudinalExpansionSpec.ForHalfWavelength(a), cancellationToken: token);
                    if (fixedAssembly.Value is null) return Response(fixedAssembly.Status, null, fixedAssembly.Diagnostics);
                    preload = fixedAssembly.Value;
                    fixedStress ??= preload.ReferenceStress;
                }
                var point = K2CertifiedPoint.Solve(system, a, input.Precision, solver, token, preload);
                token.ThrowIfCancellationRequested();
                if (point.Value is null)
                    return Response(point.Status, null, point.Diagnostics.Select(d => d with { Reason = $"a={a} mm: {d.Reason}" }).ToArray());
                points.Add(point.Value);
            }
            string version = typeof(GlobalMatrixAssembler).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
            var manifest = new RunManifest(input.SchemaVersion, input.InputHash!, input.Mesh.ContentHash!, version.Split('+')[0],
                version.Split('+').Last(), ContractMetadata.PinnedUpstreamCommit, GlobalMatrixAssembler.MethodVersion,
                input.Precision.ToleranceVersion, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
                solver.BackendName, solver.BackendVersion, 1, solver.LastEnvelope!.RunId, Scope);
            var result = new AnalysisResult(input.CaseId, input.CaseOrigin, input.AnalysisType, ExecutionStatus.Completed,
                ConvergenceStatus.NotEvaluated, VerificationStatus.NotRun, VerificationStatus.NotRun, manifest, reference,
                points.AsReadOnly(), []) { FixedStress = fixedStress };
            progress?.Report(new(AnalysisStage.EigenSolve, 1, "K2.Completed", $"{points.Count} sweep points"));
            token.ThrowIfCancellationRequested();
            return Response(ExecutionStatus.Completed, result, []);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Fail(caller.IsCancellationRequested ? "K2.Cancelled" : "K2.BatchTimeout",
                caller.IsCancellationRequested ? "Cancelled by caller." : "Frozen batch deadline expired.",
                caller.IsCancellationRequested ? ExecutionStatus.Cancelled : ExecutionStatus.Failed);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return Fail(!opened ? "K2.Blocked" : "K2.Failed", e is G3DeploymentException d ? $"{d.Code}: {d.Message}" : e.Message);
        }
        finally
        {
            if (acquired) _workerSlot.Release();
        }

        AnalysisExecutionResponse Fail(string code, string reason, ExecutionStatus status = ExecutionStatus.Failed) =>
            Response(status, null, [Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.EigenSolve, reason, input.CaseId)]);

        AnalysisExecutionResponse Response(ExecutionStatus status, AnalysisResult? result, IReadOnlyList<Diagnostic> diagnostics)
        {
            var capability = new AnalysisCapabilityReport("K2.G3R", "Isolated G3-R", G3OnlineCertifier.CertifierVersion,
                WindowsG3Backend.NativeSha256, RuntimeInformation.OSDescription, RuntimeInformation.RuntimeIdentifier,
                RuntimeInformation.ProcessArchitecture.ToString(), opened, false, false, false, opened ? "Internal" : "Unavailable",
                diagnostics.FirstOrDefault()?.Code ?? "", diagnostics.FirstOrDefault()?.Reason ?? "",
                result?.Points.All(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes) == true ? VerificationStatus.Passed : VerificationStatus.NotRun, "Per-point frozen G3-R numerical certification",
                [Scope], [nameof(IInternalFsmAnalysisService)], []);
            return new(status, result is null ? ResultSourceKind.None : ResultSourceKind.Autonomous, result, capability, diagnostics)
            {
                HasPointwiseOutcomes = result is not null
            };
        }
    }
}
