using Animusphere.Desktop.Editor;
using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Bootstrap;

internal static partial class ProductCheck
{
    // Run the same desktop command as the toolbar. Each run uses a new
    // output folder, never saving back to the supplied source project.
    private static async Task VerifyBending(ShellViewModel shell, string file, string directory,
        string suite, Func<string,Task> shot)
    {
        if (suite == "saved")
            Require(!Directory.EnumerateFileSystemEntries(directory).Any(), "Use a new evidence directory");
        var workspace = shell.Workspace;
        var editor = shell.Editor;
        var run = editor.InternalAnalysis;
        var load = editor.Loading;
        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        var opened = await workspace.OpenProjectAsync(file);
        Require(opened.IsSuccess, string.Join(" ", opened.Diagnostics));
        var draft = editor.ValidateAndFreeze().FrozenSnapshot!.AnalysisInput;
        bool savedScan = suite == "saved";
        bool channel = suite is "channel" or "channel-loads";
        int order = savedScan ? 4 * draft.Mesh.Nodes.Count : channel ? 148 : suite == "limit" ? 240 : 192;
        if (savedScan)
        {
            Require(draft.SignatureSweep is not null, "Expected a signature scan");
            File.WriteAllText(Path.Combine(directory,"input.txt"),
                $"order={order} input={draft.InputHash} fixed={draft.FixedAxialForceN} {draft.Loading.CentroidalLoading} {run.AdmissionSummaryText}");
            run.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(run.ProgressSummaryText))
                    File.AppendAllText(Path.Combine(directory,"steps.txt"), $"{DateTime.Now:HH:mm:ss.fff} {run.ProgressSummaryText}\n");
            };
        }
        else Require(draft.Mesh.Nodes.Count == (channel ? 37 : 48) && draft.SignatureSweep?.HalfWavelengthsMm.Count == 48 &&
            draft.FixedAxialForceN is null && draft.Loading.CentroidalLoading is
            { AxialForceN: 0, MomentXMxNmm: > 0, MomentZMzNmm: 0 }, $"Expected +Mx scan, got {draft.Mesh.Nodes.Count} nodes, {draft.SignatureSweep?.HalfWavelengthsMm.Count} lengths, {draft.Loading.CentroidalLoading}");
        var tests = suite switch
        {
            "saved" or "original" or "channel" => new[] { "pure" },
            "main" or "limit" or "channel-loads" => ["pure", "prop", "fixed"],
            "directions" => ["pureMinus", "pureZ", "pureZMinus", "fixedMinus", "fixedZ", "fixedZMinus",
                            "propMinus", "propZ", "propZMinus"],
            _ => throw new ArgumentException("Unknown bending suite")
        };
        if (suite == "limit") editor.Section.StraightSubdivisionsText = "7";
        if (suite == "directions") editor.AnalysisMode.HalfWavelengthsText = "40, 303.219, 1000, 10000";

        foreach (string name in tests)
        {
            if (name != "pure")
            {
                load.SelectedLoadCase = name.StartsWith("pure", StringComparison.Ordinal)
                    ? FsmLoadCase.PureBending : FsmLoadCase.CompressionBending;
                load.SelectedLoadingPath = name.StartsWith("fixed", StringComparison.Ordinal)
                    ? FsmLoadingPath.FixedAxialForce : FsmLoadingPath.Proportional;
                load.SelectedBendingAxis = name.Contains('Z') ? CoordinateAxis.SectionVerticalZ : CoordinateAxis.SectionHorizontalX;
                load.BendingDirection = name.EndsWith("Minus", StringComparison.Ordinal) ? -1 : 1;
                load.ForceUnit = ForceDisplayUnit.Kilonewton;
                load.MomentUnit = MomentDisplayUnit.KilonewtonMeter;
                load.K2AxialForceText = "10";
                load.K2ReferenceMomentMagnitudeText = "1";
            }
            var input = editor.ValidateAndFreeze().FrozenSnapshot!.AnalysisInput;
            var refLoad = input.Loading.CentroidalLoading!;
            Require(input.Mesh.Nodes.Count * 4 == order &&
                run.CanRunInternalAnalysis, name + " " + run.AdmissionSummaryText);
            var watch = Stopwatch.StartNew();
            var status = await run.RunInternalAnalysisAsync();
            watch.Stop();
            File.AppendAllText(Path.Combine(directory,"times.txt"), $"{name} {status} {watch.Elapsed.TotalSeconds:F3} s {run.ProgressSummaryText}\n");
            Require(status == ExecutionStatus.Completed && workspace.HasCurrentUsableResult, name + " " + run.ProgressSummaryText);
            var scan = workspace.ActiveResult!.AnalysisResult!;
            if (savedScan)
                File.WriteAllLines(Path.Combine(directory,"points.txt"), scan.Points.Select(p =>
                    $"{p.LengthMm:R} {p.BucklingStatus} {p.Modes.Count} " +
                    string.Join(" | ", p.Diagnostics.Where(t => t.Severity != DiagnosticSeverity.Info).Select(t => t.Reason))));
            Require(scan.Manifest.InputHash == input.InputHash &&
                (channel || savedScan ? (savedScan || scan.Points.Count > 48) &&
                    scan.Points.Select(p => p.LengthMm).Distinct().Count() == scan.Points.Count &&
                    input.SignatureSweep!.HalfWavelengthsMm.All(a => scan.Points.Any(p => p.LengthMm == a)) :
                    scan.Points.Select(p => p.LengthMm).SequenceEqual(input.SignatureSweep!.HalfWavelengthsMm)) &&
                scan.Points.All(p => p.Modes.Count >= input.Precision.RequestedModeCount && p.Modes.All(m =>
                    m.LoadFactorLambda > 0 && m.NormalizedResidual <= 1e-8 &&
                    m.CriticalAxialForceN == (input.FixedAxialForceN ?? m.LoadFactorLambda * refLoad.AxialForceN) &&
                    m.CriticalMomentXMxNmm == m.LoadFactorLambda * refLoad.MomentXMxNmm &&
                    m.CriticalMomentZMzNmm == m.LoadFactorLambda * refLoad.MomentZMzNmm)), name + " incomplete");
            Require(run.TrySelectPointFromCurrentRun(1,1) && workspace.TryResolveSelectedEigenpair().IsSuccess, name + " selection");
            var output = Path.Combine(directory,savedScan ? "recomputed" : name);
            File.WriteAllText(output+".json",JsonSerializer.Serialize(scan.Points.Select(p => new
            {
                p.LengthMm, modes = p.Modes.Select(m => new { m.LoadFactorLambda, m.NormalizedResidual,
                    m.ClusterId, m.CriticalAxialForceN, m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm, m.RawEigenvector })
            })));
            if (name == "pure" && suite != "limit")
            {
                await shot("computed");
                await shell.ShowCurvesCommand.ExecuteAsync();
                await shot("bending-curve");
                await shell.ShowEditorCommand.ExecuteAsync();
                var saved = await workspace.SaveProjectAsync(output+".animusphere", false);
                Require(saved.IsSuccess, string.Join(" ",saved.Diagnostics));
                Require((await workspace.CloseProjectAsync()).IsSuccess &&
                    (await workspace.OpenProjectAsync(output+".animusphere")).IsSuccess &&
                    workspace.HasCurrentUsableResult && workspace.TryResolveSelectedEigenpair().IsSuccess, "reopen");
            }
        }
    }
}
