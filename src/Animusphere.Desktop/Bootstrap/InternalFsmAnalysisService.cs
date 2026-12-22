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
using Animusphere.Desktop.Storage;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal sealed partial class InternalFsmAnalysisService(WindowsG3Backend backend, ProjectStorageOptions? storage = null) : IInternalFsmAnalysisService, IInternalFsmLoadingPreviewService, IInternalFsmSignatureRefinement
{
    private readonly WindowsG3Backend _backend = backend;
    private const string GeneralScope = "K2 Windows x64 internal verification, open or single-loop closed, S-S m=1, per-point certification; mesh convergence evaluated separately";
    private const string Scope = "K2-R3 Windows x64 internal verification, sharp lipped C, S-S m=1 centroidal loading";
#if ST170_PARAMETRIC_REVIEW
    private const string ClosedScope = "ST170 R40 parametric internal review, same-mesh results; convergence evaluated separately";
    private const string ClosedRequirement = "Requires standard ST170 R40, t within [2,6] mm, verified preset mesh, default precision and axial or positive Mx loading.";
    private static bool MatchesClosed(AnalysisInput input) =>
        input.AnalysisType == AnalysisType.SignatureCurve && input.Precision == new SolverPrecisionOptions() &&
        input.Loading.CentroidalLoading is { MomentZMzNmm: 0, MomentXMxNmm: >= 0 } &&
        (input.FixedAxialForceN is not double fixedForce || double.IsFinite(fixedForce)) &&
        St170ParametricMesh.Matches(input.Mesh, input.Material.Id, new G3BudgetV1().MaxOrder);
#else
    private static bool MatchesClosed(AnalysisInput input) => St170VerificationDomain.Matches(input);
    private const string ClosedRequirement = "Closed internal analysis requires the ST170 R40 preset at t=2/4/6 mm, one strip per flat (flat-top may have two), two chords per corner, normalized +Mx pure bending, default precision and verified half-wavelength samples.";
    private const string ClosedScope = "ST170 R40, one strip per flat or two on the top flat only, two per corner, sampled +Mx pure bending, internal same-mesh verification only";
#endif
    private readonly SemaphoreSlim _workerSlot = new(1, 1);

    public OperationResult<FsmLoadingPreview> PrepareLoading(SectionMesh mesh, FsmLoadingRequest request) =>
        K2LoadingPreparation.Prepare(mesh, request);

    public AnalysisAdmissionDecision EvaluateAdmission(AnalysisInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.AnalysisType == AnalysisType.GeneralBoundaryMember
            ? EvaluateMemberAdmission(input)
            : EvaluateAdmission(input, SignatureScanPlanner.MaximumHalfWavelengthMm);
    }

    private AnalysisAdmissionDecision EvaluateAdmission(AnalysisInput input, int maximumMm)
    {
        ArgumentNullException.ThrowIfNull(input);
        var m = input.Material;
        bool closed = input.Mesh.TopologyKind == SectionTopologyKind.ClosedSingleLoop;
        bool general = maximumMm == SignatureScanPlanner.MaximumHalfWavelengthMm;
        var generalDiagnostics = general ? GeneralSectionDomain.Check(input, new G3BudgetV1().MaxOrder) : [];
        general = general && generalDiagnostics.Count == 0;
        string? reason = null;
        if (input.SignatureSweep is not { } sweep || !SignatureScanPlanner.CheckInitialLengths(sweep.HalfWavelengthsMm, maximumMm))
            reason = $"Select 2 to 60 strictly increasing half-wavelengths from 40 to {maximumMm} mm.";
        else if (m.UnitSystem != UnitSystemId.CanonicalMillimeterNewtonMpa ||
            m.Model != MaterialModel.IsotropicLinearElastic || m.ExMpa != 210000 || m.EyMpa != 210000 ||
            m.NuX != 0.3 || m.NuY != 0.3 || Math.Abs(m.ShearModulusMpa - 210000 / 2.6) > 1e-10)
            reason = "The verified material requires E=210000 MPa, nu=0.30 and derived G.";
        else if (!input.Precision.IncludeClusterCompletion)
            reason = "Complete boundary clusters are required.";
        else if (!general && closed && !MatchesClosed(input))
        {
            long nominalOrder = 4L * input.Mesh.Nodes.Count;
            int maxOrder = new G3BudgetV1().MaxOrder;
            reason = nominalOrder > maxOrder && input.Mesh.Nodes.All(node => node.DofFlags == NodeDofFlags.AllFree)
                ? $"Closed mesh order {nominalOrder} exceeds the frozen G3-R limit {maxOrder}. Change the mesh explicitly."
                : ClosedRequirement;
        }
        else if (!general && !closed && !K2VerificationDomain.MatchesEditorMesh(input.Mesh, m.Id))
            reason = "Mesh is outside the K2-R2 sharp lipped C geometry, subdivision or mesh identity limits.";
        else if (!K2LoadingPreparation.IsNormalized(input.Mesh, input.Loading, input.FixedAxialForceN))
            reason = "Invalid centroidal load or normalization for the selected path.";
        else if (input.InputHash != EditorInputFingerprint.Compute(input.CaseId, input.CaseOrigin, m, input.Mesh,
            input.Loading, input.AnalysisType, sweep, null, input.Precision, input.Source, input.FixedAxialForceN))
            reason = "Frozen editor input identity mismatch.";

        if (reason is not null)
        {
            if (generalDiagnostics.Count > 0)
                return new(false, AnalysisInvocationOrigin.DirectServiceCall, "K2.NotSupported",
                    generalDiagnostics[0].Reason, generalDiagnostics);
            return Decision(input, "K2.NotSupported", reason);
        }
        var (code, detail) = _backend.CheckDeployment();
        return code is null
            ? new(true, AnalysisInvocationOrigin.DirectServiceCall, "K2.Ready", general ? GeneralScope : closed ? ClosedScope : Scope, [])
            : Decision(input, "K2.Blocked", $"{code}: {detail}");
    }

    private static AnalysisAdmissionDecision Decision(AnalysisInput input, string code, string reason) =>
        new(false, AnalysisInvocationOrigin.DirectServiceCall, code, reason,
            [Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.InputValidation, reason, input.CaseId)]);

    public Task<AnalysisExecutionResponse> RunSingleAnalysisAsync(AnalysisInput input,
        IProgress<AnalysisProgressReport>? progress = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => Run(input, progress, cancellationToken));

    public Task<AnalysisExecutionResponse> RefineAsync(AnalysisInput input, AnalysisResult previous, double selectedLengthMm,
        IProgress<AnalysisProgressReport>? progress, CancellationToken cancellationToken) =>
        Task.Run(() => Run(input, progress, cancellationToken, previous, selectedLengthMm));

    internal AnalysisExecutionResponse Run(AnalysisInput input, IProgress<AnalysisProgressReport>? progress,
        CancellationToken caller, AnalysisResult? previous = null, double? focus = null, TimeSpan? desktopDeadline = null,
        K2R32Qualification? qualification = null)
    {
        var log = new AnalysisFailureLog(input, storage ?? ProjectStorageOptions.CreateDefault());
        var response = input.AnalysisType == AnalysisType.GeneralBoundaryMember && previous is null && !focus.HasValue && qualification is null
            ? RunMember(input, progress, caller, desktopDeadline, log)
            : RunSweep(input, progress, caller, previous, focus, desktopDeadline, qualification, log);
        return log.Finish(response, caller);
    }

    private AnalysisExecutionResponse RunSweep(AnalysisInput input, IProgress<AnalysisProgressReport>? progress,
        CancellationToken caller, AnalysisResult? previous, double? focus, TimeSpan? desktopDeadline,
        K2R32Qualification? qualification, AnalysisFailureLog log)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(caller);
        var token = deadline.Token;
        var limits = new G3BudgetV1();
        bool closed = input.Mesh.TopologyKind == SectionTopologyKind.ClosedSingleLoop;
        bool openBending = !closed && input.Loading.CentroidalLoading is { } forces &&
            (forces.MomentXMxNmm != 0 || forces.MomentZMzNmm != 0);
        var assembly = closed ? AssemblyConstraintSpec.St170SingleTerm :
            openBending ? AssemblyConstraintSpec.OpenBendingSingleTerm : null;
        string scope = closed ? ClosedScope : Scope;
        bool octagon = GeneralSectionDomain.IsOctagonalPreset(input.Mesh);
        bool adaptive = (!closed || octagon) && (qualification is not null || input.SignatureSweep is { HalfWavelengthsMm.Count: > 0 } submitted &&
            (focus.HasValue || SignatureScanPlanner.IsExtended(submitted.HalfWavelengthsMm)));
        // A short open scan must honor the same desktop deadline as a long
        // or closed scan, including explicitly shorter verification budgets.
        int timeLimitMs = Math.Min(limits.BatchTimeoutMs, (int)SignatureScanPlanner.AdaptiveDeadline.TotalMilliseconds);
        if (desktopDeadline is { } shorter && shorter.TotalMilliseconds < timeLimitMs)
            timeLimitMs = (int)Math.Max(1, shorter.TotalMilliseconds);
        log.DeadlineMs = timeLimitMs;
        deadline.CancelAfter(timeLimitMs);
        int finished = 0;
        double? solving = null;
        bool acquired = false;
        bool opened = false;
        try
        {
            token.ThrowIfCancellationRequested();
            var admission = EvaluateAdmission(input, qualification is null ? SignatureScanPlanner.MaximumHalfWavelengthMm : K2R32ProductCases.MaximumHalfWavelengthMm);
            if (!admission.IsAllowed) return Response(ExecutionStatus.Failed, null, admission.Diagnostics);
            scope = admission.Reason;
            if (closed && !octagon && (focus.HasValue || previous is not null || qualification is not null))
                return Fail("K2.RefineUnavailable", "Closed-section internal verification uses fixed sampled half-wavelengths.");
            var initial = input.SignatureSweep!.HalfWavelengthsMm;
            if (previous is not null && (previous.Manifest.InputHash != input.InputHash ||
                previous.Manifest.MeshHash != input.Mesh.ContentHash || !SignatureScanPlanner.Matches(previous, initial) ||
                previous.Points.Count >= SignatureScanPlanner.MaximumPoints ||
                !previous.Points.Any(p => p.LengthMm == focus && p.Modes.Count > 0)))
                return Fail("K2.RefineUnavailable", "A current sampled point and remaining point budget are required.");

            _workerSlot.Wait(token);
            acquired = true;
            using var session = _backend.Open();
            opened = true;
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
            var points = new SortedDictionary<double, LengthAnalysisPointResult>();
            ReferenceStressResult? reference = null, fixedStress = null;
            var passes = previous?.SignatureScan?.Passes.ToList() ?? [new SignatureScanPass(initial)];
            int progressBudget = adaptive ? SignatureScanPlanner.MaximumPoints : initial.Count;
            foreach (var pass in passes)
            {
                if (SolveLengths(pass.HalfWavelengthsMm) is { } failure)
                    return failure;
            }

            var regions = adaptive ? SignatureScanPlanner.FindRegions(points.Values.ToArray(), focus) : [];
            if (focus.HasValue && regions.Length == 0)
                return Fail("K2.RefineUnavailable", "The current run contains no bracketed sampled valley.");
            for (int pass = 0; pass < SignatureScanPlanner.MaximumRefinementPasses; pass++)
            {
                var candidates = regions.Where(r => r.CanContinue).SelectMany(r => r.Candidates())
                    .Distinct().Where(a => !points.ContainsKey(a))
                    .Take(SignatureScanPlanner.MaximumPoints - points.Count).Order().ToArray();
                if (candidates.Length == 0)
                    break;
                if (SolveLengths(candidates) is { } failure)
                    return failure;
                passes.Add(new SignatureScanPass(candidates));
                foreach (var region in regions.Where(r => r.CanContinue &&
                    candidates.Any(a => a > r.Left && a < r.Right)))
                    region.Update(points, strict: qualification is not null);
            }

            SignatureScanTrace? trace = null;
            if (adaptive || octagon)
            {
                var newRegions = regions.Select(r => r.ToResult()).ToArray();
                var remaining = previous?.SignatureScan?.Regions.Where(old =>
                    !newRegions.Any(n => old.IsMinimum == n.IsMinimum && n.SampleMm >= old.LowerMm && n.SampleMm <= old.UpperMm)) ?? [];
                trace = new SignatureScanTrace(passes.AsReadOnly(),
                    newRegions.Concat(remaining).Take(SignatureScanPlanner.MaximumRegions).OrderBy(r => r.SampleMm).ToArray());
            }

            string version = typeof(GlobalMatrixAssembler).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
            string runId = trace is not null ? "g3r-sweep-" + Guid.NewGuid().ToString("N") : solver.LastEnvelope!.RunId;
            if (trace is not null)
                trace = trace with { LongWavelength = K2R32Tracking.Analyze(input.Mesh, points.Values.ToArray(), trace, runId, token) };
            var manifest = new RunManifest(input.SchemaVersion, input.InputHash!, input.Mesh.ContentHash!, version.Split('+')[0],
                version.Split('+').Last(), ContractMetadata.PinnedUpstreamCommit,
                closed ? GlobalMatrixAssembler.St170MethodVersion :
                    openBending ? GlobalMatrixAssembler.OpenBendingMethodVersion : GlobalMatrixAssembler.MethodVersion,
                input.Precision.ToleranceVersion, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
                solver.BackendName, solver.BackendVersion, 1, runId, qualification is null ? scope : K2R32ProductCases.Scope);
            var result = new AnalysisResult(input.CaseId, input.CaseOrigin, input.AnalysisType, ExecutionStatus.Completed,
                ConvergenceStatus.NotEvaluated, VerificationStatus.NotRun, VerificationStatus.NotRun, manifest, reference,
                Array.AsReadOnly(points.Values.ToArray()), []) { FixedStress = fixedStress, SignatureScan = trace };
            // A finished scan can contain only diagnostics. Keep the execution
            // receipt for storage while reporting numerical coverage separately.
            int certified = result.Points.Count(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes);
            string code = certified == points.Count ? "K2.Completed" : certified > 0 ? "K2.Partial" :
                result.Points.All(p => p.BucklingStatus == result.Points[0].BucklingStatus)
                    ? $"K2.{result.Points[0].BucklingStatus}" : "K2.NoCertifiedModes";
            string summary = $"{certified}/{points.Count} points with certified modes";
            progress?.Report(new(AnalysisStage.EigenSolve, 1, code, summary));
            token.ThrowIfCancellationRequested();
            return Response(ExecutionStatus.Completed, result, certified == points.Count ? [] :
                [Diagnostic.Create(code, DiagnosticSeverity.Warning, AnalysisStage.EigenSolve, summary, input.CaseId)]);

            AnalysisExecutionResponse? SolveLengths(IReadOnlyList<double> lengths)
            {
                foreach (double a in lengths)
                {
                    if (SolveLength(a) is { } failure)
                        return failure;
                }
                return null;
            }

            AnalysisExecutionResponse? SolveLength(double a)
            {
                token.ThrowIfCancellationRequested();
                solving = a;
                var sample = log.Begin(a);
                progress?.Report(new(AnalysisStage.Assembly, (double)points.Count / progressBudget, "K2.Assembly", $"a={a} mm"));
                var assembled = GlobalMatrixAssembler.Assemble(input.Mesh, input.Material, input.Loading,
                    LongitudinalExpansionSpec.ForHalfWavelength(a), assembly, cancellationToken: token);
                sample.Assembled(assembled.Value);
                token.ThrowIfCancellationRequested();
                if (assembled.Value is not { } system) return Response(assembled.Status, null, assembled.Diagnostics);
                reference ??= system.ReferenceStress;
                if (Math.Max(system.ReducedSystem.ReducedElasticSymmetry.RelativeFrobeniusAsymmetry,
                    system.ReducedSystem.ReducedGeometricSymmetry.RelativeFrobeniusAsymmetry) > input.Precision.SymmetryTolerance)
                    throw new InvalidDataException($"Original pencil exceeds requested symmetry tolerance at a={a} mm.");
                progress?.Report(new(AnalysisStage.EigenSolve, (points.Count + 0.5) / progressBudget, "K2.EigenSolve", $"a={a} mm"));
                AssembledSystemMatrices? preload = null;
                if (input.FixedAxialForceN is double n0)
                {
                    sample.Preload(null);
                    var fixedAssembly = GlobalMatrixAssembler.Assemble(input.Mesh, input.Material,
                        K2LoadingPreparation.Axial(n0), LongitudinalExpansionSpec.ForHalfWavelength(a), assembly, cancellationToken: token);
                    sample.Preload(fixedAssembly.Value);
                    token.ThrowIfCancellationRequested();
                    if (fixedAssembly.Value is null) return Response(fixedAssembly.Status, null, fixedAssembly.Diagnostics);
                    preload = fixedAssembly.Value;
                    fixedStress ??= preload.ReferenceStress;
                }
                var point = K2CertifiedPoint.Solve(system, a, input.Precision, solver, token, preload, sample);
                token.ThrowIfCancellationRequested();
                qualification?.Record(a, point.Value, solver.LastEnvelope?.Certification.WorkerPeakWorkingSetBytes,
                    solver.LastEnvelope?.Certification.WorkerPeakJobCommitBytes);
                if (point.Value is null)
                    return Response(point.Status, null, point.Diagnostics.Select(d => d with { Reason = $"a={a} mm: {d.Reason}" }).ToArray());
                points.Add(a, point.Value);
                log.Complete(point.Value);
                finished++;
                solving = null;
                return null;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Fail(caller.IsCancellationRequested ? "K2.Cancelled" : "K2.BatchTimeout",
                (caller.IsCancellationRequested ? "Cancelled by caller." : "The guarded scan deadline expired.") +
                $" Completed points={finished}. " + (solving is double a ? $"Interrupted at a={a:R} mm." : "No point in flight."),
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

        AnalysisExecutionResponse Response(ExecutionStatus status, AnalysisResult? result, IReadOnlyList<Diagnostic> diagnostics) =>
            ServiceResponse(status, result, diagnostics, opened, scope);
    }

    private static AnalysisExecutionResponse ServiceResponse(ExecutionStatus status, AnalysisResult? result,
        IReadOnlyList<Diagnostic> diagnostics, bool opened, string scope)
    {
        var capability = new AnalysisCapabilityReport("K2.G3R", "Isolated G3-R", G3OnlineCertifier.CertifierVersion,
                WindowsG3Backend.NativeSha256, RuntimeInformation.OSDescription, RuntimeInformation.RuntimeIdentifier,
                RuntimeInformation.ProcessArchitecture.ToString(), opened, false, false, false, opened ? "Internal" : "Unavailable",
                diagnostics.FirstOrDefault()?.Code ?? "", diagnostics.FirstOrDefault()?.Reason ?? "",
                result?.Points.All(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes) == true ? VerificationStatus.Passed : VerificationStatus.NotRun, "Per-point G3-R numerical certification",
            [scope], [nameof(IInternalFsmAnalysisService)], []);
        return new(status, result is null ? ResultSourceKind.None : ResultSourceKind.Autonomous, result, capability, diagnostics)
        {
            HasPointwiseOutcomes = result is not null
        };
    }
}
