using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using MathNet.Numerics.LinearAlgebra.Double;

namespace Animusphere.Cufsm.Classification;

/// <summary>Signed R3.3 pilot. Supply the verified R33/reference directory at composition time.</summary>
public sealed class CfsmPilotDecompositionService : ICfsmDecompositionService
{
    private readonly CfsmPilotStation[] _stations = [];
    private readonly string? _packetFailure;

    public CfsmPilotDecompositionService(string referenceDirectory)
    {
        try
        {
            _stations = CfsmPilotStation.Load(referenceDirectory);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _packetFailure = error.Message;
        }
    }

    public ValueTask<CfsmDecompositionResult> DecomposeAsync(CfsmDecompositionRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult(Evaluate(request, cancellationToken));
    }

    private CfsmDecompositionResult Evaluate(CfsmDecompositionRequest request, CancellationToken token)
    {
        var (input, result, index, number) = request;
        CfsmDecompositionResult Reject(string code, string message, bool unsupported = false) =>
            new(unsupported ? CfsmDecompositionStatus.NotSupported : CfsmDecompositionStatus.Unclassified,
                index, [], null, [], null, [new("R33." + code, DiagnosticSeverity.Warning,
                    AnalysisStage.ModeClassification, message, input.CaseId)]);

        if (_packetFailure != null) return Reject("ReferencePacket", _packetFailure);
        var m = input.Material;
        if (!K2VerificationDomain.MatchesEditorMesh(input.Mesh, m.Id) || input.SignatureSweep is null || input.FixedAxialForceN.HasValue || result.FixedStress is not null ||
            m.Model != MaterialModel.IsotropicLinearElastic || m.ExMpa != 210000 || m.EyMpa != 210000 ||
            m.NuX != 0.3 || m.NuY != 0.3 || Math.Abs(m.ShearModulusMpa - 210000 / 2.6) > 1e-10 ||
            input.Loading.CentroidalLoading is not { } load || load.MomentZMzNmm != 0 ||
            !(load.AxialForceN > 0 && load.MomentXMxNmm == 0 || load.AxialForceN == 0 && load.MomentXMxNmm > 0))
            return Reject("Scope", "Requires the verified sharp lipped C, uniform compression or positive Mx and S-S m=1.", true);

        var manifest = result.Manifest;
        if (result.ExecutionStatus != ExecutionStatus.Completed || input.CaseId != result.CaseId ||
            input.CaseOrigin != result.CaseOrigin || input.AnalysisType != result.AnalysisType ||
            string.IsNullOrWhiteSpace(input.InputHash) || input.InputHash != manifest.InputHash ||
            string.IsNullOrWhiteSpace(input.Mesh.ContentHash) || input.Mesh.ContentHash != manifest.MeshHash ||
            manifest.SchemaVersion != input.SchemaVersion || manifest.ToleranceVersion != input.Precision.ToleranceVersion ||
            !input.Precision.IncludeClusterCompletion || manifest.PinnedUpstreamCommit != ContractMetadata.PinnedUpstreamCommit ||
            manifest.SolverBackendName != "Animusphere.G3.IsolatedNativePrototype" ||
            manifest.SolverBackendVersion != "0.2.0-g3r-abi-v1" || string.IsNullOrWhiteSpace(manifest.EvidenceId) ||
            result.ReferenceStress is not { } stored || stored.MeshContentHash != manifest.MeshHash ||
            stored.LoadingId != input.Loading.Id)
            return Reject("Identity", "Input, mesh, loading and certified run provenance must match.");

        if ((uint)index >= (uint)result.Points.Count || number < 1)
            return Reject("Selection", "Original length index or one-based mode number is unavailable.");
        var initial = input.SignatureSweep.HalfWavelengthsMm;
        var lengths = initial.AsEnumerable();
        if (result.SignatureScan is { } trace)
        {
            if (trace.Passes.Count == 0 || !trace.Passes[0].HalfWavelengthsMm.SequenceEqual(initial))
                return Reject("Point", "Initial scan does not match the submitted lengths.");
            lengths = trace.Passes.SelectMany(pass => pass.HalfWavelengthsMm).Distinct().Order();
        }
        if (!result.Points.Select(p => p.LengthMm).SequenceEqual(lengths))
            return Reject("Point", "Original length indices do not match the signed scan order.");
        var point = result.Points[index];
        if (point.BucklingStatus != FsmBucklingPointStatus.CertifiedModes ||
            point.LengthKind != LengthParameterKind.HalfWavelength || point.EndCondition != EndConditionKind.SimplySupported ||
            !point.LongitudinalTerms.SequenceEqual([1]))
            return Reject("Point", "The selected original point must be a uniquely sampled, certified S-S half-wavelength.");

        var rebuilt = ReferenceStressBuilder.BuildReferenceStress(input.Mesh, input.Loading, token);
        token.ThrowIfCancellationRequested();
        var station = _stations.SingleOrDefault(s => s.Length == point.LengthMm &&
            rebuilt.Value is not null && s.Matches(input.Mesh, rebuilt.Value) && s.Matches(input.Mesh, stored));
        if (station is null)
            return Reject("Reference", "No exact same-model, load and length reference is available.", true);

        // Three qualified modes. The next two reference roots guard the prefix boundary.
        if (number > 3)
            return Reject("ReferenceMode", "The selected mode is outside the trusted reference prefix.");
        int[] members = station.Cluster(number);
        var selected = point.Modes.Where(p => p.ModeIndex == number).ToArray();
        if (selected.Length != 1)
            return Reject("Selection", "Original mode identity is missing or ambiguous.");
        int id = selected[0].ClusterId;
        var modes = point.Modes.Where(p => p.ClusterId == id).OrderBy(p => p.ModeIndex).ToArray();
        if (members[^1] >= station.Roots.Length || !modes.Select(p => p.ModeIndex).SequenceEqual(members) ||
            point.Modes.Select(p => p.ModeIndex).Distinct().Count() != point.Modes.Count)
            return Reject("Cluster", "Original cluster membership differs from the complete independent root cluster.");

        var k = DenseMatrix.OfRowArrays(station.Elastic);
        var g = DenseMatrix.OfRowArrays(station.Geometric);
        var nodeIds = input.Mesh.Nodes.Select(n => n.Id).ToArray();
        foreach (var mode in modes)
        {
            token.ThrowIfCancellationRequested();
            if (!mode.DofMap.ExternalNodeIds.SequenceEqual(nodeIds) || !mode.DofMap.LongitudinalTerms.SequenceEqual([1]) ||
                mode.NormalizedResidual > 1e-8 || Math.Abs(mode.LoadFactorLambda / station.Roots[mode.ModeIndex - 1] - 1) > 1e-3)
                return Reject("Eigenpair", "Raw DOF map, residual or ordered eigenvalue differs from the trusted reference.");
            var v = DenseVector.OfArray(mode.RawEigenvector.ToArray());
            var u = v / v.AbsoluteMaximum();
            double lambda = mode.LoadFactorLambda;
            double backwardError = (k * u - lambda * (g * u)).L2Norm() /
                ((k.FrobeniusNorm() + lambda * g.FrobeniusNorm()) * u.L2Norm());
            if (!(backwardError <= 1e-8))
                return Reject("Residual", "Raw eigenvector fails the independent original-pencil residual.");
        }

        try
        {
            var raw = DenseMatrix.OfColumnArrays(modes.Select(p => p.RawEigenvector.ToArray()).ToArray());
            var reference = DenseMatrix.OfColumnArrays(members.Select(i => station.Vectors[i - 1]).ToArray());
            double angle = CfsmProjection.Angle(raw, reference);
            if (!(angle <= 1e-6))
                return Reject("Subspace", "The displacement subspace exceeds the signed principal-angle cutoff.");
            var (groups, residual) = CfsmProjection.Decompose(DenseMatrix.OfRowArrays(station.Basis), station.Ranks, raw);
            var expected = members.Length == 1 ? station.Percent[number - 1] : station.ClusterPercent;
            if (members.Length > 1 && !members.SequenceEqual(station.Members) ||
                groups.Where((group, i) => Math.Abs(group.ParticipationPercent - expected[i]) > 1).Any())
                return Reject("Metric", "Independent group participation differs under the declared basis and metric.");
            return new(CfsmDecompositionStatus.Available, index, members, id, groups,
                new(CfsmProjection.Definition, residual, angle,
                    $"Frozen CUFSM {station.Id}; ordered roots, complete rank, original pencil and same-metric contributions verified."), []);
        }
        catch (InvalidDataException e)
        {
            return Reject("Indeterminate", e.Message);
        }
    }
}
