using Animusphere.BucklingCurve.Prototype.Model;
using Avalonia;

namespace Animusphere.BucklingCurve.Prototype.Plot;

/// <summary>Screen-space geometry of the plot area plus the data window.</summary>
public sealed record PlotLayout(Rect PlotRect, Rect StripRect, PlotView View, IReadOnlyDictionary<int, int> StripRowByMode)
{
    public Point ToScreen(double lengthMm, double loadFactor)
        => new(View.MapX(lengthMm, PlotRect.X, PlotRect.Width), View.MapY(loadFactor, PlotRect.Y, PlotRect.Height));

    public double ScreenX(double lengthMm) => View.MapX(lengthMm, PlotRect.X, PlotRect.Width);

    public double StripY(int mode)
        => StripRect.Y + (StripRowByMode.TryGetValue(mode, out int row) ? row : 0) * StripRowHeight + StripRowHeight / 2;

    public const double StripRowHeight = 11;
}

public sealed record PlotHit(int ModeNumber, int PointIndex, CurvePoint Point, bool InStatusStrip, double DistancePx);

public static class PlotHitTester
{
    /// <summary>Nearest visible sample within <paramref name="radiusPx"/>; valid points on the plot, invalid ones in the status strip.</summary>
    public static PlotHit? Find(
        PlotLayout layout,
        BucklingCurveDataset dataset,
        ISet<int> hiddenModes,
        Point screen,
        double radiusPx = 10)
    {
        PlotHit? best = null;
        foreach (var series in dataset.Series)
        {
            if (hiddenModes.Contains(series.ModeNumber))
                continue;

            for (int i = 0; i < series.Points.Count; i++)
            {
                var p = series.Points[i];
                Point at;
                bool strip;
                if (p.IsValid)
                {
                    double y = p.LoadFactor!.Value;
                    if (!PlotView.IsPlottable(layout.View.XScale, p.LengthMm) || !PlotView.IsPlottable(layout.View.YScale, y))
                        continue;
                    at = layout.ToScreen(p.LengthMm, y);
                    if (!layout.PlotRect.Contains(at))
                        continue;
                    strip = false;
                }
                else
                {
                    if (!PlotView.IsPlottable(layout.View.XScale, p.LengthMm))
                        continue;
                    double x = layout.ScreenX(p.LengthMm);
                    if (x < layout.PlotRect.Left || x > layout.PlotRect.Right)
                        continue;
                    at = new Point(x, layout.StripY(series.ModeNumber));
                    strip = true;
                }

                double d = Math.Sqrt((at.X - screen.X) * (at.X - screen.X) + (at.Y - screen.Y) * (at.Y - screen.Y));
                if (d <= radiusPx && (best is null || d < best.DistancePx))
                    best = new PlotHit(series.ModeNumber, i, p, strip, d);
            }
        }

        return best;
    }
}
