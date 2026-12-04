using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.B;

public sealed class ContractInvariantTests
{
    [Fact]
    public void SectionDefinition_SupportsBothSt170PresetAndCustomManualMesh()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();

        RoundedCornerSquareTubeParameters st170 = RoundedCornerSquareTubeParameters.CreateStandardSt170(
            thicknessTenthsMm: 40,
            materialId: steel.Id);
        Assert.Equal(170.0, st170.OuterSideLengthMm, precision: 12);
        Assert.Equal(40.0, st170.CornerRadiusMm, precision: 12);
        Assert.Equal(4.0, st170.ThicknessMm, precision: 12);
        Assert.Equal(CornerRadiusBasis.OuterRadius, st170.CornerRadiusBasis);

        SectionDefinition presetSection = SectionDefinition.FromPreset("sec-st170-t40", "ST170x170x4.0 R40", st170);
        Assert.Equal(SectionGeometrySourceKind.PresetTemplate, presetSection.SourceKind);
        Assert.NotNull(presetSection.PresetParameters);
        Assert.Null(presetSection.CustomDefinition);

        // Custom manual node/strip section remains first-class in core contracts
        SectionNode[] customNodes =
        [
            new(10, 0.0, 0.0),
            new(20, 50.0, 0.0),
            new(30, 50.0, 100.0)
        ];
        SectionStrip[] customStrips =
        [
            new(100, 10, 20, 2.5, steel.Id, "flange-1", SectionRegionKind.Flange),
            new(200, 20, 30, 2.5, steel.Id, "corner-1", SectionRegionKind.Corner)
        ];
        var customDef = new CustomSectionDefinition(customNodes, customStrips, SectionTopologyKind.Open);
        SectionDefinition customSection = SectionDefinition.FromCustomMesh("sec-custom-1", "Custom Open Angle", customDef);

        Assert.Equal(SectionGeometrySourceKind.CustomManualMesh, customSection.SourceKind);
        Assert.Null(customSection.PresetParameters);
        Assert.NotNull(customSection.CustomDefinition);

        var mesh = new SectionMesh(
            sectionId: customSection.Id,
            sourceKind: SectionGeometrySourceKind.CustomManualMesh,
            topologyKind: SectionTopologyKind.Open,
            nodes: customNodes,
            strips: customStrips);

        Assert.Equal(3, mesh.Nodes.Count);
        Assert.Equal(2, mesh.Strips.Count);
        Assert.Equal([200], mesh.CornerStripIds);
        Assert.Equal(1, mesh.ExternalNodeIdToIndex[20]);
    }

    [Fact]
    public void SectionMesh_DetectsTopologyDefects()
    {
        SectionNode[] badNodes =
        [
            new(1, 0.0, 0.0),
            new(1, 10.0, 0.0), // duplicate node ID
            new(2, 0.0, 0.0)   // coincident with node 1
        ];
        SectionStrip[] badStrips =
        [
            new(1, 1, 2, 2.0, "m1", "r1"),   // zero length
            new(2, 1, 999, 2.0, "m1", "r1")  // missing end node
        ];

        IReadOnlyList<Diagnostic> diagnostics = SectionMesh.ValidateTopology(badNodes, badStrips);
        Assert.Contains(diagnostics, d => d.Code == "MESH_DUPLICATE_NODE_ID");
        Assert.Contains(diagnostics, d => d.Code == "MESH_ZERO_LENGTH_STRIP");
        Assert.Contains(diagnostics, d => d.Code == "MESH_MISSING_END_NODE");

        Assert.Throws<ArgumentException>(() =>
            new SectionMesh("bad-mesh", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, badNodes, badStrips));
    }

    [Fact]
    public void LoadingDefinition_EnforcesMutualExclusionBetweenResultantsAndNodalStress()
    {
        var centroidal = LoadingDefinition.FromCentroidalResultants(
            id: "load-pure-bending",
            centroidalLoading: new CentroidalLoadingInput(
                axialForceN: 0.0,
                momentXMxNmm: MomentNmm.FromKilonewtonMeters(1.0).Value,
                momentZMzNmm: 0.0),
            source: "ADR06 default +Mx = 1 kN*m");

        Assert.Equal(LoadingInputKind.CentroidalResultants, centroidal.InputKind);
        Assert.NotNull(centroidal.CentroidalLoading);
        Assert.Null(centroidal.NodalStresses);

        var nodal = LoadingDefinition.FromNodalStresses(
            id: "load-uniform-1mpa",
            nodalStresses: [new NodalStressEntry(1, 1.0), new NodalStressEntry(2, 1.0)],
            source: "ADR06 uniform 1 MPa compression");

        Assert.Equal(LoadingInputKind.NodalLongitudinalStress, nodal.InputKind);
        Assert.Null(nodal.CentroidalLoading);
        Assert.NotNull(nodal.NodalStresses);

        Assert.Throws<ArgumentException>(() =>
            LoadingDefinition.FromNodalStresses("dup-node", [new NodalStressEntry(1, 1.0), new NodalStressEntry(1, 2.0)], "UnitTest"));
    }

    [Fact]
    public void AnalysisInput_StrictlySeparatesSignatureHalfWavelengthAndPhysicalMemberLength()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        SectionMesh mesh = CreateMinimalValidMesh(steel.Id);
        LoadingDefinition loading = LoadingDefinition.FromNodalStresses("L1", [new(1, 1.0), new(2, 1.0)], "UnitTest");

        var sigSpec = new SignatureSweepSpecification([100.0, 500.0, 2_000.0]);
        Assert.Equal(EndConditionKind.SimplySupported, sigSpec.EndCondition);
        Assert.Equal([1], sigSpec.LongitudinalTerms);
        Assert.Equal(LengthParameterKind.HalfWavelength, sigSpec.LengthKind);

        AnalysisInput sigInput = AnalysisInput.CreateSignatureSweep("CASE-SIG-01", CaseOriginKind.Standardized, steel, mesh, loading, sigSpec);
        Assert.Equal(AnalysisType.SignatureCurve, sigInput.AnalysisType);
        Assert.NotNull(sigInput.SignatureSweep);
        Assert.Null(sigInput.MemberAnalysis);

        var memberSpec = new MemberAnalysisSpecification(6_000.0, EndConditionKind.SimplySupportedClamped, [1, 2, 3, 5]);
        Assert.Equal(LengthParameterKind.PhysicalMemberLength, memberSpec.LengthKind);

        AnalysisInput memberInput = AnalysisInput.CreateMemberAnalysis("CASE-MEM-01", CaseOriginKind.Standardized, steel, mesh, loading, memberSpec);
        Assert.Equal(AnalysisType.GeneralBoundaryMember, memberInput.AnalysisType);
        Assert.Null(memberInput.SignatureSweep);
        Assert.NotNull(memberInput.MemberAnalysis);

        Assert.Throws<ArgumentOutOfRangeException>(() => new SignatureSweepSpecification([0.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemberAnalysisSpecification(-100.0, EndConditionKind.ClampedClamped, [1]));
        Assert.Throws<ArgumentException>(() => new MemberAnalysisSpecification(3_000.0, EndConditionKind.ClampedClamped, [2, 1]));
    }

    [Fact]
    public void ComputedProperty_RepresentsUnavailableClosedSectionPropertiesExplicitly()
    {
        ComputedProperty<double> cwUnavailable = ComputedProperty<double>.Unavailable(
            CanonicalUnits.WarpingConstant,
            method: "cutwp_prop2 closed-section branch",
            reason: "cutwp_prop2 does not compute warping constant Cw for closed sections.");

        Assert.False(cwUnavailable.IsAvailable);
        Assert.Null(cwUnavailable.Value);
        Assert.False(string.IsNullOrWhiteSpace(cwUnavailable.UnavailableReason));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ComputedProperty<double>.Available(double.NaN, CanonicalUnits.WarpingConstant, "bad"));
        Assert.Throws<ArgumentException>(() =>
            ComputedProperty<double>.Unavailable(CanonicalUnits.WarpingConstant, "cutwp_prop2", "   "));
    }

    [Fact]
    public void ModeClassificationAndReconstruction_PreserveUnclassifiedBoundaryAndUnscaled3DContract()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        SectionMesh mesh = CreateMinimalValidMesh(steel.Id);
        DofMap dofMap = DofMap.Create([1, 2], [1, 2]);
        double[] rawVector = new double[dofMap.TotalDofCount];
        rawVector[0] = 1.0;

        ModeClassificationResult unclassified = ModeClassificationResult.CreateUnclassified(
            reason: "ST170 closed-section automatic classification has not passed independent validation.");

        Assert.Equal(ModeClassificationStatus.Unclassified, unclassified.Status);
        Assert.False(unclassified.IsEligibleForDesignCodeInput);
        Assert.NotNull(unclassified.UnclassifiedReason);

        var mode = new BucklingMode(
            modeIndex: 1,
            loadFactorLambda: 12.5,
            criticalAxialForceN: 0.0,
            criticalMomentXMxNmm: 12.5e6,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: rawVector,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: 1.0,
            normalizedResidual: 1e-12,
            clusterId: 0,
            classification: unclassified);

        // Mutating caller array must not affect immutable BucklingMode raw eigenvector.
        rawVector[0] = 999.0;
        Assert.Equal(1.0, mode.RawEigenvector.Span[0], precision: 12);

        var samplingRequest = new ModeSamplingRequest(
            caseId: "CASE-3D-01",
            mesh: mesh,
            mode: mode,
            lengthKind: LengthParameterKind.PhysicalMemberLength,
            lengthMm: 6_000.0,
            endCondition: EndConditionKind.SimplySupportedClamped);

        Assert.Equal(ModeSamplingRequest.DefaultLongitudinalSegmentsPerHalfWave, samplingRequest.LongitudinalSegmentsPerHalfWave);
        Assert.Equal([0.5], samplingRequest.CrossSectionSlicePositionsXi);

        var sampledMesh = new SampledModeMesh(
            CaseId: samplingRequest.CaseId,
            ModeIndex: mode.ModeIndex,
            LengthKind: samplingRequest.LengthKind,
            LengthMm: samplingRequest.LengthMm,
            EndCondition: samplingRequest.EndCondition,
            LongitudinalTerms: dofMap.LongitudinalTerms,
            Vertices: [new SampledModeVertex(new Point3DMm(0, 3000, 0), new Vector3D(0.1, 0.0, 0.2), 1, "r1", SectionRegionKind.Flat, 0.5, 0.0)],
            Triangles: [],
            CrossSectionSlices: [],
            IsValid: true,
            Diagnostics: []);

        Assert.Equal(ContractMetadata.RelativeModeShapeDisclaimer, sampledMesh.RelativeModeShapeDisclaimer);
    }

    [Fact]
    public void SolverAndBatchContracts_EnforceBufferDimensionsAndDefaultConcurrency()
    {
        var problem = new GeneralizedEigenProblem(
            dimension: 2,
            elasticStiffnessMatrix: new double[] { 4, 1, 1, 3 },
            geometricStiffnessMatrix: new double[] { 1, 0, 0, -1 },
            storageOrder: MatrixStorageOrder.ColumnMajor,
            precision: SolverPrecisionOptions.Default);

        Assert.Equal(2, problem.Dimension);
        Assert.Throws<ArgumentException>(() =>
            new GeneralizedEigenProblem(2, new double[3], new double[4], MatrixStorageOrder.ColumnMajor, SolverPrecisionOptions.Default));

        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        SectionMesh mesh = CreateMinimalValidMesh(steel.Id);
        LoadingDefinition loading = LoadingDefinition.FromNodalStresses("L1", [new(1, 1.0), new(2, 1.0)], "UnitTest");
        AnalysisInput case1 = AnalysisInput.CreateSignatureSweep("CASE-1", CaseOriginKind.Official, steel, mesh, loading, new SignatureSweepSpecification([100.0]));

        var batch = new BatchAnalysisRequest([case1]);
        Assert.Equal(1, batch.MaxDegreeOfParallelism);

        Assert.Throws<ArgumentException>(() => new BatchAnalysisRequest([case1, case1]));
    }

    private static SectionMesh CreateMinimalValidMesh(string materialId)
        => new(
            sectionId: "sec-min",
            sourceKind: SectionGeometrySourceKind.CustomManualMesh,
            topologyKind: SectionTopologyKind.Open,
            nodes: [new(1, 0.0, 0.0), new(2, 100.0, 0.0)],
            strips: [new(1, 1, 2, 2.0, materialId, "flat-1", SectionRegionKind.Flat)]);
}
