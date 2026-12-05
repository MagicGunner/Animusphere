using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Xunit;

namespace Animusphere.Cufsm.Tests.D;

public sealed class CustomMeshAndTransformTests
{
    private const string SteelId = "steel-default";

    [Fact]
    public void CustomManualMesh_PreservesArbitraryIdsOrderDofFlagsAndRegionTags()
    {
        // Out-of-order nodes and strips with non-contiguous/negative external IDs, mixed thickness & DOF flags.
        SectionNode[] nodes =
        [
            new(1005, 50.0, 100.0, new NodeDofFlags(FreeU: true, FreeV: false, FreeW: true, FreeR: true)),
            new(-3, 0.0, 0.0),
            new(42, 50.0, 0.0),
            new(7, 0.0, 100.0)
        ];

        SectionStrip[] strips =
        [
            new(500, 42, 1005, 3.0, SteelId, "web-custom", SectionRegionKind.Web),
            new(12, -3, 42, 2.0, SteelId, "flange-bottom", SectionRegionKind.Flange),
            new(88, 1005, 7, 2.5, "steel-alt", "corner-top", SectionRegionKind.Corner)
        ];

        var customDef = new CustomSectionDefinition(
            nodes,
            strips,
            declaredTopology: SectionTopologyKind.Open,
            preserveInputOrdering: true,
            sourceNote: "Manual out-of-order open channel");

        SectionDefinition def = SectionDefinition.FromCustomMesh("custom-open-1", "Manual Open", customDef);
        OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Diagnostics);

        SectionMesh mesh = result.Value!;
        Assert.Equal(SectionGeometrySourceKind.CustomManualMesh, mesh.SourceKind);
        Assert.Equal(SectionTopologyKind.Open, mesh.TopologyKind);
        Assert.Null(mesh.TemplateVersion);
        Assert.False(string.IsNullOrWhiteSpace(mesh.ContentHash));

        // Exact input order preserved
        Assert.Equal([1005, -3, 42, 7], mesh.Nodes.Select(n => n.Id).ToArray());
        Assert.Equal([500, 12, 88], mesh.Strips.Select(s => s.Id).ToArray());
        Assert.Equal(0, mesh.ExternalNodeIdToIndex[1005]);
        Assert.Equal(1, mesh.ExternalNodeIdToIndex[-3]);
        Assert.Equal(2, mesh.ExternalNodeIdToIndex[42]);
        Assert.Equal(3, mesh.ExternalNodeIdToIndex[7]);
        Assert.Equal(1, mesh.ExternalStripIdToIndex[12]);
        Assert.Equal([88], mesh.CornerStripIds);
        Assert.False(mesh.Nodes[0].DofFlags.FreeV);

        // Interoperates directly with frozen DofMap contract
        DofMap dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), [1, 3]);
        Assert.Equal(4 * 4 * 2, dofMap.TotalDofCount);
        Assert.True(dofMap.TryGetNodeIndex(1005, out int idx1005));
        Assert.Equal(0, idx1005);
        Assert.True(dofMap.TryGetNodeIndex(-3, out int idxNeg3));
        Assert.Equal(1, idxNeg3);
        Assert.Equal(0, dofMap.GetIndexByExternalNodeId(1, 1005, DofKind.U));
    }

    [Fact]
    public void CustomManualMesh_CanonicalizesOrderingWhenPreserveInputOrderingIsFalse()
    {
        // Shuffled closed rectangle with mixed strip directions
        SectionNode[] nodes =
        [
            new(30, 100.0, 50.0),
            new(10, 0.0, 0.0),
            new(40, 0.0, 50.0),
            new(20, 100.0, 0.0)
        ];

        SectionStrip[] strips =
        [
            new(300, 40, 30, 2.0, SteelId, "top", SectionRegionKind.Flat),    // reversed relative to CCW
            new(100, 10, 20, 2.0, SteelId, "bottom", SectionRegionKind.Flat),
            new(400, 40, 10, 2.0, SteelId, "left", SectionRegionKind.Flat),
            new(200, 20, 30, 2.0, SteelId, "right", SectionRegionKind.Flat)
        ];

        var def = SectionDefinition.FromCustomMesh(
            "custom-canon-closed",
            "Canonicalized Closed",
            new CustomSectionDefinition(nodes, strips, SectionTopologyKind.ClosedSingleLoop, preserveInputOrdering: false));

        OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);
        Assert.True(result.IsSuccess);
        Assert.Empty(result.Diagnostics);

        SectionMesh mesh = result.Value!;
        Assert.Equal([10, 20, 30, 40], mesh.Nodes.Select(n => n.Id).ToArray());
        Assert.Equal([100, 200, 300, 400], mesh.Strips.Select(s => s.Id).ToArray());

        SectionMeshTopologyReport report = SectionGeometryValidator.Analyze(mesh);
        Assert.True(report.IsConsistentlyOriented);
        Assert.True(report.IsCounterClockwise);
        Assert.Equal(5000.0, report.SignedLoopAreaMm2!.Value, precision: 11);
    }

    [Fact]
    public void CustomManualMesh_SupportsBranchedAndMultiCellTopologies()
    {
        // 1. Branched I-section (tree with 2 degree-3 junctions, cycleRank = 0)
        SectionNode[] iNodes =
        [
            new(1, -50.0, -100.0),
            new(2, 0.0, -100.0),
            new(3, 50.0, -100.0),
            new(4, 0.0, 100.0),
            new(5, -50.0, 100.0),
            new(6, 50.0, 100.0)
        ];
        SectionStrip[] iStrips =
        [
            new(1, 1, 2, 4.0, SteelId, "bottom-flange-left", SectionRegionKind.Flange),
            new(2, 2, 3, 4.0, SteelId, "bottom-flange-right", SectionRegionKind.Flange),
            new(3, 2, 4, 3.0, SteelId, "web", SectionRegionKind.Web),
            new(4, 5, 4, 4.0, SteelId, "top-flange-left", SectionRegionKind.Flange),
            new(5, 4, 6, 4.0, SteelId, "top-flange-right", SectionRegionKind.Flange)
        ];

        SectionDefinition iDef = SectionDefinition.FromCustomMesh(
            "custom-i",
            "I-Section",
            new CustomSectionDefinition(iNodes, iStrips));

        OperationResult<SectionMesh> iRes = SectionMeshBuilder.BuildMesh(iDef);
        Assert.True(iRes.IsSuccess);
        Assert.Equal(SectionTopologyKind.Branched, iRes.Value!.TopologyKind);

        // 2. Multi-cell 2-cell rectangular box girder (cycleRank = 2)
        SectionNode[] cellNodes =
        [
            new(1, 0.0, 0.0),
            new(2, 100.0, 0.0),
            new(3, 200.0, 0.0),
            new(4, 200.0, 100.0),
            new(5, 100.0, 100.0),
            new(6, 0.0, 100.0)
        ];
        SectionStrip[] cellStrips =
        [
            new(1, 1, 2, 3.0, SteelId, "bot-1", SectionRegionKind.Flat),
            new(2, 2, 3, 3.0, SteelId, "bot-2", SectionRegionKind.Flat),
            new(3, 3, 4, 3.0, SteelId, "right", SectionRegionKind.Flat),
            new(4, 4, 5, 3.0, SteelId, "top-2", SectionRegionKind.Flat),
            new(5, 5, 6, 3.0, SteelId, "top-1", SectionRegionKind.Flat),
            new(6, 6, 1, 3.0, SteelId, "left", SectionRegionKind.Flat),
            new(7, 2, 5, 3.0, SteelId, "center-web", SectionRegionKind.Web)
        ];

        SectionDefinition cellDef = SectionDefinition.FromCustomMesh(
            "custom-2cell",
            "Two-Cell Box",
            new CustomSectionDefinition(cellNodes, cellStrips));

        OperationResult<SectionMesh> cellRes = SectionMeshBuilder.BuildMesh(cellDef);
        Assert.True(cellRes.IsSuccess);
        Assert.Equal(SectionTopologyKind.MultiCell, cellRes.Value!.TopologyKind);
        Assert.Equal(2, SectionGeometryValidator.Analyze(cellRes.Value).CycleRank);
    }

    [Fact]
    public void St170_RenumberingAndShuffling_PreservesGeometryTopologyAndRegionLengths()
    {
        SectionDefinition st170Def = SectionDefinition.FromPreset(
            "st170-renum",
            "ST170 t=4.0",
            RoundedCornerSquareTubeParameters.CreateStandardSt170(40, SteelId, straightSubdivisions: 6, cornerSubdivisions: 6));

        SectionMesh original = SectionMeshBuilder.BuildMesh(st170Def).Value!;
        SectionMeshTopologyReport origReport = SectionGeometryValidator.Analyze(original);
        SectionMeshGrouping origGroups = SectionMeshGrouping.FromMesh(original);

        // Deterministic Fisher-Yates shuffle + non-contiguous external ID remapping
        var rng = new Random(20261205);
        int[] nodePerm = Enumerable.Range(0, original.Nodes.Count).OrderBy(_ => rng.Next()).ToArray();
        int[] stripPerm = Enumerable.Range(0, original.Strips.Count).OrderBy(_ => rng.Next()).ToArray();

        var nodeIdMap = original.Nodes
            .Select((n, idx) => (OldId: n.Id, NewId: 1000 + (idx * 17)))
            .ToDictionary(x => x.OldId, x => x.NewId);
        var stripIdMap = original.Strips
            .Select((s, idx) => (OldId: s.Id, NewId: 5000 + (idx * 13)))
            .ToDictionary(x => x.OldId, x => x.NewId);

        SectionMesh permuted = SectionMeshTransforms.RenumberAndReorder(
            original,
            newNodeOrderIndices: nodePerm,
            oldToNewNodeIds: nodeIdMap,
            newStripOrderIndices: stripPerm,
            oldToNewStripIds: stripIdMap);

        // Re-feeding the shuffled/renumbered mesh through CustomManualMesh must succeed cleanly!
        var roundTripDef = SectionDefinition.FromCustomMesh(
            "st170-renum-manual",
            "ST170 Shuffled Manual",
            new CustomSectionDefinition(permuted.Nodes, permuted.Strips, SectionTopologyKind.ClosedSingleLoop, preserveInputOrdering: true));

        OperationResult<SectionMesh> manualResult = SectionMeshBuilder.BuildMesh(roundTripDef);
        Assert.True(manualResult.IsSuccess);
        Assert.Empty(manualResult.Diagnostics);

        SectionMesh roundTrip = manualResult.Value!;
        SectionMeshTopologyReport permReport = SectionGeometryValidator.Analyze(roundTrip);
        SectionMeshGrouping permGroups = SectionMeshGrouping.FromMesh(roundTrip);

        Assert.Equal(SectionTopologyKind.ClosedSingleLoop, permReport.DetectedTopology);
        Assert.True(permReport.IsConsistentlyOriented);
        Assert.True(permReport.IsCounterClockwise);
        Assert.Equal(origReport.TotalMidlineLengthMm, permReport.TotalMidlineLengthMm, tolerance: 1e-10);
        Assert.Equal(origReport.SignedLoopAreaMm2!.Value, permReport.SignedLoopAreaMm2!.Value, tolerance: 1e-9);
        Assert.Equal(origReport.BoundingBoxMinXMm, permReport.BoundingBoxMinXMm, precision: 12);
        Assert.Equal(origReport.BoundingBoxMaxXMm, permReport.BoundingBoxMaxXMm, precision: 12);
        Assert.Equal(origReport.BoundingBoxMinZMm, permReport.BoundingBoxMinZMm, precision: 12);
        Assert.Equal(origReport.BoundingBoxMaxZMm, permReport.BoundingBoxMaxZMm, precision: 12);

        // Verify exact ID mappings and corner strip remapping
        Assert.Equal(original.CornerStripIds.Count, roundTrip.CornerStripIds.Count);
        var expectedRemappedCorners = original.CornerStripIds.Select(id => stripIdMap[id]).ToHashSet();
        Assert.Equal(expectedRemappedCorners, roundTrip.CornerStripIds.ToHashSet());

        // Every region keeps identical total length regardless of ordering
        var origByRegion = origGroups.Groups.ToDictionary(g => g.RegionId, g => g.TotalLengthMm);
        var permByRegion = permGroups.Groups.ToDictionary(g => g.RegionId, g => g.TotalLengthMm);
        Assert.Equal(origByRegion.Count, permByRegion.Count);
        foreach ((string regionId, double expectedLen) in origByRegion)
        {
            Assert.Equal(expectedLen, permByRegion[regionId], precision: 11);
        }

        // Stride helper sanity check
        SectionMesh strided = SectionMeshTransforms.RenumberWithStride(original, 100, 10, 200, 5);
        Assert.Equal(100, strided.Nodes[0].Id);
        Assert.Equal(110, strided.Nodes[1].Id);
        Assert.Equal(200, strided.Strips[0].Id);
        Assert.Equal(205, strided.Strips[1].Id);
        Assert.Equal(0, strided.ExternalNodeIdToIndex[100]);
        Assert.Equal(1, strided.ExternalNodeIdToIndex[110]);
    }

    [Fact]
    public void OrientationReversal_FlipsClosedLoopSignAndDoubleReversalRestoresHash()
    {
        SectionDefinition st170Def = SectionDefinition.FromPreset(
            "st170-rev",
            "ST170 Reversal",
            RoundedCornerSquareTubeParameters.CreateStandardSt170(40, SteelId, 4, 4));

        SectionMesh original = SectionMeshBuilder.BuildMesh(st170Def).Value!;
        SectionMesh reversed = SectionMeshTransforms.ReverseOrientation(original, reverseStripSequence: true);
        SectionMesh doubleReversed = SectionMeshTransforms.ReverseOrientation(reversed, reverseStripSequence: true);

        SectionMeshTopologyReport origReport = SectionGeometryValidator.Analyze(original);
        SectionMeshTopologyReport revReport = SectionGeometryValidator.Analyze(reversed);

        Assert.False(revReport.HasErrors);
        Assert.Empty(revReport.Diagnostics);
        Assert.True(revReport.IsConsistentlyOriented);
        Assert.False(revReport.IsCounterClockwise);
        Assert.Equal(-origReport.SignedLoopAreaMm2!.Value, revReport.SignedLoopAreaMm2!.Value, tolerance: 1e-9);
        Assert.Equal(origReport.TotalMidlineLengthMm, revReport.TotalMidlineLengthMm, tolerance: 1e-10);
        Assert.NotEqual(original.ContentHash, reversed.ContentHash);
        Assert.Equal(original.ContentHash, doubleReversed.ContentHash);
    }

    [Fact]
    public void SingleReversedStripInManualMesh_EmitsNonUniformOrientationWarningWithoutSilentlyRewriting()
    {
        SectionNode[] nodes =
        [
            new(1, 0.0, 0.0),
            new(2, 50.0, 0.0),
            new(3, 50.0, 50.0),
            new(4, 0.0, 50.0)
        ];

        // Strip 2 is reversed (3 -> 2 instead of 2 -> 3)
        SectionStrip[] strips =
        [
            new(1, 1, 2, 2.0, SteelId, "s1", SectionRegionKind.Flat),
            new(2, 3, 2, 2.0, SteelId, "s2", SectionRegionKind.Flat),
            new(3, 3, 4, 2.0, SteelId, "s3", SectionRegionKind.Flat),
            new(4, 4, 1, 2.0, SteelId, "s4", SectionRegionKind.Flat)
        ];

        var def = SectionDefinition.FromCustomMesh(
            "manual-mixed-dir",
            "Mixed Strip Direction",
            new CustomSectionDefinition(nodes, strips, SectionTopologyKind.ClosedSingleLoop, preserveInputOrdering: true));

        OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);

        Assert.True(result.IsSuccess);
        Assert.Contains(result.Diagnostics, d =>
            d.Code == GeometryDiagnosticCodes.NonUniformStripOrientation &&
            d.Severity == DiagnosticSeverity.Warning);

        // Endpoints must not be silently flipped when PreserveInputOrdering is true
        Assert.Equal(3, result.Value!.Strips[1].StartNodeId);
        Assert.Equal(2, result.Value!.Strips[1].EndNodeId);
        Assert.False(SectionGeometryValidator.Analyze(result.Value).IsConsistentlyOriented);
    }
}
