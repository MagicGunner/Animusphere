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
        string? note)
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
    }

    public int OriginalLengthIndex { get; }
    public int OriginalModeNumber { get; }
    public double LengthMm { get; }
    public double? LoadFactor { get; }
    public CurveSampleStatus Status { get; }
    public string? ClusterOrBasisId { get; }
    public string? Note { get; }
    public bool IsValid => Status == CurveSampleStatus.Valid;
}

/// <summary>One original mode number evaluated over all original length indices.</summary>
public sealed class CurveSeries
{
    public CurveSeries(int originalModeNumber, IReadOnlyList<CurveSample> samples)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(originalModeNumber, 1);
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Any(s => s.OriginalModeNumber != originalModeNumber))
        {
            throw new ArgumentException("All samples of a series must share its original mode number.", nameof(samples));
        }

        OriginalModeNumber = originalModeNumber;
        Samples = Array.AsReadOnly(samples.OrderBy(s => s.OriginalLengthIndex).ToArray());
    }

    public int OriginalModeNumber { get; }
    public IReadOnlyList<CurveSample> Samples { get; }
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
        IReadOnlyList<CurveSeries> series)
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
    }

    public CurveDatasetIdentity Identity { get; }
    public long BoundProjectVersion { get; }
    public ResultProvenanceDescriptor Provenance { get; }
    public string ClassificationNotice { get; }
    public IReadOnlyList<CurveSeries> Series { get; }

    public LengthParameterKind LengthKind => Identity.LengthKind;
    public bool IsSynthetic => Provenance.SourceKind == ResultSourceKind.Synthetic;

    public CurveSeries? FindSeries(int originalModeNumber) =>
        Series.FirstOrDefault(s => s.OriginalModeNumber == originalModeNumber);

    public CurveSample? FindSample(int originalLengthIndex, int originalModeNumber) =>
        FindSeries(originalModeNumber)?.Samples.FirstOrDefault(s => s.OriginalLengthIndex == originalLengthIndex);

    /// <summary>Bounds of valid samples only (length mm, load factor); null when none exists.</summary>
    public (double XMin, double XMax, double YMin, double YMax)? ValidBounds()
    {
        double xMin = double.MaxValue, xMax = double.MinValue, yMin = double.MaxValue, yMax = double.MinValue;
        bool any = false;
        foreach (CurveSample sample in Series.SelectMany(s => s.Samples).Where(s => s.IsValid))
        {
            any = true;
            double y = sample.LoadFactor!.Value;
            xMin = Math.Min(xMin, sample.LengthMm);
            xMax = Math.Max(xMax, sample.LengthMm);
            yMin = Math.Min(yMin, y);
            yMax = Math.Max(yMax, y);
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
