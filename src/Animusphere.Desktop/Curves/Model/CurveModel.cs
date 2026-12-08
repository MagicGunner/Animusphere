using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves.Model;

public enum CurveSampleStatus
{
    Valid = 0,
    Failed = 1,
    NotConverged = 2,
    Missing = 3
}

/// <summary>
/// Plotted vertical-axis quantity for buckling curves.
/// Bending and combined bending K2-R3 runs default to <see cref="CriticalMomentMagnitudeKnm"/> (<c>|Mcr|</c>),
/// while pure compression defaults to <see cref="CriticalCompressiveStressMpa"/> and legacy reference datasets to <see cref="LoadFactor"/> (<c>λ</c>).
/// </summary>
public enum CurveVerticalAxisKind
{
    LoadFactor = 0,
    CriticalMomentMagnitudeKnm = 1,
    CriticalCompressiveStressMpa = 2
}

/// <summary>
/// One plotted sample. It always carries the ORIGINAL 0-based length index and ORIGINAL 1-based mode number
/// of the underlying result so selection never depends on the sample's lambda value or on its screen position.
/// </summary>
public sealed record CurveSample
{
    public CurveSample(
        int originalLengthIndex,
        int originalModeNumber,
        double lengthMm,
        double? loadFactor,
        CurveSampleStatus status,
        string? clusterOrBasisId,
        string? note,
        FsmBucklingPointStatus? pointBucklingStatus = null,
        double? criticalAxialForceN = null,
        double? criticalMomentXMxNmm = null,
        double? criticalMomentZMzNmm = null,
        double? criticalMomentMagnitudeKnm = null,
        double? criticalCompressiveStressMpa = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(originalLengthIndex);
        ArgumentOutOfRangeException.ThrowIfLessThan(originalModeNumber, 1);
        if (!double.IsFinite(lengthMm) || lengthMm <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthMm), lengthMm, "Length must be positive and finite (mm).");
        }

        if (status == CurveSampleStatus.Valid && (loadFactor is not { } v || !double.IsFinite(v) || v <= 0))
        {
            throw new ArgumentException("A Valid sample requires a positive finite load factor.", nameof(loadFactor));
        }

        OriginalLengthIndex = originalLengthIndex;
        OriginalModeNumber = originalModeNumber;
        LengthMm = lengthMm;
        LoadFactor = loadFactor is { } lf && double.IsFinite(lf) ? lf : null;
        Status = status;
        ClusterOrBasisId = string.IsNullOrWhiteSpace(clusterOrBasisId) ? null : clusterOrBasisId;
        Note = note;
        PointBucklingStatus = pointBucklingStatus;
        CriticalAxialForceN = criticalAxialForceN is { } n && double.IsFinite(n) ? n : null;
        CriticalMomentXMxNmm = criticalMomentXMxNmm is { } mx && double.IsFinite(mx) ? mx : null;
        CriticalMomentZMzNmm = criticalMomentZMzNmm is { } mz && double.IsFinite(mz) ? mz : null;
        CriticalCompressiveStressMpa = criticalCompressiveStressMpa is > 0 &&
            double.IsFinite(criticalCompressiveStressMpa.Value) ? criticalCompressiveStressMpa : null;
        CriticalMomentMagnitudeKnm = criticalMomentMagnitudeKnm is { } mm && double.IsFinite(mm) && mm > 0.0 ? mm : null;
    }

    public int OriginalLengthIndex { get; }
    public int OriginalModeNumber { get; }
    public double LengthMm { get; }
    public double? LoadFactor { get; }
    public CurveSampleStatus Status { get; }
    public string? ClusterOrBasisId { get; }
    public string? Note { get; }
    public FsmBucklingPointStatus? PointBucklingStatus { get; }
    public double? CriticalAxialForceN { get; }
    public double? CriticalMomentXMxNmm { get; }
    public double? CriticalMomentZMzNmm { get; }
    public double? CriticalMomentMagnitudeKnm { get; }
    public double? CriticalCompressiveStressMpa { get; }
    public bool IsValid => Status == CurveSampleStatus.Valid;

    public double? GetPlottedY(CurveVerticalAxisKind axisKind) => axisKind switch
    {
        CurveVerticalAxisKind.CriticalMomentMagnitudeKnm => CriticalMomentMagnitudeKnm,
        CurveVerticalAxisKind.CriticalCompressiveStressMpa => CriticalCompressiveStressMpa,
        _ => LoadFactor
    };
}

/// <summary>One original mode number evaluated over all original length indices.</summary>
public sealed class CurveSeries
{
    public CurveSeries(int originalModeNumber, IReadOnlyList<CurveSample> samples)
        : this(originalModeNumber, samples, isSignature: false) { }

    internal CurveSeries(int originalModeNumber, IReadOnlyList<CurveSample> samples, bool isSignature)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(originalModeNumber, 1);
        ArgumentNullException.ThrowIfNull(samples);
        if (!isSignature && samples.Any(s => s.OriginalModeNumber != originalModeNumber))
        {
            throw new ArgumentException("All samples of a series must share its original mode number.", nameof(samples));
        }

        OriginalModeNumber = originalModeNumber;
        IsSignature = isSignature;
        Samples = Array.AsReadOnly(samples.OrderBy(s => s.OriginalLengthIndex).ToArray());
    }

    public int OriginalModeNumber { get; }
    public IReadOnlyList<CurveSample> Samples { get; }
    internal bool IsSignature { get; }
}

/// <summary>
/// Stable identity of a result as far as the view is concerned. Zoom, pan, hidden series and selection survive
/// anything that keeps this identity (language switch, selection change) and are reset when it changes.
/// </summary>
public sealed record CurveDatasetIdentity(
    ResultSourceKind SourceKind,
    string ResultId,
    string DatasetId,
    string ModelId,
    string ResultDigestSha256,
    LengthParameterKind LengthKind);

/// <summary>
/// Immutable plot dataset. Exactly one <see cref="LengthKind"/>; half-wavelength and physical member length
/// are never plotted on one axis.
/// </summary>
public sealed class CurveDataset
{
    public CurveDataset(
        CurveDatasetIdentity identity,
        long boundProjectVersion,
        ResultProvenanceDescriptor provenance,
        string classificationNotice,
        IReadOnlyList<CurveSeries> series,
        CurveVerticalAxisKind defaultVerticalAxis = CurveVerticalAxisKind.LoadFactor,
        bool isFixedAxialPath = false,
        double? fixedAxialForceN = null,
        SignatureScanTrace? scan = null)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(series);
        if (series.GroupBy(s => s.OriginalModeNumber).Any(g => g.Count() > 1))
        {
            throw new ArgumentException("Original mode numbers must be unique across series.", nameof(series));
        }

        Identity = identity;
        BoundProjectVersion = boundProjectVersion;
        Provenance = provenance;
        ClassificationNotice = classificationNotice;
        Series = Array.AsReadOnly(series.OrderBy(s => s.OriginalModeNumber).ToArray());
        SignatureSeries = identity.SourceKind == ResultSourceKind.Autonomous &&
            identity.LengthKind == LengthParameterKind.HalfWavelength && Series.Count > 0
            ? [new CurveSeries(1, Series.SelectMany(s => s.Samples)
                .GroupBy(s => s.OriginalLengthIndex)
                .Select(points => points.Where(p => p.IsValid)
                    .OrderBy(p => p.LoadFactor).ThenBy(p => p.OriginalModeNumber).FirstOrDefault()
                    ?? points.First()).ToArray(), isSignature: true)]
            : [];
        DefaultVerticalAxis = defaultVerticalAxis;
        IsFixedAxialPath = isFixedAxialPath;
        FixedAxialForceN = fixedAxialForceN;
        Scan = scan;
        SupportsCriticalMomentAxis = Series.SelectMany(s => s.Samples)
            .Any(s => s.IsValid && s.CriticalMomentMagnitudeKnm is { } m && double.IsFinite(m) && m > 0.0);
    }

    public CurveDatasetIdentity Identity { get; }
    public long BoundProjectVersion { get; }
    public ResultProvenanceDescriptor Provenance { get; }
    public string ClassificationNotice { get; }
    public IReadOnlyList<CurveSeries> Series { get; }
    public CurveVerticalAxisKind DefaultVerticalAxis { get; }
    public bool SupportsCriticalMomentAxis { get; }
    public IReadOnlyList<CurveSeries> SignatureSeries { get; }
    public IReadOnlyList<CurveSeries> PlotSeries(bool signatureOnly) =>
        signatureOnly && SignatureSeries.Count > 0 ? SignatureSeries : Series;
    public bool IsFixedAxialPath { get; }
    public double? FixedAxialForceN { get; }
    public SignatureScanTrace? Scan { get; }

    public LengthParameterKind LengthKind => Identity.LengthKind;
    public bool IsSynthetic => Provenance.SourceKind == ResultSourceKind.Synthetic;

    public CurveSeries? FindSeries(int originalModeNumber) =>
        Series.FirstOrDefault(s => s.OriginalModeNumber == originalModeNumber);

    public CurveSample? FindSample(int originalLengthIndex, int originalModeNumber) =>
        FindSeries(originalModeNumber)?.Samples.FirstOrDefault(s => s.OriginalLengthIndex == originalLengthIndex);

    /// <summary>Bounds of valid samples only on the dataset's default vertical axis; null when none exists.</summary>
    public (double XMin, double XMax, double YMin, double YMax)? ValidBounds() => ValidBounds(DefaultVerticalAxis);

    /// <summary>Bounds of valid samples only on the requested vertical axis; null when none exists.</summary>
    public (double XMin, double XMax, double YMin, double YMax)? ValidBounds(CurveVerticalAxisKind axisKind, bool signatureOnly = false,
        (double Lower, double Upper)? lengthWindow = null)
    {
        double xMin = double.MaxValue, xMax = double.MinValue, yMin = double.MaxValue, yMax = double.MinValue;
        bool any = false;
        foreach (CurveSample sample in PlotSeries(signatureOnly).SelectMany(s => s.Samples).Where(s => s.IsValid))
        {
            if (lengthWindow is { } window && (sample.LengthMm < window.Lower || sample.LengthMm > window.Upper))
                continue;
            if (sample.GetPlottedY(axisKind) is not { } y || !double.IsFinite(y) || y <= 0.0)
            {
                continue;
            }

            any = true;
            xMin = Math.Min(xMin, sample.LengthMm);
            xMax = Math.Max(xMax, sample.LengthMm);
            yMin = Math.Min(yMin, y);
            yMax = Math.Max(yMax, y);
        }

        if (any && lengthWindow is { } local)
        {
            (xMin, xMax) = local;
        }
        else if (any && SignatureSeries.Count > 0)
        {
            var lengths = SignatureSeries[0].Samples;
            xMin = lengths.Min(s => s.LengthMm);
            xMax = lengths.Max(s => s.LengthMm);
        }

        return any ? (xMin, xMax, yMin, yMax) : null;
    }

    public static string FormatNumber(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}

/// <summary>Why the curve view has (or has not) something to draw. Never silently falls back.</summary>
public enum CurveAvailability
{
    Ready = 0,
    NoResult = 1,
    Stale = 2,
    SyntheticBlocked = 3,
    NoAnalysisPoints = 4,
    MixedLengthKinds = 5,
    NoPlottableSamples = 6
}

public sealed record CurveBuildResult(CurveAvailability Availability, CurveDataset? Dataset, string? Detail)
{
    public bool IsReady => Availability == CurveAvailability.Ready && Dataset is not null;
}
