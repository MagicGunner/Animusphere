using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Longitudinal;

/// <summary>
/// Evaluated longitudinal shape function values and derivatives at a single longitudinal station.
/// </summary>
/// <param name="EndCondition">Boundary condition family (S-S, C-C, or S-C).</param>
/// <param name="TermNumber">Positive integer longitudinal term number m (&gt;= 1).</param>
/// <param name="LengthMm">Reference length a (half-wavelength) or L (physical member length) in mm.</param>
/// <param name="NormalizedXi">Normalized longitudinal coordinate xi = y / L in [0, 1] (dimensionless).</param>
/// <param name="PositionYMm">Physical longitudinal coordinate y = xi * L in mm.</param>
/// <param name="Value">Transverse shape function Y_m(xi) (dimensionless; multiplies U, W, and R).</param>
/// <param name="FirstDerivativeWithRespectToXi">Normalized first derivative dY_m/dxi (dimensionless).</param>
/// <param name="SecondDerivativeWithRespectToXi">Normalized second derivative d^2Y_m/dxi^2 (dimensionless).</param>
/// <param name="FirstDerivativePerMm">Physical first derivative Y_m'(y) = (1/L) * dY_m/dxi in mm^-1.</param>
/// <param name="SecondDerivativePerMm2">Physical second derivative Y_m''(y) = (1/L^2) * d^2Y_m/dxi^2 in mm^-2.</param>
/// <param name="LongitudinalDisplacementFactor">
/// Dimensionless longitudinal displacement factor G_m(xi) = (dY_m/dxi) / (m * pi) = (L / (m * pi)) * Y_m'(y)
/// multiplying nodal longitudinal DOF V (matches upstream klocal.m, kglocal.m, and dispshp2.m).
/// </param>
public readonly record struct LongitudinalBasisValue(
    EndConditionKind EndCondition,
    int TermNumber,
    double LengthMm,
    double NormalizedXi,
    double PositionYMm,
    double Value,
    double FirstDerivativeWithRespectToXi,
    double SecondDerivativeWithRespectToXi,
    double FirstDerivativePerMm,
    double SecondDerivativePerMm2,
    double LongitudinalDisplacementFactor);

/// <summary>
/// Longitudinal shape functions Y_m(y) and their derivatives for the three v1 CUFSM end conditions:
/// Simply Supported (S-S), Clamped-Clamped (C-C), and Simply Supported-Clamped (S-C, with y = 0 simply
/// supported and y = L clamped).
/// <para>
/// Upstream reference: <c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>,
/// <c>analysis/Ym_at_ys.m</c>, <c>analysis/BC_I1_5.m</c>, <c>analysis/klocal.m</c>,
/// <c>analysis/kglocal.m</c>, and <c>plotters/dispshp2.m</c> lines 157-165.
/// </para>
/// </summary>
public static class LongitudinalBasisFunctions
{
    public const string MethodVersion = "1.0.0";
    public const string UpstreamReference = "cufsm-git@ab449cef8d05bb489df591d2e5b4e74571a793f5 (Ym_at_ys.m, BC_I1_5.m, dispshp2.m)";

    /// <summary>
    /// Evaluates Y_m, dY_m/dxi, d^2Y_m/dxi^2, Y_m'(y), Y_m''(y), and the longitudinal displacement factor
    /// G_m(xi) = (dY_m/dxi)/(m*pi) at normalized coordinate <paramref name="xi"/> in [0, 1] for a member
    /// or half-wavelength of length <paramref name="lengthMm"/> (mm).
    /// </summary>
    public static LongitudinalBasisValue EvaluateAtNormalizedPosition(
        EndConditionKind endCondition,
        int termNumber,
        double xi,
        double lengthMm = 1.0)
    {
        ValidateCommon(endCondition, termNumber, lengthMm);
        UnitConverter.RequireFinite(xi, nameof(xi));
        if (xi < 0.0 || xi > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(xi), xi, "Normalized longitudinal position xi must be in [0, 1].");
        }

        double m = termNumber;
        double pi = Math.PI;
        double pi2 = pi * pi;
        double yMm = xi * lengthMm;

        double yVal;
        double dyDxi;
        double d2yDxi2;
        double gVal;

        switch (endCondition)
        {
            case EndConditionKind.SimplySupported:
            {
                // Y_m(xi) = sin(m * pi * xi)
                // dY_m/dxi = m * pi * cos(m * pi * xi)
                // d^2Y_m/dxi^2 = -(m * pi)^2 * sin(m * pi * xi)
                // G_m(xi) = (dY_m/dxi) / (m * pi) = cos(m * pi * xi)
                double mXi = m * xi;
                double sm = double.SinPi(mXi);
                double cm = double.CosPi(mXi);

                yVal = sm;
                dyDxi = m * pi * cm;
                d2yDxi2 = -(m * m * pi2) * sm;
                gVal = cm;
                break;
            }

            case EndConditionKind.ClampedClamped:
            {
                // Y_m(xi) = sin(m * pi * xi) * sin(pi * xi)
                // dY_m/dxi = pi * (m * cos(m * pi * xi) * sin(pi * xi) + sin(m * pi * xi) * cos(pi * xi))
                // d^2Y_m/dxi^2 = pi^2 * (-(m^2 + 1) * sin(m * pi * xi) * sin(pi * xi) + 2 * m * cos(m * pi * xi) * cos(pi * xi))
                // G_m(xi) = cos(m * pi * xi) * sin(pi * xi) + (1 / m) * sin(m * pi * xi) * cos(pi * xi)
                double mXi = m * xi;
                double sm = double.SinPi(mXi);
                double cm = double.CosPi(mXi);
                double s1 = double.SinPi(xi);
                double c1 = double.CosPi(xi);

                yVal = sm * s1;
                dyDxi = pi * ((m * cm * s1) + (sm * c1));
                d2yDxi2 = pi2 * ((-((m * m) + 1.0) * sm * s1) + (2.0 * m * cm * c1));
                gVal = (cm * s1) + ((sm * c1) / m);
                break;
            }

            case EndConditionKind.SimplySupportedClamped:
            {
                // Canonical orientation: xi = 0 (y = 0) is Simply Supported (S), xi = 1 (y = L) is Clamped (C).
                // Y_m(xi) = sin((m + 1) * pi * xi) + ((m + 1) / m) * sin(m * pi * xi)
                // dY_m/dxi = (m + 1) * pi * (cos((m + 1) * pi * xi) + cos(m * pi * xi))
                // d^2Y_m/dxi^2 = -pi^2 * ((m + 1)^2 * sin((m + 1) * pi * xi) + m * (m + 1) * sin(m * pi * xi))
                // G_m(xi) = ((m + 1) / m) * (cos((m + 1) * pi * xi) + cos(m * pi * xi))
                double mp1 = m + 1.0;
                double ratio = mp1 / m;
                double mXi = m * xi;
                double mp1Xi = mp1 * xi;
                double sm = double.SinPi(mXi);
                double cm = double.CosPi(mXi);
                double sm1 = double.SinPi(mp1Xi);
                double cm1 = double.CosPi(mp1Xi);

                yVal = sm1 + (ratio * sm);
                dyDxi = mp1 * pi * (cm1 + cm);
                d2yDxi2 = -pi2 * ((mp1 * mp1 * sm1) + (m * mp1 * sm));
                gVal = ratio * (cm1 + cm);
                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        double invL = 1.0 / lengthMm;
        double dyDy = dyDxi * invL;
        double d2yDy2 = d2yDxi2 * invL * invL;

        return new LongitudinalBasisValue(
            EndCondition: endCondition,
            TermNumber: termNumber,
            LengthMm: lengthMm,
            NormalizedXi: xi,
            PositionYMm: yMm,
            Value: yVal,
            FirstDerivativeWithRespectToXi: dyDxi,
            SecondDerivativeWithRespectToXi: d2yDxi2,
            FirstDerivativePerMm: dyDy,
            SecondDerivativePerMm2: d2yDy2,
            LongitudinalDisplacementFactor: gVal);
    }

    /// <summary>
    /// Evaluates the longitudinal basis function and its physical derivatives at coordinate
    /// <paramref name="positionYMm"/> in [0, <paramref name="lengthMm"/>] (mm).
    /// </summary>
    public static LongitudinalBasisValue EvaluateAtPositionMm(
        EndConditionKind endCondition,
        int termNumber,
        double positionYMm,
        double lengthMm)
    {
        ValidateCommon(endCondition, termNumber, lengthMm);
        UnitConverter.RequireFinite(positionYMm, nameof(positionYMm));
        if (positionYMm < 0.0 || positionYMm > lengthMm)
        {
            throw new ArgumentOutOfRangeException(
                nameof(positionYMm),
                positionYMm,
                $"Longitudinal position y (mm) must be in [0, {lengthMm}].");
        }

        double xi = positionYMm == lengthMm ? 1.0 : positionYMm / lengthMm;
        LongitudinalBasisValue result = EvaluateAtNormalizedPosition(endCondition, termNumber, xi, lengthMm);
        return result with { PositionYMm = positionYMm };
    }

    /// <summary>
    /// Evaluates only the dimensionless transverse basis value Y_m(xi) (multiplies U, W, and R).
    /// </summary>
    public static double EvaluateTransverseFactor(
        EndConditionKind endCondition,
        int termNumber,
        double xi)
        => EvaluateAtNormalizedPosition(endCondition, termNumber, xi, lengthMm: 1.0).Value;

    /// <summary>
    /// Evaluates only the dimensionless longitudinal displacement factor G_m(xi) = (dY_m/dxi)/(m*pi)
    /// (multiplies longitudinal DOF V).
    /// </summary>
    public static double EvaluateLongitudinalDisplacementFactor(
        EndConditionKind endCondition,
        int termNumber,
        double xi)
        => EvaluateAtNormalizedPosition(endCondition, termNumber, xi, lengthMm: 1.0).LongitudinalDisplacementFactor;

    /// <summary>
    /// Returns the highest harmonic half-wave count present in Y_m(xi):
    /// m for S-S, and m + 1 for C-C and S-C (since C-C expands into cos((m +/- 1)*pi*xi)
    /// and S-C explicitly contains sin((m + 1)*pi*xi)).
    /// Used to guarantee adequate longitudinal sampling resolution for the highest active frequency.
    /// </summary>
    public static int GetMaximumHarmonicHalfWaveCount(EndConditionKind endCondition, int termNumber)
    {
        if (!Enum.IsDefined(endCondition))
        {
            throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        if (termNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(termNumber), termNumber, "Longitudinal term number must be >= 1.");
        }

        return endCondition switch
        {
            EndConditionKind.SimplySupported => termNumber,
            EndConditionKind.ClampedClamped => checked(termNumber + 1),
            EndConditionKind.SimplySupportedClamped => checked(termNumber + 1),
            _ => throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.")
        };
    }

    private static void ValidateCommon(EndConditionKind endCondition, int termNumber, double lengthMm)
    {
        if (!Enum.IsDefined(endCondition))
        {
            throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        if (termNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(termNumber), termNumber, "Longitudinal term number must be >= 1.");
        }

        UnitConverter.RequirePositiveFinite(lengthMm, nameof(lengthMm));
    }
}
