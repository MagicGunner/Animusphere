using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Curves.Plot;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2R3AdaptiveCheck
{
    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            Verify(output);
            return 0;
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), e.ToString());
            return 2;
        }
    }

    private static void Verify(string output)
    {
        var collection = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(collection);
        collection.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
        using var services = collection.BuildServiceProvider();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var curves = services.GetRequiredService<CurveWorkspaceViewModel>();
        var solver = (InternalFsmAnalysisService)services.GetRequiredService<IInternalFsmAnalysisService>();
        K2R3SignatureCheck.ConfigurePreset(editor);
        SetSweep(editor, 48);
        var input = Freeze(editor);
        var original = input.SignatureSweep!.HalfWavelengthsMm;
        Require(original.Count == 48 && original[0] == 40 && original[^1] == 10000, "Full logarithmic input");
        for (int i = 1; i < original.Count - 1; i++)
            Require(Math.Abs(Math.Log(original[i + 1] / original[i]) - Math.Log(original[i] / original[i - 1])) < 1e-9, "Log spacing");

        var token = workspace.BeginAsyncOperation("Adaptive qualification");
        var timer = Stopwatch.StartNew();
        var measured = solver.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
        long elapsedMs = timer.ElapsedMilliseconds;
        var published = workspace.TryPublishInternalResult(token, input, measured);
        Require(published.IsSuccess && measured.Result?.SignatureScan is not null,
            "Publish complete adaptive run: " + string.Join(" | ", measured.Diagnostics));
        var result = measured.Result!;
        var scan = result.SignatureScan!;
        var regions = scan.Regions.Where(r => r.IsMinimum).ToArray();
        Require(SignatureScanPlanner.Matches(result, original) && scan.Passes.Count > 1 &&
            result.Points.Count > original.Count && result.Points.Count <= SignatureScanPlanner.MaximumPoints &&
            regions.Any(r => r.SampleMm is > 45 and < 70) && regions.Any(r => r.SampleMm is > 500 and < 650),
            "Preserve initial points and refine both reference valleys");
        Require(curves.LogX && !curves.LogY && curves.View.XScale == AxisScale.Log &&
            Math.Abs(Math.Pow(10, curves.View.TXMin) - 40) < 1e-10 && Math.Abs(Math.Pow(10, curves.View.TXMax) - 10000) < 1e-8 &&
            curves.ActiveVerticalAxis == CurveVerticalAxisKind.CriticalMomentMagnitudeKnm, "Full logarithmic view and units");
        int valleyIndex = result.Points.ToList().FindIndex(p => p.LengthMm == regions.First().SampleMm);
        Require(curves.TrySelectByOriginalIndices(valleyIndex, 1), "Select an actual valley");
        var beforeKey = workspace.ActiveSelection;
        curves.ZoomValley();
        Require(curves.IsLocalView && curves.View.TXMax - curves.View.TXMin < 0.2, "Local view fits the measured bracket");
        curves.PlotCriticalStressAxis = true;
        curves.LogX = false;
        curves.PlotLoadFactorAxis = true;
        Require(curves.HasSelection && workspace.ActiveSelection == beforeKey && workspace.ActiveResult?.AnalysisResult == result,
            "Axis switching keeps result and selection");
        string csv = curves.BuildCsv() ?? throw new InvalidDataException("CSV missing");
        File.WriteAllText(Path.Combine(output, "adaptive.csv"), csv);
        curves.ResetView();
        Require(!curves.IsLocalView && curves.LogX && !curves.LogY, "Restore full log view");

        string project = Path.Combine(output, "adaptive.animusphere");
        var save = workspace.SaveProjectAsync(project, overwriteExisting: false).GetAwaiter().GetResult();
        Require(save.IsSuccess, "Persist results: " + string.Join(" | ", save.Diagnostics));
        Require(workspace.CloseProjectAsync().GetAwaiter().GetResult().IsSuccess &&
            workspace.OpenProjectAsync(project).GetAwaiter().GetResult().IsSuccess &&
            workspace.ActiveResult is { IsRestoredFromProject: true } reopened &&
            reopened.ResultId == result.Manifest.EvidenceId && reopened.AnalysisResult?.SignatureScan is not null &&
            reopened.AnalysisResult.Points.Select(p => p.LengthMm).SequenceEqual(result.Points.Select(p => p.LengthMm)) &&
            Freeze(editor).SignatureSweep!.HalfWavelengthsMm.SequenceEqual(original) &&
            workspace.ActiveSelection?.OriginalLengthIndex == valleyIndex && curves.LogX && !curves.IsLocalView,
            "Restore full and refined points, source identity, selection and initial settings");
        SaveResult("adaptive", result);

        var manualToken = workspace.BeginAsyncOperation("Local refinement");
        var manual = solver.RefineAsync(input, result, regions.First().SampleMm, null, default).GetAwaiter().GetResult();
        Require(manual.IsSuccess && manual.Result is { } next &&
            next.Points.Count >= result.Points.Count &&
            result.Points.All(p => next.Points.Any(q => q.LengthMm == p.LengthMm)) &&
            workspace.TryPublishInternalResult(manualToken, input, manual).IsSuccess, "Manual refinement keeps existing points");
        SaveResult("manual-refine", manual.Result!);

        using var cancel = new CancellationTokenSource();
        var cancelled = solver.RunSingleAnalysisAsync(input, new CallbackProgress(p =>
        {
            if (p.Stage == AnalysisStage.Assembly && p.FractionComplete > 0)
                cancel.Cancel();
        }), cancel.Token).GetAwaiter().GetResult();
        Require(cancelled.ExecutionStatus == ExecutionStatus.Cancelled && cancelled.Result is null &&
            cancelled.Diagnostics.Any(d => d.Code == "K2.Cancelled" && d.Reason.Contains("Completed points=1.")),
            "Cancel active adaptive scan after the first point without publishing a partial result");
        var timeout = solver.Run(input, null, default, desktopDeadline: TimeSpan.FromMilliseconds(1));
        Require(!timeout.IsSuccess && timeout.Result is null && timeout.Diagnostics.Any(d => d.Code == "K2.BatchTimeout"),
            "Desktop adaptive deadline and zero publication");
        SetSweep(editor, 61);
        Require(!solver.EvaluateAdmission(Freeze(editor)).IsAllowed, "Reject over-budget initial points");
        Require(!workspace.HasCurrentUsableResult, "Changed scan invalidates current result");
        File.WriteAllText(Path.Combine(output, "checks.json"), JsonSerializer.Serialize(new
        {
            elapsedMs, count = result.Points.Count, passes = scan.Passes.Count, manualCount = manual.Result!.Points.Count,
            cancelled.ExecutionStatus, timeout = timeout.Diagnostics, budgetRefusal = true
        }));

        void SaveResult(string name, AnalysisResult analysis)
        {
            File.WriteAllText(Path.Combine(output, name + ".json"), JsonSerializer.Serialize(new
            {
                analysis.Manifest, analysis.SignatureScan,
                points = analysis.Points.Select(p =>
                {
                    var m = p.Modes.MinBy(mode => mode.LoadFactorLambda);
                    return new
                    {
                        a = p.LengthMm, status = p.BucklingStatus?.ToString(), lambda = m?.LoadFactorLambda,
                        mx = m?.CriticalMomentXMxNmm, residual = m?.NormalizedResidual, mode = m?.RawEigenvector.ToArray()
                    };
                })
            }));
        }
    }

    internal static void SetSweep(DesktopEditorViewModel editor, int count)
    {
        editor.AnalysisMode.LogSweepMinText = "40";
        editor.AnalysisMode.LogSweepMaxText = "10000";
        editor.AnalysisMode.LogSweepPointCountText = count.ToString(CultureInfo.InvariantCulture);
        editor.AnalysisMode.GenerateLogHalfWavelengths();
    }

    private static AnalysisInput Freeze(DesktopEditorViewModel editor) =>
        editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput ?? throw new InvalidDataException("Failed to freeze editor");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }

    private sealed class CallbackProgress(Action<AnalysisProgressReport> callback) : IProgress<AnalysisProgressReport>
    {
        public void Report(AnalysisProgressReport value) => callback(value);
    }
}
