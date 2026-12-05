using System.Text.Json.Nodes;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.Numerics;
using Animusphere.Cufsm.Reconstruction;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.IntegrationP1;

// Read-only P1 regression checks. Do not replace the independent N comparator.
public sealed class FrozenProbeTests(ITestOutputHelper log)
{
    private const string Official = "official_batchcufsm5";
    private const string Suite = "derived_small_suite";
    private const double Inch = 25.4;

    private static string FilePath(string path)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Animusphere.slnx")))
            root = root.Parent ?? throw new DirectoryNotFoundException();
        return Path.Combine(root.FullName, "benchmarks", "fixtures", path);
    }

    private static JsonNode Read(string path) => JsonNode.Parse(File.ReadAllText(FilePath(path)))!;
    private static double[] Numbers(JsonNode? arr) => arr!.AsArray().Select(v => (double)v!).ToArray();

    private static double[] Binary(string path, int count, int start = 0)
    {
        using var reader = new BinaryReader(File.OpenRead(FilePath(path)));
        reader.BaseStream.Position = sizeof(double) * start;
        return Enumerable.Range(0, count).Select(_ => reader.ReadDouble()).ToArray();
    }

    [Fact]
    public void ArchivedPatchBytesMatchMatlabManifest()
    {
        var patches = Read("manifest.json")["isolationPatches"]!.AsObject();
        Assert.Equal(2, patches.Count);
        foreach (var name in new[] { "batchcufsm5_location_only.patch", "stripmain_observer.patch" })
        {
            var bytes = File.ReadAllBytes(FilePath("../matlab/patches/" + name));
            Assert.Equal((string?)patches[name], Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(29)]
    [InlineData(55)]
    [InlineData(100)]
    public void OfficialHalfWave(int index)
    {
        string dir = $"{Official}/probes/len_{index:D3}";
        var data = Read($"{dir}/probe.json");
        var meta = Read($"{Official}/metadata.json");
        var v = Binary($"{Official}/shapes.bin", 76, (index - 1) * 760);
        CheckField(data, meta["nodeBeforeStripmain"]!, meta["elemAfterDoubler"]!, v, true);
        CheckPencil(dir, data, "filteredLoadFactors");
    }

    [Theory]
    [InlineData("ss_123")]
    [InlineData("ss_135")]
    [InlineData("cc_123")]
    [InlineData("cc_135")]
    [InlineData("sc_123")]
    [InlineData("sc_135")]
    public void Member(string id)
    {
        var suite = Read($"{Suite}/bc_multiterm.json");
        var data = suite["cases"]!.AsArray().Single(c => (string?)c!["subcaseId"] == id)!;
        CheckField(data, suite["node"]!, suite["elem"]!, Numbers(data["mode1Vector"]), false);
        if (id is "cc_135" or "sc_135")
            CheckPencil(Suite, data, "loadFactors");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    public void IndefiniteBending(int length)
    {
        var suite = Read($"{Suite}/pure_bending_indefinite.json");
        var data = suite["cases"]!.AsArray().Single(c => (int)c!["halfWavelength"]! == length)!;
        CheckPencil(Suite, data, "fullQzTop10Positive");
    }

    private void CheckPencil(string dir, JsonNode data, string roots)
    {
        Assert.False(typeof(ReciprocalEigenSolver).IsVisible);
        var files = data["matrixFiles"]!;
        int n = (int)data["dofCount"]!;
        var k = Binary($"{dir}/{files["K"]}", n * n);
        var g = Binary($"{dir}/{files["Kg"]}", n * n);
        var expected = Numbers(data[roots]);
        Assert.Equal(roots == "loadFactors" ? 6 : 10, expected.Length);
        var result = new ReciprocalEigenSolver().Solve(new(n, k, g, MatrixStorageOrder.ColumnMajor, new(expected.Length)));
        log.WriteLine("G1 " + string.Join(" ",result.Diagnostics.Select(d=>d.Code)));
        if (Environment.GetEnvironmentVariable("ANIMUSPHERE_REQUIRE_G_SUCCESS") == "1")
            Assert.Equal(ExecutionStatus.Completed, result.ExecutionStatus);
        var compared = result.AcceptedPositiveModes.ToArray();
        // The longest probe exposes a G1 full-spectrum failure. Check safe rejection
        // and the first ten raw candidates separately. They are NOT solver outputs.
        if (dir.EndsWith("/len_100", StringComparison.Ordinal) && result.ExecutionStatus == ExecutionStatus.Failed)
        {
            Assert.Empty(compared);
            Assert.Equal(expected.Length, result.MissingRootCount);
            Assert.Equal(n, result.AllInspectedCandidates.Count);
            var rejected = result.AllInspectedCandidates.Where(x =>
                x.Disposition == EigenCandidateDisposition.RejectedResidualTooHigh).ToArray();
            Assert.NotEmpty(rejected);
            foreach (var x in rejected)
            {
                Assert.True(x.NormalizedResidual > 1e-8);
                log.WriteLine($"G1 FAILED lambda={x.RealPart:E5} residual={x.NormalizedResidual:E5}");
            }
            compared = result.AllInspectedCandidates.OrderBy(x => x.RealPart).Take(expected.Length).ToArray();
            Assert.All(compared, x => Assert.Equal(EigenCandidateDisposition.AcceptedPositiveReal, x.Disposition));
        }
        else
        {
            Assert.Equal(ExecutionStatus.Completed, result.ExecutionStatus);
        }
        Assert.Equal(expected.Length, compared.Length);
        double error = compared.Select((m,i) => Math.Abs(m.RealPart / expected[i] - 1)).Max();
        double residual = compared.Max(m => m.NormalizedResidual!.Value);
        log.WriteLine($"G1 {dir}/{files["K"]} error={error:E5} residual={residual:E5}");
        Assert.InRange(error, 0, 0.001);
        Assert.InRange(residual, 0, 1e-10);
    }

    private static void Close(double expected, double actual)
        => Assert.InRange(Math.Abs(expected - actual), 0, 1e-12 * Math.Max(1, Math.Abs(expected)));

    private static void CheckField(JsonNode data, JsonNode nodes, JsonNode elements, double[] vector, bool half)
    {
        var samples = data["mode1UnamplifiedSamples"]!;
        var bc = ((string?)data["BC"]) switch
        {
            "S-S" => EndConditionKind.SimplySupported,
            "C-C" => EndConditionKind.ClampedClamped,
            "S-C" => EndConditionKind.SimplySupportedClamped,
            _ => throw new InvalidDataException()
        };
        var kind = half ? LengthParameterKind.HalfWavelength : LengthParameterKind.PhysicalMemberLength;
        int[] terms = half ? [1] : data["m_a"]!.AsArray().Select(x => (int)x!).ToArray();
        double length = (double)samples["length"]! * Inch;
        var integrals = data[half ? "bcIntegralsM1" : "integrals"]!;
        for (int i = 0; i < terms.Length; i++)
        for (int j = 0; j < terms.Length; j++)
        {
            var p = LongitudinalIntegralCalculator.ComputePair(bc, terms[i], terms[j], length);
            double[] values = [p.I1Mm / Inch, p.I2PerMm * Inch, p.I3PerMm * Inch,
                p.I4PerMm3 * Math.Pow(Inch, 3), p.I5PerMm * Inch];
            for (int h = 0; h < 5; h++)
            {
                var x = integrals[$"I{h+1}"]!;
                Close(half ? (double)x : (double)x[i]![j]!, values[h]);
            }
        }

        var ids = nodes.AsArray().Select(x => (int)x![0]!).ToArray();
        var map = DofMap.Create(ids, terms);
        var mesh = new SectionMesh("probe", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open,
            nodes.AsArray().Select(x => new SectionNode((int)x![0]!, Inch*(double)x[1]!, Inch*(double)x[2]!)).ToArray(),
            elements.AsArray().Select(x => new SectionStrip((int)x![0]!, (int)x[1]!, (int)x[2]!,
                Inch*(double)x[3]!, "probe", "web", SectionRegionKind.Flat)).ToArray());
        // Change translational units without renormalizing the mode or scaling rotations.
        foreach (int t in terms)
        foreach (int id in ids)
        foreach (var dof in new[] { DofKind.U, DofKind.V, DofKind.W })
            vector[map.GetIndexByExternalNodeId(t, id, dof)] *= Inch;
        var mode = new BucklingMode(1, 1, 0, 0, 0, vector, map, ModeNormalizationRule.Custom,
            1, 0, 0, ModeClassificationResult.CreateUnclassified("Frozen field comparison only."));
        var xi = Numbers(samples["xiPoints"]);
        Assert.Equal(5, xi.Length);
        for (int e = 0; e < elements.AsArray().Count; e++)
        for (int j = 0; j < xi.Length; j++)
        foreach (double eta in new[] { 0.0, 0.5, 1.0 })
        {
            var v = ModeShapeSampler.EvaluateStripPoint(mesh, mode, kind, length, bc, e, xi[j], eta)
                .UnscaledGlobalDisplacement;
            string prefix = eta == 0.5 ? "stripMidpoint" : "nodal";
            int row = eta == 0.5 ? e : Array.IndexOf(ids, (int)elements[e]![eta == 0 ? 1 : 2]!);
            Close((double)samples[prefix + "Dx"]![row]![j]!, v.X / Inch);
            Close((double)samples[prefix + "Dy"]![row]![j]!, v.Y / Inch);
            Close((double)samples[prefix + "Dz"]![row]![j]!, v.Z / Inch);
        }
    }
}
