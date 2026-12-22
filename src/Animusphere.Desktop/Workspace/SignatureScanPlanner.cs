using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Workspace;

/// <summary>
/// Schedules real half-wavelength evaluations within one guarded desktop run.
/// Distances and subdivision are logarithmic. A positive root is never inferred between samples.
/// </summary>
internal static class SignatureScanPlanner
{
    internal const int MaximumInitialPoints = 60;
    internal const int MaximumPoints = 108;
    internal const int MaximumRefinementPasses = 5;
    internal const int MaximumRegions = 8;
    internal const int MaximumHalfWavelengthMm = 10000;
    internal static readonly TimeSpan AdaptiveDeadline = TimeSpan.FromMinutes(3);

    // An observed minimum is enough for a range warning, even for a
    // repeated root whose branch continuity cannot be established.
    internal static bool LowestAtLowerBoundary(AnalysisResult result)
    {
        if (result.AnalysisType != AnalysisType.SignatureCurve || result.Points.Count < 2 ||
            Root(result.Points[0]) is not double first)
            return false;
        return result.Points.Skip(1).All(p => Root(p) is not double other || other >= first);
    }

    internal static bool IsExtended(IReadOnlyList<double> lengths) =>
        lengths.Count > 16 || lengths[^1] > 6000;

    internal static bool CheckInitialLengths(IReadOnlyList<double> lengths, int maximumMm = MaximumHalfWavelengthMm)
    {
        if (lengths.Count is < 2 or > MaximumInitialPoints)
            return false;
        double previous = 0;
        foreach (double a in lengths)
        {
            if (!double.IsFinite(a) || a < 40 || a > maximumMm || a <= previous)
                return false;
            previous = a;
        }
        return true;
    }

    internal static Region[] FindRegions(IReadOnlyList<LengthAnalysisPointResult> points, double? focus)
    {
        var regions = new List<Region>();
        for (int i = 1; i < points.Count - 1; i++)
        {
            var left = points[i - 1];
            var center = points[i];
            var right = points[i + 1];
            if (Root(left) is not double a || Root(center) is not double b || Root(right) is not double c)
                continue;

            bool minimum = b < a && b < c;
            bool maximum = b > a && b > c;
            if (!minimum && !maximum)
                continue;

            // Ignore changes at numerical-noise scale; gentle minima still qualify.
            double prominence = Math.Min(Math.Abs(a / b - 1), Math.Abs(c / b - 1));
            if (prominence > 1e-8)
                regions.Add(new Region(left.LengthMm, right.LengthMm, center.LengthMm, b, minimum));
        }

        if (focus is double selected)
            return regions.Where(r => r.IsMinimum).OrderBy(r => Math.Abs(Math.Log(r.Center / selected))).Take(1).ToArray();

        return regions.OrderByDescending(r => r.IsMinimum).Take(MaximumRegions).ToArray();
    }

    internal static bool Matches(AnalysisResult result, IReadOnlyList<double>? initial = null)
    {
        if (result.SignatureScan is not { } trace)
            return initial is null || result.Points.Select(p => p.LengthMm).SequenceEqual(initial);
        bool qualification = K2R32ProductCases.IsQualification(result);
        int maximum = qualification ? K2R32ProductCases.MaximumHalfWavelengthMm : MaximumHalfWavelengthMm;
        if (trace.Passes.Count is < 1 or > MaximumPoints || trace.Passes.Any(p => p.HalfWavelengthsMm.Count is < 1 or > MaximumInitialPoints) ||
            !CheckInitialLengths(trace.Passes[0].HalfWavelengthsMm, maximum) ||
            (qualification && (trace.LongWavelength is null ||
                !K2R32ProductCases.Matches(result.CaseId, trace.Passes[0].HalfWavelengthsMm))))
            return false;

        var expected = trace.Passes.SelectMany(p => p.HalfWavelengthsMm).Order().ToArray();
        return expected.Length <= MaximumPoints &&
            (initial is null || trace.Passes[0].HalfWavelengthsMm.SequenceEqual(initial)) &&
            expected.Distinct().SequenceEqual(result.Points.Select(p => p.LengthMm)) &&
            expected.Length == result.Points.Count &&
            expected[0] >= trace.Passes[0].HalfWavelengthsMm[0] &&
            expected[^1] <= trace.Passes[0].HalfWavelengthsMm[^1] &&
            LongWavelengthTraceValidation.Matches(result, trace) && trace.Regions.Count <= MaximumRegions &&
            trace.Regions.All(r => Enum.IsDefined(r.State) && r.LowerMm < r.SampleMm && r.SampleMm < r.UpperMm &&
                expected.Contains(r.LowerMm) && expected.Contains(r.SampleMm) && expected.Contains(r.UpperMm));
    }

    private static double? Root(LengthAnalysisPointResult p) =>
        p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes
            ? p.Modes.MinBy(m => m.LoadFactorLambda)?.LoadFactorLambda
            : null;

    internal sealed class Region(double left, double right, double center, double lambda, bool isMinimum)
    {
        internal double Left { get; private set; } = left;
        internal double Right { get; private set; } = right;
        internal double Center { get; private set; } = center;
        internal double Lambda { get; private set; } = lambda;
        internal bool IsMinimum => isMinimum;
        internal SignatureRegionState State { get; private set; } = SignatureRegionState.BudgetLimited;
        internal bool CanContinue => State == SignatureRegionState.BudgetLimited;

        internal IEnumerable<double> Candidates()
        {
            yield return Math.Sqrt(Left * Center);
            yield return Math.Sqrt(Center * Right);
        }

        private int _qualifyingRounds;

        internal void Update(SortedDictionary<double, LengthAnalysisPointResult> points, bool strict = false)
        {
            double before = Center;
            double beforeValue = Lambda;
            var bracket = points.Where(p => p.Key >= Left && p.Key <= Right).ToArray();
            if (bracket.Any(p => Root(p.Value) is null))
            {
                State = SignatureRegionState.Incomplete;
                return;
            }

            int best = 0;
            for (int i = 1; i < bracket.Length; i++)
            {
                double current = Root(bracket[i].Value)!.Value;
                if (isMinimum ? current < Root(bracket[best].Value)!.Value : current > Root(bracket[best].Value)!.Value)
                    best = i;
            }

            if (best == 0 || best == bracket.Length - 1)
            {
                State = SignatureRegionState.Incomplete;
                return;
            }

            Left = bracket[best - 1].Key;
            Center = bracket[best].Key;
            Right = bracket[best + 1].Key;
            Lambda = Root(bracket[best].Value)!.Value;
            if (strict)
            {
                bool stable = Math.Abs(Lambda / beforeValue - 1) <= .0002 && Math.Abs(Center / before - 1) <= .0025 && Right / Left - 1 <= .005;
                _qualifyingRounds = stable ? _qualifyingRounds + 1 : 0;
                if (_qualifyingRounds >= 2) State = SignatureRegionState.Converged;
            }
            else if (Math.Abs(Lambda / beforeValue - 1) <= 0.001 &&
                Math.Abs(Center / before - 1) <= 0.01 && Right / Left - 1 <= 0.02)
                State = SignatureRegionState.Converged;
        }

        internal SignatureScanRegion ToResult() => new(Left, Right, Center, isMinimum, State);
    }
}
