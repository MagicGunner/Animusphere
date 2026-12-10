using System.Text.Json;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Modes;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170ParametricEditorCheck
{
    internal static int Run(string output, bool reopen)
    {
        var collection = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(collection);
        collection.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output,"recent") });
        using var services = collection.BuildServiceProvider();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var curves = services.GetRequiredService<CurveWorkspaceViewModel>();
        var modes = services.GetRequiredService<Mode3DViewModel>();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        string project = Path.Combine(output,"trial.animusphere");
        if (reopen)
        {
            Require(workspace.OpenProjectAsync(project).GetAwaiter().GetResult().IsSuccess, "fresh-process reopen");
        }
        else
        {
            K2R3SignatureCheck.ConfigurePreset(editor);
            editor.SwitchToClosedPresetCommand.Execute(null);
            Require(editor.Section.ApplyStandardSt170(40,1,2),"closed editor preset");
            editor.AnalysisMode.RequestedModeCountText="10";
            editor.CaseId="ST170-t3.14159-Mx-60";
            editor.Section.SectionId="ST170-t3.14159";
            editor.Section.SectionName="ST170 x 170 x 3.14159 R40";
            editor.Section.ThicknessText="3.14159";
            editor.Section.ApplyRegionSubdivisions(new Dictionary<string,int> { ["corner-top-right"]=3, ["flat-top"]=2 });
            editor.AnalysisMode.LogSweepMinText="40";
            editor.AnalysisMode.LogSweepMaxText="10000";
            editor.AnalysisMode.LogSweepPointCountText="60";
            editor.AnalysisMode.GenerateLogHalfWavelengths();
            var input = editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput ?? throw new InvalidDataException("Freeze failed");
            var admission = service.EvaluateAdmission(input);
            Require(admission.IsAllowed, "admission " + string.Join(" ",admission.Diagnostics));
            var timed = ((InternalFsmAnalysisService)service).Run(input,null,default,desktopDeadline:TimeSpan.FromMilliseconds(1));
            Require(timed.Result is null && timed.Diagnostics.Any(d=>d.Code=="K2.BatchTimeout"), "deadline must discard all results");
            File.WriteAllText(Path.Combine(output,"timeout.json"),JsonSerializer.Serialize(timed.Diagnostics));
            using var cancel = new CancellationTokenSource();
            var interrupted = service.RunSingleAnalysisAsync(input,new CancelAfterFirstPoint(cancel),cancel.Token).GetAwaiter().GetResult();
            Require(interrupted.ExecutionStatus==ExecutionStatus.Cancelled && interrupted.Result is null,
                "mid-scan cancellation must discard the partial response");
            File.WriteAllText(Path.Combine(output,"cancel.json"),JsonSerializer.Serialize(interrupted.Diagnostics));
            var operation=workspace.BeginAsyncOperation("ST170");
            var scanClock=System.Diagnostics.Stopwatch.StartNew();
            var run=service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(output,"scan.json"),JsonSerializer.Serialize(new {wallMs=scanClock.Elapsed.TotalMilliseconds,input.InputHash,run.ExecutionStatus}));
            Require(run.Result?.Points.Count==60 && run.Result.Points.All(p=>p.Modes.Count>=10 &&
                p.Modes.All(m=>m.Classification.Status==ModeClassificationStatus.Unclassified)),"complete unclassified scan");
            Require(workspace.TryPublishInternalResult(operation,input,run).IsSuccess,"publication");
        }
        Require(curves.TrySelectByOriginalIndices(2,1),"curve selection");
        Require(modes.ActiveScene is { TriangleCount: > 0 } && workspace.ActiveSelection == modes.ActiveScene.SelectionKey,"3D selection");
        Require(workspace.ActiveResult?.SummaryClassificationStatus==ModeClassificationStatus.Unclassified,"closed classification");
        string csv=curves.BuildCsv()!, json=curves.BuildJson()!;
        Require(csv.Length>0 && JsonDocument.Parse(json).RootElement.ValueKind==JsonValueKind.Object,"exports");
        string suffix=reopen ? "after" : "before";
        File.WriteAllText(Path.Combine(output,suffix+".csv"),csv);
        File.WriteAllText(Path.Combine(output,suffix+".json"),json);
        if (reopen)
        {
            editor.Section.ThicknessText="4.1";
            Require(!workspace.HasCurrentUsableResult && workspace.ActiveSelection is null,"stale edit");
        }
        else Require(workspace.SaveProjectAsync(project,false).GetAwaiter().GetResult().IsSuccess,"save");
        return 0;
    }
    private sealed class CancelAfterFirstPoint(CancellationTokenSource cancel) : IProgress<AnalysisProgressReport>
    {
        public void Report(AnalysisProgressReport progress)
        {
            if (progress.Stage==AnalysisStage.Assembly && progress.FractionComplete>0) cancel.Cancel();
        }
    }

    private static void Require(bool value,string reason)
    {
        if (!value) throw new InvalidDataException(reason);
    }
}
