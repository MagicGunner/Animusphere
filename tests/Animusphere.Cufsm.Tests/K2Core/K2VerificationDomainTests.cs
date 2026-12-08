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
    [InlineData(1.5, 0, 3, false)]
    [InlineData(1, 3, 3, false)]
    [InlineData(1, 0, 4, false)]
    public void AcceptsOnlySignedPresetMeshes(double thickness, double radius, int subdivisions, bool expected)
    {
        var parameters = new LippedChannelSectionParameters(121, 81, 15.5, thickness, "steel",
            radius, subdivisions, radius == 0 ? 0 : 3);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C", parameters)).Value!;
        Assert.Equal(expected, K2VerificationDomain.MatchesEditorMesh(mesh, "steel"));
    }

    [Fact]
    public void UsesExternalIdsAndChecksActualFixityAndDirectedEdges()
    {
        var parameters = new LippedChannelSectionParameters(121, 81, 15.5, 1, "steel", straightSubdivisions: 3);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C", parameters)).Value!;
        static int Id(int original) => 77 + 17 * original;
        var nodes = mesh.Nodes.Reverse().Select(n => new SectionNode(Id(n.Id), n.XMm, n.ZMm)).ToArray();
        var strips = mesh.Strips.Select(s => new SectionStrip(Id(s.Id), Id(s.StartNodeId), Id(s.EndNodeId),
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
        var edge = strips[0];
        strips[0] = new(edge.Id,edge.EndNodeId,edge.StartNodeId,edge.ThicknessMm,edge.MaterialId,edge.RegionId,edge.RegionKind);
        Assert.False(K2VerificationDomain.MatchesEditorMesh(Rebuild(), "steel"));
    }
}
