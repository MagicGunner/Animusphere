using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class St170ParametricMeshTests
{
    private static SectionMesh Build(double t, int flat = 1, int corner = 2, string region = "flat-top", int count = 2)
    {
        var parameters = new RoundedCornerSquareTubeParameters(170, 40, t, "steel",
            straightSubdivisions: flat, cornerSubdivisions: corner)
        { RegionSubdivisions = new Dictionary<string,int> { [region] = count } };
        return SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("tube","ST170",parameters)).Value!;
    }

    [Theory]
    [InlineData(2)]
    [InlineData(2.0001)]
    [InlineData(3.14159)]
    [InlineData(5.9999)]
    [InlineData(6)]
    public void ReconstructsActualThicknessAndEachIndependentRegion(double t)
    {
        foreach (string region in Build(t).Strips.Select(strip => strip.RegionId).Distinct())
            Assert.True(St170ParametricMesh.Matches(Build(t, region:region, count:3),"steel",240));
    }

    [Fact]
    public void ChecksInclusiveThicknessAndOrderBeforeReconstruction()
    {
        Assert.False(St170ParametricMesh.Matches(Build(Math.BitDecrement(2)),"steel",240));
        Assert.False(St170ParametricMesh.Matches(Build(Math.BitIncrement(6)),"steel",240));
        Assert.True(St170ParametricMesh.Matches(Build(4.625,5,10,count:5),"steel",240));
        Assert.False(St170ParametricMesh.Matches(Build(4.625,5,10,count:6),"steel",240));
        foreach (double t in new[] { double.NaN,double.PositiveInfinity,double.NegativeInfinity })
            Assert.Throws<ArgumentOutOfRangeException>(() => Build(t));
    }

    [Fact]
    public void RejectsForgedFingerprintConnectivityDofAndRegion()
    {
        var m = Build(4);
        SectionMesh Copy(IReadOnlyList<SectionNode> nodes, IReadOnlyList<SectionStrip> strips,string? hash) =>
            new(m.SectionId,m.SourceKind,m.TopologyKind,nodes,strips,m.TemplateVersion,hash);
        Assert.False(St170ParametricMesh.Matches(Copy(m.Nodes,m.Strips,"stale"),"steel",240));
        Assert.False(St170ParametricMesh.Matches(m,"other",240));
        var nodes=m.Nodes.ToArray();
        var first=nodes[0];
        nodes[0]=new(first.Id,first.XMm,first.ZMm,new(false,true,true,true));
        Assert.False(St170ParametricMesh.Matches(Copy(nodes,m.Strips,m.ContentHash),"steel",240));
        var strips=m.Strips.ToArray();
        var s=strips[0];
        strips[0]=new(s.Id,s.EndNodeId,s.StartNodeId,s.ThicknessMm,s.MaterialId,s.RegionId,s.RegionKind);
        Assert.False(St170ParametricMesh.Matches(Copy(m.Nodes,strips,m.ContentHash),"steel",240));
        strips[0]=new(s.Id,s.StartNodeId,s.EndNodeId,s.ThicknessMm,s.MaterialId,"flat-invalid",s.RegionKind);
        Assert.False(St170ParametricMesh.Matches(Copy(m.Nodes,strips,m.ContentHash),"steel",240));
    }
}
