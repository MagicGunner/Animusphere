using System.Globalization;

namespace Animusphere.BucklingCurve.Prototype.Model;

/// <summary>
/// What the horizontal axis value physically means. The two kinds must never share one axis:
/// a signature-curve half-wavelength is a buckle wavelength, a member length is a physical length.
/// </summary>
public enum LengthKind
{
    HalfWavelength = 0,
    MemberLength = 1
}

public enum PointStatus
{
    Valid = 0,
    Failed = 1,
    NotConverged = 2,
    Missing = 3
}

public enum DataProvenance
{
    /// <summary>Fabricated demonstration data. Never an engineering result.</summary>
    Synthetic = 0,

    /// <summary>Reserved for a future adapter fed by validated FSM output; not produced by this prototype.</summary>
    ExternalResult = 1
}

public static class LengthKindText
{
    public static string AxisTitle(LengthKind kind) => kind switch
    {
        LengthKind.HalfWavelength => "Half-wavelength \u03BB (mm)",
        LengthKind.MemberLength => "Member length L (mm)",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string Symbol(LengthKind kind) => kind == LengthKind.HalfWavelength ? "\u03BB" : "L";

    public static string Token(LengthKind kind) => kind == LengthKind.HalfWavelength ? "half_wavelength" : "member_length";
}

/// <summary>One sample. LoadFactor is meaningful only when Status is Valid.</summary>
public sealed record CurvePoint
{
    public CurvePoint(double lengthMm, double? loadFactor, PointStatus status = PointStatus.Valid, string? note = null)
    {
        if (!double.IsFinite(lengthMm) || lengthMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(lengthMm), lengthMm, "Length must be positive and finite (mm).");
        if (status == PointStatus.Valid && (loadFactor is not { } v || !double.IsFinite(v) || v <= 0))
            throw new ArgumentException("A Valid point requires a positive finite load factor.", nameof(loadFactor));
        if (loadFactor is { } lf && !double.IsFinite(lf))
            throw new ArgumentException("Load factor must be finite when present.", nameof(loadFactor));

        LengthMm = lengthMm;
        LoadFactor = loadFactor;
        Status = status;
        Note = note;
    }

    public double LengthMm { get; }
    public double? LoadFactor { get; }
    public PointStatus Status { get; }
    public string? Note { get; }
    public bool IsValid => Status == PointStatus.Valid;
}

/// <summary>One elastic buckling mode order (1 = lowest) evaluated over the length sweep.</summary>
public sealed class CurveSeries
{
    public CurveSeries(int modeNumber, IReadOnlyList<CurvePoint> points)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(modeNumber, 1);
        ArgumentNullException.ThrowIfNull(points);
        for (int i = 1; i < points.Count; i++)
        {
            if (points[i].LengthMm <= points[i - 1].LengthMm)
                throw new ArgumentException("Points must be strictly ascending in length.", nameof(points));
        }

        ModeNumber = modeNumber;
        Points = Array.AsReadOnly(points.ToArray());
    }

    public int ModeNumber { get; }
    public IReadOnlyList<CurvePoint> Points { get; }
}

/// <summary>All series share one <see cref="LengthKind"/>, so half-wavelength and member length cannot be mixed.</summary>
public sealed class BucklingCurveDataset
{
    public BucklingCurveDataset(
        string id,
        string title,
        LengthKind lengthKind,
        DataProvenance provenance,
        IReadOnlyList<CurveSeries> series,
        string? note = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(series);
        if (!Enum.IsDefined(lengthKind))
            throw new ArgumentOutOfRangeException(nameof(lengthKind));
        if (series.GroupBy(s => s.ModeNumber).Any(g => g.Count() > 1))
            throw new ArgumentException("Mode numbers must be unique.", nameof(series));

        Id = id;
        Title = title;
        LengthKind = lengthKind;
        Provenance = provenance;
        Series = Array.AsReadOnly(series.OrderBy(s => s.ModeNumber).ToArray());
        Note = note;
    }

    public string Id { get; }
    public string Title { get; }
    public LengthKind LengthKind { get; }
    public DataProvenance Provenance { get; }
    public IReadOnlyList<CurveSeries> Series { get; }
    public string? Note { get; }
    public bool IsSynthetic => Provenance == DataProvenance.Synthetic;

    public string AxisTitle => LengthKindText.AxisTitle(LengthKind);

    public string ProvenanceBanner => IsSynthetic
        ? "SYNTHETIC \u2014 demonstration data, not an engineering result"
        : "External result \u2014 provenance managed by the producing adapter";

    public CurveSeries? FindSeries(int modeNumber) => Series.FirstOrDefault(s => s.ModeNumber == modeNumber);

    /// <summary>Bounds of valid points only (length, load factor); null when no valid point exists.</summary>
    public (double XMin, double XMax, double YMin, double YMax)? ValidBounds()
    {
        double xMin = double.MaxValue, xMax = double.MinValue, yMin = double.MaxValue, yMax = double.MinValue;
        bool any = false;
        foreach (var p in Series.SelectMany(s => s.Points).Where(p => p.IsValid))
        {
            any = true;
            double y = p.LoadFactor!.Value;
            xMin = Math.Min(xMin, p.LengthMm);
            xMax = Math.Max(xMax, p.LengthMm);
            yMin = Math.Min(yMin, y);
            yMax = Math.Max(yMax, y);
        }

        return any ? (xMin, xMax, yMin, yMax) : null;
    }

    public static string FormatNumber(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
