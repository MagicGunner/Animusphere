using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Longitudinal;

/// <summary>
/// Five CUFSM longitudinal integrals for an ordered pair of longitudinal term numbers (m, n)
/// integrated over y in [0, a] where a is the half-wavelength (S-S, m = 1) or physical member length L (mm).
/// <para>
/// Definitions and units (all derivatives with respect to physical coordinate y in mm):
/// <list type="bullet">
/// <item><description>I1 = integral_0^a Y_m(y) * Y_n(y) dy [mm]</description></item>
/// <item><description>I2 = integral_0^a Y_m''(y) * Y_n(y) dy [mm^-1]</description></item>
/// <item><description>I3 = integral_0^a Y_m(y) * Y_n''(y) dy [mm^-1]</description></item>
/// <item><description>I4 = integral_0^a Y_m''(y) * Y_n''(y) dy [mm^-3]</description></item>
/// <item><description>I5 = integral_0^a Y_m'(y) * Y_n'(y) dy [mm^-1]</description></item>
/// </list>
/// </para>
/// </summary>
public readonly record struct LongitudinalIntegralSet(
    EndConditionKind EndCondition,
    int RowTermM,
    int ColumnTermN,
    double LengthMm,
    double I1Mm,
    double I2PerMm,
    double I3PerMm,
    double I4PerMm3,
    double I5PerMm)
{
    public bool IsCoupled => LongitudinalIntegralCalculator.IsCoupledPair(EndCondition, RowTermM, ColumnTermN);
}

/// <summary>
/// Precomputed p x p table of five-term longitudinal integrals for a <see cref="LongitudinalExpansionSpec"/>,
/// strictly indexed by slot index [0 .. TermCount - 1] so sparse term numbers (e.g., [1, 3, 7]) are never
/// mistaken for array subscripts.
/// </summary>
public sealed class LongitudinalIntegralTable
{
    private readonly LongitudinalIntegralSet[,] _entries;
    private readonly Dictionary<int, int> _termToSlot;

    internal LongitudinalIntegralTable(
        LongitudinalExpansionSpec specification,
        LongitudinalIntegralSet[,] entries)
    {
        Specification = specification;
        _entries = entries;
        _termToSlot = new Dictionary<int, int>(specification.Terms.Count);
        for (int i = 0; i < specification.Terms.Count; i++)
        {
            _termToSlot.Add(specification.Terms[i], i);
        }
    }

    public LongitudinalExpansionSpec Specification { get; }

    public int TermCount => Specification.Terms.Count;

    public LongitudinalIntegralSet this[int rowSlotIndex, int columnSlotIndex]
        => GetBySlot(rowSlotIndex, columnSlotIndex);

    public LongitudinalIntegralSet GetBySlot(int rowSlotIndex, int columnSlotIndex)
    {
        if ((uint)rowSlotIndex >= (uint)TermCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rowSlotIndex),
                rowSlotIndex,
                $"Row term slot index must be in [0, {TermCount - 1}].");
        }

        if ((uint)columnSlotIndex >= (uint)TermCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(columnSlotIndex),
                columnSlotIndex,
                $"Column term slot index must be in [0, {TermCount - 1}].");
        }

        return _entries[rowSlotIndex, columnSlotIndex];
    }

    public LongitudinalIntegralSet GetByTermNumbers(int rowTermM, int columnTermN)
    {
        if (!_termToSlot.TryGetValue(rowTermM, out int rowSlot))
        {
            throw new KeyNotFoundException($"Longitudinal term m={rowTermM} is not present in this integral table.");
        }

        if (!_termToSlot.TryGetValue(columnTermN, out int colSlot))
        {
            throw new KeyNotFoundException($"Longitudinal term n={columnTermN} is not present in this integral table.");
        }

        return _entries[rowSlot, colSlot];
    }
}

/// <summary>
/// Closed-form calculator for the five CUFSM longitudinal integrals I1..I5 across S-S, C-C, and S-C.
/// <para>
/// Upstream reference: <c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>,
/// <c>analysis/BC_I1_5.m</c> lines 20-98.
/// </para>
/// <para>
/// Note: For all three v1 boundary conditions, Y_m(0) = Y_m(a) = 0, so integration by parts yields
/// I2(m, n) = I3(m, n) = -I5(m, n) identically. Formulas are implemented faithfully per BC_I1_5.m using
/// double-precision term arithmetic to avoid 32-bit integer overflow at high term numbers.
/// </para>
/// </summary>
public static class LongitudinalIntegralCalculator
{
    public const string MethodVersion = "1.0.0";
    public const string UpstreamReference = "cufsm-git@ab449cef8d05bb489df591d2e5b4e74571a793f5 (analysis/BC_I1_5.m:20-98)";

    /// <summary>
    /// Indicates whether term pair (m, n) has non-zero analytical coupling under the given boundary condition.
    /// <list type="bullet">
    /// <item><description>S-S: diagonal only (m == n).</description></item>
    /// <item><description>C-C: diagonal and difference +/-2 (m == n or |m - n| == 2).</description></item>
    /// <item><description>S-C: diagonal and difference +/-1 (|m - n| &lt;= 1).</description></item>
    /// </list>
    /// </summary>
    public static bool IsCoupledPair(EndConditionKind endCondition, int rowTermM, int columnTermN)
    {
        if (!Enum.IsDefined(endCondition))
        {
            throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        if (rowTermM <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rowTermM), rowTermM, "Longitudinal term m must be >= 1.");
        }

        if (columnTermN <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(columnTermN), columnTermN, "Longitudinal term n must be >= 1.");
        }

        int diff = Math.Abs(rowTermM - columnTermN);
        return endCondition switch
        {
            EndConditionKind.SimplySupported => diff == 0,
            EndConditionKind.ClampedClamped => diff is 0 or 2,
            EndConditionKind.SimplySupportedClamped => diff <= 1,
            _ => throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.")
        };
    }

    /// <summary>
    /// Computes the five analytical longitudinal integrals I1..I5 for term pair (<paramref name="rowTermM"/>,
    /// <paramref name="columnTermN"/>) over [0, <paramref name="lengthMm"/>] (mm).
    /// </summary>
    public static LongitudinalIntegralSet ComputePair(
        EndConditionKind endCondition,
        int rowTermM,
        int columnTermN,
        double lengthMm)
    {
        if (!Enum.IsDefined(endCondition))
        {
            throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        if (rowTermM <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rowTermM), rowTermM, "Longitudinal term m must be >= 1.");
        }

        if (columnTermN <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(columnTermN), columnTermN, "Longitudinal term n must be >= 1.");
        }

        double a = UnitConverter.RequirePositiveFinite(lengthMm, nameof(lengthMm));
        double k = rowTermM;
        double n = columnTermN;
        double pi2 = Math.PI * Math.PI;
        double pi4 = pi2 * pi2;
        double a3 = a * a * a;

        double i1 = 0.0;
        double i2 = 0.0;
        double i3 = 0.0;
        double i4 = 0.0;
        double i5 = 0.0;

        switch (endCondition)
        {
            case EndConditionKind.SimplySupported:
            {
                if (rowTermM == columnTermN)
                {
                    double k2 = k * k;
                    i1 = a / 2.0;
                    i2 = -(k2 * pi2) / (2.0 * a);
                    i3 = -(n * n * pi2) / (2.0 * a);
                    i4 = (pi4 * k2 * k2) / (2.0 * a3);
                    i5 = (pi2 * k2) / (2.0 * a);
                }

                break;
            }

            case EndConditionKind.ClampedClamped:
            {
                int diff = rowTermM - columnTermN;
                if (diff == 0)
                {
                    double k2 = k * k;
                    double k2Plus1 = k2 + 1.0;
                    i1 = rowTermM == 1 ? (3.0 * a) / 8.0 : a / 4.0;
                    i2 = -(k2Plus1 * pi2) / (4.0 * a);
                    i3 = -(((n * n) + 1.0) * pi2) / (4.0 * a);
                    i4 = (pi4 * ((k2Plus1 * k2Plus1) + (4.0 * k2))) / (4.0 * a3);
                    i5 = ((1.0 + k2) * pi2) / (4.0 * a);
                }
                else if (diff == 2)
                {
                    double km1 = k - 1.0;
                    double np1 = n + 1.0;
                    i1 = -a / 8.0;
                    i2 = (((k * k) + 1.0) * pi2 / (8.0 * a)) - ((k * pi2) / (4.0 * a));
                    i3 = (((n * n) + 1.0) * pi2 / (8.0 * a)) + ((n * pi2) / (4.0 * a));
                    i4 = -((km1 * km1) * (np1 * np1) * pi4) / (8.0 * a3);
                    i5 = -((1.0 + (k * n)) * pi2) / (8.0 * a);
                }
                else if (diff == -2)
                {
                    double kp1 = k + 1.0;
                    double nm1 = n - 1.0;
                    i1 = -a / 8.0;
                    i2 = (((k * k) + 1.0) * pi2 / (8.0 * a)) + ((k * pi2) / (4.0 * a));
                    i3 = (((n * n) + 1.0) * pi2 / (8.0 * a)) - ((n * pi2) / (4.0 * a));
                    i4 = -((kp1 * kp1) * (nm1 * nm1) * pi4) / (8.0 * a3);
                    i5 = -((1.0 + (k * n)) * pi2) / (8.0 * a);
                }

                break;
            }

            case EndConditionKind.SimplySupportedClamped:
            {
                int diff = rowTermM - columnTermN;
                if (diff == 0)
                {
                    double kp1 = k + 1.0;
                    double kp1Sq = kp1 * kp1;
                    double k2 = k * k;
                    i1 = (1.0 + (kp1Sq / k2)) * a / 2.0;
                    i2 = -(kp1Sq * pi2) / a;
                    i3 = -(kp1Sq * pi2) / a;
                    i4 = (kp1Sq * pi4 * (kp1Sq + k2)) / (2.0 * a3);
                    i5 = (kp1Sq * pi2) / a;
                }
                else if (diff == 1)
                {
                    double kp1 = k + 1.0;
                    double np1 = n + 1.0;
                    double np1Sq = np1 * np1;
                    i1 = (kp1 * a) / (2.0 * k);
                    i2 = -(kp1 * k * pi2) / (2.0 * a);
                    i3 = -(np1Sq * pi2 * kp1) / (2.0 * a * k);
                    i4 = (kp1 * k * np1Sq * pi4) / (2.0 * a3);
                    i5 = (kp1 * np1 * pi2) / (2.0 * a);
                }
                else if (diff == -1)
                {
                    double kp1 = k + 1.0;
                    double np1 = n + 1.0;
                    double kp1Sq = kp1 * kp1;
                    i1 = (np1 * a) / (2.0 * n);
                    i2 = -(kp1Sq * pi2 * np1) / (2.0 * a * n);
                    i3 = -(np1 * n * pi2) / (2.0 * a);
                    i4 = (kp1Sq * n * np1 * pi4) / (2.0 * a3);
                    i5 = (kp1 * np1 * pi2) / (2.0 * a);
                }

                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        return new LongitudinalIntegralSet(
            EndCondition: endCondition,
            RowTermM: rowTermM,
            ColumnTermN: columnTermN,
            LengthMm: a,
            I1Mm: i1,
            I2PerMm: i2,
            I3PerMm: i3,
            I4PerMm3: i4,
            I5PerMm: i5);
    }

    /// <summary>
    /// Computes the complete p x p table of five-term longitudinal integrals for the given
    /// <see cref="LongitudinalExpansionSpec"/>, preserving sparse term ordering.
    /// </summary>
    public static LongitudinalIntegralTable ComputeTable(LongitudinalExpansionSpec specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        IReadOnlyList<int> terms = specification.Terms;
        int count = terms.Count;
        var entries = new LongitudinalIntegralSet[count, count];

        for (int row = 0; row < count; row++)
        {
            int m = terms[row];
            for (int col = 0; col < count; col++)
            {
                int n = terms[col];
                entries[row, col] = ComputePair(specification.EndCondition, m, n, specification.LengthMm);
            }
        }

        return new LongitudinalIntegralTable(specification, entries);
    }

    /// <summary>
    /// Computes the 1 x 1 integral table for a Signature Curve half-wavelength a (mm), fixed to S-S and m = [1].
    /// </summary>
    public static LongitudinalIntegralTable ComputeForHalfWavelength(double halfWavelengthMm)
        => ComputeTable(LongitudinalExpansionSpec.ForHalfWavelength(halfWavelengthMm));

    /// <summary>
    /// Computes the p x p integral table for a General Boundary Conditions physical member length L (mm).
    /// </summary>
    public static LongitudinalIntegralTable ComputeForPhysicalMember(
        double memberLengthMm,
        EndConditionKind endCondition,
        IReadOnlyList<int> longitudinalTerms)
        => ComputeTable(LongitudinalExpansionSpec.ForPhysicalMember(memberLengthMm, endCondition, longitudinalTerms));
}
