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

            var collection = new ServiceCollection();
            DesktopCompositionRoot.ConfigureServices(collection);
            collection.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "editor-recent") });
            using ServiceProvider services = collection.BuildServiceProvider();
            var editor = services.GetRequiredService<DesktopEditorViewModel>();
            var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
            editor.SetSectionMode(SectionEditorMode.OpenPreset);
            string? presetHash = editor.ActiveBuiltMesh?.ContentHash;
            editor.Section.ThicknessText = "2.75";
            Require(editor.ActiveBuiltMesh is { TopologyKind: SectionTopologyKind.Open } changedPreset &&
                changedPreset.ContentHash != presetHash, "open preset thickness refreshes the live Core mesh");
            editor.SetSectionMode(SectionEditorMode.ClosedPreset);
            Require(editor.ActiveBuiltMesh?.TopologyKind == SectionTopologyKind.ClosedSingleLoop,
                "closed preset uses the actual Core mesh");

            editor.SetSectionMode(SectionEditorMode.CustomSection);
            editor.CustomSection.LoadClosedBoxStarter();
            var first = editor.CustomSection.Strips[0];
            editor.CustomSection.SelectedStrip = first;
            editor.CustomSection.SubdivideCountText = "3";
            int coarseCount = editor.CustomSection.Strips.Count;
            editor.CustomSection.SubdivideSelectedStripCommand.Execute(null);
            first.ThicknessMmText = "3.25";
            editor.Material.YoungsModulusText = "205000";
            Require(editor.ActiveBuiltMesh is { SourceKind: SectionGeometrySourceKind.CustomPlateLayout } mesh &&
                mesh.Strips.Count == coarseCount + 2 && mesh.Strips.Any(p => p.ThicknessMm == 3.25) &&
                workspace.CurrentSnapshot.CurrentMeshHash == mesh.ContentHash &&
                editor.ActiveTopologyReport is { HasErrors: false } && workspace.IsDirty,
                "custom plate input, subdivision and topology use Core and dirty the project");
            var captured = editor.CaptureCustomPlateDraft();
            string? editorHash = editor.ValidateAndFreeze().FrozenSnapshot?.CanonicalInputHash;
            string project = Path.Combine(output, "integrated-editor.animusphere");
            Require(editorHash is not null && (await workspace.SaveProjectAsync(project, overwriteExisting: false)).IsSuccess &&
                !workspace.IsDirty, "save integrated workspace");
            Require((await workspace.CloseProjectAsync()).IsSuccess && !editor.IsCustomSectionMode &&
                (await workspace.OpenProjectAsync(project)).IsSuccess &&
                editor.IsCustomSectionMode && editor.CaptureCustomPlateDraft() == captured &&
                editor.ValidateAndFreeze().FrozenSnapshot?.CanonicalInputHash == editorHash,
                "close and reopen editable plates, subdivision and material with identical input");

            editor.CustomSection.Strips[0].ThicknessMmText = "-";
            Require(editor.ActiveBuiltMesh is null && workspace.CurrentSnapshot.CurrentMeshHash is null &&
                editor.ValidationSummary.ErrorCount > 0 && workspace.IsDirty,
                "invalid edit removes Core preview and reports a diagnostic");
            Require(!(await workspace.SaveProjectAsync(project, overwriteExisting: false)).IsSuccess && workspace.IsDirty,
                "failed save preserves the current edited workspace");
            string invalidProject = Path.Combine(output, "integrated-incomplete.animusphere");
            Require((await workspace.SaveProjectAsync(invalidProject, overwriteExisting: false)).IsSuccess &&
                (await workspace.CloseProjectAsync()).IsSuccess &&
                (await workspace.OpenProjectAsync(invalidProject)).IsSuccess &&
                editor.CustomSection.Strips[0].ThicknessMmText == "-" && editor.ActiveBuiltMesh is null,
                "incomplete raw draft reopens with its diagnostic");
            Require(!editor.IsSolverExecutionUnlocked, "K1 editor solver stays locked");
            await WriteReport(output, checks, "Connected", null);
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
