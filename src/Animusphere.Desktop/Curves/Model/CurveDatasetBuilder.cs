using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves.Model;

/// <summary>
/// Builds a plot dataset from the read-only workspace result descriptor. It only reads what the result states:
/// no interpolation, no mode classification and no lookup by lambda. Every sample keeps its original indices.
/// Non-certified K2-R3 point states (InitialCritical, InitialUnstable, InitialIndeterminate, NoPositiveRoot,
/// Uncertified) are left blank on the curve and never filled with zero, negative-root magnitudes, or fallback curves.
/// </summary>
public static class CurveDatasetBuilder
{
    public static CurveBuildResult Build(
        WorkspaceResultDescriptor? descriptor,
        ResultStalenessState workspaceStaleness,
        bool syntheticDevelopmentEnabled)
    {
        if (descriptor is null)
        {
            return new CurveBuildResult(CurveAvailability.NoResult, null, null);
        }

        if (descriptor.Provenance.SourceKind == ResultSourceKind.Synthetic && !syntheticDevelopmentEnabled)
        {
            return new CurveBuildResult(
                CurveAvailability.SyntheticBlocked,
                null,
                "Synthetic results are displayed only in explicit development mode.");
        }

        if (descriptor.StalenessState != ResultStalenessState.Current || workspaceStaleness != ResultStalenessState.Current)
        {
            return new CurveBuildResult(
                CurveAvailability.Stale,
                null,
                "Inputs changed after this result was produced; the stale result is not plotted.");
        }

        AnalysisResult? result = descriptor.AnalysisResult;
        if (result is null || result.Points.Count == 0)
        {
            return new CurveBuildResult(
                CurveAvailability.NoAnalysisPoints,
                null,
                "The attached result carries no per-length analysis points.");
        }

        LengthParameterKind lengthKind = result.Points[0].LengthKind;
        if (result.Points.Any(p => p.LengthKind != lengthKind))
        {
            return new CurveBuildResult(
                CurveAvailability.MixedLengthKinds,
                null,
                "The result mixes half-wavelength and physical member length points; they are never plotted on one axis.");
        }

        bool notConverged = result.ConvergenceStatus is ConvergenceStatus.NotConverged or ConvergenceStatus.BudgetExhausted;
        bool executionFailed = result.ExecutionStatus == ExecutionStatus.Failed;
        K2ResultLoadContext loadContext = K2StressSummaryHelper.AnalyzeResultLoadContext(result);

        int modeCount = 0;
        foreach (LengthAnalysisPointResult point in result.Points)
        {
            modeCount = Math.Max(modeCount, point.RequestedModeCount);
            foreach (BucklingMode mode in point.Modes)
            {
                modeCount = Math.Max(modeCount, mode.ModeIndex);
            }
        }

        if (modeCount == 0)
        {
            modeCount = 1;
        }

        var samplesByMode = new Dictionary<int, List<CurveSample>>();
        for (int m = 1; m <= modeCount; m++)
        {
            samplesByMode[m] = [];
        }

        int skippedPoints = 0;

        for (int i = 0; i < result.Points.Count; i++)
        {
            LengthAnalysisPointResult point = result.Points[i];
            if (!double.IsFinite(point.LengthMm) || point.LengthMm <= 0)
            {
                skippedPoints++;
                continue;
            }

            bool pointHasError = point.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
            for (int m = 1; m <= modeCount; m++)
            {
                BucklingMode? mode = point.Modes.FirstOrDefault(x => x.ModeIndex == m);
                CurveSample sample = CreateSample(i, m, point, mode, executionFailed, pointHasError, notConverged, result);

                samplesByMode[m].Add(sample);
            }
        }

        var series = samplesByMode
            .Where(kv => kv.Value.Count > 0)
            .Select(kv => new CurveSeries(kv.Key, kv.Value))
            .ToArray();

        CurveVerticalAxisKind defaultAxis = CurveVerticalAxisKind.LoadFactor;
        if (descriptor.Provenance.SourceKind == ResultSourceKind.Autonomous)
        {
            if (loadContext.HasBendingMoment && series.Any(s => s.Samples.Any(p => p.CriticalMomentMagnitudeKnm is not null)))
                defaultAxis = CurveVerticalAxisKind.CriticalMomentMagnitudeKnm;
            else if (loadContext.IsPureCompression && series.Any(s => s.Samples.Any(p => p.CriticalCompressiveStressMpa is not null)))
                defaultAxis = CurveVerticalAxisKind.CriticalCompressiveStressMpa;
        }

        var identity = new CurveDatasetIdentity(
            descriptor.Provenance.SourceKind,
            descriptor.ResultId,
            descriptor.Provenance.DatasetId,
            descriptor.Provenance.ModelId,
            descriptor.Provenance.ResultDigestSha256,
            lengthKind);

        var dataset = new CurveDataset(
            identity,
            descriptor.BoundProjectVersion,
            descriptor.Provenance,
            descriptor.ClassificationNotice,
            series,
            defaultVerticalAxis: defaultAxis,
            isFixedAxialPath: loadContext.IsFixedAxialPath,
            fixedAxialForceN: loadContext.FixedAxialForceN,
            scan: result.SignatureScan);

        if (series.Length == 0 || dataset.ValidBounds(defaultAxis) is null)
        {
            string? detail = skippedPoints > 0
                ? $"{skippedPoints} point(s) skipped for an invalid length."
                : BuildNoPlottableDetail(result);
            return new CurveBuildResult(
                CurveAvailability.NoPlottableSamples,
                dataset,
                detail);
        }

        return new CurveBuildResult(
            CurveAvailability.Ready,
            dataset,
            skippedPoints > 0 ? $"{skippedPoints} point(s) skipped for an invalid length." : null);
    }

    private static CurveSample CreateSample(
        int lengthIndex,
        int modeNumber,
        LengthAnalysisPointResult point,
        BucklingMode? mode,
        bool executionFailed,
        bool pointHasError,
        bool notConverged,
        AnalysisResult result)
    {
        FsmBucklingPointStatus? pointStatus = point.BucklingStatus;
        string? pointDiagText = point.Diagnostics.Count > 0
            ? string.Join("; ", point.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"))
            : null;

        // K2-R3 explicit non-certified point statuses never produce selectable or plotted samples.
        if (pointStatus is { } status && status != FsmBucklingPointStatus.CertifiedModes)
        {
            CurveSampleStatus mapped = status == FsmBucklingPointStatus.NoPositiveRoot
                ? CurveSampleStatus.Missing
                : CurveSampleStatus.Failed;
            string note = string.IsNullOrWhiteSpace(pointDiagText)
                ? $"point status: {status}"
                : $"{status}: {pointDiagText}";
            return new CurveSample(
                lengthIndex,
                modeNumber,
                point.LengthMm,
                loadFactor: null,
                status: mapped,
                clusterOrBasisId: null,
                note: note,
                pointBucklingStatus: status);
        }

        if (mode is null)
        {
            return new CurveSample(
                lengthIndex,
                modeNumber,
                point.LengthMm,
                null,
                CurveSampleStatus.Missing,
                null,
                string.IsNullOrWhiteSpace(pointDiagText)
                    ? $"missing root: requested {point.RequestedModeCount}, valid positive {point.ValidPositiveRootCount}, missing {point.MissingRootCount}"
                    : pointDiagText,
                pointBucklingStatus: pointStatus);
        }

        // ADR-0008: cluster/basis identity is explicitly null when unknown (e.g. frozen datasets with ClusterId == 0).
        string? cluster = mode.ClusterId > 0 ? mode.ClusterId.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        double lambda = mode.LoadFactorLambda;
        bool lambdaUsable = double.IsFinite(lambda) && lambda > 0;
        double momentMagKnm = K2StressSummaryHelper.ComputeCriticalMomentMagnitudeKnm(mode);
        double? momentMagOpt = double.IsFinite(momentMagKnm) && momentMagKnm > 0.0 ? momentMagKnm : null;

        if (!lambdaUsable)
        {
            return new CurveSample(
                lengthIndex,
                modeNumber,
                point.LengthMm,
                null,
                CurveSampleStatus.Failed,
                cluster,
                "load factor not finite and positive",
                pointBucklingStatus: pointStatus);
        }

        if (executionFailed || pointHasError)
        {
            return new CurveSample(
                lengthIndex,
                modeNumber,
                point.LengthMm,
                lambda,
                CurveSampleStatus.Failed,
                cluster,
                executionFailed ? "result execution status Failed" : (pointDiagText ?? "point carries an Error diagnostic"),
                pointBucklingStatus: pointStatus,
                criticalAxialForceN: mode.CriticalAxialForceN,
                criticalMomentXMxNmm: mode.CriticalMomentXMxNmm,
                criticalMomentZMzNmm: mode.CriticalMomentZMzNmm,
                criticalMomentMagnitudeKnm: momentMagOpt);
        }

        if (notConverged)
        {
            return new CurveSample(
                lengthIndex,
                modeNumber,
                point.LengthMm,
                lambda,
                CurveSampleStatus.NotConverged,
                cluster,
                "result convergence not reached",
                pointBucklingStatus: pointStatus,
                criticalAxialForceN: mode.CriticalAxialForceN,
                criticalMomentXMxNmm: mode.CriticalMomentXMxNmm,
                criticalMomentZMzNmm: mode.CriticalMomentZMzNmm,
                criticalMomentMagnitudeKnm: momentMagOpt);
        }

        return new CurveSample(
            lengthIndex,
            modeNumber,
            point.LengthMm,
            lambda,
            CurveSampleStatus.Valid,
            cluster,
            null,
            pointBucklingStatus: pointStatus,
            criticalAxialForceN: mode.CriticalAxialForceN,
            criticalMomentXMxNmm: mode.CriticalMomentXMxNmm,
            criticalMomentZMzNmm: mode.CriticalMomentZMzNmm,
            criticalMomentMagnitudeKnm: momentMagOpt,
            criticalCompressiveStressMpa: K2StressSummaryHelper.ComputeCriticalTotalStress(
                result.FixedStress, result.ReferenceStress, lambda)?.MaxStressMpa);
    }

    private static string? BuildNoPlottableDetail(AnalysisResult result)
    {
        var counts = result.Points
            .Where(p => p.BucklingStatus is not null)
            .GroupBy(p => p.BucklingStatus!.Value)
            .Select(g => $"{g.Key} ({g.Count()})")
            .ToArray();
        return counts.Length > 0
            ? $"Per-point outcomes: {string.Join(", ", counts)}."
            : null;
    }
}
