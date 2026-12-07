using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

public sealed class RecentProjectsStoreTests
{
    [Fact]
    public async Task RecentProjects_OrdersNewestFirstDeduplicatesAndCapsToMaxRecentCount()
    {
        using var dir = new TempDir();
        var clock = new SteppingTimeProvider(new DateTimeOffset(2026, 12, 6, 8, 0, 0, TimeSpan.Zero));
        var port = new ProjectStoragePort(dir.Options(o => o with { MaxRecentCount = 3, TimeProvider = clock }));
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();

        string p1 = dir.File("p1.animusphere");
        string p2 = dir.File("p2.animusphere");
        string p3 = dir.File("p3.animusphere");
        string p4 = dir.File("p4.animusphere");

        await SaveNamed(port, p1, "Project 1", draft, frozen);
        clock.Advance(TimeSpan.FromMinutes(1));
        await SaveNamed(port, p2, "Project 2", draft, frozen);
        clock.Advance(TimeSpan.FromMinutes(1));
        await SaveNamed(port, p3, "Project 3", draft, frozen);
        clock.Advance(TimeSpan.FromMinutes(1));
        await SaveNamed(port, p4, "Project 4", draft, frozen);

        // MaxRecentCount == 3 trims p1.
        OperationResult<IReadOnlyList<RecentProjectEntry>> recent = await port.GetRecentProjectsAsync();
        Assert.True(recent.IsSuccess);
        Assert.Equal([p4, p3, p2], recent.Value!.Select(e => e.FilePath).ToArray());

        // Re-opening p2 moves it to the top and deduplicates (case-insensitive on Windows).
        clock.Advance(TimeSpan.FromMinutes(5));
        string p2AltCase = OperatingSystem.IsWindows() ? dir.File("P2.ANIMUSPHERE") : p2;
        OperationResult<LoadedProjectPackage> open = await port.OpenAsync(p2AltCase);
        Assert.True(open.IsSuccess);

        OperationResult<IReadOnlyList<RecentProjectEntry>> afterOpen = await port.GetRecentProjectsAsync();
        Assert.True(afterOpen.IsSuccess);
        Assert.Equal(3, afterOpen.Value!.Count);
        Assert.True(ProjectPathGuard.PathComparer.Equals(p2, afterOpen.Value[0].FilePath));
        Assert.Equal(clock.GetUtcNow(), afterOpen.Value[0].LastOpenedUtc);
    }

    [Fact]
    public async Task RecentProjects_HidesMissingFilesWithDiagnosticWithoutDeletingAndRestoresWhenBack()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();

        string p1 = dir.File("offline.animusphere");
        string p2 = dir.File("online.animusphere");
        await SaveNamed(port, p1, "Offline Project", draft, frozen);
        await SaveNamed(port, p2, "Online Project", draft, frozen);

        byte[] backup = await File.ReadAllBytesAsync(p1);
        File.Delete(p1);

        OperationResult<IReadOnlyList<RecentProjectEntry>> hidden = await port.GetRecentProjectsAsync();
        Assert.True(hidden.IsSuccess);
        Assert.Single(hidden.Value!);
        Assert.Equal(p2, hidden.Value![0].FilePath);
        Assert.Contains(hidden.Diagnostics, d => d.Code == StorageDiagnosticCodes.RecentEntryMissing);

        // File comes back (e.g., removable drive reconnected) -> visible again.
        await File.WriteAllBytesAsync(p1, backup);
        OperationResult<IReadOnlyList<RecentProjectEntry>> restored = await port.GetRecentProjectsAsync();
        Assert.True(restored.IsSuccess);
        Assert.Equal(2, restored.Value!.Count);
        Assert.Empty(restored.Diagnostics);
    }

    [Fact]
    public async Task RecentProjects_CorruptOrWrongVersionOrOversizedList_IgnoredGracefullyWithWarning()
    {
        using var dir = new TempDir();
        ProjectStorageOptions options = dir.Options(o => o with
        {
            Limits = new ProjectPackageLimits { MaxRecentFileBytes = 256 }
        });
        Directory.CreateDirectory(options.RecentFilesDirectory);
        string listPath = Path.Combine(options.RecentFilesDirectory, ProjectStorageOptions.RecentFileName);
        var port = new ProjectStoragePort(options);

        // 1. Corrupt JSON
        await File.WriteAllTextAsync(listPath, "{not-valid-json");
        OperationResult<IReadOnlyList<RecentProjectEntry>> r1 = await port.GetRecentProjectsAsync();
        Assert.True(r1.IsSuccess);
        Assert.Empty(r1.Value!);
        Assert.Contains(r1.Diagnostics, d => d.Code == StorageDiagnosticCodes.RecentListCorrupt);

        // 2. Unknown version
        await File.WriteAllTextAsync(listPath, """{"Version":99,"Entries":[]}""");
        OperationResult<IReadOnlyList<RecentProjectEntry>> r2 = await port.GetRecentProjectsAsync();
        Assert.True(r2.IsSuccess);
        Assert.Empty(r2.Value!);
        Assert.Contains(r2.Diagnostics, d => d.Code == StorageDiagnosticCodes.RecentListCorrupt);

        // 3. Oversized list
        await File.WriteAllTextAsync(listPath, new string(' ', 512));
        OperationResult<IReadOnlyList<RecentProjectEntry>> r3 = await port.GetRecentProjectsAsync();
        Assert.True(r3.IsSuccess);
        Assert.Empty(r3.Value!);
        Assert.Contains(r3.Diagnostics, d => d.Code == StorageDiagnosticCodes.RecentListCorrupt);
    }

    [Fact]
    public async Task RecentProjects_RemoveClearAndCancel_WorkCleanly()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();

        string p1 = dir.File("a.animusphere");
        string p2 = dir.File("b.animusphere");
        await SaveNamed(port, p1, "A", draft, frozen);
        await SaveNamed(port, p2, "B", draft, frozen);

        OperationResult<IReadOnlyList<RecentProjectEntry>> afterRemove = await port.RemoveRecentProjectAsync(p1);
        Assert.True(afterRemove.IsSuccess);
        Assert.Single(afterRemove.Value!);
        Assert.Equal(p2, afterRemove.Value![0].FilePath);

        OperationResult<IReadOnlyList<RecentProjectEntry>> afterClear = await port.ClearRecentProjectsAsync();
        Assert.True(afterClear.IsSuccess);
        Assert.Empty(afterClear.Value!);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Equal(ExecutionStatus.Cancelled, (await port.GetRecentProjectsAsync(cts.Token)).Status);
        Assert.Equal(ExecutionStatus.Cancelled, (await port.RemoveRecentProjectAsync(p2, cts.Token)).Status);
        Assert.Equal(ExecutionStatus.Cancelled, (await port.ClearRecentProjectsAsync(cts.Token)).Status);
    }

    [Fact]
    public async Task SaveAsync_WhenRecentDirectoryIsUnwritable_StillSucceedsWithWarning()
    {
        using var dir = new TempDir();
        // Point RecentFilesDirectory at an existing regular file so Directory.CreateDirectory fails.
        string blockerFile = dir.File("not-a-directory.txt");
        await File.WriteAllTextAsync(blockerFile, "blocker");

        var port = new ProjectStoragePort(new ProjectStorageOptions { RecentFilesDirectory = blockerFile });
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        string path = dir.File("still-saves.animusphere");

        OperationResult<SavedProjectReceipt> save = await port.SaveAsync(Fixtures.Request(path, draft, frozen));
        Assert.True(save.IsSuccess);
        Assert.True(File.Exists(path));
        Assert.Contains(save.Diagnostics, d => d.Code == StorageDiagnosticCodes.RecentListWriteFailed);
    }

    private static async Task SaveNamed(
        ProjectStoragePort port,
        string path,
        string name,
        EditorDraftSnapshot draft,
        FrozenEditorInputSnapshot frozen)
    {
        SaveProjectRequest req = Fixtures.Request(path, draft, frozen) with { ProjectName = name };
        OperationResult<SavedProjectReceipt> res = await port.SaveAsync(req);
        Assert.True(res.IsSuccess, string.Join("; ", res.Diagnostics.Select(d => d.Reason)));
    }
}
