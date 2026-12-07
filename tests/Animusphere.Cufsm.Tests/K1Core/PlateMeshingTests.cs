using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Xunit;

namespace Animusphere.Cufsm.Tests.K1Core;

public sealed class PlateMeshingTests
{
    [Fact]
    public void RefinementPreservesJointIdsDirectionAndPerPlateData()
    {
        NodeDofFlags restrained = new(false, true, false, true);
        SectionNode[] joints = [new(42, 30, 0), new(2, 0, 0, restrained), new(1, 30, 10)];
        SectionPlate[] plates = [new(2, 42, 1, 2, "B", 2), new(1, 2, 42, 1.5, "A", 3)];
        SectionMesh mesh = Build(joints, plates).Value!;

        Assert.Equal(SectionTopologyKind.Open, mesh.TopologyKind);
        Assert.Equal(new[] { 1, 2, 42, 3, 4, 5 }, mesh.Nodes.Select(node => node.Id));
        Assert.Equal(restrained, mesh.Nodes[mesh.ExternalNodeIdToIndex[2]].DofFlags);
        Assert.Equal(new SectionNode(3, 10, 0), mesh.Nodes[mesh.ExternalNodeIdToIndex[3]]);
        Assert.Equal(new SectionNode(5, 30, 5), mesh.Nodes[mesh.ExternalNodeIdToIndex[5]]);
        Assert.Equal(new[] { (2, 3), (3, 4), (4, 42), (42, 5), (5, 1) },
            mesh.Strips.Select(strip => (strip.StartNodeId, strip.EndNodeId)));
        Assert.All(mesh.Strips.Take(3), strip =>
        {
            Assert.Equal(1.5, strip.ThicknessMm);
            Assert.Equal("A", strip.MaterialId);
            Assert.Equal(CustomPlateMesher.GetPlateRegionId(1), strip.RegionId);
        });
        Assert.All(mesh.Strips.Skip(3), strip => Assert.Equal("B", strip.MaterialId));
        Assert.Equal(mesh.ContentHash, Build(joints.Reverse().ToArray(), plates.Reverse().ToArray()).Value!.ContentHash);
        Assert.NotEqual(mesh.ContentHash, Build(joints, [plates[0], plates[1] with { ThicknessMm = 3 }]).Value!.ContentHash);
    }

    [Theory]
    [InlineData(0, SectionTopologyKind.ClosedSingleLoop)]
    [InlineData(1, SectionTopologyKind.Branched)]
    [InlineData(2, SectionTopologyKind.MultiCell)]
    public void SupportsNonRectangularLoopsWithOpenBranchesAndSharedWalls(int variant, SectionTopologyKind expected)
    {
        var joints = new List<SectionNode> { new(10, 0, 0), new(20, 30, 0), new(30, 15, 20) };
        var plates = new List<SectionPlate> { new(10, 10, 20, 2, "steel", 2), new(20, 20, 30, 2, "steel", 2), new(30, 30, 10, 2, "steel", 2) };
        if (variant >= 1)
        {
            joints.Add(new SectionNode(40, 15, -20));
            plates.Add(new SectionPlate(40, 10, 40, 2, "steel"));
        }

        if (variant == 2)
        {
            plates.Add(new SectionPlate(50, 40, 20, 2, "steel"));
        }

        SectionMesh mesh = Build(joints, plates, expected).Value!;
        Assert.Equal(expected, mesh.TopologyKind);
        Assert.Equal(variant == 2 ? 2 : 1, SectionGeometryValidator.Analyze(mesh).CycleRank);
        Assert.Single(mesh.Nodes, node => node.Id == 10);
    }

    [Theory]
    [InlineData(0, 2, CustomPlateMesher.InvalidSubdivisionCount)]
    [InlineData(2049, 2, CustomPlateMesher.MeshBudgetExceeded)]
    [InlineData(1, 0, GeometryDiagnosticCodes.InvalidWallThickness)]
    [InlineData(1, double.NaN, GeometryDiagnosticCodes.InvalidWallThickness)]
    public void RejectsInvalidPlateParameters(int subdivisions, double thicknessMm, string code)
    {
        var result = Build([new(10, 0, 0), new(20, 30, 0)], [new(9, 10, 20, thicknessMm, "steel", subdivisions)]);
        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Null(result.Value);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void RejectsUnjoinedCrossingEvenIfRefinementWouldPlaceNodesThere()
    {
        var result = Build([new(1, 0, 0), new(2, 10, 10), new(3, 0, 10), new(4, 10, 0)],
            [new(1, 1, 2, 1, "steel", 2), new(2, 2, 3, 1, "steel"), new(3, 3, 4, 1, "steel", 2)]);
        Assert.False(result.IsSuccess);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == GeometryDiagnosticCodes.StripIntersection);
    }

    [Fact]
    public void RejectsBrokenClosedLoopWithPlateAndJointDiagnostics()
    {
        SectionNode[] joints = [new(1, 0, 0), new(2, 10, 10)];
        var mismatch = Build(joints, [new(1, 1, 2, 2, "steel")], SectionTopologyKind.ClosedSingleLoop);
        Assert.Contains(mismatch.Diagnostics, diagnostic => diagnostic.Code == GeometryDiagnosticCodes.BrokenClosedLoop);

        var missing = Build(joints, [new(9, 1, 3, 2, "steel")]);
        Assert.Contains(missing.Diagnostics, diagnostic => diagnostic.Code == "MESH_MISSING_END_NODE" && diagnostic.EntityId == "9");
    }

    [Fact]
    public void SnapshotsCopyLayoutListsAndCancellationPublishesNoMesh()
    {
        SectionNode[] joints = [new(1, 0, 0), new(2, 10, 0)];
        SectionPlate[] plates = [new(1, 1, 2, 2, "steel")];
        var layout = new CustomPlateLayout(joints, plates);
        joints[0] = new SectionNode(5, 1, 1);
        plates[0] = plates[0] with { Subdivisions = 5 };
        SectionDefinition section = SectionDefinition.FromCustomPlates("id", "Custom", layout);
        Assert.Single(SectionMeshBuilder.BuildMesh(section).Value!.Strips);

        var cancelled = SectionMeshBuilder.BuildMesh(section, new CancellationToken(canceled: true));
        Assert.Equal(ExecutionStatus.Cancelled, cancelled.Status);
        Assert.Null(cancelled.Value);
    }

    private static OperationResult<SectionMesh> Build(
        IReadOnlyList<SectionNode> joints, IReadOnlyList<SectionPlate> plates,
        SectionTopologyKind topology = SectionTopologyKind.Unknown) =>
        SectionMeshBuilder.BuildMesh(SectionDefinition.FromCustomPlates("id", "Custom", new CustomPlateLayout(joints, plates, topology)));
}
