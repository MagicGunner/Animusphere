using System.Text.Json;
using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class GeneralExamples
{
    internal static int Run(string manifest, string output, bool reopen)
    {
        foreach (var cells in File.ReadLines(manifest).Skip(1).Select(row => row.Split(','))
                     .Where(row => row[0] == row[1] + "-mx"))
        {
            var services = new ServiceCollection();
            DesktopCompositionRoot.ConfigureServices(services);
            services.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output,"recent") });
            using var provider = services.BuildServiceProvider();
            var editor = provider.GetRequiredService<DesktopEditorViewModel>();
            var workspace = provider.GetRequiredService<IActiveProjectWorkspace>();
            string shape = cells[1], path = Path.Combine(output, shape + ".animusphere");
            if (reopen)
            {
                if (!workspace.OpenProjectAsync(path).GetAwaiter().GetResult().IsSuccess)
                    throw new InvalidDataException("Reopen " + shape);
            }
            else
            {
                K2R3SignatureCheck.ConfigurePreset(editor);
                var definition = GeneralCheck.Section(cells, "steel-default");
                if (definition.PresetParameters is { } preset)
                {
                    if (preset.PresetKind != PresetSectionKind.LippedChannel) editor.SwitchToClosedPresetCommand.Execute(null);
                    editor.Section.SelectedPreset = preset.PresetKind;
                    editor.Section.PrimaryHeightOrSideText = cells[5];
                    editor.Section.SecondaryWidthText = cells[6];
                    editor.Section.LipLengthText = cells[7];
                    editor.Section.ThicknessText = cells[3];
                    editor.Section.CornerRadiusText = cells[8];
                    editor.Section.StraightSubdivisionsText = cells[9];
                    editor.Section.CornerSubdivisionsText = cells[10];
                    editor.Section.SectionId = cells[0];
                }
                else
                {
                    editor.SwitchToCustomSectionCommand.Execute(null);
                    editor.CustomSection.LoadFromMesh(SectionMeshBuilder.BuildMesh(definition).Value!,shape);
                }
                editor.CaseId = cells[0];
                editor.AnalysisMode.RequestedModeCountText = "10";
                editor.AnalysisMode.HalfWavelengthsText = "40, 178.25, 300, 10000";
            }
            var check = editor.ValidateAndFreeze();
            var input = check.FrozenSnapshot?.AnalysisInput ?? throw new InvalidDataException("Freeze " + shape + JsonSerializer.Serialize(check.Diagnostics));
            var problems = GeneralSectionDomain.Check(input,240);
            if (problems.Count > 0) throw new InvalidDataException(shape+JsonSerializer.Serialize(problems));
            var hashPath = Path.Combine(output, shape + ".sha256");
            if (reopen)
            {
                if (input.InputHash != File.ReadAllText(hashPath)) throw new InvalidDataException("Changed input " + shape);
                continue;
            }
            if (!workspace.SaveProjectAsync(path,false).GetAwaiter().GetResult().IsSuccess)
                throw new InvalidDataException("Save " + shape);
            File.WriteAllText(hashPath,input.InputHash);
            if (shape == "C")
            {
                var service = (InternalFsmAnalysisService)provider.GetRequiredService<IInternalFsmAnalysisService>();
                var timed = service.Run(input,null,default,desktopDeadline:TimeSpan.FromMilliseconds(1));
                if (timed.Result != null || !timed.Diagnostics.Any(d=>d.Code=="K2.BatchTimeout")) throw new InvalidDataException("Timeout");
                using var cancel = new CancellationTokenSource();
                var stopped=service.RunSingleAnalysisAsync(input,new StopScan(cancel),cancel.Token).GetAwaiter().GetResult();
                if (stopped.ExecutionStatus!=ExecutionStatus.Cancelled || stopped.Result!=null) throw new InvalidDataException("Cancellation");
                File.WriteAllText(Path.Combine(output,"interruptions.json"),JsonSerializer.Serialize(new {timeout=timed.Diagnostics,cancelled=stopped.Diagnostics}));
            }
        }
        return 0;
    }

    private sealed class StopScan(CancellationTokenSource source) : IProgress<AnalysisProgressReport>
    {
        public void Report(AnalysisProgressReport report)
        {
            if (report.Stage == AnalysisStage.Assembly && report.FractionComplete>0) source.Cancel();
        }
    }
}
