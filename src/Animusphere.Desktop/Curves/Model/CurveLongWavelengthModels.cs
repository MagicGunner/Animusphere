using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Editor;

namespace Animusphere.Desktop.Curves.Model;

/// <summary>
/// One K2-R3.2 sampled minimum projected from <see cref="LongWavelengthSignatureTrace.Minima"/>.
/// Strictly separates scan boundary minima (<see cref="SignatureMinimumLocation.LowerScanBoundary"/> /
/// <see cref="SignatureMinimumLocation.UpperScanBoundary"/>, <c>Bracket == null</c>, no interior valley convergence status)
/// from certified bracketed interior valleys (<see cref="SignatureMinimumLocation.Interior"/>).
/// Selection always uses the original length index and original mode number of the active run.
/// </summary>
public sealed record CurveLongWavelengthMinimumItem(
    int OriginalLengthIndex,
    int DisplayLengthOrdinal,
    int OriginalModeNumber,
    double LengthMm,
    SignatureMinimumLocation Location,
    int? BracketLowerLengthIndex,
    int? BracketUpperLengthIndex,
    double? BracketLowerMm,
    double? BracketUpperMm,
    SignatureRegionState? BracketState,
    double? LoadFactor,
    double? PlottedY,
    string StatusLabel,
    string PrimaryLine,
    string DetailLine,
    bool IsBoundaryMinimum,
    bool IsValidContractRecord,
    bool IsSelectable,
    bool IsSelected);

/// <summary>
/// Explicit status row emitted when a requested lower or upper scan endpoint fails certification
/// or has no valid positive root. Preserves the real endpoint status and never substitutes a nearby valid point.
/// </summary>
public sealed record CurveLongWavelengthEndpointStatusItem(
    bool IsUpperEndpoint,
    int OriginalLengthIndex,
    int DisplayLengthOrdinal,
    double LengthMm,
    FsmBucklingPointStatus? BucklingStatus,
    string StatusLabel,
    string Message,
    string? DiagnosticSummary);

/// <summary>
/// One exact <c>(OriginalLengthIndex, OriginalModeNumber)</c> mode target inside a branch observation.
/// A root cluster exposes every original mode number returned for that cluster so any member can link to 3D.
/// </summary>
public sealed record CurveLongWavelengthModeTarget(
    int OriginalLengthIndex,
    int OriginalModeNumber,
    string Label,
    double? LoadFactor,
    string? ClusterId,
    bool IsSelectable,
    bool IsSelected);

/// <summary>
/// One length-station observation on a <see cref="SignatureBranchTrack"/>, carrying continuity,
/// adjacent MAC (simple root) or max subspace principal angle (cluster), and clickable original mode targets.
/// </summary>
public sealed record CurveLongWavelengthObservationItem(
    string TrackId,
    int OriginalLengthIndex,
    int DisplayLengthOrdinal,
    double LengthMm,
    SignatureBranchContinuity Continuity,
    string ContinuityLabel,
    bool IsAmbiguous,
    bool IsCluster,
    double? AdjacentMac,
    double? AdjacentMaxSubspaceAngleRadians,
    string PrimaryLine,
    string MetricLine,
    string RootKindTag,
    IReadOnlyList<CurveLongWavelengthModeTarget> ModeTargets,
    bool ContainsSelectedMode);

/// <summary>
/// One tracked long-wavelength branch with its unique <c>TrackId</c>, technical shape observation
/// (<see cref="LongWavelengthBranchBehavior"/>, separate from cFSM classification), and <c>EvidenceReference</c>.
/// </summary>
public sealed record CurveLongWavelengthBranchItem(
    string TrackId,
    LongWavelengthBranchBehavior Behavior,
    string BehaviorLabel,
    bool IsUndetermined,
    string EvidenceReference,
    string EvidenceLine,
    string SummaryLine,
    bool HasContractWarning,
    string? ContractWarningText,
    int AmbiguousCount,
    int ClusterCount,
    IReadOnlyList<CurveLongWavelengthObservationItem> Observations);

/// <summary>
/// Immutable UI projection of <see cref="SignatureScanTrace.LongWavelength"/> against the active run's
/// <see cref="AnalysisResult"/> and <see cref="CurveDataset"/>. Returns <see cref="Empty"/> when
/// <c>LongWavelength</c> is absent so legacy results keep identical display and behavior.
/// </summary>
public sealed class CurveLongWavelengthProjection
{
    public static CurveLongWavelengthProjection Empty { get; } = new(
        hasLongWavelengthTrace: false,
        boundaryMinima: [],
        interiorMinima: [],
        endpointNotices: [],
        branches: [],
        noInteriorValleyNotice: string.Empty);

    private CurveLongWavelengthProjection(
        bool hasLongWavelengthTrace,
        IReadOnlyList<CurveLongWavelengthMinimumItem> boundaryMinima,
        IReadOnlyList<CurveLongWavelengthMinimumItem> interiorMinima,
        IReadOnlyList<CurveLongWavelengthEndpointStatusItem> endpointNotices,
        IReadOnlyList<CurveLongWavelengthBranchItem> branches,
        string noInteriorValleyNotice)
    {
        HasLongWavelengthTrace = hasLongWavelengthTrace;
        BoundaryMinima = boundaryMinima;
        InteriorMinima = interiorMinima;
        EndpointNotices = endpointNotices;
        Branches = branches;
        NoInteriorValleyNotice = noInteriorValleyNotice;
    }

    public bool HasLongWavelengthTrace { get; }
    public IReadOnlyList<CurveLongWavelengthMinimumItem> BoundaryMinima { get; }
    public IReadOnlyList<CurveLongWavelengthMinimumItem> InteriorMinima { get; }
    public IReadOnlyList<CurveLongWavelengthEndpointStatusItem> EndpointNotices { get; }
    public IReadOnlyList<CurveLongWavelengthBranchItem> Branches { get; }
    public string NoInteriorValleyNotice { get; }

    public bool HasBoundaryMinima => BoundaryMinima.Count > 0;
    public bool HasInteriorMinima => InteriorMinima.Count > 0;
    public bool HasEndpointNotices => EndpointNotices.Count > 0;
    public bool HasBranches => Branches.Count > 0;

    public CurveLongWavelengthMinimumItem? FindMinimum(int originalLengthIndex, int originalModeNumber)
    {
        foreach (CurveLongWavelengthMinimumItem item in BoundaryMinima)
        {
            if (item.IsValidContractRecord &&
                item.OriginalLengthIndex == originalLengthIndex &&
                item.OriginalModeNumber == originalModeNumber)
            {
                return item;
            }
        }

        foreach (CurveLongWavelengthMinimumItem item in InteriorMinima)
        {
            if (item.IsValidContractRecord &&
                item.OriginalLengthIndex == originalLengthIndex &&
                item.OriginalModeNumber == originalModeNumber)
            {
                return item;
            }
        }

        return null;
    }

    public IReadOnlyList<(CurveLongWavelengthBranchItem Branch, CurveLongWavelengthObservationItem Observation)> FindBranchesForSample(
        int originalLengthIndex,
        int originalModeNumber)
    {
        if (!HasBranches)
        {
            return [];
        }

        var matches = new List<(CurveLongWavelengthBranchItem, CurveLongWavelengthObservationItem)>();
        foreach (CurveLongWavelengthBranchItem branch in Branches)
        {
            foreach (CurveLongWavelengthObservationItem obs in branch.Observations)
            {
                if (obs.OriginalLengthIndex == originalLengthIndex &&
                    obs.ModeTargets.Any(t => t.OriginalModeNumber == originalModeNumber))
                {
                    matches.Add((branch, obs));
                }
            }
        }

        return matches;
    }

    public static CurveLongWavelengthProjection Build(
        AnalysisResult? analysisResult,
        CurveDataset? dataset,
        CurveVerticalAxisKind verticalAxis,
        CurveSample? selectedSample,
        CurveLabels labels)
    {
        ArgumentNullException.ThrowIfNull(labels);

        if (analysisResult?.SignatureScan?.LongWavelength is not { } trace || analysisResult.Points.Count == 0)
        {
            return Empty;
        }

        IReadOnlyList<LengthAnalysisPointResult> points = analysisResult.Points;
        double? requestedLowerMm = analysisResult.SignatureScan.Passes is { Count: > 0 } passes && passes[0].HalfWavelengthsMm.Count > 0
            ? passes[0].HalfWavelengthsMm[0]
            : null;
        double? requestedUpperMm = analysisResult.SignatureScan.Passes is { Count: > 0 } passesU && passesU[0].HalfWavelengthsMm.Count > 0
            ? passesU[0].HalfWavelengthsMm[^1]
            : null;

        var endpointNotices = BuildEndpointNotices(points, labels);
        var boundaryMinima = new List<CurveLongWavelengthMinimumItem>();
        var interiorMinima = new List<CurveLongWavelengthMinimumItem>();

        foreach (SignatureSampledMinimum minimum in trace.Minima)
        {
            CurveLongWavelengthMinimumItem projected = ProjectMinimum(
                minimum,
                points,
                requestedLowerMm,
                requestedUpperMm,
                dataset,
                verticalAxis,
                selectedSample,
                labels);
            if (projected.IsBoundaryMinimum)
            {
                boundaryMinima.Add(projected);
            }
            else
            {
                interiorMinima.Add(projected);
            }
        }

        var branches = BuildBranches(trace.Branches, points, dataset, selectedSample, labels);
        string noInteriorNotice = interiorMinima.Count == 0
            ? labels.Text(CurveKeys.LongWaveNoInteriorValley)
            : string.Empty;

        return new CurveLongWavelengthProjection(
            hasLongWavelengthTrace: true,
            boundaryMinima: Array.AsReadOnly(boundaryMinima.ToArray()),
            interiorMinima: Array.AsReadOnly(interiorMinima.ToArray()),
            endpointNotices: Array.AsReadOnly(endpointNotices.ToArray()),
            branches: Array.AsReadOnly(branches.ToArray()),
            noInteriorValleyNotice: noInteriorNotice);
    }

    private static List<CurveLongWavelengthEndpointStatusItem> BuildEndpointNotices(
        IReadOnlyList<LengthAnalysisPointResult> points,
        CurveLabels labels)
    {
        var list = new List<CurveLongWavelengthEndpointStatusItem>(2);
        if (points.Count == 0)
        {
            return list;
        }

        CheckEndpoint(points, 0, isUpper: false, labels, list);
        if (points.Count > 1)
        {
            CheckEndpoint(points, points.Count - 1, isUpper: true, labels, list);
        }

        return list;
    }

    private static void CheckEndpoint(
        IReadOnlyList<LengthAnalysisPointResult> points,
        int index,
        bool isUpper,
        CurveLabels labels,
        List<CurveLongWavelengthEndpointStatusItem> notices)
    {
        LengthAnalysisPointResult pt = points[index];
        bool certified = K2StressSummaryHelper.IsPointCertified(pt) &&
                         pt.Modes.Any(m => K2StressSummaryHelper.IsModeSelectable(pt, m));
        if (certified)
        {
            return;
        }

        string statusLabel = pt.BucklingStatus is { } pbs
            ? labels.PointBucklingStatusName(pbs)
            : labels.StatusName(CurveSampleStatus.Missing);
        string endpointName = labels.Text(isUpper ? CurveKeys.LongWaveUpperEndpointName : CurveKeys.LongWaveLowerEndpointName);
        string message = labels.Format(
            CurveKeys.LongWaveEndpointUndeterminedFormat,
            endpointName,
            index,
            pt.LengthMm.ToString("G6", CultureInfo.InvariantCulture),
            statusLabel);
        string? diagSummary = pt.Diagnostics.Count > 0
            ? string.Join("; ", pt.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"))
            : null;

        notices.Add(new CurveLongWavelengthEndpointStatusItem(
            IsUpperEndpoint: isUpper,
            OriginalLengthIndex: index,
            DisplayLengthOrdinal: index + 1,
            LengthMm: pt.LengthMm,
            BucklingStatus: pt.BucklingStatus,
            StatusLabel: statusLabel,
            Message: message,
            DiagnosticSummary: diagSummary));
    }

    private static CurveLongWavelengthMinimumItem ProjectMinimum(
        SignatureSampledMinimum minimum,
        IReadOnlyList<LengthAnalysisPointResult> points,
        double? requestedLowerMm,
        double? requestedUpperMm,
        CurveDataset? dataset,
        CurveVerticalAxisKind verticalAxis,
        CurveSample? selectedSample,
        CurveLabels labels)
    {
        int idx = minimum.Mode.OriginalLengthIndex;
        int modeNum = minimum.Mode.OriginalModeNumber;
        bool inRange = idx >= 0 && idx < points.Count;
        LengthAnalysisPointResult? pt = inRange ? points[idx] : null;
        double lengthMm = pt?.LengthMm ?? 0.0;
        BucklingMode? mode = pt is not null && K2StressSummaryHelper.IsPointCertified(pt)
            ? pt.Modes.FirstOrDefault(m => m.ModeIndex == modeNum && K2StressSummaryHelper.IsModeSelectable(pt, m))
            : null;
        CurveSample? sample = dataset?.FindSample(idx, modeNum);
        bool sampleSelectable = mode is not null && sample is { IsValid: true };
        double? plottedY = sample?.GetPlottedY(verticalAxis);

        bool isBoundary = minimum.Location is SignatureMinimumLocation.LowerScanBoundary or SignatureMinimumLocation.UpperScanBoundary;
        if (isBoundary)
        {
            int expectedEndpointIndex = minimum.Location == SignatureMinimumLocation.LowerScanBoundary ? 0 : points.Count - 1;
            double? expectedEndpointMm = minimum.Location == SignatureMinimumLocation.LowerScanBoundary ? requestedLowerMm : requestedUpperMm;
            bool lengthMatchesRequested = expectedEndpointMm is not { } reqMm ||
                (pt is not null && Math.Abs(pt.LengthMm - reqMm) <= 1e-9 * Math.Max(1.0, Math.Abs(reqMm)));
            // Contract: boundary minimum MUST have Bracket == null, MUST correspond to the requested endpoint,
            // MUST be certified, and NEVER inherits interior valley convergence state.
            bool validBoundary = inRange &&
                                 idx == expectedEndpointIndex &&
                                 lengthMatchesRequested &&
                                 minimum.Bracket is null &&
                                 sampleSelectable;

            string statusLabel = validBoundary
                ? labels.Text(minimum.Location == SignatureMinimumLocation.LowerScanBoundary
                    ? CurveKeys.LongWaveBoundaryLowerStatus
                    : CurveKeys.LongWaveBoundaryUpperStatus)
                : labels.Text(CurveKeys.LongWaveBoundaryEndpointInvalid);

            string primaryLine = inRange
                ? string.Create(CultureInfo.InvariantCulture, $"#{idx + 1} (idx {idx}) · a = {lengthMm:G6} mm · M{modeNum}")
                : string.Create(CultureInfo.InvariantCulture, $"idx {idx} · M{modeNum}");
            string detailLine = validBoundary
                ? labels.Format(
                    CurveKeys.LongWaveBoundaryDetailFormat,
                    idx,
                    mode!.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture))
                : statusLabel;
            bool isSelected = validBoundary &&
                              selectedSample is not null &&
                              selectedSample.OriginalLengthIndex == idx &&
                              selectedSample.OriginalModeNumber == modeNum;

            return new CurveLongWavelengthMinimumItem(
                OriginalLengthIndex: idx,
                DisplayLengthOrdinal: idx + 1,
                OriginalModeNumber: modeNum,
                LengthMm: lengthMm,
                Location: minimum.Location,
                BracketLowerLengthIndex: null,
                BracketUpperLengthIndex: null,
                BracketLowerMm: null,
                BracketUpperMm: null,
                BracketState: null,
                LoadFactor: mode?.LoadFactorLambda,
                PlottedY: plottedY,
                StatusLabel: statusLabel,
                PrimaryLine: primaryLine,
                DetailLine: detailLine,
                IsBoundaryMinimum: true,
                IsValidContractRecord: validBoundary,
                IsSelectable: validBoundary,
                IsSelected: isSelected);
        }

        // Interior valley: must have Bracket with left < selected < right and certified valid positive roots on both sides.
        SignatureMinimumBracket? bracket = minimum.Bracket;
        bool bracketIndicesValid = bracket is not null &&
                                   bracket.LowerLengthIndex >= 0 &&
                                   bracket.LowerLengthIndex < idx &&
                                   idx < bracket.UpperLengthIndex &&
                                   bracket.UpperLengthIndex < points.Count;
        bool bracketSidesCertified = bracketIndicesValid &&
                                     HasCertifiedPositiveRoot(points[bracket!.LowerLengthIndex]) &&
                                     HasCertifiedPositiveRoot(points[bracket.UpperLengthIndex]);
        bool validInterior = inRange && sampleSelectable && bracketIndicesValid && bracketSidesCertified &&
                             Enum.IsDefined(bracket!.State);

        double? leftMm = bracketIndicesValid ? points[bracket!.LowerLengthIndex].LengthMm : null;
        double? rightMm = bracketIndicesValid ? points[bracket!.UpperLengthIndex].LengthMm : null;
        string interiorStatus = validInterior
            ? labels.RegionStateName(bracket!.State)
            : labels.Text(CurveKeys.LongWaveInteriorBracketInvalid);

        string interiorPrimary = inRange
            ? string.Create(CultureInfo.InvariantCulture, $"#{idx + 1} (idx {idx}) · a = {lengthMm:G6} mm · M{modeNum} · λ = {(mode is not null ? mode.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture) : "—")}")
            : string.Create(CultureInfo.InvariantCulture, $"idx {idx} · M{modeNum}");
        string interiorDetail = validInterior
            ? labels.Format(
                CurveKeys.LongWaveInteriorDetailFormat,
                leftMm!.Value.ToString("G6", CultureInfo.InvariantCulture),
                rightMm!.Value.ToString("G6", CultureInfo.InvariantCulture),
                bracket!.LowerLengthIndex,
                bracket.UpperLengthIndex,
                interiorStatus)
            : interiorStatus;

        bool interiorSelected = validInterior &&
                                selectedSample is not null &&
                                selectedSample.OriginalLengthIndex == idx &&
                                selectedSample.OriginalModeNumber == modeNum;

        return new CurveLongWavelengthMinimumItem(
            OriginalLengthIndex: idx,
            DisplayLengthOrdinal: idx + 1,
            OriginalModeNumber: modeNum,
            LengthMm: lengthMm,
            Location: SignatureMinimumLocation.Interior,
            BracketLowerLengthIndex: bracket?.LowerLengthIndex,
            BracketUpperLengthIndex: bracket?.UpperLengthIndex,
            BracketLowerMm: leftMm,
            BracketUpperMm: rightMm,
            BracketState: validInterior ? bracket!.State : null,
            LoadFactor: mode?.LoadFactorLambda,
            PlottedY: plottedY,
            StatusLabel: interiorStatus,
            PrimaryLine: interiorPrimary,
            DetailLine: interiorDetail,
            IsBoundaryMinimum: false,
            IsValidContractRecord: validInterior,
            IsSelectable: validInterior,
            IsSelected: interiorSelected);
    }

    private static List<CurveLongWavelengthBranchItem> BuildBranches(
        IReadOnlyList<SignatureBranchTrack> tracks,
        IReadOnlyList<LengthAnalysisPointResult> points,
        CurveDataset? dataset,
        CurveSample? selectedSample,
        CurveLabels labels)
    {
        var result = new List<CurveLongWavelengthBranchItem>(tracks.Count);
        var seenTrackIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (SignatureBranchTrack track in tracks)
        {
            string trackId = string.IsNullOrWhiteSpace(track.TrackId) ? "(unnamed)" : track.TrackId.Trim();
            bool duplicateTrackId = !seenTrackIds.Add(trackId);
            bool nonAscending = false;
            int previousLengthIdx = -1;
            int ambiguousCount = 0;
            int clusterCount = 0;

            var obsItems = new List<CurveLongWavelengthObservationItem>(track.Observations.Count);
            for (int k = 0; k < track.Observations.Count; k++)
            {
                SignatureBranchObservation obs = track.Observations[k];
                if (k > 0 && obs.OriginalLengthIndex <= previousLengthIdx)
                {
                    nonAscending = true;
                }

                previousLengthIdx = obs.OriginalLengthIndex;

                bool inRange = obs.OriginalLengthIndex >= 0 && obs.OriginalLengthIndex < points.Count;
                LengthAnalysisPointResult? pt = inRange ? points[obs.OriginalLengthIndex] : null;
                double lengthMm = pt?.LengthMm ?? 0.0;
                bool pointCertified = pt is not null && K2StressSummaryHelper.IsPointCertified(pt);
                bool isCluster = obs.OriginalModeNumbers.Count > 1;
                bool isAmbiguous = obs.Continuity == SignatureBranchContinuity.Ambiguous;
                if (isAmbiguous) ambiguousCount++;
                if (isCluster) clusterCount++;

                var targets = new List<CurveLongWavelengthModeTarget>(obs.OriginalModeNumbers.Count);
                bool containsSelected = false;
                foreach (int modeNum in obs.OriginalModeNumbers)
                {
                    BucklingMode? mode = pointCertified
                        ? pt!.Modes.FirstOrDefault(m => m.ModeIndex == modeNum && K2StressSummaryHelper.IsModeSelectable(pt, m))
                        : null;
                    CurveSample? sample = dataset?.FindSample(obs.OriginalLengthIndex, modeNum);
                    bool selectable = mode is not null && sample is { IsValid: true };
                    bool isSelected = selectable &&
                                      selectedSample is not null &&
                                      selectedSample.OriginalLengthIndex == obs.OriginalLengthIndex &&
                                      selectedSample.OriginalModeNumber == modeNum;
                    if (isSelected) containsSelected = true;

                    string modeLabel = mode is not null
                        ? string.Create(CultureInfo.InvariantCulture, $"M{modeNum} (λ={mode.LoadFactorLambda:G5})")
                        : string.Create(CultureInfo.InvariantCulture, $"M{modeNum}");
                    targets.Add(new CurveLongWavelengthModeTarget(
                        OriginalLengthIndex: obs.OriginalLengthIndex,
                        OriginalModeNumber: modeNum,
                        Label: modeLabel,
                        LoadFactor: mode?.LoadFactorLambda,
                        ClusterId: mode is { ClusterId: > 0 } g ? g.ClusterId.ToString(CultureInfo.InvariantCulture) : null,
                        IsSelectable: selectable,
                        IsSelected: isSelected));
                }

                string continuityLabel = labels.BranchContinuityName(obs.Continuity);
                string modesJoined = obs.OriginalModeNumbers.Count > 0
                    ? string.Join(", ", obs.OriginalModeNumbers.Select(m => $"M{m}"))
                    : "—";
                string primaryLine = inRange
                    ? string.Create(CultureInfo.InvariantCulture, $"#{obs.OriginalLengthIndex + 1} (idx {obs.OriginalLengthIndex}) · a = {lengthMm:G6} mm · [{modesJoined}] · {continuityLabel}")
                    : string.Create(CultureInfo.InvariantCulture, $"idx {obs.OriginalLengthIndex} · [{modesJoined}] · {continuityLabel}");
                string metricLine = FormatAdjacentMetric(k == 0, obs.AdjacentMac, obs.AdjacentMaxSubspaceAngleRadians, labels);
                string rootKindTag = isCluster
                    ? labels.Format(CurveKeys.LongWaveClusterTagFormat, obs.OriginalModeNumbers.Count)
                    : labels.Text(CurveKeys.LongWaveSimpleRootTag);

                obsItems.Add(new CurveLongWavelengthObservationItem(
                    TrackId: trackId,
                    OriginalLengthIndex: obs.OriginalLengthIndex,
                    DisplayLengthOrdinal: obs.OriginalLengthIndex + 1,
                    LengthMm: lengthMm,
                    Continuity: obs.Continuity,
                    ContinuityLabel: continuityLabel,
                    IsAmbiguous: isAmbiguous,
                    IsCluster: isCluster,
                    AdjacentMac: obs.AdjacentMac,
                    AdjacentMaxSubspaceAngleRadians: obs.AdjacentMaxSubspaceAngleRadians,
                    PrimaryLine: primaryLine,
                    MetricLine: metricLine,
                    RootKindTag: rootKindTag,
                    ModeTargets: Array.AsReadOnly(targets.ToArray()),
                    ContainsSelectedMode: containsSelected));
            }

            string behaviorLabel = labels.BranchBehaviorName(track.Behavior);
            string evidenceRef = track.EvidenceReference?.Trim() ?? string.Empty;
            string evidenceLine = string.IsNullOrWhiteSpace(evidenceRef)
                ? labels.Text(CurveKeys.LongWaveEvidenceRefMissing)
                : labels.Format(CurveKeys.LongWaveEvidenceRefFormat, evidenceRef);

            string lengthSpan = obsItems.Count > 0 && obsItems.Any(o => o.LengthMm > 0.0)
                ? string.Create(CultureInfo.InvariantCulture, $"a = {obsItems.Where(o => o.LengthMm > 0.0).Min(o => o.LengthMm):G6}–{obsItems.Where(o => o.LengthMm > 0.0).Max(o => o.LengthMm):G6} mm")
                : "a = —";
            string summaryLine = labels.Format(
                CurveKeys.LongWaveTrackSummaryFormat,
                obsItems.Count,
                lengthSpan,
                ambiguousCount,
                clusterCount);

            bool hasWarning = duplicateTrackId || nonAscending;
            result.Add(new CurveLongWavelengthBranchItem(
                TrackId: trackId,
                Behavior: track.Behavior,
                BehaviorLabel: behaviorLabel,
                IsUndetermined: track.Behavior == LongWavelengthBranchBehavior.Undetermined,
                EvidenceReference: evidenceRef,
                EvidenceLine: evidenceLine,
                SummaryLine: summaryLine,
                HasContractWarning: hasWarning,
                ContractWarningText: hasWarning ? labels.Text(CurveKeys.LongWaveTrackOrderWarning) : null,
                AmbiguousCount: ambiguousCount,
                ClusterCount: clusterCount,
                Observations: Array.AsReadOnly(obsItems.ToArray())));
        }

        return result;
    }

    private static string FormatAdjacentMetric(
        bool isFirstObservation,
        double? adjacentMac,
        double? adjacentMaxSubspaceAngleRadians,
        CurveLabels labels)
    {
        var parts = new List<string>(2);
        if (adjacentMac is { } mac && double.IsFinite(mac))
        {
            parts.Add(labels.Format(CurveKeys.LongWaveMetricMacFormat, mac.ToString("F6", CultureInfo.InvariantCulture)));
        }

        if (adjacentMaxSubspaceAngleRadians is { } angle && double.IsFinite(angle))
        {
            parts.Add(labels.Format(CurveKeys.LongWaveMetricSubspaceFormat, angle.ToString("E2", CultureInfo.InvariantCulture)));
        }

        if (parts.Count > 0)
        {
            return string.Join(" · ", parts);
        }

        return labels.Text(isFirstObservation ? CurveKeys.LongWaveMetricInitial : CurveKeys.LongWaveMetricUnavailable);
    }

    private static bool HasCertifiedPositiveRoot(LengthAnalysisPointResult pt) =>
        K2StressSummaryHelper.IsPointCertified(pt) &&
        pt.Modes.Any(m => K2StressSummaryHelper.IsModeSelectable(pt, m));
}
