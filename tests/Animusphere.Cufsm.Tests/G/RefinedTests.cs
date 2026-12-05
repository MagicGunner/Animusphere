using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.G;

public sealed class RefinedTests(ITestOutputHelper output)
{
    private static readonly RefinedEigenSolver Solver = new();

    [Theory]
    [InlineData("Mixed")]
    [InlineData("Singular")]
    [InlineData("Repeated")]
    [InlineData("Near")]
    [InlineData("Truncation")]
    [InlineData("Short")]
    [InlineData("Tension")]
    [InlineData("Unloaded")]
    [InlineData("Floor")]
    [InlineData("TinyMu")]
    [InlineData("Zero")]
    [InlineData("Complex")]
    [InlineData("IndefiniteK")]
    [InlineData("SmallPivot")]
    public void ConstructedPencil(string name)
    {
        var sample = ReciprocalTests.Sample(name);
        var (k, g, count, expected, error) = sample;
        if (name == "TinyMu") { expected = [1, 1e16]; error = null; }
        int n = (int)Math.Sqrt(k.Length);
        var originalK = k.ToArray();
        var originalG = g.ToArray();
        var result = Solver.Solve(new(n, k, g, MatrixStorageOrder.RowMajor, new(count)));
        Assert.Equal(originalK, k);
        Assert.Equal(originalG, g);
        Assert.Equal(error is null ? ExecutionStatus.Completed : ExecutionStatus.Failed, result.ExecutionStatus);
        Assert.Equal(error != "NonPositiveK", result.IsElasticStiffnessPositiveDefinite);
        if (error is not null)
            Assert.Contains(result.Diagnostics, d => d.Code == error);
        if (name is "TinyMu" or "Unloaded" or "Singular")
            Assert.Contains(result.Diagnostics, d => d.Code == "UnresolvedReciprocal");
        Assert.Equal(error is "NonPositiveK" or "SmallPivot" ? 0 : n, result.AllInspectedCandidates.Count);
        Assert.Equal(Math.Max(0, count - expected.Length), result.MissingRootCount);
        Assert.Equal(expected.Length, result.AcceptedPositiveModes.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            var mode = result.AcceptedPositiveModes[i];
            Assert.InRange(Math.Abs(mode.RealPart / expected[i] - 1), 0, 1e-10);
            Assert.InRange(mode.NormalizedResidual!.Value, 0, 1e-12);
            Assert.Equal(1, mode.ReducedEigenvector!.Value.ToArray().Sum(x => x * x), 12);
        }
        if (name is "Repeated" or "Near")
            Assert.Equal(new int?[] { 1, 2, 2 }, result.AcceptedPositiveModes.Select(x => x.ClusterId));

        if (name is "Singular" or "Unloaded")
            Assert.Equal(name == "Singular" ? 1 : n, result.AllInspectedCandidates.Count(x =>
                double.IsPositiveInfinity(x.RealPart) && x.Disposition == EigenCandidateDisposition.RejectedNonFinite));
        if (name == "TinyMu")
            Assert.Equal(1e16, result.AcceptedPositiveModes[1].RealPart);

        // Machine-readable observations only. QZ receives the exact same row-major inputs.
        output.WriteLine("PENCIL " + JsonSerializer.Serialize(new
        {
            name, n, k, g, count, status = result.ExecutionStatus.ToString(), missing = result.MissingRootCount,
            selected = result.AcceptedPositiveModes.Select(x => x.RealPart),
            candidates = result.AllInspectedCandidates.Select(x => new
            {
                root = double.IsFinite(x.RealPart) ? (double?)x.RealPart : null,
                kind = x.Disposition.ToString(), residual = x.NormalizedResidual,
                cluster = x.ClusterId, vector = x.ReducedEigenvector?.ToArray()
            })
        }));
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    public void CommonScalingAndExplicitTruncation(double scale)
    {
        var k = ReciprocalTests.Sample("Repeated").Item1.Select(x => x * scale).ToArray();
        var result = Solver.Solve(new(4, k, k, MatrixStorageOrder.ColumnMajor, new(1, false)));
        Assert.Equal(ExecutionStatus.Completed, result.ExecutionStatus);
        Assert.Equal(1, Assert.Single(result.AcceptedPositiveModes).RealPart, 12);
        Assert.All(result.AllInspectedCandidates, x => Assert.Equal(1, x.ClusterId));
    }

    [Theory]
    [InlineData(double.NaN, "NonFiniteInput")]
    [InlineData(double.PositiveInfinity, "NonFiniteInput")]
    [InlineData(1e-11, "AsymmetricInput")]
    public void InvalidEntriesFail(double value, string code)
    {
        var result = Solver.Solve(new(2, new double[] { 1, 0, 0, 1 },
            new double[] { 1, value, 0, 2 }, MatrixStorageOrder.RowMajor, new(1)));
        Assert.Equal(ExecutionStatus.Failed, result.ExecutionStatus);
        Assert.Contains(result.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void ResidualUsesOriginalPencilEvenWhenSymmetrizationIsAllowed()
    {
        var result = Solver.Solve(new(2, new double[] { 1, 0, 0, 1 },
            new double[] { 1, 1e-14, -1e-14, 2 }, MatrixStorageOrder.ColumnMajor,
            new(1, normalizedResidualTolerance: 1e-16)));
        Assert.Equal(ExecutionStatus.Failed, result.ExecutionStatus);
        Assert.Contains(result.Diagnostics, d => d.Code == "Symmetrized");
        Assert.All(result.AllInspectedCandidates,
            x => Assert.Equal(EigenCandidateDisposition.RejectedResidualTooHigh, x.Disposition));
        Assert.Empty(result.AcceptedPositiveModes);
    }

    [Fact]
    public void CancelledSolveDoesNotPoisonNextScalarSolve()
    {
        var problem = new GeneralizedEigenProblem(1, new double[] { 6 }, new double[] { 2 },
            MatrixStorageOrder.ColumnMajor, new(1));
        Assert.Equal(ExecutionStatus.Cancelled, Solver.Solve(problem, new CancellationToken(true)).ExecutionStatus);
        Assert.Equal(3, Assert.Single(Solver.Solve(problem).AcceptedPositiveModes).RealPart);
    }

    [Theory]
    [InlineData(-700)]
    [InlineData(0)]
    [InlineData(700)]
    public void DenseTinyCongruenceAndInputRankLoss(int exponent)
    {
        // T = [[1,1],[1,-2]], K = T T^T, G = T diag(1,delta) T^T.
        double[] Scale(params double[] x) => x.Select(v => Math.ScaleB(v, exponent)).ToArray();
        GeneralizedEigenSolveResult Solve(double delta, int count) => Solver.Solve(new(2,
            Scale(2, -1, -1, 5), Scale(1 + delta, 1 - 2 * delta, 1 - 2 * delta, 1 + 4 * delta),
            MatrixStorageOrder.ColumnMajor, new(count)));
        var finite = Solve(Math.ScaleB(1, -52), 2);
        Assert.Equal(ExecutionStatus.Completed, finite.ExecutionStatus);
        Assert.Equal(1, finite.AcceptedPositiveModes[0].RealPart, 12);
        Assert.Equal(1, Math.ScaleB(finite.AcceptedPositiveModes[1].RealPart, -52), 12);
        var large = finite.AcceptedPositiveModes[1].ReducedEigenvector!.Value.Span;
        Assert.Equal(1, Math.Pow(large[0] - large[1], 2) / 2, 12);
        Assert.Contains(finite.Diagnostics, d => d.Code == "VerifiedNullity" && d.NumericValue == 0);
        // All four entries now round to 1. The supplied matrix has lost rank.
        var rounded = Solve(Math.ScaleB(1, -58), 2);
        Assert.Equal(ExecutionStatus.Failed, rounded.ExecutionStatus);
        Assert.Equal(1, rounded.MissingRootCount);
        Assert.Contains(rounded.Diagnostics, d => d.Code == "VerifiedNullity" && d.NumericValue == 1);
        Assert.Contains(rounded.AllInspectedCandidates, x => double.IsPositiveInfinity(x.RealPart));
        var one = Solve(Math.ScaleB(1, -52), 1);
        Assert.Equal(ExecutionStatus.Completed, one.ExecutionStatus);
        Assert.Equal(2, one.AllInspectedCandidates.Count(x => x.ClusterId.HasValue));
        Assert.Contains(one.Diagnostics, d => d.Code == "UnresolvedReciprocal");
    }

    [Fact]
    public void MixedTinyRepeatedClusterAndInfiniteRoot()
    {
        // Zero-diagonal indefinite block, two equal tiny roots, and a null row.
        var k = new double[25];
        var g = new double[25];
        for (int i = 0; i < 5; i++) k[6 * i] = 1;
        g[1] = g[5] = 1;
        g[12] = g[18] = 1e-16;
        var result = Solver.Solve(new(5, k, g, MatrixStorageOrder.RowMajor, new(2)));
        Assert.Equal(ExecutionStatus.Completed, result.ExecutionStatus);
        Assert.Equal(3, result.AcceptedPositiveModes.Count);
        Assert.Contains(result.Diagnostics, d => d.Code == "VerifiedNullity" && d.NumericValue == 1);
        var basis = result.AcceptedPositiveModes.Skip(1).Select(m => m.ReducedEigenvector!.Value.ToArray()).ToArray();
        Assert.All(basis, v => Assert.Equal(1, v[2] * v[2] + v[3] * v[3], 12));
        Assert.Equal(0, basis[0].Zip(basis[1], (a, b) => a * b).Sum(), 12);
    }

    [Fact]
    public void UncertifiedTailFailsEvenWhenLeadingRequestIsSatisfied()
    {
        int n = ExactInertia.MaxOrder + 1;
        var k = new double[n * n];
        var g = new double[n * n];
        for (int i = 0; i < n; i++) k[(n + 1) * i] = g[(n + 1) * i] = 1;
        g[^1] = 1e-16;
        g[1] = g[n] = 0.5;
        var result = Solver.Solve(new(n, k, g, MatrixStorageOrder.RowMajor, new(1)));
        Assert.Equal(ExecutionStatus.Failed, result.ExecutionStatus);
        Assert.Contains(result.Diagnostics, d => d.Code == "UncertifiedSpectrum");
        Assert.Empty(result.AcceptedPositiveModes);
    }

    [Fact]
    public void UnsafeConditionDespitePassingIndividualPivots()
    {
        var result = Solver.Solve(new(2, new[] { 1, 1 - 1e-12, 1 - 1e-12, 1 },
            new double[] { 1, 0, 0, 1 }, MatrixStorageOrder.RowMajor, new(1)));
        Assert.Equal(ExecutionStatus.Failed, result.ExecutionStatus);
        Assert.Contains(result.Diagnostics, d => d.Code == "IllConditionedK");
        Assert.Empty(result.AcceptedPositiveModes);
    }

    [Fact]
    public void UnreliableIntervalsAndOutOfRangeRootsCannotPublish()
    {
        // Determinant of G is -2^-1200. Rounding the Schur complement to
        // zero would falsely certify a kernel, even with one usable root.
        double e = Math.ScaleB(1, -600);
        var result = Solver.Solve(new(2, new double[] { 1, 0, 0, 1 },
            new[] { 1, e, e, 0 }, MatrixStorageOrder.RowMajor, new(1)));
        Assert.Equal(ExecutionStatus.Failed, result.ExecutionStatus);
        Assert.Contains(result.Diagnostics, d => d.Code == "UncertifiedSpectrum");
        Assert.Empty(result.AcceptedPositiveModes);
    }

    [Fact]
    public void DenseBoundaryAndLossyNormalizationAreExplicitFailures()
    {
        double[] k = [2, 1, 1, 2];
        var boundary = Solver.Solve(new(2, k, k, MatrixStorageOrder.RowMajor, new(1, positiveEigenvalueFloor: 1)));
        Assert.Equal(ExecutionStatus.Failed, boundary.ExecutionStatus);
        Assert.Contains(boundary.Diagnostics, d => d.Code == "UncertainFloor");
        var lossy = Solver.Solve(new(2, k, new double[] { 1e200, 0, 0, 1e-200 },
            MatrixStorageOrder.ColumnMajor, new(1)));
        Assert.Equal(ExecutionStatus.Failed, lossy.ExecutionStatus);
        Assert.Contains(lossy.Diagnostics, d => d.Code == "ScaleLoss");
    }

    [Fact]
    public void TinyGeometricDirectionAmplifiedByElasticScaling()
    {
        // mu = 1e-5 after whitening, far above the global cutoff. The
        // original geometric energy in this direction is only 1e-16.
        var result = Solver.Solve(new(3, new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1e-11 },
            new double[] { 1, 0.5, 0, 0.5, 1, 0, 0, 0, 1e-16 }, MatrixStorageOrder.RowMajor, new(3)));
        Assert.Equal(ExecutionStatus.Completed, result.ExecutionStatus);
        Assert.Contains(result.Diagnostics, d => d.Code == "VerifiedNullity" && d.NumericValue == 0);
        Assert.Equal(1, result.AcceptedPositiveModes[2].RealPart / 1e5, 12);
    }
}
