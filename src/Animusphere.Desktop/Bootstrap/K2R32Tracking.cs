using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Reconstruction;
using Animusphere.Cufsm.Section;
using Animusphere.Cufsm.Analysis;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2R32Tracking
{
    private sealed record Group(int[] Numbers, DisplacementSubspace? Basis, LongWavelengthBranchBehavior Behavior);
    private sealed class Track
    {
        internal List<SignatureBranchObservation> Samples { get; } = [];
        internal HashSet<LongWavelengthBranchBehavior> Behaviors { get; } = [];
    }

    internal static LongWavelengthSignatureTrace Analyze(SectionMesh mesh, LengthAnalysisPointResult[] points,
        SignatureScanTrace trace, string runId, CancellationToken token)
    {
        var properties = SectionPropertiesCalculator.ComputeProperties(mesh, token).Value;
        var tracks = new List<Track>();
        var previous = new List<(Group Group, Track Track)>();
        var lowestTracks = new Track?[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var p = points[i];
            var current = new List<(Group Group, Track Track)>();
            var groups = Groups(mesh, p, properties);
            var scores = new double[previous.Count, groups.Count];
            for (int j = 0; j < previous.Count; j++)
                for (int k = 0; k < groups.Count; k++)
                    scores[j, k] = groups[k].Basis is { } basis ? previous[j].Group.Basis?.Similarity(basis) ?? 0 : 0;
            for (int k = 0; k < groups.Count; k++)
            {
                var group = groups[k];
                var candidates = Enumerable.Range(0, previous.Count).Where(j => scores[j, k] >= .99).ToArray();
                int match = candidates.Length == 1 &&
                    Enumerable.Range(0, groups.Count).Count(t => scores[candidates[0], t] >= .99) == 1 ? candidates[0] : -1;
                var track = match < 0 ? new Track() : previous[match].Track;
                if (match < 0) tracks.Add(track);
                double? mac = null, angle = null;
                if (match >= 0)
                {
                    if (group.Numbers.Length == 1) mac = scores[match, k];
                    else angle = previous[match].Group.Basis!.MaximumPrincipalAngle(group.Basis!);
                }
                track.Samples.Add(new(i, group.Numbers,
                    group.Basis is null || (match < 0 && i > 0) ? SignatureBranchContinuity.Ambiguous : SignatureBranchContinuity.Matched, mac, angle));
                track.Behaviors.Add(group.Behavior);
                current.Add((group, track));
                if (group.Numbers.Length == 1 && group.Numbers[0] == p.Modes.MinBy(m => m.LoadFactorLambda)!.ModeIndex)
                    lowestTracks[i] = track;
            }
            previous = current;
        }
        var branches = tracks.Select((t, i) => new SignatureBranchTrack($"branch-{i + 1}",
            t.Behaviors.Count == 1 && t.Samples.Count >= 2 ? t.Behaviors.Single() : LongWavelengthBranchBehavior.Undetermined,
            $"{runId}/branch-{i + 1}", t.Samples.AsReadOnly())).ToArray();
        return new(FindMinima(points, trace, lowestTracks), branches);
    }

    private static List<Group> Groups(SectionMesh mesh, LengthAnalysisPointResult point, SectionPropertiesResult? props)
    {
        var groups = new List<Group>();
        if (point.BucklingStatus != FsmBucklingPointStatus.CertifiedModes) return groups;
        var ordered = point.Modes.OrderBy(m => m.LoadFactorLambda).ToArray();
        for (int i = 0; i < ordered.Length;)
        {
            int end = i + 1;
            // Treat neighbours within the same-model comparison tolerance as a near group.
            while (end < ordered.Length && (ordered[end].ClusterId == ordered[end - 1].ClusterId ||
                ordered[end].LoadFactorLambda / ordered[end - 1].LoadFactorLambda - 1 <= .001)) end++;
            var members = ordered[i..end];
            var basis = DisplacementSubspace.FromColumns(members.Select(m => Displacements(mesh, point, m)));
            groups.Add(new(members.Select(m => m.ModeIndex).ToArray(), basis,
                basis is not null && members.Length == 1 && point.LengthMm >= 3000
                    ? Behavior(mesh, members[0], props) : LongWavelengthBranchBehavior.Undetermined));
            i = end;
        }
        return groups;
    }

    // Same dimensionless longitudinal coordinate, strip Gauss stations and area weights.
    // At xi=1/4 the single S-S sine and cosine both have nonzero amplitude.
    private static double[] Displacements(SectionMesh mesh, LengthAnalysisPointResult p, BucklingMode m)
    {
        var column = new List<double>();
        for (int i = 0; i < mesh.Strips.Count; i++)
        {
            var strip = mesh.Strips[i];
            var start = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
            var end = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
            double weight = Math.Sqrt(double.Hypot(end.XMm - start.XMm, end.ZMm - start.ZMm) * strip.ThicknessMm / 2);
            foreach (double eta in new[] { (1 - 1 / Math.Sqrt(3)) / 2, (1 + 1 / Math.Sqrt(3)) / 2 })
            {
                var u = ModeShapeSampler.EvaluateStripPoint(mesh, m, p.LengthKind, p.LengthMm, p.EndCondition, i, .25, eta)
                    .UnscaledGlobalDisplacement;
                column.AddRange([weight * u.X, weight * u.Y, weight * u.Z]);
            }
        }
        return column.ToArray();
    }

    private static LongWavelengthBranchBehavior Behavior(SectionMesh mesh, BucklingMode mode, SectionPropertiesResult? props)
    {
        if (props?.ShearCenterXMm.Value is not double sx || props.ShearCenterZMm.Value is not double sz)
            return LongWavelengthBranchBehavior.Undetermined;
        var weights = new double[mesh.Nodes.Count];
        foreach (var strip in mesh.Strips)
        {
            int i = mesh.ExternalNodeIdToIndex[strip.StartNodeId], j = mesh.ExternalNodeIdToIndex[strip.EndNodeId];
            var left = mesh.Nodes[i];
            var right = mesh.Nodes[j];
            double half = .5 * strip.ThicknessMm * double.Hypot(left.XMm - right.XMm, left.ZMm - right.ZMm);
            weights[i] += half;
            weights[j] += half;
        }
        var v = mode.RawEigenvector.ToArray();
        var nodes = mesh.Nodes.Select((n, i) => (X: n.XMm - props.CentroidXMm, Z: n.ZMm - props.CentroidZMm,
            U: v[mode.DofMap.GetIndexBySlot(0, i, DofKind.U)], W: v[mode.DofMap.GetIndexBySlot(0, i, DofKind.W)],
            Weight: weights[i] / props.AreaMm2)).ToArray();
        double tx = nodes.Sum(n => n.Weight * n.U), tz = nodes.Sum(n => n.Weight * n.W);
        double radius2 = nodes.Sum(n => n.Weight * (n.X * n.X + n.Z * n.Z));
        double rot = nodes.Sum(n => n.Weight * (n.X * (n.W - tz) - n.Z * (n.U - tx))) / radius2;
        double energy = nodes.Sum(n => n.Weight * (n.U * n.U + n.W * n.W));
        double distortion = nodes.Sum(n => n.Weight * (Math.Pow(n.U - tx + rot * n.Z, 2) + Math.Pow(n.W - tz - rot * n.X, 2)));
        if (energy <= 0 || distortion > .0025 * energy) return LongWavelengthBranchBehavior.Undetermined;
        double dx = sx - props.CentroidXMm, dz = sz - props.CentroidZMm;
        double translation = double.Hypot(tx - rot * dz, tz + rot * dx);
        double twist = Math.Abs(rot) * Math.Sqrt(radius2 + dx * dx + dz * dz);
        if (twist <= .1 * translation) return LongWavelengthBranchBehavior.Flexural;
        if (translation <= .1 * twist) return LongWavelengthBranchBehavior.Torsional;
        return LongWavelengthBranchBehavior.FlexuralTorsional;
    }

    private static List<SignatureSampledMinimum> FindMinima(LengthAnalysisPointResult[] points, SignatureScanTrace trace,
        Track?[] lowest)
    {
        var answer = new List<SignatureSampledMinimum>();
        var roots = points.Select(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes ?
            p.Modes.MinBy(m => m.LoadFactorLambda) : null).ToArray();
        foreach (var r in trace.Regions.Where(r => r.IsMinimum && r.State == SignatureRegionState.Converged))
        {
            int c = Array.FindIndex(points, p => p.LengthMm == r.SampleMm);
            int l = Array.FindIndex(points, p => p.LengthMm == r.LowerMm);
            int h = Array.FindIndex(points, p => p.LengthMm == r.UpperMm);
            if (l >= 0 && c > l && h > c && lowest[c] is not null && lowest[l] == lowest[c] && lowest[h] == lowest[c] &&
                roots[c]!.LoadFactorLambda < roots[l]!.LoadFactorLambda && roots[c]!.LoadFactorLambda < roots[h]!.LoadFactorLambda)
                answer.Add(new(new(c, roots[c]!.ModeIndex), SignatureMinimumLocation.Interior, new(l, h, r.State)));
        }
        if (roots.Length < 2 || roots.Any(m => m is null)) return answer;
        foreach (int i in new[] { 0, roots.Length - 1 })
        {
            int neighbor = i == 0 ? 1 : i - 1;
            if (lowest[i] is not null && lowest[i] == lowest[neighbor] &&
                roots.Where((_, j) => j != i).All(m => m!.LoadFactorLambda > roots[i]!.LoadFactorLambda))
                answer.Add(new(new(i, roots[i]!.ModeIndex), i == 0 ? SignatureMinimumLocation.LowerScanBoundary :
                    SignatureMinimumLocation.UpperScanBoundary, null));
        }
        return answer;
    }
}
