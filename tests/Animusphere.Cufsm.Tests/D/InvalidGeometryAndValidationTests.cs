using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Xunit;

namespace Animusphere.Cufsm.Tests.D;

public sealed class InvalidGeometryAndValidationTests
{
    private const string SteelId = "steel-default";

    [Theory]
    [InlineData(4.0, 4.0, CornerRadiusBasis.OuterRadius)]   // Ri = 0 (invalid concentric rounded corner)
    [InlineData(2.5, 4.0, CornerRadiusBasis.OuterRadius)]   // Ri = -1.5 < 0
    [InlineData(1.5, 4.0, CornerRadiusBasis.OuterRadius)]   // Rm = -0.5 < 0 and Ri = -2.5 < 0
    [InlineData(2.0, 4.0, CornerRadiusBasis.MidlineRadius)] // Ri = 0
    [InlineData(1.0, 4.0, CornerRadiusBasis.MidlineRadius)] // Ri = -1.0 < 0
    public void RoundedSquareTube_RejectsInvalidInnerOrMidlineCornerRadius(
        double cornerRadiusMm,
        double thicknessMm,
        CornerRadiusBasis basis)
    {
        var parameters = new RoundedCornerSquareTubeParameters(
            outerSideLengthMm: 170.0,
            cornerRadiusMm: cornerRadiusMm,
            thicknessMm: thicknessMm,
            materialId: SteelId,
            cornerRadiusBasis: basis,
            straightSubdivisions: 4,
            cornerSubdivisions: 4);

        var def = SectionDefinition.FromPreset("bad-rad", "Invalid Radius", parameters);
        OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);

        Assert.False(result.IsSuccess);
        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Contains(result.Diagnostics, d =>
            d.Code is GeometryDiagnosticCodes.InvalidInnerCornerRadius or GeometryDiagnosticCodes.InvalidMidlineCornerRadius &&
            d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void RoundedSquareTube_RejectsZeroFlatLengthWhenOuterRadiusEqualsHalfSide()
    {
        // Outer side 170, outer radius 85 => flat length = 170 - 2*85 = 0 (no straight walls).
        var parameters = new RoundedCornerSquareTubeParameters(
            outerSideLengthMm: 170.0,
            cornerRadiusMm: 85.0,
            thicknessMm: 4.0,
            materialId: SteelId,
            cornerRadiusBasis: CornerRadiusBasis.OuterRadius,
            straightSubdivisions: 4,
            cornerSubdivisions: 4);

        var def = SectionDefinition.FromPreset("zero-flat", "Zero Flat", parameters);
        OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);

        Assert.False(result.IsSuccess);
        Assert.Contains(result.Diagnostics, d => d.Code == GeometryDiagnosticCodes.NonPositiveFlatLength);
    }

    [Fact]
    public void Presets_RejectZeroCornerSubdivisionsWhenCornerRadiusIsPositive()
    {
        PresetSectionParameters[] badPresets =
        [
            new ChannelSectionParameters(200.0, 80.0, 2.0, SteelId, outerCornerRadiusMm: 6.0, straightSubdivisions: 4, cornerSubdivisions: 0),
            new LippedChannelSectionParameters(200.0, 80.0, 20.0, 2.0, SteelId, outerCornerRadiusMm: 6.0, straightSubdivisions: 4, cornerSubdivisions: 0),
            new RectangularTubeSectionParameters(120.0, 200.0, 4.0, SteelId, cornerRadiusMm: 10.0, CornerRadiusBasis.OuterRadius, straightSubdivisions: 4, cornerSubdivisions: 0)
        ];

        for (int i = 0; i < badPresets.Length; i++)
        {
            var def = SectionDefinition.FromPreset($"no-corner-sub-{i}", "Missing Corner Subdivisions", badPresets[i]);
            OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);

            Assert.False(result.IsSuccess);
            Assert.Contains(result.Diagnostics, d => d.Code == GeometryDiagnosticCodes.CornerSubdivisionsRequired);
        }
    }

    [Fact]
    public void SharpCornerWithNonZeroCornerSubdivisions_SucceedsWithWarningAndNoCornerStrips()
    {
        var def = SectionDefinition.FromPreset(
            "sharp-warn",
            "Sharp Channel With Ignored Corner Subdivisions",
            new ChannelSectionParameters(200.0, 80.0, 2.0, SteelId, outerCornerRadiusMm: 0.0, straightSubdivisions: 4, cornerSubdivisions: 4));

        OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.CornerStripIds);
        Assert.Contains(result.Diagnostics, d =>
            d.Code == GeometryDiagnosticCodes.CornerSubdivisionsIgnoredForSharpCorner &&
            d.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public void ChannelAndLippedChannel_RejectInvalidThicknessRadiusAndLipInterference()
    {
        // Channel: thickness >= H/2
        OperationResult<SectionMesh> thickChannel = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-c-t", "Thick C", new ChannelSectionParameters(10.0, 50.0, 5.0, SteelId)));
        Assert.False(thickChannel.IsSuccess);
        Assert.Contains(thickChannel.Diagnostics, d => d.Code == GeometryDiagnosticCodes.InvalidWallThickness);

        // Channel: outer radius >= flange width (non-positive flange flat)
        OperationResult<SectionMesh> oversizedCornerC = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-c-r", "Huge R C", new ChannelSectionParameters(200.0, 20.0, 2.0, SteelId, outerCornerRadiusMm: 20.0, cornerSubdivisions: 4)));
        Assert.False(oversizedCornerC.IsSuccess);
        Assert.Contains(oversizedCornerC.Diagnostics, d => d.Code == GeometryDiagnosticCodes.NonPositiveFlatLength);

        // LippedChannel: opposing lips touch/collide (2*D >= H)
        OperationResult<SectionMesh> collidingLips = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-lc-lip", "Colliding Lips", new LippedChannelSectionParameters(100.0, 60.0, 50.0, 2.0, SteelId)));
        Assert.False(collidingLips.IsSuccess);
        Assert.Contains(collidingLips.Diagnostics, d => d.Code == GeometryDiagnosticCodes.LipInterference);

        // LippedChannel: lip length <= thickness
        OperationResult<SectionMesh> shortLip = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-lc-short", "Short Lip", new LippedChannelSectionParameters(100.0, 60.0, 2.0, 2.0, SteelId)));
        Assert.False(shortLip.IsSuccess);
        Assert.Contains(shortLip.Diagnostics, d => d.Code == GeometryDiagnosticCodes.InvalidLipLength);

        // LippedChannel: inner corner radius <= 0
        OperationResult<SectionMesh> badInnerR = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-lc-ri", "Bad Ri", new LippedChannelSectionParameters(200.0, 80.0, 20.0, 3.0, SteelId, outerCornerRadiusMm: 2.5, cornerSubdivisions: 4)));
        Assert.False(badInnerR.IsSuccess);
        Assert.Contains(badInnerR.Diagnostics, d => d.Code == GeometryDiagnosticCodes.InvalidInnerCornerRadius);

        // RectangularTube: wall thickness >= B/2
        OperationResult<SectionMesh> thickRect = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-rhs-t", "Thick RHS", new RectangularTubeSectionParameters(10.0, 100.0, 5.0, SteelId)));
        Assert.False(thickRect.IsSuccess);
        Assert.Contains(thickRect.Diagnostics, d => d.Code == GeometryDiagnosticCodes.InvalidWallThickness);
    }

    [Fact]
    public void CustomMesh_RejectsBrokenClosedLoopAndUnweldedSeam()
    {
        // 1. Missing closing edge on declared ClosedSingleLoop
        SectionNode[] openSquareNodes =
        [
            new(1, 0.0, 0.0),
            new(2, 100.0, 0.0),
            new(3, 100.0, 100.0),
            new(4, 0.0, 100.0)
        ];
        SectionStrip[] openSquareStrips =
        [
            new(1, 1, 2, 2.0, SteelId, "s1"),
            new(2, 2, 3, 2.0, SteelId, "s2"),
            new(3, 3, 4, 2.0, SteelId, "s3")
        ];

        OperationResult<SectionMesh> brokenLoop = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "broken-loop",
                "Broken Loop",
                new CustomSectionDefinition(openSquareNodes, openSquareStrips, SectionTopologyKind.ClosedSingleLoop)));

        Assert.False(brokenLoop.IsSuccess);
        Assert.Contains(brokenLoop.Diagnostics, d => d.Code == GeometryDiagnosticCodes.BrokenClosedLoop);

        // 2. Unwelded seam: node 5 duplicates node 1 coordinates instead of closing to node 1
        SectionNode[] unweldedNodes =
        [
            new(1, 0.0, 0.0),
            new(2, 100.0, 0.0),
            new(3, 100.0, 100.0),
            new(4, 0.0, 100.0),
            new(5, 0.0, 0.0)
        ];
        SectionStrip[] unweldedStrips =
        [
            new(1, 1, 2, 2.0, SteelId, "s1"),
            new(2, 2, 3, 2.0, SteelId, "s2"),
            new(3, 3, 4, 2.0, SteelId, "s3"),
            new(4, 4, 5, 2.0, SteelId, "s4")
        ];

        OperationResult<SectionMesh> unwelded = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "unwelded-seam",
                "Unwelded Seam",
                new CustomSectionDefinition(unweldedNodes, unweldedStrips, SectionTopologyKind.ClosedSingleLoop)));

        Assert.False(unwelded.IsSuccess);
        Assert.Contains(unwelded.Diagnostics, d => d.Code == GeometryDiagnosticCodes.CoincidentNodes);
        Assert.Contains(unwelded.Diagnostics, d => d.Code == GeometryDiagnosticCodes.BrokenClosedLoop);
    }

    [Fact]
    public void CustomMesh_RejectsZeroLengthDuplicateEdgeIsolatedAndDisconnectedDefects()
    {
        // Zero-length strip
        OperationResult<SectionMesh> zeroLen = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "zero-len",
                "Zero Length",
                new CustomSectionDefinition(
                    [new(1, 0.0, 0.0), new(2, 1e-13, 0.0), new(3, 50.0, 0.0)],
                    [new(1, 1, 2, 2.0, SteelId, "s1"), new(2, 2, 3, 2.0, SteelId, "s2")])));
        Assert.False(zeroLen.IsSuccess);
        Assert.Contains(zeroLen.Diagnostics, d => d.Code == "MESH_ZERO_LENGTH_STRIP");

        // Duplicate strip edge (reversed direction over same seam nodes)
        OperationResult<SectionMesh> dupEdge = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "dup-edge",
                "Duplicate Edge",
                new CustomSectionDefinition(
                    [new(1, 0.0, 0.0), new(2, 50.0, 0.0), new(3, 50.0, 50.0)],
                    [
                        new(1, 1, 2, 2.0, SteelId, "s1"),
                        new(2, 2, 3, 2.0, SteelId, "s2"),
                        new(3, 2, 1, 2.0, SteelId, "s3")
                    ])));
        Assert.False(dupEdge.IsSuccess);
        Assert.Contains(dupEdge.Diagnostics, d => d.Code == GeometryDiagnosticCodes.DuplicateStripEdge);

        // Isolated node + disconnected component
        OperationResult<SectionMesh> isolated = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "isolated",
                "Isolated Node",
                new CustomSectionDefinition(
                    [new(1, 0.0, 0.0), new(2, 50.0, 0.0), new(3, 100.0, 100.0)],
                    [new(1, 1, 2, 2.0, SteelId, "s1")])));
        Assert.False(isolated.IsSuccess);
        Assert.Contains(isolated.Diagnostics, d => d.Code == GeometryDiagnosticCodes.IsolatedNode);
        Assert.Contains(isolated.Diagnostics, d => d.Code == GeometryDiagnosticCodes.DisconnectedMesh);

        // Disconnected two-piece mesh (no isolated nodes, 2 components)
        OperationResult<SectionMesh> disconnected = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "disconnected",
                "Two Pieces",
                new CustomSectionDefinition(
                    [new(1, 0.0, 0.0), new(2, 50.0, 0.0), new(3, 0.0, 50.0), new(4, 50.0, 50.0)],
                    [new(1, 1, 2, 2.0, SteelId, "s1"), new(2, 3, 4, 2.0, SteelId, "s2")])));
        Assert.False(disconnected.IsSuccess);
        Assert.Contains(disconnected.Diagnostics, d => d.Code == GeometryDiagnosticCodes.DisconnectedMesh);
    }

    [Fact]
    public void CustomMesh_RejectsCrossingTouchingAndOverlappingStrips()
    {
        // 1. Self-intersecting bow-tie (figure-8) closed loop
        SectionNode[] bowTieNodes =
        [
            new(1, 0.0, 0.0),
            new(2, 100.0, 100.0),
            new(3, 100.0, 0.0),
            new(4, 0.0, 100.0)
        ];
        SectionStrip[] bowTieStrips =
        [
            new(1, 1, 2, 2.0, SteelId, "s1"),
            new(2, 2, 3, 2.0, SteelId, "s2"),
            new(3, 3, 4, 2.0, SteelId, "s3"),
            new(4, 4, 1, 2.0, SteelId, "s4")
        ];

        OperationResult<SectionMesh> bowTie = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "bowtie",
                "Crossing Bowtie",
                new CustomSectionDefinition(bowTieNodes, bowTieStrips, SectionTopologyKind.ClosedSingleLoop)));
        Assert.False(bowTie.IsSuccess);
        Assert.Contains(bowTie.Diagnostics, d => d.Code == GeometryDiagnosticCodes.StripIntersection);

        // 2. T-touching node landing on interior of an unsplit strip
        SectionNode[] tTouchNodes =
        [
            new(1, 0.0, 0.0),
            new(2, 100.0, 0.0),
            new(3, 50.0, 0.0),
            new(4, 50.0, 50.0)
        ];
        SectionStrip[] tTouchStrips =
        [
            new(1, 1, 2, 2.0, SteelId, "base"),
            new(2, 3, 4, 2.0, SteelId, "stem")
        ];

        OperationResult<SectionMesh> tTouch = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh("t-touch", "Unsplit T-Touch", new CustomSectionDefinition(tTouchNodes, tTouchStrips)));
        Assert.False(tTouch.IsSuccess);
        Assert.Contains(tTouch.Diagnostics, d => d.Code == GeometryDiagnosticCodes.StripIntersection);

        // 3. Collinear fold-back overlap sharing a node
        SectionNode[] foldNodes =
        [
            new(1, 0.0, 0.0),
            new(2, 100.0, 0.0),
            new(3, 40.0, 0.0)
        ];
        SectionStrip[] foldStrips =
        [
            new(1, 1, 2, 2.0, SteelId, "forward"),
            new(2, 2, 3, 2.0, SteelId, "foldback")
        ];

        OperationResult<SectionMesh> foldBack = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh("foldback", "Foldback Overlap", new CustomSectionDefinition(foldNodes, foldStrips)));
        Assert.False(foldBack.IsSuccess);
        Assert.Contains(foldBack.Diagnostics, d => d.Code == GeometryDiagnosticCodes.OverlappingStrips);
    }

    [Fact]
    public void CustomMesh_RejectsDeclaredTopologyMismatchAndHonorsCancellation()
    {
        // Closed square declared as Open
        SectionNode[] sqNodes = [new(1, 0, 0), new(2, 50, 0), new(3, 50, 50), new(4, 0, 50)];
        SectionStrip[] sqStrips =
        [
            new(1, 1, 2, 2, SteelId, "s1"),
            new(2, 2, 3, 2, SteelId, "s2"),
            new(3, 3, 4, 2, SteelId, "s3"),
            new(4, 4, 1, 2, SteelId, "s4")
        ];

        OperationResult<SectionMesh> mismatch = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromCustomMesh(
                "mismatch",
                "Declared Open Actually Closed",
                new CustomSectionDefinition(sqNodes, sqStrips, SectionTopologyKind.Open)));
        Assert.False(mismatch.IsSuccess);
        Assert.Contains(mismatch.Diagnostics, d => d.Code == GeometryDiagnosticCodes.TopologyMismatch);

        // Pre-cancelled token
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var st170Def = SectionDefinition.FromPreset(
            "cancelled-st170",
            "Cancelled ST170",
            RoundedCornerSquareTubeParameters.CreateStandardSt170(40, SteelId));

        OperationResult<SectionMesh> cancelled = SectionMeshBuilder.BuildMesh(st170Def, cts.Token);
        Assert.False(cancelled.IsSuccess);
        Assert.Equal(ExecutionStatus.Cancelled, cancelled.Status);
        Assert.Null(cancelled.Value);
        Assert.Contains(cancelled.Diagnostics, d => d.Code == GeometryDiagnosticCodes.Cancelled);
    }
}
