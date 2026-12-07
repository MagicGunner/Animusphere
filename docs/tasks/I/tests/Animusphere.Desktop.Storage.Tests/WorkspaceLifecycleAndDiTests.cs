using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Export;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

public sealed class WorkspaceLifecycleAndDiTests
{
    [Fact]
    public async Task ActiveWorkspace_SaveReopenSelectResolveEditStaleResave_EndToEndFlow()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        var prompt = new ScriptedDirtyPrompt(DirtyProjectDecision.Cancel);
        using ActiveProjectWorkspace workspace = CreateWorkspace(port, prompt);

        // 1. Edit default project -> IsDirty becomes true
        workspace.Editor.CaseId = "I-FLOW-001";
        Assert.True(workspace.IsDirty);

        FrozenEditorInputSnapshot frozen = workspace.Editor.ValidateAndFreeze().FrozenSnapshot!;
        WorkspaceResultDescriptor attached = Fixtures.Result(frozen);
        OperationResult<WorkspaceResultDescriptor> attachRes = workspace.AttachResultForCurrentProject(attached);
        Assert.True(attachRes.IsSuccess);

        ModeSelectionKey key = Fixtures.Selection(lengthIndex: 0, mode: 2, version: workspace.EditVersion);
        OperationResult<ModeSelectionKey> selRes = workspace.TrySelectMode(key);
        Assert.True(selRes.IsSuccess, string.Join("; ", selRes.Diagnostics.Select(d => d.Reason)));

        // 2. Save -> IsDirty becomes false
        string path = dir.File("workspace-flow.animusphere");
        ProjectTransitionResult saveRes = await workspace.SaveProjectAsync(path, overwriteExisting: false);
        Assert.True(saveRes.IsSuccess, string.Join("; ", saveRes.Diagnostics.Select(d => d.Reason)));
        Assert.False(workspace.IsDirty);
        Assert.Equal(path, workspace.CurrentSnapshot.ProjectFilePath);

        // 3. Open in a brand-new workspace -> restores draft, hash, result, selection & exact eigenvector!
        using ActiveProjectWorkspace reopened = CreateWorkspace(port, prompt);
        ProjectTransitionResult openRes = await reopened.OpenProjectAsync(path);
        Assert.True(openRes.IsSuccess, string.Join("; ", openRes.Diagnostics.Select(d => d.Reason)));
        Assert.False(reopened.IsDirty);
        Assert.Equal("I-FLOW-001", reopened.Editor.CaseId);
        Assert.Equal(frozen.CanonicalInputHash, reopened.CurrentSnapshot.CurrentInputHash);
        Assert.Equal(ResultStalenessState.Current, reopened.CurrentSnapshot.ResultStaleness);
        Assert.NotNull(reopened.ActiveSelection);

        OperationResult<ResolvedEigenpair> resolved = reopened.TryResolveSelectedEigenpair();
        Assert.True(resolved.IsSuccess, string.Join("; ", resolved.Diagnostics.Select(d => d.Reason)));
        ReadOnlySpan<double> expectedVec = attached.AnalysisResult!.Points[0].Modes[1].RawEigenvector.Span;
        ReadOnlySpan<double> actualVec = resolved.Value!.Mode.RawEigenvector.Span;
        Assert.Equal(expectedVec.Length, actualVec.Length);
        for (int i = 0; i < expectedVec.Length; i++)
        {
            Assert.Equal(
                BitConverter.DoubleToInt64Bits(expectedVec[i]),
                BitConverter.DoubleToInt64Bits(actualVec[i]));
        }

        // 4. Edit parameter -> result becomes Stale, selection cleared, IsDirty true, selection blocked
        reopened.Editor.Section.ThicknessText = "5";
        Assert.True(reopened.IsDirty);
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, reopened.CurrentSnapshot.ResultStaleness);
        Assert.Null(reopened.ActiveSelection);
        Assert.False(reopened.HasCurrentUsableResult);

        ModeSelectionKey staleAttempt = Fixtures.Selection(lengthIndex: 0, mode: 2, version: reopened.EditVersion);
        OperationResult<ModeSelectionKey> blocked = reopened.TrySelectMode(staleAttempt);
        Assert.False(blocked.IsSuccess);
        Assert.Contains(blocked.Diagnostics, d => d.Code == WorkspaceDiagnosticCodes.SelectionResultStale);

        // 5. Save stale project & reopen -> staleness persists and selection remains blocked
        string stalePath = dir.File("workspace-stale.animusphere");
        ProjectTransitionResult saveStale = await reopened.SaveProjectAsync(stalePath, overwriteExisting: false);
        Assert.True(saveStale.IsSuccess, string.Join("; ", saveStale.Diagnostics.Select(d => d.Reason)));

        using ActiveProjectWorkspace reopenedStale = CreateWorkspace(port, prompt);
        ProjectTransitionResult openStale = await reopenedStale.OpenProjectAsync(stalePath);
        Assert.True(openStale.IsSuccess);
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, reopenedStale.CurrentSnapshot.ResultStaleness);
        Assert.False(reopenedStale.HasCurrentUsableResult);
        Assert.Null(reopenedStale.ActiveSelection);
        Assert.Contains(openStale.Diagnostics, d => d.Code == StorageDiagnosticCodes.StaleResultReference);
    }

    [Fact]
    public async Task ActiveWorkspace_DirtyCloseAndExitProtection_HandlesCancelDiscardSaveAndSaveFailure()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        var prompt = new ScriptedDirtyPrompt(DirtyProjectDecision.Cancel);
        using ActiveProjectWorkspace workspace = CreateWorkspace(port, prompt);

        string path = dir.File("dirty-guard.animusphere");
        workspace.Editor.CaseId = "SAVED-V1";
        Assert.True((await workspace.SaveProjectAsync(path, overwriteExisting: false)).IsSuccess);
        byte[] savedV1Bytes = await File.ReadAllBytesAsync(path);

        // Modify -> dirty
        workspace.Editor.CaseId = "UNSAVED-V2";
        Assert.True(workspace.IsDirty);

        // 1. Close -> Cancel preserves dirty edits and file on disk
        prompt.NextDecision = DirtyProjectDecision.Cancel;
        ProjectTransitionResult closeCancelled = await workspace.CloseProjectAsync();
        Assert.Equal(ExecutionStatus.Cancelled, closeCancelled.Status);
        Assert.True(closeCancelled.WasCancelledByUser);
        Assert.True(workspace.IsDirty);
        Assert.Equal("UNSAVED-V2", workspace.Editor.CaseId);
        Assert.Equal(savedV1Bytes, await File.ReadAllBytesAsync(path));
        Assert.Single(prompt.Requests);
        Assert.True(prompt.Requests[0].IsSaveSupported);
        Assert.Equal(DirtyProjectTransitionKind.CloseProject, prompt.Requests[0].TransitionKind);

        // 2. RequestExit -> Cancel preserves dirty edits
        ProjectTransitionResult exitCancelled = await workspace.RequestExitAsync();
        Assert.Equal(ExecutionStatus.Cancelled, exitCancelled.Status);
        Assert.True(workspace.IsDirty);
        Assert.Equal(DirtyProjectTransitionKind.ExitApplication, prompt.Requests[1].TransitionKind);

        // 3. RequestExit -> Save while file is locked -> save fails, exit aborted, edits & disk file preserved!
        prompt.NextDecision = DirtyProjectDecision.Save;
        using (var _ = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ProjectTransitionResult exitSaveFailed = await workspace.RequestExitAsync();
            Assert.Equal(ExecutionStatus.Failed, exitSaveFailed.Status);
            Assert.Contains(exitSaveFailed.Diagnostics, d => d.Code == WorkspaceDiagnosticCodes.DirtySaveFailedPreserved);
            Assert.True(workspace.IsDirty);
            Assert.Equal("UNSAVED-V2", workspace.Editor.CaseId);
        }

        Assert.Equal(savedV1Bytes, await File.ReadAllBytesAsync(path));

        // 4. RequestExit -> Save succeeds once lock released -> file atomically updated, dirty cleared, exit approved!
        ProjectTransitionResult exitSaved = await workspace.RequestExitAsync();
        Assert.True(exitSaved.IsSuccess, string.Join("; ", exitSaved.Diagnostics.Select(d => d.Reason)));
        Assert.False(workspace.IsDirty);
        OperationResult<LoadedProjectPackage> check = await port.OpenAsync(path);
        Assert.Equal("UNSAVED-V2", check.Value!.EditorDraft!.CaseId);

        // 5. Dirty -> Discard resets workspace without overwriting disk file
        workspace.Editor.CaseId = "DISCARD-ME";
        Assert.True(workspace.IsDirty);
        prompt.NextDecision = DirtyProjectDecision.Discard;
        ProjectTransitionResult closeDiscarded = await workspace.CloseProjectAsync();
        Assert.True(closeDiscarded.IsSuccess);
        Assert.False(workspace.IsDirty);
        Assert.NotEqual("DISCARD-ME", workspace.Editor.CaseId);
        Assert.Equal("UNSAVED-V2", (await port.OpenAsync(path)).Value!.EditorDraft!.CaseId);
    }

    [Fact]
    public async Task ActiveWorkspace_OpenCorruptPackage_PreservesCurrentProjectIntact()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        var prompt = new ScriptedDirtyPrompt(DirtyProjectDecision.Discard);
        using ActiveProjectWorkspace workspace = CreateWorkspace(port, prompt);

        workspace.Editor.CaseId = "KEEP-ME";
        string validPath = dir.File("keep.animusphere");
        Assert.True((await workspace.SaveProjectAsync(validPath, overwriteExisting: false)).IsSuccess);
        Guid originalId = workspace.CurrentSnapshot.ProjectId;

        string corruptPath = dir.File("corrupt.animusphere");
        await File.WriteAllBytesAsync(corruptPath, [0x00, 0x01, 0x02]);

        ProjectTransitionResult openFailed = await workspace.OpenProjectAsync(corruptPath);
        Assert.Equal(ExecutionStatus.Failed, openFailed.Status);
        Assert.Contains(openFailed.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageCorrupt);
        Assert.Equal(originalId, workspace.CurrentSnapshot.ProjectId);
        Assert.Equal("KEEP-ME", workspace.Editor.CaseId);
        Assert.Equal(validPath, workspace.CurrentSnapshot.ProjectFilePath);
    }

    [Fact]
    public async Task ActiveWorkspace_OpenReadOnlyReferenceAndCopyToEditable_ClearsResultAndMaintainsSolverLock()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        var prompt = new ScriptedDirtyPrompt(DirtyProjectDecision.Discard);

        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor baseResult = Fixtures.Result(frozen, source: ResultSourceKind.FrozenMatlab, benchmark: VerificationStatus.Passed);
        var refProvenance = new ResultProvenanceDescriptor(
            ResultSourceKind.FrozenMatlab, "official_batchcufsm5", "c-channel", Fixtures.Digest,
            ProjectPackageFormat.UnitsLabel, isReadOnlyReference: true, isVerifiedTrustedManifest: true);
        var refDescriptor = new WorkspaceResultDescriptor(
            "ref-ro-1", refProvenance, 1, ResultStalenessState.Current,
            ModeClassificationStatus.Unclassified, "Unclassified frozen reference.",
            false, frozen.CanonicalInputHash, frozen.AnalysisInput.Mesh.ContentHash,
            frozen.AnalysisInput.Mesh, baseResult.AnalysisResult, 2, 3);

        string path = dir.File("readonly-ref.animusphere");
        Assert.True((await port.SaveAsync(Fixtures.Request(path, draft, frozen, refDescriptor))).IsSuccess);

        using ActiveProjectWorkspace workspace = CreateWorkspace(port, prompt);
        ProjectTransitionResult opened = await workspace.OpenProjectAsync(path);
        Assert.True(opened.IsSuccess);
        Assert.True(workspace.IsReadOnlyReference);
        Assert.Equal(ProjectAccessMode.ReadOnlyReference, workspace.CurrentSnapshot.AccessMode);
        Assert.False(workspace.ActiveResult!.Provenance.IsVerifiedTrustedManifest);
        Assert.Equal(VerificationStatus.NotRun, workspace.ActiveResult.AnalysisResult!.AlgorithmBenchmarkStatus);
        Assert.False(workspace.AnalysisService.GetCapabilityReport().IsRunnable);
        Assert.False(workspace.AnalysisService.EvaluateAdmission(AnalysisInvocationOrigin.ProjectReopen, frozen.AnalysisInput, workspace.CurrentSnapshot).IsAllowed);

        // Copy reference to editable -> clears result eligibility and marks dirty.
        ProjectTransitionResult copied = workspace.CopyReferenceToEditableProject("My Editable Copy");
        Assert.True(copied.IsSuccess);
        Assert.False(workspace.IsReadOnlyReference);
        Assert.True(workspace.IsDirty);
        Assert.Null(workspace.ActiveResult);
        Assert.Null(workspace.ActiveSelection);
        Assert.Equal("My Editable Copy", workspace.CurrentSnapshot.ProjectName);
    }

    [Fact]
    public void ServiceCollectionExtensions_WiresStoragePortAndCleanBilingualProjectCatalog()
    {
        using var dir = new TempDir();

        // Works even when UnavailableProjectStoragePort was registered earlier (like Shell's TryAddSingleton).
        var services = new ServiceCollection();
        services.AddSingleton<IProjectStoragePort, UnavailableProjectStoragePort>();
        services.AddDesktopLocalization(o => o.ThrowOnMissingKey = true);
        services.AddProjectStorage(dir.Options());

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        IProjectStoragePort port = provider.GetRequiredService<IProjectStoragePort>();
        Assert.IsType<ProjectStoragePort>(port);
        Assert.True(port.IsAvailable);
        Assert.Equal("I", port.ModuleId);

        ILocalizationService loc = provider.GetRequiredService<ILocalizationService>();
        var audit = loc.Audit();
        Assert.True(audit.IsClean, audit.ToString());

        // Every Storage and Export diagnostic code must resolve cleanly in both zh-CN and en.
        foreach (AppLanguage lang in new[] { AppLanguage.ZhCn, AppLanguage.En })
        {
            loc.SetLanguage(lang);
            foreach (string code in StorageDiagnosticCodes.All.Concat(ExportDiagnosticCodes.All))
            {
                string key = ProjectCatalog.ErrorKey(code);
                string text = loc.Get(key);
                Assert.False(string.IsNullOrWhiteSpace(text), $"Empty text for {lang}/{key}");
                Assert.DoesNotContain("[!", text, StringComparison.Ordinal);
            }
        }
    }

    private static ActiveProjectWorkspace CreateWorkspace(IProjectStoragePort storagePort, IDirtyProjectPrompt prompt)
    {
        var editor = new DesktopEditorViewModel(
            new MaterialEditorViewModel(),
            new PresetSectionEditorViewModel(),
            new LoadingEditorViewModel(),
            new AnalysisModeEditorViewModel(),
            new EditorResultStateTracker());
        return new ActiveProjectWorkspace(
            editor,
            new LockedFsmAnalysisService(),
            storagePort,
            new UnavailableReferenceDataPort(),
            prompt);
    }

    private sealed class ScriptedDirtyPrompt : IDirtyProjectPrompt
    {
        public ScriptedDirtyPrompt(DirtyProjectDecision initial)
        {
            NextDecision = initial;
        }

        public DirtyProjectDecision NextDecision { get; set; }
        public List<DirtyProjectPromptRequest> Requests { get; } = [];

        public Task<DirtyProjectDecision> ConfirmAsync(DirtyProjectPromptRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(NextDecision);
        }
    }
}
