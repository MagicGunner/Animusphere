using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Modes;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class MeshEditorCheck
{
    internal static async Task<int> Run(string output, string legacy)
    {
        var services = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(services);
        services.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
        using var provider = services.BuildServiceProvider();
        var editor = provider.GetRequiredService<DesktopEditorViewModel>();
        var workspace = provider.GetRequiredService<IActiveProjectWorkspace>();
        var curves = provider.GetRequiredService<CurveWorkspaceViewModel>();
        var modes = provider.GetRequiredService<Mode3DViewModel>();
        var rows = new List<object>();

        async Task Open(string file) => Require((await workspace.OpenProjectAsync(file)).IsSuccess, "Open " + file);
        async Task Save(string file) => Require((await workspace.SaveProjectAsync(file, false)).IsSuccess, "Save " + file);
        SectionMesh Mesh() => editor.ActiveBuiltMesh ?? throw new InvalidDataException("No editor mesh");
        SectionRegionGroup Region(string id) => SectionMeshGrouping.FromMesh(Mesh()).Groups.Single(g => g.RegionId == id);
        void Adjust(string id, int delta) => editor.AdjustMeshSubdivision(Region(id).StripIds[0], delta);
        string FileFor(string name) => Path.Combine(output, name + ".animusphere");

        foreach (int thickness in new[] { 2, 4, 6 })
        {
            await Open(legacy);
            if (thickness != 4)
            {
                Require(editor.Section.ApplyStandardSt170(thickness * 10, 1, 2), "Set thickness");
                await Save(FileFor($"start-t{thickness}"));
            }
            else
            {
                Require(curves.TrySelectByOriginalIndices(2, 1) && modes.ActiveScene is { TriangleCount: > 0 },
                    "Legacy selected 3D mode");
            }

            editor.IsMeshEditing = true;
            var baseline = Mesh();
            long before = workspace.EditVersion;
            Adjust("flat-top", -1);
            Require(workspace.EditVersion == before && !editor.UndoMeshEditCommand.CanExecute(null) &&
                editor.MeshEditFeedback == editor.Labels.Text(EditorKeys.MeshMinimum), "Minimum");
            if (thickness == 4)
                Require(workspace.HasCurrentUsableResult && workspace.ActiveSelection is not null, "Rejected edit leaves current result selected");

            Adjust("flat-top", 1);
            Require(workspace.EditVersion == before + 1 && Region("flat-top").StripIds.Count == 2 &&
                Mesh().ContentHash != baseline.ContentHash && editor.InternalAnalysis.IsAdmissionAllowed,
                "Top-only candidate and admission");
            if (thickness == 4)
                Require(workspace.CurrentSnapshot.ResultStaleness == ResultStalenessState.StaleRequiresRecompute &&
                    !workspace.HasCurrentUsableResult && workspace.ActiveSelection is null &&
                    modes.ActiveScene is null && !curves.CanExport, "Result and selection invalidation");

            SectionMesh top = Mesh();
            foreach (string id in new[] { "flat-left", "flat-right", "flat-bottom", "corner-top-left" })
            {
                var previous = SectionMeshGrouping.FromMesh(Mesh()).Groups.ToDictionary(g => g.RegionId, g => g.StripIds.Count);
                Adjust(id, 1);
                var refined = Mesh();
                Require(!editor.InternalAnalysis.IsAdmissionAllowed && editor.InternalAnalysis.LiveAdmission?.Code == "K2.NotSupported",
                    "Out-of-domain candidate " + id);
                Require(SectionMeshGrouping.FromMesh(refined).Groups.All(g =>
                    g.StripIds.Count == previous[g.RegionId] + (g.RegionId == id ? 1 : 0)), "Independent grouping " + id);
                Require(refined.Nodes.Select(n => (n.XMm, n.ZMm)).Distinct().Count() == refined.Nodes.Count &&
                    refined.Nodes.All(n => refined.Strips.Count(s => s.StartNodeId == n.Id || s.EndNodeId == n.Id) == 2),
                    "Closed-loop shared interfaces " + id);
                Adjust(id, -1);
                Require(Mesh().ContentHash == top.ContentHash, "Reversible subdivision " + id);
            }

            editor.RestoreMeshDefaultsCommand.Execute(null);
            Require(Mesh().ContentHash == baseline.ContentHash && editor.Section.RegionSubdivisions is null, "Restore preset defaults");
            editor.UndoMeshEditCommand.Execute(null);
            Require(Mesh().ContentHash == top.ContentHash, "Undo defaults");
            editor.RedoMeshEditCommand.Execute(null);
            Require(Mesh().ContentHash == baseline.ContentHash, "Redo defaults");
            editor.UndoMeshEditCommand.Execute(null);
            Adjust("flat-bottom", 1);
            SectionMesh outside = Mesh();
            var path = FileFor($"outside-t{thickness}");
            await Save(path);
            await Open(path);
            Require(Mesh().ContentHash == outside.ContentHash && Region("flat-bottom").StripIds.Count == 2 &&
                Region("flat-top").StripIds.Count == 2 && !editor.InternalAnalysis.IsAdmissionAllowed && !editor.IsMeshEditing,
                "Reopen domain-external draft");
            editor.IsMeshEditing = true;
            Require(!editor.UndoMeshEditCommand.CanExecute(null) && !editor.RedoMeshEditCommand.CanExecute(null), "Project history reset");
            rows.Add(new { thickness, baseline = baseline.ContentHash, refined = top.ContentHash, outside = outside.ContentHash });
        }

        await Open(legacy);
        Require(editor.Section.ApplyStandardSt170(40, 5, 10), "240-order geometry");
        await Save(FileFor("budget-240"));
        editor.IsMeshEditing = true;
        long atLimit = workspace.EditVersion;
        string? limitHash = Mesh().ContentHash;
        Adjust("flat-top", 1);
        Require(workspace.EditVersion == atLimit && Mesh().ContentHash == limitHash &&
            !editor.UndoMeshEditCommand.CanExecute(null) && editor.MeshEditFeedback?.Contains("244") == true, "240 to 244 rejected");

        Require(editor.Section.ApplyStandardSt170(40, 8, 8), "Historical 8/8");
        await Save(FileFor("legacy-256"));
        Adjust("flat-top", -1);
        string? reduced = Mesh().ContentHash;
        Require(Region("flat-top").StripIds.Count == 7, "Historical over-limit mesh can decrease");
        atLimit = workspace.EditVersion;
        editor.UndoMeshEditCommand.Execute(null);
        Require(Mesh().ContentHash == reduced && workspace.EditVersion == atLimit &&
            editor.UndoMeshEditCommand.CanExecute(null) && !editor.RedoMeshEditCommand.CanExecute(null),
            "Over-budget undo preserves history");
        editor.RestoreMeshDefaultsCommand.Execute(null);
        Require(Mesh().ContentHash == reduced && workspace.EditVersion == atLimit &&
            editor.MeshEditFeedback == editor.Labels.Format(EditorKeys.MeshDefaultOverBudget, 252, 256, 240), "Over-budget defaults are rejected");

        editor.SetSectionMode(SectionEditorMode.CustomSection);
        editor.CustomSection.LoadClosedBoxStarter();
        editor.IsMeshEditing = true;
        int first = editor.CustomSection.Strips[0].StripId;
        long customVersion = workspace.EditVersion;
        editor.AdjustMeshSubdivision(first, 1);
        string? customHash = Mesh().ContentHash;
        Require(editor.CustomSection.Strips.Count(p => p.Subdivisions == 2) == 1 &&
            workspace.EditVersion == customVersion + 1, "One custom plate and one draft change");
        editor.RestoreMeshDefaultsCommand.Execute(null);
        Require(editor.CustomSection.Strips.All(p => p.Subdivisions == 1), "Custom default one");
        editor.UndoMeshEditCommand.Execute(null);
        Require(Mesh().ContentHash == customHash, "Undo custom defaults");
        string custom = FileFor("custom");
        await Save(custom);
        await Open(custom);
        Require(editor.IsCustomSectionMode && Mesh().ContentHash == customHash &&
            editor.CustomSection.Strips[0].Subdivisions == 2, "Custom subdivision persisted");

        await File.WriteAllTextAsync(Path.Combine(output, "editor-check.json"),
            JsonSerializer.Serialize(new { rows, budget = "Passed", staleSelection = "Passed", custom = customHash },
                new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static void Require(bool passed, string reason)
    {
        if (!passed) throw new InvalidDataException(reason);
    }
}
