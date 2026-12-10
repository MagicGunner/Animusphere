using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Modes.Scene;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2R32ProductCheck
{
    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            Verify(output);
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), ex.ToString());
            return 2;
        }
    }

    private static void Verify(string output)
    {
        var registration = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(registration);
        registration.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
        using var services = registration.BuildServiceProvider();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var curves = services.GetRequiredService<CurveWorkspaceViewModel>();
        var service = (InternalFsmAnalysisService)services.GetRequiredService<IInternalFsmAnalysisService>();
        Require(services.GetRequiredService<IFsmAnalysisService>() is LockedFsmAnalysisService, "Production service remains locked.");

        var results = new List<object>();
        bool checkedRejection = false;
        foreach (var sample in K2R32ProductCases.All)
        {
            K2R3SignatureCheck.ConfigurePreset(editor);
            editor.Loading.ForceUnit = ForceDisplayUnit.Newton;
            editor.Loading.MomentUnit = MomentDisplayUnit.NewtonMillimeter;
            editor.Loading.SelectedLoadCase = sample.Load;
            editor.Loading.SelectedLoadingPath = sample.Path;
            editor.Loading.K2AxialForceText = sample.AxialForce.ToString("R", CultureInfo.InvariantCulture);
            editor.Loading.K2ReferenceMomentMagnitudeText = sample.ReferenceMoment.ToString("R", CultureInfo.InvariantCulture);
            editor.CaseId = sample.Id;
            editor.AnalysisMode.HalfWavelengthsText = string.Join(", ", sample.Lengths.Select(a => a.ToString("R", CultureInfo.InvariantCulture)));
            var input = editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput
                ?? throw new InvalidDataException("Cannot freeze " + sample.Id);
            Require(K2R32ProductCases.Matches(input.CaseId, input.SignatureSweep!.HalfWavelengthsMm) &&
                service.EvaluateAdmission(input).IsAllowed == (sample.Lengths[^1] <= SignatureScanPlanner.MaximumHalfWavelengthMm),
                sample.Id + " ordinary/qualification input boundary");
            var timer = Stopwatch.StartNew();
            var response = service.Run(input, null, default, qualification: new K2R32Qualification((_, _, _, _) => { }));
            var result = response.Result ?? throw new InvalidDataException(sample.Id + ": " + Describe(response.Diagnostics));
            var scan = result.SignatureScan!;
            var observed = scan.LongWavelength!;
            string folder = Path.Combine(output, sample.Id);
            Directory.CreateDirectory(folder);
            Write(Path.Combine(folder, "actual.json"), new
            {
                sample.Id, result.Manifest, result.ReferenceStress, result.FixedStress, result.SignatureScan,
                elapsedMs = timer.ElapsedMilliseconds,
                points = result.Points.Select((p, index) => new
                {
                    index, a = p.LengthMm, status = p.BucklingStatus?.ToString(), p.Diagnostics,
                    modes = p.Modes.Select(m => new
                    {
                        m.ModeIndex, m.ClusterId, lambda = m.LoadFactorLambda, n = m.CriticalAxialForceN,
                        mx = m.CriticalMomentXMxNmm, mz = m.CriticalMomentZMzNmm, vector = m.RawEigenvector.ToArray(),
                        m.NormalizedResidual
                    })
                })
            });

            if (!checkedRejection)
            {
                Require(observed.Branches.Count > 0, "Real track required for rejection witness.");
                var badTrack = observed.Branches[0] with { EvidenceReference = "foreign-run/branch" };
                var badTrace = observed with { Branches = [badTrack, .. observed.Branches.Skip(1)] };
                var badResult = result with { SignatureScan = scan with { LongWavelength = badTrace } };
                var invalid = workspace.TryPublishInternalResult(workspace.BeginAsyncOperation("Reject foreign trace"), input,
                    response with { Result = badResult });
                Require(!invalid.IsSuccess, "Foreign trace was accepted.");
                checkedRejection = true;
            }

            var published = workspace.TryPublishInternalResult(workspace.BeginAsyncOperation(sample.Id), input, response);
            Require(published.IsSuccess && workspace.HasCurrentUsableResult, sample.Id + " publish: " + Describe(published.Diagnostics));
            Require(curves.HasLongWavelengthTrace, sample.Id + " trace projection");
            var chosen = observed.Minima.FirstOrDefault(m => m.Location == SignatureMinimumLocation.Interior)?.Mode ??
                observed.Minima.FirstOrDefault()?.Mode;
            if (sample.Id == "axial-crossing")
            {
                var crossing = observed.Branches.SelectMany(t => t.Observations)
                    .First(o => o.OriginalModeNumbers.Count > 1);
                double[][] fields = crossing.OriginalModeNumbers.Select(number =>
                    SelectScene(crossing.OriginalLengthIndex, number)).ToArray();
                Require(!fields[0].SequenceEqual(fields[1]), "The two original modes resolve to different eigenvectors.");
                chosen = new(crossing.OriginalLengthIndex, crossing.OriginalModeNumbers[0]);
            }
            var last = result.Points.ToList().FindLastIndex(p => p.Modes.Count > 0);
            chosen ??= last >= 0 ? new(last, result.Points[last].Modes[0].ModeIndex) : null;
            double[]? vector = chosen is { } key ? SelectScene(key.OriginalLengthIndex, key.OriginalModeNumber) : null;

            if (chosen is not null)
                Require(curves.CfsmEvidence.RefreshEvidenceAsync().GetAwaiter().GetResult(), sample.Id + " cFSM evidence before export.");

            long exportVersion = workspace.EditVersion;
            string csv = curves.BuildCsv() ?? throw new InvalidDataException("CSV unavailable: " + sample.Id);
            string json = curves.BuildJson() ?? throw new InvalidDataException("JSON unavailable: " + sample.Id);
            File.WriteAllText(Path.Combine(folder, "curve.csv"), csv);
            File.WriteAllText(Path.Combine(folder, "curve.json"), json);
            var path = Path.Combine(folder, sample.Id + ".animusphere");
            var saved = workspace.SaveProjectAsync(path, overwriteExisting: false).GetAwaiter().GetResult();
            Require(saved.IsSuccess, sample.Id + " save: " + Describe(saved.Diagnostics));
            var closed = workspace.CloseProjectAsync().GetAwaiter().GetResult();
            Require(closed.IsSuccess, sample.Id + " close: " + Describe(closed.Diagnostics));
            var opened = workspace.OpenProjectAsync(path).GetAwaiter().GetResult();
            var restored = workspace.ActiveResult;
            Require(opened.IsSuccess && workspace.HasCurrentUsableResult &&
                restored is { IsRestoredFromProject: true } &&
                restored.ResultId == result.Manifest.EvidenceId && restored.Provenance.ResultDigestSha256 ==
                    published.Value!.Provenance.ResultDigestSha256 &&
                restored.AnalysisResult?.SignatureScan?.LongWavelength is not null,
                sample.Id + " reopen identity: " + Describe(opened.Diagnostics));
            if (chosen is not null)
                Require(curves.CfsmEvidence.RefreshEvidenceAsync().GetAwaiter().GetResult(), sample.Id + " cFSM evidence after reopen.");

            string restoredCsv = curves.BuildCsv() ?? throw new InvalidDataException("Restored CSV unavailable: " + sample.Id);
            string restoredJson = curves.BuildJson() ?? throw new InvalidDataException("Restored JSON unavailable: " + sample.Id);
            File.WriteAllText(Path.Combine(folder, "reopened-curve.csv"), restoredCsv);
            File.WriteAllText(Path.Combine(folder, "reopened-curve.json"), restoredJson);
            Require(restoredCsv == csv, sample.Id + " reopened CSV differs.");

            var previousJson = JsonNode.Parse(json)!.AsObject();
            var reopenedJson = JsonNode.Parse(restoredJson)!.AsObject();
            Require(previousJson["projectVersion"]?.GetValue<long>() == exportVersion &&
                reopenedJson["projectVersion"]?.GetValue<long>() == workspace.EditVersion &&
                workspace.EditVersion != exportVersion, sample.Id + " export workspace versions");
            if (sample.Id == "axial-20k")
            {
                var selection = previousJson["cfsmSelection"]?["selection"]?.AsObject();
                Require(selection is not null && !selection.ContainsKey("ProjectVersion") &&
                    selection["ResultDigestSha256"]?.GetValue<string>() == restored!.Provenance.ResultDigestSha256 &&
                    selection["OriginalLengthIndex"]?.GetValue<int>() == chosen?.OriginalLengthIndex &&
                    selection["OriginalModeNumber"]?.GetValue<int>() == chosen?.OriginalModeNumber &&
                    csv.Contains("# cfsm_selection=", StringComparison.Ordinal),
                    sample.Id + " persisted cFSM selection identity");
            }

            previousJson.Remove("projectVersion");
            reopenedJson.Remove("projectVersion");
            Require(JsonNode.DeepEquals(previousJson, reopenedJson), sample.Id + " reopened data differs.");
            if (vector is not null)
                Require(workspace.TryResolveSelectedEigenpair().Value?.Mode.RawEigenvector.Span.SequenceEqual(vector) == true,
                    sample.Id + " restored mode");

            results.Add(new { sample.Id, minimum = sample.Lengths[0], maximum = sample.Lengths[^1],
                points = result.Points.Count, modes = result.Points.Sum(p => p.Modes.Count), timer.ElapsedMilliseconds,
                states = result.Points.GroupBy(p => p.BucklingStatus?.ToString() ?? "Missing")
                    .ToDictionary(g => g.Key, g => g.Count()),
                minima = observed.Minima, regions = scan.Regions, result.Manifest.EvidenceId, selected = chosen });
        }
        Write(Path.Combine(output, "summary.json"), new
        {
            guard = "LockedFsmAnalysisService",
            ordinaryMaximum = SignatureScanPlanner.MaximumHalfWavelengthMm,
            qualificationMaximum = K2R32ProductCases.MaximumHalfWavelengthMm,
            checkedRejection,
            cases = results
        });

        double[] SelectScene(int index, int number)
        {
            Require(curves.TrySelectByOriginalIndices(index, number), $"Select original length {index}, mode {number}.");
            var resolved = workspace.TryResolveSelectedEigenpair().Value
                ?? throw new InvalidDataException("Could not resolve selected feature pair.");
            var scene = ResolvedEigenpairSceneAdapter.ValidateAndSample(resolved, workspace.ActiveResult!,
                workspace.ActiveSelection!, 24, 4, false).Value;
            Require(scene is { TriangleCount: > 0 } && scene.SelectionKey == workspace.ActiveSelection &&
                scene.Eigenpair.Mode.ModeIndex == number, "3D projection must use the selected mode from the same run.");
            return resolved.Mode.RawEigenvector.ToArray();
        }
    }

    private static string Describe(IEnumerable<Diagnostic> source) =>
        string.Join(" | ", source.Select(d => d.Code + ": " + d.Reason));

    private static void Write<T>(string path, T value) =>
        File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));

    private static void Require(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidDataException(detail);
    }
}
