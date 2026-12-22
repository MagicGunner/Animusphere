using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.D;

public sealed class OctagonalGeometryTests
{
    private static SectionMesh Build(OctagonalTubeSectionParameters p)
    {
        var result = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("octagon", "Test tube", p));
        Assert.True(result.IsSuccess, string.Join(", ", result.Diagnostics.Select(d => d.Reason)));
        SectionMesh mesh = result.Value!;
        var topology = SectionGeometryValidator.Analyze(mesh);
        Assert.Equal(SectionTopologyKind.ClosedSingleLoop, topology.DetectedTopology);
        Assert.True(topology.IsConsistentlyOriented);
        Assert.True(topology.IsCounterClockwise);
        Assert.Equal(1, topology.ConnectedComponentCount);
        Assert.Equal(1, topology.CycleRank);
        Assert.Equal(mesh.Nodes.Count, mesh.Strips.Count);
        for (int i = 0; i < mesh.Nodes.Count; ++i)
        {
            Assert.Equal(mesh.Nodes[i].Id, mesh.Strips[i].StartNodeId);
            Assert.Equal(mesh.Nodes[(i + 1) % mesh.Nodes.Count].Id, mesh.Strips[i].EndNodeId);
            Assert.Equal(p.MaterialId, mesh.Strips[i].MaterialId);
            Assert.Equal(p.ThicknessMm, mesh.Strips[i].ThicknessMm);
        }
        return mesh;
    }

    [Theory]
    [InlineData(160, 2, 0, 0, 3, 0)]
    [InlineData(160, 2, 0, 0, 4, 2)]
    [InlineData(160, 2, 0, -12.3, 6, 0)]
    [InlineData(160, 2, 6, 0, 4, 2)]
    [InlineData(160, 2, 6, 22.5, 4, 3)]
    [InlineData(200, 1.5, 4, -720.125, 3, 2)]
    [InlineData(170, 4, 12, 47.2, 5, 2)]
    public void Regular_MatchesClosedFormAreaAndChordDeficit(double d, double t, double ro,
        double rotation, int ns, int nr)
    {
        var p = new RegularOctagonalTubeSectionParameters(d, t, "steel", ro, rotation, ns, nr);
        SectionMesh mesh = Build(p);
        Assert.Equal(8 * (ns + (ro > 0 ? nr : 0)), mesh.Nodes.Count);
        var groups = SectionMeshGrouping.FromMesh(mesh);
        double flat = (d - (ro > 0 ? 2 * ro : t)) * Math.Tan(Math.PI / 8);
        double rm = ro > 0 ? ro - t / 2 : 0;
        double chordPerimeter = ro > 0 ? 8 * nr * 2 * rm * Math.Sin(Math.PI / (8 * nr)) : 0;
        Assert.All(groups.StraightGroups, g => Assert.Equal(flat, g.TotalLengthMm, 9));
        Assert.Equal(t * (8 * flat + Math.Tau * rm), p.AnalyticAreaMm2, 9);
        var props = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;
        Assert.Equal(t * (8 * flat + chordPerimeter), props.AreaMm2, 9);
        Assert.Equal(0, props.CentroidXMm, 10);
        Assert.Equal(0, props.CentroidZMm, 10);
        Assert.Equal(1, props.PrincipalI1Mm4 / props.PrincipalI2Mm4, 11);
        Assert.False(props.TryGetPrincipalAxisAngle(out _));
        if (rotation == 0)
            Assert.Equal((d - t) / 2, mesh.Nodes.Max(n => n.ZMm), 9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Chamfers_LinkedDimensionsMatchRegularProfile(double ro)
    {
        const double d = 160;
        double c = d / (2 + Math.Sqrt(2));
        var a = new RegularOctagonalTubeSectionParameters(d, 2, "steel", ro, 22.5);
        var b = new ChamferedOctagonalTubeSectionParameters(d, d, c, c, 2, "steel", ro, 22.5);
        Assert.Equal(a.AnalyticAreaMm2, b.AnalyticAreaMm2, 9);
        var regular = Build(a);
        var chamfered = Build(b);
        Assert.Equal(regular.Strips, chamfered.Strips);
        for (int i = 0; i < regular.Nodes.Count; i++)
        {
            Assert.Equal(regular.Nodes[i].XMm, chamfered.Nodes[i].XMm, 10);
            Assert.Equal(regular.Nodes[i].ZMm, chamfered.Nodes[i].ZMm, 10);
        }
        if (ro == 0)
            Assert.Equal(79 / Math.Cos(Math.PI / 8), regular.Nodes[0].ZMm, 10);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void UnequalChamfers_OffsetSlopedFacesNormallyAndJoinAtTangency(double ro)
    {
        var p = new ChamferedOctagonalTubeSectionParameters(170, 150, 35, 30, 2.5, "steel", ro);
        var mesh = Build(p);
        double diagonal = double.Hypot(35, 30);
        // Upper-left chamfer passes through (-50, 75), outward unit normal (-30,35)/diagonal.
        double SignedDistance(SectionNode v) => (-30 * (v.XMm + 50) + 35 * (v.ZMm - 75)) / diagonal;
        foreach (var strip in mesh.Strips.Where(s => s.RegionId == "flat-2"))
        {
            Assert.Equal(-1.25, SignedDistance(mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]]), 10);
            Assert.Equal(-1.25, SignedDistance(mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]]), 10);
        }

        var props = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;
        Assert.True(props.TryGetPrincipalAxisAngle(out _));
        if (ro == 0)
        {
            Assert.Equal(p.AnalyticAreaMm2, props.AreaMm2, 9);
            return;
        }

        Assert.True(props.AreaMm2 < p.AnalyticAreaMm2);
        SectionNode first = mesh.Nodes[4];
        var center = new SectionNode(0, first.XMm, first.ZMm - (ro - 1.25));
        Assert.Equal(75 - ro, center.ZMm, 10);
        Assert.Equal(-ro, SignedDistance(center), 10);
        foreach (SectionNode v in mesh.Nodes.Skip(4).Take(3))
            Assert.Equal(ro - 1.25, double.Hypot(v.XMm - center.XMm, v.ZMm - center.ZMm), 10);
    }

    [Fact]
    public void LocalRefinement_RespectsIndividualFacesAndRetainsClosedSeam()
    {
        var overrides = new Dictionary<string, int> { ["flat-3"] = 6, ["corner-8"] = 4 };
        var p = new RegularOctagonalTubeSectionParameters(160, 2, "steel") { RegionSubdivisions = overrides };
        var sharp = new RegularOctagonalTubeSectionParameters(160, 2, "steel", 0) { RegionSubdivisions = overrides };
        var groups = SectionMeshGrouping.FromMesh(Build(p));
        Assert.Equal(6, groups.StraightGroups[2].StripIds.Count);
        Assert.Equal(4, groups.CornerGroups[^1].StripIds.Count);
        Assert.Equal(52, Build(p).Nodes.Count);
        Assert.Equal(34, Build(sharp).Nodes.Count);
    }

    [Fact]
    public void InvalidProfilesAndExcessiveGeometryBudget_AreRejectedBeforeAllocation()
    {
        OctagonalTubeSectionParameters[] invalid =
        [
            new RegularOctagonalTubeSectionParameters(160, 2, "steel", 2),
            new RegularOctagonalTubeSectionParameters(160, 2, "steel", 80),
            new RegularOctagonalTubeSectionParameters(160, 80, "steel", 0),
            new RegularOctagonalTubeSectionParameters(160, 2, "steel", cornerSubdivisions: 0),
            new RegularOctagonalTubeSectionParameters(160, 2, "steel", straightSubdivisions: int.MaxValue),
            new ChamferedOctagonalTubeSectionParameters(170, 150, 85, 30, 2.5, "steel", 0),
            new ChamferedOctagonalTubeSectionParameters(170, 150, 35, 76, 2.5, "steel", 8),
            new ChamferedOctagonalTubeSectionParameters(170, 150, 2, 3, 2.5, "steel", 8),
            new ChamferedOctagonalTubeSectionParameters(170, 150, 1, 1, 2.5, "steel", 0)
        ];
        foreach (var p in invalid)
        {
            var result = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("bad", "Bad profile", p));
            Assert.False(result.IsSuccess);
            Assert.NotEmpty(result.Diagnostics);
        }
    }
}
