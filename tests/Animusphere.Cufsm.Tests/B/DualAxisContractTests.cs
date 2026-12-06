using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.B;

public sealed class DualAxisContractTests
{
    private static ComputedProperty<double> Angle(double value, string unit = "rad") =>
        ComputedProperty<double>.Available(value, unit, "synthetic");

    private static SectionPropertiesResult Section()
    {
        var missing = ComputedProperty<double>.Unavailable("1", "synthetic", "unused");
        return new("s", "mesh", "synthetic", "1", 12, 0, 0, 4, 9, 0, 9, 4,
            Angle(Math.PI / 2), missing, missing, missing, missing, []);
    }

    [Fact]
    public void FactoriesKeepLegacySlotsAndSchema()
    {
        Assert.Equal("1.0.0", ContractMetadata.ContractSchemaVersion);
        Assert.Equal("1.0.0", ContractMetadata.ProjectPackageSchemaVersion);
        var geometric = CentroidalLoadingInput.FromGeometricAxes(10, -2, 5);
        var principal = CentroidalLoadingInput.FromPrincipalAxes(10, -2, 5);
        Assert.Equal(new CentroidalLoadingInput(10, -2, 5), geometric);
        Assert.Equal(new CentroidalLoadingInput(10, -2, 5, MomentAxisConvention.PrincipalAxes), principal);
        const string legacy = """{"AxialForceN":10,"MomentXMxNmm":-2,"MomentZMzNmm":5,"AxisConvention":1}""";
        Assert.Equal(principal, JsonSerializer.Deserialize<CentroidalLoadingInput>(legacy));
        Assert.Equal(legacy, JsonSerializer.Serialize(principal));
        Assert.Throws<ArgumentOutOfRangeException>(() => CentroidalLoadingInput.FromPrincipalAxes(0, double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CentroidalLoadingInput.FromGeometricAxes(0, 0, double.PositiveInfinity));
    }

    [Fact]
    public void PrincipalFactoryCannotBypassEitherAnalysisOrStressEntryPoint()
    {
        var steel = MaterialDefinition.CreateDefaultSteel("S");
        var mesh = new SectionMesh("s", SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open, [new(1, 0, 0), new(2, 100, 0)],
            [new(1, 1, 2, 2, "S", "web", SectionRegionKind.Flat)]);
        var load = LoadingDefinition.FromCentroidalResultants("L",
            CentroidalLoadingInput.FromPrincipalAxes(10, 3, -7), "synthetic");
        Assert.Equal(PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01,
            CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus);
        Assert.Throws<NotSupportedException>(() => AnalysisInput.CreateSignatureSweep(
            "case", CaseOriginKind.Derived, steel, mesh, load, new([100])));
        Assert.Throws<NotSupportedException>(() => AnalysisInput.CreateMemberAnalysis(
            "case", CaseOriginKind.Derived, steel, mesh, load, new(100, EndConditionKind.SimplySupported, [1])));
        foreach (var result in new[]
        {
            ReferenceStressBuilder.BuildReferenceStress(mesh, load),
            ReferenceStressBuilder.BuildReferenceStress(mesh, load, Section())
        })
        {
            Assert.Equal(ExecutionStatus.Failed, result.Status);
            Assert.Null(result.Value);
            Assert.Contains(result.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisLockedA01);
        }
    }

    [Fact]
    public void AngleRequiresAvailableRadiansAndDistinctOrderedInertias()
    {
        var section = Section();
        Assert.Equal(SectionDiagnosticCodes.EqualPrincipalInertiaRelativeTolerance, SectionPropertiesResult.EqualInertiaTolerance);
        Assert.True(section.TryGetPrincipalAxisAngle(out AngleRad strong));
        Assert.Equal(AngleRad.FromDegrees(90), strong);
        var unavailable = ComputedProperty<double>.Unavailable("rad", "synthetic", "Non-unique");
        foreach (var invalid in new[]
        {
            section with { PrincipalAxisAngleRad = unavailable },
            section with { PrincipalAxisAngleRad = Angle(1, "deg") },
            section with { PrincipalAxisAngleRad = Angle(37) },
            section with { PrincipalAxisAngleRad = Angle(-Math.PI / 2) },
            section with { PrincipalI2Mm4 = 9 },
            section with { PrincipalI2Mm4 = Math.BitDecrement(9) },
            section with { PrincipalI2Mm4 = 10 },
            section with { PrincipalI1Mm4 = double.NaN }
        })
            Assert.False(invalid.TryGetPrincipalAxisAngle(out _));
    }

    [Fact]
    public void GeometricWireFieldsAndPrincipalResidualsStayInTheirOwnFrames()
    {
        // At +90 degrees Mx = -M22, Mz = M11. Deliberately nonzero signed residuals.
        var geometric = new ReferenceStressResult("L", "mesh", [], 10, -2, 5, 11, -1, 8, 1, 1, 3, []);
        var result = new PrincipalAxisResultants(geometric, Section(), MomentAxisConvention.PrincipalAxes, 5, 2, 8, 1);
        Assert.Same(geometric, result.Geometric);
        Assert.Equal(3, result.Moment11IntegrationResidualNmm);
        Assert.Equal(-1, result.Moment22IntegrationResidualNmm);
        Assert.Equal(AngleRad.FromDegrees(90), result.Angle);
        Assert.Equal(13, JsonSerializer.SerializeToElement(geometric).EnumerateObject().Count());
        Assert.Equal(18, JsonSerializer.SerializeToElement(Section()).EnumerateObject().Count());
        foreach (var invalid in new[]
        {
            Section() with { MeshContentHash = "other" },
            Section() with { PrincipalI2Mm4 = 9 },
            Section() with { PrincipalI2Mm4 = 0 }
        })
            Assert.Throws<ArgumentException>(() =>
                new PrincipalAxisResultants(geometric, invalid, MomentAxisConvention.PrincipalAxes, 5, 2, 8, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PrincipalAxisResultants(
            geometric, Section(), MomentAxisConvention.PrincipalAxes, -double.MaxValue, 2, double.MaxValue, 1));
    }
}
