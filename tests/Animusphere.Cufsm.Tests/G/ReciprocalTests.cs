using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.G;

public sealed class ReciprocalTests(ITestOutputHelper output)
{
    private static readonly ReciprocalEigenSolver Solver = new();

    // Congruence by an invertible non-orthogonal matrix preserves the diagonal pencil's roots.
    private static double[] Mix(double[] diagonal)
    {
        double[,] t = { { 1, 1, 1, 1 }, { 2, 0, 2, 0 }, { 1, 1, -1, -1 }, { 1, -1, -1, 1 } };
        var matrix = new double[16];
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                for (int a = 0; a < 4; a++)
                    matrix[4 * i + j] += t[i, a] * diagonal[a] * t[j, a];
        return matrix;
    }

    internal static (double[], double[], int, double[], string?) Sample(string name)
    {
        double[] identity = [1, 0, 0, 1];
        double[] mixed = Mix([1, 1, 1, 1]);
        const double gap = 1.0 / (1 << 26);
        (double[], double[], int, double[], string?) sample = name switch
        {
            "Mixed" => (mixed, Mix([-2, 4, 1, 0.5]), 3, [0.25, 1, 2], null),
            "Singular" => (mixed, Mix([2, 0, -1, 0.5]), 2, [0.5, 2], null),
            "Repeated" => (mixed, Mix([4, 1, 1, 0.25]), 2, [0.25, 1, 1], null),
            "Near" => (mixed, Mix([4, 1, 1 - gap, 0.25]), 2, [0.25, 1, 1 / (1 - gap)], null),
            "Truncation" => (mixed, Mix([-128, -64, 1, 2]), 2, [0.5, 1], null),
            "Short" => (identity, [1, 0, 0, -1], 2, [1], "InsufficientRoots"),
            "Tension" => (identity, [-1, 0, 0, -2], 1, [], "NoPositiveRoot"),
            "Unloaded" => (identity, new double[4], 1, [], "NoPositiveRoot"),
            "Floor" => (identity, [2e12, 0, 0, 1e12], 1, [], "NoPositiveRoot"),
            "TinyMu" => (identity, [1, 0, 0, 1e-16], 2, [1], "InsufficientRoots"),
            "Zero" => ([0, 0, 0, 1], identity, 1, [], "NonPositiveK"),
            "Complex" => ([1, 0, 0, -1], [0, 1, 1, 0], 1, [], "NonPositiveK"),
            "IndefiniteK" => ([1, 2, 2, 1], identity, 1, [], "NonPositiveK"),
            "SmallPivot" => ([1, 0, 0, 1e-14], [2, 0, 0, 1e-14], 1, [], "SmallPivot"),
            _ => throw new ArgumentException(name)
        };
        return sample;
    }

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
        var sample = Sample(name);
        var (k, g, count, expected, error) = sample;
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
        var k = Mix([1, 1, 1, 1]).Select(x => x * scale).ToArray();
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
}
