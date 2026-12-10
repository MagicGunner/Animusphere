using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Classification;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Modes;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using MathNet.Numerics.LinearAlgebra.Double;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2R33ProductCheck
{
    internal static int Run(string output, string? reference = null)
    {
        Directory.CreateDirectory(output);
        try
        {
            VerifyAsync(output, reference ?? Path.Combine(AppContext.BaseDirectory, "cfsm", "r33")).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), ex.ToString());
            return 2;
        }
    }

    private static async Task VerifyAsync(string output, string reference)
    {
        var examples = Path.Combine(output, "examples");
        Directory.CreateDirectory(examples);
        var references = Directory.GetFiles(reference, "*.json").Order().ToArray();
        Require(references.Length > 0, "Independent comparison fixtures are required.");
        var report = new List<object>();
        foreach (var referencePath in references)
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(referencePath));
            var referenceStation = document.RootElement;
            string name = referenceStation.GetProperty("id").GetString()!;
            double length = referenceStation.GetProperty("length").GetDouble();
            int stripsPerPlate = referenceStation.GetProperty("subdivisions").GetInt32();

            var registration = new ServiceCollection();
            DesktopCompositionRoot.ConfigureServices(registration);
            registration.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
            using var services = registration.BuildServiceProvider();
            var editor = services.GetRequiredService<DesktopEditorViewModel>();
            var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
            var modes = services.GetRequiredService<Mode3DViewModel>();
            var curves = services.GetRequiredService<CurveWorkspaceViewModel>();
            var port = services.GetRequiredService<ICfsmModeEvidenceWorkspace>();
            var core = services.GetRequiredService<ICfsmDecompositionService>();
            var fsm = services.GetRequiredService<IInternalFsmAnalysisService>();
            Require(ReferenceEquals(port, workspace) && core is CfsmAutonomousDecompositionService &&
                services.GetRequiredService<IFsmAnalysisService>() is LockedFsmAnalysisService &&
                SignatureScanPlanner.MaximumHalfWavelengthMm == 10000, "Release registrations or ordinary limits changed.");

            K2R3SignatureCheck.ConfigurePreset(editor);
            editor.CaseId = name.StartsWith("p3-", StringComparison.Ordinal) ? name : "r33-" + name;
            bool bending = name == "bending";
            if (referenceStation.TryGetProperty("geometry", out var geometry))
            {
                editor.Section.PrimaryHeightOrSideText = Format(geometry.GetProperty("h"));
                editor.Section.SecondaryWidthText = Format(geometry.GetProperty("b"));
                editor.Section.LipLengthText = Format(geometry.GetProperty("lip"));
                editor.Section.ThicknessText = Format(geometry.GetProperty("t"));
                bending = geometry.GetProperty("bending").GetBoolean();
            }
            editor.Section.StraightSubdivisionsText = stripsPerPlate.ToString(CultureInfo.InvariantCulture);
            editor.Loading.SelectedLoadCase = bending ? FsmLoadCase.PureBending : FsmLoadCase.PureCompression;
            editor.Loading.SelectedLoadingPath = FsmLoadingPath.Proportional;
            editor.AnalysisMode.HalfWavelengthsText = "40, " + length.ToString("R", CultureInfo.InvariantCulture);
            editor.AnalysisMode.RequestedModeCountText = "3";
            var input = editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput
                ?? throw new InvalidDataException("Cannot freeze " + name);
            Require(fsm.EvaluateAdmission(input).IsAllowed, name + " ordinary admission");
            var response = await fsm.RunSingleAnalysisAsync(input, null, default);
            var result = response.Result ?? throw new InvalidDataException(name + ": " + Describe(response.Diagnostics));
            var published = workspace.TryPublishInternalResult(workspace.BeginAsyncOperation(name), input, response);
            Require(published.IsSuccess, name + " publish: " + Describe(published.Diagnostics));

            var stationResults = new List<object>();
            for (int number = 1; number <= 3; number++)
            {
                Require(curves.TrySelectByOriginalIndices(1, number), name + " mode selection " + number);
                var key = workspace.ActiveSelection!;
                var responseView = await port.ReadAsync(key, default);
                var view = responseView.Value ?? throw new InvalidDataException(Describe(responseView.Diagnostics));
                var decomposition = view.Decomposition;
                Require(decomposition.Status == CfsmDecompositionStatus.Available, name + " " + Describe(decomposition.Diagnostics));
                var evidence = decomposition.Evidence ?? throw new InvalidDataException("Projection evidence missing.");
                var expected = decomposition.OriginalModeNumbers.Count > 1 ? referenceStation.GetProperty("clusterPercent")
                    : referenceStation.GetProperty("percent")[number - 1];
                double maxDifference = decomposition.Contributions.Select(g => g.ParticipationPercent)
                    .Zip(expected.EnumerateArray(), (actual, item) => Math.Abs(actual - item.GetDouble())).Max();
                var pointModes = result.Points[1].Modes;
                var members = decomposition.OriginalModeNumbers;
                var expectedMembers = referenceStation.GetProperty("members").EnumerateArray().Select(v => v.GetInt32()).ToArray();
                Require(members.SequenceEqual(expectedMembers.Contains(number) ? expectedMembers : [number]),
                    name + " complete reference cluster");
                var referenceRoots = referenceStation.GetProperty("roots");
                var referenceVectors = referenceStation.GetProperty("vectors");
                double rootError = members.Max(member =>
                    Math.Abs(pointModes[member - 1].LoadFactorLambda / referenceRoots[member - 1].GetDouble() - 1));
                var originalBlock = DenseMatrix.OfColumnArrays(members
                    .Select(member => pointModes[member - 1].RawEigenvector.ToArray()).ToArray());
                var referenceBlock = DenseMatrix.OfColumnArrays(members
                    .Select(member => referenceVectors[member - 1].EnumerateArray().Select(v => v.GetDouble()).ToArray()).ToArray());
                var originalQ = originalBlock.QR(MathNet.Numerics.LinearAlgebra.Factorization.QRMethod.Thin).Q;
                var referenceQ = referenceBlock.QR(MathNet.Numerics.LinearAlgebra.Factorization.QRMethod.Thin).Q;
                double sine = (originalQ - referenceQ * (referenceQ.TransposeThisAndMultiply(originalQ))).L2Norm();
                double angle = Math.Asin(Math.Min(1, sine));
                Require(maxDifference <= 1 && evidence.RelativeReconstructionResidual <= 1e-10 &&
                    evidence.MaximumSubspaceAngleRadians is null && angle <= 1e-6 && rootError <= 1e-3 &&
                    decomposition.Contributions.Select(v => v.BasisRank)
                        .SequenceEqual(referenceStation.GetProperty("ranks").EnumerateArray().Select(v => v.GetInt32())),
                    name + " reference cutoff");
                var pair = workspace.TryResolveSelectedEigenpair().Value!;
                var vector = pair.Mode.RawEigenvector.ToArray();
                Require(await modes.CfsmEvidence.RefreshEvidenceAsync() &&
                    modes.CfsmEvidence.Decomposition?.OriginalModeNumbers.SequenceEqual(decomposition.OriginalModeNumbers) == true,
                    name + " 3D decomposition binding");
                bool isolated = decomposition.OriginalModeNumbers.Count == 1;
                Require(modes.CfsmEvidence.SelectComponentShape(CfsmModalGroup.Local) == isolated,
                    name + " component admission");
                modes.DeformationScale = 2.5;
                Require(workspace.TryResolveSelectedEigenpair().Value!.Mode.RawEigenvector.Span.SequenceEqual(vector) &&
                    modes.ActiveScene is { TriangleCount: > 0 } scene && scene.SelectionKey == key &&
                    scene.DisplayedComponentGroup == (isolated ? CfsmModalGroup.Local : null) &&
                    scene.Eigenpair.Mode.ModeIndex == number, name + " 3D component and source vector");

                stationResults.Add(new { number, decomposition.OriginalModeNumbers, decomposition.ClusterId,
                    Groups = decomposition.Contributions.Select(c => new { c.Group, c.ParticipationPercent, c.BasisRank }),
                    maxDifference, rootError, angle, evidence.RelativeReconstructionResidual, isolated });
            }

            if (referenceStation.GetProperty("members").GetArrayLength() > 1)
            {
                var point = result.Points[1];
                var cut = result with { Points = [result.Points[0],
                    point with { Modes = point.Modes.Where(m => m.ModeIndex != 2).ToArray() }] };
                var rejected = await core.DecomposeAsync(new(input, cut, 1, 1), default);
                Require(rejected.Status == CfsmDecompositionStatus.Unclassified && rejected.Evidence is null &&
                    rejected.Contributions.Count == 0 && rejected.Diagnostics.Single().Code == "CfsmBasis.Cluster", "Truncated cluster refused.");
            }

            Require(curves.TrySelectByOriginalIndices(0, 1), "Select the real 40 mm point.");
            var previousKey = workspace.ActiveSelection!;
            Require((await port.ReadAsync(previousKey, default)).Value?.Decomposition.Status == CfsmDecompositionStatus.Available,
                name + " 40 mm autonomous decomposition");
            var uncertified = result with { Points =
                [result.Points[0] with { BucklingStatus = FsmBucklingPointStatus.Uncertified }, result.Points[1]] };
            var rejectedPoint = await core.DecomposeAsync(new(input, uncertified, 0, 1), default);
            Require(rejectedPoint.Status == CfsmDecompositionStatus.Unclassified && rejectedPoint.Evidence is null &&
                rejectedPoint.Contributions.Count == 0 && rejectedPoint.Diagnostics.Single().Code == "CfsmBasis.Point",
                name + " uncertified point rejection");

            Require(curves.TrySelectByOriginalIndices(1, 1), name + " select first supported mode");
            var originalKey = workspace.ActiveSelection!;
            Require(!(await port.ReadAsync(previousKey, default)).IsSuccess, "An old selection was accepted.");
            var exampleFile = Path.Combine(examples, name + ".animusphere");
            Require((await workspace.SaveProjectAsync(exampleFile, false)).IsSuccess, name + " save fixture");
            const string reason = "Window acceptance fixture: observe the signed cFSM contribution.";
            Require(await curves.CfsmEvidence.RefreshEvidenceAsync() && await modes.CfsmEvidence.RefreshEvidenceAsync(),
                "Both panels are bound to the same selected mode.");
            var savedNote = await port.SaveManualAnnotationAsync(originalKey, CfsmManualJudgment.Unclassified, reason, default);
            Require(curves.CfsmEvidence.SavedManualAnnotation?.Reason == reason &&
                modes.CfsmEvidence.SavedManualAnnotation?.Reason == reason, "Annotation must sync to both panels.");
            Require(savedNote.IsSuccess && workspace.IsDirty, "Manual judgment does not mark the project dirty.");
            var savedTrial = Path.Combine(output, name + "-annotated.animusphere");
            Require((await workspace.SaveProjectAsync(savedTrial, false)).IsSuccess, "Annotated save");
            Require((await workspace.CloseProjectAsync()).IsSuccess && (await workspace.OpenProjectAsync(savedTrial)).IsSuccess,
                name + " annotated close/reopen");
            var reopened = workspace.ActiveSelection!;
            Require(reopened != originalKey && reopened.ResultDigestSha256 == originalKey.ResultDigestSha256
                && !((await port.ReadAsync(originalKey, default)).IsSuccess), "Old project version rejected.");
            var reopenedView = (await port.ReadAsync(reopened, default)).Value!;
            Require(reopenedView.ManualAnnotation?.Reason == reason &&
                reopenedView.Decomposition.Status == CfsmDecompositionStatus.Available &&
                workspace.ActiveResult?.SummaryClassificationStatus == ModeClassificationStatus.Unclassified,
                "Separate manual annotation and computed evidence restored.");
            Require(await curves.CfsmEvidence.RefreshEvidenceAsync(), "Curve cFSM evidence refresh after reopen.");
            var csv = curves.BuildCsv()!;
            var json = curves.BuildJson()!;
            using var exported = JsonDocument.Parse(json);
            var selected = exported.RootElement.GetProperty("cfsmSelection");
            Require(selected.GetProperty("manualAnnotation").GetProperty("Reason").GetString() == reason &&
                selected.GetProperty("computedEvidence").GetProperty("status").GetString() == "Available" &&
                csv.Contains("# cfsm_selection=", StringComparison.Ordinal) && csv.Contains(reason, StringComparison.Ordinal),
                "Export must include separate computed evidence and manual judgment.");
            File.WriteAllText(Path.Combine(output, name + "-curve.csv"), csv);
            File.WriteAllText(Path.Combine(output, name + "-curve.json"), json);
            editor.Section.ThicknessText = "0.81";
            Require(workspace.ActiveSelection is null && !workspace.HasCurrentUsableResult &&
                !(await port.ReadAsync(reopened, default)).IsSuccess, "Input changed but evidence remained current.");
            report.Add(new { name, length, stripsPerPlate, Modes = stationResults, Uncertified = rejectedPoint.Diagnostics[0].Code });
        }
        Require(report.Count == references.Length, "All independent fixtures must be evaluated.");
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Format(JsonElement value) => value.GetDouble().ToString("R", CultureInfo.InvariantCulture);

    private static string Describe(IEnumerable<Diagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Select(diagnostic => diagnostic.Code + ": " + diagnostic.Reason));

    private static void Require(bool condition, string description)
    {
        if (!condition)
            throw new InvalidDataException(description);
    }
}
