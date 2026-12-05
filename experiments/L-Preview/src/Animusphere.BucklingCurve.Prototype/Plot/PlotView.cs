namespace Animusphere.BucklingCurve.Prototype.Plot;

public enum AxisScale
{
    Linear = 0,
    Log = 1
}

/// <summary>
/// Visible window of the plot. Bounds are stored in transformed space (log10 for log axes) so that
/// zoom and pan are uniform on screen regardless of the axis scale.
/// </summary>
public sealed class PlotView
{
    private const double MinSpan = 1e-9;

    public AxisScale XScale { get; private set; } = AxisScale.Linear;
    public AxisScale YScale { get; private set; } = AxisScale.Linear;
    public double TXMin { get; private set; }
    public double TXMax { get; private set; } = 1;
    public double TYMin { get; private set; }
    public double TYMax { get; private set; } = 1;

    public double XMin => Inverse(XScale, TXMin);
    public double XMax => Inverse(XScale, TXMax);
    public double YMin => Inverse(YScale, TYMin);
    public double YMax => Inverse(YScale, TYMax);

    public static double Forward(AxisScale scale, double value) => scale == AxisScale.Log ? Math.Log10(value) : value;

    public static double Inverse(AxisScale scale, double t) => scale == AxisScale.Log ? Math.Pow(10, t) : t;

    /// <summary>True if the data value can be shown on this axis (log axes need a positive value).</summary>
    public static bool IsPlottable(AxisScale scale, double value)
        => double.IsFinite(value) && (scale == AxisScale.Linear || value > 0);

    /// <summary>Fits the window to data bounds (data units, positive) with a margin and applies the scales.</summary>
    public void Fit(AxisScale xScale, AxisScale yScale, double xMin, double xMax, double yMin, double yMax)
    {
        XScale = xScale;
        YScale = yScale;
        (TXMin, TXMax) = PaddedRange(xScale, xMin, xMax, 0.04);
        (TYMin, TYMax) = PaddedRange(yScale, yMin, yMax, 0.08);
    }

    public void Fit(double xMin, double xMax, double yMin, double yMax) => Fit(XScale, YScale, xMin, xMax, yMin, yMax);

    /// <summary>Zooms by <paramref name="factor"/> (&gt;1 zooms in) about an anchor given as plot fractions (0..1, y from top).</summary>
    public void Zoom(double factor, double anchorFx, double anchorFyFromTop, bool zoomX = true, bool zoomY = true)
    {
        if (!double.IsFinite(factor) || factor <= 0)
            return;

        double fy = 1 - anchorFyFromTop;
        if (zoomX)
            (TXMin, TXMax) = ZoomRange(TXMin, TXMax, factor, anchorFx);
        if (zoomY)
            (TYMin, TYMax) = ZoomRange(TYMin, TYMax, factor, fy);
    }

    /// <summary>Moves the data with the pointer: dragging right/down by the given plot fractions.</summary>
    public void Pan(double dxFraction, double dyFractionDown)
    {
        double sx = TXMax - TXMin;
        double sy = TYMax - TYMin;
        TXMin -= dxFraction * sx;
        TXMax -= dxFraction * sx;
        TYMin += dyFractionDown * sy;
        TYMax += dyFractionDown * sy;
    }

    public double MapX(double value, double left, double width)
        => left + (Forward(XScale, value) - TXMin) / (TXMax - TXMin) * width;

    public double MapY(double value, double top, double height)
        => top + (1 - (Forward(YScale, value) - TYMin) / (TYMax - TYMin)) * height;

    public double UnmapX(double screenX, double left, double width)
        => Inverse(XScale, TXMin + (screenX - left) / width * (TXMax - TXMin));

    public double UnmapY(double screenY, double top, double height)
        => Inverse(YScale, TYMin + (1 - (screenY - top) / height) * (TYMax - TYMin));

    private static (double Min, double Max) ZoomRange(double min, double max, double factor, double anchorFraction)
    {
        double span = max - min;
        double anchor = min + anchorFraction * span;
        double newSpan = Math.Max(span / factor, MinSpan);
        newSpan = Math.Min(newSpan, 1e6);
        double newMin = anchor - anchorFraction * newSpan;
        return (newMin, newMin + newSpan);
    }

    private static (double Min, double Max) PaddedRange(AxisScale scale, double min, double max, double pad)
    {
        if (!IsPlottable(scale, min) || !IsPlottable(scale, max))
            return (0, 1);

        double a = Forward(scale, min);
        double b = Forward(scale, max);
        if (b - a < MinSpan)
        {
            double mid = (a + b) / 2;
            double half = scale == AxisScale.Log ? 0.5 : Math.Max(Math.Abs(mid) * 0.1, 0.5);
            return (mid - half, mid + half);
        }

        double d = (b - a) * pad;
        return (a - d, b + d);
    }
}
