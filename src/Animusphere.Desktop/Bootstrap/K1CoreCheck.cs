using System.Runtime.InteropServices;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class K1CoreCheck
{
    public static int Run(string output) => RunAsync(Path.GetFullPath(output)).GetAwaiter().GetResult();

    private static async Task<int> RunAsync(string output)
    {
        Directory.CreateDirectory(output);
        var checks = new List<string>();
        try
        {
            var steel = MaterialDefinition.CreateDefaultSteel();
            SectionMesh open = Build(SectionDefinition.FromPreset("channel", "Channel",
                new ChannelSectionParameters(100, 40, 2, steel.Id)));
            Require(open.TopologyKind == SectionTopologyKind.Open, "open preset");
            SectionMesh closed = Build(SectionDefinition.FromPreset("tube", "Rectangular tube",
                new RectangularTubeSectionParameters(120, 80, 3, steel.Id)));
            Require(closed.TopologyKind == SectionTopologyKind.ClosedSingleLoop, "closed preset");

            SectionNode[] joints = [new(10, 0, 0, new NodeDofFlags(false, true, true, true)), new(20, 30, 0), new(30, 15, 20)];
            SectionPlate[] plates = [new(100, 10, 20, 2, steel.Id, 3), new(200, 20, 30, 2, steel.Id, 2), new(300, 30, 10, 2, steel.Id, 2)];
            SectionMesh original = Build(Definition(plates));
            Require(original.Nodes.Count == 7 && original.Strips.Count == 7 &&
                original.Nodes.Any(node => node.XMm == 10 && node.ZMm == 0), "custom plate subdivision");
            OperationResult<SectionMesh> invalid = SectionMeshBuilder.BuildMesh(Definition([plates[0] with { ThicknessMm = 0 }, plates[1], plates[2]]));
            Require(!invalid.IsSuccess && invalid.Diagnostics.Any(d => d.Code == GeometryDiagnosticCodes.InvalidWallThickness), "invalid plate diagnostic");

            var storage = new ProjectStoragePort(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
            EditorDraftSnapshot presetDraft = EditorDraftSnapshot.CreateCanonicalDefault();
            var raw = new CustomPlateDraft(true, "10 0 0\n20 30 0\n30 15 20", "100 10 20 2 3\n200 20 30 2 2\n300 30 10 2 2",
                SectionTopologyKind.ClosedSingleLoop);
            EditorDraftSnapshot customDraft = presetDraft with { CustomPlates = raw };
            AnalysisInput analysis = Freeze(original, steel);
            LoadedProjectPackage loaded = await SaveOpen("custom", customDraft, analysis);
            Require(loaded.Manifest.PackageSchemaVersion == "1.1.0" && loaded.EditorDraft?.CustomPlates == raw, "custom editable draft round trip");
            Require(loaded.AnalysisInput is { } restored &&
                restored.Mesh.ContentHash == original.ContentHash &&
                restored.Mesh.Nodes.SequenceEqual(original.Nodes) && restored.Mesh.Strips.SequenceEqual(original.Strips) &&
                restored.Material.Id == steel.Id && restored.Material.ExMpa == 210000 &&
                restored.MemberAnalysis is { MemberLengthMm: 3000, EndCondition: EndConditionKind.SimplySupportedClamped },
                "frozen mesh, material and member boundary round trip");

            LoadedProjectPackage legacy = await SaveOpen("preset", presetDraft, Freeze(open, steel));
            Require(legacy.Manifest.PackageSchemaVersion == "1.0.0" && legacy.EditorDraft?.CustomPlates is null, "preset project format compatibility");
            CustomPlateDraft incomplete = raw with { PlateRowsText = "100 10 " };
            LoadedProjectPackage draftOnly = await SaveOpen("incomplete", customDraft with { CustomPlates = incomplete }, null);
            Require(draftOnly.AnalysisInput is null && draftOnly.EditorDraft?.CustomPlates == incomplete, "incomplete custom draft round trip");

            string originalHash = ProjectPackageWriter.ComputeCanonicalHash(analysis);
            SectionMesh thickerMesh = Build(Definition([plates[0] with { ThicknessMm = 3 }, plates[1], plates[2]]));
            AnalysisInput thicker = Freeze(thickerMesh, steel);
            var changedSteel = MaterialDefinition.CreateIsotropic(steel.Id, steel.Name, 205000, 0.3, "K1 check");
            Require(thickerMesh.ContentHash != original.ContentHash &&
                ProjectPackageWriter.ComputeCanonicalHash(thicker) != originalHash &&
                ProjectPackageWriter.ComputeCanonicalHash(Freeze(original, changedSteel)) != originalHash, "material and thickness invalidate input identity");

            var priorResult = new WorkspaceResultDescriptor("k1-identity-witness",
                new ResultProvenanceDescriptor(ResultSourceKind.Synthetic, "k1", "triangle", new string('a', 64),
                    "N, mm, MPa", isReadOnlyReference: false, isSyntheticDevelopmentOnly: true),
                0, ResultStalenessState.Current, ModeClassificationStatus.NotRun, "Synthetic staleness witness",
                boundInputHash: originalHash, boundMeshHash: original.ContentHash, resultSectionMesh: original);
            LoadedProjectPackage stale = await SaveOpen("stale", customDraft with
            {
                CustomPlates = raw with { PlateRowsText = raw.PlateRowsText.Replace("10 20 2 3", "10 20 3 3", StringComparison.Ordinal) }
            }, thicker, priorResult);
            Require(stale.LoadedResult?.StalenessState == ResultStalenessState.StaleRequiresRecompute, "prior result remains stale after reopen");

            using ServiceProvider services = DesktopCompositionRoot.BuildServiceProvider();
            var editor = services.GetRequiredService<DesktopEditorViewModel>();
            bool editorAvailable = EditorDraftSnapshot.GetCustomPlateEditor(editor) is not null;
            if (editorAvailable)
            {
                customDraft.ApplyTo(editor);
                Require(EditorDraftSnapshot.Capture(editor).CustomPlates == raw, "editor draft apply and recapture");
                presetDraft.ApplyTo(editor);
                Require(EditorDraftSnapshot.Capture(editor).CustomPlates?.IsSelected != true, "editor reset clears custom mode");
            }

            await WriteReport(output, checks, editorAvailable ? "Connected" : "Blocked", null);
            return 0;

            SectionDefinition Definition(SectionPlate[] rows) => SectionDefinition.FromCustomPlates(
                "triangle", "Triangular section", new CustomPlateLayout(joints, rows, SectionTopologyKind.ClosedSingleLoop));

            async Task<LoadedProjectPackage> SaveOpen(
                string name, EditorDraftSnapshot draft, AnalysisInput? input, WorkspaceResultDescriptor? result = null)
            {
                string path = Path.Combine(output, name + ProjectPackageFormat.FileExtension);
                var save = await storage.SaveAsync(new SaveProjectRequest(
                    Guid.NewGuid(), name, path, draft, input, null, result, null, OverwriteExisting: false));
                if (!save.IsSuccess)
                    throw new InvalidOperationException(string.Join("; ", save.Diagnostics.Select(d => d.Reason)));
                var reopen = await storage.OpenAsync(path);
                return reopen.IsSuccess ? reopen.Value! :
                    throw new InvalidOperationException(string.Join("; ", reopen.Diagnostics.Select(d => d.Reason)));
            }
        }
        catch (Exception ex)
        {
            await WriteReport(output, checks, "NotRun", ex.Message);
            return 1;
        }

        void Require(bool condition, string name)
        {
            if (!condition)
                throw new InvalidOperationException($"K1 check failed: {name}");
            checks.Add(name);
        }
    }

    private static SectionMesh Build(SectionDefinition definition)
    {
        var result = SectionMeshBuilder.BuildMesh(definition);
        return result.IsSuccess ? result.Value! :
            throw new InvalidOperationException(string.Join("; ", result.Diagnostics.Select(d => d.Reason)));
    }

    private static AnalysisInput Freeze(SectionMesh mesh, MaterialDefinition material) =>
        AnalysisInput.CreateMemberAnalysis("K1-CHECK", CaseOriginKind.Derived, material, mesh,
            LoadingDefinition.FromCentroidalResultants("axial", new CentroidalLoadingInput(1, 0, 0), "K1 check"),
            new MemberAnalysisSpecification(3000, EndConditionKind.SimplySupportedClamped, [1, 2]));

    private static Task WriteReport(string output, IReadOnlyList<string> passed, string customEditor, string? error) =>
        File.WriteAllTextAsync(Path.Combine(output, "k1-core-check.json"), JsonSerializer.Serialize(new
        {
            platform = RuntimeInformation.OSDescription,
            architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            passed,
            customEditor,
            error
        }, new JsonSerializerOptions { WriteIndented = true }));
}
