namespace Animusphere.BucklingCurve.Prototype.Model;

/// <summary>
/// Fabricated demonstration curves. The formulas are arbitrary smooth shapes chosen to exercise the plot;
/// they are NOT derived from any section, load or finite strip computation.
/// </summary>
public static class SyntheticDatasetFactory
{
    public const string SignatureId = "SYN-HW-001";
    public const string MemberId = "SYN-ML-001";
    public const string FailureId = "SYN-FAIL-001";

    public static IReadOnlyList<BucklingCurveDataset> CreateAll() =>
        [CreateSignature(), CreateMember(), CreateWithFailures()];

    public static BucklingCurveDataset CreateSignature()
    {
        double[] lengths = LogSpaced(10, 10000, 60);
        var series = new List<CurveSeries>();
        // (dip position mm, dip floor, steepness) per mode order; invented numbers.
        (double L0, double Floor, double K)[] modes =
        [
            (45, 0.62, 1.6), (160, 1.05, 1.4), (700, 1.9, 1.2), (60, 2.6, 1.8), (260, 3.4, 1.5)
        ];
        for (int m = 0; m < modes.Length; m++)
        {
            var (l0, floor, k) = modes[m];
            var pts = lengths.Select(l => new CurvePoint(l, Shape(l, l0, floor, k))).ToArray();
            series.Add(new CurveSeries(m + 1, pts));
        }

        return new BucklingCurveDataset(
            SignatureId,
            "SYNTHETIC half-wavelength sweep (5 mode orders)",
            LengthKind.HalfWavelength,
            DataProvenance.Synthetic,
            series,
            "Fabricated curves for plot testing only.");
    }

    public static BucklingCurveDataset CreateMember()
    {
        double[] lengths = LogSpaced(300, 30000, 48);
        var series = new List<CurveSeries>();
        (double L0, double Floor, double K)[] modes = [(2500, 0.8, 1.3), (6000, 1.4, 1.2), (1200, 2.2, 1.5), (9000, 3.0, 1.1)];
        for (int m = 0; m < modes.Length; m++)
        {
            var (l0, floor, k) = modes[m];
            var pts = lengths.Select(l => new CurvePoint(l, Shape(l, l0, floor, k))).ToArray();
            series.Add(new CurveSeries(m + 1, pts));
        }

        return new BucklingCurveDataset(
            MemberId,
            "SYNTHETIC physical member length sweep (4 mode orders)",
            LengthKind.MemberLength,
            DataProvenance.Synthetic,
            series,
            "Member length L is a physical length, not a half-wavelength.");
    }

    public static BucklingCurveDataset CreateWithFailures()
    {
        double[] lengths = LogSpaced(10, 10000, 40);
        var m1 = new List<CurvePoint>();
        var m2 = new List<CurvePoint>();
        for (int i = 0; i < lengths.Length; i++)
        {
            double l = lengths[i];
            double v1 = Shape(l, 50, 0.7, 1.5);
            double v2 = Shape(l, 300, 1.3, 1.3);
            m1.Add(i switch
            {
                12 => new CurvePoint(l, null, PointStatus.Failed, "Synthetic solver failure"),
                13 => new CurvePoint(l, null, PointStatus.Missing, "Synthetic missing record"),
                27 => new CurvePoint(l, v1 * 1.04, PointStatus.NotConverged, "Synthetic: residual above tolerance; value untrusted"),
                _ => new CurvePoint(l, v1)
            });
            m2.Add(i switch
            {
                20 or 21 => new CurvePoint(l, null, PointStatus.Missing, "Synthetic missing record"),
                33 => new CurvePoint(l, null, PointStatus.NotConverged, "Synthetic: did not converge"),
                _ => new CurvePoint(l, v2)
            });
        }

        return new BucklingCurveDataset(
            FailureId,
            "SYNTHETIC curve with failed / missing / not-converged points",
            LengthKind.HalfWavelength,
            DataProvenance.Synthetic,
            [new CurveSeries(1, m1), new CurveSeries(2, m2)],
            "Invalid points are never connected and never receive candidate markers across the gap.");
    }

    // Smooth bowl in log(length): floor at l0, rising on both sides; steepness k. Arbitrary, not a physical law.
    private static double Shape(double l, double l0, double floor, double k)
    {
        double x = Math.Log10(l / l0);
        return floor * (1.0 + k * x * x);
    }

    private static double[] LogSpaced(double min, double max, int count)
    {
        var result = new double[count];
        double a = Math.Log10(min), b = Math.Log10(max);
        for (int i = 0; i < count; i++)
            result[i] = Math.Round(Math.Pow(10, a + (b - a) * i / (count - 1)), 3);
        return result;
    }
}
