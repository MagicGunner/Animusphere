using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2CertifiedPoint
{
    internal static OperationResult<LengthAnalysisPointResult> Solve(AssembledSystemMatrices system,
        double length, SolverPrecisionOptions precision, G3GeneralizedEigenSolverAdapter solver, CancellationToken token)
    {
        var reduced = system.ReducedSystem;
        var k = reduced.ReducedElasticStiffness;
        var g = reduced.ReducedGeometricStiffness;
        if (k.StorageOrder != g.StorageOrder)
            throw new InvalidDataException("Matrix storage orders differ.");
        var problem = new GeneralizedEigenProblem(k.RowCount, k.Values, g.Values, k.StorageOrder, precision);
        var solved = solver.Solve(problem, token);
        var envelope = solver.LastEnvelope ?? throw new InvalidDataException("Missing G3 certification.");
        var cert = envelope.Certification;
        if (solved.ExecutionStatus == ExecutionStatus.Cancelled)
            return OperationResult<LengthAnalysisPointResult>.Cancelled(solved.Diagnostics);
        if (solved.ExecutionStatus != ExecutionStatus.Completed)
            return OperationResult<LengthAnalysisPointResult>.Failed(solved.Diagnostics);

        int count = cert.PublishedCount, n = problem.Dimension;
        if (cert.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || cert.MissingCount != 0 ||
            count < precision.RequestedModeCount || count > n ||
            cert.PublishedLambdas is not { } roots || roots.Length != count ||
            cert.PublishedVectorsColMajor is not { } right || right.Length != n * count ||
            cert.PublishedLeftVectorsColMajor is not { } left || left.Length != n * count ||
            cert.PublishedClusters is null)
            throw new InvalidDataException("Incomplete certified prefix or vector payload.");

        var clusterIds = new int[count];
        foreach (var cluster in cert.PublishedClusters)
        {
            if (cluster.Multiplicity != cluster.ModeIndices1Based.Length || cluster.NumericRank != cluster.Multiplicity)
                throw new InvalidDataException("Incomplete cluster or deficient basis.");
            foreach (int index in cluster.ModeIndices1Based)
            {
                if (index < 1 || index > count || clusterIds[index - 1] != 0)
                    throw new InvalidDataException("Invalid certified cluster membership.");
                clusterIds[index - 1] = checked(cluster.ClusterIndex + 1);
            }
        }
        if (clusterIds.Contains(0))
            throw new InvalidDataException("Unassigned certified root.");

        double[,] Original(ReadOnlyMemory<double> buffer) => problem.StorageOrder == MatrixStorageOrder.ColumnMajor
            ? DenseVerificationMath.FromColMajor(buffer.Span, n, n)
            : DenseVerificationMath.FromRowMajor(buffer.Span, n, n);
        var originalK = Original(k.Values);
        var originalG = Original(g.Values);
        var rr = DenseVerificationMath.HomogeneousResiduals(originalK, originalG, roots,
            DenseVerificationMath.FromColMajor(right, n, count));
        var lr = DenseVerificationMath.HomogeneousResiduals(DenseVerificationMath.Transpose(originalK),
            DenseVerificationMath.Transpose(originalG), roots, DenseVerificationMath.FromColMajor(left, n, count));
        var diagnostics = system.Diagnostics.Concat(solved.Diagnostics).ToList();
        diagnostics.Add(Diagnostic.Create("K2.MatrixIdentity", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
            $"K={envelope.Provenance.KSha256ColMajor} Kg={envelope.Provenance.KgSha256ColMajor} run={envelope.RunId}"));
        var modes = new List<BucklingMode>(count);
        var classification = ModeClassificationResult.CreateUnclassified("K2-R1 ordinary FSM, classification not evaluated.");
        double tolerance = Math.Min(precision.NormalizedResidualTolerance, DenseVerificationMath.ResidualTolerance);
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            double residual = Math.Max(rr[i], lr[i]);
            if (!double.IsFinite(residual) || residual > tolerance || !(roots[i] > precision.PositiveEigenvalueFloor))
                throw new InvalidDataException($"Root {i + 1} failed original-coordinate residual or positive-floor check.");
            string entity = (i + 1).ToString(CultureInfo.InvariantCulture);
            diagnostics.Add(Diagnostic.Create("K2.RightResidual", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                "Original reduced pencil right residual", entityId: entity, numericValue: rr[i]));
            diagnostics.Add(Diagnostic.Create("K2.LeftResidual", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                "Original transposed reduced pencil left residual", entityId: entity, numericValue: lr[i]));
            var full = reduced.ReductionMap.ExpandReducedVector(right.AsSpan(i * n, n));
            modes.Add(new BucklingMode(i + 1, roots[i], roots[i] * system.ReferenceStress!.ReferenceAxialForceN,
                0, 0, full, system.DofMap, ModeNormalizationRule.L2UnitNorm, 1, residual, clusterIds[i], classification));
        }
        return OperationResult<LengthAnalysisPointResult>.Succeeded(new(LengthParameterKind.HalfWavelength, length,
            EndConditionKind.SimplySupported, Array.AsReadOnly(new[] { 1 }), modes.AsReadOnly(), precision.RequestedModeCount,
            cert.PositiveCount, cert.MissingCount, diagnostics.AsReadOnly()));
    }
}
