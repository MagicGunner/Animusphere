using System.Reflection;
using System.Runtime.InteropServices;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;
using Animusphere.Desktop.Storage;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal sealed partial class InternalFsmAnalysisService
{
    private const string MemberScope = "Windows x64 internal physical-member verification, sampled lipped C and ST170 configurations, k=3 with complete clusters";

    private AnalysisAdmissionDecision EvaluateMemberAdmission(AnalysisInput input)
    {
        AnalysisAdmissionDecision Reject(string reason) => Decision(input, "K2.NotSupported", reason);
        if (input.AnalysisType != AnalysisType.GeneralBoundaryMember || input.MemberAnalysis is not { } member ||
            input.SignatureSweep is not null)
            return Reject("Select one physical member length and its end conditions.");
        long order;
        try
        {
            order = checked(4L * input.Mesh.Nodes.Count * member.LongitudinalTerms.Count);
        }
        catch (OverflowException)
        {
            return Reject("Member full order exceeds the 240 DOF limit.");
        }
        if (order > PhysicalMemberAnalysis.MaximumOrder)
            return Reject($"Member full order {order} exceeds the verified maximum {PhysicalMemberAnalysis.MaximumOrder}.");
        if (input.Precision != new SolverPrecisionOptions(requestedModeCount: 3))
            return Reject("Use three requested modes, complete clusters and default numerical tolerances for physical-member verification.");
        var material = input.Material;
        if (material.UnitSystem != UnitSystemId.CanonicalMillimeterNewtonMpa ||
            material.Model != MaterialModel.IsotropicLinearElastic || material.ExMpa != 210000 || material.EyMpa != 210000 ||
            material.NuX != 0.3 || material.NuY != 0.3 || Math.Abs(material.ShearModulusMpa - 210000 / 2.6) > 1e-10)
            return Reject("Physical-member verification requires E=210000 MPa, nu=0.30 and derived G.");

        int divisions = MemberDivisions(input.Mesh, material.Id);
        if (divisions == 0)
            return Reject("Use the verified 121 x 81 x 15.5 x 1 mm lipped C or 170 x 170 x 4 mm R40 tube with uniform flat subdivisions.");
        if (!MatchesMemberCase(input, member, divisions))
            return Reject("This combination of mesh, length, end condition, longitudinal terms and loads is outside the sampled physical-member cases.");
        if (input.InputHash != EditorInputFingerprint.Compute(input.CaseId, input.CaseOrigin, material, input.Mesh,
            input.Loading, input.AnalysisType, null, member, input.Precision, input.Source, input.FixedAxialForceN))
            return Reject("Frozen physical-member input identity mismatch.");
        var (code, detail) = _backend.CheckDeployment();
        return code is null
            ? new(true, AnalysisInvocationOrigin.DirectServiceCall, "K2.Ready", MemberScope, [])
            : Decision(input, "K2.Blocked", $"{code}: {detail}");
    }

    // Rebuild the measured preset so a copied hash or modified coordinates cannot pass admission.
    private static int MemberDivisions(SectionMesh mesh, string materialId)
    {
        if (mesh.SourceKind != SectionGeometrySourceKind.PresetTemplate) return 0;
        bool open = mesh.TopologyKind == SectionTopologyKind.Open;
        int divisions = open ? mesh.Strips.Count / 5 : (mesh.Strips.Count - 8) / 4;
        PresetSectionParameters preset;
        if (open && divisions is >= 2 and <= 4)
            preset = new LippedChannelSectionParameters(121, 81, 15.5, 1, materialId, straightSubdivisions: divisions);
        else if (mesh.TopologyKind == SectionTopologyKind.ClosedSingleLoop && divisions is >= 1 and <= 3)
            preset = RoundedCornerSquareTubeParameters.CreateStandardSt170(40, materialId, divisions, 2);
        else
            return 0;
        var expected = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(mesh.SectionId, "Member", preset)).Value;
        return expected is not null && mesh.TemplateVersion == expected.TemplateVersion &&
            mesh.ContentHash == expected.ContentHash && mesh.Nodes.SequenceEqual(expected.Nodes) &&
            mesh.Strips.SequenceEqual(expected.Strips) ? divisions : 0;
    }

    // cases.csv and supplement.csv in docs/tasks/K/Boundary-Core are discrete measurements.
    private static bool MatchesMemberCase(AnalysisInput input, MemberAnalysisSpecification member, int divisions)
    {
        if (member.EndCondition is not (EndConditionKind.SimplySupported or EndConditionKind.ClampedClamped or EndConditionKind.SimplySupportedClamped) ||
            input.Loading.CentroidalLoading is not { } load ||
            !K2LoadingPreparation.IsNormalized(input.Mesh, input.Loading, input.FixedAxialForceN))
            return false;
        double length = member.MemberLengthMm;
        var terms = member.LongitudinalTerms;
        bool open = input.Mesh.TopologyKind == SectionTopologyKind.Open;
        bool pureCompression = input.FixedAxialForceN is null && load.AxialForceN > 0 &&
            load.MomentXMxNmm == 0 && load.MomentZMzNmm == 0;
        if (divisions == 3 && pureCompression)
        {
            if (length == 1800) return terms is [1, 2, 3];
            return length == 600 && (terms is [1] or [1, 2] or [1, 2, 3] ||
                open && member.EndCondition == EndConditionKind.ClampedClamped && terms is [1, 3]);
        }
        if (divisions == 1)
            return !open && pureCompression && member.EndCondition == EndConditionKind.SimplySupportedClamped &&
                length == 600 && terms is [1, 2, 3, 4, 5];
        if (divisions == 4)
            return open && length == 1200 && terms is [1, 2] && input.FixedAxialForceN == 1000 &&
                load is { AxialForceN: 0, MomentXMxNmm: 0, MomentZMzNmm: > 0 };
        if (divisions != 2 || length != 600 || terms is not [1, 2, 3]) return false;
        if (pureCompression) return true;
        if (load.MomentXMxNmm <= 0 || load.MomentZMzNmm != 0) return false;
        return load.AxialForceN == 0 ? input.FixedAxialForceN is null or 1000 or 1e9
            : input.FixedAxialForceN is null && load.AxialForceN is 1000 or -1000 && load.MomentXMxNmm == 50000;
    }

    private AnalysisExecutionResponse RunMember(AnalysisInput input, IProgress<AnalysisProgressReport>? progress,
        CancellationToken caller, TimeSpan? desktopDeadline, AnalysisFailureLog log)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(caller);
        int timeoutMs = new G3BudgetV1().FullPairTimeoutMs;
        if (desktopDeadline is { } shorter)
            timeoutMs = (int)Math.Clamp(shorter.TotalMilliseconds, 1, timeoutMs);
        log.DeadlineMs = timeoutMs;
        deadline.CancelAfter(timeoutMs);
        var token = deadline.Token;
        bool acquired = false, opened = false;

        AnalysisExecutionResponse Fail(string code, string message, ExecutionStatus status = ExecutionStatus.Failed) =>
            ServiceResponse(status, null,
                [Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.EigenSolve, message, input.CaseId)],
                opened, MemberScope);
        try
        {
            token.ThrowIfCancellationRequested();
            var admission = EvaluateMemberAdmission(input);
            if (!admission.IsAllowed)
                return ServiceResponse(ExecutionStatus.Failed, null, admission.Diagnostics, opened, MemberScope);
            _workerSlot.Wait(token);
            acquired = true;
            using var session = _backend.Open();
            opened = true;
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
            var member = input.MemberAnalysis!;
            var sample = log.Begin(member.MemberLengthMm);
            ReferenceStressResult? reference = null, fixedStress = null;
            progress?.Report(new(AnalysisStage.Assembly, 0, "K2.Assembly", $"L={member.MemberLengthMm} mm"));
            var outcome = PhysicalMemberAnalysis.Solve(input.Mesh, input.Material, member, input.Loading, input.FixedAxialForceN,
                (variable, preload, cancellation) =>
                {
                    sample.Assembled(variable);
                    if (preload is not null) sample.Preload(preload);
                    cancellation.ThrowIfCancellationRequested();
                    reference = variable.ReferenceStress;
                    fixedStress = preload?.ReferenceStress;
                    var reduced = variable.ReducedSystem;
                    if (Math.Max(reduced.ReducedElasticSymmetry.RelativeFrobeniusAsymmetry,
                        reduced.ReducedGeometricSymmetry.RelativeFrobeniusAsymmetry) > input.Precision.SymmetryTolerance)
                        throw new InvalidDataException("Member pencil exceeds requested symmetry tolerance.");
                    progress?.Report(new(AnalysisStage.EigenSolve, 0.5, "K2.EigenSolve", $"L={member.MemberLengthMm} mm"));
                    return K2CertifiedPoint.Solve(variable, member.MemberLengthMm, input.Precision, solver, cancellation, preload, sample);
                }, token);
            token.ThrowIfCancellationRequested();
            if (outcome.Value is not { } point)
                return ServiceResponse(outcome.Status, null, outcome.Diagnostics, opened, MemberScope);

            log.Complete(point);
            string version = typeof(PhysicalMemberAnalysis).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
            var manifest = new RunManifest(input.SchemaVersion, input.InputHash!, input.Mesh.ContentHash!, version.Split('+')[0],
                version.Split('+').Last(), ContractMetadata.PinnedUpstreamCommit, GlobalMatrixAssembler.PhysicalMemberMethodVersion,
                input.Precision.ToleranceVersion, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString(),
                solver.BackendName, solver.BackendVersion, 1, solver.LastEnvelope!.RunId, MemberScope);
            var result = new AnalysisResult(input.CaseId, input.CaseOrigin, input.AnalysisType, ExecutionStatus.Completed,
                ConvergenceStatus.NotEvaluated, VerificationStatus.NotRun, VerificationStatus.NotRun, manifest,
                reference, [point], []) { FixedStress = fixedStress };
            progress?.Report(new(AnalysisStage.EigenSolve, 1, "K2.Completed", $"L={member.MemberLengthMm} mm"));
            token.ThrowIfCancellationRequested();
            return ServiceResponse(ExecutionStatus.Completed, result, [], opened, MemberScope);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return caller.IsCancellationRequested
                ? Fail("K2.Cancelled", "Cancelled by caller.", ExecutionStatus.Cancelled)
                : Fail("K2.BatchTimeout", "The physical-member deadline expired.");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return Fail(opened ? "K2.Failed" : "K2.Blocked", e is G3DeploymentException d ? $"{d.Code}: {d.Message}" : e.Message);
        }
        finally
        {
            if (acquired) _workerSlot.Release();
        }
    }
}
