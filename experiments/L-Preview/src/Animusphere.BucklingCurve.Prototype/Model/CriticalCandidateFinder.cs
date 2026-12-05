namespace Animusphere.BucklingCurve.Prototype.Model;

/// <summary>
/// Local-minimum marker only. A candidate says "this sampled point is a local minimum of the plotted
/// curve"; it never says local, distortional or global buckling. Mode classification requires modal evidence.
/// </summary>
public sealed record CriticalCandidate(int ModeNumber, int PointIndex, double LengthMm, double LoadFactor);

public static class CriticalCandidateFinder
{
    /// <summary>Strict local minima among three consecutive Valid samples; endpoints and gaps never qualify.</summary>
    public static IReadOnlyList<CriticalCandidate> Find(CurveSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var result = new List<CriticalCandidate>();
        var pts = series.Points;
        for (int i = 1; i < pts.Count - 1; i++)
        {
            if (!pts[i - 1].IsValid || !pts[i].IsValid || !pts[i + 1].IsValid)
                continue;

            double prev = pts[i - 1].LoadFactor!.Value;
            double cur = pts[i].LoadFactor!.Value;
            double next = pts[i + 1].LoadFactor!.Value;
            if (cur < prev && cur < next)
                result.Add(new CriticalCandidate(series.ModeNumber, i, pts[i].LengthMm, cur));
        }

        return result;
    }

    public static IReadOnlyList<CriticalCandidate> Find(BucklingCurveDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        return dataset.Series.SelectMany(Find).ToArray();
    }
}
