using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Storage;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2CertifiedPoint
{
    internal static OperationResult<LengthAnalysisPointResult> Solve(AssembledSystemMatrices system,
        double length, SolverPrecisionOptions precision, G3GeneralizedEigenSolverAdapter solver, CancellationToken token,
        AssembledSystemMatrices? preload = null, AnalysisFailureLog.Point? sample = null)
    {
        var reduced = system.ReducedSystem;
        var k = reduced.ReducedElasticStiffness;
        var g = reduced.ReducedGeometricStiffness;
        if (k.StorageOrder != g.StorageOrder)
            throw new InvalidDataException("Matrix storage orders differ.");
        var diagnostics = system.Diagnostics.ToList();
        if (sample is not null) sample.Diagnostics = diagnostics;
        double? fixedN = preload?.ReferenceStress!.ReferenceAxialForceN;
        if (preload is not null)
        {
            var gf = preload.ReducedSystem.ReducedGeometricStiffness;
            if (gf.StorageOrder != k.StorageOrder || gf.RowCount != k.RowCount ||
                !preload.ReducedSystem.ReducedElasticStiffness.Values.Span.SequenceEqual(k.Values.Span) ||
                preload.ReducedSystem.ReducedGeometricSymmetry.RelativeFrobeniusAsymmetry > precision.SymmetryTolerance)
                throw new InvalidDataException("Incompatible fixed-load assembly.");

            // The preload pencil measures the multiplier at which the starting load becomes critical.
            // Inspect the full certified enclosures at multiplier one, including a zero/tensile preload.
            var initial = solver.Solve(new(k.RowCount, k.Values, gf.Values, k.StorageOrder,
                new SolverPrecisionOptions(requestedModeCount: 1)), token);
            var init = solver.LastEnvelope!;
            diagnostics.Add(Diagnostic.Create("K2.PreloadIdentity", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                $"K={init.Provenance.KSha256ColMajor} KgFixed={init.Provenance.KgSha256ColMajor} run={init.RunId} {init.Certification.ReasonCode}"));
            diagnostics.Add(Diagnostic.Create("K2.VariableMatrix", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                $"KgVariable={DenseVerificationMath.Sha256ColMajorStreaming(g.ToArray2D())}"));
            var ic = init.Certification;
            AddSpectrumDiagnostics(init, "Preload", length, diagnostics);
            if (ic.Status is not (SpectrumCertificationStatus.CertifiedFullSpectrum or SpectrumCertificationStatus.InsufficientPositiveRoots))
            {
                if (IsNumericalRefusal(ic)) return Empty(FsmBucklingPointStatus.InitialIndeterminate, initial.Diagnostics);
                return Failure(initial);
            }
            var first = ic.Components.Where(c => c.Kind == "pos").MinBy(c => c.LambdaLo);
            if (first is not null)
                diagnostics.Add(Diagnostic.Create("K2.PreloadInterval", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                    $"First positive preload multiplier in [{first.LambdaLo:R}, {first.LambdaHi:R}]"));
            if (!ic.IsKPositiveDefinite || ic.FloorCount != 0 || ic.UndecidableCount != 0 || ic.ComplexCount != 0 ||
                ic.PositiveCount + ic.NegativeCount + ic.InfiniteCount != k.RowCount ||
                (first is null) != (ic.PositiveCount == 0))
                return Empty(FsmBucklingPointStatus.InitialIndeterminate, initial.Diagnostics);
            if (first is { LambdaHi: < 1 }) return Empty(FsmBucklingPointStatus.InitialUnstable, []);
            if (first is { LambdaLo: 1, LambdaHi: 1 }) return Empty(FsmBucklingPointStatus.InitialCritical, []);
            if (first is { LambdaLo: <= 1 }) return Empty(FsmBucklingPointStatus.InitialIndeterminate, []);
            diagnostics.Add(Diagnostic.Create("K2.InitialStable", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                "Full preload spectrum certifies stability at multiplier one."));
            var shifted = k.Values.ToArray();
            for (int i = 0; i < shifted.Length; i++) shifted[i] -= gf.Values.Span[i];
            k = DenseMatrixBuffer.Create(k.RowCount, k.ColumnCount, shifted, k.StorageOrder);
            if (k.ComputeSymmetryMetrics().RelativeFrobeniusAsymmetry > precision.SymmetryTolerance)
                throw new InvalidDataException("Shifted stiffness exceeds requested symmetry tolerance.");
        }
        sample?.Variable(k);
        var problem = new GeneralizedEigenProblem(k.RowCount, k.Values, g.Values, k.StorageOrder, precision);
        var solved = solver.Solve(problem, token);
        var envelope = solver.LastEnvelope ?? throw new InvalidDataException("Missing G3 certification.");
        var cert = envelope.Certification;
        diagnostics.AddRange(solved.Diagnostics);
        AddSpectrumDiagnostics(envelope, "Variable", length, diagnostics);
        diagnostics.Add(Diagnostic.Create("K2.MatrixIdentity", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
            $"K={envelope.Provenance.KSha256ColMajor} Kg={envelope.Provenance.KgSha256ColMajor} run={envelope.RunId}"));
        if (cert.Status == SpectrumCertificationStatus.InsufficientPositiveRoots)
        {
            bool none = cert.PositiveCount == 0 && cert.FloorCount == 0 && cert.ComplexCount == 0 &&
                cert.UndecidableCount == 0 && cert.NegativeCount + cert.InfiniteCount == k.RowCount;
            return Empty(none ? FsmBucklingPointStatus.NoPositiveRoot : FsmBucklingPointStatus.Uncertified, [],
                cert.PositiveCount, cert.MissingCount);
        }
        if (IsNumericalRefusal(cert)) return Empty(FsmBucklingPointStatus.Uncertified, [], cert.PositiveCount);
        if (solved.ExecutionStatus != ExecutionStatus.Completed) return Failure(solved);

        if (!cert.IsKPositiveDefinite)
            return Empty(FsmBucklingPointStatus.Uncertified,
                [Diagnostic.Create("K2.PositiveStiffnessUnverified", DiagnosticSeverity.Warning, AnalysisStage.EigenSolve,
                    "The effective elastic stiffness lacks a positive definiteness certificate.")]);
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
        var modes = new List<BucklingMode>(count);
        var classification = ModeClassificationResult.CreateUnclassified("K2 ordinary FSM, classification not evaluated.");
        double tolerance = Math.Min(precision.NormalizedResidualTolerance, DenseVerificationMath.ResidualTolerance);
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            double residual = Math.Max(rr[i], lr[i]);
            if (roots[i] <= precision.PositiveEigenvalueFloor)
                return Empty(FsmBucklingPointStatus.Uncertified,
                    [Diagnostic.Create("K2.PositiveFloor", DiagnosticSeverity.Warning, AnalysisStage.EigenSolve,
                        $"Certified root {i + 1} is below the requested positive floor.")], cert.PositiveCount);
            if (!double.IsFinite(roots[i]) || !double.IsFinite(residual) || residual > tolerance)
                throw new InvalidDataException($"Root {i + 1} failed original-coordinate residual or positive-floor check.");
            string entity = (i + 1).ToString(CultureInfo.InvariantCulture);
            diagnostics.Add(Diagnostic.Create("K2.RightResidual", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                "Original reduced pencil right residual", entityId: entity, numericValue: rr[i]));
            diagnostics.Add(Diagnostic.Create("K2.LeftResidual", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                "Original transposed reduced pencil left residual", entityId: entity, numericValue: lr[i]));
            var full = reduced.ReductionMap.ExpandReducedVector(right.AsSpan(i * n, n));
            modes.Add(new BucklingMode(i + 1, roots[i], fixedN ?? roots[i] * system.ReferenceStress!.ReferenceAxialForceN,
                roots[i] * system.ReferenceStress!.ReferenceMomentXMxNmm, roots[i] * system.ReferenceStress.ReferenceMomentZMzNmm, full, system.DofMap, ModeNormalizationRule.L2UnitNorm, 1, residual, clusterIds[i], classification));
        }
        return OperationResult<LengthAnalysisPointResult>.Succeeded(new(LengthParameterKind.HalfWavelength, length,
            EndConditionKind.SimplySupported, Array.AsReadOnly(new[] { 1 }), modes.AsReadOnly(), precision.RequestedModeCount,
            cert.PositiveCount, cert.MissingCount, diagnostics.AsReadOnly()) { BucklingStatus = FsmBucklingPointStatus.CertifiedModes });

        OperationResult<LengthAnalysisPointResult> Empty(FsmBucklingPointStatus status, IReadOnlyList<Diagnostic> detail,
            int positive = 0, int? missing = null)
        {
            diagnostics.AddRange(detail);
            diagnostics.Add(Diagnostic.Create($"K2.{status}", DiagnosticSeverity.Warning, AnalysisStage.EigenSolve, status.ToString()));
            return OperationResult<LengthAnalysisPointResult>.Succeeded(new(LengthParameterKind.HalfWavelength, length,
                EndConditionKind.SimplySupported, [1], [], precision.RequestedModeCount, positive,
                missing ?? precision.RequestedModeCount, diagnostics.AsReadOnly()) { BucklingStatus = status });
        }

        OperationResult<LengthAnalysisPointResult> Failure(GeneralizedEigenSolveResult r)
        {
            var detail = r.Diagnostics.Concat(diagnostics).Distinct().ToArray();
            return r.ExecutionStatus == ExecutionStatus.Cancelled
                ? OperationResult<LengthAnalysisPointResult>.Cancelled(detail)
                : OperationResult<LengthAnalysisPointResult>.Failed(detail);
        }
    }

    // No eigenvector or candidate value from an unsuccessful prefix may be published.
    // Retain the actual full-spectrum column numbers (not the sorted curve indices).
    private static void AddSpectrumDiagnostics(G3CertificationEnvelope envelope, string phase,
        double length, List<Diagnostic> diagnostics)
    {
        var cert = envelope.Certification;
        string key = FormattableString.Invariant($"a={length:R} mm {phase} run={envelope.RunId}");
        if (cert.FullLambdas is not { } roots)
        {
            var attempts = envelope.Attempts.Select(a => $"block={a.BlockId} n={a.BlockOrder} {a.MethodId} {a.Outcome} {a.ReasonCode}");
            diagnostics.Add(Diagnostic.Create("K2.SpectrumRefused", DiagnosticSeverity.Warning, AnalysisStage.EigenSolve,
                $"{key} {cert.ReasonCode}. No certified spectrum. {string.Join(" | ", attempts)}"));
            return;
        }

        string? Reason(double value) => value switch
        {
            _ when double.IsInfinity(value) => "Infinite",
            _ when double.IsNaN(value) => "NonFinite",
            < 0 => "Negative",
            _ when value <= DenseVerificationMath.FloorTolerance => "RoundedAtOrBelowFloor",
            _ when cert.Status == SpectrumCertificationStatus.InsufficientPositiveRoots => "InsufficientPrefix",
            _ => null
        };
        var ranges = new List<string>();
        for (int start = 0; start < roots.Length;)
        {
            string? reason = Reason(roots[start]);
            int end = start + 1;
            while (end < roots.Length && Reason(roots[end]) == reason) end++;
            if (reason is not null)
                ranges.Add($"{start + 1}..{end}={reason}");
            start = end;
        }
        if (ranges.Count > 0)
            diagnostics.Add(Diagnostic.Create("K2.RejectedColumns", DiagnosticSeverity.Info, AnalysisStage.EigenSolve,
                $"{key} full spectrum (1-based) {string.Join(", ", ranges)}"));
    }

    private static bool IsNumericalRefusal(SpectrumCertificationRecord c) =>
        c.Status == SpectrumCertificationStatus.RefusedMathematical || c.Status == SpectrumCertificationStatus.RefusedGuard &&
        (c.ReasonCode is "SmallPivot" or "ScaleLoss" or "SingularPencil" || c.ReasonCode.StartsWith("NonPositiveK", StringComparison.Ordinal));
}
