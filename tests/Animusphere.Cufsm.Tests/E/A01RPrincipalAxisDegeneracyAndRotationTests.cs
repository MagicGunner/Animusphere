using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.E;

/// <summary>
/// Stage 2 of A-01-R verification: +37 deg rigid-body rotation invariance, +30 deg rotated closed rectangle,
/// +90 deg principal-axis boundary (zero cosine without division by cos(theta)), non-unique/equal-inertia
/// rejection (square tube, 1-ULP perturbations, all 41 ST170 thicknesses), degenerate/collinear/near-collinear
/// and forged-property rejection, empty-hash provenance guard, and public A-01 lock preservation.
/// </summary>
public sealed class A01RPrincipalAxisDegeneracyAndRotationTests
{
    [Fact]
    public void RigidBodyRotationPlus37Deg_ClosedRectPlus30Deg_AndTopologyPermutations_PreservePrincipalStresses()
    {
        IReadOnlyList<A01RPrincipalAxisClosureTests.A01SectionSpec> sections = A01RPrincipalAxisClosureTests.BuildSixA01Sections();
        SectionMesh c0 = sections.Single(s => s.Name == "AsymmetricC_200x90x50x2").Mesh;
        SectionMesh c37 = sections.Single(s => s.Name == "AsymmetricC_200x90x50x2_Rot37deg").Mesh;
        SectionMesh rect30 = sections.Single(s => s.Name == "ClosedRectTube_200x100x4_Rot30deg").Mesh;

        SectionPropertiesResult p0 = SectionPropertiesCalculator.ComputeProperties(c0).Value!;
        SectionPropertiesResult p37 = SectionPropertiesCalculator.ComputeProperties(c37).Value!;
        SectionPropertiesResult pRect30 = SectionPropertiesCalculator.ComputeProperties(rect30).Value!;

        Assert.True(p0.TryGetPrincipalAxisAngle(out AngleRad th0));
        Assert.True(p37.TryGetPrincipalAxisAngle(out AngleRad th37));
        Assert.True(pRect30.TryGetPrincipalAxisAngle(out AngleRad thRect30));

        // 1) +37 deg angle shift and inertia invariants.
        double angleShiftDeg = ((th37.ToDegrees() - (th0.ToDegrees() + 37.0)) + 90.0) % 180.0 - 90.0;
        Assert.True(Math.Abs(angleShiftDeg) < 1e-12, $"Expected +37 deg shift, got residual {angleShiftDeg:E3} deg.");
        FrozenFixtureBenchmarkTests.AssertRelClose(p0.PrincipalI1Mm4, p37.PrincipalI1Mm4, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(p0.PrincipalI2Mm4, p37.PrincipalI2Mm4, 1e-13);

        // 2) Closed rectangular tube rotated +30 deg has exact analytical theta = +30 deg.
        Assert.True(Math.Abs(thRect30.ToDegrees() - 30.0) < 1e-12, $"Expected +30 deg, got {thRect30.ToDegrees():R}");

        // 3) Applying identical principal-axis loads (pure M11, pure M22, biaxial, combined) to c0 and c37 yields identical nodal stresses.
        (string Tag, CentroidalLoadingInput Input)[] principalLoads =
        [
            ("pure_M11", CentroidalLoadingInput.FromPrincipalAxes(0.0, 1.0e6, 0.0)),
            ("pure_M22", CentroidalLoadingInput.FromPrincipalAxes(0.0, 0.0, 1.0e6)),
            ("biaxial",  CentroidalLoadingInput.FromPrincipalAxes(0.0, 1.2e6, -0.5e6)),
            ("combined", CentroidalLoadingInput.FromPrincipalAxes(8.0e4, 1.2e6, -0.5e6))
        ];

        foreach ((string tag, CentroidalLoadingInput input) in principalLoads)
        {
            PrincipalAxisResultants r0 = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
                c0, LoadingDefinition.FromCentroidalResultants($"c0_{tag}", input, "a01-r")).Value!;
            PrincipalAxisResultants r37 = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
                c37, LoadingDefinition.FromCentroidalResultants($"c37_{tag}", input, "a01-r")).Value!;

            A01RPrincipalAxisClosureTests.AssertDualAxisClosure(r0, $"c0/{tag}");
            A01RPrincipalAxisClosureTests.AssertDualAxisClosure(r37, $"c37/{tag}");
            A01RPrincipalAxisClosureTests.AssertStressEntriesClose(
                r0.Geometric.NodalStresses,
                r37.Geometric.NodalStresses,
                A01RPrincipalAxisClosureTests.EquivalenceStressToleranceMpa,
                $"c0 vs c37 {tag}");
        }

        // 4) Covariance under +37 deg rotation for geometric-axis loading:
        //    rotating (Mx, Mz) CCW by +37 deg with the section yields identical nodal stresses.
        const double mx0 = 1.2e6;
        const double mz0 = -0.5e6;
        (double s37, double c37Val) = Math.SinCos(AngleRad.FromDegrees(37.0).Value);
        double mxRot = (c37Val * mx0) - (s37 * mz0);
        double mzRot = (s37 * mx0) + (c37Val * mz0);

        PrincipalAxisResultants g0 = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            c0, LoadingDefinition.FromCentroidalResultants("c0_geom_cov", CentroidalLoadingInput.FromGeometricAxes(8.0e4, mx0, mz0), "a01-r")).Value!;
        PrincipalAxisResultants g37 = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            c37, LoadingDefinition.FromCentroidalResultants("c37_geom_cov", CentroidalLoadingInput.FromGeometricAxes(8.0e4, mxRot, mzRot), "a01-r")).Value!;

        A01RPrincipalAxisClosureTests.AssertDualAxisClosure(g0, "c0/geom_cov");
        A01RPrincipalAxisClosureTests.AssertDualAxisClosure(g37, "c37/geom_cov");
        A01RPrincipalAxisClosureTests.AssertStressEntriesClose(
            g0.Geometric.NodalStresses,
            g37.Geometric.NodalStresses,
            A01RPrincipalAxisClosureTests.EquivalenceStressToleranceMpa,
            "c0 vs c37 geometric covariance");

        // 5) Reversal + strided renumbering invariance on AsymmetricZ.
        SectionMesh asymZ = sections.Single(s => s.Name == "AsymmetricZ_200x80x60x2").Mesh;
        SectionMesh permutedZ = SectionMeshTransforms.RenumberWithStride(
            SectionMeshTransforms.ReverseOrientation(asymZ, reverseStripSequence: true, reverseNodeSequence: true),
            nodeIdStart: 500, nodeIdStride: 13, stripIdStart: 900, stripIdStride: 7);

        var combPrinLoad = LoadingDefinition.FromCentroidalResultants(
            "z-perm-comb", CentroidalLoadingInput.FromPrincipalAxes(6.0e4, 1.1e6, -3.5e5), "a01-r");
        PrincipalAxisResultants zOrig = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(asymZ, combPrinLoad).Value!;
        PrincipalAxisResultants zPerm = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(permutedZ, combPrinLoad).Value!;

        A01RPrincipalAxisClosureTests.AssertDualAxisClosure(zPerm, "zPerm/comb");
        // Node sequence was reversed, so node k in asymZ corresponds to node (N - 1 - k) in permutedZ.
        int nNodes = asymZ.Nodes.Count;
        for (int k = 0; k < nNodes; k++)
        {
            double sOrig = zOrig.Geometric.NodalStresses[k].LongitudinalStressMpa;
            double sPerm = zPerm.Geometric.NodalStresses[nNodes - 1 - k].LongitudinalStressMpa;
            Assert.True(Math.Abs(sOrig - sPerm) <= 1e-11, $"Permuted Z stress mismatch at {k}: {sOrig:R} vs {sPerm:R}");
        }
    }

    [Fact]
    public void NinetyDegreePrincipalAxisBoundary_WideFlatBox_AvoidsCosineSingularityAndCloses()
    {
        // Wide flat symmetric box: 200 mm wide x 100 mm high, t = 4 mm => Ixx < Izz, Ixz = 0 => theta = +pi/2 (+90 deg).
        // Upstream helpers/MxxtoM11.m divides by cos(theta); Animusphere MomentAxisTransformer must never divide by cos(theta).
        (double X, double Z)[] ptsWide =
        [
            (-100, -50), (0, -50), (100, -50), (100, 0),
            (100, 50), (0, 50), (-100, 50), (-100, 0)
        ];
        SectionMesh wideBox = A01RPrincipalAxisClosureTests.BuildChainMesh(
            "WideFlatBox_200x100x4", SectionTopologyKind.ClosedSingleLoop, ptsWide, 4.0, isClosed: true);

        SectionPropertiesResult props = SectionPropertiesCalculator.ComputeProperties(wideBox).Value!;
        Assert.True(props.IxxMm4 < props.IzzMm4);
        Assert.Equal(0.0, props.IxzMm4, precision: 12);
        Assert.True(props.TryGetPrincipalAxisAngle(out AngleRad angle));
        Assert.Equal(Math.PI / 2.0, angle.Value, precision: 14);

        // At +90 deg: Mx = -M22, Mz = +M11; M11 = +Mz, M22 = -Mx.
        (double mxFromM11, double mzFromM11) = MomentAxisTransformer.PrincipalToGeometricMoments(1.0e6, 0.0, angle);
        Assert.True(Math.Abs(mxFromM11) <= 1e-9);
        FrozenFixtureBenchmarkTests.AssertRelClose(1.0e6, mzFromM11, 1e-14);

        (double mxFromM22, double mzFromM22) = MomentAxisTransformer.PrincipalToGeometricMoments(0.0, 1.0e6, angle);
        FrozenFixtureBenchmarkTests.AssertRelClose(-1.0e6, mxFromM22, 1e-14);
        Assert.True(Math.Abs(mzFromM22) <= 1e-9);

        PrincipalAxisResultants prinM11 = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            wideBox, LoadingDefinition.FromCentroidalResultants("wide-m11", CentroidalLoadingInput.FromPrincipalAxes(0.0, 1.0e6, 0.0), "a01-r")).Value!;
        PrincipalAxisResultants geomMz = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            wideBox, LoadingDefinition.FromCentroidalResultants("wide-mz", CentroidalLoadingInput.FromGeometricAxes(0.0, 0.0, 1.0e6), "a01-r")).Value!;

        PrincipalAxisResultants prinM22 = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            wideBox, LoadingDefinition.FromCentroidalResultants("wide-m22", CentroidalLoadingInput.FromPrincipalAxes(0.0, 0.0, 1.0e6), "a01-r")).Value!;
        PrincipalAxisResultants geomNegMx = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            wideBox, LoadingDefinition.FromCentroidalResultants("wide-neg-mx", CentroidalLoadingInput.FromGeometricAxes(0.0, -1.0e6, 0.0), "a01-r")).Value!;

        PrincipalAxisResultants prinComb = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            wideBox, LoadingDefinition.FromCentroidalResultants("wide-comb-p", CentroidalLoadingInput.FromPrincipalAxes(5.0e4, 1.2e6, -0.5e6), "a01-r")).Value!;
        PrincipalAxisResultants geomComb = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            wideBox, LoadingDefinition.FromCentroidalResultants("wide-comb-g", CentroidalLoadingInput.FromGeometricAxes(5.0e4, +0.5e6, 1.2e6), "a01-r")).Value!;

        foreach ((string name, PrincipalAxisResultants res) in new[]
        {
            ("wide-m11", prinM11), ("wide-mz", geomMz), ("wide-m22", prinM22),
            ("wide-neg-mx", geomNegMx), ("wide-comb-p", prinComb), ("wide-comb-g", geomComb)
        })
        {
            A01RPrincipalAxisClosureTests.AssertDualAxisClosure(res, name);
            A01RPrincipalAxisClosureTests.AssertGauss5DualFrameCrossCheck(wideBox, res, props, angle, name);
            A01RPrincipalAxisClosureTests.AssertRotatedBackCalcCrossCheck(res, angle, name);
        }

        A01RPrincipalAxisClosureTests.AssertStressEntriesClose(prinM11.Geometric.NodalStresses, geomMz.Geometric.NodalStresses, 1e-11, "+90deg M11 vs Mz");
        A01RPrincipalAxisClosureTests.AssertStressEntriesClose(prinM22.Geometric.NodalStresses, geomNegMx.Geometric.NodalStresses, 1e-11, "+90deg M22 vs -Mx");
        A01RPrincipalAxisClosureTests.AssertStressEntriesClose(prinComb.Geometric.NodalStresses, geomComb.Geometric.NodalStresses, 1e-11, "+90deg combined equiv");
    }

    [Fact]
    public void EqualInertiaAndNonUniquePrincipalAxis_SquareTubePerturbationsAndAll41St170_AreRejectedWithoutAutoFallback()
    {
        // 1) Square tube exact + 1e-12 mm X/Z perturbations (matching A01 specialChecks.squareTubeThetaSensitivity).
        (double X, double Z)[] ptsSqBase =
        [
            (0, 0), (83, 0), (166, 0), (166, 83),
            (166, 166), (83, 166), (0, 166), (0, 83)
        ];

        (double X, double Z)[] ptsSqPertX = ptsSqBase.ToArray();
        for (int i = 2; i <= 4; i++) ptsSqPertX[i] = (ptsSqPertX[i].X + 1e-12, ptsSqPertX[i].Z);

        (double X, double Z)[] ptsSqPertZ = ptsSqBase.ToArray();
        for (int i = 4; i <= 6; i++) ptsSqPertZ[i] = (ptsSqPertZ[i].X, ptsSqPertZ[i].Z + 1e-12);

        SectionMesh[] squareVariants =
        [
            A01RPrincipalAxisClosureTests.BuildChainMesh("sq-exact", SectionTopologyKind.ClosedSingleLoop, ptsSqBase, 4.0, isClosed: true),
            A01RPrincipalAxisClosureTests.BuildChainMesh("sq-pertX-1e-12", SectionTopologyKind.ClosedSingleLoop, ptsSqPertX, 4.0, isClosed: true),
            A01RPrincipalAxisClosureTests.BuildChainMesh("sq-pertZ-1e-12", SectionTopologyKind.ClosedSingleLoop, ptsSqPertZ, 4.0, isClosed: true)
        ];

        var prinLoad = LoadingDefinition.FromCentroidalResultants("sq-prin", CentroidalLoadingInput.FromPrincipalAxes(0.0, 1.0e6, 0.0), "a01-r");
        var geomLoad = LoadingDefinition.FromCentroidalResultants("sq-geom", CentroidalLoadingInput.FromGeometricAxes(8.0e4, 1.0e6, -0.5e6), "a01-r");

        foreach (SectionMesh sqMesh in squareVariants)
        {
            OperationResult<PrincipalAxisResultants> rejected =
                PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(sqMesh, prinLoad);
            Assert.Equal(ExecutionStatus.Failed, rejected.Status);
            Assert.Null(rejected.Value);
            Assert.Contains(rejected.Diagnostics, d =>
                d.Code == LoadingDiagnosticCodes.PrincipalAxisNonUnique &&
                d.Reason.Contains("CentroidalGeometricAxes", StringComparison.Ordinal));

            // Forging an available angle on a square tube MUST still be rejected as non-unique.
            SectionPropertiesResult realProps = SectionPropertiesCalculator.ComputeProperties(sqMesh).Value!;
            SectionPropertiesResult forgedAngleProps = realProps with
            {
                PrincipalAxisAngleRad = ComputedProperty<double>.Available(0.0, CanonicalUnits.Angle, "forged")
            };
            OperationResult<PrincipalAxisResultants> forgedRejected =
                PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(sqMesh, prinLoad, forgedAngleProps);
            Assert.Equal(ExecutionStatus.Failed, forgedRejected.Status);
            Assert.Null(forgedRejected.Value);
            Assert.Contains(forgedRejected.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisNonUnique);

            // Accepted geometric-axis loading MUST remain fully operational via legacy ReferenceStressBuilder.
            OperationResult<ReferenceStressResult> geomOk = ReferenceStressBuilder.BuildReferenceStress(sqMesh, geomLoad, realProps);
            Assert.True(geomOk.IsSuccess);
            A01RPrincipalAxisClosureTests.AssertGeometricClosure(geomOk.Value!, sqMesh.SectionId);
        }

        // 2) All 41 standardized ST170 rounded-corner square tube thicknesses (2.0..6.0 mm) MUST reject principal axes.
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        for (int tTenths = 20; tTenths <= 60; tTenths++)
        {
            SectionDefinition def = SectionDefinition.FromPreset(
                $"st170-a01r-t{tTenths}",
                $"ST170 t={tTenths / 10.0:F1}",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(tTenths, steel.Id, straightSubdivisions: 8, cornerSubdivisions: 8));
            SectionMesh mesh = SectionMeshBuilder.BuildMesh(def).Value!;

            OperationResult<PrincipalAxisResultants> rejected =
                PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(mesh, prinLoad);
            Assert.Equal(ExecutionStatus.Failed, rejected.Status);
            Assert.Null(rejected.Value);
            Assert.Contains(rejected.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisNonUnique);
        }
    }

    [Fact]
    public void DegenerateCollinearNearCollinearAndForgedProperties_AreStrictlyRejected()
    {
        // 1) Horizontal collinear flat plate (Ixx = 0, I2 = 0, det = 0).
        SectionMesh flatPlate = A01RPrincipalAxisClosureTests.BuildChainMesh(
            "flat-plate-0deg", SectionTopologyKind.Open, [(0.0, 0.0), (100.0, 0.0)], 2.0, isClosed: false);

        // 2) 45-degree tilted collinear flat plate (Ixx > 0, Izz > 0, det = Ixx*Izz - Ixz^2 = 0).
        SectionMesh tiltedPlate = A01RPrincipalAxisClosureTests.BuildChainMesh(
            "flat-plate-45deg", SectionTopologyKind.Open, [(0.0, 0.0), (50.0, 50.0), (100.0, 100.0)], 2.0, isClosed: false);

        // 3) Near-collinear tilted zigzag where I2 > 0 yet det / I1^2 <= 1e-12.
        (double X, double Z)[] nearCollinearPts = A01RPrincipalAxisClosureTests.RotatePointsCcw(
            [(0.0, 0.0), (50.0, 1e-5), (100.0, 0.0)], AngleRad.FromDegrees(30.0));
        SectionMesh nearCollinear = A01RPrincipalAxisClosureTests.BuildChainMesh(
            "near-collinear-30deg", SectionTopologyKind.Open, nearCollinearPts, 2.0, isClosed: false);

        LoadingDefinition[] testLoads =
        [
            LoadingDefinition.FromCentroidalResultants("deg-prin-bend", CentroidalLoadingInput.FromPrincipalAxes(0.0, 1.0e6, 0.0), "a01-r"),
            LoadingDefinition.FromCentroidalResultants("deg-prin-axial", CentroidalLoadingInput.FromPrincipalAxes(1.0e4, 0.0, 0.0), "a01-r"),
            LoadingDefinition.FromCentroidalResultants("deg-geom-bend", CentroidalLoadingInput.FromGeometricAxes(0.0, 1.0e6, 0.0), "a01-r")
        ];

        foreach (SectionMesh degMesh in new[] { flatPlate, tiltedPlate, nearCollinear })
        {
            foreach (LoadingDefinition load in testLoads)
            {
                OperationResult<PrincipalAxisResultants> rejected =
                    PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(degMesh, load);
                Assert.Equal(ExecutionStatus.Failed, rejected.Status);
                Assert.Null(rejected.Value);
                Assert.Contains(rejected.Diagnostics, d => d.Code == LoadingDiagnosticCodes.DegenerateBendingInertia);
            }

            // Accepted legacy geometric pure-axial load on degenerate sections MUST remain operational.
            var legacyAxial = LoadingDefinition.FromCentroidalResultants("legacy-axial", CentroidalLoadingInput.FromGeometricAxes(200.0, 0.0, 0.0), "a01-r");
            OperationResult<ReferenceStressResult> legacyOk = ReferenceStressBuilder.BuildReferenceStress(degMesh, legacyAxial);
            Assert.True(legacyOk.IsSuccess);
        }

        // 4) Forged/corrupted SectionPropertiesResult on a valid hashed AsymmetricZ mesh.
        SectionMesh asymZ = A01RPrincipalAxisClosureTests.BuildSixA01Sections().Single(s => s.Name == "AsymmetricZ_200x80x60x2").Mesh;
        SectionPropertiesResult validProps = SectionPropertiesCalculator.ComputeProperties(asymZ).Value!;
        var prinLoad = LoadingDefinition.FromCentroidalResultants("forged-check", CentroidalLoadingInput.FromPrincipalAxes(0.0, 1.0e6, 0.0), "a01-r");

        // Non-finite or non-positive area/centroid -> LOAD_INVALID_SECTION_PROPERTIES.
        foreach (SectionPropertiesResult badArea in new[]
        {
            validProps with { AreaMm2 = 0.0 },
            validProps with { AreaMm2 = -10.0 },
            validProps with { AreaMm2 = double.NaN },
            validProps with { CentroidXMm = double.PositiveInfinity },
            validProps with { CentroidZMm = double.NaN }
        })
        {
            OperationResult<PrincipalAxisResultants> res =
                PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(asymZ, prinLoad, badArea);
            Assert.Equal(ExecutionStatus.Failed, res.Status);
            Assert.Null(res.Value);
            Assert.Contains(res.Diagnostics, d => d.Code == LoadingDiagnosticCodes.InvalidSectionProperties);
        }

        // Non-finite, non-positive, misordered, or degenerate inertias -> LOAD_DEGENERATE_BENDING_INERTIA.
        foreach (SectionPropertiesResult badInertia in new[]
        {
            validProps with { IxxMm4 = 0.0 },
            validProps with { IzzMm4 = -1.0 },
            validProps with { IxzMm4 = double.PositiveInfinity },
            validProps with { PrincipalI1Mm4 = double.NaN },
            validProps with { PrincipalI2Mm4 = 0.0 },
            validProps with { PrincipalI2Mm4 = -5.0 },
            validProps with { PrincipalI2Mm4 = validProps.PrincipalI1Mm4 * 1.1 }
        })
        {
            OperationResult<PrincipalAxisResultants> res =
                PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(asymZ, prinLoad, badInertia);
            Assert.Equal(ExecutionStatus.Failed, res.Status);
            Assert.Null(res.Value);
            Assert.Contains(res.Diagnostics, d => d.Code == LoadingDiagnosticCodes.DegenerateBendingInertia);
        }

        // Inconsistent properties vs same-mesh tensor (same hash, tampered metrics or flipped angle sign) -> LOAD_MESH_PROPERTIES_MISMATCH.
        double theta = validProps.PrincipalAxisAngleRad.Value!.Value;
        foreach (SectionPropertiesResult tampered in new[]
        {
            validProps with { AreaMm2 = validProps.AreaMm2 * 1.01 },
            validProps with { CentroidXMm = validProps.CentroidXMm + 1.0 },
            validProps with { IxxMm4 = validProps.IxxMm4 * 1.01 },
            validProps with { PrincipalI1Mm4 = validProps.PrincipalI1Mm4 * 1.01 },
            validProps with { PrincipalAxisAngleRad = ComputedProperty<double>.Available(-theta, CanonicalUnits.Angle, "flipped-sign") }
        })
        {
            OperationResult<PrincipalAxisResultants> res =
                PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(asymZ, prinLoad, tampered);
            Assert.Equal(ExecutionStatus.Failed, res.Status);
            Assert.Null(res.Value);
            Assert.Contains(res.Diagnostics, d => d.Code == LoadingDiagnosticCodes.MeshPropertiesMismatch);
        }
    }

    [Fact]
    public void ProvenanceEmptyHashGuard_UnsupportedInput_Cancellation_AndPublicLockIntact()
    {
        // 1) Two null/empty hashes MUST NOT prove provenance for precomputed properties.
        (double X, double Z)[] ptsZ =
        [
            (-60, 20), (-60, 10), (-60, 0), (-30, 0), (0, 0),
            (0, 100), (0, 200), (40, 200), (80, 200), (80, 187.5), (80, 175)
        ];
        SectionMesh unhashedZ = A01RPrincipalAxisClosureTests.BuildChainMesh(
            "unhashed-z", SectionTopologyKind.Open, ptsZ, 2.0, isClosed: false, includeContentHash: false);
        Assert.Null(unhashedZ.ContentHash);

        SectionPropertiesResult unhashedProps = SectionPropertiesCalculator.ComputeProperties(unhashedZ).Value!;
        Assert.Null(unhashedProps.MeshContentHash);

        var prinLoad = LoadingDefinition.FromCentroidalResultants("unhashed-load", CentroidalLoadingInput.FromPrincipalAxes(0.0, 1.0e6, 0.0), "a01-r");

        // Precomputed overload rejects null/empty hashes.
        OperationResult<PrincipalAxisResultants> emptyHashRejected =
            PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(unhashedZ, prinLoad, unhashedProps);
        Assert.Equal(ExecutionStatus.Failed, emptyHashRejected.Status);
        Assert.Null(emptyHashRejected.Value);
        Assert.Contains(emptyHashRejected.Diagnostics, d => d.Code == LoadingDiagnosticCodes.MeshPropertiesMismatch);

        // Same-call overload succeeds because properties and stresses are computed on the exact same mesh instance.
        OperationResult<PrincipalAxisResultants> sameCallOk =
            PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(unhashedZ, prinLoad);
        Assert.True(sameCallOk.IsSuccess);
        A01RPrincipalAxisClosureTests.AssertDualAxisClosure(sameCallOk.Value!, "unhashed-same-call");

        // Mismatched non-empty hash or SectionId rejected.
        SectionMesh hashedZ = A01RPrincipalAxisClosureTests.BuildSixA01Sections().Single(s => s.Name == "AsymmetricZ_200x80x60x2").Mesh;
        SectionMesh hashedC = A01RPrincipalAxisClosureTests.BuildSixA01Sections().Single(s => s.Name == "AsymmetricC_200x90x50x2").Mesh;
        SectionPropertiesResult propsC = SectionPropertiesCalculator.ComputeProperties(hashedC).Value!;
        OperationResult<PrincipalAxisResultants> crossMeshRejected =
            PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(hashedZ, prinLoad, propsC);
        Assert.Equal(ExecutionStatus.Failed, crossMeshRejected.Status);
        Assert.Contains(crossMeshRejected.Diagnostics, d => d.Code == LoadingDiagnosticCodes.MeshPropertiesMismatch);

        // 2) NodalLongitudinalStress rejected cleanly by dual-axis centroidal entry.
        var nodalLoad = LoadingDefinition.FromNodalStresses(
            "nodal-unsupported",
            hashedZ.Nodes.Select(n => new NodalStressEntry(n.Id, 10.0)).ToArray(),
            "a01-r");
        OperationResult<PrincipalAxisResultants> nodalRejected =
            PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(hashedZ, nodalLoad);
        Assert.Equal(ExecutionStatus.Failed, nodalRejected.Status);
        Assert.Contains(nodalRejected.Diagnostics, d => d.Code == LoadingDiagnosticCodes.UnsupportedInputKind);

        // 3) Cancellation returns Cancelled cleanly.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        OperationResult<PrincipalAxisResultants> cancelled =
            PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(hashedZ, prinLoad, cts.Token);
        Assert.Equal(ExecutionStatus.Cancelled, cancelled.Status);
        Assert.Contains(cancelled.Diagnostics, d => d.Code == LoadingDiagnosticCodes.Cancelled);

        // 4) Public A-01 locks and internal visibility MUST remain strictly intact.
        Assert.False(typeof(PrincipalAxisReferenceStressBuilder).IsPublic);
        Assert.False(typeof(MomentAxisTransformer).IsPublic);
        Assert.Equal(
            PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01,
            CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus);

        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("100");
        foreach (A01RPrincipalAxisClosureTests.A01SectionSpec spec in A01RPrincipalAxisClosureTests.BuildSixA01Sections())
        {
            SectionPropertiesResult props = SectionPropertiesCalculator.ComputeProperties(spec.Mesh).Value!;
            OperationResult<ReferenceStressResult> pubDirect = ReferenceStressBuilder.BuildReferenceStress(spec.Mesh, prinLoad);
            OperationResult<ReferenceStressResult> pubPre = ReferenceStressBuilder.BuildReferenceStress(spec.Mesh, prinLoad, props);

            Assert.Equal(ExecutionStatus.Failed, pubDirect.Status);
            Assert.Null(pubDirect.Value);
            Assert.Contains(pubDirect.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisLockedA01);

            Assert.Equal(ExecutionStatus.Failed, pubPre.Status);
            Assert.Null(pubPre.Value);
            Assert.Contains(pubPre.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisLockedA01);

            Assert.Throws<NotSupportedException>(() =>
                AnalysisInput.CreateSignatureSweep("lock-sweep", CaseOriginKind.Derived, steel, spec.Mesh, prinLoad, new SignatureSweepSpecification([100.0])));
            Assert.Throws<NotSupportedException>(() =>
                AnalysisInput.CreateMemberAnalysis("lock-member", CaseOriginKind.Derived, steel, spec.Mesh, prinLoad, new MemberAnalysisSpecification(1000.0, EndConditionKind.SimplySupported, [1])));
        }
    }
}
