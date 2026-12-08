using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Lossless UI draft state for K2-R3 structured loading, designed for P3
/// <c>EditorDraftSnapshot</c> persistence and backward-compatible project reopen.
/// When <see cref="UseK2LoadCaseMode"/> is false (or the draft object is null in legacy R1/R2 projects),
/// the editor stays on the legacy centroidal/nodal loading path.
/// <see cref="FixedAxialForceN"/> stores the canonical signed fixed axial force in N (compression positive)
/// whenever the fixed-axial combined path has a valid finite input.
/// </summary>
public sealed record K2LoadingDraftState(
    bool UseK2LoadCaseMode,
    FsmLoadCase LoadCase,
    FsmLoadingPath LoadingPath,
    CoordinateAxis? BendingAxis,
    int BendingDirection,
    double? FixedAxialForceN,
    string K2AxialForceText,
    string K2ReferenceMomentMagnitudeText,
    string AverageAxialStressHelperText);

/// <summary>
/// Per-node reference stress preview row aligned strictly to the active mesh's real external node IDs.
/// </summary>
public sealed record K2PreviewStressNodeRow(
    int NodeId,
    double XMm,
    double ZMm,
    double? FixedStressMpa,
    double VariableStressMpa)
{
    public string NodeLabel => string.Create(CultureInfo.InvariantCulture, $"N{NodeId}");

    public string CoordinatesLabel => string.Create(CultureInfo.InvariantCulture, $"({XMm:F1}, {ZMm:F1}) mm");

    public string FixedStressLabel => FixedStressMpa is { } f
        ? string.Create(CultureInfo.InvariantCulture, $"{f:+0.###;-0.###;0} MPa")
        : "—";

    public string VariableStressLabel => string.Create(CultureInfo.InvariantCulture, $"{VariableStressMpa:+0.###;-0.###;0} MPa");
}

/// <summary>
/// Summary of extrema for a nodal longitudinal stress field (compression positive, MPa).
/// </summary>
public readonly record struct K2StressFieldExtrema(
    int NodeCount,
    double MinStressMpa,
    int MinNodeId,
    double MaxStressMpa,
    int MaxNodeId)
{
    public bool IsUniform
    {
        get
        {
            double tol = 1e-6 * Math.Max(1.0, Math.Max(Math.Abs(MinStressMpa), Math.Abs(MaxStressMpa)));
            return Math.Abs(MaxStressMpa - MinStressMpa) <= tol;
        }
    }

    public string FormatRangeCompact()
    {
        if (IsUniform)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{MaxStressMpa:+0.###;-0.###;0} MPa (uniform)");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"[{MinStressMpa:+0.###;-0.###;0} (N{MinNodeId}), {MaxStressMpa:+0.###;-0.###;0} (N{MaxNodeId})] MPa");
    }
}

/// <summary>
/// Classified loading context extracted from an <see cref="AnalysisResult"/> for consistent display
/// across Editor K2 Run tab, Curves, and 3D Modes without guessing or mutating solver outputs.
/// </summary>
public sealed record K2ResultLoadContext(
    bool IsFixedAxialPath,
    bool HasBendingMoment,
    bool IsPureCompression,
    double? FixedAxialForceN,
    double ReferenceAxialForceN,
    double ReferenceMomentXMxNmm,
    double ReferenceMomentZMzNmm,
    CoordinateAxis? PrimaryBendingAxis,
    int BendingDirectionSign,
    double? UniformVariableReferenceStressMpa)
{
    public bool UseCriticalMomentAsPrimary => HasBendingMoment;
}

/// <summary>
/// Pure helper for K2-R3 stress composition (<c>σ_total = σ_fixed + λ_cr · σ_variable</c>),
/// loading-path classification, signed critical load formatting, and per-point status checks.
/// </summary>
public static class K2StressSummaryHelper
{
    public const double NewtonMillimetersPerKilonewtonMeter = 1_000_000.0;
    public const double NewtonsPerKilonewton = 1_000.0;

    public static bool IsPointCertified(LengthAnalysisPointResult point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return point.BucklingStatus is null or FsmBucklingPointStatus.CertifiedModes;
    }

    public static bool IsModeSelectable(LengthAnalysisPointResult point, BucklingMode? mode)
    {
        ArgumentNullException.ThrowIfNull(point);
        return IsPointCertified(point) &&
               mode is not null &&
               double.IsFinite(mode.LoadFactorLambda) &&
               mode.LoadFactorLambda > 0.0 &&
               !mode.RawEigenvector.IsEmpty;
    }

    public static double ComputeCriticalMomentMagnitudeNmm(BucklingMode mode)
    {
        ArgumentNullException.ThrowIfNull(mode);
        double mx = double.IsFinite(mode.CriticalMomentXMxNmm) ? mode.CriticalMomentXMxNmm : 0.0;
        double mz = double.IsFinite(mode.CriticalMomentZMzNmm) ? mode.CriticalMomentZMzNmm : 0.0;
        return double.Hypot(mx, mz);
    }

    public static double ComputeCriticalMomentMagnitudeKnm(BucklingMode mode) =>
        ComputeCriticalMomentMagnitudeNmm(mode) / NewtonMillimetersPerKilonewtonMeter;

    public static K2ResultLoadContext AnalyzeResultLoadContext(AnalysisResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        bool isFixed = result.FixedStress is not null;
        double? fixedN0 = result.FixedStress?.ReferenceAxialForceN;

        double refN = result.ReferenceStress?.ReferenceAxialForceN ?? 0.0;
        double refMx = result.ReferenceStress?.ReferenceMomentXMxNmm ?? 0.0;
        double refMz = result.ReferenceStress?.ReferenceMomentZMzNmm ?? 0.0;

        bool hasRefBending = Math.Abs(refMx) > 1e-12 || Math.Abs(refMz) > 1e-12;
        bool hasModeBending = false;
        double sampleMx = refMx;
        double sampleMz = refMz;

        if (!hasRefBending)
        {
            foreach (LengthAnalysisPointResult pt in result.Points)
            {
                foreach (BucklingMode m in pt.Modes)
                {
                    if (Math.Abs(m.CriticalMomentXMxNmm) > 1e-12 || Math.Abs(m.CriticalMomentZMzNmm) > 1e-12)
                    {
                        hasModeBending = true;
                        sampleMx = m.CriticalMomentXMxNmm;
                        sampleMz = m.CriticalMomentZMzNmm;
                        break;
                    }
                }

                if (hasModeBending)
                {
                    break;
                }
            }
        }

        bool hasBending = hasRefBending || hasModeBending;
        CoordinateAxis? primaryAxis = null;
        int direction = 0;
        if (hasBending)
        {
            if (Math.Abs(sampleMx) >= Math.Abs(sampleMz))
            {
                primaryAxis = CoordinateAxis.SectionHorizontalX;
                direction = sampleMx >= 0.0 ? 1 : -1;
            }
            else
            {
                primaryAxis = CoordinateAxis.SectionVerticalZ;
                direction = sampleMz >= 0.0 ? 1 : -1;
            }
        }

        double? uniformVarStress = TryGetUniformStressMpa(result.ReferenceStress);
        bool isPureCompression = !isFixed && !hasBending && refN > 0.0;

        return new K2ResultLoadContext(
            IsFixedAxialPath: isFixed,
            HasBendingMoment: hasBending,
            IsPureCompression: isPureCompression,
            FixedAxialForceN: fixedN0,
            ReferenceAxialForceN: refN,
            ReferenceMomentXMxNmm: refMx,
            ReferenceMomentZMzNmm: refMz,
            PrimaryBendingAxis: primaryAxis,
            BendingDirectionSign: direction,
            UniformVariableReferenceStressMpa: uniformVarStress);
    }

    public static K2StressFieldExtrema? SummarizeStressResult(ReferenceStressResult? stress)
    {
        if (stress is not { NodalStresses.Count: > 0 })
        {
            return null;
        }

        double minVal = double.PositiveInfinity;
        int minId = 0;
        double maxVal = double.NegativeInfinity;
        int maxId = 0;
        int validCount = 0;

        foreach (NodalStressEntry entry in stress.NodalStresses)
        {
            if (!double.IsFinite(entry.LongitudinalStressMpa))
            {
                continue;
            }

            validCount++;
            if (entry.LongitudinalStressMpa < minVal)
            {
                minVal = entry.LongitudinalStressMpa;
                minId = entry.NodeId;
            }

            if (entry.LongitudinalStressMpa > maxVal)
            {
                maxVal = entry.LongitudinalStressMpa;
                maxId = entry.NodeId;
            }
        }

        return validCount > 0
            ? new K2StressFieldExtrema(validCount, NormalizeZero(minVal), minId, NormalizeZero(maxVal), maxId)
            : null;
    }

    /// <summary>
    /// Computes nodal total critical stress <c>σ_total(i) = σ_fixed(i) + λ_cr · σ_variable(i)</c>
    /// aligned strictly by external <c>NodeId</c>. Returns null if variable stress is unavailable or
    /// fixed/variable node sets do not align.
    /// </summary>
    public static K2StressFieldExtrema? ComputeCriticalTotalStress(
        ReferenceStressResult? fixedStress,
        ReferenceStressResult? variableStress,
        double loadFactorLambda)
    {
        if (!double.IsFinite(loadFactorLambda) || loadFactorLambda <= 0.0 ||
            variableStress is not { NodalStresses.Count: > 0 })
        {
            return null;
        }

        Dictionary<int, double>? fixedByNode = null;
        if (fixedStress is { NodalStresses.Count: > 0 })
        {
            fixedByNode = new Dictionary<int, double>(fixedStress.NodalStresses.Count);
            foreach (NodalStressEntry entry in fixedStress.NodalStresses)
            {
                if (!double.IsFinite(entry.LongitudinalStressMpa))
                {
                    return null;
                }

                fixedByNode[entry.NodeId] = entry.LongitudinalStressMpa;
            }
        }

        double minVal = double.PositiveInfinity;
        int minId = 0;
        double maxVal = double.NegativeInfinity;
        int maxId = 0;
        int count = 0;

        foreach (NodalStressEntry entry in variableStress.NodalStresses)
        {
            if (!double.IsFinite(entry.LongitudinalStressMpa))
            {
                return null;
            }

            double sigmaFixed = 0.0;
            if (fixedByNode is not null && !fixedByNode.TryGetValue(entry.NodeId, out sigmaFixed))
            {
                return null;
            }

            double total = NormalizeZero(sigmaFixed + (loadFactorLambda * entry.LongitudinalStressMpa));
            if (!double.IsFinite(total))
            {
                return null;
            }

            count++;
            if (total < minVal)
            {
                minVal = total;
                minId = entry.NodeId;
            }

            if (total > maxVal)
            {
                maxVal = total;
                maxId = entry.NodeId;
            }
        }

        return count > 0
            ? new K2StressFieldExtrema(count, minVal, minId, maxVal, maxId)
            : null;
    }

    public static double? TryGetUniformStressMpa(ReferenceStressResult? stress)
    {
        K2StressFieldExtrema? extrema = SummarizeStressResult(stress);
        return extrema is { IsUniform: true } e ? e.MaxStressMpa : null;
    }

    public static string FormatSignedForce(double forceN)
    {
        double kn = forceN / NewtonsPerKilonewton;
        return string.Create(CultureInfo.InvariantCulture, $"{kn:+0.####;-0.####;0} kN ({forceN:+0.##;-0.##;0} N)");
    }

    public static string FormatSignedMoment(double momentNmm)
    {
        double knm = momentNmm / NewtonMillimetersPerKilonewtonMeter;
        return string.Create(CultureInfo.InvariantCulture, $"{knm:+0.####;-0.####;0} kN·m ({momentNmm:+0.###E+00;-0.###E+00;0} N·mm)");
    }

    public static string FormatSignedMomentShort(double momentNmm)
    {
        double knm = momentNmm / NewtonMillimetersPerKilonewtonMeter;
        return string.Create(CultureInfo.InvariantCulture, $"{knm:+0.####;-0.####;0} kN·m");
    }

    public static string FormatSignedCriticalLoadsCompact(BucklingMode mode, K2ResultLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(context);

        var parts = new List<string>(3);
        double mx = mode.CriticalMomentXMxNmm;
        double mz = mode.CriticalMomentZMzNmm;
        bool hasMx = Math.Abs(mx) > 1e-12;
        bool hasMz = Math.Abs(mz) > 1e-12;

        if (hasMx)
        {
            parts.Add($"Mcr,x = {FormatSignedMomentShort(mx)}");
        }

        if (hasMz)
        {
            parts.Add($"Mcr,z = {FormatSignedMomentShort(mz)}");
        }

        if (context.IsFixedAxialPath)
        {
            double n0 = context.FixedAxialForceN ?? mode.CriticalAxialForceN;
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"N0 = {n0 / NewtonsPerKilonewton:+0.####;-0.####;0} kN"));
        }
        else if (context.IsPureCompression || (!hasMx && !hasMz))
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Ncr = {mode.CriticalAxialForceN / NewtonsPerKilonewton:+0.####;-0.####;0} kN ({mode.CriticalAxialForceN:G6} N)"));
            if (context.UniformVariableReferenceStressMpa is { } sr)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"σcr = {mode.LoadFactorLambda * sr:G6} MPa"));
            }
        }
        else if (Math.Abs(mode.CriticalAxialForceN) > 1e-12)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"Ncr = {mode.CriticalAxialForceN / NewtonsPerKilonewton:+0.####;-0.####;0} kN"));
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : "—";
    }

    private static double NormalizeZero(double value) => value == 0.0 ? 0.0 : value;
}
