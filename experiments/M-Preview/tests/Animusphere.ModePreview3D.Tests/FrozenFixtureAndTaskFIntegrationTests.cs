using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.Contracts;
using Animusphere.ModePreview3D.DataSources;
using Animusphere.ModePreview3D.Scene;
using Xunit;

namespace Animusphere.ModePreview3D.Tests;

public sealed class FrozenFixtureAndTaskFIntegrationTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Animusphere.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root containing Animusphere.slnx not found.");
    }

    [Fact]
    public void FrozenOfficialBatchCufsm5_LoadsWithManifestSha256AndReconstructsThroughTaskF()
    {
        string repoRoot = FindRepoRoot();
        var loader = new FrozenMatlabFixtureLoader(repoRoot);
        Assert.True(loader.IsAvailable);

        // Verify manifest SHA-256 matches the loaded shapes.bin hash
        string manifestPath = Path.Combine(repoRoot, "benchmarks", "fixtures", "manifest.json");
        string? expectedShapesSha = null;
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath)))
        {
            foreach (JsonElement f in doc.RootElement.GetProperty("files").EnumerateArray())
            {
                if (string.Equals(f.GetProperty("path").GetString(), "official_batchcufsm5/shapes.bin", StringComparison.Ordinal))
                {
                    expectedShapesSha = f.GetProperty("sha256").GetString();
                    break;
                }
            }
        }

        Assert.False(string.IsNullOrWhiteSpace(expectedShapesSha));

        ModePreviewInputPackage pkg = loader.LoadPreset("frozen-official-c-local", modeIndex: 1, longitudinalSegmentsPerHalfWave: 16, transverseSegmentsPerStrip: 3);
        Assert.Equal(PreviewDataProvenanceKind.FrozenBenchmarkFixture, pkg.Provenance.ProvenanceKind);
        Assert.Equal(ModePreviewProvenance.FrozenBenchmarkTag, pkg.Provenance.ProvenanceTag);
        Assert.False(pkg.Provenance.IsVerifiedEngineeringResult);
        Assert.Equal(expectedShapesSha, pkg.Provenance.SourceFixtureSha256);
        Assert.Equal(19, pkg.SectionMesh.Nodes.Count);
        Assert.Equal(18, pkg.SectionMesh.Strips.Count);
        Assert.Equal(SectionTopologyKind.Open, pkg.SectionMesh.TopologyKind);
        Assert.Equal(LengthParameterKind.HalfWavelength, pkg.Provenance.LengthKind);
        Assert.NotNull(pkg.Provenance.ReferenceLoadFactorLambda);
        Assert.True(pkg.Provenance.ReferenceLoadFactorLambda!.Value > 0.0);

        // Snapshot raw eigenvector before Task F sampling to verify zero mutation
        double[] rawBefore = pkg.Mode.RawEigenvector.ToArray();

        BucklingRenderScene scene = SampledModeRenderAdapter.SampleAndBuild(pkg);

        Assert.Equal(rawBefore, pkg.Mode.RawEigenvector.ToArray());
        Assert.Equal(18 * 16 * 3 * 2, scene.TriangleCount);
        Assert.True(scene.MaxUnscaledDisplacement > 0.0);
        Assert.Contains("Relative buckling mode shape", scene.RelativeModeShapeDisclaimer, StringComparison.OrdinalIgnoreCase);
        Assert.All(scene.DisplacementMagnitudes, m => Assert.InRange(m, 0f, 1.0001f));
        Assert.Contains(scene.DisplacementMagnitudes, m => m > 0.999f);
    }

    [Theory]
    [InlineData("frozen-official-c-local", 1)]
    [InlineData("frozen-official-c-distortional", 1)]
    [InlineData("frozen-official-c-global", 1)]
    [InlineData("frozen-official-c-local", 2)]
    public void FrozenOfficialBatchCufsm5_AllPresetsAndModesSampleCleanly(string caseKey, int modeIndex)
    {
        var loader = new FrozenMatlabFixtureLoader(FindRepoRoot());
        var pkg = loader.LoadPreset(caseKey, modeIndex, longitudinalSegmentsPerHalfWave: 12, transverseSegmentsPerStrip: 2);
        var scene = SampledModeRenderAdapter.SampleAndBuild(pkg);

        Assert.True(scene.VertexCount > 0);
        Assert.True(scene.TriangleCount > 0);
        Assert.True(scene.StripMeshEdges.Length > 0);
        Assert.True(scene.SectionNodeMarkers.Length >= 19 * 2);
        Assert.All(scene.ReferencePositions, p =>
        {
            Assert.True(float.IsFinite(p.X));
            Assert.True(float.IsFinite(p.Y));
            Assert.True(float.IsFinite(p.Z));
        });
    }
}
