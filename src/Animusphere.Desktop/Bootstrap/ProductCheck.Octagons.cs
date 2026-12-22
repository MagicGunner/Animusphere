using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves.Views;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Modes.Views;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Bootstrap;

internal static partial class ProductCheck
{
    // Exercise the packaged desktop commands, including native worker, in an isolated project store.
    private static async Task VerifyOctagons(ShellViewModel shell, string directory, Func<string, Task> shot)
    {
        Require(!Directory.EnumerateFileSystemEntries(directory).Any(), "Use a new evidence directory");
        var examples = Directory.CreateDirectory(Path.Combine(directory, "examples")).FullName;
        var w = shell.Workspace;
        var editor = shell.Editor;
        var section = editor.Section;
        var run = editor.InternalAnalysis;
        var load = editor.Loading;
        var log = Path.Combine(directory, "runs.jsonl");
        AnalysisInput Freeze() => editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput
            ?? throw new InvalidDataException(editor.CaseId + " " + run.AdmissionSummaryText);

        async Task<AnalysisResult> Solve(string name, int order)
        {
            var input = Freeze();
            Require(GeneralSectionDomain.IsOctagonalPreset(input.Mesh) && 4 * input.Mesh.Nodes.Count == order &&
                run.CanRunInternalAnalysis, name + " " + input.Mesh.Nodes.Count + " " + run.AdmissionSummaryText);
            var watch = Stopwatch.StartNew();
            var status = await run.RunInternalAnalysisAsync();
            watch.Stop();
            Require(status == ExecutionStatus.Completed && w.HasCurrentUsableResult,
                name + " " + status + " " + run.ProgressSummaryText);
            var scan = w.ActiveResult!.AnalysisResult!;
            var c = input.Loading.CentroidalLoading!;
            File.AppendAllText(log, JsonSerializer.Serialize(new
            {
                name, order, elapsedMs = watch.Elapsed.TotalMilliseconds, input.InputHash, scan.Manifest.EvidenceId,
                input.FixedAxialForceN, c.AxialForceN, c.MomentXMxNmm, c.MomentZMzNmm,
                initial = input.SignatureSweep!.HalfWavelengthsMm.Count, input.Precision.RequestedModeCount,
                points = scan.Points.Select(p => new
                {
                    p.LengthMm, status = p.BucklingStatus.ToString(), modes = p.Modes.Count,
                    lambda = p.Modes.FirstOrDefault()?.LoadFactorLambda,
                    residual = p.Modes.Max(m => (double?)m.NormalizedResidual),
                    issues = p.Diagnostics.Where(d => d.Severity != DiagnosticSeverity.Info).Select(d => d.Reason)
                })
            }) + Environment.NewLine);
            Require(scan.Manifest.InputHash == input.InputHash && scan.Manifest.MeshHash == input.Mesh.ContentHash &&
                SignatureScanPlanner.Matches(scan, input.SignatureSweep!.HalfWavelengthsMm) &&
                scan.Points.All(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes &&
                    p.Modes.Count >= input.Precision.RequestedModeCount && p.Modes.All(m =>
                        m.RawEigenvector.Length == order && m.NormalizedResidual <= 1e-8 &&
                        m.CriticalAxialForceN == (input.FixedAxialForceN ?? m.LoadFactorLambda * c.AxialForceN) &&
                        m.CriticalMomentXMxNmm == m.LoadFactorLambda * c.MomentXMxNmm &&
                        m.CriticalMomentZMzNmm == m.LoadFactorLambda * c.MomentZMzNmm)), name + " coverage");
            return scan;
        }

        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        foreach (var (id, height, t, radius, rotation) in new[]
        {
            ("A", "160", "2", "0", "0"), ("B", "160", "2", "6", "0"),
            ("C", "160", "2", "6", "22.5"), ("D", "200", "1.5", "4", "0"),
            ("E", "170", "4", "12", "0"), ("F", "150", "2.5", "8", "0")
        })
        {
            Require((await w.NewProjectAsync("Octagon-" + id)).IsSuccess, "new");
            editor.CaseId = "Octagon-" + id;
            section.SelectedPreset = id == "F" ? PresetSectionKind.ChamferedOctagonalTube : PresetSectionKind.RegularOctagonalTube;
            section.PrimaryHeightOrSideText = height;
            section.ThicknessText = t;
            section.CornerRadiusText = radius;
            section.RotationDegreesText = rotation;
            if (id == "F")
            {
                section.SecondaryWidthText = "170";
                section.ChamferXText = "35";
                section.ChamferYText = "30";
            }

            load.UseK2LoadCaseMode = true;
            load.SelectedLoadCase = id switch
            {
                "C" => FsmLoadCase.PureBending,
                "D" => FsmLoadCase.CompressionBending,
                "E" or "F" => FsmLoadCase.TensionBending,
                _ => FsmLoadCase.PureCompression
            };
            load.SelectedLoadingPath = id == "F" ? FsmLoadingPath.Proportional : FsmLoadingPath.FixedAxialForce;
            load.SelectedBendingAxis = id == "E" ? CoordinateAxis.SectionVerticalZ : CoordinateAxis.SectionHorizontalX;
            load.BendingDirection = id == "E" ? -1 : 1;
            load.ForceUnit = ForceDisplayUnit.Kilonewton;
            load.MomentUnit = MomentDisplayUnit.KilonewtonMeter;
            load.K2AxialForceText = id is "E" or "F" ? "-5" : "5";
            load.K2ReferenceMomentMagnitudeText = "1";
            K2R3AdaptiveCheck.SetSweep(editor, 24);
            var input = Freeze();
            var path = Path.Combine(examples, editor.CaseId + ".animusphere");
            var saved = await w.SaveProjectAsync(path, false);
            Require(saved.IsSuccess, id + " save " + string.Join(" ", saved.Diagnostics));
            Require((await w.CloseProjectAsync()).IsSuccess, "close");
            var reopened = await w.OpenProjectAsync(path);
            Require(reopened.IsSuccess && Freeze().InputHash == input.InputHash && !w.HasCurrentUsableResult,
                id + " restore " + string.Join(" ", reopened.Diagnostics));
            if (id is "B" or "F") await shot("editor-" + id);
            if (id == "F")
            {
                await shell.SetLanguageEnCommand.ExecuteAsync();
                await shot("editor-F-en");
                Require(Freeze().InputHash == input.InputHash, "language preserves inputs");
                await shell.SetLanguageZhCnCommand.ExecuteAsync();
            }
        }

        Require((await w.OpenProjectAsync(Path.Combine(examples, "Octagon-B.animusphere"))).IsSuccess, "B");
        section.StraightSubdivisionsText = "6";
        Require(!run.CanRunInternalAnalysis && Freeze().Mesh.Nodes.Count == 64, "256 order refused");
        section.StraightSubdivisionsText = "4";
        var cancelled = run.RunInternalAnalysisAsync();
        await Task.Delay(100);
        run.CancelInternalAnalysis();
        Require(await cancelled == ExecutionStatus.Cancelled && !w.HasCurrentUsableResult, "cancel");
        var invalidated = run.RunInternalAnalysisAsync();
        await Task.Delay(100);
        section.PrimaryHeightOrSideText = "161";
        Require(await invalidated == ExecutionStatus.Cancelled && !w.HasCurrentUsableResult, "reject stale run");
        section.PrimaryHeightOrSideText = "160";
        var result = await Solve("B-adaptive", 192);
        Require(result.Points.Count > 24, "adaptive scan");
        await shell.ShowCurvesCommand.ExecuteAsync();
        var view = (CurvesWorkspaceView)shell.ActiveHostedControl!;
        var curves = (Curves.CurveWorkspaceViewModel)view.DataContext!;
        Require(curves.TrySelectByOriginalIndices(1, 1) && curves.TrySelectByOriginalIndices(2, 2) &&
            w.TryResolveSelectedEigenpair().Value?.Mode == result.Points[2].Modes[1] &&
            curves.SelectedNodalStressText.Split(Environment.NewLine).Length == 48, "same-run selection");
        await shot("curves");
        Require(view.ExportCsvTo(Path.Combine(directory, "scan.csv")) &&
            view.ExportJsonTo(Path.Combine(directory, "scan.json")) &&
            view.ExportPngTo(Path.Combine(directory, "scan.png")), "exports");
        await shell.ShowMode3DCommand.ExecuteAsync();
        var viewport = (Mode3DWorkspaceView)shell.ActiveHostedControl!;
        var modes = (Modes.Mode3DViewModel)viewport.DataContext!;
        modes.SynchronizeFromWorkspace();
        modes.ModeDirectionSign = -1;
        modes.DeformationScale = 0.85;
        await shot("mode");
        Require(modes.HasActiveScene && File.Exists(viewport.ExportViewportPng(directory)), "mode export");
        var evidence = (ICfsmModeEvidenceWorkspace)w;
        var key = w.ActiveSelection!;
        Require((await evidence.ReadAsync(key, default)).Value?.Decomposition.Status == CfsmDecompositionStatus.NotSupported &&
            (await evidence.SaveManualAnnotationAsync(key, CfsmManualJudgment.Unclassified, "Octagon review", default)).IsSuccess,
            "closed topology and annotation");
        await shell.ShowEditorCommand.ExecuteAsync();
        var output = Path.Combine(directory, "recomputed.animusphere");
        var copy = await w.SaveProjectAsync(output, false);
        Require(copy.IsSuccess, string.Join(" ", copy.Diagnostics));
        Require((await w.CloseProjectAsync()).IsSuccess && (await w.OpenProjectAsync(output)).IsSuccess &&
            w.HasCurrentUsableResult && w.TryResolveSelectedEigenpair().IsSuccess &&
            (await evidence.ReadAsync(w.ActiveSelection!, default)).Value?.ManualAnnotation?.Reason == "Octagon review", "reopen result");
        section.PrimaryHeightOrSideText = "161";
        Require(!w.HasCurrentUsableResult && !w.TrySelectMode(key).IsSuccess, "expired selection");
        editor.AnalysisMode.HalfWavelengthsText = "40, 65, 100, 250, 1000, 6000";
        section.StraightSubdivisionsText = "3";
        await Solve("changed-D161", 160);
        section.PrimaryHeightOrSideText = "160";
        foreach (var (ns, nr) in new[] { ("3", "2"), ("4", "2"), ("4", "3"), ("5", "2") })
        {
            section.StraightSubdivisionsText = ns;
            section.CornerSubdivisionsText = nr;
            Require(!w.HasCurrentUsableResult, "mesh invalidation");
            await Solve("B-" + ns + "-" + nr, 32 * (int.Parse(ns) + int.Parse(nr)));
        }

        // Narrow flats: inspect the lower endpoint without solving below the accepted 40 mm.
        section.StraightSubdivisionsText = "4";
        section.PrimaryHeightOrSideText = "72";
        section.ThicknessText = "1";
        section.CornerRadiusText = "3";
        editor.AnalysisMode.HalfWavelengthsText = "40, 50, 65, 100";
        await Solve("short-wave", 192);
        await shell.ShowCurvesCommand.ExecuteAsync();
        Require(((Curves.CurveWorkspaceViewModel)shell.ActiveHostedControl!.DataContext!).HasShortWaveWarning, "short-wave alert");
        await shot("short-wave");
        File.WriteAllText(Path.Combine(directory, "verified.txt"), "Octagon desktop checks passed.");
    }
}
