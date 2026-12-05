using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.E;

public sealed class SectionPropertiesInvarianceAndTopologyTests
{
    private static readonly (double Xi, double Weight)[] Gauss3 =
    [
        (0.5 * (1.0 - Math.Sqrt(3.0 / 5.0)), 5.0 / 18.0),
        (0.5, 8.0 / 18.0),
        (0.5 * (1.0 + Math.Sqrt(3.0 / 5.0)), 5.0 / 18.0)
    ];

    [Fact]
    public void ClosedSingleLoop_VariableThickness_ShuffledAndPartiallyReversed_MatchesAnalyticalBredtAndQuadrature()
    {
        // Rectangular closed tube: midline width B = 120 mm, height H = 200 mm
        // Top/bottom flange thickness tf = 5 mm, left/right web thickness tw = 3 mm
        // Shuffled strip order, arbitrary non-contiguous IDs, and one reversed strip.
        SectionNode[] nodes =
        [
            new(101, -60.0, -100.0),
            new(205, 60.0, -100.0),
            new(309, 60.0, 100.0),
            new(413, -60.0, 100.0)
        ];

        SectionStrip[] strips =
        [
            new(50, 309, 413, 5.0, "S", "top"),    // CCW
            new(10, 205, 101, 5.0, "S", "bottom"), // REVERSED (CW)
            new(30, 413, 101, 3.0, "S", "left"),   // CCW
            new(20, 205, 309, 3.0, "S", "right")   // CCW
        ];

        var mesh = new SectionMesh("var-t-box", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.ClosedSingleLoop, nodes, strips);
        OperationResult<SectionPropertiesResult> result = SectionPropertiesCalculator.ComputeProperties(mesh);

        Assert.True(result.IsSuccess);
        SectionPropertiesResult props = result.Value!;

        // Analytical midline values:
        double expectedArea = (2.0 * 120.0 * 5.0) + (2.0 * 200.0 * 3.0); // 1200 + 1200 = 2400 mm^2
        double expectedIxx = (2.0 * (120.0 * 5.0) * 100.0 * 100.0) + (2.0 * (3.0 * Math.Pow(200.0, 3) / 12.0));
        double expectedIzz = (2.0 * (200.0 * 3.0) * 60.0 * 60.0) + (2.0 * (5.0 * Math.Pow(120.0, 3) / 12.0));
        double enclosedArea = 120.0 * 200.0; // 24000 mm^2
        double dsOverT = (2.0 * 120.0 / 5.0) + (2.0 * 200.0 / 3.0);
        double expectedJ = (4.0 * enclosedArea * enclosedArea) / dsOverT;

        FrozenFixtureBenchmarkTests.AssertRelClose(expectedArea, props.AreaMm2, 1e-14);
        Assert.Equal(0.0, props.CentroidXMm, precision: 12);
        Assert.Equal(0.0, props.CentroidZMm, precision: 12);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedIxx, props.IxxMm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedIzz, props.IzzMm4, 1e-14);
        Assert.Equal(0.0, props.IxzMm4, precision: 12);
        Assert.True(props.PrincipalAxisAngleRad.IsAvailable);
        Assert.Equal(0.0, props.PrincipalAxisAngleRad.Value!.Value, precision: 12);
        Assert.True(props.TorsionConstantJMm4.IsAvailable);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedJ, props.TorsionConstantJMm4.Value!.Value, 1e-14);

        // Closed-section Cw and shear center MUST remain Unavailable.
        Assert.False(props.WarpingConstantCwMm6.IsAvailable);
        Assert.False(props.ShearCenterXMm.IsAvailable);
        Assert.False(props.ShearCenterZMm.IsAvailable);
        Assert.Contains(props.Diagnostics, d => d.Code == GeometryDiagnosticCodes.NonUniformStripOrientation);

        VerifyAgainstGaussQuadrature(mesh, props);
    }

    [Fact]
    public void OpenBranchedTree_DoublySymmetricISection_MatchesAnalyticalVlasovCwAndShearCenter()
    {
        // Doubly symmetric I-section: flange width b = 100 mm, midline web height h = 200 mm, tf = 6 mm, tw = 4 mm.
        // Midline analytical properties:
        // A = 2*b*tf + h*tw = 1200 + 800 = 2000 mm^2
        // Ixx = 2*b*tf*(h/2)^2 + tw*h^3/12
        // Izz = 2*(tf*b^3/12)
        // J = (2*b*tf^3 + h*tw^3)/3
        // Shear center = (0, 0), Cw = (Izz * h^2) / 4 = tf * b^3 * h^2 / 24
        double b = 100.0;
        double h = 200.0;
        double tf = 6.0;
        double tw = 4.0;

        SectionNode[] nodes =
        [
            new(1, -b / 2.0, -h / 2.0),
            new(2, 0.0, -h / 2.0),
            new(3, b / 2.0, -h / 2.0),
            new(4, 0.0, h / 2.0),
            new(5, -b / 2.0, h / 2.0),
            new(6, b / 2.0, h / 2.0)
        ];

        SectionStrip[] strips =
        [
            new(1, 1, 2, tf, "S", "bot-left"),
            new(2, 2, 3, tf, "S", "bot-right"),
            new(3, 2, 4, tw, "S", "web"),
            new(4, 4, 5, tf, "S", "top-left"),
            new(5, 4, 6, tf, "S", "top-right")
        ];

        var mesh = new SectionMesh("i-section", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Branched, nodes, strips);
        OperationResult<SectionPropertiesResult> result = SectionPropertiesCalculator.ComputeProperties(mesh);

        Assert.True(result.IsSuccess);
        SectionPropertiesResult props = result.Value!;

        double expectedA = (2.0 * b * tf) + (h * tw);
        double expectedIxx = (2.0 * b * tf * Math.Pow(h / 2.0, 2)) + (tw * Math.Pow(h, 3) / 12.0);
        double expectedIzz = 2.0 * (tf * Math.Pow(b, 3) / 12.0);
        double expectedJ = ((2.0 * b * Math.Pow(tf, 3)) + (h * Math.Pow(tw, 3))) / 3.0;
        double expectedCw = (expectedIzz * h * h) / 4.0;

        FrozenFixtureBenchmarkTests.AssertRelClose(expectedA, props.AreaMm2, 1e-14);
        Assert.Equal(0.0, props.CentroidXMm, precision: 12);
        Assert.Equal(0.0, props.CentroidZMm, precision: 12);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedIxx, props.IxxMm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedIzz, props.IzzMm4, 1e-14);
        Assert.True(props.TorsionConstantJMm4.IsAvailable);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedJ, props.TorsionConstantJMm4.Value!.Value, 1e-14);
        Assert.True(props.ShearCenterXMm.IsAvailable);
        Assert.Equal(0.0, props.ShearCenterXMm.Value!.Value, precision: 12);
        Assert.True(props.ShearCenterZMm.IsAvailable);
        Assert.Equal(0.0, props.ShearCenterZMm.Value!.Value, precision: 12);
        Assert.True(props.WarpingConstantCwMm6.IsAvailable);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedCw, props.WarpingConstantCwMm6.Value!.Value, 1e-13);

        VerifyAgainstGaussQuadrature(mesh, props);
    }

    [Fact]
    public void MultiCellAndBranchedWithCycle_ComputeInertiaAndMarkTorsionWarpingUnavailable()
    {
        // 1) Two-cell closed box (CycleRank = 2).
        SectionNode[] multiNodes =
        [
            new(1, 0, 0), new(2, 100, 0), new(3, 200, 0),
            new(4, 200, 100), new(5, 100, 100), new(6, 0, 100)
        ];
        SectionStrip[] multiStrips =
        [
            new(1, 1, 2, 2, "S", "b1"), new(2, 2, 3, 2, "S", "b2"),
            new(3, 3, 4, 2, "S", "r"), new(4, 4, 5, 2, "S", "t2"),
            new(5, 5, 6, 2, "S", "t1"), new(6, 6, 1, 2, "S", "l"),
            new(7, 2, 5, 2, "S", "mid-web")
        ];
        var multiMesh = new SectionMesh("two-cell", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.MultiCell, multiNodes, multiStrips);
        OperationResult<SectionPropertiesResult> multiResult = SectionPropertiesCalculator.ComputeProperties(multiMesh);

        Assert.True(multiResult.IsSuccess);
        SectionPropertiesResult multiProps = multiResult.Value!;
        FrozenFixtureBenchmarkTests.AssertRelClose(1400.0, multiProps.AreaMm2, 1e-14);
        Assert.False(multiProps.TorsionConstantJMm4.IsAvailable);
        Assert.False(multiProps.WarpingConstantCwMm6.IsAvailable);
        Assert.False(multiProps.ShearCenterXMm.IsAvailable);
        Assert.False(multiProps.ShearCenterZMm.IsAvailable);
        Assert.Contains(multiProps.Diagnostics, d => d.Code == SectionDiagnosticCodes.UnsupportedTorsionWarpingTopology);

        // 2) Single closed cell with protruding fin (DetectedTopology = Branched, CycleRank = 1).
        SectionNode[] finNodes =
        [
            new(1, 0, 0), new(2, 100, 0), new(3, 100, 100), new(4, 0, 100), new(5, 150, 100)
        ];
        SectionStrip[] finStrips =
        [
            new(1, 1, 2, 3, "S", "b"), new(2, 2, 3, 3, "S", "r"),
            new(3, 3, 4, 3, "S", "t"), new(4, 4, 1, 3, "S", "l"),
            new(5, 3, 5, 3, "S", "fin")
        ];
        var finMesh = new SectionMesh("closed-with-fin", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Branched, finNodes, finStrips);
        OperationResult<SectionPropertiesResult> finResult = SectionPropertiesCalculator.ComputeProperties(finMesh);

        Assert.True(finResult.IsSuccess);
        Assert.False(finResult.Value!.TorsionConstantJMm4.IsAvailable);
        Assert.False(finResult.Value.WarpingConstantCwMm6.IsAvailable);
        Assert.False(finResult.Value.ShearCenterXMm.IsAvailable);
        Assert.False(finResult.Value.ShearCenterZMm.IsAvailable);
    }

    [Fact]
    public void OpenAsymmetricSection_IsInvariantUnderRenumberingReversalTranslationAndRotation()
    {
        using var doc = FrozenFixtureBenchmarkTests.LoadFixtureJson("derived_asymmetric_z_a01", "a01_report.json");
        SectionMesh baseMesh = FrozenFixtureBenchmarkTests.BuildMeshFromJson(
            "asym-z-base",
            doc.RootElement.GetProperty("node"),
            doc.RootElement.GetProperty("elem"),
            SectionTopologyKind.Open,
            1.0);

        SectionPropertiesResult baseProps = SectionPropertiesCalculator.ComputeProperties(baseMesh).Value!;
        VerifyAgainstGaussQuadrature(baseMesh, baseProps);

        // 1) Reverse orientation + arbitrary strided renumbering + reversed order.
        SectionMesh reversed = SectionMeshTransforms.ReverseOrientation(baseMesh);
        SectionMesh permuted = SectionMeshTransforms.RenumberWithStride(reversed, nodeIdStart: 500, nodeIdStride: 17, stripIdStart: 1000, stripIdStride: 13);
        SectionPropertiesResult permProps = SectionPropertiesCalculator.ComputeProperties(permuted).Value!;

        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.AreaMm2, permProps.AreaMm2, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.CentroidXMm, permProps.CentroidXMm, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.CentroidZMm, permProps.CentroidZMm, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.IxxMm4, permProps.IxxMm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.IzzMm4, permProps.IzzMm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.IxzMm4, permProps.IxzMm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.PrincipalI1Mm4, permProps.PrincipalI1Mm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.PrincipalI2Mm4, permProps.PrincipalI2Mm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.PrincipalAxisAngleRad.Value!.Value, permProps.PrincipalAxisAngleRad.Value!.Value, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.TorsionConstantJMm4.Value!.Value, permProps.TorsionConstantJMm4.Value!.Value, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.ShearCenterXMm.Value!.Value, permProps.ShearCenterXMm.Value!.Value, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.ShearCenterZMm.Value!.Value, permProps.ShearCenterZMm.Value!.Value, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.WarpingConstantCwMm6.Value!.Value, permProps.WarpingConstantCwMm6.Value!.Value, 1e-13);

        // 2) Rigid translation by (+1234.5, -678.25).
        const double shiftX = 1234.5;
        const double shiftZ = -678.25;
        SectionNode[] shiftedNodes = baseMesh.Nodes.Select(n => new SectionNode(n.Id, n.XMm + shiftX, n.ZMm + shiftZ, n.DofFlags)).ToArray();
        var shiftedMesh = new SectionMesh("asym-z-shifted", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, shiftedNodes, baseMesh.Strips);
        SectionPropertiesResult shiftedProps = SectionPropertiesCalculator.ComputeProperties(shiftedMesh).Value!;

        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.CentroidXMm + shiftX, shiftedProps.CentroidXMm, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.CentroidZMm + shiftZ, shiftedProps.CentroidZMm, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.ShearCenterXMm.Value!.Value + shiftX, shiftedProps.ShearCenterXMm.Value!.Value, 1e-12);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.ShearCenterZMm.Value!.Value + shiftZ, shiftedProps.ShearCenterZMm.Value!.Value, 1e-12);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.IxxMm4, shiftedProps.IxxMm4, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.IxzMm4, shiftedProps.IxzMm4, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.WarpingConstantCwMm6.Value!.Value, shiftedProps.WarpingConstantCwMm6.Value!.Value, 1e-12);

        // 3) Rigid rotation by +37 degrees CCW: I1, I2, J, Cw must be invariant and rotated into principal frame when rotated by -theta.
        double rotRad = UnitConverter.DegreesToRadians(37.0);
        double c = Math.Cos(rotRad);
        double s = Math.Sin(rotRad);
        SectionNode[] rotatedNodes = baseMesh.Nodes
            .Select(n => new SectionNode(n.Id, (c * n.XMm) - (s * n.ZMm), (s * n.XMm) + (c * n.ZMm), n.DofFlags))
            .ToArray();
        var rotatedMesh = new SectionMesh("asym-z-rot37", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, rotatedNodes, baseMesh.Strips);
        SectionPropertiesResult rotatedProps = SectionPropertiesCalculator.ComputeProperties(rotatedMesh).Value!;

        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.AreaMm2, rotatedProps.AreaMm2, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.PrincipalI1Mm4, rotatedProps.PrincipalI1Mm4, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.PrincipalI2Mm4, rotatedProps.PrincipalI2Mm4, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.TorsionConstantJMm4.Value!.Value, rotatedProps.TorsionConstantJMm4.Value!.Value, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(baseProps.WarpingConstantCwMm6.Value!.Value, rotatedProps.WarpingConstantCwMm6.Value!.Value, 1e-12);
        // Rotating geometry CCW by +rotRad shifts principal axis angle by +rotRad (mod pi).
        double angleDiff = NormalizeAngleModPi(rotatedProps.PrincipalAxisAngleRad.Value!.Value - (baseProps.PrincipalAxisAngleRad.Value!.Value + rotRad));
        Assert.True(Math.Abs(angleDiff) < 1e-12, $"Expected rotated principal angle shift +rotRad, residual={angleDiff:E3}");
    }

    [Fact]
    public void DegenerateCollinearStrip_AndInvalidMeshOrCancellation_AreHandledCleanly()
    {
        // 45-degree tilted collinear flat strip: I2 = 0, shear center = centroid, Cw = 0.
        SectionNode[] collinearNodes = [new(1, 0.0, 0.0), new(2, 50.0, 50.0), new(3, 100.0, 100.0)];
        SectionStrip[] collinearStrips = [new(1, 1, 2, 2.0, "S", "flat"), new(2, 2, 3, 2.0, "S", "flat")];
        var collinearMesh = new SectionMesh("collinear-45", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, collinearNodes, collinearStrips);

        OperationResult<SectionPropertiesResult> colResult = SectionPropertiesCalculator.ComputeProperties(collinearMesh);
        Assert.True(colResult.IsSuccess);
        SectionPropertiesResult colProps = colResult.Value!;
        Assert.True(colProps.PrincipalI2Mm4 <= 1e-10 * colProps.PrincipalI1Mm4);
        Assert.Equal(colProps.CentroidXMm, colProps.ShearCenterXMm.Value!.Value, precision: 12);
        Assert.Equal(colProps.CentroidZMm, colProps.ShearCenterZMm.Value!.Value, precision: 12);
        Assert.Equal(0.0, colProps.WarpingConstantCwMm6.Value!.Value, precision: 12);
        Assert.Contains(colProps.Diagnostics, d => d.Code == SectionDiagnosticCodes.DegenerateCollinearSection);

        // Disconnected mesh MUST fail with structured diagnostic.
        SectionNode[] discNodes = [new(1, 0, 0), new(2, 50, 0), new(3, 100, 0), new(4, 150, 0)];
        SectionStrip[] discStrips = [new(1, 1, 2, 2.0, "S", "a"), new(2, 3, 4, 2.0, "S", "b")];
        var discMesh = new SectionMesh("disconnected", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Unknown, discNodes, discStrips);
        OperationResult<SectionPropertiesResult> discResult = SectionPropertiesCalculator.ComputeProperties(discMesh);
        Assert.False(discResult.IsSuccess);
        Assert.Equal(ExecutionStatus.Failed, discResult.Status);
        Assert.Contains(discResult.Diagnostics, d => d.Code == SectionDiagnosticCodes.InvalidMeshTopology);

        // Cancellation token returns Cancelled cleanly.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        OperationResult<SectionPropertiesResult> cancelled = SectionPropertiesCalculator.ComputeProperties(collinearMesh, cts.Token);
        Assert.Equal(ExecutionStatus.Cancelled, cancelled.Status);
        Assert.Contains(cancelled.Diagnostics, d => d.Code == SectionDiagnosticCodes.Cancelled);
    }

    [Fact]
    public void St170ClosedSingleLoop_IsInvariantUnderFullOrientationReversalAndStridedRenumbering()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        SectionDefinition def = SectionDefinition.FromPreset(
            "st170-t40-inv",
            "ST170x170x4.0 R40",
            RoundedCornerSquareTubeParameters.CreateStandardSt170(40, steel.Id, straightSubdivisions: 8, cornerSubdivisions: 8));
        SectionMesh ccwMesh = SectionMeshBuilder.BuildMesh(def).Value!;
        SectionMesh cwPermutedMesh = SectionMeshTransforms.RenumberWithStride(
            SectionMeshTransforms.ReverseOrientation(ccwMesh, reverseStripSequence: true, reverseNodeSequence: true),
            nodeIdStart: 1000,
            nodeIdStride: 7,
            stripIdStart: 2000,
            stripIdStride: 11);

        SectionPropertiesResult ccwProps = SectionPropertiesCalculator.ComputeProperties(ccwMesh).Value!;
        SectionPropertiesResult cwProps = SectionPropertiesCalculator.ComputeProperties(cwPermutedMesh).Value!;

        FrozenFixtureBenchmarkTests.AssertRelClose(ccwProps.AreaMm2, cwProps.AreaMm2, 1e-14);
        Assert.Equal(ccwProps.CentroidXMm, cwProps.CentroidXMm, precision: 12);
        Assert.Equal(ccwProps.CentroidZMm, cwProps.CentroidZMm, precision: 12);
        FrozenFixtureBenchmarkTests.AssertRelClose(ccwProps.IxxMm4, cwProps.IxxMm4, 1e-14);
        FrozenFixtureBenchmarkTests.AssertRelClose(ccwProps.IzzMm4, cwProps.IzzMm4, 1e-14);
        Assert.Equal(0.0, cwProps.IxzMm4, precision: 12);
        FrozenFixtureBenchmarkTests.AssertRelClose(ccwProps.TorsionConstantJMm4.Value!.Value, cwProps.TorsionConstantJMm4.Value!.Value, 1e-14);
        Assert.False(cwProps.PrincipalAxisAngleRad.IsAvailable);
        Assert.False(cwProps.WarpingConstantCwMm6.IsAvailable);
        Assert.False(cwProps.ShearCenterXMm.IsAvailable);
        Assert.False(cwProps.ShearCenterZMm.IsAvailable);
    }

    private static void VerifyAgainstGaussQuadrature(SectionMesh mesh, SectionPropertiesResult props)
    {
        double area = 0.0, sx = 0.0, sz = 0.0;
        foreach (SectionStrip strip in mesh.Strips)
        {
            SectionNode a = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
            SectionNode b = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
            double len = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm);
            double ai = len * strip.ThicknessMm;
            foreach ((double xi, double w) in Gauss3)
            {
                double x = ((1.0 - xi) * a.XMm) + (xi * b.XMm);
                double z = ((1.0 - xi) * a.ZMm) + (xi * b.ZMm);
                area += w * ai;
                sx += w * ai * x;
                sz += w * ai * z;
            }
        }

        double xc = sx / area;
        double zc = sz / area;
        double ixx = 0.0, izz = 0.0, ixz = 0.0;
        foreach (SectionStrip strip in mesh.Strips)
        {
            SectionNode a = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
            SectionNode b = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
            double len = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm);
            double ai = len * strip.ThicknessMm;
            foreach ((double xi, double w) in Gauss3)
            {
                double rx = (((1.0 - xi) * a.XMm) + (xi * b.XMm)) - xc;
                double rz = (((1.0 - xi) * a.ZMm) + (xi * b.ZMm)) - zc;
                ixx += w * ai * rz * rz;
                izz += w * ai * rx * rx;
                ixz += w * ai * rx * rz;
            }
        }

        FrozenFixtureBenchmarkTests.AssertRelClose(area, props.AreaMm2, 1e-13);
        Assert.True(Math.Abs(xc - props.CentroidXMm) <= 1e-11 * Math.Max(1.0, Math.Sqrt(area)));
        Assert.True(Math.Abs(zc - props.CentroidZMm) <= 1e-11 * Math.Max(1.0, Math.Sqrt(area)));
        FrozenFixtureBenchmarkTests.AssertRelClose(ixx, props.IxxMm4, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(izz, props.IzzMm4, 1e-13);
        Assert.True(Math.Abs(ixz - props.IxzMm4) <= 1e-11 * Math.Max(1.0, props.PrincipalI1Mm4));
    }

    private static double NormalizeAngleModPi(double rad)
    {
        double r = rad % Math.PI;
        if (r > Math.PI / 2.0) r -= Math.PI;
        if (r < -Math.PI / 2.0) r += Math.PI;
        return r;
    }
}
