using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.G;

// Strict, always on, and deliberately separate from the G1 failure checks.
public sealed class RefinedFrozenTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("len_001", 76, 76)]
    [InlineData("len_020", 76, 76)]
    [InlineData("len_029", 76, 76)]
    [InlineData("len_055", 76, 76)]
    [InlineData("len_100", 76, 76)]
    [InlineData("cc_135", 120, 120)]
    [InlineData("sc_135", 120, 120)]
    [InlineData("bend_5", 40, 20)]
    [InlineData("bend_30", 40, 20)]
    public void FrozenPencil(string name, int n, int positives)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Animusphere.slnx")))
            root = root.Parent ?? throw new DirectoryNotFoundException();
        bool official = name.StartsWith("len_", StringComparison.Ordinal);
        bool bend = name.StartsWith("bend_", StringComparison.Ordinal);
        var dir = Path.Combine(root.FullName, "benchmarks", "fixtures",
            official ? $"official_batchcufsm5/probes/{name}" : "derived_small_suite");
        var file = official ? "probe" : bend ? "pure_bending_indefinite" : "bc_multiterm";
        var data = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, file + ".json")))!;
        if (!official)
            data = data["cases"]!.AsArray().Single(c => name ==
                (bend ? "bend_" + c!["halfWavelength"] : (string?)c!["subcaseId"]))!;
        Assert.Equal(n, (int)data["dofCount"]!);
        double[] Read(string key)
        {
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(dir, (string)data["matrixFiles"]![key]!)));
            Assert.Equal(8L * n * n, reader.BaseStream.Length);
            return Enumerable.Range(0, n * n).Select(_ => reader.ReadDouble()).ToArray();
        }
        var roots = data[official ? "filteredLoadFactors" : bend ? "fullQzTop10Positive" : "loadFactors"]!
            .AsArray().Select(v => (double)v!).ToArray();
        int count = n == 120 ? 6 : 10;
        Assert.Equal(count, roots.Length);
        var problem = new GeneralizedEigenProblem(n, Read("K"), Read("Kg"), MatrixStorageOrder.ColumnMajor, new(count));

        GeneralizedEigenSolveResult Observe(IGeneralizedEigenSolver solver)
        {
            bool export = Environment.GetEnvironmentVariable("ANIMUSPHERE_GR_EXPORT") == "1";
            if (export) solver.Solve(problem); // warm up same pencil before timing
            long bytes = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
            var result = solver.Solve(problem);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            output.WriteLine($"{name} {result.BackendVersion}: {result.ExecutionStatus} " +
                string.Join(" ", result.Diagnostics.Select(d => d.Code)) +
                $" r={result.AllInspectedCandidates.Max(x => x.NormalizedResidual):E4}");
            if (export)
                output.WriteLine("FROZEN " + JsonSerializer.Serialize(new
                {
                    name, n, count, ms, bytes, backend = result.BackendVersion.Split('/')[0],
                    status = result.ExecutionStatus.ToString(), missing = result.MissingRootCount,
                    selected = result.AcceptedPositiveModes.Select(x => x.RealPart),
                    candidates = result.AllInspectedCandidates.Select(x => new
                    {
                        root = double.IsFinite(x.RealPart) ? (double?)x.RealPart : null,
                        kind = x.Disposition.ToString(), residual = x.NormalizedResidual,
                        cluster = x.ClusterId, vector = x.ReducedEigenvector?.ToArray()
                    })
                }));
            return result;
        }

        if (Environment.GetEnvironmentVariable("ANIMUSPHERE_GR_EXPORT") == "1")
            Observe(new ReciprocalEigenSolver());
        Assert.False(typeof(RefinedEigenSolver).IsVisible);
        var result = Observe(new RefinedEigenSolver());
        Assert.Equal(ExecutionStatus.Completed, result.ExecutionStatus);
        Assert.Equal(0, result.MissingRootCount);
        Assert.Equal(n, result.AllInspectedCandidates.Count);
        Assert.Equal(positives, result.AllInspectedCandidates.Count(x => x.ClusterId.HasValue));
        Assert.Equal(n - positives, result.AllInspectedCandidates.Count(x =>
            x.Disposition == EigenCandidateDisposition.RejectedNegative));
        Assert.All(result.AllInspectedCandidates, x =>
        {
            Assert.InRange(x.NormalizedResidual!.Value, 0, 1e-8);
            Assert.Equal(n, x.ReducedEigenvector!.Value.Length);
        });
        var lowest = result.AllInspectedCandidates.Where(x => x.ClusterId.HasValue)
            .OrderBy(x => x.RealPart).Take(count);
        Assert.Equal(lowest, result.AcceptedPositiveModes);
        for (int i = 0; i < count; i++)
            Assert.InRange(Math.Abs(result.AcceptedPositiveModes[i].RealPart / roots[i] - 1), 0, 0.001);
    }
}
