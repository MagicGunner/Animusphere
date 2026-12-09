using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Workspace;

public enum ModuleAvailabilityState
{
    Available = 0,
    Unavailable = 1,
    Locked = 2
}

/// <summary>
/// Named desktop module view slots hosted by the Alpha 2 single-window Shell.
/// </summary>
public enum ShellModuleSlot
{
    Editor = 0,
    BucklingCurve = 1,
    Mode3D = 2,
    ReferenceInspector = 3,
    AnalysisDiagnostics = 4
}

/// <summary>
/// Read-only desktop result and selection access port consumed by ALPHA-UI, ALPHA-M, and Task I.
/// Enforces single-source selection keys, staleness rejection, and cross-source protection.
/// </summary>
public interface IWorkspaceResultAccessor
{
    WorkspaceSnapshot CurrentSnapshot { get; }
    WorkspaceResultDescriptor? ActiveResult { get; }
    ModeSelectionKey? ActiveSelection { get; }
    bool HasCurrentUsableResult { get; }
    bool IsSyntheticDevelopmentModeEnabled { get; }

    event EventHandler<WorkspaceChangedEventArgs>? WorkspaceChanged;
    event EventHandler<ModeSelectionChangedEventArgs>? SelectionChanged;

    OperationResult<ModeSelectionKey> TrySelectMode(ModeSelectionKey key);
    void ClearSelection(string reason);
    OperationResult<ResolvedEigenpair> TryResolveSelectedEigenpair();
    OperationResult<ResolvedEigenpair> TryResolveEigenpair(ModeSelectionKey key);
}

public sealed record RecentProjectEntry(
    string FilePath,
    string DisplayName,
    DateTimeOffset LastOpenedUtc);

public sealed record SaveProjectRequest(
    Guid ProjectId,
    string ProjectName,
    string TargetFilePath,
    EditorDraftSnapshot EditorDraft,
    AnalysisInput? FrozenAnalysisInput,
    string? CanonicalInputHash,
    WorkspaceResultDescriptor? AttachedResult,
    ModeSelectionKey? ActiveSelection,
    bool OverwriteExisting)
{
    public IReadOnlyList<CfsmBoundManualAnnotation> CfsmManualAnnotations { get; init; } = [];
}

public sealed record SavedProjectReceipt(
    string FilePath,
    string InputSnapshotSha256,
    ProjectPackageManifest Manifest,
    DateTimeOffset SavedUtc);

public sealed record LoadedProjectPackage(
    string FilePath,
    string ProjectName,
    ProjectPackageManifest Manifest,
    EditorDraftSnapshot? EditorDraft,
    AnalysisInput? AnalysisInput,
    WorkspaceResultDescriptor? LoadedResult,
    ModeSelectionKey? RestoredSelection,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public IReadOnlyList<CfsmBoundManualAnnotation> CfsmManualAnnotations { get; init; } = [];
}

/// <summary>
/// Desktop storage port implemented by Task I (project packages: New/Open/Save/SaveAs/Recent).
/// Reuses core <see cref="ProjectPackageManifest"/> and <see cref="EigenvectorBinaryDescriptor"/>.
/// </summary>
public interface IProjectStoragePort
{
    bool IsAvailable { get; }
    string ModuleId { get; }
    string UnavailableReasonKey { get; }

    Task<OperationResult<LoadedProjectPackage>> OpenAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task<OperationResult<SavedProjectReceipt>> SaveAsync(
        SaveProjectRequest request,
        CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<RecentProjectEntry>>> GetRecentProjectsAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Default adapter used before Task I is wired into Bootstrap by B.
/// Explicitly reports Unavailable without performing file I/O or faking persistence.
/// </summary>
public sealed class UnavailableProjectStoragePort : IProjectStoragePort
{
    public bool IsAvailable => false;
    public string ModuleId => "I";
    public string UnavailableReasonKey => "workspace.module.storage.unavailable";

    public Task<OperationResult<LoadedProjectPackage>> OpenAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(OperationResult<LoadedProjectPackage>.Failed([
            Diagnostic.Create(
                WorkspaceDiagnosticCodes.StoragePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Project package storage module (Task I) is not wired in this build.")
        ]));
    }

    public Task<OperationResult<SavedProjectReceipt>> SaveAsync(
        SaveProjectRequest request,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(OperationResult<SavedProjectReceipt>.Failed([
            Diagnostic.Create(
                WorkspaceDiagnosticCodes.StoragePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Project package storage module (Task I) is not wired in this build.")
        ]));
    }

    public Task<OperationResult<IReadOnlyList<RecentProjectEntry>>> GetRecentProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(OperationResult<IReadOnlyList<RecentProjectEntry>>.Failed([
            Diagnostic.Create(
                WorkspaceDiagnosticCodes.StoragePortUnavailable,
                DiagnosticSeverity.Warning,
                AnalysisStage.Storage,
                "Project package storage module (Task I) is not wired in this build.")
        ]));
    }
}

public sealed record LoadedReferenceDataset(
    string DisplayName,
    string SourceDirectoryPath,
    WorkspaceResultDescriptor ResultDescriptor,
    EditorDraftSnapshot? ReferenceModelDraft,
    IReadOnlyList<Diagnostic> Diagnostics);

/// <summary>
/// Desktop reference-data validation and eigenpair resolution port implemented by ALPHA-REF.
/// Keeps official frozen reference loading strictly separate from solver execution.
/// </summary>
public interface IReferenceDataPort
{
    bool IsAvailable { get; }
    string ModuleId { get; }
    string UnavailableReasonKey { get; }

    Task<OperationResult<LoadedReferenceDataset>> ImportFrozenReferenceAsync(
        string directoryPath,
        CancellationToken cancellationToken = default);

    OperationResult<ResolvedEigenpair> TryResolveEigenpair(
        WorkspaceResultDescriptor result,
        ModeSelectionKey key);
}

/// <summary>
/// Default adapter used before ALPHA-REF is wired into Bootstrap by B.
/// Explicitly reports Unavailable and rejects eigenpair lookup without synthesizing vectors.
/// </summary>
public sealed class UnavailableReferenceDataPort : IReferenceDataPort
{
    public bool IsAvailable => false;
    public string ModuleId => "ALPHA-REF";
    public string UnavailableReasonKey => "workspace.module.reference.unavailable";

    public Task<OperationResult<LoadedReferenceDataset>> ImportFrozenReferenceAsync(
        string directoryPath,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(OperationResult<LoadedReferenceDataset>.Failed([
            Diagnostic.Create(
                WorkspaceDiagnosticCodes.ReferencePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Frozen reference data module (ALPHA-REF) is not wired in this build.")
        ]));
    }

    public OperationResult<ResolvedEigenpair> TryResolveEigenpair(
        WorkspaceResultDescriptor result,
        ModeSelectionKey key)
    {
        return OperationResult<ResolvedEigenpair>.Failed([
            Diagnostic.Create(
                WorkspaceDiagnosticCodes.ReferencePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Frozen reference data module (ALPHA-REF) is not wired; eigenpair cannot be resolved and no synthetic fallback is permitted.")
        ]);
    }
}

public enum DirtyProjectTransitionKind
{
    NewProject = 0,
    OpenProject = 1,
    ImportReference = 2,
    ReloadReference = 3,
    CloseProject = 4,
    ExitApplication = 5
}

public enum DirtyProjectDecision
{
    Save = 0,
    Discard = 1,
    Cancel = 2
}

public sealed record DirtyProjectPromptRequest(
    string ProjectName,
    string? ProjectFilePath,
    DirtyProjectTransitionKind TransitionKind,
    bool IsSaveSupported);

/// <summary>
/// UI-agnostic confirmation boundary for dirty project handling (Save / Discard / Cancel).
/// </summary>
public interface IDirtyProjectPrompt
{
    Task<DirtyProjectDecision> ConfirmAsync(
        DirtyProjectPromptRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Fail-safe default prompt that always returns Cancel when no interactive dialog host is attached.
/// Prevents accidental loss of unsaved edits.
/// </summary>
public sealed class CancelDefaultDirtyProjectPrompt : IDirtyProjectPrompt
{
    public Task<DirtyProjectDecision> ConfirmAsync(
        DirtyProjectPromptRequest request,
        CancellationToken cancellationToken = default)
        => Task.FromResult(DirtyProjectDecision.Cancel);
}

public sealed class ShellCultureChangedEventArgs : EventArgs
{
    public ShellCultureChangedEventArgs(string previousCultureCode, string currentCultureCode)
    {
        PreviousCultureCode = previousCultureCode;
        CurrentCultureCode = currentCultureCode;
    }

    public string PreviousCultureCode { get; }
    public string CurrentCultureCode { get; }
}

/// <summary>
/// Optional external localization provider port so B can bridge ALPHA-I18N into the Shell
/// at A1 integration without ALPHA-SHELL taking a compile-time dependency on ALPHA-I18N.
/// </summary>
public interface IShellLocalizationBackend
{
    string CurrentCultureCode { get; }
    IReadOnlyList<string> SupportedCultureCodes { get; }
    event EventHandler<ShellCultureChangedEventArgs>? CultureChanged;

    bool TrySetCulture(string cultureCode);
    bool TryGetString(string key, out string value);
}
