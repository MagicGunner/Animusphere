using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Workspace;

internal static class LongWavelengthTraceValidation
{
    internal static bool Matches(AnalysisResult result, SignatureScanTrace scan)
    {
        if (scan.LongWavelength is not { } trace)
            return true;
        if (trace.Minima is null || trace.Branches is null)
            return false;
        var points = result.Points;
        BucklingMode? Root(int i) => i >= 0 && i < points.Count &&
            points[i].BucklingStatus == FsmBucklingPointStatus.CertifiedModes
            ? points[i].Modes.Where(m => double.IsFinite(m.LoadFactorLambda) && m.LoadFactorLambda > 0)
                .MinBy(m => m.LoadFactorLambda)
            : null;

        var marked = new HashSet<int>();
        foreach (var item in trace.Minima)
        {
            if (item?.Mode is not { } key || !marked.Add(key.OriginalLengthIndex))
                return false;
            int i = key.OriginalLengthIndex;
            if (Root(i) is not { } root || root.ModeIndex != key.OriginalModeNumber)
                return false;
            if (item.Location == SignatureMinimumLocation.Interior)
            {
                if (item.Bracket is not { } range || !Enum.IsDefined(range.State) ||
                    range.LowerLengthIndex >= i || range.UpperLengthIndex <= i ||
                    Root(range.LowerLengthIndex) is not { } left || Root(range.UpperLengthIndex) is not { } right ||
                    root.LoadFactorLambda >= Math.Min(left.LoadFactorLambda, right.LoadFactorLambda) ||
                    !scan.Regions.Any(r => r.IsMinimum && r.State == range.State && r.SampleMm == points[i].LengthMm &&
                        r.LowerMm == points[range.LowerLengthIndex].LengthMm && r.UpperMm == points[range.UpperLengthIndex].LengthMm))
                    return false;
                continue;
            }

            int boundary = item.Location switch
            {
                SignatureMinimumLocation.LowerScanBoundary => 0,
                SignatureMinimumLocation.UpperScanBoundary => points.Count - 1,
                _ => -1
            };
            if (i != boundary || item.Bracket is not null || Enumerable.Range(0, points.Count)
                .Any(j => j != i && (Root(j) is not { } other || other.LoadFactorLambda <= root.LoadFactorLambda)))
                return false;
        }

        var trackIds = new HashSet<string>(StringComparer.Ordinal);
        var used = new HashSet<(int LengthIndex, int ModeNumber)>();
        foreach (var track in trace.Branches)
        {
            if (track is null || string.IsNullOrWhiteSpace(track.TrackId) || !trackIds.Add(track.TrackId) ||
                track.EvidenceReference != $"{result.Manifest.EvidenceId}/{track.TrackId}" ||
                !Enum.IsDefined(track.Behavior) || track.Observations is not { Count: > 0 })
                return false;
            int previous = -1;
            int priorRank = 0;
            foreach (var sample in track.Observations)
            {
                if (sample is null || sample.OriginalLengthIndex <= previous || Root(sample.OriginalLengthIndex) is null ||
                    !Enum.IsDefined(sample.Continuity) || sample.OriginalModeNumbers is not { Count: > 0 } numbers)
                    return false;
                var available = points[sample.OriginalLengthIndex].Modes;
                var selectedClusters = new HashSet<int>();
                foreach (int number in numbers)
                {
                    if (!used.Add((sample.OriginalLengthIndex, number)) ||
                        available.FirstOrDefault(m => m.ModeIndex == number) is not { } selected)
                        return false;
                    selectedClusters.Add(selected.ClusterId);
                }
                if (available.Any(m => selectedClusters.Contains(m.ClusterId) && !numbers.Contains(m.ModeIndex)))
                    return false;

                bool metricsValid = previous < 0
                    ? sample.AdjacentMac is null && sample.AdjacentMaxSubspaceAngleRadians is null
                    : sample.OriginalLengthIndex == previous + 1 && numbers.Count == priorRank &&
                      sample.Continuity == SignatureBranchContinuity.Matched &&
                      (numbers.Count == 1
                        ? sample.AdjacentMac is >= .99 and <= 1 && sample.AdjacentMaxSubspaceAngleRadians is null
                        : sample.AdjacentMac is null && sample.AdjacentMaxSubspaceAngleRadians is >= 0 and <= Math.PI / 2);
                if (!metricsValid)
                    return false;
                previous = sample.OriginalLengthIndex;
                priorRank = numbers.Count;
            }
        }
        return true;
    }
}
