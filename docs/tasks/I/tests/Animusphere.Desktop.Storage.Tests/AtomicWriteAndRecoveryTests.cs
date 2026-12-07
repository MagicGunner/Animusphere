using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

public sealed class AtomicWriteAndRecoveryTests
{
    [Fact]
    public async Task SaveAsync_WhenTargetExistsAndOverwriteFalse_RejectsAndLeavesOriginalUntouched()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        string path = dir.File("existing.animusphere");

        OperationResult<SavedProjectReceipt> first = await port.SaveAsync(Fixtures.Request(path, draft, frozen, overwrite: false));
        Assert.True(first.IsSuccess);
        byte[] originalBytes = await File.ReadAllBytesAsync(path);

        EditorDraftSnapshot modifiedDraft = draft with { CaseId = "MODIFIED-CASE" };
        OperationResult<SavedProjectReceipt> second = await port.SaveAsync(
            Fixtures.Request(path, modifiedDraft, frozen: null, overwrite: false));

        Assert.False(second.IsSuccess);
        Assert.Contains(second.Diagnostics, d => d.Code == StorageDiagnosticCodes.OverwriteNotConfirmed);
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path));
        AssertNoTempFiles(dir.Path);
    }

    [Fact]
    public async Task SaveAsync_WhenOverwriteConfirmed_AtomicallyReplacesAndLeavesNoTempFiles()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        string path = dir.File("replace.animusphere");

        Assert.True((await port.SaveAsync(Fixtures.Request(path, draft, frozen, overwrite: false))).IsSuccess);

        EditorDraftSnapshot updated = draft with { CaseId = "UPDATED-CASE" };
        OperationResult<SavedProjectReceipt> replaced = await port.SaveAsync(
            Fixtures.Request(path, updated, frozen: null, overwrite: true));

        Assert.True(replaced.IsSuccess, string.Join("; ", replaced.Diagnostics.Select(d => d.Reason)));
        AssertNoTempFiles(dir.Path);

        OperationResult<LoadedProjectPackage> reopened = await port.OpenAsync(path);
        Assert.True(reopened.IsSuccess);
        Assert.Equal("UPDATED-CASE", reopened.Value!.EditorDraft!.CaseId);
    }

    [Fact]
    public async Task SaveAsync_WhenRequestValidationFailsOrCancelled_LeavesOriginalFileUntouched()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        string path = dir.File("protected.animusphere");

        Assert.True((await port.SaveAsync(Fixtures.Request(path, draft, frozen, overwrite: false))).IsSuccess);
        byte[] originalBytes = await File.ReadAllBytesAsync(path);

        // 1. Invalid save request (empty project name)
        var badName = Fixtures.Request(path, draft, frozen, overwrite: true) with { ProjectName = "   " };
        OperationResult<SavedProjectReceipt> badResult = await port.SaveAsync(badName);
        Assert.False(badResult.IsSuccess);
        Assert.Contains(badResult.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path));

        // 2. Cancelled token
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        OperationResult<SavedProjectReceipt> cancelled = await port.SaveAsync(
            Fixtures.Request(path, draft, frozen, overwrite: true), cts.Token);
        Assert.Equal(ExecutionStatus.Cancelled, cancelled.Status);
        Assert.Contains(cancelled.Diagnostics, d => d.Code == StorageDiagnosticCodes.Cancelled);
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path));
        AssertNoTempFiles(dir.Path);
    }

    [Fact]
    public async Task SaveAsync_WhenTargetIsLocked_FailsWithWriteFailedAndPreservesOriginalAndCleansTemp()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        string path = dir.File("locked.animusphere");

        Assert.True((await port.SaveAsync(Fixtures.Request(path, draft, frozen, overwrite: false))).IsSuccess);
        byte[] originalBytes = await File.ReadAllBytesAsync(path);

        // Hold an exclusive handle so atomic File.Replace fails on Windows.
        using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            OperationResult<SavedProjectReceipt> failed = await port.SaveAsync(
                Fixtures.Request(path, draft with { CaseId = "LOCKED-EDIT" }, frozen: null, overwrite: true));

            Assert.False(failed.IsSuccess);
            Assert.Contains(failed.Diagnostics, d => d.Code == StorageDiagnosticCodes.WriteFailed);
        }

        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path));
        AssertNoTempFiles(dir.Path);

        // Original package still opens cleanly after failed atomic replacement.
        OperationResult<LoadedProjectPackage> reopened = await port.OpenAsync(path);
        Assert.True(reopened.IsSuccess);
        Assert.Equal(draft.CaseId, reopened.Value!.EditorDraft!.CaseId);
    }

    [Fact]
    public async Task CrashRecovery_LeftoverTempFileDoesNotAffectOpenOrNextAtomicSave()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        string path = dir.File("crash-recovery.animusphere");

        Assert.True((await port.SaveAsync(Fixtures.Request(path, draft, frozen, overwrite: false))).IsSuccess);

        // Simulate an interrupted prior write leaving behind a truncated dot-prefixed temp file.
        string orphanTemp = Path.Combine(dir.Path, ".crash-recovery.animusphere.tmp-deadbeef0000");
        await File.WriteAllBytesAsync(orphanTemp, [0x50, 0x4B, 0x03, 0x04, 0x00]);

        OperationResult<LoadedProjectPackage> open = await port.OpenAsync(path);
        Assert.True(open.IsSuccess);

        OperationResult<SavedProjectReceipt> nextSave = await port.SaveAsync(
            Fixtures.Request(path, draft with { CaseId = "POST-CRASH" }, frozen: null, overwrite: true));
        Assert.True(nextSave.IsSuccess);

        OperationResult<LoadedProjectPackage> reopened = await port.OpenAsync(path);
        Assert.True(reopened.IsSuccess);
        Assert.Equal("POST-CRASH", reopened.Value!.EditorDraft!.CaseId);
    }

    [Fact]
    public async Task EvaluateSaveTarget_ReportsExistenceMissingDirectoryAndInvalidPaths()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        string newFile = dir.File("brand-new.animusphere");

        OperationResult<SaveTargetEvaluation> before = port.EvaluateSaveTarget(newFile);
        Assert.True(before.IsSuccess);
        Assert.False(before.Value!.Exists);
        Assert.Equal(newFile, before.Value.FullPath);

        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        Assert.True((await port.SaveAsync(Fixtures.Request(newFile, draft, frozen))).IsSuccess);

        OperationResult<SaveTargetEvaluation> after = port.EvaluateSaveTarget(newFile);
        Assert.True(after.IsSuccess);
        Assert.True(after.Value!.Exists);

        OperationResult<SaveTargetEvaluation> missingDir = port.EvaluateSaveTarget(Path.Combine(dir.Path, "nope", "a.animusphere"));
        Assert.False(missingDir.IsSuccess);
        Assert.Contains(missingDir.Diagnostics, d => d.Code == StorageDiagnosticCodes.PathDirectoryMissing);

        OperationResult<SaveTargetEvaluation> badExt = port.EvaluateSaveTarget(dir.File("bad.json"));
        Assert.False(badExt.IsSuccess);
        Assert.Contains(badExt.Diagnostics, d => d.Code == StorageDiagnosticCodes.PathExtensionInvalid);
    }

    private static void AssertNoTempFiles(string directory)
    {
        string[] leftovers = Directory.GetFiles(directory, "*.tmp-*");
        Assert.Empty(leftovers);
    }
}
