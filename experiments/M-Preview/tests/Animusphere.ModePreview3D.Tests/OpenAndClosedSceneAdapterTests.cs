using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.Contracts;
using Animusphere.ModePreview3D.DataSources;
using Animusphere.ModePreview3D.Scene;
using Xunit;

namespace Animusphere.ModePreview3D.Tests;

public sealed class OpenAndClosedSceneAdapterTests
{
    [Theory]
    [InlineData("synthetic-open-lipped-c", SectionTopologyKind.Open)]
    [InlineData("synthetic-open-plain-u", SectionTopologyKind.Open)]
    [InlineData("synthetic-closed-st170-local", SectionTopologyKind.ClosedSingleLoop)]
    [InlineData("synthetic-closed-st170-global", SectionTopologyKind.ClosedSingleLoop)]
    [InlineData("synthetic-closed-rhs-160x100", SectionTopologyKind.ClosedSingleLoop)]
    public void SyntheticCases_BuildThroughTaskDAndTaskFWithExplicitNonSolverProvenance(
        string caseKey,
        SectionTopologyKind expectedTopology)
    {
        var factory = new SyntheticPreviewModeFactory();
        var pkg = factory.CreateCase(caseKey, modeIndex: 1, overrideEndCondition: null, 12, 2, reverseLongitudinalDisplay: false);

        Assert.Equal(PreviewDataProvenanceKind.SyntheticPreview, pkg.Provenance.ProvenanceKind);
        Assert.Equal(ModePreviewProvenance.SyntheticPreviewTag, pkg.Provenance.ProvenanceTag);
        Assert.False(pkg.Provenance.IsVerifiedEngineeringResult);
        Assert.Null(pkg.Provenance.ReferenceLoadFactorLambda);
        Assert.Equal(expectedTopology, pkg.SectionMesh.TopologyKind);

        var scene = SampledModeRenderAdapter.SampleAndBuild(pkg);
        Assert.Equal(expectedTopology == SectionTopologyKind.ClosedSingleLoop, scene.IsClosedSection);
        Assert.True(scene.TriangleCount > 0);
        Assert.True(scene.StripMeshEdges.Length > 0);
        Assert.True(scene.FineMeshEdges.Length >= scene.StripMeshEdges.Length);
        Assert.True(scene.UndeformedOverlayEdges.Length > 0);

        // Every external node ID in SectionMesh must be represented in SectionNodeMarkers
        var markedNodeIds = scene.SectionNodeMarkers.Select(m => m.ExternalNodeId).ToHashSet();
        foreach (var node in pkg.SectionMesh.Nodes)
        {
            Assert.Contains(node.Id, markedNodeIds);
        }
    }

    [Fact]
    public void ClosedSt170_SeamNodeDisplacementsAreContinuousAcrossClosingStrip()
    {
        var factory = new SyntheticPreviewModeFactory();
        var pkg = factory.CreateCase("synthetic-closed-st170-local", modeIndex: 1, EndConditionKind.ClampedClamped, 12, 2, false);
        var scene = SampledModeRenderAdapter.SampleAndBuild(pkg);

        // First strip starts at node 1 (eta=0); last strip ends at node 1 (eta=1) on a closed single loop
        int stripCount = scene.SectionStripCount;
        int vertsPerStrip = scene.LongitudinalStationCount * scene.TransverseStationCount;
        int transStations = scene.TransverseStationCount;

        Assert.Equal(pkg.SectionMesh.Strips[0].StartNodeId, pkg.SectionMesh.Strips[stripCount - 1].EndNodeId);

        int midStation = scene.LongitudinalStationCount / 2;
        int vStart = midStation * transStations;
        int vEnd = (stripCount - 1) * vertsPerStrip + midStation * transStations + (transStations - 1);

        var pStart = scene.ReferencePositions[vStart];
        var pEnd = scene.ReferencePositions[vEnd];
        Assert.True(System.Numerics.Vector3.Distance(pStart, pEnd) < 1e-4f, "Closed seam reference positions must coincide.");

        var dStart = scene.UnscaledDisplacements[vStart];
        var dEnd = scene.UnscaledDisplacements[vEnd];
        Assert.True(System.Numerics.Vector3.Distance(dStart, dEnd) < 1e-5f, "Closed seam displacements must be continuous.");
    }

    [Fact]
    public void SimplySupportedClamped_ReversedLongitudinalDisplayMirrorsYAndFlipsDy()
    {
        var factory = new SyntheticPreviewModeFactory();
        var normalPkg = factory.CreateCase("synthetic-closed-st170-global", 1, EndConditionKind.SimplySupportedClamped, 12, 2, reverseLongitudinalDisplay: false);
        var reversedPkg = factory.CreateCase("synthetic-closed-st170-global", 1, EndConditionKind.SimplySupportedClamped, 12, 2, reverseLongitudinalDisplay: true);

        var normalScene = SampledModeRenderAdapter.SampleAndBuild(normalPkg);
        var reversedScene = SampledModeRenderAdapter.SampleAndBuild(reversedPkg);

        Assert.Equal(normalScene.VertexCount, reversedScene.VertexCount);
        float length = normalScene.MemberLengthMm;
        for (int i = 0; i < normalScene.VertexCount; i += 17)
        {
            Assert.Equal(length - normalScene.ReferencePositions[i].Y, reversedScene.ReferencePositions[i].Y, 2);
            Assert.Equal(normalScene.UnscaledDisplacements[i].X, reversedScene.UnscaledDisplacements[i].X, 4);
            Assert.Equal(-normalScene.UnscaledDisplacements[i].Y, reversedScene.UnscaledDisplacements[i].Y, 4);
            Assert.Equal(normalScene.UnscaledDisplacements[i].Z, reversedScene.UnscaledDisplacements[i].Z, 4);
        }
    }
}
