using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.E;

public sealed class ReferenceStressAndStandardizedLoadingTests
{
    private static readonly (double Xi, double Weight)[] Gauss3 =
    [
        (0.5 * (1.0 - Math.Sqrt(3.0 / 5.0)), 5.0 / 18.0),
        (0.5, 8.0 / 18.0),
        (0.5 * (1.0 + Math.Sqrt(3.0 / 5.0)), 5.0 / 18.0)
    ];

    [Fact]
    public void MissingFingerprintRecomputesPropertiesAfterRemeshing()
    {
        SectionMesh Mesh(double height) => new("same-id", SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open, [new(1, 0, 0), new(2, 0, height), new(3, 50, height)],
            [new(1, 1, 2, 2, "S", "web"), new(2, 2, 3, 2, "S", "flange")]);
        var stale = SectionPropertiesCalculator.ComputeProperties(Mesh(100)).Value!;
        var load = LoadingDefinition.FromCentroidalResultants("axial", new(500, 0, 0), "test");
        var result = ReferenceStressBuilder.BuildReferenceStress(Mesh(200), load, stale);
        Assert.True(result.IsSuccess);
        Assert.All(result.Value!.NodalStresses, node => Assert.Equal(1.0, node.LongitudinalStressMpa, 12));
    }

    [Fact]
    public void SignConventionsCompressionSidesAndSignFlips_VerifiedOnSymmetricChannelAndAsymmetricZ()
    {
        // 1) Symmetric channel: +Mx compresses +z; +Mz tensions +x; sign flip negates all nodal stresses identically.
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        SectionDefinition channelDef = SectionDefinition.FromPreset(
            "ch-200x80x3",
            "C200x80x3",
            new ChannelSectionParameters(200.0, 80.0, 3.0, steel.Id, outerCornerRadiusMm: 0.0, straightSubdivisions: 4));
        SectionMesh channelMesh = SectionMeshBuilder.BuildMesh(channelDef).Value!;
        SectionPropertiesResult channelProps = SectionPropertiesCalculator.ComputeProperties(channelMesh).Value!;
        Assert.Equal(0.0, channelProps.IxzMm4, precision: 12);

        ReferenceStressResult posMx = ReferenceStressBuilder.BuildReferenceStress(
            channelMesh,
            LoadingDefinition.FromCentroidalResultants("pos-mx", new(0.0, +1e6, 0.0), "test"),
            channelProps).Value!;
        ReferenceStressResult negMx = ReferenceStressBuilder.BuildReferenceStress(
            channelMesh,
            LoadingDefinition.FromCentroidalResultants("neg-mx", new(0.0, -1e6, 0.0), "test"),
            channelProps).Value!;

        for (int i = 0; i < channelMesh.Nodes.Count; i++)
        {
            SectionNode node = channelMesh.Nodes[i];
            double sPos = posMx.NodalStresses[i].LongitudinalStressMpa;
            double sNeg = negMx.NodalStresses[i].LongitudinalStressMpa;

            if (node.ZMm > channelProps.CentroidZMm + 1e-9) Assert.True(sPos > 0.0, "+Mx must compress +z side.");
            if (node.ZMm < channelProps.CentroidZMm - 1e-9) Assert.True(sPos < 0.0, "+Mx must tension -z side.");
            Assert.Equal(-sPos, sNeg, precision: 12);
        }

        Assert.True(Math.Abs(posMx.MomentXIntegrationResidualNmm) < 1e-7);
        Assert.True(Math.Abs(negMx.MomentXIntegrationResidualNmm) < 1e-7);
        VerifyBackCalculationAgainstGauss3(channelMesh, posMx, channelProps);

        ReferenceStressResult posMz = ReferenceStressBuilder.BuildReferenceStress(
            channelMesh,
            LoadingDefinition.FromCentroidalResultants("pos-mz", new(0.0, 0.0, +1e6), "test"),
            channelProps).Value!;
        ReferenceStressResult negMz = ReferenceStressBuilder.BuildReferenceStress(
            channelMesh,
            LoadingDefinition.FromCentroidalResultants("neg-mz", new(0.0, 0.0, -1e6), "test"),
            channelProps).Value!;

        for (int i = 0; i < channelMesh.Nodes.Count; i++)
        {
            SectionNode node = channelMesh.Nodes[i];
            double sPos = posMz.NodalStresses[i].LongitudinalStressMpa;
            double sNeg = negMz.NodalStresses[i].LongitudinalStressMpa;

            if (node.XMm > channelProps.CentroidXMm + 1e-9) Assert.True(sPos < 0.0, "+Mz must tension +x side.");
            if (node.XMm < channelProps.CentroidXMm - 1e-9) Assert.True(sPos > 0.0, "+Mz must compress -x side.");
            Assert.Equal(-sPos, sNeg, precision: 12);
        }

        VerifyBackCalculationAgainstGauss3(channelMesh, posMz, channelProps);

        // 2) Combined (N, Mx, Mz) on asymmetric Z (Ixz != 0) + sign flip + proportional scaling invariance.
        using var doc = FrozenFixtureBenchmarkTests.LoadFixtureJson("derived_asymmetric_z_a01", "a01_report.json");
        SectionMesh asymMesh = FrozenFixtureBenchmarkTests.BuildMeshFromJson(
            "asym-z", doc.RootElement.GetProperty("node"), doc.RootElement.GetProperty("elem"), SectionTopologyKind.Open, 1.0);
        SectionPropertiesResult asymProps = SectionPropertiesCalculator.ComputeProperties(asymMesh).Value!;

        const double n0 = 15_000.0;
        const double mx0 = 1_200_000.0;
        const double mz0 = -450_000.0;
        ReferenceStressResult baseCombined = ReferenceStressBuilder.BuildReferenceStress(
            asymMesh, LoadingDefinition.FromCentroidalResultants("asym-comb", new(n0, mx0, mz0), "test"), asymProps).Value!;
        ReferenceStressResult flippedCombined = ReferenceStressBuilder.BuildReferenceStress(
            asymMesh, LoadingDefinition.FromCentroidalResultants("asym-comb-neg", new(-n0, -mx0, -mz0), "test"), asymProps).Value!;
        const double alpha = 3.75;
        ReferenceStressResult scaledCombined = ReferenceStressBuilder.BuildReferenceStress(
            asymMesh, LoadingDefinition.FromCentroidalResultants("asym-comb-scaled", new(alpha * n0, alpha * mx0, alpha * mz0), "test"), asymProps).Value!;

        for (int i = 0; i < asymMesh.Nodes.Count; i++)
        {
            double s = baseCombined.NodalStresses[i].LongitudinalStressMpa;
            Assert.Equal(-s, flippedCombined.NodalStresses[i].LongitudinalStressMpa, precision: 11);
            Assert.Equal(alpha * s, scaledCombined.NodalStresses[i].LongitudinalStressMpa, precision: 11);
        }

        Assert.True(Math.Abs(baseCombined.AxialForceIntegrationResidualN) < 1e-9);
        Assert.True(Math.Abs(baseCombined.MomentXIntegrationResidualNmm) < 1e-6);
        Assert.True(Math.Abs(baseCombined.MomentZIntegrationResidualNmm) < 1e-6);
        VerifyBackCalculationAgainstGauss3(asymMesh, baseCombined, asymProps);
    }

    [Fact]
    public void St170All41Thicknesses_SameMeshPropertiesPureBendingCompressionAndThreeTierCombined_PassAndMatchOuterContourLimits()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();

        for (int tTenths = 20; tTenths <= 60; tTenths++)
        {
            RoundedCornerSquareTubeParameters st170 = RoundedCornerSquareTubeParameters.CreateStandardSt170(
                thicknessTenthsMm: tTenths,
                materialId: steel.Id,
                straightSubdivisions: 8,
                cornerSubdivisions: 8);
            SectionDefinition def = SectionDefinition.FromPreset($"st170-t{tTenths}", $"ST170x170x{tTenths / 10.0:F1} R40", st170);
            SectionMesh mesh = SectionMeshBuilder.BuildMesh(def).Value!;

            OperationResult<SectionPropertiesResult> propRes = SectionPropertiesCalculator.ComputeProperties(mesh);
            Assert.True(propRes.IsSuccess);
            SectionPropertiesResult props = propRes.Value!;

            // Symmetry & unavailable checks for all 41 thicknesses.
            Assert.Equal(0.0, props.CentroidXMm, precision: 11);
            Assert.Equal(0.0, props.CentroidZMm, precision: 11);
            Assert.Equal(0.0, props.IxzMm4, precision: 11);
            FrozenFixtureBenchmarkTests.AssertRelClose(props.IxxMm4, props.IzzMm4, 1e-13);
            Assert.True(props.TorsionConstantJMm4.IsAvailable);
            Assert.True(props.TorsionConstantJMm4.Value!.Value > 0.0);
            Assert.False(props.PrincipalAxisAngleRad.IsAvailable);
            Assert.False(props.WarpingConstantCwMm6.IsAvailable);
            Assert.False(props.ShearCenterXMm.IsAvailable);
            Assert.False(props.ShearCenterZMm.IsAvailable);

            // Compare midline polygonal area against exact continuous concentric outer-minus-inner contour area:
            // A_exact = (170^2 - (4 - pi)*40^2) - ((170-2t)^2 - (4 - pi)*(40-t)^2) = t * (360 + 2*pi*(40 - t/2)).
            double t = tTenths / 10.0;
            double continuousExactArea = t * (360.0 + (2.0 * Math.PI * (40.0 - (0.5 * t))));
            // Inscribed polygon chords under-approximate corner arc by ~0.16% at nc=8; must stay strictly below continuous area.
            Assert.True(props.AreaMm2 < continuousExactArea);
            Assert.True((continuousExactArea - props.AreaMm2) / continuousExactArea < 0.002);

            // Run full standardized loading suite across ALL 41 thicknesses (2.0..6.0 mm).
            OperationResult<StandardizedLoadingCase> pureBend =
                StandardizedLoadingFactory.CreatePureBendingAboutX(mesh, $"st170-t{tTenths}-pb");
            Assert.True(pureBend.IsSuccess);
            Assert.Equal(StressRegime.MixedTensionCompression, pureBend.Value!.StressSummary.Regime);
            Assert.True(Math.Abs(pureBend.Value.ReferenceStress.MomentXIntegrationResidualNmm) < 1e-6);

            OperationResult<StandardizedLoadingCase> uniformComp =
                StandardizedLoadingFactory.CreateUniformAxialCompression(mesh, $"st170-t{tTenths}-comp");
            Assert.True(uniformComp.IsSuccess);
            Assert.Equal(StressRegime.FullCompression, uniformComp.Value!.StressSummary.Regime);
            FrozenFixtureBenchmarkTests.AssertRelClose(props.AreaMm2, uniformComp.Value.ReferenceStress.BackCalculatedAxialForceN, 1e-13);

            OperationResult<IReadOnlyList<StandardizedLoadingCase>> threeTiersRes =
                StandardizedLoadingFactory.CreateStandardThreeTierCombinedSuite(mesh, $"st170-t{tTenths}-comb");
            Assert.True(threeTiersRes.IsSuccess);
            IReadOnlyList<StandardizedLoadingCase> tiers = threeTiersRes.Value!;
            Assert.Equal(3, tiers.Count);

            // Tier 1: r = 0.5 (1:2) -> tension & compression coexist (-0.5s .. +1.5s)
            Assert.Equal(0.5, tiers[0].AxialToBendingStressRatio);
            Assert.Equal(StressRegime.MixedTensionCompression, tiers[0].StressSummary.Regime);
            double sPeak = tiers[0].PeakBendingCompressionStressMpa!.Value;
            FrozenFixtureBenchmarkTests.AssertRelClose(-0.5 * sPeak, tiers[0].StressSummary.MinStressMpa, 1e-12);
            FrozenFixtureBenchmarkTests.AssertRelClose(1.5 * sPeak, tiers[0].StressSummary.MaxStressMpa, 1e-12);

            // Tier 2: r = 1.0 (1:1) -> one side stress is zero (0 .. +2.0s)
            Assert.Equal(1.0, tiers[1].AxialToBendingStressRatio);
            Assert.Equal(StressRegime.ZeroStressAtMinimumFiber, tiers[1].StressSummary.Regime);
            Assert.True(Math.Abs(tiers[1].StressSummary.MinStressMpa) <= 1e-12 * sPeak);
            FrozenFixtureBenchmarkTests.AssertRelClose(2.0 * sPeak, tiers[1].StressSummary.MaxStressMpa, 1e-12);

            // Tier 3: r = 2.0 (2:1) -> full cross-section in compression (+1.0s .. +3.0s)
            Assert.Equal(2.0, tiers[2].AxialToBendingStressRatio);
            Assert.Equal(StressRegime.FullCompression, tiers[2].StressSummary.Regime);
            FrozenFixtureBenchmarkTests.AssertRelClose(1.0 * sPeak, tiers[2].StressSummary.MinStressMpa, 1e-12);
            FrozenFixtureBenchmarkTests.AssertRelClose(3.0 * sPeak, tiers[2].StressSummary.MaxStressMpa, 1e-12);

            // Verify exact back-calculation, strip tractions, and proportional scaling invariance for all 3 tiers.
            foreach (StandardizedLoadingCase tier in tiers)
            {
                ReferenceStressResult rs = tier.ReferenceStress;
                Assert.True(Math.Abs(rs.AxialForceIntegrationResidualN) <= 1e-10 * Math.Max(1.0, Math.Abs(rs.ReferenceAxialForceN)));
                Assert.True(Math.Abs(rs.MomentXIntegrationResidualNmm) <= 1e-10 * Math.Max(1.0, Math.Abs(rs.ReferenceMomentXMxNmm)));
                Assert.True(Math.Abs(rs.MomentZIntegrationResidualNmm) <= 1e-7);

                // Verify strip end tractions Ty = sigma * t (N/mm).
                Assert.Equal(mesh.Strips.Count, tier.StripEndTractions.Count);
                foreach (StripEndTraction tr in tier.StripEndTractions)
                {
                    Assert.Equal(tr.StartStressMpa * t, tr.StartTractionNPerMm, precision: 12);
                    Assert.Equal(tr.EndStressMpa * t, tr.EndTractionNPerMm, precision: 12);
                }

                // Proportional reference load scaling on representative thicknesses (2, 4, 6 mm) scales stresses linearly
                // so critical loads lambda(alpha * F) * (alpha * F) remain invariant.
                if (tTenths is 20 or 40 or 60)
                {
                    const double scale = 2.5;
                    var scaledLoad = LoadingDefinition.FromCentroidalResultants(
                        $"{tier.Loading.Id}_x2p5",
                        new CentroidalLoadingInput(
                            rs.ReferenceAxialForceN * scale,
                            rs.ReferenceMomentXMxNmm * scale,
                            rs.ReferenceMomentZMzNmm * scale),
                        "scaling-invariance");
                    ReferenceStressResult scaledRs = ReferenceStressBuilder.BuildReferenceStress(mesh, scaledLoad, props).Value!;
                    for (int k = 0; k < rs.NodalStresses.Count; k++)
                    {
                        Assert.Equal(rs.NodalStresses[k].LongitudinalStressMpa * scale, scaledRs.NodalStresses[k].LongitudinalStressMpa, precision: 11);
                    }

                    FrozenFixtureBenchmarkTests.AssertRelClose(rs.BackCalculatedAxialForceN * scale, scaledRs.BackCalculatedAxialForceN, 1e-12);
                    FrozenFixtureBenchmarkTests.AssertRelClose(rs.BackCalculatedMomentXMxNmm * scale, scaledRs.BackCalculatedMomentXMxNmm, 1e-12);
                }
            }
        }
    }

    [Fact]
    public void St170CornerRefinement_MidlinePropertiesConvergeMonotonicallyTowardContinuousAnalyticalValues()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        const double t = 4.0;
        double exactContinuousMidlineArea = t * (360.0 + (2.0 * Math.PI * (40.0 - (0.5 * t))));
        double exactOuterMinusInnerI = ComputeExactContinuousRoundedSquareI(170.0, 40.0) - ComputeExactContinuousRoundedSquareI(170.0 - (2.0 * t), 40.0 - t);

        int[] cornerSubdivisions = [2, 4, 8, 16, 32];
        double previousAreaErr = double.PositiveInfinity;
        double lastIxx = 0.0;

        foreach (int nc in cornerSubdivisions)
        {
            SectionDefinition def = SectionDefinition.FromPreset(
                $"st170-nc{nc}",
                $"ST170 nc={nc}",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(40, steel.Id, straightSubdivisions: 8, cornerSubdivisions: nc));
            SectionMesh mesh = SectionMeshBuilder.BuildMesh(def).Value!;
            SectionPropertiesResult props = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;

            double areaErr = exactContinuousMidlineArea - props.AreaMm2;
            Assert.True(areaErr > 0.0);
            Assert.True(areaErr < previousAreaErr);
            previousAreaErr = areaErr;
            lastIxx = props.IxxMm4;
        }

        // Thin-walled midline Ixx omits O(t^3) through-thickness self-inertia, so at nc=32 it stays slightly below solid outer-minus-inner I (~0.07% for t=4mm).
        double thinWalledVsSolidDiff = (exactOuterMinusInnerI - lastIxx) / exactOuterMinusInnerI;
        Assert.True(thinWalledVsSolidDiff > 0.0 && thinWalledVsSolidDiff < 0.002, $"Unexpected thin-walled vs solid diff: {thinWalledVsSolidDiff:E3}");
    }

    [Fact]
    public void NodalStressPath_DegenerateBending_ZeroStress_AllTension_AndErrorCases_HandledExplicitly()
    {
        // 1) Permuted nodal stresses matched strictly by NodeId.
        SectionNode[] nodes = [new(70, 0.0, 0.0), new(30, 0.0, 100.0), new(90, 50.0, 100.0)];
        SectionStrip[] strips = [new(1, 70, 30, 2.0, "S", "web"), new(2, 30, 90, 3.0, "S", "flange")];
        var mesh = new SectionMesh("l-angle", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, nodes, strips);

        // Permuted order [90, 70, 30]
        var nodalLoading = LoadingDefinition.FromNodalStresses(
            "nodal-permuted",
            [new(90, 20.0), new(70, -10.0), new(30, 20.0)],
            "unit-test");
        OperationResult<ReferenceStressResult> nodalRes = ReferenceStressBuilder.BuildReferenceStress(mesh, nodalLoading);
        Assert.True(nodalRes.IsSuccess);
        // Output order aligns to mesh.Nodes order [70, 30, 90].
        Assert.Equal([70, 30, 90], nodalRes.Value!.NodalStresses.Select(s => s.NodeId).ToArray());
        Assert.Equal([-10.0, 20.0, 20.0], nodalRes.Value.NodalStresses.Select(s => s.LongitudinalStressMpa).ToArray());

        // Variable-thickness strip tractions: strip 1 (t=2), strip 2 (t=3).
        IReadOnlyList<StripEndTraction> tractions = ReferenceStressBuilder.ComputeStripEndTractions(mesh, nodalRes.Value.NodalStresses);
        Assert.Equal(-20.0, tractions[0].StartTractionNPerMm, precision: 12);
        Assert.Equal(40.0, tractions[0].EndTractionNPerMm, precision: 12);
        Assert.Equal(60.0, tractions[1].StartTractionNPerMm, precision: 12);
        Assert.Equal(60.0, tractions[1].EndTractionNPerMm, precision: 12);

        // Missing or unknown node ID MUST fail cleanly.
        var missingNodeLoad = LoadingDefinition.FromNodalStresses("missing", [new(70, 1.0), new(30, 1.0)], "test");
        OperationResult<ReferenceStressResult> missingRes = ReferenceStressBuilder.BuildReferenceStress(mesh, missingNodeLoad);
        Assert.Equal(ExecutionStatus.Failed, missingRes.Status);
        Assert.Contains(missingRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.MissingNodeStress);

        var unknownNodeLoad = LoadingDefinition.FromNodalStresses("unknown", [new(70, 1.0), new(30, 1.0), new(999, 1.0)], "test");
        OperationResult<ReferenceStressResult> unknownRes = ReferenceStressBuilder.BuildReferenceStress(mesh, unknownNodeLoad);
        Assert.Equal(ExecutionStatus.Failed, unknownRes.Status);
        Assert.Contains(unknownRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.UnknownNodeStress);

        // Zero reference stress emits Warning; pure tension emits Info.
        OperationResult<ReferenceStressResult> zeroRes = ReferenceStressBuilder.BuildReferenceStress(
            mesh, LoadingDefinition.FromCentroidalResultants("zero", new(0.0, 0.0, 0.0), "test"));
        Assert.True(zeroRes.IsSuccess);
        Assert.Contains(zeroRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.ZeroReferenceStress && d.Severity == DiagnosticSeverity.Warning);

        OperationResult<ReferenceStressResult> tensionRes = ReferenceStressBuilder.BuildReferenceStress(
            mesh, LoadingDefinition.FromCentroidalResultants("tension", new(-10_000.0, 0.0, 0.0), "test"));
        Assert.True(tensionRes.IsSuccess);
        Assert.Contains(tensionRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.AllTensionStress);

        // Degenerate collinear section MUST reject non-zero bending (never silently zeroing NaN like helpers/stresgen.m),
        // while allowing pure axial compression.
        var flatPlate = new SectionMesh(
            "flat-plate",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            [new(1, 0.0, 0.0), new(2, 100.0, 0.0)],
            [new(1, 1, 2, 2.0, "S", "flat")]);

        OperationResult<ReferenceStressResult> plateAxial = ReferenceStressBuilder.BuildReferenceStress(
            flatPlate, LoadingDefinition.FromCentroidalResultants("plate-axial", new(200.0, 0.0, 0.0), "test"));
        Assert.True(plateAxial.IsSuccess);
        Assert.All(plateAxial.Value!.NodalStresses, s => Assert.Equal(1.0, s.LongitudinalStressMpa, precision: 12));

        OperationResult<ReferenceStressResult> plateBending = ReferenceStressBuilder.BuildReferenceStress(
            flatPlate, LoadingDefinition.FromCentroidalResultants("plate-bend", new(0.0, 1e6, 0.0), "test"));
        Assert.Equal(ExecutionStatus.Failed, plateBending.Status);
        Assert.Contains(plateBending.Diagnostics, d => d.Code == LoadingDiagnosticCodes.DegenerateBendingInertia);

        // Mismatched precomputed properties MUST be rejected.
        SectionPropertiesResult otherProps = SectionPropertiesCalculator.ComputeProperties(flatPlate).Value!;
        OperationResult<ReferenceStressResult> mismatch = ReferenceStressBuilder.BuildReferenceStress(mesh, nodalLoading, otherProps);
        Assert.Equal(ExecutionStatus.Failed, mismatch.Status);
        Assert.Contains(mismatch.Diagnostics, d => d.Code == LoadingDiagnosticCodes.MeshPropertiesMismatch);

        // Invalid ratio in StandardizedLoadingFactory MUST fail cleanly.
        OperationResult<StandardizedLoadingCase> badRatio =
            StandardizedLoadingFactory.CreateCombinedCompressionBending(mesh, "bad-r", axialToBendingStressRatio: 0.0);
        Assert.Equal(ExecutionStatus.Failed, badRatio.Status);
        Assert.Contains(badRatio.Diagnostics, d => d.Code == LoadingDiagnosticCodes.InvalidStressRatio);
    }

    private static void VerifyBackCalculationAgainstGauss3(
        SectionMesh mesh,
        ReferenceStressResult result,
        SectionPropertiesResult props)
    {
        var stressById = result.NodalStresses.ToDictionary(s => s.NodeId, s => s.LongitudinalStressMpa);
        double nGauss = 0.0, mxGauss = 0.0, mzGauss = 0.0;

        foreach (SectionStrip strip in mesh.Strips)
        {
            SectionNode a = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
            SectionNode b = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
            double len = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm);
            double ai = len * strip.ThicknessMm;
            double sa = stressById[a.Id];
            double sb = stressById[b.Id];

            foreach ((double xi, double w) in Gauss3)
            {
                double s = ((1.0 - xi) * sa) + (xi * sb);
                double rx = (((1.0 - xi) * a.XMm) + (xi * b.XMm)) - props.CentroidXMm;
                double rz = (((1.0 - xi) * a.ZMm) + (xi * b.ZMm)) - props.CentroidZMm;

                nGauss += w * ai * s;
                mxGauss += w * ai * s * rz;
                mzGauss -= w * ai * s * rx;
            }
        }

        double momentScale = Math.Max(1.0, Math.Max(Math.Abs(mxGauss), Math.Abs(mzGauss)));
        double forceScale = Math.Max(1.0, Math.Max(Math.Abs(nGauss), momentScale / Math.Max(1.0, Math.Sqrt(props.AreaMm2))));

        Assert.True(
            Math.Abs(nGauss - result.BackCalculatedAxialForceN) <= 1e-12 * forceScale,
            $"Gauss3 N={nGauss:R} vs Analytical N={result.BackCalculatedAxialForceN:R}");
        Assert.True(
            Math.Abs(mxGauss - result.BackCalculatedMomentXMxNmm) <= 1e-12 * momentScale,
            $"Gauss3 Mx={mxGauss:R} vs Analytical Mx={result.BackCalculatedMomentXMxNmm:R}");
        Assert.True(
            Math.Abs(mzGauss - result.BackCalculatedMomentZMzNmm) <= 1e-12 * momentScale,
            $"Gauss3 Mz={mzGauss:R} vs Analytical Mz={result.BackCalculatedMomentZMzNmm:R}");
    }

    /// <summary>
    /// Exact second moment of area Ixx = Izz of a solid square of side S with four quarter-circle rounded corners of radius R.
    /// Decomposed as: central rectangle (S - 2R) x S + two side rectangles R x (S - 2R) + four quarter-circles of radius R.
    /// </summary>
    private static double ComputeExactContinuousRoundedSquareI(double sideS, double radiusR)
    {
        double flat = sideS - (2.0 * radiusR);
        double iCenter = (flat * Math.Pow(sideS, 3)) / 12.0;
        double iSides = 2.0 * ((radiusR * Math.Pow(flat, 3)) / 12.0);
        // One quarter circle in first quadrant centered at (c, c) where c = S/2 - R:
        // integral(z^2 dA) over quarter disk of radius R with z = c + r*sin(phi):
        // = (pi/4 * R^2) * c^2 + 2 * c * (R^3 / 3) + (pi * R^4 / 16).
        double c = (0.5 * sideS) - radiusR;
        double iOneQuarterCircle = (0.25 * Math.PI * radiusR * radiusR * c * c)
            + (2.0 * c * Math.Pow(radiusR, 3) / 3.0)
            + (Math.PI * Math.Pow(radiusR, 4) / 16.0);
        return iCenter + iSides + (4.0 * iOneQuarterCircle);
    }
}
