using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.E;

public sealed class FrozenFixtureBenchmarkTests
{
    private const double InchesToMillimeters = 25.4;
    private const double KipsToNewtons = 4_448.2216152605;
    private const double KsiToMpa = KipsToNewtons / (InchesToMillimeters * InchesToMillimeters);
    private const double KipInchToNmm = KipsToNewtons * InchesToMillimeters;

    [Fact]
    public void OfficialBatchCufsm5_PropertiesAndUniformCompression_MatchFrozenMatlabInUpstreamAndCanonicalUnits()
    {
        using JsonDocument doc = LoadFixtureJson("official_batchcufsm5", "metadata.json");
        JsonElement root = doc.RootElement;

        // Verify upstream material vs canonical default steel distinction is preserved.
        double[] propRow = ReadDoubleArray(root.GetProperty("prop"));
        MaterialDefinition upstreamMat = MaterialDefinition.CreateUpstreamPreserved(
            id: "100",
            name: "batchcufsm5-upstream-ksi",
            model: MaterialModel.IsotropicLinearElastic,
            ex: propRow[1],
            ey: propRow[2],
            nuX: propRow[3],
            nuY: propRow[4],
            shearModulus: propRow[5],
            source: "official_batchcufsm5/metadata.json");
        MaterialDefinition canonicalSteel = MaterialDefinition.CreateDefaultSteel();

        Assert.Equal(UnitSystemId.UpstreamPreserved, upstreamMat.UnitSystem);
        Assert.Equal(UnitSystemId.CanonicalMillimeterNewtonMpa, canonicalSteel.UnitSystem);
        Assert.Equal(29_500.0, upstreamMat.ExMpa);
        Assert.Equal(11_346.15, upstreamMat.ShearModulusMpa);
        Assert.Equal(210_000.0, canonicalSteel.ExMpa);

        // 1) Raw upstream units (in, kip, ksi) on the exact 19-node 18-strip doubler mesh.
        SectionMesh rawMesh = BuildMeshFromJson(
            sectionId: "official-batchcufsm5-raw-in",
            nodeArray: root.GetProperty("nodeBeforeStripmain"),
            elemArray: root.GetProperty("elemAfterDoubler"),
            topology: SectionTopologyKind.Open,
            lengthScale: 1.0);

        OperationResult<SectionPropertiesResult> rawPropsResult = SectionPropertiesCalculator.ComputeProperties(rawMesh);
        Assert.True(rawPropsResult.IsSuccess);
        SectionPropertiesResult rawProps = rawPropsResult.Value!;

        JsonElement expectedProps = root.GetProperty("sectionProperties");
        AssertRelClose(expectedProps.GetProperty("A").GetDouble(), rawProps.AreaMm2, 1e-12);
        AssertRelClose(expectedProps.GetProperty("xcg").GetDouble(), rawProps.CentroidXMm, 1e-12);
        AssertRelClose(expectedProps.GetProperty("zcg").GetDouble(), rawProps.CentroidZMm, 1e-12);
        AssertRelClose(expectedProps.GetProperty("Ixx").GetDouble(), rawProps.IxxMm4, 1e-12);
        AssertRelClose(expectedProps.GetProperty("Izz").GetDouble(), rawProps.IzzMm4, 1e-12);
        Assert.Equal(0.0, rawProps.IxzMm4, precision: 12);
        Assert.True(rawProps.PrincipalAxisAngleRad.IsAvailable);
        Assert.Equal(expectedProps.GetProperty("thetapRadRaw").GetDouble(), rawProps.PrincipalAxisAngleRad.Value!.Value, precision: 12);
        AssertRelClose(expectedProps.GetProperty("I11").GetDouble(), rawProps.PrincipalI1Mm4, 1e-12);
        AssertRelClose(expectedProps.GetProperty("I22").GetDouble(), rawProps.PrincipalI2Mm4, 1e-12);
        Assert.True(rawProps.TorsionConstantJMm4.IsAvailable);
        AssertRelClose(expectedProps.GetProperty("J").GetDouble(), rawProps.TorsionConstantJMm4.Value!.Value, 1e-12);
        Assert.True(rawProps.ShearCenterXMm.IsAvailable);
        AssertRelClose(expectedProps.GetProperty("Xs").GetDouble(), rawProps.ShearCenterXMm.Value!.Value, 1e-12);
        Assert.True(rawProps.ShearCenterZMm.IsAvailable);
        AssertRelClose(expectedProps.GetProperty("Ys").GetDouble(), rawProps.ShearCenterZMm.Value!.Value, 1e-12);
        Assert.True(rawProps.WarpingConstantCwMm6.IsAvailable);
        AssertRelClose(expectedProps.GetProperty("Cw").GetDouble(), rawProps.WarpingConstantCwMm6.Value!.Value, 1e-12);

        // Verify uniform compression P = 105 kip -> 50 ksi at every node and exact back-calculation.
        double expectedP = root.GetProperty("yieldMPOutputs").GetProperty("P").GetDouble();
        var rawCompression = LoadingDefinition.FromCentroidalResultants(
            id: "official-compression-raw",
            centroidalLoading: new CentroidalLoadingInput(expectedP, 0.0, 0.0),
            source: "official_batchcufsm5/metadata.json");
        OperationResult<ReferenceStressResult> rawStressResult = ReferenceStressBuilder.BuildReferenceStress(rawMesh, rawCompression, rawProps);
        Assert.True(rawStressResult.IsSuccess);
        ReferenceStressResult rawStress = rawStressResult.Value!;

        double[] expectedPreStripmainStresses = ReadNodeStressColumn(root.GetProperty("nodeBeforeStripmain"));
        Assert.Equal(expectedPreStripmainStresses.Length, rawStress.NodalStresses.Count);
        for (int i = 0; i < expectedPreStripmainStresses.Length; i++)
        {
            AssertRelClose(expectedPreStripmainStresses[i], rawStress.NodalStresses[i].LongitudinalStressMpa, 1e-12);
        }

        Assert.True(Math.Abs(rawStress.AxialForceIntegrationResidualN) <= 1e-12 * Math.Abs(expectedP));
        Assert.True(Math.Abs(rawStress.MomentXIntegrationResidualNmm) <= 1e-12);
        Assert.True(Math.Abs(rawStress.MomentZIntegrationResidualNmm) <= 1e-12);

        // 2) Dimensionally converted canonical SI units (mm, N, MPa, N*mm) verify exact length/force scaling.
        SectionMesh siMesh = BuildMeshFromJson(
            sectionId: "official-batchcufsm5-si-mm",
            nodeArray: root.GetProperty("nodeBeforeStripmain"),
            elemArray: root.GetProperty("elemAfterDoubler"),
            topology: SectionTopologyKind.Open,
            lengthScale: InchesToMillimeters);

        OperationResult<SectionPropertiesResult> siPropsResult = SectionPropertiesCalculator.ComputeProperties(siMesh);
        Assert.True(siPropsResult.IsSuccess);
        SectionPropertiesResult siProps = siPropsResult.Value!;

        double l = InchesToMillimeters;
        double l2 = l * l;
        double l4 = l2 * l2;
        double l6 = l4 * l2;

        AssertRelClose(rawProps.AreaMm2 * l2, siProps.AreaMm2, 1e-13);
        AssertRelClose(rawProps.CentroidXMm * l, siProps.CentroidXMm, 1e-13);
        AssertRelClose(rawProps.CentroidZMm * l, siProps.CentroidZMm, 1e-13);
        AssertRelClose(rawProps.IxxMm4 * l4, siProps.IxxMm4, 1e-13);
        AssertRelClose(rawProps.IzzMm4 * l4, siProps.IzzMm4, 1e-13);
        AssertRelClose(rawProps.TorsionConstantJMm4.Value!.Value * l4, siProps.TorsionConstantJMm4.Value!.Value, 1e-13);
        AssertRelClose(rawProps.ShearCenterXMm.Value!.Value * l, siProps.ShearCenterXMm.Value!.Value, 1e-13);
        AssertRelClose(rawProps.ShearCenterZMm.Value!.Value * l, siProps.ShearCenterZMm.Value!.Value, 1e-13);
        AssertRelClose(rawProps.WarpingConstantCwMm6.Value!.Value * l6, siProps.WarpingConstantCwMm6.Value!.Value, 1e-13);

        var siCompression = LoadingDefinition.FromCentroidalResultants(
            id: "official-compression-si",
            centroidalLoading: new CentroidalLoadingInput(expectedP * KipsToNewtons, 0.0, 0.0),
            source: "official_batchcufsm5 converted to SI");
        OperationResult<ReferenceStressResult> siStressResult = ReferenceStressBuilder.BuildReferenceStress(siMesh, siCompression, siProps);
        Assert.True(siStressResult.IsSuccess);
        foreach (NodalStressEntry entry in siStressResult.Value!.NodalStresses)
        {
            AssertRelClose(50.0 * KsiToMpa, entry.LongitudinalStressMpa, 1e-12);
        }

        // Also check pre-stresgen initial stresses via NodalLongitudinalStress back-calculation.
        double[] initialStresses = ReadNodeStressColumn(root.GetProperty("nodeAfterDoublerBeforeStresgen"));
        NodalStressEntry[] initialEntries = rawMesh.Nodes
            .Select((n, idx) => new NodalStressEntry(n.Id, initialStresses[idx]))
            .ToArray();
        var initialLoading = LoadingDefinition.FromNodalStresses("official-initial-demo", initialEntries, "nodeAfterDoublerBeforeStresgen");
        OperationResult<ReferenceStressResult> initialResult = ReferenceStressBuilder.BuildReferenceStress(rawMesh, initialLoading, rawProps);
        Assert.True(initialResult.IsSuccess);
        // Initial demo stress is antisymmetric (+50 at z=0, -50 at z=9) => N = 0, Mx < 0 (tension on +z).
        Assert.True(Math.Abs(initialResult.Value!.BackCalculatedAxialForceN) < 1e-10);
        Assert.True(initialResult.Value.BackCalculatedMomentXMxNmm < -300.0);
    }

    [Fact]
    public void DerivedPureBendingIndefinite_MatchesFrozenNodalStressesAndBackCalculatesAppliedMxx()
    {
        using JsonDocument doc = LoadFixtureJson("derived_small_suite", "pure_bending_indefinite.json");
        JsonElement root = doc.RootElement;

        SectionMesh mesh = BuildMeshFromJson(
            sectionId: "derived-pure-bending-in",
            nodeArray: root.GetProperty("node"),
            elemArray: root.GetProperty("elem"),
            topology: SectionTopologyKind.Open,
            lengthScale: 1.0);

        double mxxApplied = root.GetProperty("MxxApplied").GetDouble();
        var loading = LoadingDefinition.FromCentroidalResultants(
            id: "derived-pure-bending-mxx",
            centroidalLoading: new CentroidalLoadingInput(0.0, mxxApplied, 0.0),
            source: "derived_small_suite/pure_bending_indefinite.json");

        OperationResult<ReferenceStressResult> result = ReferenceStressBuilder.BuildReferenceStress(mesh, loading);
        Assert.True(result.IsSuccess);
        ReferenceStressResult stress = result.Value!;

        double[] expectedStresses = ReadNodeStressColumn(root.GetProperty("node"));
        Assert.Equal(expectedStresses.Length, stress.NodalStresses.Count);
        for (int i = 0; i < expectedStresses.Length; i++)
        {
            AssertRelClose(expectedStresses[i], stress.NodalStresses[i].LongitudinalStressMpa, 1e-12);
        }

        Assert.True(Math.Abs(stress.BackCalculatedAxialForceN) < 1e-12);
        AssertRelClose(mxxApplied, stress.BackCalculatedMomentXMxNmm, 1e-13);
        Assert.True(Math.Abs(stress.BackCalculatedMomentZMzNmm) < 1e-12);

        // Verify canonical SI conversion preserves exact scaled stresses and moment.
        SectionMesh siMesh = BuildMeshFromJson(
            sectionId: "derived-pure-bending-si",
            nodeArray: root.GetProperty("node"),
            elemArray: root.GetProperty("elem"),
            topology: SectionTopologyKind.Open,
            lengthScale: InchesToMillimeters);
        var siLoading = LoadingDefinition.FromCentroidalResultants(
            id: "derived-pure-bending-mxx-si",
            centroidalLoading: new CentroidalLoadingInput(0.0, mxxApplied * KipInchToNmm, 0.0),
            source: "derived_small_suite/pure_bending_indefinite.json (SI)");
        OperationResult<ReferenceStressResult> siResult = ReferenceStressBuilder.BuildReferenceStress(siMesh, siLoading);
        Assert.True(siResult.IsSuccess);
        for (int i = 0; i < expectedStresses.Length; i++)
        {
            AssertRelClose(expectedStresses[i] * KsiToMpa, siResult.Value!.NodalStresses[i].LongitudinalStressMpa, 1e-12);
        }
    }

    [Fact]
    public void DerivedClosedBox_MatchesFrozenPropertiesMarksUnavailableAndMatchesPureBendingAndCompression()
    {
        using JsonDocument doc = LoadFixtureJson("derived_small_suite", "closed_box.json");
        JsonElement root = doc.RootElement;

        SectionMesh mesh = BuildMeshFromJson(
            sectionId: "derived-closed-box",
            nodeArray: root.GetProperty("nodeUniform1MPa"),
            elemArray: root.GetProperty("elem"),
            topology: SectionTopologyKind.ClosedSingleLoop,
            lengthScale: 1.0);

        OperationResult<SectionPropertiesResult> propResult = SectionPropertiesCalculator.ComputeProperties(mesh);
        Assert.True(propResult.IsSuccess);
        SectionPropertiesResult props = propResult.Value!;

        JsonElement expected = root.GetProperty("helpersCutwpProp2");
        AssertRelClose(expected.GetProperty("A").GetDouble(), props.AreaMm2, 1e-14);
        Assert.Equal(expected.GetProperty("xcg").GetDouble(), props.CentroidXMm, precision: 12);
        Assert.Equal(expected.GetProperty("zcg").GetDouble(), props.CentroidZMm, precision: 12);
        AssertRelClose(expected.GetProperty("Ixx").GetDouble(), props.IxxMm4, 1e-14);
        AssertRelClose(expected.GetProperty("Izz").GetDouble(), props.IzzMm4, 1e-14);
        Assert.Equal(0.0, props.IxzMm4, precision: 12);
        AssertRelClose(expected.GetProperty("I11").GetDouble(), props.PrincipalI1Mm4, 1e-14);
        AssertRelClose(expected.GetProperty("I22").GetDouble(), props.PrincipalI2Mm4, 1e-14);

        // Closed single-loop Bredt-Batho J MUST be available and match cutwp_prop2 closed branch.
        Assert.True(props.TorsionConstantJMm4.IsAvailable);
        AssertRelClose(expected.GetProperty("J").GetDouble(), props.TorsionConstantJMm4.Value!.Value, 1e-14);

        // Closed-section Cw, shear center (Xs, Zs), and square equal-inertia PrincipalAxisAngleRad MUST be Unavailable with reasons.
        Assert.False(props.WarpingConstantCwMm6.IsAvailable);
        Assert.Null(props.WarpingConstantCwMm6.Value);
        Assert.False(string.IsNullOrWhiteSpace(props.WarpingConstantCwMm6.UnavailableReason));

        Assert.False(props.ShearCenterXMm.IsAvailable);
        Assert.Null(props.ShearCenterXMm.Value);
        Assert.False(string.IsNullOrWhiteSpace(props.ShearCenterXMm.UnavailableReason));

        Assert.False(props.ShearCenterZMm.IsAvailable);
        Assert.Null(props.ShearCenterZMm.Value);
        Assert.False(string.IsNullOrWhiteSpace(props.ShearCenterZMm.UnavailableReason));

        Assert.False(props.PrincipalAxisAngleRad.IsAvailable);
        Assert.Null(props.PrincipalAxisAngleRad.Value);
        Assert.False(string.IsNullOrWhiteSpace(props.PrincipalAxisAngleRad.UnavailableReason));

        Assert.Contains(props.Diagnostics, d => d.Code == SectionDiagnosticCodes.ClosedWarpingAndShearCenterUnavailable);
        Assert.Contains(props.Diagnostics, d => d.Code == SectionDiagnosticCodes.PrincipalAxisNonUnique);

        // Pure bending +Mx = 1 kN*m = 1e6 N*mm must match frozen nodePureBending1kNm.
        OperationResult<StandardizedLoadingCase> bendingCase =
            StandardizedLoadingFactory.CreatePureBendingAboutX(mesh, "closed-box-mx-1knm");
        Assert.True(bendingCase.IsSuccess);
        double[] expectedBendingStresses = ReadNodeStressColumn(root.GetProperty("nodePureBending1kNm"));
        for (int i = 0; i < expectedBendingStresses.Length; i++)
        {
            Assert.Equal(expectedBendingStresses[i], bendingCase.Value!.ReferenceStress.NodalStresses[i].LongitudinalStressMpa, precision: 12);
        }

        Assert.True(Math.Abs(bendingCase.Value!.ReferenceStress.AxialForceIntegrationResidualN) < 1e-10);
        Assert.True(Math.Abs(bendingCase.Value.ReferenceStress.MomentXIntegrationResidualNmm) < 1e-6);
        Assert.True(Math.Abs(bendingCase.Value.ReferenceStress.MomentZIntegrationResidualNmm) < 1e-6);

        // Uniform 1 MPa compression must match frozen nodeUniform1MPa.
        OperationResult<StandardizedLoadingCase> compCase =
            StandardizedLoadingFactory.CreateUniformAxialCompression(mesh, "closed-box-comp-1mpa");
        Assert.True(compCase.IsSuccess);
        foreach (NodalStressEntry entry in compCase.Value!.ReferenceStress.NodalStresses)
        {
            Assert.Equal(1.0, entry.LongitudinalStressMpa, precision: 13);
        }

        AssertRelClose(props.AreaMm2, compCase.Value.ReferenceStress.BackCalculatedAxialForceN, 1e-14);
    }

    [Fact]
    public void DerivedAsymmetricZ_PropertiesAndCentroidalBending_MatchFrozenMatlabExactly()
    {
        using JsonDocument doc = LoadFixtureJson("derived_asymmetric_z_a01", "a01_report.json");
        JsonElement root = doc.RootElement;

        SectionMesh mesh = BuildMeshFromJson(
            sectionId: "derived-asymmetric-z-a01",
            nodeArray: root.GetProperty("node"),
            elemArray: root.GetProperty("elem"),
            topology: SectionTopologyKind.Open,
            lengthScale: 1.0);

        OperationResult<SectionPropertiesResult> propResult = SectionPropertiesCalculator.ComputeProperties(mesh);
        Assert.True(propResult.IsSuccess);
        SectionPropertiesResult props = propResult.Value!;

        JsonElement expected = root.GetProperty("propertiesHelpers");
        AssertRelClose(expected.GetProperty("A").GetDouble(), props.AreaMm2, 1e-13);
        AssertRelClose(expected.GetProperty("xcg").GetDouble(), props.CentroidXMm, 1e-13);
        AssertRelClose(expected.GetProperty("zcg").GetDouble(), props.CentroidZMm, 1e-13);
        AssertRelClose(expected.GetProperty("Ixx").GetDouble(), props.IxxMm4, 1e-13);
        AssertRelClose(expected.GetProperty("Izz").GetDouble(), props.IzzMm4, 1e-13);
        AssertRelClose(expected.GetProperty("Ixz").GetDouble(), props.IxzMm4, 1e-13);
        Assert.True(props.PrincipalAxisAngleRad.IsAvailable);
        AssertRelClose(expected.GetProperty("thetaRad").GetDouble(), props.PrincipalAxisAngleRad.Value!.Value, 1e-13);
        AssertRelClose(expected.GetProperty("I11").GetDouble(), props.PrincipalI1Mm4, 1e-13);
        AssertRelClose(expected.GetProperty("I22").GetDouble(), props.PrincipalI2Mm4, 1e-13);
        Assert.True(props.TorsionConstantJMm4.IsAvailable);
        AssertRelClose(expected.GetProperty("J").GetDouble(), props.TorsionConstantJMm4.Value!.Value, 1e-13);
        Assert.True(props.ShearCenterXMm.IsAvailable);
        AssertRelClose(expected.GetProperty("Xs").GetDouble(), props.ShearCenterXMm.Value!.Value, 1e-13);
        Assert.True(props.ShearCenterZMm.IsAvailable);
        AssertRelClose(expected.GetProperty("Ys").GetDouble(), props.ShearCenterZMm.Value!.Value, 1e-13);
        Assert.True(props.WarpingConstantCwMm6.IsAvailable);
        AssertRelClose(expected.GetProperty("Cw").GetDouble(), props.WarpingConstantCwMm6.Value!.Value, 1e-13);

        // Verify unrestrained centroidal Mxx (+1e6) and Mzz (+1e6) match frozen helpers/analysis scenarios identically.
        JsonElement scenarios = root.GetProperty("scenarios");
        VerifyCentroidalScenario(mesh, props, FindScenario(scenarios, "centroidal_Mxx_unrestrained_helpers"), mx: 1e6, mz: 0.0);
        VerifyCentroidalScenario(mesh, props, FindScenario(scenarios, "centroidal_Mxx_unrestrained_analysis"), mx: 1e6, mz: 0.0);
        VerifyCentroidalScenario(mesh, props, FindScenario(scenarios, "centroidal_Mzz_unrestrained_helpers"), mx: 0.0, mz: 1e6);
    }

    private static void VerifyCentroidalScenario(
        SectionMesh mesh,
        SectionPropertiesResult props,
        JsonElement scenario,
        double mx,
        double mz)
    {
        var loading = LoadingDefinition.FromCentroidalResultants(
            id: scenario.GetProperty("scenarioId").GetString()!,
            centroidalLoading: new CentroidalLoadingInput(0.0, mx, mz, MomentAxisConvention.CentroidalGeometricAxes),
            source: "derived_asymmetric_z_a01/a01_report.json");

        OperationResult<ReferenceStressResult> result = ReferenceStressBuilder.BuildReferenceStress(mesh, loading, props);
        Assert.True(result.IsSuccess);
        ReferenceStressResult actual = result.Value!;

        double[] expectedStresses = ReadDoubleArray(scenario.GetProperty("nodalStresses"));
        Assert.Equal(expectedStresses.Length, actual.NodalStresses.Count);
        for (int i = 0; i < expectedStresses.Length; i++)
        {
            Assert.True(
                Math.Abs(actual.NodalStresses[i].LongitudinalStressMpa - expectedStresses[i]) < 1e-11,
                $"Node index {i}: expected {expectedStresses[i]}, got {actual.NodalStresses[i].LongitudinalStressMpa}");
        }

        Assert.True(Math.Abs(actual.AxialForceIntegrationResidualN) < 1e-9);
        Assert.True(Math.Abs(actual.MomentXIntegrationResidualNmm) < 1e-7);
        Assert.True(Math.Abs(actual.MomentZIntegrationResidualNmm) < 1e-7);

        // Verify max compression and min stress node IDs match frozen report.
        StressFieldSummary summary = ReferenceStressBuilder.SummarizeStressField(actual.NodalStresses);
        Assert.Equal(scenario.GetProperty("maxCompressionNode1Based").GetInt32(), summary.MaxStressNodeId);
        Assert.Equal(scenario.GetProperty("minStressNode1Based").GetInt32(), summary.MinStressNodeId);
    }

    internal static JsonDocument LoadFixtureJson(params string[] relativePathParts)
    {
        string repoRoot = LocateRepositoryRoot();
        string fullPath = Path.Combine(new[] { repoRoot, "benchmarks", "fixtures" }.Concat(relativePathParts).ToArray());
        Assert.True(File.Exists(fullPath), $"Frozen benchmark fixture not found: {fullPath}");
        return JsonDocument.Parse(File.ReadAllText(fullPath));
    }

    internal static SectionMesh BuildMeshFromJson(
        string sectionId,
        JsonElement nodeArray,
        JsonElement elemArray,
        SectionTopologyKind topology,
        double lengthScale)
    {
        var nodes = new List<SectionNode>();
        foreach (JsonElement row in nodeArray.EnumerateArray())
        {
            double[] vals = ReadDoubleArray(row);
            nodes.Add(new SectionNode(
                id: (int)Math.Round(vals[0]),
                xMm: vals[1] * lengthScale,
                zMm: vals[2] * lengthScale));
        }

        var strips = new List<SectionStrip>();
        foreach (JsonElement row in elemArray.EnumerateArray())
        {
            double[] vals = ReadDoubleArray(row);
            strips.Add(new SectionStrip(
                id: (int)Math.Round(vals[0]),
                startNodeId: (int)Math.Round(vals[1]),
                endNodeId: (int)Math.Round(vals[2]),
                thicknessMm: vals[3] * lengthScale,
                materialId: ((int)Math.Round(vals[4])).ToString(),
                regionId: "fixture-strip",
                regionKind: SectionRegionKind.Flat));
        }

        return new SectionMesh(
            sectionId: sectionId,
            sourceKind: SectionGeometrySourceKind.CustomManualMesh,
            topologyKind: topology,
            nodes: nodes,
            strips: strips);
    }

    internal static double[] ReadDoubleArray(JsonElement arrayElement)
        => arrayElement.EnumerateArray().Select(e => e.GetDouble()).ToArray();

    internal static double[] ReadNodeStressColumn(JsonElement nodeArray)
        => nodeArray.EnumerateArray().Select(row => ReadDoubleArray(row)[7]).ToArray();

    internal static JsonElement FindScenario(JsonElement scenarios, string scenarioId)
    {
        foreach (JsonElement s in scenarios.EnumerateArray())
        {
            if (string.Equals(s.GetProperty("scenarioId").GetString(), scenarioId, StringComparison.Ordinal))
            {
                return s;
            }
        }

        throw new InvalidOperationException($"Scenario '{scenarioId}' not found.");
    }

    internal static void AssertRelClose(double expected, double actual, double relTol)
    {
        double denom = Math.Max(Math.Abs(expected), 1.0);
        double relErr = Math.Abs(actual - expected) / denom;
        Assert.True(
            relErr <= relTol,
            $"Expected {expected:R}, got {actual:R} (relErr={relErr:E3} > {relTol:E3}).");
    }

    private static string LocateRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Animusphere.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException($"Could not locate Animusphere.slnx above '{AppContext.BaseDirectory}'.");
    }
}
