using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Xunit;

namespace Animusphere.Cufsm.Tests.D;

public sealed class PresetSectionGeometryTests
{
    private const string SteelId = "steel-default";

    [Fact]
    public void St170_All41Thicknesses_SatisfyConcentricOffsetSeamClosureAndAnalyticalGeometry()
    {
        const int straightSubdivisions = 8;
        const int cornerSubdivisions = 8;
        const int expectedCount = 4 * (straightSubdivisions + cornerSubdivisions);

        var seenThicknesses = new HashSet<double>();

        for (int tenths = 20; tenths <= 60; tenths++)
        {
            double expectedT = tenths / 10.0;
            Assert.True(seenThicknesses.Add(expectedT), $"Duplicate ST170 thickness {expectedT} mm.");

            RoundedCornerSquareTubeParameters parameters = RoundedCornerSquareTubeParameters.CreateStandardSt170(
                thicknessTenthsMm: tenths,
                materialId: SteelId,
                straightSubdivisions: straightSubdivisions,
                cornerSubdivisions: cornerSubdivisions);

            SectionDefinition def = SectionDefinition.FromPreset(
                id: $"st170-t{tenths}",
                name: $"ST170x170x{expectedT:0.0} R40",
                presetParameters: parameters);

            OperationResult<SectionMesh> result = SectionMeshBuilder.BuildMesh(def);

            Assert.True(result.IsSuccess, $"ST170 t={expectedT:0.0} mm failed: {FormatDiagnostics(result.Diagnostics)}");
            Assert.Empty(result.Diagnostics);

            SectionMesh mesh = result.Value!;
            Assert.Equal(SectionGeometrySourceKind.PresetTemplate, mesh.SourceKind);
            Assert.Equal(SectionTopologyKind.ClosedSingleLoop, mesh.TopologyKind);
            Assert.Equal(expectedCount, mesh.Nodes.Count);
            Assert.Equal(expectedCount, mesh.Strips.Count);
            Assert.Equal(4 * cornerSubdivisions, mesh.CornerStripIds.Count);
            Assert.False(string.IsNullOrWhiteSpace(mesh.ContentHash));

            // Seam closure: last strip closes directly back to first node without duplicate node or edge.
            Assert.Equal(mesh.Nodes[0].Id, mesh.Strips[^1].EndNodeId);
            Assert.Equal(mesh.Nodes[^1].Id, mesh.Strips[^1].StartNodeId);
            for (int i = 0; i < mesh.Strips.Count; i++)
            {
                SectionStrip strip = mesh.Strips[i];
                Assert.Equal(expectedT, strip.ThicknessMm, precision: 12);
                Assert.Equal(SteelId, strip.MaterialId);
                Assert.Equal(mesh.Nodes[i].Id, strip.StartNodeId);
                Assert.Equal(mesh.Nodes[(i + 1) % mesh.Nodes.Count].Id, strip.EndNodeId);
            }

            // Concentric offset verification: midline side = 170 - t, midline corner radius = 40 - t/2.
            double expectedSideMidline = 170.0 - expectedT;
            double expectedHalfSide = 0.5 * expectedSideMidline;
            double expectedCornerMidlineRadius = 40.0 - (0.5 * expectedT);
            double expectedFlatLength = 90.0; // 170 - 2 * 40 for every thickness under concentric assumption.

            SectionMeshTopologyReport report = SectionGeometryValidator.Analyze(mesh);
            Assert.False(report.HasErrors);
            Assert.Equal(SectionTopologyKind.ClosedSingleLoop, report.DetectedTopology);
            Assert.Equal(1, report.ConnectedComponentCount);
            Assert.Equal(1, report.CycleRank);
            Assert.True(report.IsConsistentlyOriented);
            Assert.True(report.IsCounterClockwise);

            Assert.Equal(-expectedHalfSide, report.BoundingBoxMinXMm, precision: 12);
            Assert.Equal(expectedHalfSide, report.BoundingBoxMaxXMm, precision: 12);
            Assert.Equal(-expectedHalfSide, report.BoundingBoxMinZMm, precision: 12);
            Assert.Equal(expectedHalfSide, report.BoundingBoxMaxZMm, precision: 12);

            // Region grouping: 4 flat walls of 90 mm each + 4 curved corners.
            SectionMeshGrouping grouping = SectionMeshGrouping.FromMesh(mesh);
            Assert.Equal(8, grouping.Groups.Count);
            Assert.Equal(4, grouping.StraightGroups.Count);
            Assert.Equal(4, grouping.CornerGroups.Count);
            Assert.Equal(4 * straightSubdivisions, grouping.StraightStripIds.Count);
            Assert.Equal(4 * cornerSubdivisions, grouping.CornerStripIds.Count);
            Assert.Equal(mesh.CornerStripIds, grouping.CornerStripIds);

            foreach (SectionRegionGroup flatGroup in grouping.StraightGroups)
            {
                Assert.Equal(SectionRegionKind.Flat, flatGroup.RegionKind);
                Assert.Equal(straightSubdivisions, flatGroup.StripIds.Count);
                Assert.Equal(expectedFlatLength, flatGroup.TotalLengthMm, precision: 11);
            }

            double expectedCornerChord = 2.0 * expectedCornerMidlineRadius * Math.Sin(Math.PI / (4.0 * cornerSubdivisions));
            double expectedCornerGroupLength = cornerSubdivisions * expectedCornerChord;

            foreach (SectionRegionGroup cornerGroup in grouping.CornerGroups)
            {
                Assert.Equal(SectionRegionKind.Corner, cornerGroup.RegionKind);
                Assert.Equal(cornerSubdivisions, cornerGroup.StripIds.Count);
                Assert.Equal(expectedCornerGroupLength, cornerGroup.TotalLengthMm, precision: 11);

                // Every corner node must lie on the concentric circle of radius (40 - t/2) around (+/-45, +/-45).
                (double cx, double cz) = cornerGroup.RegionId switch
                {
                    "corner-bottom-right" => (45.0, -45.0),
                    "corner-top-right" => (45.0, 45.0),
                    "corner-top-left" => (-45.0, 45.0),
                    "corner-bottom-left" => (-45.0, -45.0),
                    _ => throw new InvalidOperationException($"Unexpected corner region '{cornerGroup.RegionId}'.")
                };

                foreach (int stripIdx in cornerGroup.StripIndices)
                {
                    SectionStrip strip = mesh.Strips[stripIdx];
                    SectionNode start = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
                    SectionNode end = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
                    Assert.Equal(expectedCornerMidlineRadius, double.Hypot(start.XMm - cx, start.ZMm - cz), precision: 11);
                    Assert.Equal(expectedCornerMidlineRadius, double.Hypot(end.XMm - cx, end.ZMm - cz), precision: 11);
                    Assert.Equal(expectedCornerChord, double.Hypot(end.XMm - start.XMm, end.ZMm - start.ZMm), precision: 11);
                }
            }

            // Analytical solid area identity for concentric constant-thickness rounded square tube:
            // t * (360 + 2*pi*(40 - t/2)) == outerArea - innerArea.
            double exactMidlinePerimeter = (4.0 * expectedFlatLength) + (2.0 * Math.PI * expectedCornerMidlineRadius);
            double outerSolidArea = (170.0 * 170.0) - ((4.0 - Math.PI) * 40.0 * 40.0);
            double innerSide = 170.0 - (2.0 * expectedT);
            double innerRadius = 40.0 - expectedT;
            double innerCavityArea = (innerSide * innerSide) - ((4.0 - Math.PI) * innerRadius * innerRadius);
            Assert.Equal(outerSolidArea - innerCavityArea, expectedT * exactMidlinePerimeter, tolerance: 1e-9);

            // Discretized chord perimeter must closely approximate exact midline perimeter from below.
            Assert.True(grouping.TotalMidlineLengthMm < exactMidlinePerimeter);
            Assert.Equal(
                (4.0 * expectedFlatLength) + (4.0 * expectedCornerGroupLength),
                grouping.TotalMidlineLengthMm,
                precision: 11);

            // Exact 4-fold rotational symmetry: rotating any node by +90 deg maps onto another node.
            int quarterStep = expectedCount / 4;
            for (int i = 0; i < expectedCount; i++)
            {
                SectionNode a = mesh.Nodes[i];
                SectionNode b = mesh.Nodes[(i + quarterStep) % expectedCount];
                Assert.Equal(-a.ZMm, b.XMm, precision: 11);
                Assert.Equal(a.XMm, b.ZMm, precision: 11);
            }
        }

        Assert.Equal(41, seenThicknesses.Count);
    }

    [Fact]
    public void CornerRadiusBasis_OuterAndMidlineYieldIdenticalMeshesAndMatchRectangularTube()
    {
        const double t = 4.0;
        const double outerR = 40.0;
        const double midlineR = outerR - (0.5 * t);

        var st170Outer = SectionDefinition.FromPreset(
            "tube-170",
            "ST170 Outer Basis",
            new RoundedCornerSquareTubeParameters(170.0, outerR, t, SteelId, CornerRadiusBasis.OuterRadius, 6, 8));

        var st170Midline = SectionDefinition.FromPreset(
            "tube-170",
            "ST170 Midline Basis",
            new RoundedCornerSquareTubeParameters(170.0, midlineR, t, SteelId, CornerRadiusBasis.MidlineRadius, 6, 8));

        var rectOuter = SectionDefinition.FromPreset(
            "tube-170",
            "RectTube Outer Basis",
            new RectangularTubeSectionParameters(170.0, 170.0, t, SteelId, outerR, CornerRadiusBasis.OuterRadius, 6, 8));

        var rectMidline = SectionDefinition.FromPreset(
            "tube-170",
            "RectTube Midline Basis",
            new RectangularTubeSectionParameters(170.0, 170.0, t, SteelId, midlineR, CornerRadiusBasis.MidlineRadius, 6, 8));

        SectionMesh m1 = SectionMeshBuilder.BuildMesh(st170Outer).Value!;
        SectionMesh m2 = SectionMeshBuilder.BuildMesh(st170Midline).Value!;
        SectionMesh m3 = SectionMeshBuilder.BuildMesh(rectOuter).Value!;
        SectionMesh m4 = SectionMeshBuilder.BuildMesh(rectMidline).Value!;

        Assert.Equal(m1.ContentHash, m2.ContentHash);
        Assert.Equal(m1.ContentHash, m3.ContentHash);
        Assert.Equal(m1.ContentHash, m4.ContentHash);
        Assert.Equal(m1.Nodes.Count, m4.Nodes.Count);
        Assert.Equal(m1.Strips.Count, m4.Strips.Count);
    }

    [Fact]
    public void ChannelPreset_SharpAndRounded_ProduceExpectedMidlineAndRegionGroups()
    {
        // Sharp C-channel: H = 200, B = 80, t = 2 -> Hm = 198, Bm = 79
        var sharpDef = SectionDefinition.FromPreset(
            "c-sharp",
            "Channel Sharp",
            new ChannelSectionParameters(200.0, 80.0, 2.0, SteelId, outerCornerRadiusMm: 0.0, straightSubdivisions: 4, cornerSubdivisions: 0));

        OperationResult<SectionMesh> sharpResult = SectionMeshBuilder.BuildMesh(sharpDef);
        Assert.True(sharpResult.IsSuccess, FormatDiagnostics(sharpResult.Diagnostics));
        Assert.Empty(sharpResult.Diagnostics);

        SectionMesh sharpMesh = sharpResult.Value!;
        Assert.Equal(SectionTopologyKind.Open, sharpMesh.TopologyKind);
        Assert.Equal(13, sharpMesh.Nodes.Count);
        Assert.Equal(12, sharpMesh.Strips.Count);
        Assert.Empty(sharpMesh.CornerStripIds);

        SectionMeshGrouping sharpGroups = SectionMeshGrouping.FromMesh(sharpMesh);
        Assert.Equal(3, sharpGroups.StraightGroups.Count);
        Assert.Empty(sharpGroups.CornerGroups);
        Assert.Equal(79.0, sharpGroups.StraightGroups[0].TotalLengthMm, precision: 11);
        Assert.Equal(198.0, sharpGroups.StraightGroups[1].TotalLengthMm, precision: 11);
        Assert.Equal(79.0, sharpGroups.StraightGroups[2].TotalLengthMm, precision: 11);
        Assert.Equal(SectionRegionKind.Flange, sharpGroups.StraightGroups[0].RegionKind);
        Assert.Equal(SectionRegionKind.Web, sharpGroups.StraightGroups[1].RegionKind);
        Assert.Equal(SectionRegionKind.Flange, sharpGroups.StraightGroups[2].RegionKind);

        // Rounded C-channel: H = 200, B = 80, t = 2, Ro = 6 -> Rm = 5, flangeFlat = 74, webFlat = 188
        var roundedDef = SectionDefinition.FromPreset(
            "c-rounded",
            "Channel Rounded",
            new ChannelSectionParameters(200.0, 80.0, 2.0, SteelId, outerCornerRadiusMm: 6.0, straightSubdivisions: 4, cornerSubdivisions: 6));

        OperationResult<SectionMesh> roundedResult = SectionMeshBuilder.BuildMesh(roundedDef);
        Assert.True(roundedResult.IsSuccess, FormatDiagnostics(roundedResult.Diagnostics));
        Assert.Empty(roundedResult.Diagnostics);

        SectionMesh roundedMesh = roundedResult.Value!;
        Assert.Equal(SectionTopologyKind.Open, roundedMesh.TopologyKind);
        Assert.Equal((3 * 4) + (2 * 6) + 1, roundedMesh.Nodes.Count);
        Assert.Equal((3 * 4) + (2 * 6), roundedMesh.Strips.Count);
        Assert.Equal(12, roundedMesh.CornerStripIds.Count);

        SectionMeshTopologyReport report = SectionGeometryValidator.Analyze(roundedMesh);
        Assert.True(report.IsConsistentlyOriented);
        Assert.Equal(0.0, report.BoundingBoxMinXMm, precision: 12);
        Assert.Equal(79.0, report.BoundingBoxMaxXMm, precision: 12);
        Assert.Equal(-99.0, report.BoundingBoxMinZMm, precision: 12);
        Assert.Equal(99.0, report.BoundingBoxMaxZMm, precision: 12);

        SectionMeshGrouping roundedGroups = SectionMeshGrouping.FromMesh(roundedMesh);
        Assert.Equal(3, roundedGroups.StraightGroups.Count);
        Assert.Equal(2, roundedGroups.CornerGroups.Count);
        Assert.Equal(74.0, roundedGroups.StraightGroups[0].TotalLengthMm, precision: 11);
        Assert.Equal(188.0, roundedGroups.StraightGroups[1].TotalLengthMm, precision: 11);
        Assert.Equal(74.0, roundedGroups.StraightGroups[2].TotalLengthMm, precision: 11);

        double expectedCornerLength = 6 * (2.0 * 5.0 * Math.Sin(Math.PI / 24.0));
        Assert.All(roundedGroups.CornerGroups, g => Assert.Equal(expectedCornerLength, g.TotalLengthMm, precision: 11));

        // Vertical reflection symmetry about z = 0
        for (int i = 0; i < roundedMesh.Nodes.Count; i++)
        {
            SectionNode a = roundedMesh.Nodes[i];
            SectionNode b = roundedMesh.Nodes[roundedMesh.Nodes.Count - 1 - i];
            Assert.Equal(a.XMm, b.XMm, precision: 11);
            Assert.Equal(-a.ZMm, b.ZMm, precision: 11);
        }
    }

    [Fact]
    public void LippedChannelPreset_SharpAndRounded_ProduceExpectedMidlineLipGapAndRegionGroups()
    {
        // Sharp Lipped Channel: H = 200, B = 75, D = 20, t = 2 -> Hm = 198, Bm = 73, Dm = 19
        var sharpDef = SectionDefinition.FromPreset(
            "lc-sharp",
            "Lipped Channel Sharp",
            new LippedChannelSectionParameters(200.0, 75.0, 20.0, 2.0, SteelId, outerCornerRadiusMm: 0.0, straightSubdivisions: 3, cornerSubdivisions: 0));

        OperationResult<SectionMesh> sharpResult = SectionMeshBuilder.BuildMesh(sharpDef);
        Assert.True(sharpResult.IsSuccess, FormatDiagnostics(sharpResult.Diagnostics));
        SectionMesh sharpMesh = sharpResult.Value!;
        Assert.Equal(SectionTopologyKind.Open, sharpMesh.TopologyKind);
        Assert.Equal(16, sharpMesh.Nodes.Count);
        Assert.Equal(15, sharpMesh.Strips.Count);
        Assert.Empty(sharpMesh.CornerStripIds);

        // Verify lip tip coordinates and lip gap = H - 2D = 160 mm
        Assert.Equal(73.0, sharpMesh.Nodes[0].XMm, precision: 12);
        Assert.Equal(-80.0, sharpMesh.Nodes[0].ZMm, precision: 12);
        Assert.Equal(73.0, sharpMesh.Nodes[^1].XMm, precision: 12);
        Assert.Equal(80.0, sharpMesh.Nodes[^1].ZMm, precision: 12);

        // Rounded Lipped Channel: Ro = 5 -> Rm = 4, lipFlat = 15, flangeFlat = 65, webFlat = 190
        var roundedDef = SectionDefinition.FromPreset(
            "lc-rounded",
            "Lipped Channel Rounded",
            new LippedChannelSectionParameters(200.0, 75.0, 20.0, 2.0, SteelId, outerCornerRadiusMm: 5.0, straightSubdivisions: 4, cornerSubdivisions: 4));

        OperationResult<SectionMesh> roundedResult = SectionMeshBuilder.BuildMesh(roundedDef);
        Assert.True(roundedResult.IsSuccess, FormatDiagnostics(roundedResult.Diagnostics));
        Assert.Empty(roundedResult.Diagnostics);

        SectionMesh roundedMesh = roundedResult.Value!;
        Assert.Equal((5 * 4) + (4 * 4) + 1, roundedMesh.Nodes.Count);
        Assert.Equal((5 * 4) + (4 * 4), roundedMesh.Strips.Count);
        Assert.Equal(16, roundedMesh.CornerStripIds.Count);

        SectionMeshGrouping groups = SectionMeshGrouping.FromMesh(roundedMesh);
        Assert.Equal(5, groups.StraightGroups.Count);
        Assert.Equal(4, groups.CornerGroups.Count);
        Assert.Equal(SectionRegionKind.Lip, groups.StraightGroups[0].RegionKind);
        Assert.Equal(SectionRegionKind.Flange, groups.StraightGroups[1].RegionKind);
        Assert.Equal(SectionRegionKind.Web, groups.StraightGroups[2].RegionKind);
        Assert.Equal(SectionRegionKind.Flange, groups.StraightGroups[3].RegionKind);
        Assert.Equal(SectionRegionKind.Lip, groups.StraightGroups[4].RegionKind);

        Assert.Equal(15.0, groups.StraightGroups[0].TotalLengthMm, precision: 11);
        Assert.Equal(65.0, groups.StraightGroups[1].TotalLengthMm, precision: 11);
        Assert.Equal(190.0, groups.StraightGroups[2].TotalLengthMm, precision: 11);
        Assert.Equal(65.0, groups.StraightGroups[3].TotalLengthMm, precision: 11);
        Assert.Equal(15.0, groups.StraightGroups[4].TotalLengthMm, precision: 11);

        // Symmetry about z = 0
        for (int i = 0; i < roundedMesh.Nodes.Count; i++)
        {
            SectionNode a = roundedMesh.Nodes[i];
            SectionNode b = roundedMesh.Nodes[roundedMesh.Nodes.Count - 1 - i];
            Assert.Equal(a.XMm, b.XMm, precision: 11);
            Assert.Equal(-a.ZMm, b.ZMm, precision: 11);
        }
    }

    [Fact]
    public void RectangularTubePreset_SharpAndRounded_CloseLoopWithExpectedDimensions()
    {
        var sharpDef = SectionDefinition.FromPreset(
            "rhs-sharp",
            "RHS Sharp 120x200x4",
            new RectangularTubeSectionParameters(120.0, 200.0, 4.0, SteelId, cornerRadiusMm: 0.0, straightSubdivisions: 5, cornerSubdivisions: 0));

        SectionMesh sharp = SectionMeshBuilder.BuildMesh(sharpDef).Value!;
        Assert.Equal(SectionTopologyKind.ClosedSingleLoop, sharp.TopologyKind);
        Assert.Equal(20, sharp.Nodes.Count);
        Assert.Equal(20, sharp.Strips.Count);
        Assert.Empty(sharp.CornerStripIds);

        SectionMeshTopologyReport sharpReport = SectionGeometryValidator.Analyze(sharp);
        Assert.True(sharpReport.IsConsistentlyOriented);
        Assert.True(sharpReport.IsCounterClockwise);
        Assert.Equal(116.0 * 196.0, sharpReport.SignedLoopAreaMm2!.Value, tolerance: 1e-9);

        // Rounded RHS: B=120, H=200, t=4, Ro=12 -> Rm=10, flatX=96, flatZ=176
        var roundedDef = SectionDefinition.FromPreset(
            "rhs-rounded",
            "RHS Rounded 120x200x4 R12",
            new RectangularTubeSectionParameters(120.0, 200.0, 4.0, SteelId, cornerRadiusMm: 12.0, CornerRadiusBasis.OuterRadius, straightSubdivisions: 6, cornerSubdivisions: 5));

        SectionMesh rounded = SectionMeshBuilder.BuildMesh(roundedDef).Value!;
        Assert.Equal(SectionTopologyKind.ClosedSingleLoop, rounded.TopologyKind);
        Assert.Equal(44, rounded.Nodes.Count);
        Assert.Equal(44, rounded.Strips.Count);
        Assert.Equal(20, rounded.CornerStripIds.Count);

        SectionMeshGrouping groups = SectionMeshGrouping.FromMesh(rounded);
        Assert.Equal(96.0, groups.StraightGroups[0].TotalLengthMm, precision: 11);
        Assert.Equal(176.0, groups.StraightGroups[1].TotalLengthMm, precision: 11);
        Assert.Equal(96.0, groups.StraightGroups[2].TotalLengthMm, precision: 11);
        Assert.Equal(176.0, groups.StraightGroups[3].TotalLengthMm, precision: 11);
    }

    [Fact]
    public void MeshRefinement_StraightAndCornerRefineIndependentlyWithQuadraticArcConvergence()
    {
        // 1. Refine straight subdivisions only (2 -> 4 -> 8 -> 16) with fixed cornerSubdivisions = 4 on ST170 t=4.0
        int[] straightLevels = [2, 4, 8, 16];
        double? baselineCornerLength = null;
        double? baselineArea = null;

        foreach (int ns in straightLevels)
        {
            var def = SectionDefinition.FromPreset(
                "st170-refine-straight",
                "ST170 Straight Refinement",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(40, SteelId, straightSubdivisions: ns, cornerSubdivisions: 4));

            SectionMesh mesh = SectionMeshBuilder.BuildMesh(def).Value!;
            SectionMeshGrouping grouping = SectionMeshGrouping.FromMesh(mesh);
            SectionMeshTopologyReport report = SectionGeometryValidator.Analyze(mesh);

            Assert.Equal(4 * ns, grouping.StraightStripIds.Count);
            Assert.Equal(16, grouping.CornerStripIds.Count);
            Assert.Equal(360.0, grouping.TotalStraightLengthMm, precision: 11);

            if (baselineCornerLength is null)
            {
                baselineCornerLength = grouping.TotalCornerChordLengthMm;
                baselineArea = report.SignedLoopAreaMm2!.Value;
            }
            else
            {
                Assert.Equal(baselineCornerLength.Value, grouping.TotalCornerChordLengthMm, tolerance: 1e-11);
                Assert.Equal(baselineArea!.Value, report.SignedLoopAreaMm2!.Value, tolerance: 1e-9);
            }
        }

        // 2. Refine corner subdivisions only (2 -> 4 -> 8 -> 16 -> 32) with fixed straightSubdivisions = 4
        double exactRm = 40.0 - 2.0; // 38 mm
        double exactArcPerimeter = 2.0 * Math.PI * exactRm;
        double exactEnclosedArea = (166.0 * 166.0) - ((4.0 - Math.PI) * exactRm * exactRm);

        int[] cornerLevels = [2, 4, 8, 16, 32];
        double prevPerimErr = double.PositiveInfinity;
        double prevAreaErr = double.PositiveInfinity;

        foreach (int nc in cornerLevels)
        {
            var def = SectionDefinition.FromPreset(
                "st170-refine-corner",
                "ST170 Corner Refinement",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(40, SteelId, straightSubdivisions: 4, cornerSubdivisions: nc));

            SectionMesh mesh = SectionMeshBuilder.BuildMesh(def).Value!;
            SectionMeshGrouping grouping = SectionMeshGrouping.FromMesh(mesh);
            SectionMeshTopologyReport report = SectionGeometryValidator.Analyze(mesh);

            Assert.Equal(16, grouping.StraightStripIds.Count);
            Assert.Equal(4 * nc, grouping.CornerStripIds.Count);
            Assert.Equal(360.0, grouping.TotalStraightLengthMm, precision: 11);

            double perimErr = exactArcPerimeter - grouping.TotalCornerChordLengthMm;
            double areaErr = exactEnclosedArea - report.SignedLoopAreaMm2!.Value;

            Assert.True(perimErr > 0.0, "Inscribed chord perimeter should converge from below.");
            Assert.True(areaErr > 0.0, "Inscribed polygon area should converge from below.");

            if (double.IsFinite(prevPerimErr))
            {
                // Doubling corner subdivisions reduces chord error by ~4x (O(1/nc^2)).
                double perimRatio = prevPerimErr / perimErr;
                double areaRatio = prevAreaErr / areaErr;
                Assert.InRange(perimRatio, 3.8, 4.2);
                Assert.InRange(areaRatio, 3.8, 4.2);
            }

            prevPerimErr = perimErr;
            prevAreaErr = areaErr;
        }
    }

    [Fact]
    public void AllFourPresets_SupportIndependentStraightAndCornerRefinement()
    {
        // Channel: 3 straight regions, 2 corner regions
        SectionMesh cCoarse = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("c1", "C", new ChannelSectionParameters(200, 80, 2, SteelId, 6, 3, 2))).Value!;
        SectionMesh cFineStraight = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("c2", "C", new ChannelSectionParameters(200, 80, 2, SteelId, 6, 9, 2))).Value!;
        SectionMesh cFineCorner = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("c3", "C", new ChannelSectionParameters(200, 80, 2, SteelId, 6, 3, 8))).Value!;

        SectionMeshGrouping cCoarseG = SectionMeshGrouping.FromMesh(cCoarse);
        SectionMeshGrouping cFineStraightG = SectionMeshGrouping.FromMesh(cFineStraight);
        SectionMeshGrouping cFineCornerG = SectionMeshGrouping.FromMesh(cFineCorner);

        Assert.Equal(9, cCoarseG.StraightStripIds.Count);
        Assert.Equal(4, cCoarseG.CornerStripIds.Count);
        Assert.Equal(27, cFineStraightG.StraightStripIds.Count);
        Assert.Equal(4, cFineStraightG.CornerStripIds.Count);
        Assert.Equal(cCoarseG.TotalStraightLengthMm, cFineStraightG.TotalStraightLengthMm, tolerance: 1e-11);
        Assert.Equal(cCoarseG.TotalCornerChordLengthMm, cFineStraightG.TotalCornerChordLengthMm, tolerance: 1e-11);
        Assert.Equal(9, cFineCornerG.StraightStripIds.Count);
        Assert.Equal(16, cFineCornerG.CornerStripIds.Count);
        Assert.Equal(cCoarseG.TotalStraightLengthMm, cFineCornerG.TotalStraightLengthMm, tolerance: 1e-11);
        Assert.True(cFineCornerG.TotalCornerChordLengthMm > cCoarseG.TotalCornerChordLengthMm);

        // LippedChannel: 5 straight regions, 4 corner regions
        SectionMesh lcCoarse = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("lc1", "LC", new LippedChannelSectionParameters(200, 75, 20, 2, SteelId, 5, 2, 2))).Value!;
        SectionMesh lcFine = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("lc2", "LC", new LippedChannelSectionParameters(200, 75, 20, 2, SteelId, 5, 6, 6))).Value!;
        SectionMeshGrouping lcCoarseG = SectionMeshGrouping.FromMesh(lcCoarse);
        SectionMeshGrouping lcFineG = SectionMeshGrouping.FromMesh(lcFine);
        Assert.Equal(10, lcCoarseG.StraightStripIds.Count);
        Assert.Equal(8, lcCoarseG.CornerStripIds.Count);
        Assert.Equal(30, lcFineG.StraightStripIds.Count);
        Assert.Equal(24, lcFineG.CornerStripIds.Count);
        Assert.Equal(lcCoarseG.TotalStraightLengthMm, lcFineG.TotalStraightLengthMm, tolerance: 1e-11);
        Assert.True(lcFineG.TotalCornerChordLengthMm > lcCoarseG.TotalCornerChordLengthMm);

        // RectangularTube: 4 straight regions, 4 corner regions
        SectionMesh rCoarse = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("r1", "R", new RectangularTubeSectionParameters(120, 200, 4, SteelId, 12, CornerRadiusBasis.OuterRadius, 3, 2))).Value!;
        SectionMesh rFine = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("r2", "R", new RectangularTubeSectionParameters(120, 200, 4, SteelId, 12, CornerRadiusBasis.OuterRadius, 9, 8))).Value!;
        SectionMeshGrouping rCoarseG = SectionMeshGrouping.FromMesh(rCoarse);
        SectionMeshGrouping rFineG = SectionMeshGrouping.FromMesh(rFine);
        Assert.Equal(12, rCoarseG.StraightStripIds.Count);
        Assert.Equal(8, rCoarseG.CornerStripIds.Count);
        Assert.Equal(36, rFineG.StraightStripIds.Count);
        Assert.Equal(32, rFineG.CornerStripIds.Count);
        Assert.Equal(rCoarseG.TotalStraightLengthMm, rFineG.TotalStraightLengthMm, tolerance: 1e-11);
        Assert.True(rFineG.TotalCornerChordLengthMm > rCoarseG.TotalCornerChordLengthMm);
    }

    [Fact]
    public void PresetGeneration_IsDeterministicAcrossRepeatedInvocations()
    {
        PresetSectionParameters[] presets =
        [
            new ChannelSectionParameters(180.0, 60.0, 2.0, SteelId, 5.0, 4, 4),
            new LippedChannelSectionParameters(200.0, 75.0, 20.0, 2.0, SteelId, 5.0, 4, 4),
            new RectangularTubeSectionParameters(120.0, 180.0, 4.0, SteelId, 10.0, CornerRadiusBasis.OuterRadius, 4, 4),
            RoundedCornerSquareTubeParameters.CreateStandardSt170(35, SteelId, 8, 8)
        ];

        for (int i = 0; i < presets.Length; i++)
        {
            SectionDefinition def = SectionDefinition.FromPreset($"det-{i}", $"Determinism {i}", presets[i]);
            SectionMesh first = SectionMeshBuilder.BuildMesh(def).Value!;
            SectionMesh second = SectionMeshBuilder.BuildMesh(def).Value!;

            Assert.Equal(first.ContentHash, second.ContentHash);
            Assert.Equal(first.Nodes, second.Nodes);
            Assert.Equal(first.Strips, second.Strips);
        }
    }

    private static string FormatDiagnostics(IReadOnlyList<Diagnostic> diagnostics)
        => string.Join("; ", diagnostics.Select(d => $"{d.Code}({d.Severity}): {d.Reason}"));
}
