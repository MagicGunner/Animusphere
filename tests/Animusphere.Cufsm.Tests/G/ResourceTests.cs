using System.Diagnostics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.G;

public sealed class ResourceTests(ITestOutputHelper output)
{
    [Fact]
    public void Order64() => Measure(64);

    [Fact]
    public void Order192() => Measure(192);

    [Fact]
    public void Order384() => Measure(384);

    [Fact]
    public void RefinedOrder64() => Measure(64, new RefinedEigenSolver());

    [Fact]
    public void RefinedOrder192() => Measure(192, new RefinedEigenSolver());

    [Fact]
    public void RefinedOrder384() => Measure(384, new RefinedEigenSolver());

    // A = adjacency of a path; K = 3I - A, Kg = A. Sine vectors diagonalize both.
    private static GeneralizedEigenProblem PathPencil(int n)
    {
        var k = new double[n * n];
        var g = new double[n * n];
        for (int i = 0; i < n; i++)
        {
            k[i * n + i] = 3;
            if (i == 0)
                continue;
            k[i * n + i - 1] = k[(i - 1) * n + i] = -1;
            g[i * n + i - 1] = g[(i - 1) * n + i] = 1;
        }
        return new(n, k, g, MatrixStorageOrder.RowMajor, new(10));
    }

    private void Measure(int n, IGeneralizedEigenSolver? backend = null)
    {
        var solver = backend ?? new ReciprocalEigenSolver();
        Assert.Equal(ExecutionStatus.Completed, solver.Solve(PathPencil(24)).ExecutionStatus);
        var input = PathPencil(n);
        using var host = Process.GetCurrentProcess();
        long before = host.WorkingSet64;
        long bytes = GC.GetTotalAllocatedBytes(true);
        long start = Stopwatch.GetTimestamp();
        var result = solver.Solve(input);
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        bytes = GC.GetTotalAllocatedBytes(true) - bytes;
        host.Refresh();
        long peak = host.PeakWorkingSet64;
        Assert.Equal(ExecutionStatus.Completed, result.ExecutionStatus);
        Assert.Equal(n, result.AllInspectedCandidates.Count);
        Assert.Equal(10, result.AcceptedPositiveModes.Count);
        Assert.Equal(n / 2, result.AllInspectedCandidates.Count(x => x.ClusterId.HasValue));
        var exact = Enumerable.Range(1, n).Select(j => 3 / (2 * Math.Cos(j * Math.PI / (n + 1))) - 1).Order();
        var actual = result.AllInspectedCandidates.Select(x => x.RealPart).Order();
        double error = exact.Zip(actual, (a, b) => Math.Abs(b / a - 1)).Max();
        double residual = result.AllInspectedCandidates.Max(x => x.NormalizedResidual!.Value);
        Assert.InRange(error, 0, 1e-9);
        Assert.InRange(residual, 0, 1e-8);
        output.WriteLine(FormattableString.Invariant(
            $"RESOURCE n={n} ms={ms:F2} allocated={bytes} before={before} peak={peak} threads={host.Threads.Count} mathNetLimit={MathNet.Numerics.Control.MaxDegreeOfParallelism} error={error:E2} r={residual:E2}"));
    }
}
