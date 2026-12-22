using System.Globalization;
using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using MathNet.Numerics.LinearAlgebra.Double;

namespace Animusphere.Cufsm.Classification;

/// <summary>Assisted decomposition of an existing certified S-S, m=1 displacement subspace.</summary>
public sealed class CfsmAutonomousDecompositionService : ICfsmDecompositionService
{
    private static readonly CfsmProjectionDefinition Definition = CfsmProjection.Definition with
    {
        MethodVersion = "K2-CFSM-Basis-v1",
        ToleranceVersion = "K2-CFSM-Basis-v1"
    };

    public ValueTask<CfsmDecompositionResult> DecomposeAsync(CfsmDecompositionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Evaluate(request, cancellationToken));
    }

    private static CfsmDecompositionResult Evaluate(CfsmDecompositionRequest request, CancellationToken token)
    {
        var (input, result, index, number) = request;
        CfsmDecompositionResult Reject(string code, string reason, bool unsupported = false) =>
            new(unsupported ? CfsmDecompositionStatus.NotSupported : CfsmDecompositionStatus.Unclassified,
                index, [], null, [], null, [new("CfsmBasis." + code, DiagnosticSeverity.Warning,
                    AnalysisStage.ModeClassification, reason, input.CaseId)]);

        // Diagnose unsupported topology before the 31-node work guard. A larger rounded
        // mesh is outside the basis domain regardless of how finely it was discretized.
        if (input.Mesh.CornerStripIds.Count != 0)
            return Reject("Rounded", "The cFSM basis has not been verified for rounded corners.", true);
        if (input.Mesh.TopologyKind != SectionTopologyKind.Open)
            return Reject("Topology", "Only open lipped C sections have a verified cFSM basis.", true);
        if (input.AnalysisType != AnalysisType.SignatureCurve || input.SignatureSweep is not { } sweep)
            return Reject("Member", "The cFSM basis requires a half-wavelength scan with S-S and m=1.", true);
        if (input.Mesh.Nodes.Count > 31)
            return Reject("Mesh", "The verified cFSM mesh allows at most 31 nodes (124 DOFs).", true);
        if (result.Points.Count > 108)
            return Reject("Budget", "The selection exceeds the cFSM scan budget of 108 points.");

        var material = input.Material;
        if (material.UnitSystem != UnitSystemId.CanonicalMillimeterNewtonMpa ||
            material.Model != MaterialModel.IsotropicLinearElastic || material.ExMpa != 210000 || material.EyMpa != 210000 ||
            material.NuX != 0.3 || material.NuY != 0.3 || Math.Abs(material.ShearModulusMpa - 210000 / 2.6) > 1e-10)
            return Reject("Material", "The cFSM basis requires the default isotropic steel.", true);
        if (!K2VerificationDomain.MatchesEditorMesh(input.Mesh, material.Id))
            return Reject("Mesh", "Requires the verified sharp equal-flange lipped C preset with 3–6 strips per plate.", true);
        if (input.FixedAxialForceN.HasValue || result.FixedStress != null ||
            input.Loading.CentroidalLoading is not { MomentZMzNmm: 0 } load ||
            !(load.AxialForceN > 0 && load.MomentXMxNmm == 0 || load.AxialForceN == 0 && load.MomentXMxNmm > 0) ||
            !K2LoadingPreparation.IsNormalized(input.Mesh, input.Loading, null))
            return Reject("Load", "Only normalized compression or positive Mx bending without preload is supported.", true);

        var manifest = result.Manifest;
        // Replay the exact assembly recorded by the producing run. The older method
        // remains valid for saved V1.0 results, while the paired method is limited to bending.
        bool pairedBending = load.MomentXMxNmm > 0 &&
            manifest.MethodVersion == GlobalMatrixAssembler.OpenBendingMethodVersion;
        if (result.ExecutionStatus != ExecutionStatus.Completed || result.CaseId != input.CaseId ||
            result.CaseOrigin != input.CaseOrigin || result.AnalysisType != input.AnalysisType ||
            input.InputHash is not { Length: 64 } || input.InputHash != manifest.InputHash ||
            input.Mesh.ContentHash != manifest.MeshHash || input.SchemaVersion != manifest.SchemaVersion ||
            manifest.ToleranceVersion != input.Precision.ToleranceVersion || !input.Precision.IncludeClusterCompletion ||
            manifest.PinnedUpstreamCommit != ContractMetadata.PinnedUpstreamCommit ||
            (!pairedBending && manifest.MethodVersion != GlobalMatrixAssembler.MethodVersion) ||
            manifest.SolverBackendName != "Animusphere.G3.IsolatedNativePrototype" || manifest.SolverBackendVersion != "0.2.0-g3r-abi-v1" ||
            string.IsNullOrWhiteSpace(manifest.EvidenceId) || result.ReferenceStress is not { } stored ||
            stored.LoadingId != input.Loading.Id || stored.MeshContentHash != manifest.MeshHash)
            return Reject("Identity", "Certified run, input, mesh, loading or solver identity mismatch.");
        if ((uint)index >= (uint)result.Points.Count || number < 1)
            return Reject("Selection", "Original length index or mode number is unavailable.");

        var lengths = sweep.HalfWavelengthsMm.AsEnumerable();
        if (result.SignatureScan is { } trace)
        {
            if (trace.Passes.Count is < 1 or > 108 || trace.Passes.Sum(p => (long)p.HalfWavelengthsMm.Count) > 108 ||
                !trace.Passes[0].HalfWavelengthsMm.SequenceEqual(sweep.HalfWavelengthsMm))
                return Reject("Trace", "Refinement history does not match the original scan or its budget.");
            lengths = trace.Passes.SelectMany(p => p.HalfWavelengthsMm).Order();
        }
        if (!result.Points.Select(p => p.LengthMm).SequenceEqual(lengths) ||
            result.Points.Select(p => p.LengthMm).Distinct().Count() != result.Points.Count)
            return Reject("Selection", "Original point order does not match the submitted sweep and refinement history.");

        if (!CfsmCertifiedSelection.HasRunIdentity(result))
            return Reject("RunIdentity", "The stored sweep or final worker receipt does not belong to the manifest run.");

        var point = result.Points[index];
        if (point.LengthMm is < 40 or > 10000)
            return Reject("Wavelength", "Supported half-wavelength interval is 40 to 10000 mm.", true);
        if (point.BucklingStatus != FsmBucklingPointStatus.CertifiedModes ||
            point.LengthKind != LengthParameterKind.HalfWavelength || point.EndCondition != EndConditionKind.SimplySupported ||
            !point.LongitudinalTerms.SequenceEqual([1]))
            return Reject("Point", "Requires a certified ordinary S-S m=1 half-wavelength point.");
        if (point.Modes.Count > 4 * input.Mesh.Nodes.Count ||
            !CfsmCertifiedSelection.HasCompletePrefix(point, input.Precision) || number > point.Modes.Count)
            return Reject("Cluster", "Certified prefix, per-mode witnesses or complete original cluster membership is missing.");

        var assembly = GlobalMatrixAssembler.Assemble(input.Mesh, material, input.Loading,
            LongitudinalExpansionSpec.ForHalfWavelength(point.LengthMm),
            pairedBending ? AssemblyConstraintSpec.OpenBendingSingleTerm : AssemblyConstraintSpec.V1Default,
            cancellationToken: token);
        token.ThrowIfCancellationRequested();
        if (assembly.Value is not { ReferenceStress: { } stress } system ||
            !stored.NodalStresses.SequenceEqual(stress.NodalStresses) ||
            stored.ReferenceAxialForceN != stress.ReferenceAxialForceN ||
            stored.ReferenceMomentXMxNmm != stress.ReferenceMomentXMxNmm ||
            stored.ReferenceMomentZMzNmm != stress.ReferenceMomentZMzNmm)
            return Reject("Assembly", "The actual model could not reproduce the stored reference stress field.");
        if (!CfsmCertifiedSelection.HasMatrixIdentity(point, system))
            return Reject("MatrixIdentity", "Reassembled elastic and geometric matrices do not match the original certification.");

        int id = point.Modes[number - 1].ClusterId;
        var modes = point.Modes.Where(m => m.ClusterId == id).ToArray();
        try
        {
            var raw = DenseMatrix.OfColumnArrays(modes.Select(m => m.RawEigenvector.ToArray()).ToArray());
            double backwardError = CfsmCertifiedSelection.CheckEigenpairs(system, modes, input.Precision, token);
            var basis = AutonomousCfsmBasis.Build(input.Mesh, material, point.LengthMm, token);
            token.ThrowIfCancellationRequested();
            var (groups, residual) = CfsmProjection.Decompose(basis.Basis, basis.Ranks, raw);
            token.ThrowIfCancellationRequested();
            string evidence = FormattableString.Invariant(
                $"a={point.LengthMm:R} mm; run={manifest.EvidenceId}; original cluster={id}; original pencil residual={backwardError:R}; {basis.Audit}");
            return new(CfsmDecompositionStatus.Available, index, modes.Select(m => m.ModeIndex).ToArray(),
                id, groups, new(Definition, residual, null, evidence), []);
        }
        catch (Exception e) when (e is InvalidDataException or ArithmeticException or MathNet.Numerics.NonConvergenceException)
        {
            return Reject("Indeterminate", e.Message);
        }
    }
}
