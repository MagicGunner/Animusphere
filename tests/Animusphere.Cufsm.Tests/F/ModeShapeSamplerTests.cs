using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.Reconstruction;
using Xunit;

namespace Animusphere.Cufsm.Tests.F;

public sealed class ModeShapeSamplerTests
{
    private const string MaterialId = "STEEL-DEFAULT";

    [Theory]
    [InlineData(EndConditionKind.SimplySupported)]
    [InlineData(EndConditionKind.ClampedClamped)]
    [InlineData(EndConditionKind.SimplySupportedClamped)]
    public void PureLongitudinalV_ProducesOnlyGlobalYDisplacementMatchingGmAndLinearTransverseInterpolation(
        EndConditionKind endCondition)
    {
        SectionMesh mesh = CreateSingleStripMesh((0.0, 0.0), (120.0, 40.0)); // tilted strip
        DofMap dofMap = DofMap.Create([10, 20], [1]);

        double v1 = 2.0;
        double v2 = -6.0;
        var raw = new double[dofMap.TotalDofCount];
        raw[dofMap.GetIndexByExternalNodeId(1, 10, DofKind.V)] = v1;
        raw[dofMap.GetIndexByExternalNodeId(1, 20, DofKind.V)] = v2;
        BucklingMode mode = CreateMode(dofMap, raw);

        double lengthMm = 3000.0;
        double[] xiPoints = [0.0, 0.17, 0.25, 0.5, 0.75, 0.83, 1.0];
        double[] etaPoints = [0.0, 0.25, 0.37, 0.5, 1.0];

        foreach (double xi in xiPoints)
        {
            double expectedG = LongitudinalBasisFunctions.EvaluateLongitudinalDisplacementFactor(endCondition, 1, xi);
            foreach (double eta in etaPoints)
            {
                SampledStripPoint pt = ModeShapeSampler.EvaluateStripPoint(
                    mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, endCondition, stripIndex: 0, xi, eta);

                double expectedV = ((1.0 - eta) * v1 + (eta * v2)) * expectedG;

                Assert.Equal(0.0, pt.UnscaledGlobalDisplacement.X, precision: 14);
                Assert.Equal(expectedV, pt.UnscaledGlobalDisplacement.Y, precision: 13);
                Assert.Equal(0.0, pt.UnscaledGlobalDisplacement.Z, precision: 14);
                Assert.Equal(0.0, pt.UnscaledLocalNormalSlopeDwDs, precision: 14);
            }
        }

        // Boundary-specific longitudinal checks at m = 1:
        SampledStripPoint at0 = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, endCondition, 0, xi: 0.0, eta: 0.0);
        SampledStripPoint atMid = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, endCondition, 0, xi: 0.5, eta: 0.0);
        SampledStripPoint at1 = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, endCondition, 0, xi: 1.0, eta: 0.0);

        if (endCondition == EndConditionKind.SimplySupported)
        {
            // S-S m=1: midspan V = 0, opposite signs at ends
            Assert.Equal(0.0, atMid.UnscaledGlobalDisplacement.Y, precision: 15);
            Assert.Equal(v1, at0.UnscaledGlobalDisplacement.Y, precision: 14);
            Assert.Equal(-v1, at1.UnscaledGlobalDisplacement.Y, precision: 14);
        }
        else if (endCondition == EndConditionKind.ClampedClamped)
        {
            // C-C: both ends clamped => V = 0 at xi = 0 and xi = 1
            Assert.Equal(0.0, at0.UnscaledGlobalDisplacement.Y, precision: 15);
            Assert.Equal(0.0, at1.UnscaledGlobalDisplacement.Y, precision: 15);
        }
        else
        {
            // S-C: xi = 0 is simply supported (V != 0), xi = 1 is clamped (V = 0)
            Assert.Equal(4.0 * v1, at0.UnscaledGlobalDisplacement.Y, precision: 14); // G_1(0) = 2*(1+1)/1 = 4
            Assert.Equal(0.0, at1.UnscaledGlobalDisplacement.Y, precision: 15);
        }
    }

    [Fact]
    public void PureSingleNodeRotationR_OnPlusXStrip_ProducesPositiveZSlopeNotGlobalRightHandYRotation()
    {
        // Horizontal strip along +x of width b = 100 mm:
        // Positive R at node 1 MUST produce positive dw/ds = dW/dX = +R (local normal toward +z),
        // NOT negative dW/dX (which a naive right-hand rotation about +y would give).
        double widthMm = 100.0;
        SectionMesh mesh = CreateSingleStripMesh((0.0, 0.0), (widthMm, 0.0));
        DofMap dofMap = DofMap.Create([10, 20], [1]);

        double r1 = 0.05;
        var raw = new double[dofMap.TotalDofCount];
        raw[dofMap.GetIndexByExternalNodeId(1, 10, DofKind.R)] = r1;
        BucklingMode mode = CreateMode(dofMap, raw);

        double lengthMm = 2000.0;
        double xi = 0.5; // Y_1(0.5) = 1.0 for S-S

        SampledStripPoint start = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, EndConditionKind.SimplySupported, 0, xi, eta: 0.0);
        SampledStripPoint quarter = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, EndConditionKind.SimplySupported, 0, xi, eta: 0.25);
        SampledStripPoint mid = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, EndConditionKind.SimplySupported, 0, xi, eta: 0.5);
        SampledStripPoint end = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, EndConditionKind.SimplySupported, 0, xi, eta: 1.0);

        // Zero nodal displacements at both ends; pure interior normal deflection along +z
        Assert.Equal(0.0, start.UnscaledGlobalDisplacement.Z, precision: 15);
        Assert.Equal(0.0, end.UnscaledGlobalDisplacement.Z, precision: 15);
        Assert.Equal(0.0, mid.UnscaledGlobalDisplacement.X, precision: 15);
        Assert.Equal(0.0, mid.UnscaledGlobalDisplacement.Y, precision: 15);

        // Hermite N2(eta) = b * (eta^3 - 2*eta^2 + eta) > 0 for eta in (0, 1)
        double expectedQuarterZ = widthMm * (Math.Pow(0.25, 3) - 2.0 * Math.Pow(0.25, 2) + 0.25) * r1;
        double expectedMidZ = widthMm * 0.125 * r1;
        Assert.True(quarter.UnscaledGlobalDisplacement.Z > 0.0);
        Assert.Equal(expectedQuarterZ, quarter.UnscaledGlobalDisplacement.Z, precision: 14);
        Assert.Equal(expectedMidZ, mid.UnscaledGlobalDisplacement.Z, precision: 14);

        // Exact nodal slopes: +r1 at start, 0 at end
        Assert.Equal(r1, start.UnscaledLocalNormalSlopeDwDs, precision: 15);
        Assert.Equal(0.0, end.UnscaledLocalNormalSlopeDwDs, precision: 15);

        // Independent finite-difference slope check near start node: (W(delta) - W(0)) / deltaX -> +r1
        double deltaEta = 1e-6;
        SampledStripPoint nearStart = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, EndConditionKind.SimplySupported, 0, xi, deltaEta);
        double fdSlope = (nearStart.UnscaledGlobalDisplacement.Z - start.UnscaledGlobalDisplacement.Z) / (deltaEta * widthMm);
        Assert.Equal(r1, fdSlope, precision: 5);
    }

    [Fact]
    public void TiltedAndReversedStrip_YieldIdenticalGlobalThreeComponentDisplacementsAtSamePhysicalPoint()
    {
        // Forward strip: node 10 at (10, -20) -> node 20 at (90, 40) (width 100 mm, tilted by atan2(60, 80))
        // Reversed strip: node 20 -> node 10.
        // Note: Reversing a strip flips both local tangent e_s -> -e_s and local normal e_w -> -e_w.
        // Therefore local slope dw/ds = d(-w)/d(-s) = +dw/ds keeps the EXACT same sign for R!
        SectionNode n10 = new(10, 10.0, -20.0);
        SectionNode n20 = new(20, 90.0, 40.0);

        var forwardMesh = new SectionMesh(
            "tilted-fwd",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            [n10, n20],
            [new SectionStrip(1, 10, 20, 3.0, MaterialId, "inclined", SectionRegionKind.Flat)]);

        var reversedMesh = new SectionMesh(
            "tilted-rev",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            [n20, n10],
            [new SectionStrip(1, 20, 10, 3.0, MaterialId, "inclined", SectionRegionKind.Flat)]);

        int[] sparseTerms = [1, 3, 6];
        DofMap fwdMap = DofMap.Create([10, 20], sparseTerms);
        DofMap revMap = DofMap.Create([20, 10], sparseTerms);

        var fwdVec = new double[fwdMap.TotalDofCount];
        var revVec = new double[revMap.TotalDofCount];

        // Assign identical physical nodal DOFs (U, V, W, R) to node 10 and node 20 in both orderings
        foreach (int m in sparseTerms)
        {
            SetNodeDofs(fwdMap, fwdVec, m, 10, 0.3 * m, -0.2 * m, 0.5 * m, 0.01 * m);
            SetNodeDofs(fwdMap, fwdVec, m, 20, -0.4 * m, 0.7 * m, -0.1 * m, -0.02 * m);

            SetNodeDofs(revMap, revVec, m, 10, 0.3 * m, -0.2 * m, 0.5 * m, 0.01 * m);
            SetNodeDofs(revMap, revVec, m, 20, -0.4 * m, 0.7 * m, -0.1 * m, -0.02 * m);
        }

        BucklingMode fwdMode = CreateMode(fwdMap, fwdVec);
        BucklingMode revMode = CreateMode(revMap, revVec);

        double lengthMm = 5000.0;
        double[] xiSamples = [0.0, 0.19, 0.5, 0.73, 1.0];
        double[] etaSamples = [0.0, 0.25, 0.37, 0.5, 0.8, 1.0];

        foreach (double xi in xiSamples)
        {
            foreach (double eta in etaSamples)
            {
                SampledStripPoint pFwd = ModeShapeSampler.EvaluateStripPoint(
                    forwardMesh, fwdMode, LengthParameterKind.PhysicalMemberLength, lengthMm,
                    EndConditionKind.SimplySupportedClamped, 0, xi, eta);

                // Same physical point on reversed strip is at (1 - eta)
                SampledStripPoint pRev = ModeShapeSampler.EvaluateStripPoint(
                    reversedMesh, revMode, LengthParameterKind.PhysicalMemberLength, lengthMm,
                    EndConditionKind.SimplySupportedClamped, 0, xi, 1.0 - eta);

                Assert.Equal(pFwd.ReferencePositionMm.XMm, pRev.ReferencePositionMm.XMm, precision: 12);
                Assert.Equal(pFwd.ReferencePositionMm.YMm, pRev.ReferencePositionMm.YMm, precision: 12);
                Assert.Equal(pFwd.ReferencePositionMm.ZMm, pRev.ReferencePositionMm.ZMm, precision: 12);

                Assert.Equal(pFwd.UnscaledGlobalDisplacement.X, pRev.UnscaledGlobalDisplacement.X, precision: 12);
                Assert.Equal(pFwd.UnscaledGlobalDisplacement.Y, pRev.UnscaledGlobalDisplacement.Y, precision: 12);
                Assert.Equal(pFwd.UnscaledGlobalDisplacement.Z, pRev.UnscaledGlobalDisplacement.Z, precision: 12);
            }
        }
    }

    [Fact]
    public void ClosedLoopSection_MaintainsExactGlobalContinuityAcrossAllNodesIncludingSeam()
    {
        // Closed square loop: 100 -> 200 -> 300 -> 400 -> 100 (seam at node 100 between strip 4 and strip 1)
        SectionNode[] nodes =
        [
            new(100, -80.0, -80.0),
            new(200,  80.0, -80.0),
            new(300,  80.0,  80.0),
            new(400, -80.0,  80.0)
        ];
        SectionStrip[] strips =
        [
            new(1, 100, 200, 4.0, MaterialId, "bottom", SectionRegionKind.Flat),
            new(2, 200, 300, 4.0, MaterialId, "right", SectionRegionKind.Flat),
            new(3, 300, 400, 4.0, MaterialId, "top", SectionRegionKind.Flat),
            new(4, 400, 100, 4.0, MaterialId, "left", SectionRegionKind.Flat)
        ];

        var mesh = new SectionMesh(
            "closed-box",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.ClosedSingleLoop,
            nodes,
            strips);

        int[] terms = [1, 2, 4];
        DofMap dofMap = DofMap.Create([100, 200, 300, 400], terms);
        var raw = new double[dofMap.TotalDofCount];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = Math.Sin((i + 1) * 0.73); // deterministic non-trivial full-DOF vector
        }

        BucklingMode mode = CreateMode(dofMap, raw);
        double lengthMm = 6000.0;

        foreach (EndConditionKind bc in Enum.GetValues<EndConditionKind>())
        {
            foreach (double xi in new[] { 0.0, 0.25, 0.41, 0.5, 0.87, 1.0 })
            {
                for (int s = 0; s < strips.Length; s++)
                {
                    int nextStrip = (s + 1) % strips.Length;
                    SampledStripPoint endOfStrip = ModeShapeSampler.EvaluateStripPoint(
                        mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, bc, s, xi, eta: 1.0);
                    SampledStripPoint startOfNext = ModeShapeSampler.EvaluateStripPoint(
                        mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, bc, nextStrip, xi, eta: 0.0);

                    Assert.Equal(endOfStrip.ReferencePositionMm.XMm, startOfNext.ReferencePositionMm.XMm, precision: 12);
                    Assert.Equal(endOfStrip.ReferencePositionMm.ZMm, startOfNext.ReferencePositionMm.ZMm, precision: 12);
                    Assert.Equal(endOfStrip.UnscaledGlobalDisplacement.X, startOfNext.UnscaledGlobalDisplacement.X, precision: 12);
                    Assert.Equal(endOfStrip.UnscaledGlobalDisplacement.Y, startOfNext.UnscaledGlobalDisplacement.Y, precision: 12);
                    Assert.Equal(endOfStrip.UnscaledGlobalDisplacement.Z, startOfNext.UnscaledGlobalDisplacement.Z, precision: 12);
                }
            }
        }
    }

    [Fact]
    public void MultiTermSparseSuperposition_SampleModeMeshMatchesExactPointEvaluationsAndPreservesUnscaledLinearity()
    {
        SectionMesh mesh = CreateSingleStripMesh((0.0, 0.0), (50.0, 50.0));
        int[] sparseTerms = [1, 3, 6];
        DofMap dofMap = DofMap.Create([10, 20], sparseTerms);

        var raw1 = new double[dofMap.TotalDofCount];
        var raw2 = new double[dofMap.TotalDofCount];
        const double factor = 3.25;
        for (int i = 0; i < raw1.Length; i++)
        {
            raw1[i] = Math.Cos((i + 1) * 1.11);
            raw2[i] = factor * raw1[i];
        }

        BucklingMode mode1 = CreateMode(dofMap, raw1);
        BucklingMode mode2 = CreateMode(dofMap, raw2);

        double[] slicePositions = [0.0, 0.25, 0.37, 0.5, 1.0];
        var req1 = new ModeSamplingRequest(
            caseId: "F-SPARSE-01",
            mesh: mesh,
            mode: mode1,
            lengthKind: LengthParameterKind.PhysicalMemberLength,
            lengthMm: 4200.0,
            endCondition: EndConditionKind.SimplySupportedClamped,
            longitudinalSegmentsPerHalfWave: 12,
            transverseSegmentsPerStrip: 4,
            crossSectionSlicePositionsXi: slicePositions);

        var req2 = new ModeSamplingRequest(
            caseId: "F-SPARSE-02",
            mesh: mesh,
            mode: mode2,
            lengthKind: LengthParameterKind.PhysicalMemberLength,
            lengthMm: 4200.0,
            endCondition: EndConditionKind.SimplySupportedClamped,
            longitudinalSegmentsPerHalfWave: 12,
            transverseSegmentsPerStrip: 4,
            crossSectionSlicePositionsXi: slicePositions);

        SampledModeMesh sampled1 = ModeShapeSampler.SampleMode(req1);
        SampledModeMesh sampled2 = ModeShapeSampler.SampleMode(req2);

        // Max term is 6, S-C highest harmonic half-wave count is 6 + 1 = 7 -> 7 * 12 = 84 longitudinal segments
        int expectedLongSegs = 7 * 12;
        int expectedVerts = (expectedLongSegs + 1) * (4 + 1);
        int expectedTris = expectedLongSegs * 4 * 2;

        Assert.True(sampled1.IsValid);
        Assert.Empty(sampled1.Diagnostics);
        Assert.Equal(ContractMetadata.RelativeModeShapeDisclaimer, sampled1.RelativeModeShapeDisclaimer);
        Assert.Equal(expectedVerts, sampled1.Vertices.Count);
        Assert.Equal(expectedTris, sampled1.Triangles.Count);
        Assert.Equal(slicePositions.Length, sampled1.CrossSectionSlices.Count);

        // Unscaled linearity: scaling raw eigenvector by factor scales every displacement component by exact factor
        for (int i = 0; i < sampled1.Vertices.Count; i++)
        {
            Vector3D d1 = sampled1.Vertices[i].UnscaledDisplacement;
            Vector3D d2 = sampled2.Vertices[i].UnscaledDisplacement;
            Assert.Equal(d1.X * factor, d2.X, precision: 11);
            Assert.Equal(d1.Y * factor, d2.Y, precision: 11);
            Assert.Equal(d1.Z * factor, d2.Z, precision: 11);
        }

        // Cross-section slices (including non-grid asymmetric xi = 0.37) match exact analytical EvaluateStripPoint
        foreach (SampledCrossSectionSlice slice in sampled1.CrossSectionSlices)
        {
            Assert.Equal(slice.LongitudinalNormalizedXi * req1.LengthMm, slice.YPositionMm, precision: 12);
            foreach (SampledModeVertex vertex in slice.Vertices)
            {
                SampledStripPoint exact = ModeShapeSampler.EvaluateStripPointByStripId(
                    mesh, mode1, req1.LengthKind, req1.LengthMm, req1.EndCondition,
                    vertex.StripId, vertex.LongitudinalNormalizedXi, vertex.TransverseNormalizedEta);

                Assert.Equal(exact.ReferencePositionMm.XMm, vertex.ReferencePositionMm.XMm, precision: 12);
                Assert.Equal(exact.ReferencePositionMm.YMm, vertex.ReferencePositionMm.YMm, precision: 12);
                Assert.Equal(exact.ReferencePositionMm.ZMm, vertex.ReferencePositionMm.ZMm, precision: 12);
                Assert.Equal(exact.UnscaledGlobalDisplacement.X, vertex.UnscaledDisplacement.X, precision: 12);
                Assert.Equal(exact.UnscaledGlobalDisplacement.Y, vertex.UnscaledDisplacement.Y, precision: 12);
                Assert.Equal(exact.UnscaledGlobalDisplacement.Z, vertex.UnscaledDisplacement.Z, precision: 12);
            }
        }

        // Triangle winding normal must align consistently with strip positive normal e_w = (-sinAlpha, 0, cosAlpha)
        StripLocalFrame frame = StripLocalFrame.FromMesh(mesh, 0);
        foreach (SampledModeTriangle tri in sampled1.Triangles)
        {
            Point3DMm p0 = sampled1.Vertices[tri.VertexIndex0].ReferencePositionMm;
            Point3DMm p1 = sampled1.Vertices[tri.VertexIndex1].ReferencePositionMm;
            Point3DMm p2 = sampled1.Vertices[tri.VertexIndex2].ReferencePositionMm;

            double ux = p1.XMm - p0.XMm, uy = p1.YMm - p0.YMm, uz = p1.ZMm - p0.ZMm;
            double vx = p2.XMm - p0.XMm, vy = p2.YMm - p0.YMm, vz = p2.ZMm - p0.ZMm;

            double nx = (uy * vz) - (uz * vy);
            double ny = (uz * vx) - (ux * vz);
            double nz = (ux * vy) - (uy * vx);

            double dotWithNormal = (nx * -frame.SinAlpha) + (nz * frame.CosAlpha);
            Assert.True(dotWithNormal > 0.0, "Triangle winding must face strip positive local normal +e_w.");
            Assert.Equal(0.0, ny, precision: 12);
        }
    }

    [Fact]
    public void ReverseLongitudinalDisplay_MapsScFixedEndToOriginAndFlipsYDisplacementAndWindingTogether()
    {
        SectionMesh mesh = CreateSingleStripMesh((0.0, 0.0), (100.0, 0.0));
        DofMap dofMap = DofMap.Create([10, 20], [1, 2]);
        var raw = new double[dofMap.TotalDofCount];
        SetNodeDofs(dofMap, raw, 1, 10, 0.5, 1.2, -0.8, 0.01);
        SetNodeDofs(dofMap, raw, 1, 20, -0.3, 0.4, 0.6, -0.02);
        SetNodeDofs(dofMap, raw, 2, 10, 0.2, -0.5, 0.3, 0.005);
        SetNodeDofs(dofMap, raw, 2, 20, 0.1, 0.9, -0.2, 0.008);

        BucklingMode mode = CreateMode(dofMap, raw);
        double lengthMm = 3000.0;

        var request = new ModeSamplingRequest(
            caseId: "F-SC-REV",
            mesh: mesh,
            mode: mode,
            lengthKind: LengthParameterKind.PhysicalMemberLength,
            lengthMm: lengthMm,
            endCondition: EndConditionKind.SimplySupportedClamped,
            longitudinalSegmentsPerHalfWave: 8,
            transverseSegmentsPerStrip: 2,
            crossSectionSlicePositionsXi: [0.0, 0.25, 1.0]);

        SampledModeMesh canonical = ModeShapeSampler.SampleMode(request);
        SampledModeMesh reversed = ModeShapeSampler.ReverseLongitudinalDisplay(canonical);

        Assert.Contains(reversed.Diagnostics, d => d.Code == ModeShapeSampler.LongitudinalDisplayReversedDiagnosticCode);
        Assert.Equal(canonical.Vertices.Count, reversed.Vertices.Count);
        Assert.Equal(canonical.Triangles.Count, reversed.Triangles.Count);

        // Verify vertex mapping (xi -> 1 - xi, y -> L - y, dY -> -dY, dX and dZ preserved)
        for (int i = 0; i < canonical.Vertices.Count; i++)
        {
            SampledModeVertex c = canonical.Vertices[i];
            SampledModeVertex r = reversed.Vertices[i];

            Assert.Equal(1.0 - c.LongitudinalNormalizedXi, r.LongitudinalNormalizedXi, precision: 14);
            Assert.Equal(lengthMm - c.ReferencePositionMm.YMm, r.ReferencePositionMm.YMm, precision: 12);
            Assert.Equal(c.UnscaledDisplacement.X, r.UnscaledDisplacement.X, precision: 14);
            Assert.Equal(-c.UnscaledDisplacement.Y, r.UnscaledDisplacement.Y, precision: 14);
            Assert.Equal(c.UnscaledDisplacement.Z, r.UnscaledDisplacement.Z, precision: 14);
        }

        // Canonical slice at xi = 1 (clamped end, V = 0) becomes reversed slice at xi_rev = 0 (clamped end, V = 0)
        SampledCrossSectionSlice reversedClampedSlice = reversed.CrossSectionSlices[2];
        Assert.Equal(0.0, reversedClampedSlice.LongitudinalNormalizedXi, precision: 15);
        Assert.Equal(0.0, reversedClampedSlice.YPositionMm, precision: 15);
        Assert.All(reversedClampedSlice.Vertices, v =>
        {
            Assert.Equal(0.0, v.UnscaledDisplacement.X, precision: 14);
            Assert.Equal(0.0, v.UnscaledDisplacement.Y, precision: 14);
            Assert.Equal(0.0, v.UnscaledDisplacement.Z, precision: 14);
        });

        // Canonical slice at xi = 0 (simple end, non-zero V) becomes reversed slice at xi_rev = 1 with negated V
        SampledCrossSectionSlice canonicalSimpleSlice = canonical.CrossSectionSlices[0];
        SampledCrossSectionSlice reversedSimpleSlice = reversed.CrossSectionSlices[0];
        Assert.Equal(1.0, reversedSimpleSlice.LongitudinalNormalizedXi, precision: 15);
        Assert.Equal(lengthMm, reversedSimpleSlice.YPositionMm, precision: 12);
        Assert.True(Math.Abs(reversedSimpleSlice.Vertices[0].UnscaledDisplacement.Y) > 1e-3);
        Assert.Equal(-canonicalSimpleSlice.Vertices[0].UnscaledDisplacement.Y, reversedSimpleSlice.Vertices[0].UnscaledDisplacement.Y, precision: 14);

        // Winding flip preserves positive +z normal after y reflection on the +x horizontal strip
        foreach (SampledModeTriangle tri in reversed.Triangles)
        {
            Point3DMm p0 = reversed.Vertices[tri.VertexIndex0].ReferencePositionMm;
            Point3DMm p1 = reversed.Vertices[tri.VertexIndex1].ReferencePositionMm;
            Point3DMm p2 = reversed.Vertices[tri.VertexIndex2].ReferencePositionMm;

            double ux = p1.XMm - p0.XMm, uy = p1.YMm - p0.YMm;
            double vx = p2.XMm - p0.XMm, vy = p2.YMm - p0.YMm;
            double nz = (ux * vy) - (uy * vx);
            Assert.True(nz > 0.0, "Flipped triangle winding must preserve +z normal after longitudinal mirror.");
        }
    }

    [Fact]
    public void HalfWavelengthSampling_MatchesSingleTermSimplySupportedMemberAndHonorsCancellation()
    {
        SectionMesh mesh = CreateSingleStripMesh((0.0, 0.0), (100.0, 0.0));
        DofMap dofMap = DofMap.Create([10, 20], [1]);
        var raw = new double[dofMap.TotalDofCount];
        SetNodeDofs(dofMap, raw, 1, 10, 0.1, 0.2, 0.3, 0.004);
        SetNodeDofs(dofMap, raw, 1, 20, -0.1, -0.2, 0.5, -0.003);
        BucklingMode mode = CreateMode(dofMap, raw);

        var hwReq = new ModeSamplingRequest(
            "HW-01", mesh, mode, LengthParameterKind.HalfWavelength, 500.0, EndConditionKind.SimplySupported);
        var memReq = new ModeSamplingRequest(
            "MEM-01", mesh, mode, LengthParameterKind.PhysicalMemberLength, 500.0, EndConditionKind.SimplySupported);

        SampledModeMesh hwMesh = ModeShapeSampler.SampleMode(hwReq);
        SampledModeMesh memMesh = ModeShapeSampler.SampleMode(memReq);

        Assert.Equal(LengthParameterKind.HalfWavelength, hwMesh.LengthKind);
        Assert.Equal(LengthParameterKind.PhysicalMemberLength, memMesh.LengthKind);
        Assert.Equal(hwMesh.Vertices.Count, memMesh.Vertices.Count);
        for (int i = 0; i < hwMesh.Vertices.Count; i++)
        {
            Assert.Equal(hwMesh.Vertices[i].UnscaledDisplacement, memMesh.Vertices[i].UnscaledDisplacement);
        }

        // Point evaluation rejects invalid HalfWavelength combinations
        DofMap multiTermMap = DofMap.Create([10, 20], [1, 2]);
        var multiRaw = new double[multiTermMap.TotalDofCount];
        multiRaw[0] = 1.0;
        BucklingMode multiMode = CreateMode(multiTermMap, multiRaw);
        Assert.Throws<ArgumentException>(() =>
            ModeShapeSampler.EvaluateStripPoint(
                mesh, multiMode, LengthParameterKind.HalfWavelength, 500.0, EndConditionKind.SimplySupported, 0, 0.5, 0.5));

        // Cancellation token is honored
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => ModeShapeSampler.SampleMode(hwReq, cts.Token));
    }

    [Theory]
    [InlineData(EndConditionKind.SimplySupported)]
    [InlineData(EndConditionKind.ClampedClamped)]
    [InlineData(EndConditionKind.SimplySupportedClamped)]
    public void AsymmetricInteriorPoint_MultiTermSparseFullDof_MatchesDirectUpstreamDispshp2Formulas(
        EndConditionKind endCondition)
    {
        // Tilted strip: (12, -8) -> (72, 72), dx = 60, dz = 80, width b = 100 mm, cos = 0.6, sin = 0.8
        SectionMesh mesh = CreateSingleStripMesh((12.0, -8.0), (72.0, 72.0));
        int[] sparseTerms = [1, 3, 6];
        DofMap dofMap = DofMap.Create([10, 20], sparseTerms);

        var raw = new double[dofMap.TotalDofCount];
        SetNodeDofs(dofMap, raw, 1, 10, 1.2, -0.7, 0.5, 0.015);
        SetNodeDofs(dofMap, raw, 1, 20, -0.4, 1.1, -0.9, -0.022);
        SetNodeDofs(dofMap, raw, 3, 10, 0.3, 0.8, -0.6, -0.011);
        SetNodeDofs(dofMap, raw, 3, 20, 0.9, -0.2, 0.4, 0.018);
        SetNodeDofs(dofMap, raw, 6, 10, -0.5, 0.4, 0.7, 0.009);
        SetNodeDofs(dofMap, raw, 6, 20, 0.6, -1.3, -0.3, -0.007);

        BucklingMode mode = CreateMode(dofMap, raw);
        double lengthMm = 4500.0;
        double xi = 0.37;
        double eta = 0.29;

        SampledStripPoint actual = ModeShapeSampler.EvaluateStripPoint(
            mesh, mode, LengthParameterKind.PhysicalMemberLength, lengthMm, endCondition, 0, xi, eta);

        // Independent direct computation matching upstream plotters/dispshp2.m lines 131-165
        const double b = 100.0;
        const double c = 0.6;
        const double s = 0.8;
        double n1 = 2.0 * eta * eta * eta - 3.0 * eta * eta + 1.0;
        double n2 = (eta * eta * eta - 2.0 * eta * eta + eta) * b;
        double n3 = -2.0 * eta * eta * eta + 3.0 * eta * eta;
        double n4 = (eta * eta * eta - eta * eta) * b;

        double expX = 0.0;
        double expY = 0.0;
        double expZ = 0.0;

        for (int t = 0; t < sparseTerms.Length; t++)
        {
            int m = sparseTerms[t];
            double u1g = raw[dofMap.GetIndexByTermNumber(m, 0, DofKind.U)];
            double v1g = raw[dofMap.GetIndexByTermNumber(m, 0, DofKind.V)];
            double w1g = raw[dofMap.GetIndexByTermNumber(m, 0, DofKind.W)];
            double r1g = raw[dofMap.GetIndexByTermNumber(m, 0, DofKind.R)];
            double u2g = raw[dofMap.GetIndexByTermNumber(m, 1, DofKind.U)];
            double v2g = raw[dofMap.GetIndexByTermNumber(m, 1, DofKind.V)];
            double w2g = raw[dofMap.GetIndexByTermNumber(m, 1, DofKind.W)];
            double r2g = raw[dofMap.GetIndexByTermNumber(m, 1, DofKind.R)];

            // UWR2uwr
            double u1l = (c * u1g) + (s * w1g);
            double w1l = (-s * u1g) + (c * w1g);
            double u2l = (c * u2g) + (s * w2g);
            double w2l = (-s * u2g) + (c * w2g);

            // uwrNd2uwSd and SubNodeV
            double ul = ((1.0 - eta) * u1l) + (eta * u2l);
            double wl = (n1 * w1l) + (n2 * r1g) + (n3 * w2l) + (n4 * r2g);
            double vl = ((1.0 - eta) * v1g) + (eta * v2g);

            // uwSd2UWsd
            double ux = (c * ul) - (s * wl);
            double uz = (s * ul) + (c * wl);

            // funcUWR and funcV from dispshp2.m lines 157-165
            double funcUwr;
            double funcV;
            if (endCondition == EndConditionKind.SimplySupported)
            {
                funcUwr = Math.Sin(Math.PI * m * xi);
                funcV = Math.Cos(Math.PI * m * xi);
            }
            else if (endCondition == EndConditionKind.ClampedClamped)
            {
                funcUwr = Math.Sin(Math.PI * m * xi) * Math.Sin(Math.PI * xi);
                funcV = (Math.Cos(Math.PI * m * xi) * Math.Sin(Math.PI * xi))
                      + (Math.Sin(Math.PI * m * xi) * Math.Cos(Math.PI * xi) / m);
            }
            else
            {
                funcUwr = Math.Sin(Math.PI * (m + 1) * xi) + (((m + 1.0) / m) * Math.Sin(Math.PI * m * xi));
                funcV = ((m + 1.0) / m) * (Math.Cos(Math.PI * (m + 1) * xi) + Math.Cos(Math.PI * m * xi));
            }

            expX += ux * funcUwr;
            expY += vl * funcV;
            expZ += uz * funcUwr;
        }

        Assert.Equal(expX, actual.UnscaledGlobalDisplacement.X, precision: 12);
        Assert.Equal(expY, actual.UnscaledGlobalDisplacement.Y, precision: 12);
        Assert.Equal(expZ, actual.UnscaledGlobalDisplacement.Z, precision: 12);
    }

    private static SectionMesh CreateSingleStripMesh((double X, double Z) start, (double X, double Z) end)
        => new(
            sectionId: "sec-single",
            sourceKind: SectionGeometrySourceKind.CustomManualMesh,
            topologyKind: SectionTopologyKind.Open,
            nodes: [new SectionNode(10, start.X, start.Z), new SectionNode(20, end.X, end.Z)],
            strips: [new SectionStrip(1, 10, 20, 2.0, MaterialId, "strip-1", SectionRegionKind.Flat)]);

    private static BucklingMode CreateMode(DofMap dofMap, double[] rawEigenvector)
        => new(
            modeIndex: 1,
            loadFactorLambda: 1.0,
            criticalAxialForceN: 0.0,
            criticalMomentXMxNmm: 1e6,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: rawEigenvector,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.Custom,
            preNormalizationScale: 1.0,
            normalizedResidual: 0.0,
            clusterId: 0,
            classification: ModeClassificationResult.CreateUnclassified("Synthetic unit test mode for Task F."));

    private static void SetNodeDofs(
        DofMap map,
        double[] vector,
        int termNumber,
        int externalNodeId,
        double u,
        double v,
        double w,
        double r)
    {
        vector[map.GetIndexByExternalNodeId(termNumber, externalNodeId, DofKind.U)] = u;
        vector[map.GetIndexByExternalNodeId(termNumber, externalNodeId, DofKind.V)] = v;
        vector[map.GetIndexByExternalNodeId(termNumber, externalNodeId, DofKind.W)] = w;
        vector[map.GetIndexByExternalNodeId(termNumber, externalNodeId, DofKind.R)] = r;
    }
}
