using Animusphere.Desktop.Curves.Model;
using Avalonia;

namespace Animusphere.Desktop.Curves.Plot;

/// <summary>Screen-space geometry of the plot area plus the data window.</summary>
public sealed record PlotLayout(Rect PlotRect, Rect StripRect, PlotView View, IReadOnlyDictionary<int, int> StripRowByMode)
{
    public const double StripRowHeight = 11;

    public Point ToScreen(double lengthMm, double loadFactor)
        => new(View.MapX(lengthMm, PlotRect.X, PlotRect.Width), View.MapY(loadFactor, PlotRect.Y, PlotRect.Height));

    public double ScreenX(double lengthMm) => View.MapX(lengthMm, PlotRect.X, PlotRect.Width);

    public double StripY(int originalModeNumber)
        => StripRect.Y + (StripRowByMode.TryGetValue(originalModeNumber, out int row) ? row : 0) * StripRowHeight + StripRowHeight / 2;
}

/// <summary>The drawn marker under the pointer. It carries the sample itself, i.e. its original indices.</summary>
public sealed record PlotHit(CurveSample Sample, bool InStatusStrip, double DistancePx);

public static class PlotHitTester
{
    /// <summary>
    /// Finds the DRAWN marker under a screen point (valid samples on the plot, others in the status strip).
    /// This is a pixel hit test of what is displayed; it is not a lookup by load-factor value and the result is
    /// the sample object with its original length index and original mode number.
    /// </summary>
    public static PlotHit? Find(
        PlotLayout layout,
        CurveDataset dataset,
        ISet<int> hiddenModes,
        Point screen,
        double radiusPx = 10,
        CurveVerticalAxisKind verticalAxis = CurveVerticalAxisKind.LoadFactor,
        bool signatureOnly = false)
    {
        PlotHit? best = null;
        foreach (CurveSeries series in dataset.PlotSeries(signatureOnly))
        {
            if (!series.IsSignature && hiddenModes.Contains(series.OriginalModeNumber))
            {
                continue;
            }

            foreach (CurveSample sample in series.Samples)
            {
                Point at;
                bool strip;
                if (sample.IsValid && sample.GetPlottedY(verticalAxis) is { } y)
                {
                    if (!PlotView.IsPlottable(layout.View.XScale, sample.LengthMm) || !PlotView.IsPlottable(layout.View.YScale, y))
                    {
                        continue;
                    }

                    at = layout.ToScreen(sample.LengthMm, y);
                    if (!layout.PlotRect.Contains(at))
                    {
                        continue;
                    }

                    strip = false;
                }
                else
                {
                    if (sample.IsValid || !PlotView.IsPlottable(layout.View.XScale, sample.LengthMm))
                    {
                        continue;
                    }

                    double x = layout.ScreenX(sample.LengthMm);
                    if (x < layout.PlotRect.Left || x > layout.PlotRect.Right)
                    {
                        continue;
                    }

                    at = new Point(x, layout.StripY(series.OriginalModeNumber));
                    strip = true;
                }

                double d = Math.Sqrt((at.X - screen.X) * (at.X - screen.X) + (at.Y - screen.Y) * (at.Y - screen.Y));
                if (d <= radiusPx && (best is null || d < best.DistancePx))
                {
                    best = new PlotHit(sample, strip, d);
                }
            }
        }

        return best;
    }
}
