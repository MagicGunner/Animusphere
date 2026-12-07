using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves.Model;

/// <summary>
/// Builds a plot dataset from the read-only workspace result descriptor. It only reads what the result states:
/// no interpolation, no mode classification and no lookup by lambda. Every sample keeps its original indices.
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

        int modeCount = 0;
        foreach (LengthAnalysisPointResult point in result.Points)
        {
            modeCount = Math.Max(modeCount, point.RequestedModeCount);
            foreach (BucklingMode mode in point.Modes)
            {
                modeCount = Math.Max(modeCount, mode.ModeIndex);
            }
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
                samplesByMode[m].Add(CreateSample(i, m, point, mode, executionFailed, pointHasError, notConverged));
            }
        }

        var series = samplesByMode
            .Where(kv => kv.Value.Count > 0)
            .Select(kv => new CurveSeries(kv.Key, kv.Value))
            .ToArray();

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
            series);

        if (series.Length == 0 || dataset.ValidBounds() is null)
        {
            return new CurveBuildResult(
                CurveAvailability.NoPlottableSamples,
                dataset,
                skippedPoints > 0 ? $"{skippedPoints} point(s) skipped for an invalid length." : null);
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
        bool notConverged)
    {
        if (mode is null)
        {
            return new CurveSample(
                lengthIndex,
                modeNumber,
                point.LengthMm,
                null,
                CurveSampleStatus.Missing,
                null,
                $"missing root: requested {point.RequestedModeCount}, valid positive {point.ValidPositiveRootCount}, missing {point.MissingRootCount}");
        }

        // ADR-0008: cluster/basis identity is explicitly null when unknown (e.g. frozen datasets with ClusterId == 0).
        string? cluster = mode.ClusterId > 0 ? mode.ClusterId.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        double lambda = mode.LoadFactorLambda;
        bool lambdaUsable = double.IsFinite(lambda) && lambda > 0;
        if (!lambdaUsable)
        {
            return new CurveSample(lengthIndex, modeNumber, point.LengthMm, null, CurveSampleStatus.Failed, cluster, "load factor not finite and positive");
        }

        if (executionFailed || pointHasError)
        {
            return new CurveSample(
                lengthIndex, modeNumber, point.LengthMm, lambda, CurveSampleStatus.Failed, cluster,
                executionFailed ? "result execution status Failed" : "point carries an Error diagnostic");
        }

        if (notConverged)
        {
            return new CurveSample(lengthIndex, modeNumber, point.LengthMm, lambda, CurveSampleStatus.NotConverged, cluster, "result convergence not reached");
        }

        return new CurveSample(lengthIndex, modeNumber, point.LengthMm, lambda, CurveSampleStatus.Valid, cluster, null);
    }
}
