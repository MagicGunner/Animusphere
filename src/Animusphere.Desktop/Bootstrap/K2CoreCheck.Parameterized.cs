using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static partial class K2CoreCheck
{
    private static int CheckParameterized(string output)
    {
        using var services = DesktopCompositionRoot.BuildServiceProvider();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        editor.SwitchToOpenPresetCommand.Execute(null);
        editor.Section.SelectedPreset = PresetSectionKind.LippedChannel;
        editor.Section.CornerRadiusText = "0";
        editor.AnalysisMode.SelectedAnalysisType = AnalysisType.SignatureCurve;
        editor.Loading.ForceUnit = ForceDisplayUnit.Newton;
        editor.Loading.MomentXText = editor.Loading.MomentZText = "0";

        bool passed = true;
        foreach (var (name, h, b, d, t, lengths) in new[] {
            ("small", 100, 60, 12, 0.8, new[] {40, 375, 4800}),
            ("large", 180, 95, 25, 2.0, new[] {75, 950, 6000}) })
        {
            editor.Section.PrimaryHeightOrSideText = Format(h);
            editor.Section.SecondaryWidthText = Format(b);
            editor.Section.LipLengthText = Format(d);
            editor.Section.ThicknessText = Format(t);
            double area = t * (h - t + 2 * (b - t) + 2 * (d - t / 2));
            editor.Loading.AxialForceText = Format(area);
            editor.AnalysisMode.HalfWavelengthsText = string.Join(", ", lengths);
            foreach (int n in new[] {3, 4, 6})
            {
                editor.Section.StraightSubdivisionsText = Format(n);
                editor.CaseId = $"K2-R2-{name}-n{n}";
                var input = Freeze(editor);
                var response = Measure($"{name}-n{n}", input);
                for (int i = 0; i < lengths.Length; i++)
                    Record(output, $"{name}-n{n}", input, lengths[i], Assemble(input, lengths[i]),
                        response.Result?.Points[i], response.Diagnostics);
            }
        }

        editor.CaseId = "K2-R2-maximum";
        editor.AnalysisMode.LogSweepMinText = "40";
        editor.AnalysisMode.LogSweepMaxText = "6000";
        editor.AnalysisMode.LogSweepPointCountText = "16";
        editor.AnalysisMode.GenerateLogHalfWavelengths();
        var maximum = Freeze(editor);
        var scan = maximum.SignatureSweep!.HalfWavelengthsMm;
        Require(maximum.Mesh.Nodes.Count == 31 && maximum.Mesh.Strips.Count == 30 &&
            scan.Count == 16 && scan[0] == 40 && scan[^1] == 6000, "Maximum mesh and scan endpoints");
        using var cancel = new CancellationTokenSource();
        var cancelled = service.RunSingleAnalysisAsync(maximum, new CallbackProgress(p =>
        {
            if (p.FractionComplete > 0 && p.Stage == AnalysisStage.Assembly) cancel.Cancel();
        }), cancel.Token).GetAwaiter().GetResult();
        Write("cancel", new { status = cancelled.ExecutionStatus.ToString(), hasResult = cancelled.Result != null, cancelled.Diagnostics });
        passed &= cancelled.ExecutionStatus == ExecutionStatus.Cancelled && cancelled.Result is null;
        Measure("maximum", maximum);

        editor.Loading.AxialForceText = "310";
        var staleForce = service.EvaluateAdmission(Freeze(editor));
        Write("stale-force", new { staleForce.Code, staleForce.Reason });
        passed &= staleForce.Code == "K2.NotSupported";
        return passed ? 0 : 1;

        AnalysisExecutionResponse Measure(string name, AnalysisInput input)
        {
            var timer = Stopwatch.StartNew();
            var progress = new List<AnalysisProgressReport>();
            var response = service.RunSingleAnalysisAsync(input, new CallbackProgress(progress.Add)).GetAwaiter().GetResult();
            timer.Stop();
            var points = response.Result?.Points;
            bool complete = response.IsSuccess && points != null &&
                points.Select(p => p.LengthMm).SequenceEqual(input.SignatureSweep!.HalfWavelengthsMm) &&
                points.All(p => p.RequestedModeCount == 10 && p.Modes.Count >= 10 && p.MissingRootCount == 0);
            Write(name + "-run", new { input.CaseId, input.InputHash, input.Mesh.ContentHash, manifest=response.Result?.Manifest, lengths=input.SignatureSweep!.HalfWavelengthsMm,
                elapsedMs=timer.Elapsed.TotalMilliseconds, dofs=4*input.Mesh.Nodes.Count, status=response.ExecutionStatus.ToString(),
                response.Diagnostics, progress, complete, points=points?.Select(p => new {p.LengthMm, p.RequestedModeCount,
                    published=p.Modes.Count, lambda1=p.Modes[0].LoadFactorLambda, residual=p.Modes.Max(m => m.NormalizedResidual)}) });
            passed &= complete;
            return response;
        }

        void Write(string name, object data) =>
            File.WriteAllText(Path.Combine(output, name + ".json"), JsonSerializer.Serialize(data));
        static string Format(double x) => x.ToString("R", CultureInfo.InvariantCulture);
    }
}
