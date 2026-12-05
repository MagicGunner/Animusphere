using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Longitudinal;
using Xunit;

namespace Animusphere.Cufsm.Tests.F;

public sealed class LongitudinalIntegralsTests
{
    // 16-point Gauss-Legendre nodes and weights on [-1, 1] (16+ digits precision) for independent numerical integration.
    private static readonly double[] Gl16Nodes =
    [
        -0.989400934991649932596,
        -0.944575023073232576078,
        -0.865631202387831743880,
        -0.755404408355003033895,
        -0.617876244402643748447,
        -0.458016777657227386342,
        -0.281603550779258913230,
        -0.095012509837637440185,
         0.095012509837637440185,
         0.281603550779258913230,
         0.458016777657227386342,
         0.617876244402643748447,
         0.755404408355003033895,
         0.865631202387831743880,
         0.944575023073232576078,
         0.989400934991649932596
    ];

    private static readonly double[] Gl16Weights =
    [
        0.027152459411754094852,
        0.062253523938647892863,
        0.095158511682492784810,
        0.124628971255533872052,
        0.149595988816576732081,
        0.169156519395002538189,
        0.182603415044923588867,
        0.189450610455068496285,
        0.189450610455068496285,
        0.182603415044923588867,
        0.169156519395002538189,
        0.149595988816576732081,
        0.124628971255533872052,
        0.095158511682492784810,
        0.062253523938647892863,
        0.027152459411754094852
    ];

    [Theory]
    [InlineData(EndConditionKind.SimplySupported, 1000.0)]
    [InlineData(EndConditionKind.ClampedClamped, 3000.0)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 6000.0)]
    public void AllFiveIntegrals_MatchIndependentCompositeGaussLegendreQuadrature_ForAllOrderedPairs(
        EndConditionKind endCondition,
        double lengthMm)
    {
        int[] terms = [1, 2, 3, 4, 5, 6, 7];
        LongitudinalIntegralTable table = LongitudinalIntegralCalculator.ComputeForPhysicalMember(
            lengthMm, endCondition, terms);

        foreach (int m in terms)
        {
            LongitudinalIntegralSet diagM = table.GetByTermNumbers(m, m);
            foreach (int n in terms)
            {
                LongitudinalIntegralSet diagN = table.GetByTermNumbers(n, n);
                LongitudinalIntegralSet analytic = table.GetByTermNumbers(m, n);
                (double q1, double q2, double q3, double q4, double q5) =
                    IntegrateNumericallyIndependent(endCondition, m, n, lengthMm, subintervals: 32);

                double scaleI1 = Math.Sqrt(Math.Abs(diagM.I1Mm) * Math.Abs(diagN.I1Mm));
                double scaleI2 = Math.Sqrt(Math.Abs(diagM.I4PerMm3) * Math.Abs(diagN.I1Mm));
                double scaleI3 = Math.Sqrt(Math.Abs(diagM.I1Mm) * Math.Abs(diagN.I4PerMm3));
                double scaleI4 = Math.Sqrt(Math.Abs(diagM.I4PerMm3) * Math.Abs(diagN.I4PerMm3));
                double scaleI5 = Math.Sqrt(Math.Abs(diagM.I5PerMm) * Math.Abs(diagN.I5PerMm));

                AssertIntegralClose("I1", endCondition, m, n, analytic.I1Mm, q1, scaleI1);
                AssertIntegralClose("I2", endCondition, m, n, analytic.I2PerMm, q2, scaleI2);
                AssertIntegralClose("I3", endCondition, m, n, analytic.I3PerMm, q3, scaleI3);
                AssertIntegralClose("I4", endCondition, m, n, analytic.I4PerMm3, q4, scaleI4);
                AssertIntegralClose("I5", endCondition, m, n, analytic.I5PerMm, q5, scaleI5);

                // Integration-by-parts identity for homogeneous end displacements Y(0) = Y(L) = 0:
                // I2(m, n) == I3(m, n) == -I5(m, n)
                Assert.True(Math.Abs(analytic.I2PerMm + analytic.I5PerMm) <= 1e-12 * scaleI5);
                Assert.True(Math.Abs(analytic.I3PerMm + analytic.I5PerMm) <= 1e-12 * scaleI5);

                // Transpose symmetry checks between (m, n) and (n, m):
                // I1(m,n) = I1(n,m), I4(m,n) = I4(n,m), I5(m,n) = I5(n,m), I2(m,n) = I3(n,m)
                LongitudinalIntegralSet transposed = table.GetByTermNumbers(n, m);
                Assert.Equal(analytic.I1Mm, transposed.I1Mm, precision: 12);
                Assert.Equal(analytic.I2PerMm, transposed.I3PerMm, precision: 12);
                Assert.Equal(analytic.I3PerMm, transposed.I2PerMm, precision: 12);
                Assert.Equal(analytic.I4PerMm3, transposed.I4PerMm3, precision: 12);
                Assert.Equal(analytic.I5PerMm, transposed.I5PerMm, precision: 12);
            }
        }
    }

    [Fact]
    public void CouplingSparsityPatterns_MatchBoundaryConditionsAndSparseTermSlotIndexing()
    {
        double lengthMm = 4000.0;

        // Sparse term list with deliberate gaps:
        // Differences between slots:
        // (1, 3) -> diff 2 (coupled in C-C, NOT coupled in S-C or S-S)
        // (3, 6) -> diff 3 (NOT coupled in ANY of S-S, C-C, S-C)
        // (6, 7) -> diff 1 (coupled in S-C, NOT coupled in C-C or S-S)
        // (7, 9) -> diff 2 (coupled in C-C, NOT coupled in S-C or S-S)
        int[] sparseTerms = [1, 3, 6, 7, 9];

        LongitudinalIntegralTable ss = LongitudinalIntegralCalculator.ComputeForPhysicalMember(
            lengthMm, EndConditionKind.SimplySupported, sparseTerms);
        LongitudinalIntegralTable cc = LongitudinalIntegralCalculator.ComputeForPhysicalMember(
            lengthMm, EndConditionKind.ClampedClamped, sparseTerms);
        LongitudinalIntegralTable sc = LongitudinalIntegralCalculator.ComputeForPhysicalMember(
            lengthMm, EndConditionKind.SimplySupportedClamped, sparseTerms);

        // Verify slot indexing uses true term numbers rather than slot subscripts
        Assert.Equal(3, cc[1, 1].RowTermM);
        Assert.Equal(6, sc[2, 3].RowTermM);
        Assert.Equal(7, sc[2, 3].ColumnTermN);
        Assert.Throws<KeyNotFoundException>(() => cc.GetByTermNumbers(2, 3));

        // C-C m=1 diagonal special case: I1 = 3a/8, whereas m >= 2 gives I1 = a/4
        Assert.Equal(3.0 * lengthMm / 8.0, cc[0, 0].I1Mm, precision: 12);
        Assert.Equal(lengthMm / 4.0, cc[1, 1].I1Mm, precision: 12);
        Assert.Equal(lengthMm / 4.0, cc[2, 2].I1Mm, precision: 12);

        // Check every pair across all three boundary conditions
        for (int r = 0; r < sparseTerms.Length; r++)
        {
            for (int c = 0; c < sparseTerms.Length; c++)
            {
                int m = sparseTerms[r];
                int n = sparseTerms[c];
                int diff = Math.Abs(m - n);

                // S-S: strictly diagonal
                LongitudinalIntegralSet ssEntry = ss[r, c];
                Assert.Equal(diff == 0, ssEntry.IsCoupled);
                if (diff != 0)
                {
                    AssertAllZero(ssEntry);
                }
                else
                {
                    Assert.True(ssEntry.I1Mm > 0.0);
                    Assert.True(ssEntry.I4PerMm3 > 0.0);
                }

                // C-C: diagonal and |m - n| == 2
                LongitudinalIntegralSet ccEntry = cc[r, c];
                Assert.Equal(diff is 0 or 2, ccEntry.IsCoupled);
                if (diff is not (0 or 2))
                {
                    AssertAllZero(ccEntry);
                }
                else if (diff == 2)
                {
                    Assert.Equal(-lengthMm / 8.0, ccEntry.I1Mm, precision: 12);
                    Assert.True(ccEntry.I4PerMm3 < 0.0);
                    Assert.True(ccEntry.I5PerMm < 0.0);
                }

                // S-C: diagonal and |m - n| == 1
                LongitudinalIntegralSet scEntry = sc[r, c];
                Assert.Equal(diff <= 1, scEntry.IsCoupled);
                if (diff > 1)
                {
                    AssertAllZero(scEntry);
                }
                else if (diff == 1)
                {
                    Assert.True(scEntry.I1Mm > 0.0);
                    Assert.True(scEntry.I4PerMm3 > 0.0);
                    Assert.True(scEntry.I5PerMm > 0.0);
                }
            }
        }
    }

    [Fact]
    public void HalfWavelengthAndPhysicalMember_MatchForSimplySupportedSingleTermM1()
    {
        double a = 750.0;
        LongitudinalIntegralTable halfWaveTable = LongitudinalIntegralCalculator.ComputeForHalfWavelength(a);
        LongitudinalIntegralTable memberTable = LongitudinalIntegralCalculator.ComputeForPhysicalMember(
            a, EndConditionKind.SimplySupported, [1]);

        Assert.Equal(LengthParameterKind.HalfWavelength, halfWaveTable.Specification.LengthKind);
        Assert.Equal(LengthParameterKind.PhysicalMemberLength, memberTable.Specification.LengthKind);

        LongitudinalIntegralSet hw = halfWaveTable[0, 0];
        LongitudinalIntegralSet mem = memberTable[0, 0];
        Assert.Equal(hw.I1Mm, mem.I1Mm, precision: 14);
        Assert.Equal(hw.I2PerMm, mem.I2PerMm, precision: 14);
        Assert.Equal(hw.I3PerMm, mem.I3PerMm, precision: 14);
        Assert.Equal(hw.I4PerMm3, mem.I4PerMm3, precision: 14);
        Assert.Equal(hw.I5PerMm, mem.I5PerMm, precision: 14);
    }

    [Fact]
    public void Integrals_ObeyExactLengthDimensionalScalingAndAvoidIntOverflowAtHighTerms()
    {
        double baseLength = 1000.0;
        double scaleFactor = 3.5;
        double scaledLength = baseLength * scaleFactor;

        foreach (EndConditionKind bc in Enum.GetValues<EndConditionKind>())
        {
            LongitudinalIntegralSet baseSet = LongitudinalIntegralCalculator.ComputePair(bc, 3, 3, baseLength);
            LongitudinalIntegralSet scaledSet = LongitudinalIntegralCalculator.ComputePair(bc, 3, 3, scaledLength);

            Assert.Equal(baseSet.I1Mm * scaleFactor, scaledSet.I1Mm, precision: 11);
            Assert.Equal(baseSet.I2PerMm / scaleFactor, scaledSet.I2PerMm, precision: 11);
            Assert.Equal(baseSet.I3PerMm / scaleFactor, scaledSet.I3PerMm, precision: 11);
            Assert.Equal(baseSet.I4PerMm3 / (scaleFactor * scaleFactor * scaleFactor), scaledSet.I4PerMm3, precision: 11);
            Assert.Equal(baseSet.I5PerMm / scaleFactor, scaledSet.I5PerMm, precision: 11);
        }

        // High term number m = 500 would overflow Int32 for m^4 (6.25e10 > 2.14e9) if integer math were used.
        LongitudinalIntegralSet highSs = LongitudinalIntegralCalculator.ComputePair(
            EndConditionKind.SimplySupported, 500, 500, 5000.0);
        LongitudinalIntegralSet highCc = LongitudinalIntegralCalculator.ComputePair(
            EndConditionKind.ClampedClamped, 500, 498, 5000.0);
        LongitudinalIntegralSet highSc = LongitudinalIntegralCalculator.ComputePair(
            EndConditionKind.SimplySupportedClamped, 500, 499, 5000.0);

        Assert.True(double.IsFinite(highSs.I4PerMm3) && highSs.I4PerMm3 > 0.0);
        Assert.True(double.IsFinite(highCc.I4PerMm3) && highCc.I4PerMm3 < 0.0);
        Assert.True(double.IsFinite(highSc.I4PerMm3) && highSc.I4PerMm3 > 0.0);
    }

    private static void AssertAllZero(LongitudinalIntegralSet set)
    {
        Assert.Equal(0.0, set.I1Mm);
        Assert.Equal(0.0, set.I2PerMm);
        Assert.Equal(0.0, set.I3PerMm);
        Assert.Equal(0.0, set.I4PerMm3);
        Assert.Equal(0.0, set.I5PerMm);
    }

    private static void AssertIntegralClose(
        string name,
        EndConditionKind bc,
        int m,
        int n,
        double analytic,
        double numerical,
        double cauchySchwarzScale)
    {
        double absDiff = Math.Abs(analytic - numerical);
        double denom = Math.Max(cauchySchwarzScale, Math.Max(Math.Abs(analytic), Math.Abs(numerical)));
        double relDiff = absDiff / denom;
        Assert.True(
            relDiff <= 1e-12,
            $"{name} mismatch for {bc} (m={m}, n={n}): analytic={analytic:R}, quadrature={numerical:R}, absDiff={absDiff:E3}, relDiff={relDiff:E3}");
    }

    /// <summary>
    /// Independent composite 16-point Gauss-Legendre numerical quadrature on y in [0, L]
    /// using direct textbook trigonometric formulas (not reusing LongitudinalIntegralCalculator).
    /// </summary>
    private static (double I1, double I2, double I3, double I4, double I5) IntegrateNumericallyIndependent(
        EndConditionKind endCondition,
        int m,
        int n,
        double lengthMm,
        int subintervals)
    {
        double i1 = 0.0;
        double i2 = 0.0;
        double i3 = 0.0;
        double i4 = 0.0;
        double i5 = 0.0;

        double dySub = lengthMm / subintervals;
        double halfDy = 0.5 * dySub;

        for (int s = 0; s < subintervals; s++)
        {
            double yMid = (s + 0.5) * dySub;
            for (int q = 0; q < Gl16Nodes.Length; q++)
            {
                double y = yMid + (halfDy * Gl16Nodes[q]);
                double w = halfDy * Gl16Weights[q];

                (double ym, double ym1, double ym2) = RawBasis(endCondition, m, y, lengthMm);
                (double yn, double yn1, double yn2) = RawBasis(endCondition, n, y, lengthMm);

                i1 += w * ym * yn;
                i2 += w * ym2 * yn;
                i3 += w * ym * yn2;
                i4 += w * ym2 * yn2;
                i5 += w * ym1 * yn1;
            }
        }

        return (i1, i2, i3, i4, i5);
    }

    private static (double Y, double DyDy, double D2yDy2) RawBasis(
        EndConditionKind endCondition,
        int m,
        double y,
        double a)
    {
        double km = m * Math.PI / a;
        double k1 = Math.PI / a;
        double kmp1 = (m + 1.0) * Math.PI / a;

        return endCondition switch
        {
            EndConditionKind.SimplySupported => (
                Math.Sin(km * y),
                km * Math.Cos(km * y),
                -(km * km) * Math.Sin(km * y)),

            EndConditionKind.ClampedClamped => (
                Math.Sin(km * y) * Math.Sin(k1 * y),
                (km * Math.Cos(km * y) * Math.Sin(k1 * y)) + (k1 * Math.Sin(km * y) * Math.Cos(k1 * y)),
                (-((km * km) + (k1 * k1)) * Math.Sin(km * y) * Math.Sin(k1 * y)) + (2.0 * km * k1 * Math.Cos(km * y) * Math.Cos(k1 * y))),

            EndConditionKind.SimplySupportedClamped => (
                Math.Sin(kmp1 * y) + (((m + 1.0) / m) * Math.Sin(km * y)),
                kmp1 * (Math.Cos(kmp1 * y) + Math.Cos(km * y)),
                -((kmp1 * kmp1 * Math.Sin(kmp1 * y)) + (kmp1 * km * Math.Sin(km * y)))),

            _ => throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, null)
        };
    }
}
