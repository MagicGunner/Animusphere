using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class MeshInteractionTests
{
    private static SectionMesh Build(PresetSectionParameters preset) =>
        SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("mesh", "mesh", preset)).Value!;

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void ChangingOneRegionPreservesOtherStripsAndInterfaceNodes(double radius)
    {
        PresetSectionParameters[] templates = [
            new ChannelSectionParameters(120, 65, 2, "steel", radius, 3, 2),
            new LippedChannelSectionParameters(120, 65, 18, 2, "steel", radius, 3, 2),
            new RectangularTubeSectionParameters(130, 70, 2, "steel", radius, straightSubdivisions: 3, cornerSubdivisions: 2),
            RoundedCornerSquareTubeParameters.CreateStandardSt170(40, "steel", 1, 2)
        ];
        foreach (var preset in templates)
        {
            var original = Build(preset);
            var groups = SectionMeshGrouping.FromMesh(original).Groups;
            foreach (var region in groups)
            {
                int count = region.StripIds.Count;
                var counts = new Dictionary<string, int> { [region.RegionId] = count + 1 };
                var changed = preset with { RegionSubdivisions = counts };
                counts.Clear();
                var mesh = Build(changed);
                Assert.NotEqual(original.ContentHash, mesh.ContentHash);
                Assert.Equal(original.Nodes.Count + 1, mesh.Nodes.Count);
                Assert.Equal(original.Strips.Count + 1, mesh.Strips.Count);
                for (int i = 1; i < mesh.Strips.Count; i++)
                    Assert.Equal(mesh.Strips[i - 1].EndNodeId, mesh.Strips[i].StartNodeId);
                if (mesh.TopologyKind == SectionTopologyKind.ClosedSingleLoop)
                    Assert.Equal(mesh.Strips[0].StartNodeId, mesh.Strips[^1].EndNodeId);
                foreach (var group in groups)
                {
                    var before = Coordinates(original, group.RegionId);
                    var after = Coordinates(mesh, group.RegionId);
                    if (group.RegionId == region.RegionId)
                    {
                        Assert.Equal(before.Length + 1, after.Length);
                        Assert.Equal(before[0], after[0]);
                        Assert.Equal(before[^1], after[^1]);
                    }
                    else Assert.Equal(before, after);
                }
                var same = preset with { RegionSubdivisions = new Dictionary<string, int> { [region.RegionId] = count } };
                Assert.Equal(original.ContentHash, Build(same).ContentHash);
            }
            Assert.Equal(original.ContentHash, Build(preset with { RegionSubdivisions = new Dictionary<string, int>() }).ContentHash);
        }
    }

    private static (double X, double Z)[] Coordinates(SectionMesh mesh, string id)
    {
        var strips = mesh.Strips.Where(s => s.RegionId == id).ToArray();
        return strips.Select(s => s.StartNodeId).Append(strips[^1].EndNodeId)
            .Select(n => mesh.Nodes[mesh.ExternalNodeIdToIndex[n]])
            .Select(n => (n.XMm, n.ZMm)).ToArray();
    }

    [Theory]
    [InlineData("corner-top-right", 2)]
    [InlineData("FLAT-TOP", 4)]
    [InlineData("flat-top", 0)]
    [InlineData("flat-right", -1)]
    public void SharpTubeRejectsInvalidOverrides(string id, int count)
    {
        var preset = new RectangularTubeSectionParameters(100, 80, 2, "steel")
        {
            RegionSubdivisions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [id] = count }
        };
        var result = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("mesh", "mesh", preset));
        Assert.Null(result.Value);
        Assert.Contains(result.Diagnostics, d => d.EntityId == id && d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void OneAdditionalTopStripCrossesTheSingleTermOrderLimit()
    {
        var preset = RoundedCornerSquareTubeParameters.CreateStandardSt170(40, "steel", 5, 10);
        var original = Build(preset);
        var candidate = Build(preset with { RegionSubdivisions = new Dictionary<string, int> { ["flat-top"] = 6 } });
        Assert.Equal((60, 240, 240), SectionMeshBuilder.CountDegreesOfFreedom(original, [1]));
        Assert.Equal((61, 244, 244), SectionMeshBuilder.CountDegreesOfFreedom(candidate, [1]));
    }

    [Theory]
    [InlineData("flat-top")]
    [InlineData("corner-bottom-left")]
    public void EffectiveCountControlsLocalLengthValidation(string id)
    {
        var preset = new RectangularTubeSectionParameters(8e-6, 6e-6, 1e-7, "steel", 1e-6,
            straightSubdivisions: 1, cornerSubdivisions: 2)
        {
            RegionSubdivisions = new Dictionary<string, int> { [id] = 10_000_000 }
        };
        var result = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("mesh", "mesh", preset));
        Assert.Null(result.Value);
        Assert.Contains(result.Diagnostics, d => d.EntityId == id && d.Code == GeometryDiagnosticCodes.StripTooShort);
    }

    [Fact]
    public void OrderEstimateIncludesNodalFixitiesForEachTerm()
    {
        var mesh = new SectionMesh("custom", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open,
            [new SectionNode(7, 0, 0, new NodeDofFlags(false, true, false, true)), new SectionNode(9, 10, 0)],
            [new SectionStrip(1, 7, 9, 2, "steel", "plate", SectionRegionKind.Custom)]);
        Assert.Equal((2, 16, 12), SectionMeshBuilder.CountDegreesOfFreedom(mesh, [1, 3]));
    }
}
