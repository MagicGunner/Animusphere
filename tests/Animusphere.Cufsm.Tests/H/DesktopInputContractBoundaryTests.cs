using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Longitudinal;
using Xunit;

namespace Animusphere.Cufsm.Tests.H;

/// <summary>
/// Core contract boundary tests backing Task H desktop input editing:
/// units conversion, material validation, four preset sections + discretization,
/// mutually exclusive loading, strict half-wavelength vs physical member length separation,
/// and A-01 principal-axis hold.
/// </summary>
public sealed class DesktopInputContractBoundaryTests
{
    [Fact]
    public void UnitConversions_RoundTripAccuratelyBetweenUiAndCanonicalUnits()
    {
        // Force: kN <-> N
        Assert.Equal(25_000.0, UnitConverter.KilonewtonsToNewtons(25.0), precision: 12);
        Assert.Equal(25.0, UnitConverter.NewtonsToKilonewtons(25_000.0), precision: 12);
        Assert.Equal(-12.5, ForceN.FromKilonewtons(-12.5).ToKilonewtons(), precision: 12);

        // Moment: kN*m <-> N*mm (1 kN*m = 1e6 N*mm)
        Assert.Equal(1_000_000.0, UnitConverter.KilonewtonMetersToNewtonMillimeters(1.0), precision: 12);
        Assert.Equal(1.0, UnitConverter.NewtonMillimetersToKilonewtonMeters(1_000_000.0), precision: 12);
        Assert.Equal(-3.75, MomentNmm.FromKilonewtonMeters(-3.75).ToKilonewtonMeters(), precision: 12);

        // Length: m <-> mm
        Assert.Equal(6_000.0, LengthMm.FromMeters(6.0).Value, precision: 12);
        Assert.Equal(6.0, new LengthMm(6_000.0).ToMeters(), precision: 12);

        // Angle: deg <-> rad
        Assert.Equal(45.0, AngleRad.FromDegrees(45.0).ToDegrees(), precision: 12);
    }

    [Theory]
    [InlineData(0.0, 0.3)]
    [InlineData(-100_000.0, 0.3)]
    [InlineData(double.NaN, 0.3)]
    [InlineData(double.PositiveInfinity, 0.3)]
    [InlineData(210_000.0, -1.0)]
    [InlineData(210_000.0, -1.2)]
    [InlineData(210_000.0, 0.5)]
    [InlineData(210_000.0, 0.6)]
    [InlineData(210_000.0, double.NaN)]
    public void MaterialInput_RejectsInvalidYoungsModulusOrPoissonsRatio(double eMpa, double nu)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MaterialDefinition.CreateIsotropic("mat-bad", "Invalid", eMpa, nu, "TaskHTest"));
    }

    [Fact]
    public void MaterialInput_DefaultAndCustomIsotropicDeriveConsistentShearModulus()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        Assert.Equal(210_000.0, steel.ExMpa, precision: 12);
        Assert.Equal(0.3, steel.NuX, precision: 12);
        Assert.Equal(210_000.0 / (2.0 * 1.3), steel.ShearModulusMpa, precision: 12);

        MaterialDefinition custom = MaterialDefinition.CreateIsotropic("mat-al", "Aluminum", 70_000.0, 0.33, "TaskHTest");
        Assert.Equal(70_000.0 / (2.0 * 1.33), custom.ShearModulusMpa, precision: 12);
        Assert.True(custom.IsShearModulusDerived);

        Assert.Throws<ArgumentException>(() =>
            MaterialDefinition.CreateIsotropic("mat-bad-g", "BadG", 210_000.0, 0.3, "TaskHTest", explicitShearModulusMpa: 65_000.0));
    }

    [Fact]
    public void AllFourPresetSections_BuildValidatedMeshesAndFreezeAnalysisInputs()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();

        PresetSectionParameters[] presets =
        [
            new ChannelSectionParameters(200.0, 75.0, 2.5, steel.Id, outerCornerRadiusMm: 0.0, straightSubdivisions: 4, cornerSubdivisions: 0),
            new LippedChannelSectionParameters(200.0, 75.0, 20.0, 2.5, steel.Id, outerCornerRadiusMm: 5.0, straightSubdivisions: 4, cornerSubdivisions: 4),
            new RectangularTubeSectionParameters(100.0, 150.0, 4.0, steel.Id, cornerRadiusMm: 8.0, CornerRadiusBasis.OuterRadius, straightSubdivisions: 6, cornerSubdivisions: 4),
            RoundedCornerSquareTubeParameters.CreateStandardSt170(thicknessTenthsMm: 40, materialId: steel.Id, straightSubdivisions: 8, cornerSubdivisions: 8)
        ];

        LoadingDefinition pureBending = LoadingDefinition.FromCentroidalResultants(
            "load-mx1",
            new CentroidalLoadingInput(0.0, MomentNmm.FromKilonewtonMeters(1.0).Value, 0.0),
            "ADR06 +Mx = 1 kN*m");

        var memberSpec = new MemberAnalysisSpecification(6_000.0, EndConditionKind.SimplySupportedClamped, [1, 2, 3]);

        foreach (PresetSectionParameters parameters in presets)
        {
            SectionDefinition section = SectionDefinition.FromPreset($"sec-{parameters.PresetKind}", parameters.PresetKind.ToString(), parameters);
            OperationResult<SectionMesh> meshResult = SectionMeshBuilder.BuildMesh(section);

            Assert.True(meshResult.IsSuccess, $"Preset {parameters.PresetKind} failed to build mesh.");
            Assert.NotNull(meshResult.Value);
            Assert.False(string.IsNullOrWhiteSpace(meshResult.Value!.ContentHash));

            AnalysisInput input = AnalysisInput.CreateMemberAnalysis(
                caseId: $"CASE-{parameters.PresetKind}",
                caseOrigin: CaseOriginKind.Standardized,
                material: steel,
                mesh: meshResult.Value,
                loading: pureBending,
                memberAnalysis: memberSpec);

            Assert.Equal(AnalysisType.GeneralBoundaryMember, input.AnalysisType);
            Assert.NotNull(input.MemberAnalysis);
            Assert.Null(input.SignatureSweep);
        }
    }

    [Fact]
    public void PresetDiscretization_RejectsInvalidGeometryAndReportsStructuredDiagnostics()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();

        // Rounded corner with zero corner subdivisions -> GEOM_CORNER_SUBDIVISIONS_REQUIRED
        var badCornerSub = new RectangularTubeSectionParameters(
            100.0, 150.0, 4.0, steel.Id, cornerRadiusMm: 10.0, CornerRadiusBasis.OuterRadius, straightSubdivisions: 4, cornerSubdivisions: 0);
        OperationResult<SectionMesh> badCornerResult = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-corner", "Bad Corner", badCornerSub));
        Assert.False(badCornerResult.IsSuccess);
        Assert.Contains(badCornerResult.Diagnostics, d => d.Code == GeometryDiagnosticCodes.CornerSubdivisionsRequired);

        // Opposing lips interfering -> GEOM_LIP_INTERFERENCE
        var lipInterference = new LippedChannelSectionParameters(
            100.0, 60.0, 55.0, 2.0, steel.Id, outerCornerRadiusMm: 0.0, straightSubdivisions: 4, cornerSubdivisions: 0);
        OperationResult<SectionMesh> lipResult = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-lip", "Lip Interference", lipInterference));
        Assert.False(lipResult.IsSuccess);
        Assert.Contains(lipResult.Diagnostics, d => d.Code == GeometryDiagnosticCodes.LipInterference);

        // Excess wall thickness -> GEOM_INVALID_WALL_THICKNESS
        var thickChannel = new ChannelSectionParameters(
            100.0, 50.0, 60.0, steel.Id, outerCornerRadiusMm: 0.0, straightSubdivisions: 4, cornerSubdivisions: 0);
        OperationResult<SectionMesh> thickResult = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("bad-thick", "Excess Thickness", thickChannel));
        Assert.False(thickResult.IsSuccess);
        Assert.Contains(thickResult.Diagnostics, d => d.Code == GeometryDiagnosticCodes.InvalidWallThickness);
    }

    [Fact]
    public void LoadingBoundary_EnforcesMutualExclusionNodalCoverageAndA01PrincipalAxisLock()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();
        SectionMesh st170Mesh = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset(
                "sec-st170-t30",
                "ST170x170x3.0",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(30, steel.Id, 4, 4))).Value!;

        // 1. A-01 lock: PrincipalAxes must remain unverified and rejected by AnalysisInput
        Assert.Equal(
            PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01,
            CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus);

        LoadingDefinition principalAxisLoad = LoadingDefinition.FromCentroidalResultants(
            "load-a01-locked",
            new CentroidalLoadingInput(0.0, 1_000_000.0, 0.0, MomentAxisConvention.PrincipalAxes),
            "Attempted A-01 principal axis load");

        Assert.Throws<NotSupportedException>(() =>
            AnalysisInput.CreateSignatureSweep(
                "CASE-A01",
                CaseOriginKind.Derived,
                steel,
                st170Mesh,
                principalAxisLoad,
                new SignatureSweepSpecification([100.0])));

        // 2. Nodal stress requires exact coverage of mesh nodes
        NodalStressEntry[] partialStresses = [new(st170Mesh.Nodes[0].Id, 1.0)];
        LoadingDefinition incompleteNodal = LoadingDefinition.FromNodalStresses("load-partial", partialStresses, "TaskHTest");
        Assert.Throws<ArgumentException>(() =>
            AnalysisInput.CreateSignatureSweep(
                "CASE-PARTIAL",
                CaseOriginKind.Derived,
                steel,
                st170Mesh,
                incompleteNodal,
                new SignatureSweepSpecification([100.0])));

        // 3. Full nodal coverage succeeds and leaves CentroidalLoading strictly null
        NodalStressEntry[] fullStresses = st170Mesh.Nodes.Select(n => new NodalStressEntry(n.Id, 1.0)).ToArray();
        LoadingDefinition uniformNodal = LoadingDefinition.FromNodalStresses("load-uniform", fullStresses, "ADR06 1 MPa");
        Assert.Null(uniformNodal.CentroidalLoading);
        Assert.NotNull(uniformNodal.NodalStresses);

        AnalysisInput validNodalInput = AnalysisInput.CreateSignatureSweep(
            "CASE-UNIFORM",
            CaseOriginKind.Standardized,
            steel,
            st170Mesh,
            uniformNodal,
            new SignatureSweepSpecification([50.0, 100.0, 500.0]));
        Assert.Equal(LoadingInputKind.NodalLongitudinalStress, validNodalInput.Loading.InputKind);
    }

    [Fact]
    public void AnalysisModes_StrictlySeparateHalfWavelengthFromPhysicalMemberLength()
    {
        // Signature Curve enforces HalfWavelength, S-S, and m = [1]
        var sigSpec = new SignatureSweepSpecification([50.0, 200.0, 1_000.0]);
        Assert.Equal(LengthParameterKind.HalfWavelength, sigSpec.LengthKind);
        Assert.Equal(EndConditionKind.SimplySupported, sigSpec.EndCondition);
        Assert.Equal([1], sigSpec.LongitudinalTerms);

        // LongitudinalExpansionSpec rejects mixing HalfWavelength with C-C, S-C, or multiple terms
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.Create(LengthParameterKind.HalfWavelength, 500.0, EndConditionKind.ClampedClamped, [1]));
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.Create(LengthParameterKind.HalfWavelength, 500.0, EndConditionKind.SimplySupportedClamped, [1]));
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.Create(LengthParameterKind.HalfWavelength, 500.0, EndConditionKind.SimplySupported, [1, 2]));
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.Create(LengthParameterKind.HalfWavelength, 500.0, EndConditionKind.SimplySupported, [2]));

        // Member analysis uses PhysicalMemberLength with all three v1 end conditions and ascending terms
        foreach (EndConditionKind bc in new[] { EndConditionKind.SimplySupported, EndConditionKind.ClampedClamped, EndConditionKind.SimplySupportedClamped })
        {
            var memSpec = new MemberAnalysisSpecification(6_000.0, bc, [1, 3, 5]);
            Assert.Equal(LengthParameterKind.PhysicalMemberLength, memSpec.LengthKind);
            Assert.Equal(bc, memSpec.EndCondition);
            Assert.Equal([1, 3, 5], memSpec.LongitudinalTerms);
        }

        // Invalid half-wavelengths and longitudinal terms are rejected
        Assert.Throws<ArgumentException>(() => new SignatureSweepSpecification([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SignatureSweepSpecification([100.0, 0.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SignatureSweepSpecification([-50.0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemberAnalysisSpecification(0.0, EndConditionKind.SimplySupported, [1]));
        Assert.Throws<ArgumentException>(() => new MemberAnalysisSpecification(3_000.0, EndConditionKind.ClampedClamped, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MemberAnalysisSpecification(3_000.0, EndConditionKind.ClampedClamped, [0, 1]));
        Assert.Throws<ArgumentException>(() => new MemberAnalysisSpecification(3_000.0, EndConditionKind.ClampedClamped, [1, 2, 2]));
        Assert.Throws<ArgumentException>(() => new MemberAnalysisSpecification(3_000.0, EndConditionKind.ClampedClamped, [3, 1]));
    }
}
