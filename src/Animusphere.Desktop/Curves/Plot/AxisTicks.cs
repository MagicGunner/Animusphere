using System.Globalization;

namespace Animusphere.Desktop.Curves.Plot;

public readonly record struct AxisTick(double Value, bool IsMajor, string? Label);

public static class AxisTicks
{
    /// <summary>Grid positions for the visible transformed range [tMin, tMax]; values are in data units.</summary>
    public static IReadOnlyList<AxisTick> Generate(AxisScale scale, double tMin, double tMax, int targetMajor = 6)
    {
        if (!double.IsFinite(tMin) || !double.IsFinite(tMax) || tMax <= tMin)
        {
            return [];
        }

        return scale == AxisScale.Log ? LogTicks(tMin, tMax) : LinearTicks(tMin, tMax, targetMajor);
    }

    public static double NiceStep(double span, int targetCount)
    {
        double raw = span / Math.Max(targetCount, 1);
        double mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double n = raw / mag;
        double nice = n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10;
        return nice * mag;
    }

    public static string FormatLabel(double value)
    {
        double a = Math.Abs(value);
        if (a != 0 && (a >= 1e6 || a < 1e-3))
        {
            return value.ToString("0.##E+0", CultureInfo.InvariantCulture);
        }

        return value.ToString("G6", CultureInfo.InvariantCulture);
    }

    private static IReadOnlyList<AxisTick> LinearTicks(double min, double max, int target)
    {
        double step = NiceStep(max - min, target);
        var ticks = new List<AxisTick>();
        double first = Math.Ceiling(min / step) * step;
        for (int i = 0; i < 200; i++)
        {
            double v = Math.Round(first + i * step, 12);
            if (v > max + step * 1e-9)
            {
                break;
            }

            ticks.Add(new AxisTick(v, true, FormatLabel(v)));
        }

        double half = step / 2;
        var minors = new List<AxisTick>();
        double firstMinor = Math.Ceiling(min / half) * half;
        for (int i = 0; i < 400; i++)
        {
            double v = Math.Round(firstMinor + i * half, 12);
            if (v > max + half * 1e-9)
            {
                break;
            }

            if (Math.Abs(v / step - Math.Round(v / step)) > 1e-6)
            {
                minors.Add(new AxisTick(v, false, null));
            }
        }

        ticks.AddRange(minors);
        return ticks;
    }

    private static IReadOnlyList<AxisTick> LogTicks(double tMin, double tMax)
    {
        var ticks = new List<AxisTick>();
        int k0 = (int)Math.Floor(tMin);
        int k1 = (int)Math.Ceiling(tMax);
        int decadeStep = Math.Max(1, (k1 - k0) / 8);
        bool minors = k1 - k0 <= 8;
        for (int k = k0; k <= k1; k++)
        {
            double decade = Math.Pow(10, k);
            if ((k - k0) % decadeStep == 0 && k >= tMin - 1e-9 && k <= tMax + 1e-9)
            {
                ticks.Add(new AxisTick(decade, true, FormatLabel(decade)));
            }

            if (!minors)
            {
                continue;
            }

            for (int m = 2; m <= 9; m++)
            {
                double v = m * decade;
                double t = Math.Log10(v);
                if (t >= tMin && t <= tMax)
                {
                    ticks.Add(new AxisTick(v, false, null));
                }
            }
        }

        return ticks;
    }
}
