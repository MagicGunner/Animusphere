using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class K2VerificationDomainTests
{
    [Theory]
    [InlineData(1, 0, 3, true)]
    [InlineData(1.25, 0, 3, true)]
    [InlineData(1.5, 0, 3, true)]
    [InlineData(1, 3, 3, false)]
    [InlineData(1, 0, 4, true)]
    [InlineData(1, 0, 5, true)]
    [InlineData(1, 0, 2, false)]
    [InlineData(0.799, 0, 3, false)]
    [InlineData(1, 0, 7, false)]
    [InlineData(2.001, 0, 6, false)]
    public void AcceptsOnlySignedPresetMeshes(double thickness, double radius, int subdivisions, bool expected)
    {
        var parameters = new LippedChannelSectionParameters(121, 81, 15.5, thickness, "steel",
            radius, subdivisions, radius == 0 ? 0 : 3);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C", parameters)).Value!;
        Assert.Equal(expected, K2VerificationDomain.MatchesEditorMesh(mesh, "steel"));
    }

    [Theory]
    [InlineData(100, 85, 12, true)]
    [InlineData(180, 54, 18.9, true)]
    [InlineData(180, 100, 12, true)]
    [InlineData(125, 50, 17.5, true)]
    [InlineData(99.99, 60, 12, false)]
    [InlineData(180.01, 95, 25, false)]
    [InlineData(150, 49.99, 12, false)]
    [InlineData(180, 100.01, 24, false)]
    [InlineData(100, 60, 11.99, false)]
    [InlineData(180, 95, 25.01, false)]
    [InlineData(180, 53.99, 17, false)]
    [InlineData(100, 85.01, 18, false)]
    [InlineData(180, 100, 11.999, false)]
    [InlineData(160, 50, 17.501, false)]
    public void ChecksRecoveredDimensionsAndRatios(double h, double b, double d, bool accepted)
    {
        var parameters = new LippedChannelSectionParameters(h, b, d, 0.8, "steel", straightSubdivisions: 6);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("test", "C", parameters)).Value!;
        Assert.Equal(accepted, K2VerificationDomain.MatchesEditorMesh(mesh, "steel"));
    }

    [Fact]
    public void ChecksBoundedIncreasingScan()
    {
        Assert.True(K2VerificationDomain.MatchesSweep([40, 6000]));
        Assert.True(K2VerificationDomain.MatchesSweep(Enumerable.Range(40, 16).Select(a => (double)a).ToArray()));
        Assert.False(K2VerificationDomain.MatchesSweep(Enumerable.Range(40, 17).Select(a => (double)a).ToArray()));
        Assert.False(K2VerificationDomain.MatchesSweep([40]));
        Assert.False(K2VerificationDomain.MatchesSweep([39.999, 60]));
        Assert.False(K2VerificationDomain.MatchesSweep([40, 6000.01]));
        Assert.False(K2VerificationDomain.MatchesSweep([40, 40]));
        Assert.False(K2VerificationDomain.MatchesSweep([800, 400]));
        Assert.False(K2VerificationDomain.MatchesSweep([40, double.NaN]));
    }

    [Fact]
    public void UsesExternalIdsAndChecksActualFixityAndDirectedEdges()
    {
        var parameters = new LippedChannelSectionParameters(121, 81, 15.5, 1, "steel", straightSubdivisions: 3);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C", parameters)).Value!;
        static int Id(int original) => 77 + 17 * original;
        var nodes = mesh.Nodes.Reverse().Select(n => new SectionNode(Id(n.Id), n.XMm, n.ZMm)).ToArray();
        var strips = mesh.Strips.Reverse().Select(s => new SectionStrip(Id(s.Id), Id(s.StartNodeId), Id(s.EndNodeId),
            s.ThicknessMm, s.MaterialId, s.RegionId, s.RegionKind)).ToArray();
        SectionMesh Rebuild()
        {
            var hash = SectionMeshBuilder.ComputeContentHash(mesh.SectionId,mesh.SourceKind,mesh.TopologyKind,mesh.TemplateVersion,nodes,strips);
            return new(mesh.SectionId,mesh.SourceKind,mesh.TopologyKind,nodes,strips,mesh.TemplateVersion,hash);
        }
        Assert.True(K2VerificationDomain.MatchesEditorMesh(Rebuild(), "steel"));
        var free = nodes[0];
        nodes[0] = new(free.Id, free.XMm, free.ZMm, NodeDofFlags.AllFree with { FreeR=false });
        Assert.False(K2VerificationDomain.MatchesEditorMesh(Rebuild(), "steel"));
        nodes[0] = free;
        nodes[0] = new(free.Id, free.XMm, free.ZMm + 0.01);
        Assert.False(K2VerificationDomain.MatchesEditorMesh(Rebuild(), "steel"));
        nodes[0] = free;
        Assert.False(K2VerificationDomain.MatchesEditorMesh(new SectionMesh(mesh.SectionId, mesh.SourceKind,
            mesh.TopologyKind, nodes, strips, mesh.TemplateVersion, "stale"), "steel"));
        var edge = strips[0];
        strips[0] = new(edge.Id, edge.StartNodeId, edge.EndNodeId, 1.1, edge.MaterialId, edge.RegionId, edge.RegionKind);
        Assert.False(K2VerificationDomain.MatchesEditorMesh(Rebuild(), "steel"));
        strips[0] = new(edge.Id,edge.EndNodeId,edge.StartNodeId,edge.ThicknessMm,edge.MaterialId,edge.RegionId,edge.RegionKind);
        Assert.False(K2VerificationDomain.MatchesEditorMesh(Rebuild(), "steel"));
    }
}
