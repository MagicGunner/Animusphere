using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.E;

/// <summary>
/// Stage 1 of A-01-R verification: dual-frame midline integral closure across all 6 A01 sections x 12 load cases,
/// independent 5-point Gauss-Legendre cross-check, rotation cross-check of independently integrated resultants,
/// principal-vs-centroidal equivalence, Ixz retention, and AngleRad strong-typing / forgery protection.
/// </summary>
public sealed class A01RPrincipalAxisClosureTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _output = output;
    /// <summary>Dimensionless scaled closure residual threshold mandated by A-01-R / B2.</summary>
    internal const double ScaledClosureRelativeTolerance = 1e-11;

    /// <summary>Pre-declared absolute residual tolerance (N) for zero axial force targets (N_ref = 0 N).</summary>
    internal const double ZeroAxialForceAbsToleranceN = 1e-8;

    /// <summary>Pre-declared absolute residual tolerance (N*mm) for zero moment targets (M_ref = 0 N*mm).</summary>
    internal const double ZeroMomentAbsToleranceNmm = 1e-6;

    /// <summary>Dimensionless threshold below which a moment component is classified as a zero component relative to ||M||.</summary>
    internal const double ZeroMomentComponentRatio = 1e-12;

    /// <summary>Node-by-node stress equivalence tolerance (MPa) between geometric and principal frames.</summary>
    internal const double EquivalenceStressToleranceMpa = 1e-11;

    /// <summary>Independent 5-point Gauss-Legendre quadrature nodes and weights on [0, 1].</summary>
    private static readonly (double Xi, double Weight)[] Gauss5OnUnitInterval =
    [
        (0.5 * (1.0 - 0.906179845938663992797626878299), 0.5 * 0.236926885056189087514264040720),
        (0.5 * (1.0 - 0.538469310105683091036314420700), 0.5 * 0.478628670499366468041291514836),
        (0.5,                                            0.5 * 0.568888888888888888888888888889),
        (0.5 * (1.0 + 0.538469310105683091036314420700), 0.5 * 0.478628670499366468041291514836),
        (0.5 * (1.0 + 0.906179845938663992797626878299), 0.5 * 0.236926885056189087514264040720)
    ];

    internal sealed record A01SectionSpec(
        string Name,
        SectionTopologyKind Topology,
        SectionMesh Mesh,
        bool HasUniquePrincipalAxis);

    internal static IReadOnlyList<A01SectionSpec> BuildSixA01Sections()
    {
        (double X, double Z)[] ptsC =
        [
            (50, 15), (50, 7.5), (50, 0), (25, 0), (0, 0),
            (0, 100), (0, 200), (45, 200), (90, 200), (90, 185), (90, 170)
        ];

        (double X, double Z)[] ptsZ =
        [
            (-60, 20), (-60, 10), (-60, 0), (-30, 0), (0, 0),
            (0, 100), (0, 200), (40, 200), (80, 200), (80, 187.5), (80, 175)
        ];

        (double X, double Z)[] ptsShallowZ =
        [
            (160, 20), (160, 0), (80, 0), (0, 0), (0, 40),
            (0, 80), (-50, 80), (-100, 80), (-100, 65)
        ];

        (double X, double Z)[] ptsSq =
        [
            (0, 0), (83, 0), (166, 0), (166, 83),
            (166, 166), (83, 166), (0, 166), (0, 83)
        ];

        (double X, double Z)[] ptsRect0 =
        [
            (-50, -100), (0, -100), (50, -100), (50, 0),
            (50, 100), (0, 100), (-50, 100), (-50, 0)
        ];

        (double X, double Z)[] ptsRectRot30 = RotatePointsCcw(ptsRect0, AngleRad.FromDegrees(30.0));
        (double X, double Z)[] ptsCRot37 = RotatePointsCcw(ptsC, AngleRad.FromDegrees(37.0));

        return
        [
            new("AsymmetricC_200x90x50x2", SectionTopologyKind.Open,
                BuildChainMesh("AsymmetricC_200x90x50x2", SectionTopologyKind.Open, ptsC, 2.0, isClosed: false),
                HasUniquePrincipalAxis: true),
            new("AsymmetricZ_200x80x60x2", SectionTopologyKind.Open,
                BuildChainMesh("AsymmetricZ_200x80x60x2", SectionTopologyKind.Open, ptsZ, 2.0, isClosed: false),
                HasUniquePrincipalAxis: true),
            new("ShallowAsymmetricZ_80x160x100x2", SectionTopologyKind.Open,
                BuildChainMesh("ShallowAsymmetricZ_80x160x100x2", SectionTopologyKind.Open, ptsShallowZ, 2.0, isClosed: false),
                HasUniquePrincipalAxis: true),
            new("ClosedSquareTube_166x166x4", SectionTopologyKind.ClosedSingleLoop,
                BuildChainMesh("ClosedSquareTube_166x166x4", SectionTopologyKind.ClosedSingleLoop, ptsSq, 4.0, isClosed: true),
                HasUniquePrincipalAxis: false),
            new("ClosedRectTube_200x100x4_Rot30deg", SectionTopologyKind.ClosedSingleLoop,
                BuildChainMesh("ClosedRectTube_200x100x4_Rot30deg", SectionTopologyKind.ClosedSingleLoop, ptsRectRot30, 4.0, isClosed: true),
                HasUniquePrincipalAxis: true),
            new("AsymmetricC_200x90x50x2_Rot37deg", SectionTopologyKind.Open,
                BuildChainMesh("AsymmetricC_200x90x50x2_Rot37deg", SectionTopologyKind.Open, ptsCRot37, 2.0, isClosed: false),
                HasUniquePrincipalAxis: true)
        ];
    }

    internal static (double X, double Z)[] RotatePointsCcw((double X, double Z)[] points, AngleRad angle)
    {
        (double s, double c) = Math.SinCos(angle.Value);
        var rotated = new (double X, double Z)[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            (double x, double z) = points[i];
            rotated[i] = ((c * x) - (s * z), (s * x) + (c * z));
        }

        return rotated;
    }

    internal static SectionMesh BuildChainMesh(
        string sectionId,
        SectionTopologyKind topology,
        IReadOnlyList<(double X, double Z)> points,
        double thicknessMm,
        bool isClosed,
        bool includeContentHash = true)
    {
        var nodes = new SectionNode[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            nodes[i] = new SectionNode(i + 1, points[i].X, points[i].Z);
        }

        int stripCount = isClosed ? points.Count : points.Count - 1;
        var strips = new SectionStrip[stripCount];
        for (int i = 0; i < stripCount; i++)
        {
            int startId = i + 1;
            int endId = isClosed ? ((i + 1) % points.Count) + 1 : i + 2;
            strips[i] = new SectionStrip(i + 1, startId, endId, thicknessMm, "100", "a01-strip", SectionRegionKind.Flat);
        }

        string? contentHash = includeContentHash
            ? SectionMeshBuilder.ComputeContentHash(
                sectionId,
                SectionGeometrySourceKind.CustomManualMesh,
                topology,
                templateVersion: null,
                nodes,
                strips)
            : null;

        return new SectionMesh(
            sectionId: sectionId,
            sourceKind: SectionGeometrySourceKind.CustomManualMesh,
            topologyKind: topology,
            nodes: nodes,
            strips: strips,
            templateVersion: null,
            contentHash: contentHash);
    }

    [Fact]
    public void SixSectionsByTwelveA01Cases_DualFrameIntegralClosureAndEquivalence_PassAllAssertions()
    {
        using JsonDocument matlabDoc = LoadA01MatlabResultsJson();
        Dictionary<string, JsonElement> matlabBySection = matlabDoc.RootElement
            .GetProperty("sections")
            .EnumerateArray()
            .ToDictionary(s => s.GetProperty("name").GetString()!, s => s, StringComparer.Ordinal);

        IReadOnlyList<A01SectionSpec> sections = BuildSixA01Sections();
        Assert.Equal(6, sections.Count);

        const double axialN = 1.0e5;
        const double uniM = 1.0e6;
        const double biaxMx = 1.2e6;
        const double biaxMz = -0.5e6;
        const double combN = 8.0e4;

        foreach (A01SectionSpec spec in sections)
        {
            JsonElement matlabSection = matlabBySection[spec.Name];
            Dictionary<string, JsonElement> matlabCases = matlabSection
                .GetProperty("loadCases")
                .EnumerateArray()
                .ToDictionary(c => c.GetProperty("caseId").GetString()!, c => c, StringComparer.Ordinal);
            Assert.Equal(12, matlabCases.Count);

            OperationResult<SectionPropertiesResult> propRes = SectionPropertiesCalculator.ComputeProperties(spec.Mesh);
            Assert.True(propRes.IsSuccess, $"Properties failed on {spec.Name}.");
            SectionPropertiesResult props = propRes.Value!;

            if (!spec.HasUniquePrincipalAxis)
            {
                // Section #4 (ClosedSquareTube_166x166x4): equal principal inertias -> principal/dual-axis MUST be rejected,
                // while all accepted geometric-axis cases succeed and close to <= 1e-11.
                Assert.False(props.TryGetPrincipalAxisAngle(out _));

                (string CaseId, CentroidalLoadingInput Input)[] squareGeomCases =
                [
                    ("axial_N", CentroidalLoadingInput.FromGeometricAxes(axialN, 0.0, 0.0)),
                    ("geom_Mxx_unrestrained", CentroidalLoadingInput.FromGeometricAxes(0.0, uniM, 0.0)),
                    ("geom_Mzz_unrestrained", CentroidalLoadingInput.FromGeometricAxes(0.0, 0.0, uniM)),
                    ("biaxial_geom", CentroidalLoadingInput.FromGeometricAxes(0.0, biaxMx, biaxMz)),
                    ("combined_geom", CentroidalLoadingInput.FromGeometricAxes(combN, biaxMx, biaxMz))
                ];

                foreach ((string caseId, CentroidalLoadingInput input) in squareGeomCases)
                {
                    var load = LoadingDefinition.FromCentroidalResultants($"{spec.Name}_{caseId}", input, "a01-r");
                    OperationResult<ReferenceStressResult> geomRes = ReferenceStressBuilder.BuildReferenceStress(spec.Mesh, load, props);
                    Assert.True(geomRes.IsSuccess, $"{spec.Name}/{caseId} geometric build failed.");
                    AssertGeometricClosure(geomRes.Value!, $"{spec.Name}/{caseId}");
                    AssertMatchesMatlabHelpersStress(matlabCases[caseId], geomRes.Value!.NodalStresses, $"{spec.Name}/{caseId}");

                    // Dual-axis entry MUST reject non-unique principal axis even for geometric input, without auto-fallback.
                    OperationResult<PrincipalAxisResultants> dualRes =
                        PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(spec.Mesh, load);
                    Assert.Equal(ExecutionStatus.Failed, dualRes.Status);
                    Assert.Null(dualRes.Value);
                    Assert.Contains(dualRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisNonUnique);
                }

                // All principal-axis cases on the square tube MUST fail with LOAD_PRINCIPAL_AXIS_NON_UNIQUE and no result.
                CentroidalLoadingInput[] squarePrinInputs =
                [
                    CentroidalLoadingInput.FromPrincipalAxes(axialN, 0.0, 0.0),
                    CentroidalLoadingInput.FromPrincipalAxes(0.0, uniM, 0.0),
                    CentroidalLoadingInput.FromPrincipalAxes(0.0, 0.0, uniM),
                    CentroidalLoadingInput.FromPrincipalAxes(0.0, biaxMx, biaxMz),
                    CentroidalLoadingInput.FromPrincipalAxes(combN, biaxMx, biaxMz)
                ];

                foreach (CentroidalLoadingInput prinInput in squarePrinInputs)
                {
                    var load = LoadingDefinition.FromCentroidalResultants($"{spec.Name}_prin_rejected", prinInput, "a01-r");
                    OperationResult<PrincipalAxisResultants> direct =
                        PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(spec.Mesh, load);
                    OperationResult<PrincipalAxisResultants> withProps =
                        PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(spec.Mesh, load, props);

                    foreach (OperationResult<PrincipalAxisResultants> rejected in new[] { direct, withProps })
                    {
                        Assert.Equal(ExecutionStatus.Failed, rejected.Status);
                        Assert.Null(rejected.Value);
                        Assert.Contains(rejected.Diagnostics, d =>
                            d.Code == LoadingDiagnosticCodes.PrincipalAxisNonUnique &&
                            d.Reason.Contains("CentroidalGeometricAxes", StringComparison.Ordinal));
                    }
                }

                _output.WriteLine($"[A-01-R] {spec.Name}: PrincipalAxes=Rejected({LoadingDiagnosticCodes.PrincipalAxisNonUnique}), GeometricAxes=Pass");
                continue;
            }

            // Unique principal axis sections (5 of 6).
            Assert.True(props.TryGetPrincipalAxisAngle(out AngleRad angle), $"{spec.Name} must have unique principal axis.");
            (double m11Biax, double m22Biax) = MomentAxisTransformer.GeometricToPrincipalMoments(biaxMx, biaxMz, angle);

            double maxScaledRes = 0.0;
            double maxZeroNAbsN = 0.0;
            double maxZeroMAbsNmm = 0.0;
            double maxMatlabDiffMpa = 0.0;

            // Cases 1, 2, 4, 6, 7, 9, 10, 11, 12: all 9 physically valid load cases + principal axial equivalence.
            (string CaseId, CentroidalLoadingInput Input, string MatlabCaseId)[] validCases =
            [
                ("axial_N_geom",          CentroidalLoadingInput.FromGeometricAxes(axialN, 0.0, 0.0),    "axial_N"),
                ("axial_N_prin",          CentroidalLoadingInput.FromPrincipalAxes(axialN, 0.0, 0.0),    "axial_N"),
                ("geom_Mxx_unrestrained", CentroidalLoadingInput.FromGeometricAxes(0.0, uniM, 0.0),      "geom_Mxx_unrestrained"),
                ("geom_Mzz_unrestrained", CentroidalLoadingInput.FromGeometricAxes(0.0, 0.0, uniM),      "geom_Mzz_unrestrained"),
                ("prin_M11_deg",          CentroidalLoadingInput.FromPrincipalAxes(0.0, uniM, 0.0),      "prin_M11_deg"),
                ("prin_M22_deg",          CentroidalLoadingInput.FromPrincipalAxes(0.0, 0.0, uniM),      "prin_M22_deg"),
                ("biaxial_geom",          CentroidalLoadingInput.FromGeometricAxes(0.0, biaxMx, biaxMz), "biaxial_geom"),
                ("biaxial_prin_equiv",    CentroidalLoadingInput.FromPrincipalAxes(0.0, m11Biax, m22Biax), "biaxial_prin_equiv"),
                ("combined_geom",         CentroidalLoadingInput.FromGeometricAxes(combN, biaxMx, biaxMz), "combined_geom"),
                ("combined_prin_equiv",   CentroidalLoadingInput.FromPrincipalAxes(combN, m11Biax, m22Biax), "combined_prin_equiv")
            ];

            var resultsByCase = new Dictionary<string, PrincipalAxisResultants>(StringComparer.Ordinal);
            foreach ((string caseId, CentroidalLoadingInput input, string matlabCaseId) in validCases)
            {
                var load = LoadingDefinition.FromCentroidalResultants($"{spec.Name}_{caseId}", input, "a01-r");

                // Exercise both same-call overload and verified precomputed-properties overload.
                OperationResult<PrincipalAxisResultants> sameCall =
                    PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(spec.Mesh, load);
                OperationResult<PrincipalAxisResultants> precomputed =
                    PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(spec.Mesh, load, props);

                Assert.True(sameCall.IsSuccess, $"{spec.Name}/{caseId} same-call failed.");
                Assert.True(precomputed.IsSuccess, $"{spec.Name}/{caseId} precomputed failed.");

                PrincipalAxisResultants dual = sameCall.Value!;
                resultsByCase[caseId] = dual;

                Assert.Equal(input.AxisConvention, dual.InputAxes);
                Assert.Equal(angle, dual.Angle);
                AssertStressEntriesClose(dual.Geometric.NodalStresses, precomputed.Value!.Geometric.NodalStresses, 0.0, $"{spec.Name}/{caseId} overload parity");

                // 1) Scaled closure <= 1e-11 and explicit zero-quantity absolute tolerances in BOTH frames.
                AssertDualAxisClosure(dual, $"{spec.Name}/{caseId}");
                AccumulateResiduals(dual, ref maxScaledRes, ref maxZeroNAbsN, ref maxZeroMAbsNmm);

                // 2) Independent 5-point Gauss-Legendre quadrature cross-check in BOTH frames.
                AssertGauss5DualFrameCrossCheck(spec.Mesh, dual, props, angle, $"{spec.Name}/{caseId}");

                // 3) Cross-check: rotating back-calculated (Mx, Mz) by R(theta) agrees with independently integrated (M11, M22).
                AssertRotatedBackCalcCrossCheck(dual, angle, $"{spec.Name}/{caseId}");

                // 4) Exact match against A01 MATLAB helpers/stresgen.m nodal stresses (and canonical +M11 sign).
                double matlabDiff = AssertMatchesMatlabHelpersStress(matlabCases[matlabCaseId], dual.Geometric.NodalStresses, $"{spec.Name}/{caseId}");
                maxMatlabDiffMpa = Math.Max(maxMatlabDiffMpa, matlabDiff);

                // 5) Legacy wire schema preserved: ReferenceStressResult still has exactly 13 JSON fields.
                Assert.Equal(13, JsonSerializer.SerializeToElement(dual.Geometric).EnumerateObject().Count());
            }

            double maxEquivDiffMpa = Math.Max(
                MaxStressDiffMpa(resultsByCase["biaxial_geom"].Geometric.NodalStresses, resultsByCase["biaxial_prin_equiv"].Geometric.NodalStresses),
                MaxStressDiffMpa(resultsByCase["combined_geom"].Geometric.NodalStresses, resultsByCase["combined_prin_equiv"].Geometric.NodalStresses));

            _output.WriteLine(
                $"[A-01-R] {spec.Name}: theta={angle.ToDegrees():+0.000000;-0.000000;0.000000} deg, maxScaled={maxScaledRes:E2}, maxZeroN={maxZeroNAbsN:E2} N, maxZeroM={maxZeroMAbsNmm:E2} N*mm, maxEquivDiff={maxEquivDiffMpa:E2} MPa, maxMatlabDiff={maxMatlabDiffMpa:E2} MPa");

            // Principal-vs-centroidal equivalence checks across axial, pure Mxx, pure Mzz, biaxial, and combined loads.
            AssertStressEntriesClose(
                resultsByCase["axial_N_geom"].Geometric.NodalStresses,
                resultsByCase["axial_N_prin"].Geometric.NodalStresses,
                EquivalenceStressToleranceMpa,
                $"{spec.Name} axial equiv");

            AssertStressEntriesClose(
                resultsByCase["biaxial_geom"].Geometric.NodalStresses,
                resultsByCase["biaxial_prin_equiv"].Geometric.NodalStresses,
                EquivalenceStressToleranceMpa,
                $"{spec.Name} biaxial equiv");

            AssertStressEntriesClose(
                resultsByCase["combined_geom"].Geometric.NodalStresses,
                resultsByCase["combined_prin_equiv"].Geometric.NodalStresses,
                EquivalenceStressToleranceMpa,
                $"{spec.Name} combined equiv");

            // Also verify pure Mxx -> Principal and pure M11 -> Geometric roundtrip equivalence explicitly.
            (double m11FromMx, double m22FromMx) = MomentAxisTransformer.GeometricToPrincipalMoments(uniM, 0.0, angle);
            PrincipalAxisResultants prinEquivMxx = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
                spec.Mesh,
                LoadingDefinition.FromCentroidalResultants(
                    $"{spec.Name}_mxx_prin_equiv",
                    CentroidalLoadingInput.FromPrincipalAxes(0.0, m11FromMx, m22FromMx),
                    "a01-r")).Value!;
            AssertDualAxisClosure(prinEquivMxx, $"{spec.Name}/mxx_prin_equiv");
            AssertStressEntriesClose(
                resultsByCase["geom_Mxx_unrestrained"].Geometric.NodalStresses,
                prinEquivMxx.Geometric.NodalStresses,
                EquivalenceStressToleranceMpa,
                $"{spec.Name} pure Mxx equiv");

            (double mxFromM11, double mzFromM11) = MomentAxisTransformer.PrincipalToGeometricMoments(uniM, 0.0, angle);
            PrincipalAxisResultants geomEquivM11 = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
                spec.Mesh,
                LoadingDefinition.FromCentroidalResultants(
                    $"{spec.Name}_m11_geom_equiv",
                    CentroidalLoadingInput.FromGeometricAxes(0.0, mxFromM11, mzFromM11),
                    "a01-r")).Value!;
            AssertDualAxisClosure(geomEquivM11, $"{spec.Name}/m11_geom_equiv");
            AssertStressEntriesClose(
                resultsByCase["prin_M11_deg"].Geometric.NodalStresses,
                geomEquivM11.Geometric.NodalStresses,
                EquivalenceStressToleranceMpa,
                $"{spec.Name} pure M11 equiv");

            // Cases 3 & 5 (geom_Mxx_restrained, geom_Mzz_restrained):
            // Animusphere retains Ixz (unrestrained); forging Ixz=0 in precomputed properties MUST be rejected.
            if (Math.Abs(props.IxzMm4) > 1e-6)
            {
                SectionPropertiesResult forgedRestrainedProps = props with { IxzMm4 = 0.0 };
                OperationResult<PrincipalAxisResultants> forgedRes =
                    PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
                        spec.Mesh,
                        LoadingDefinition.FromCentroidalResultants(
                            $"{spec.Name}_forged_ixz0",
                            CentroidalLoadingInput.FromGeometricAxes(0.0, uniM, 0.0),
                            "a01-r"),
                        forgedRestrainedProps);
                Assert.Equal(ExecutionStatus.Failed, forgedRes.Status);
                Assert.Null(forgedRes.Value);
                Assert.Contains(forgedRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.MeshPropertiesMismatch);

                // Audit MATLAB restrained parasitic moments match exact closed-form -Mxx*Ixz/Ixx and -Mzz*Ixz/Izz.
                double[] matlabRestrainedMxx = FrozenFixtureBenchmarkTests.ReadDoubleArray(
                    matlabCases["geom_Mxx_restrained"].GetProperty("helpersStress"));
                DualAxisResultantBackCalculation restrainedMxxBack = PrincipalAxisReferenceStressBuilder.BackCalculateDualAxisResultants(
                    spec.Mesh,
                    spec.Mesh.Nodes.Select((n, idx) => new NodalStressEntry(n.Id, matlabRestrainedMxx[idx])).ToArray(),
                    props.CentroidXMm,
                    props.CentroidZMm,
                    angle);
                FrozenFixtureBenchmarkTests.AssertRelClose(-uniM * props.IxzMm4 / props.IxxMm4, restrainedMxxBack.MomentZMzNmm, 1e-11);

                double[] matlabRestrainedMzz = FrozenFixtureBenchmarkTests.ReadDoubleArray(
                    matlabCases["geom_Mzz_restrained"].GetProperty("helpersStress"));
                DualAxisResultantBackCalculation restrainedMzzBack = PrincipalAxisReferenceStressBuilder.BackCalculateDualAxisResultants(
                    spec.Mesh,
                    spec.Mesh.Nodes.Select((n, idx) => new NodalStressEntry(n.Id, matlabRestrainedMzz[idx])).ToArray(),
                    props.CentroidXMm,
                    props.CentroidZMm,
                    angle);
                FrozenFixtureBenchmarkTests.AssertRelClose(-uniM * props.IxzMm4 / props.IzzMm4, restrainedMzzBack.MomentXMxNmm, 1e-11);
            }

            // Case 8 (prin_M11_rawRadBug):
            // AngleRad strong typing + TryGetPrincipalAxisAngle + same-mesh angle check MUST reject deg-unit or misconverted rad-as-deg angles.
            SectionPropertiesResult degUnitProps = props with
            {
                PrincipalAxisAngleRad = ComputedProperty<double>.Available(angle.ToDegrees(), "deg", "forged-deg")
            };
            SectionPropertiesResult radAsDegProps = props with
            {
                PrincipalAxisAngleRad = ComputedProperty<double>.Available(AngleRad.FromDegrees(angle.Value).Value, CanonicalUnits.Angle, "forged-rad-as-deg")
            };

            var m11Load = LoadingDefinition.FromCentroidalResultants(
                $"{spec.Name}_forged_angle",
                CentroidalLoadingInput.FromPrincipalAxes(0.0, uniM, 0.0),
                "a01-r");

            foreach (SectionPropertiesResult badAngleProps in new[] { degUnitProps, radAsDegProps })
            {
                OperationResult<PrincipalAxisResultants> rejectedAngle =
                    PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(spec.Mesh, m11Load, badAngleProps);
                Assert.Equal(ExecutionStatus.Failed, rejectedAngle.Status);
                Assert.Null(rejectedAngle.Value);
                Assert.Contains(rejectedAngle.Diagnostics, d => d.Code == LoadingDiagnosticCodes.MeshPropertiesMismatch);
            }
        }
    }

    [Fact]
    public void SignFlipsScalingZeroLoadAndFullTension_CloseInBothFrames()
    {
        A01SectionSpec asymZ = BuildSixA01Sections().Single(s => s.Name == "AsymmetricZ_200x80x60x2");
        var baseLoad = LoadingDefinition.FromCentroidalResultants(
            "z-base", CentroidalLoadingInput.FromPrincipalAxes(5.0e4, 1.2e6, -4.5e5), "a01-r");
        var flippedLoad = LoadingDefinition.FromCentroidalResultants(
            "z-flip", CentroidalLoadingInput.FromPrincipalAxes(-5.0e4, -1.2e6, +4.5e5), "a01-r");
        const double alpha = 3.75;
        var scaledLoad = LoadingDefinition.FromCentroidalResultants(
            "z-scale", CentroidalLoadingInput.FromPrincipalAxes(alpha * 5.0e4, alpha * 1.2e6, alpha * -4.5e5), "a01-r");

        PrincipalAxisResultants baseRes = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(asymZ.Mesh, baseLoad).Value!;
        PrincipalAxisResultants flipRes = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(asymZ.Mesh, flippedLoad).Value!;
        PrincipalAxisResultants scaleRes = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(asymZ.Mesh, scaledLoad).Value!;

        AssertDualAxisClosure(baseRes, "z-base");
        AssertDualAxisClosure(flipRes, "z-flip");
        AssertDualAxisClosure(scaleRes, "z-scale");

        for (int i = 0; i < asymZ.Mesh.Nodes.Count; i++)
        {
            double s = baseRes.Geometric.NodalStresses[i].LongitudinalStressMpa;
            Assert.Equal(-s, flipRes.Geometric.NodalStresses[i].LongitudinalStressMpa, precision: 11);
            Assert.Equal(alpha * s, scaleRes.Geometric.NodalStresses[i].LongitudinalStressMpa, precision: 11);
        }

        // Zero principal load emits ZeroReferenceStress warning and closes identically to 0.
        OperationResult<PrincipalAxisResultants> zeroRes = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            asymZ.Mesh,
            LoadingDefinition.FromCentroidalResultants("z-zero", CentroidalLoadingInput.FromPrincipalAxes(0.0, 0.0, 0.0), "a01-r"));
        Assert.True(zeroRes.IsSuccess);
        Assert.Contains(zeroRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.ZeroReferenceStress && d.Severity == DiagnosticSeverity.Warning);
        AssertDualAxisClosure(zeroRes.Value!, "z-zero");

        // All-tension principal load emits AllTensionStress info and closes cleanly.
        OperationResult<PrincipalAxisResultants> tensionRes = PrincipalAxisReferenceStressBuilder.BuildExperimentalDualAxisStress(
            asymZ.Mesh,
            LoadingDefinition.FromCentroidalResultants("z-tension", CentroidalLoadingInput.FromPrincipalAxes(-5.0e5, 1.0e5, 0.0), "a01-r"));
        Assert.True(tensionRes.IsSuccess);
        Assert.Contains(tensionRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.AllTensionStress);
        AssertDualAxisClosure(tensionRes.Value!, "z-tension");
    }

    internal static void AssertDualAxisClosure(PrincipalAxisResultants result, string label)
    {
        AssertGeometricClosure(result.Geometric, label);

        double mNorm = double.Hypot(result.ReferenceMomentM11Nmm, result.ReferenceMomentM22Nmm);
        AssertMomentResidual(result.ReferenceMomentM11Nmm, result.BackCalculatedMomentM11Nmm, result.Moment11IntegrationResidualNmm, mNorm, $"{label}.M11");
        AssertMomentResidual(result.ReferenceMomentM22Nmm, result.BackCalculatedMomentM22Nmm, result.Moment22IntegrationResidualNmm, mNorm, $"{label}.M22");
    }

    internal static void AssertGeometricClosure(ReferenceStressResult geometric, string label)
    {
        double expectedAxialRes = geometric.BackCalculatedAxialForceN - geometric.ReferenceAxialForceN;
        Assert.True(Math.Abs(geometric.AxialForceIntegrationResidualN - expectedAxialRes) <= 1e-12 * Math.Max(1.0, Math.Abs(expectedAxialRes)));

        if (geometric.ReferenceAxialForceN == 0.0)
        {
            Assert.True(
                Math.Abs(geometric.AxialForceIntegrationResidualN) <= ZeroAxialForceAbsToleranceN,
                $"{label}.N zero-quantity residual {geometric.AxialForceIntegrationResidualN:E3} N > {ZeroAxialForceAbsToleranceN:E1} N");
        }
        else
        {
            double relErr = Math.Abs(geometric.AxialForceIntegrationResidualN) / Math.Abs(geometric.ReferenceAxialForceN);
            Assert.True(
                relErr <= ScaledClosureRelativeTolerance,
                $"{label}.N scaled residual {relErr:E3} > {ScaledClosureRelativeTolerance:E1}");
        }

        double mNorm = double.Hypot(geometric.ReferenceMomentXMxNmm, geometric.ReferenceMomentZMzNmm);
        AssertMomentResidual(geometric.ReferenceMomentXMxNmm, geometric.BackCalculatedMomentXMxNmm, geometric.MomentXIntegrationResidualNmm, mNorm, $"{label}.Mx");
        AssertMomentResidual(geometric.ReferenceMomentZMzNmm, geometric.BackCalculatedMomentZMzNmm, geometric.MomentZIntegrationResidualNmm, mNorm, $"{label}.Mz");
    }

    private static void AssertMomentResidual(
        double referenceNmm,
        double backCalcNmm,
        double reportedResidualNmm,
        double totalMomentNormNmm,
        string label)
    {
        double expectedResidual = backCalcNmm - referenceNmm;
        Assert.True(
            Math.Abs(reportedResidualNmm - expectedResidual) <= 1e-12 * Math.Max(1.0, Math.Abs(expectedResidual)),
            $"{label} reported residual {reportedResidualNmm:R} disagrees with back-ref {expectedResidual:R}");

        bool isZeroComponent = totalMomentNormNmm == 0.0 || Math.Abs(referenceNmm) <= ZeroMomentComponentRatio * totalMomentNormNmm;
        if (isZeroComponent)
        {
            Assert.True(
                Math.Abs(reportedResidualNmm) <= ZeroMomentAbsToleranceNmm,
                $"{label} zero-quantity residual {reportedResidualNmm:E3} N*mm > {ZeroMomentAbsToleranceNmm:E1} N*mm");
            if (totalMomentNormNmm > 0.0)
            {
                double normScaled = Math.Abs(reportedResidualNmm) / totalMomentNormNmm;
                Assert.True(
                    normScaled <= ScaledClosureRelativeTolerance,
                    $"{label} norm-scaled residual {normScaled:E3} > {ScaledClosureRelativeTolerance:E1}");
            }
        }
        else
        {
            double compScaled = Math.Abs(reportedResidualNmm) / Math.Abs(referenceNmm);
            double normScaled = Math.Abs(reportedResidualNmm) / totalMomentNormNmm;
            Assert.True(
                compScaled <= ScaledClosureRelativeTolerance,
                $"{label} component-scaled residual {compScaled:E3} > {ScaledClosureRelativeTolerance:E1}");
            Assert.True(
                normScaled <= ScaledClosureRelativeTolerance,
                $"{label} norm-scaled residual {normScaled:E3} > {ScaledClosureRelativeTolerance:E1}");
        }
    }

    internal static void AssertGauss5DualFrameCrossCheck(
        SectionMesh mesh,
        PrincipalAxisResultants result,
        SectionPropertiesResult props,
        AngleRad angle,
        string label)
    {
        var stressById = result.Geometric.NodalStresses.ToDictionary(e => e.NodeId, e => e.LongitudinalStressMpa);
        (double s, double c) = Math.SinCos(angle.Value);
        double nG = 0.0, mxG = 0.0, mzG = 0.0, m11G = 0.0, m22G = 0.0;

        foreach (SectionStrip strip in mesh.Strips)
        {
            SectionNode a = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
            SectionNode b = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
            double ai = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm) * strip.ThicknessMm;
            double sa = stressById[a.Id];
            double sb = stressById[b.Id];

            foreach ((double xi, double w) in Gauss5OnUnitInterval)
            {
                double sq = ((1.0 - xi) * sa) + (xi * sb);
                double rx = (((1.0 - xi) * a.XMm) + (xi * b.XMm)) - props.CentroidXMm;
                double rz = (((1.0 - xi) * a.ZMm) + (xi * b.ZMm)) - props.CentroidZMm;
                double x1 = (c * rx) + (s * rz);
                double z2 = (-s * rx) + (c * rz);

                double dA = w * ai;
                nG += sq * dA;
                mxG += sq * rz * dA;
                mzG -= sq * rx * dA;
                m11G += sq * z2 * dA;
                m22G -= sq * x1 * dA;
            }
        }

        double maxStressAbs = result.Geometric.NodalStresses.Max(e => Math.Abs(e.LongitudinalStressMpa));
        double maxRadiusMm = mesh.Nodes.Max(n => double.Hypot(n.XMm - props.CentroidXMm, n.ZMm - props.CentroidZMm));
        double nScale = Math.Max(1.0, Math.Max(Math.Abs(result.Geometric.BackCalculatedAxialForceN), maxStressAbs * props.AreaMm2));
        double mScale = Math.Max(
            1.0,
            Math.Max(
                double.Hypot(result.Geometric.BackCalculatedMomentXMxNmm, result.Geometric.BackCalculatedMomentZMzNmm),
                maxStressAbs * props.AreaMm2 * maxRadiusMm));

        Assert.True(Math.Abs(nG - result.Geometric.BackCalculatedAxialForceN) <= 1e-12 * nScale,
            $"{label} Gauss5 N mismatch: gauss={nG:R}, analytical={result.Geometric.BackCalculatedAxialForceN:R}, scale={nScale:E3}");
        Assert.True(Math.Abs(mxG - result.Geometric.BackCalculatedMomentXMxNmm) <= 1e-12 * mScale,
            $"{label} Gauss5 Mx mismatch: gauss={mxG:R}, analytical={result.Geometric.BackCalculatedMomentXMxNmm:R}, scale={mScale:E3}");
        Assert.True(Math.Abs(mzG - result.Geometric.BackCalculatedMomentZMzNmm) <= 1e-12 * mScale,
            $"{label} Gauss5 Mz mismatch: gauss={mzG:R}, analytical={result.Geometric.BackCalculatedMomentZMzNmm:R}, scale={mScale:E3}");
        Assert.True(Math.Abs(m11G - result.BackCalculatedMomentM11Nmm) <= 1e-12 * mScale,
            $"{label} Gauss5 M11 mismatch: gauss={m11G:R}, analytical={result.BackCalculatedMomentM11Nmm:R}, scale={mScale:E3}");
        Assert.True(Math.Abs(m22G - result.BackCalculatedMomentM22Nmm) <= 1e-12 * mScale,
            $"{label} Gauss5 M22 mismatch: gauss={m22G:R}, analytical={result.BackCalculatedMomentM22Nmm:R}, scale={mScale:E3}");
    }

    internal static void AssertRotatedBackCalcCrossCheck(PrincipalAxisResultants result, AngleRad angle, string label)
    {
        (double rotM11, double rotM22) = MomentAxisTransformer.GeometricToPrincipalMoments(
            result.Geometric.BackCalculatedMomentXMxNmm,
            result.Geometric.BackCalculatedMomentZMzNmm,
            angle);

        double mScale = Math.Max(1.0, double.Hypot(result.BackCalculatedMomentM11Nmm, result.BackCalculatedMomentM22Nmm));
        double tol = Math.Max(1e-12 * mScale, ZeroMomentAbsToleranceNmm * 1e-3);
        Assert.True(Math.Abs(rotM11 - result.BackCalculatedMomentM11Nmm) <= tol,
            $"{label} R(theta)*M_geom != M11_back: rot={rotM11:R}, direct={result.BackCalculatedMomentM11Nmm:R}");
        Assert.True(Math.Abs(rotM22 - result.BackCalculatedMomentM22Nmm) <= tol,
            $"{label} R(theta)*M_geom != M22_back: rot={rotM22:R}, direct={result.BackCalculatedMomentM22Nmm:R}");
    }

    internal static void AssertStressEntriesClose(
        IReadOnlyList<NodalStressEntry> expected,
        IReadOnlyList<NodalStressEntry> actual,
        double absTolMpa,
        string label)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].NodeId, actual[i].NodeId);
            double diff = Math.Abs(expected[i].LongitudinalStressMpa - actual[i].LongitudinalStressMpa);
            Assert.True(
                diff <= absTolMpa,
                $"{label} node {expected[i].NodeId}: expected {expected[i].LongitudinalStressMpa:R} MPa, got {actual[i].LongitudinalStressMpa:R} MPa (diff={diff:E3} > {absTolMpa:E1})");
        }
    }

    private static double AssertMatchesMatlabHelpersStress(
        JsonElement matlabCase,
        IReadOnlyList<NodalStressEntry> actual,
        string label)
    {
        double[] expected = FrozenFixtureBenchmarkTests.ReadDoubleArray(matlabCase.GetProperty("helpersStress"));
        Assert.Equal(expected.Length, actual.Count);
        double maxDiff = 0.0;
        for (int i = 0; i < expected.Length; i++)
        {
            double diff = Math.Abs(expected[i] - actual[i].LongitudinalStressMpa);
            maxDiff = Math.Max(maxDiff, diff);
            Assert.True(
                diff <= EquivalenceStressToleranceMpa,
                $"{label} vs MATLAB helpersStress node idx {i}: expected {expected[i]:R}, got {actual[i].LongitudinalStressMpa:R} (diff={diff:E3})");
        }

        return maxDiff;
    }

    private static double MaxStressDiffMpa(IReadOnlyList<NodalStressEntry> a, IReadOnlyList<NodalStressEntry> b)
    {
        double max = 0.0;
        for (int i = 0; i < a.Count; i++)
        {
            max = Math.Max(max, Math.Abs(a[i].LongitudinalStressMpa - b[i].LongitudinalStressMpa));
        }

        return max;
    }

    private static void AccumulateResiduals(
        PrincipalAxisResultants dual,
        ref double maxScaledRes,
        ref double maxZeroNAbsN,
        ref double maxZeroMAbsNmm)
    {
        ReferenceStressResult g = dual.Geometric;
        if (g.ReferenceAxialForceN == 0.0)
        {
            maxZeroNAbsN = Math.Max(maxZeroNAbsN, Math.Abs(g.AxialForceIntegrationResidualN));
        }
        else
        {
            maxScaledRes = Math.Max(maxScaledRes, Math.Abs(g.AxialForceIntegrationResidualN) / Math.Abs(g.ReferenceAxialForceN));
        }

        double mNorm = double.Hypot(g.ReferenceMomentXMxNmm, g.ReferenceMomentZMzNmm);
        foreach ((double reference, double residual) in new[]
        {
            (g.ReferenceMomentXMxNmm, g.MomentXIntegrationResidualNmm),
            (g.ReferenceMomentZMzNmm, g.MomentZIntegrationResidualNmm),
            (dual.ReferenceMomentM11Nmm, dual.Moment11IntegrationResidualNmm),
            (dual.ReferenceMomentM22Nmm, dual.Moment22IntegrationResidualNmm)
        })
        {
            if (mNorm == 0.0 || Math.Abs(reference) <= ZeroMomentComponentRatio * mNorm)
            {
                maxZeroMAbsNmm = Math.Max(maxZeroMAbsNmm, Math.Abs(residual));
            }
            else
            {
                maxScaledRes = Math.Max(maxScaledRes, Math.Abs(residual) / Math.Abs(reference));
            }
        }
    }

    private static JsonDocument LoadA01MatlabResultsJson()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            string candidate = Path.Combine(current.FullName, "experiments", "A01", "results_matlab.json");
            if (File.Exists(candidate))
            {
                return JsonDocument.Parse(File.ReadAllText(candidate));
            }

            current = current.Parent;
        }

        throw new InvalidOperationException($"Could not locate experiments/A01/results_matlab.json above '{AppContext.BaseDirectory}'.");
    }
}
