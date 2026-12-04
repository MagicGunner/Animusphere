using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.B;

public sealed class UnitsAndCoordinatesTests
{
    [Fact]
    public void UnitConverter_ConvertsCanonicalDisplayAndAngleUnitsAccurately()
    {
        Assert.Equal(1_000.0, UnitConverter.KilonewtonsToNewtons(1.0), precision: 12);
        Assert.Equal(1.0, UnitConverter.NewtonsToKilonewtons(1_000.0), precision: 12);

        Assert.Equal(1_000_000.0, UnitConverter.KilonewtonMetersToNewtonMillimeters(1.0), precision: 12);
        Assert.Equal(1.0, UnitConverter.NewtonMillimetersToKilonewtonMeters(1_000_000.0), precision: 12);

        Assert.Equal(3_000.0, LengthMm.FromMeters(3.0).Value, precision: 12);
        Assert.Equal(3.0, new LengthMm(3_000.0).ToMeters(), precision: 12);

        Assert.Equal(Math.PI / 2.0, AngleRad.FromDegrees(90.0).Value, precision: 12);
        Assert.Equal(90.0, new AngleRad(Math.PI / 2.0).ToDegrees(), precision: 12);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void UnitValueTypes_RejectNonFiniteValues(double badValue)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LengthMm(badValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ForceN(badValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MomentNmm(badValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StressMpa(badValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AngleRad(badValue));
    }

    [Fact]
    public void DefaultSteelMaterial_HasCanonicalElasticConstantsAndDerivedG()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel();

        Assert.Equal(MaterialModel.IsotropicLinearElastic, steel.Model);
        Assert.Equal(210_000.0, steel.ExMpa, precision: 12);
        Assert.Equal(210_000.0, steel.EyMpa, precision: 12);
        Assert.Equal(0.3, steel.NuX, precision: 12);
        Assert.Equal(0.3, steel.NuY, precision: 12);
        Assert.Equal(210_000.0 / (2.0 * 1.3), steel.ShearModulusMpa, precision: 12);
        Assert.True(steel.IsShearModulusDerived);
        Assert.Equal(UnitSystemId.CanonicalMillimeterNewtonMpa, steel.UnitSystem);
    }

    [Fact]
    public void UpstreamPreservedMaterial_DoesNotSilentlyRewriteRoundedShearModulus()
    {
        MaterialDefinition batchCufsm5Material = MaterialDefinition.CreateUpstreamPreserved(
            id: "cufsm-batchcufsm5-100",
            name: "Official batchcufsm5 Material 100",
            model: MaterialModel.IsotropicLinearElastic,
            ex: 29_500.0,
            ey: 29_500.0,
            nuX: 0.30,
            nuY: 0.30,
            shearModulus: 11_346.15,
            source: "examples/batchcufsm5.m lines 56-59");

        Assert.Equal(29_500.0, batchCufsm5Material.ExMpa, precision: 12);
        Assert.Equal(11_346.15, batchCufsm5Material.ShearModulusMpa, precision: 12);
        Assert.False(batchCufsm5Material.IsShearModulusDerived);
        Assert.Equal(UnitSystemId.UpstreamPreserved, batchCufsm5Material.UnitSystem);
    }

    [Theory]
    [InlineData(0.0, 0.3)]
    [InlineData(-210_000.0, 0.3)]
    [InlineData(210_000.0, -1.0)]
    [InlineData(210_000.0, 0.5)]
    [InlineData(double.NaN, 0.3)]
    public void IsotropicMaterial_RejectsInvalidElasticConstants(double e, double nu)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MaterialDefinition.CreateIsotropic("bad", "Invalid", e, nu, "UnitTest"));
    }

    [Fact]
    public void IsotropicMaterial_RejectsInconsistentExplicitShearModulus()
    {
        Assert.Throws<ArgumentException>(() =>
            MaterialDefinition.CreateIsotropic(
                id: "inconsistent",
                name: "Inconsistent Steel",
                youngsModulusMpa: 210_000.0,
                poissonsRatio: 0.3,
                source: "UnitTest",
                explicitShearModulusMpa: 75_000.0));
    }

    [Fact]
    public void CanonicalCoordinateConvention_PreservesAxesSignsScOrientationAndA01Hold()
    {
        CoordinateSystemConvention convention = CoordinateSystemConvention.CanonicalCufsm;

        Assert.Equal(CoordinateAxis.SectionHorizontalX, convention.SectionHorizontalAxis);
        Assert.Equal(CoordinateAxis.MemberLongitudinalY, convention.MemberLongitudinalAxis);
        Assert.Equal(CoordinateAxis.SectionVerticalZ, convention.SectionVerticalAxis);
        Assert.True(convention.PositiveStressIsCompression);
        Assert.True(convention.PositiveAxialForceIsCompression);
        Assert.Equal(PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01, convention.PrincipalAxisMomentStatus);
        Assert.Contains("y = 0", convention.EndOrientation.SimplySupportedClampedStartEnd, StringComparison.Ordinal);
        Assert.Contains("y = L", convention.EndOrientation.SimplySupportedClampedFinishEnd, StringComparison.Ordinal);
    }
}
