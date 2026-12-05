using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Longitudinal;
using Xunit;

namespace Animusphere.Cufsm.Tests.F;

public sealed class LongitudinalBasisFunctionsTests
{
    [Theory]
    [InlineData(1, 1000.0)]
    [InlineData(2, 3000.0)]
    [InlineData(5, 6000.0)]
    [InlineData(9, 9000.0)]
    public void SimplySupported_SatisfiesEndpointDisplacementZeroAndNonZeroSlope(int m, double lengthMm)
    {
        LongitudinalBasisValue start = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupported, m, xi: 0.0, lengthMm);
        LongitudinalBasisValue end = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupported, m, xi: 1.0, lengthMm);

        // Y_m(0) = Y_m(L) = 0, Y_m''(0) = Y_m''(L) = 0
        Assert.Equal(0.0, start.Value, precision: 15);
        Assert.Equal(0.0, end.Value, precision: 15);
        Assert.Equal(0.0, start.SecondDerivativePerMm2, precision: 15);
        Assert.Equal(0.0, end.SecondDerivativePerMm2, precision: 15);

        // Slope and longitudinal displacement factor at ends:
        // G_m(0) = +1, G_m(1) = (-1)^m
        double expectedEndSign = (m % 2 == 0) ? 1.0 : -1.0;
        Assert.Equal(1.0, start.LongitudinalDisplacementFactor, precision: 15);
        Assert.Equal(expectedEndSign, end.LongitudinalDisplacementFactor, precision: 15);
        Assert.Equal(m * Math.PI / lengthMm, start.FirstDerivativePerMm, precision: 14);
        Assert.Equal(expectedEndSign * m * Math.PI / lengthMm, end.FirstDerivativePerMm, precision: 14);
    }

    [Fact]
    public void SimplySupported_Mode1_HasZeroLongitudinalFactorAtMidspanAndOppositeSignsAtEnds()
    {
        double lengthMm = 4000.0;
        LongitudinalBasisValue start = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupported, 1, 0.0, lengthMm);
        LongitudinalBasisValue quarter = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupported, 1, 0.25, lengthMm);
        LongitudinalBasisValue mid = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupported, 1, 0.5, lengthMm);
        LongitudinalBasisValue threeQuarter = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupported, 1, 0.75, lengthMm);
        LongitudinalBasisValue end = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupported, 1, 1.0, lengthMm);

        Assert.Equal(0.0, mid.LongitudinalDisplacementFactor, precision: 15);
        Assert.Equal(1.0, mid.Value, precision: 15);
        Assert.Equal(1.0, start.LongitudinalDisplacementFactor, precision: 15);
        Assert.Equal(-1.0, end.LongitudinalDisplacementFactor, precision: 15);
        Assert.Equal(Math.Sqrt(0.5), quarter.LongitudinalDisplacementFactor, precision: 14);
        Assert.Equal(-Math.Sqrt(0.5), threeQuarter.LongitudinalDisplacementFactor, precision: 14);
    }

    [Theory]
    [InlineData(1, 3000.0)]
    [InlineData(2, 4500.0)]
    [InlineData(4, 6000.0)]
    [InlineData(7, 9000.0)]
    public void ClampedClamped_SatisfiesZeroDisplacementAndZeroSlopeAtBothEnds(int m, double lengthMm)
    {
        LongitudinalBasisValue start = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.ClampedClamped, m, xi: 0.0, lengthMm);
        LongitudinalBasisValue end = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.ClampedClamped, m, xi: 1.0, lengthMm);

        // Both ends clamped: Y = 0, Y' = 0, G = 0, and non-zero curvature Y''
        Assert.Equal(0.0, start.Value, precision: 15);
        Assert.Equal(0.0, end.Value, precision: 15);
        Assert.Equal(0.0, start.FirstDerivativePerMm, precision: 15);
        Assert.Equal(0.0, end.FirstDerivativePerMm, precision: 15);
        Assert.Equal(0.0, start.LongitudinalDisplacementFactor, precision: 15);
        Assert.Equal(0.0, end.LongitudinalDisplacementFactor, precision: 15);

        double expectedStartCurv = 2.0 * m * Math.PI * Math.PI / (lengthMm * lengthMm);
        double expectedEndCurv = ((m % 2 == 0) ? -1.0 : 1.0) * expectedStartCurv;
        Assert.Equal(expectedStartCurv, start.SecondDerivativePerMm2, precision: 13);
        Assert.Equal(expectedEndCurv, end.SecondDerivativePerMm2, precision: 13);
    }

    [Theory]
    [InlineData(1, 3000.0)]
    [InlineData(2, 5000.0)]
    [InlineData(3, 6000.0)]
    [InlineData(6, 9000.0)]
    public void SimplySupportedClamped_HasSimpleSupportAtXi0AndClampedEndAtXi1(int m, double lengthMm)
    {
        LongitudinalBasisValue simpleEnd = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupportedClamped, m, xi: 0.0, lengthMm);
        LongitudinalBasisValue clampedEnd = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupportedClamped, m, xi: 1.0, lengthMm);

        // Both ends have Y = 0
        Assert.Equal(0.0, simpleEnd.Value, precision: 15);
        Assert.Equal(0.0, clampedEnd.Value, precision: 15);

        // Start end (xi = 0, y = 0) is Simply Supported: free non-zero slope, zero curvature, non-zero G
        double expectedSlopeAtSimple = 2.0 * (m + 1.0) * Math.PI / lengthMm;
        double expectedGAtSimple = 2.0 * (m + 1.0) / m;
        Assert.Equal(expectedSlopeAtSimple, simpleEnd.FirstDerivativePerMm, precision: 13);
        Assert.Equal(expectedGAtSimple, simpleEnd.LongitudinalDisplacementFactor, precision: 14);
        Assert.Equal(0.0, simpleEnd.SecondDerivativePerMm2, precision: 15);

        // Finish end (xi = 1, y = L) is Clamped: strictly zero slope and zero G
        Assert.Equal(0.0, clampedEnd.FirstDerivativePerMm, precision: 15);
        Assert.Equal(0.0, clampedEnd.LongitudinalDisplacementFactor, precision: 15);
    }

    [Theory]
    [InlineData(EndConditionKind.SimplySupported, 1)]
    [InlineData(EndConditionKind.SimplySupported, 4)]
    [InlineData(EndConditionKind.ClampedClamped, 1)]
    [InlineData(EndConditionKind.ClampedClamped, 5)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 1)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 4)]
    public void AnalyticalDerivatives_MatchIndependentFourthOrderFiniteDifferences(
        EndConditionKind endCondition,
        int termNumber)
    {
        double lengthMm = 2500.0;
        double[] interiorXi = [0.13, 0.25, 0.37, 0.5, 0.68, 0.89];
        double hXi = 1e-4;
        double hY = hXi * lengthMm;

        foreach (double xi in interiorXi)
        {
            LongitudinalBasisValue center = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
                endCondition, termNumber, xi, lengthMm);

            double ym2 = LongitudinalBasisFunctions.EvaluateTransverseFactor(endCondition, termNumber, xi - (2.0 * hXi));
            double ym1 = LongitudinalBasisFunctions.EvaluateTransverseFactor(endCondition, termNumber, xi - hXi);
            double y0 = center.Value;
            double yp1 = LongitudinalBasisFunctions.EvaluateTransverseFactor(endCondition, termNumber, xi + hXi);
            double yp2 = LongitudinalBasisFunctions.EvaluateTransverseFactor(endCondition, termNumber, xi + (2.0 * hXi));

            // 4th-order central finite differences
            double fdFirstPerMm = (ym2 - (8.0 * ym1) + (8.0 * yp1) - yp2) / (12.0 * hY);
            double fdSecondPerMm2 = (-ym2 + (16.0 * ym1) - (30.0 * y0) + (16.0 * yp1) - yp2) / (12.0 * hY * hY);

            double tol1 = 1e-9 * Math.Max(1.0, Math.Abs(center.FirstDerivativePerMm));
            double tol2 = 1e-7 * Math.Max(1.0, Math.Abs(center.SecondDerivativePerMm2));

            Assert.True(
                Math.Abs(center.FirstDerivativePerMm - fdFirstPerMm) <= tol1,
                $"First derivative mismatch for {endCondition} m={termNumber} xi={xi}: analytic={center.FirstDerivativePerMm}, fd={fdFirstPerMm}");
            Assert.True(
                Math.Abs(center.SecondDerivativePerMm2 - fdSecondPerMm2) <= tol2,
                $"Second derivative mismatch for {endCondition} m={termNumber} xi={xi}: analytic={center.SecondDerivativePerMm2}, fd={fdSecondPerMm2}");

            // Verify G_m(xi) = (L / (m * pi)) * Y_m'(y) = (dY_m/dxi) / (m * pi)
            double expectedG = center.FirstDerivativePerMm * lengthMm / (termNumber * Math.PI);
            Assert.Equal(expectedG, center.LongitudinalDisplacementFactor, precision: 14);
        }
    }

    [Fact]
    public void EvaluateAtPositionMm_MatchesNormalizedEvaluationAndEnforcesBounds()
    {
        double lengthMm = 6000.0;
        double yMm = 2220.0; // xi = 0.37
        LongitudinalBasisValue byY = LongitudinalBasisFunctions.EvaluateAtPositionMm(
            EndConditionKind.SimplySupportedClamped, 3, yMm, lengthMm);
        LongitudinalBasisValue byXi = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
            EndConditionKind.SimplySupportedClamped, 3, 0.37, lengthMm);

        Assert.Equal(yMm, byY.PositionYMm, precision: 12);
        Assert.Equal(byXi.Value, byY.Value, precision: 14);
        Assert.Equal(byXi.FirstDerivativePerMm, byY.FirstDerivativePerMm, precision: 14);
        Assert.Equal(byXi.SecondDerivativePerMm2, byY.SecondDerivativePerMm2, precision: 14);
        Assert.Equal(byXi.LongitudinalDisplacementFactor, byY.LongitudinalDisplacementFactor, precision: 14);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LongitudinalBasisFunctions.EvaluateAtPositionMm(EndConditionKind.SimplySupported, 1, -0.1, lengthMm));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LongitudinalBasisFunctions.EvaluateAtPositionMm(EndConditionKind.SimplySupported, 1, lengthMm + 0.1, lengthMm));
    }

    [Fact]
    public void LongitudinalExpansionSpec_SeparatesHalfWavelengthFromPhysicalLengthAndCleansMsortTerms()
    {
        LongitudinalExpansionSpec halfWave = LongitudinalExpansionSpec.ForHalfWavelength(450.0);
        Assert.Equal(LengthParameterKind.HalfWavelength, halfWave.LengthKind);
        Assert.Equal(EndConditionKind.SimplySupported, halfWave.EndCondition);
        Assert.Equal([1], halfWave.Terms);

        // Half-wavelength strictly rejects non-S-S or multi-term or m != 1
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.Create(LengthParameterKind.HalfWavelength, 450.0, EndConditionKind.ClampedClamped, [1]));
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.Create(LengthParameterKind.HalfWavelength, 450.0, EndConditionKind.SimplySupported, [2]));
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.Create(LengthParameterKind.HalfWavelength, 450.0, EndConditionKind.SimplySupported, [1, 3]));

        // Physical member length allows all three boundary conditions and sparse term sets
        LongitudinalExpansionSpec physical = LongitudinalExpansionSpec.ForPhysicalMember(
            6000.0, EndConditionKind.SimplySupportedClamped, [1, 3, 6, 7]);
        Assert.Equal(LengthParameterKind.PhysicalMemberLength, physical.LengthKind);
        Assert.Equal([1, 3, 6, 7], physical.Terms);

        // CanonicalizeLikeUpstreamMsort removes zeros & duplicates and sorts ascending, while rejecting negative terms
        IReadOnlyList<int> cleaned = LongitudinalExpansionSpec.CanonicalizeLikeUpstreamMsort([5, 0, 2, 5, 1, 0, 3]);
        Assert.Equal([1, 2, 3, 5], cleaned);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LongitudinalExpansionSpec.CanonicalizeLikeUpstreamMsort([1, -2, 3]));
        Assert.Throws<ArgumentException>(() =>
            LongitudinalExpansionSpec.CanonicalizeLikeUpstreamMsort([0, 0]));
    }
}
