using System.ComponentModel;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;

namespace Animusphere.Desktop.Workspace;

public enum ProjectAccessMode
{
    Editable = 0,
    ReadOnlyReference = 1
}

/// <summary>
/// Immutable snapshot of the single active desktop project per ADR-0008.
/// </summary>
public sealed record WorkspaceSnapshot(
    Guid ProjectId,
    string ProjectName,
    string? ProjectFilePath,
    string? ReferenceSourceDirectory,
    ProjectAccessMode AccessMode,
    bool IsDirty,
    long EditVersion,
    long OperationGeneration,
    string? CurrentInputHash,
    string? CurrentMeshHash,
    bool IsInputValid,
    WorkspaceResultDescriptor? ActiveResult,
    ModeSelectionKey? ActiveSelection,
    ResultStalenessState ResultStaleness,
    int DiscardedStaleAsyncResultCount,
    IReadOnlyList<string> InvalidationReasons,
    string LastChangeReason);

/// <summary>
/// Generation-bound cancellation token issued by <see cref="ActiveProjectWorkspace"/> for async work.
/// Any edit, project switch, source switch, reload, or explicit cancel cancels the underlying token
/// and invalidates this token so late async completions cannot mutate current workspace state.
/// </summary>
public readonly record struct WorkspaceAsyncToken(
    Guid ProjectId,
    long EditVersion,
    long OperationGeneration,
    CancellationToken CancellationToken);

public sealed class WorkspaceChangedEventArgs : EventArgs
{
    public WorkspaceChangedEventArgs(WorkspaceSnapshot snapshot, string reason)
    {
        Snapshot = snapshot;
        Reason = reason;
    }

    public WorkspaceSnapshot Snapshot { get; }
    public string Reason { get; }
}

public sealed class ModeSelectionChangedEventArgs : EventArgs
{
    public ModeSelectionChangedEventArgs(
        ModeSelectionKey? previousSelection,
        ModeSelectionKey? currentSelection,
        string reason)
    {
        PreviousSelection = previousSelection;
        CurrentSelection = currentSelection;
        Reason = reason;
    }

    public ModeSelectionKey? PreviousSelection { get; }
    public ModeSelectionKey? CurrentSelection { get; }
    public string Reason { get; }
}

public sealed record ProjectTransitionResult(
    ExecutionStatus Status,
    bool WasCancelledByUser,
    WorkspaceSnapshot Snapshot,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool IsSuccess => Status == ExecutionStatus.Completed;
}

/// <summary>
/// Single-active-project workspace controller for Alpha 2 Shell.
/// Reuses Task H <see cref="DesktopEditorViewModel"/> for input validation, hashing, and invalidation.
/// </summary>
public interface IActiveProjectWorkspace : IWorkspaceResultAccessor, IDisposable
{
    DesktopEditorViewModel Editor { get; }
    IFsmAnalysisService AnalysisService { get; }
    IProjectStoragePort StoragePort { get; }
    IReferenceDataPort ReferenceDataPort { get; }

    bool IsDirty { get; }
    bool IsReadOnlyReference { get; }
    long EditVersion { get; }
    int DiscardedStaleAsyncResultCount { get; }

    WorkspaceAsyncToken BeginAsyncOperation(string operationName, CancellationToken externalCancellationToken = default);
    bool CanApplyAsyncResult(WorkspaceAsyncToken token);
    bool TryCommitAsyncResult(WorkspaceAsyncToken token, Action applyAction, out Diagnostic? staleDiagnostic);
    void CancelActiveOperations(string reason);

    Task<ProjectTransitionResult> NewProjectAsync(
        string? projectName = null,
        CancellationToken cancellationToken = default);

    Task<ProjectTransitionResult> OpenProjectAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task<ProjectTransitionResult> SaveProjectAsync(
        string? targetFilePath = null,
        bool overwriteExisting = true,
        CancellationToken cancellationToken = default);

    Task<ProjectTransitionResult> ImportReferenceAsync(
        string directoryPath,
        CancellationToken cancellationToken = default);

    Task<ProjectTransitionResult> ReloadReferenceAsync(
        CancellationToken cancellationToken = default);

    ProjectTransitionResult CopyReferenceToEditableProject(string? editableProjectName = null);

    Task<ProjectTransitionResult> CloseProjectAsync(
        CancellationToken cancellationToken = default);

    Task<ProjectTransitionResult> RequestExitAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Attaches a validated result to the current active project (e.g., from a verified reference loader or test fixture)
    /// while preserving provenance, project-version binding, and stripping any unverified design-code eligibility.
    /// </summary>
    OperationResult<WorkspaceResultDescriptor> AttachResultForCurrentProject(
        WorkspaceResultDescriptor result,
        bool asReadOnlyReference = false,
        string? referenceSourceDirectory = null,
        string? displayName = null);
}

/// <summary>
/// Concrete single-active-project workspace state manager implementing ADR-0008 lifecycle semantics:
/// single project identity, edit versioning, dirty tracking, Save/Discard/Cancel guards,
/// read-only reference isolation, copy-to-editable result clearing, selection key integrity,
/// async cancellation, and stale async result rejection.
/// </summary>
public sealed partial class ActiveProjectWorkspace : IActiveProjectWorkspace
{
    public const string DefaultUntitledProjectName = "Untitled";

    private readonly DesktopEditorViewModel _editor;
    private readonly IFsmAnalysisService _analysisService;
    private readonly IProjectStoragePort _storagePort;
    private readonly IReferenceDataPort _referenceDataPort;
    internal Func<ResultProvenanceDescriptor, CancellationToken, Task<OperationResult<LoadedReferenceDataset>>>? RestoreReference { get; init; }
    private readonly IDirtyProjectPrompt _dirtyPrompt;
    private readonly bool _syntheticDevelopmentMode;

    private readonly object _asyncGate = new();
    private CancellationTokenSource _activeOperationCts = new();

    private Guid _projectId = Guid.NewGuid();
    private string _projectName = DefaultUntitledProjectName;
    private string? _projectFilePath;
    private string? _referenceSourceDirectory;
    private ProjectAccessMode _accessMode = ProjectAccessMode.Editable;
    private bool _isDirty;
    private long _editVersion = 1;
    private long _operationGeneration = 1;
    private string? _savedBaselineInputHash;
    private WorkspaceResultDescriptor? _activeResult;
    private ModeSelectionKey? _activeSelection;
    private ResultStalenessState _resultStaleness = ResultStalenessState.Current;
    private int _discardedStaleAsyncResultCount;
    private readonly List<string> _invalidationReasons = [];
    private string _lastChangeReason = "Initialized default editable project.";
    private bool _suppressEditorTracking;
    private bool _disposed;

    public ActiveProjectWorkspace(
        DesktopEditorViewModel editor,
        IFsmAnalysisService analysisService,
        IProjectStoragePort storagePort,
        IReferenceDataPort referenceDataPort,
        IDirtyProjectPrompt dirtyPrompt,
        bool syntheticDevelopmentMode = false)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(analysisService);
        ArgumentNullException.ThrowIfNull(storagePort);
        ArgumentNullException.ThrowIfNull(referenceDataPort);
        ArgumentNullException.ThrowIfNull(dirtyPrompt);

        _editor = editor;
        _analysisService = analysisService;
        _storagePort = storagePort;
        _referenceDataPort = referenceDataPort;
        _dirtyPrompt = dirtyPrompt;
        _syntheticDevelopmentMode = syntheticDevelopmentMode;

        _savedBaselineInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;

        _editor.PropertyChanged += OnEditorPropertyChanged;
        _editor.Material.InputChanged += OnSubEditorInputChanged;
        _editor.Section.InputChanged += OnSubEditorInputChanged;
        _editor.Loading.InputChanged += OnSubEditorInputChanged;
        _editor.AnalysisMode.InputChanged += OnSubEditorInputChanged;
    }

    public DesktopEditorViewModel Editor => _editor;
    public IFsmAnalysisService AnalysisService => _analysisService;
    public IProjectStoragePort StoragePort => _storagePort;
    public IReferenceDataPort ReferenceDataPort => _referenceDataPort;

    public bool IsDirty => _isDirty;
    public bool IsReadOnlyReference => _accessMode == ProjectAccessMode.ReadOnlyReference;
    public long EditVersion => _editVersion;
    public int DiscardedStaleAsyncResultCount => _discardedStaleAsyncResultCount;
    public bool IsSyntheticDevelopmentModeEnabled => _syntheticDevelopmentMode;

    public WorkspaceResultDescriptor? ActiveResult => _activeResult;
    public ModeSelectionKey? ActiveSelection => _activeSelection;

    public bool HasCurrentUsableResult =>
        _activeResult is not null &&
        _resultStaleness == ResultStalenessState.Current &&
        (_activeResult.Provenance.SourceKind != ResultSourceKind.Synthetic || _syntheticDevelopmentMode);

    public WorkspaceSnapshot CurrentSnapshot => BuildSnapshot();

    public event EventHandler<WorkspaceChangedEventArgs>? WorkspaceChanged;
    public event EventHandler<ModeSelectionChangedEventArgs>? SelectionChanged;

    public WorkspaceAsyncToken BeginAsyncOperation(
        string operationName,
        CancellationToken externalCancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_asyncGate)
        {
            CancelAndReplaceOperationCtsLocked();
            _operationGeneration++;

            CancellationToken token = externalCancellationToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(_activeOperationCts.Token, externalCancellationToken).Token
                : _activeOperationCts.Token;

            return new WorkspaceAsyncToken(_projectId, _editVersion, _operationGeneration, token);
        }
    }

    public bool CanApplyAsyncResult(WorkspaceAsyncToken token)
    {
        lock (_asyncGate)
        {
            return !_disposed &&
                   !token.CancellationToken.IsCancellationRequested &&
                   token.ProjectId == _projectId &&
                   token.EditVersion == _editVersion &&
                   token.OperationGeneration == _operationGeneration;
        }
    }

    public bool TryCommitAsyncResult(
        WorkspaceAsyncToken token,
        Action applyAction,
        out Diagnostic? staleDiagnostic)
    {
        ArgumentNullException.ThrowIfNull(applyAction);

        if (!CanApplyAsyncResult(token))
        {
            _discardedStaleAsyncResultCount++;
            staleDiagnostic = Diagnostic.Create(
                WorkspaceDiagnosticCodes.AsyncResultStaleDiscarded,
                DiagnosticSeverity.Info,
                AnalysisStage.InputValidation,
                $"Discarded stale async completion (token project={token.ProjectId}, v={token.EditVersion}, gen={token.OperationGeneration}; " +
                $"active project={_projectId}, v={_editVersion}, gen={_operationGeneration}).");
            NotifyWorkspaceChanged("Stale async result discarded.");
            return false;
        }

        applyAction();
        staleDiagnostic = null;
        return true;
    }

    public void CancelActiveOperations(string reason)
    {
        string effectiveReason = string.IsNullOrWhiteSpace(reason) ? "Active async operations cancelled." : reason.Trim();
        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: effectiveReason);
        NotifyWorkspaceChanged(effectiveReason);
    }

    public OperationResult<ModeSelectionKey> TrySelectMode(ModeSelectionKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        IReadOnlyList<Diagnostic> errors = ValidateSelectionKeyAgainstActiveResult(key);
        if (errors.Count > 0)
        {
            // ADR-0008: reject mismatch/stale/cross-source/out-of-range and clear stale selection.
            ClearSelectionInternal($"Selection rejected: {errors[0].Code}");
            NotifyWorkspaceChanged($"Selection rejected ({errors[0].Code}).");
            return OperationResult<ModeSelectionKey>.Failed(errors);
        }

        ModeSelectionKey? previous = _activeSelection;
        _activeSelection = key;
        if (!Equals(previous, key))
        {
            _cfsmSelectionRevision++;
            SelectionChanged?.Invoke(this, new ModeSelectionChangedEventArgs(previous, key, "Mode selection updated."));
            NotifyWorkspaceChanged($"Selected length #{key.DisplayLengthOrdinal}, mode #{key.OriginalModeNumber}.");
        }

        return OperationResult<ModeSelectionKey>.Succeeded(key);
    }

    public void ClearSelection(string reason)
    {
        string effectiveReason = string.IsNullOrWhiteSpace(reason) ? "Selection cleared." : reason.Trim();
        if (ClearSelectionInternal(effectiveReason))
        {
            NotifyWorkspaceChanged(effectiveReason);
        }
    }

    public OperationResult<ResolvedEigenpair> TryResolveSelectedEigenpair()
    {
        if (_activeSelection is null)
        {
            return OperationResult<ResolvedEigenpair>.Failed([
                Diagnostic.Create(
                    WorkspaceDiagnosticCodes.SelectionNoActiveResult,
                    DiagnosticSeverity.Warning,
                    AnalysisStage.ModeReconstruction,
                    "No mode point is currently selected.")
            ]);
        }

        return TryResolveEigenpair(_activeSelection);
    }

    public OperationResult<ResolvedEigenpair> TryResolveEigenpair(ModeSelectionKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        IReadOnlyList<Diagnostic> errors = ValidateSelectionKeyAgainstActiveResult(key);
        if (errors.Count > 0)
        {
            ClearSelectionInternal($"Eigenpair resolution rejected: {errors[0].Code}");
            NotifyWorkspaceChanged($"Eigenpair resolution rejected ({errors[0].Code}).");
            return OperationResult<ResolvedEigenpair>.Failed(errors);
        }

        WorkspaceResultDescriptor result = _activeResult!;

        // 1. If a reference data port is wired and handles this result, delegate to single-source ALPHA-REF resolver.
        if (_referenceDataPort.IsAvailable && result.IsReadOnlyReference)
        {
            OperationResult<ResolvedEigenpair> refResolution = _referenceDataPort.TryResolveEigenpair(result, key);
            if (!refResolution.IsSuccess || refResolution.Value is null)
            {
                ClearSelectionInternal("Reference eigenpair resolution failed; cleared selection.");
                NotifyWorkspaceChanged("Reference eigenpair resolution failed.");
                return refResolution;
            }

            return refResolution;
        }

        // 2. Otherwise, if the attached descriptor carries an in-memory core AnalysisResult + SectionMesh,
        // resolve strictly by original indices (NEVER clamp, NEVER lookup by lambda, NEVER synthesize vectors).
        if (result.AnalysisResult is { } analysisResult && result.ResultSectionMesh is { } mesh)
        {
            if (key.OriginalLengthIndex < 0 || key.OriginalLengthIndex >= analysisResult.Points.Count)
            {
                return RejectResolution(
                    WorkspaceDiagnosticCodes.SelectionIndexOutOfRange,
                    $"Original length index {key.OriginalLengthIndex} is out of range [0, {analysisResult.Points.Count - 1}].");
            }

            LengthAnalysisPointResult point = analysisResult.Points[key.OriginalLengthIndex];
            if (point.LengthKind != key.LengthKind)
            {
                return RejectResolution(
                    WorkspaceDiagnosticCodes.SelectionCrossSourceMismatch,
                    $"Selection length kind '{key.LengthKind}' does not match result point length kind '{point.LengthKind}'.");
            }

            BucklingMode? exactMode = point.Modes.FirstOrDefault(m => m.ModeIndex == key.OriginalModeNumber);
            if (exactMode is null || exactMode.RawEigenvector.IsEmpty)
            {
                return RejectResolution(
                    WorkspaceDiagnosticCodes.SelectionMissingEigenvector,
                    $"Original mode #{key.OriginalModeNumber} has no eigenvector at length index {key.OriginalLengthIndex}; interpolation or synthetic substitution is forbidden.");
            }

            if (result.Provenance.SourceKind == ResultSourceKind.Autonomous &&
                key.ClusterOrBasisId != exactMode.ClusterId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                return RejectResolution(WorkspaceDiagnosticCodes.SelectionCrossSourceMismatch,
                    "Selection cluster does not match the certified eigenpair.");

            string? clusterNote = key.ClusterOrBasisId is null
                ? "Cluster/basis identity not declared for this mode; adjacent indices do not imply the same physical branch."
                : $"Cluster/basis '{key.ClusterOrBasisId}' — single eigenvector represents one basis vector of the subspace.";

            var resolved = new ResolvedEigenpair(
                key: key,
                provenance: result.Provenance,
                mesh: mesh,
                lengthKind: point.LengthKind,
                lengthMm: point.LengthMm,
                endCondition: point.EndCondition,
                longitudinalTerms: point.LongitudinalTerms,
                mode: exactMode,
                unitsNote: result.Provenance.UnitsSummary,
                clusterLimitationNote: clusterNote);

            return OperationResult<ResolvedEigenpair>.Succeeded(resolved);
        }

        // 3. Unwired ALPHA-REF port and no in-memory AnalysisResult vectors.
        return _referenceDataPort.TryResolveEigenpair(result, key);
    }

    public async Task<ProjectTransitionResult> NewProjectAsync(
        string? projectName = null,
        CancellationToken cancellationToken = default)
    {
        ProjectTransitionResult? dirtyBlock = await HandleDirtyGuardAsync(DirtyProjectTransitionKind.NewProject, cancellationToken);
        if (dirtyBlock is not null)
        {
            return dirtyBlock;
        }

        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: "Creating new editable project.");

        _suppressEditorTracking = true;
        try
        {
            EditorDraftSnapshot.CreateCanonicalDefault().ApplyTo(_editor);
        }
        finally
        {
            _suppressEditorTracking = false;
        }

        _projectId = Guid.NewGuid();
        _projectName = string.IsNullOrWhiteSpace(projectName) ? DefaultUntitledProjectName : projectName.Trim();
        _projectFilePath = null;
        _referenceSourceDirectory = null;
        _accessMode = ProjectAccessMode.Editable;
        _activeResult = null;
        _resultStaleness = ResultStalenessState.Current;
        _invalidationReasons.Clear();
        _savedBaselineInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
        _isDirty = false;

        NotifyWorkspaceChanged($"Created new editable project '{_projectName}'.");
        return new ProjectTransitionResult(ExecutionStatus.Completed, false, BuildSnapshot(), []);
    }

    public async Task<ProjectTransitionResult> OpenProjectAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Project file path must be non-empty.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        if (!_storagePort.IsAvailable)
        {
            var err = Diagnostic.Create(
                WorkspaceDiagnosticCodes.StoragePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Cannot open project package: storage module (Task I) is unavailable.");
            NotifyWorkspaceChanged("Open project rejected: Task I storage module unavailable.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        ProjectTransitionResult? dirtyBlock = await HandleDirtyGuardAsync(DirtyProjectTransitionKind.OpenProject, cancellationToken);
        if (dirtyBlock is not null)
        {
            return dirtyBlock;
        }

        WorkspaceAsyncToken asyncToken = BeginAsyncOperation("OpenProject", cancellationToken);
        OperationResult<LoadedProjectPackage> openResult;
        try
        {
            openResult = await _storagePort.OpenAsync(filePath, asyncToken.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            var cancelDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.AsyncOperationCancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.Storage,
                "Open project operation was cancelled; original project preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Cancelled, true, BuildSnapshot(), [cancelDiag]);
        }
        catch (Exception ex)
        {
            var failDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.TransitionFailedPreserved,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                $"Open project failed ({ex.Message}); original project preserved.");
            NotifyWorkspaceChanged("Open project failed; original project preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [failDiag]);
        }

        if (!CanApplyAsyncResult(asyncToken))
        {
            _discardedStaleAsyncResultCount++;
            var staleDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.AsyncResultStaleDiscarded,
                DiagnosticSeverity.Info,
                AnalysisStage.Storage,
                "Open project completed after workspace state changed; stale completion discarded.");
            NotifyWorkspaceChanged("Discarded stale OpenProject completion.");
            return new ProjectTransitionResult(ExecutionStatus.Cancelled, false, BuildSnapshot(), [staleDiag]);
        }

        if (!openResult.IsSuccess || openResult.Value is null)
        {
            // ADR-0008: on failure, preserve original project untouched.
            NotifyWorkspaceChanged("Open project failed; original project preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), openResult.Diagnostics);
        }

        LoadedProjectPackage loaded = openResult.Value;
        if (loaded.EditorDraft?.CustomPlates is { } plates && !CustomSectionEditorViewModel.CanRestoreDraft(plates))
        {
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(),
                [Diagnostic.Create(WorkspaceDiagnosticCodes.TransitionFailedPreserved, DiagnosticSeverity.Error,
                    AnalysisStage.Storage, "The saved custom section draft is invalid or uses an unsupported editor format.")]);
        }
        string? restoredDirectory = null;
        if (RestoreReference is { } restore && loaded.LoadedResult is { IsReadOnlyReference: true } stored)
        {
            var fresh = await restore(stored.Provenance, cancellationToken);
            if (!CanApplyAsyncResult(asyncToken) || !fresh.IsSuccess || fresh.Value is null)
                return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), fresh.Diagnostics);
            loaded = loaded with { LoadedResult = fresh.Value.ResultDescriptor };
            restoredDirectory = stored.Provenance.SourceKind == ResultSourceKind.FrozenMatlab
                ? fresh.Value.SourceDirectoryPath : null;
        }
        var diagnostics = new List<Diagnostic>(loaded.Diagnostics);

        // ADR-0008: Never trust self-claimed approval status inside a project package; re-evaluate admission on reopen.
        AnalysisAdmissionDecision reopenAdmission = _analysisService.EvaluateAdmission(
            AnalysisInvocationOrigin.ProjectReopen,
            loaded.AnalysisInput,
            BuildSnapshot());
        if (!reopenAdmission.IsAllowed &&
            (loaded.Manifest.AlgorithmBenchmarkStatus == VerificationStatus.Passed ||
             loaded.Manifest.EngineeringAcceptanceStatus == VerificationStatus.Passed))
        {
            diagnostics.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.AnalysisReopenApprovalStripped,
                DiagnosticSeverity.Warning,
                AnalysisStage.Storage,
                "Self-claimed verification/approval status inside opened package is not trusted in Alpha 2 and has been stripped."));
        }

        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: $"Opened project '{loaded.ProjectName}'.");

        _suppressEditorTracking = true;
        try
        {
            if (loaded.EditorDraft is not null)
            {
                loaded.EditorDraft.ApplyTo(_editor);
                if (loaded.EditorDraft.CustomPlates is null &&
                    loaded.AnalysisInput?.Mesh is { SourceKind: SectionGeometrySourceKind.CustomManualMesh } legacyMesh)
                {
                    _editor.CustomSection.LoadFromMesh(legacyMesh);
                    _editor.SetSectionMode(SectionEditorMode.CustomSection);
                }
            }
            else
            {
                EditorDraftSnapshot.CreateCanonicalDefault().ApplyTo(_editor);
            }
        }
        finally
        {
            _suppressEditorTracking = false;
        }

        _projectId = Guid.NewGuid();
        _projectName = string.IsNullOrWhiteSpace(loaded.ProjectName) ? Path.GetFileNameWithoutExtension(loaded.FilePath) : loaded.ProjectName.Trim();
        _projectFilePath = loaded.FilePath;
        _referenceSourceDirectory = restoredDirectory;
        _accessMode = loaded.LoadedResult?.IsReadOnlyReference == true
            ? ProjectAccessMode.ReadOnlyReference
            : ProjectAccessMode.Editable;
        _invalidationReasons.Clear();

        bool savedResultNeedsRecompute = false;
        if (loaded.LoadedResult is { } restoredResult)
        {
            bool savedAutonomous = restoredResult.Provenance.SourceKind == ResultSourceKind.Autonomous;
            ResultStalenessState freshness = loaded.Manifest.StalenessState;
            if (savedAutonomous && (freshness != ResultStalenessState.Current ||
                !InternalFsmPublication.MatchesSavedIdentity(restoredResult,
                    _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash, _editor.ActiveBuiltMesh?.ContentHash)))
            {
                savedResultNeedsRecompute = true;
                freshness = ResultStalenessState.StaleRequiresRecompute;
                diagnostics.Add(Diagnostic.Create(WorkspaceDiagnosticCodes.StoredAutonomousResultRequiresRecompute,
                    DiagnosticSeverity.Warning, AnalysisStage.Storage,
                    "The saved calculation no longer matches the restored input or result digest. Recalculate to display a current result."));
            }

            _activeResult = RebindDescriptorToCurrentVersion(restoredResult, freshness) with
            {
                IsRestoredFromProject = savedAutonomous
            };
            _resultStaleness = freshness;
            if (_activeResult.AnalysisResult is not null && !string.IsNullOrWhiteSpace(_activeResult.BoundInputHash))
            {
                _editor.AttachResult(_activeResult.AnalysisResult, _activeResult.BoundInputHash);
            }
        }
        else
        {
            _activeResult = null;
            _resultStaleness = ResultStalenessState.Current;
            _editor.ClearAttachedResult();
        }

        _savedBaselineInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
        _isDirty = false;

        foreach (var item in loaded.CfsmManualAnnotations)
        {
            if (item.Validate(_activeResult, _resultStaleness) is null)
                _cfsmAnnotations.TryAdd(item.Selection, item);
        }

        if (loaded.RestoredSelection is not null && _activeResult is not null && _resultStaleness == ResultStalenessState.Current)
        {
            ModeSelectionKey s = loaded.RestoredSelection;
            var reboundKey = new ModeSelectionKey(
                s.SourceKind,
                s.DatasetId,
                s.ModelId,
                s.ResultDigestSha256,
                s.LengthKind,
                s.OriginalLengthIndex,
                s.OriginalModeNumber,
                s.ClusterOrBasisId,
                _editVersion);
            _ = TrySelectMode(reboundKey);
        }

        NotifyWorkspaceChanged(savedResultNeedsRecompute
            ? $"Opened project '{_projectName}'. The saved result requires recalculation."
            : $"Opened project '{_projectName}'.");
        return new ProjectTransitionResult(ExecutionStatus.Completed, false, BuildSnapshot(), Array.AsReadOnly(diagnostics.ToArray()));
    }

    public async Task<ProjectTransitionResult> SaveProjectAsync(
        string? targetFilePath = null,
        bool overwriteExisting = true,
        CancellationToken cancellationToken = default)
    {
        if (!_storagePort.IsAvailable)
        {
            var err = Diagnostic.Create(
                WorkspaceDiagnosticCodes.StoragePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Cannot save project package: storage module (Task I) is unavailable.");
            NotifyWorkspaceChanged("Save project rejected: Task I storage module unavailable.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        string? resolvedPath = !string.IsNullOrWhiteSpace(targetFilePath) ? targetFilePath.Trim() : _projectFilePath;
        if (string.IsNullOrWhiteSpace(resolvedPath))
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "A target file path is required to save this project.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        long annotationRevision = _cfsmAnnotationRevision;
        var request = new SaveProjectRequest(
            ProjectId: _projectId,
            ProjectName: _projectName,
            TargetFilePath: resolvedPath,
            EditorDraft: EditorDraftSnapshot.Capture(_editor),
            FrozenAnalysisInput: IsReadOnlyReference ? null : _editor.ValidationSummary.FrozenSnapshot?.AnalysisInput,
            CanonicalInputHash: IsReadOnlyReference ? null : _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash,
            AttachedResult: _activeResult,
            ActiveSelection: _activeSelection,
            OverwriteExisting: overwriteExisting)
        {
            CfsmManualAnnotations = _cfsmAnnotations.Values.ToArray()
        };

        OperationResult<SavedProjectReceipt> saveResult;
        try
        {
            saveResult = await _storagePort.SaveAsync(request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            var cancelDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.AsyncOperationCancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.Storage,
                "Save project operation was cancelled; dirty state preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Cancelled, true, BuildSnapshot(), [cancelDiag]);
        }
        catch (Exception ex)
        {
            var failDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.DirtySaveFailedPreserved,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                $"Save failed ({ex.Message}); original project and dirty state preserved.");
            NotifyWorkspaceChanged("Save failed; original project preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [failDiag]);
        }

        if (!saveResult.IsSuccess || saveResult.Value is null)
        {
            NotifyWorkspaceChanged("Save failed; original project and dirty state preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), saveResult.Diagnostics);
        }

        _projectFilePath = saveResult.Value.FilePath;
        _savedBaselineInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
        _isDirty = _cfsmAnnotationRevision != annotationRevision;
        NotifyWorkspaceChanged($"Saved project '{_projectName}' to '{_projectFilePath}'.");
        return new ProjectTransitionResult(ExecutionStatus.Completed, false, BuildSnapshot(), saveResult.Diagnostics);
    }

    public async Task<ProjectTransitionResult> ImportReferenceAsync(
        string directoryPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Frozen reference directory path must be non-empty.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        if (!_referenceDataPort.IsAvailable)
        {
            var err = Diagnostic.Create(
                WorkspaceDiagnosticCodes.ReferencePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Cannot import official frozen reference: reference data module (ALPHA-REF) is unavailable.");
            NotifyWorkspaceChanged("Reference import rejected: ALPHA-REF module unavailable.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        ProjectTransitionResult? dirtyBlock = await HandleDirtyGuardAsync(DirtyProjectTransitionKind.ImportReference, cancellationToken);
        if (dirtyBlock is not null)
        {
            return dirtyBlock;
        }

        return await LoadReferenceCoreAsync(directoryPath.Trim(), isReload: false, cancellationToken);
    }

    public async Task<ProjectTransitionResult> ReloadReferenceAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_referenceSourceDirectory))
        {
            var err = Diagnostic.Create(
                WorkspaceDiagnosticCodes.ReferenceNotLoaded,
                DiagnosticSeverity.Warning,
                AnalysisStage.Storage,
                "No read-only reference dataset is currently loaded to reload.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        if (!_referenceDataPort.IsAvailable)
        {
            var err = Diagnostic.Create(
                WorkspaceDiagnosticCodes.ReferencePortUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                "Cannot reload reference: ALPHA-REF module is unavailable.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [err]);
        }

        ProjectTransitionResult? dirtyBlock = await HandleDirtyGuardAsync(DirtyProjectTransitionKind.ReloadReference, cancellationToken);
        if (dirtyBlock is not null)
        {
            return dirtyBlock;
        }

        return await LoadReferenceCoreAsync(_referenceSourceDirectory, isReload: true, cancellationToken);
    }

    public ProjectTransitionResult CopyReferenceToEditableProject(string? editableProjectName = null)
    {
        if (_accessMode != ProjectAccessMode.ReadOnlyReference)
        {
            var warn = Diagnostic.Create(
                WorkspaceDiagnosticCodes.ReferenceNotLoaded,
                DiagnosticSeverity.Warning,
                AnalysisStage.InputValidation,
                "Active project is already an editable project.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [warn]);
        }

        // ADR-0008: Copying a read-only reference to an editable model MUST clear result eligibility and selection.
        if (_activeResult?.Provenance.UnderlyingFrozenSourceKind == ResultSourceKind.FrozenMatlab)
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(),
                [Diagnostic.Create(WorkspaceDiagnosticCodes.TransitionFailedPreserved, DiagnosticSeverity.Warning,
                    AnalysisStage.InputValidation, "The frozen arbitrary mesh has no editable preset draft.")]);

        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: "Copied read-only reference to editable project; cleared result eligibility.");

        _suppressEditorTracking = true;
        try
        {
            _editor.ClearAttachedResult();
        }
        finally
        {
            _suppressEditorTracking = false;
        }

        _projectId = Guid.NewGuid();
        _projectName = string.IsNullOrWhiteSpace(editableProjectName)
            ? $"{_projectName} (Editable Copy)"
            : editableProjectName.Trim();
        _projectFilePath = null;
        _referenceSourceDirectory = null;
        _accessMode = ProjectAccessMode.Editable;
        _activeResult = null;
        _resultStaleness = ResultStalenessState.Current;
        _invalidationReasons.Clear();
        _savedBaselineInputHash = null;
        _isDirty = true;

        NotifyWorkspaceChanged($"Copied reference to editable project '{_projectName}'; cleared result eligibility.");
        return new ProjectTransitionResult(ExecutionStatus.Completed, false, BuildSnapshot(), []);
    }

    public async Task<ProjectTransitionResult> CloseProjectAsync(CancellationToken cancellationToken = default)
    {
        ProjectTransitionResult? dirtyBlock = await HandleDirtyGuardAsync(DirtyProjectTransitionKind.CloseProject, cancellationToken);
        if (dirtyBlock is not null)
        {
            return dirtyBlock;
        }

        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: "Closed active project.");

        _suppressEditorTracking = true;
        try
        {
            EditorDraftSnapshot.CreateCanonicalDefault().ApplyTo(_editor);
        }
        finally
        {
            _suppressEditorTracking = false;
        }

        _projectId = Guid.NewGuid();
        _projectName = DefaultUntitledProjectName;
        _projectFilePath = null;
        _referenceSourceDirectory = null;
        _accessMode = ProjectAccessMode.Editable;
        _activeResult = null;
        _resultStaleness = ResultStalenessState.Current;
        _invalidationReasons.Clear();
        _savedBaselineInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
        _isDirty = false;

        NotifyWorkspaceChanged("Closed project and reset to clean untitled workspace.");
        return new ProjectTransitionResult(ExecutionStatus.Completed, false, BuildSnapshot(), []);
    }

    public async Task<ProjectTransitionResult> RequestExitAsync(CancellationToken cancellationToken = default)
    {
        ProjectTransitionResult? dirtyBlock = await HandleDirtyGuardAsync(DirtyProjectTransitionKind.ExitApplication, cancellationToken);
        if (dirtyBlock is not null)
        {
            return dirtyBlock;
        }

        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: "Application exit confirmed.");
        NotifyWorkspaceChanged("Application exit approved.");
        return new ProjectTransitionResult(ExecutionStatus.Completed, false, BuildSnapshot(), []);
    }

    public OperationResult<WorkspaceResultDescriptor> AttachResultForCurrentProject(
        WorkspaceResultDescriptor result,
        bool asReadOnlyReference = false,
        string? referenceSourceDirectory = null,
        string? displayName = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Provenance.SourceKind == ResultSourceKind.Synthetic && !_syntheticDevelopmentMode)
        {
            return OperationResult<WorkspaceResultDescriptor>.Failed([
                Diagnostic.Create(
                    WorkspaceDiagnosticCodes.SelectionSyntheticRequiresDevMode,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    "Synthetic results are only permitted when explicit development/test mode is enabled.")
            ]);
        }

        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: $"Attached result '{result.ResultId}' ({result.Provenance.SourceKind}).");

        if (asReadOnlyReference)
        {
            _projectId = Guid.NewGuid();
            _accessMode = ProjectAccessMode.ReadOnlyReference;
            _referenceSourceDirectory = string.IsNullOrWhiteSpace(referenceSourceDirectory) ? null : referenceSourceDirectory.Trim();
            _projectFilePath = null;
            _isDirty = false;
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                _projectName = displayName.Trim();
            }
        }

        _activeResult = RebindDescriptorToCurrentVersion(result, result.StalenessState);
        _resultStaleness = result.StalenessState;
        _invalidationReasons.Clear();

        if (_activeResult.AnalysisResult is not null && !string.IsNullOrWhiteSpace(_activeResult.BoundInputHash))
        {
            _suppressEditorTracking = true;
            try
            {
                _editor.AttachResult(_activeResult.AnalysisResult, _activeResult.BoundInputHash);
            }
            finally
            {
                _suppressEditorTracking = false;
            }
        }

        NotifyWorkspaceChanged($"Attached result '{_activeResult.ResultId}' ({_activeResult.Provenance.SourceKind}).");
        return OperationResult<WorkspaceResultDescriptor>.Succeeded(_activeResult);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _editor.PropertyChanged -= OnEditorPropertyChanged;
        _editor.Material.InputChanged -= OnSubEditorInputChanged;
        _editor.Section.InputChanged -= OnSubEditorInputChanged;
        _editor.Loading.InputChanged -= OnSubEditorInputChanged;
        _editor.AnalysisMode.InputChanged -= OnSubEditorInputChanged;

        lock (_asyncGate)
        {
            _activeOperationCts.Cancel();
            _activeOperationCts.Dispose();
        }
    }

    private async Task<ProjectTransitionResult> LoadReferenceCoreAsync(
        string directoryPath,
        bool isReload,
        CancellationToken cancellationToken)
    {
        WorkspaceAsyncToken asyncToken = BeginAsyncOperation(isReload ? "ReloadReference" : "ImportReference", cancellationToken);
        OperationResult<LoadedReferenceDataset> importResult;
        try
        {
            importResult = await _referenceDataPort.ImportFrozenReferenceAsync(directoryPath, asyncToken.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            var cancelDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.AsyncOperationCancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.Storage,
                "Reference import was cancelled; original project preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Cancelled, true, BuildSnapshot(), [cancelDiag]);
        }
        catch (Exception ex)
        {
            var failDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.TransitionFailedPreserved,
                DiagnosticSeverity.Error,
                AnalysisStage.Storage,
                $"Reference import failed ({ex.Message}); original project preserved.");
            NotifyWorkspaceChanged("Reference import failed; original project preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), [failDiag]);
        }

        if (!CanApplyAsyncResult(asyncToken))
        {
            _discardedStaleAsyncResultCount++;
            var staleDiag = Diagnostic.Create(
                WorkspaceDiagnosticCodes.AsyncResultStaleDiscarded,
                DiagnosticSeverity.Info,
                AnalysisStage.Storage,
                "Reference import completed after workspace state changed; stale completion discarded.");
            NotifyWorkspaceChanged("Discarded stale reference import completion.");
            return new ProjectTransitionResult(ExecutionStatus.Cancelled, false, BuildSnapshot(), [staleDiag]);
        }

        if (!importResult.IsSuccess || importResult.Value is null)
        {
            NotifyWorkspaceChanged("Reference import validation failed; original project preserved.");
            return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), importResult.Diagnostics);
        }

        LoadedReferenceDataset dataset = importResult.Value;
        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: $"Loaded read-only reference '{dataset.DisplayName}'.");

        if (dataset.ReferenceModelDraft is not null)
        {
            _suppressEditorTracking = true;
            try
            {
                dataset.ReferenceModelDraft.ApplyTo(_editor);
            }
            finally
            {
                _suppressEditorTracking = false;
            }
        }

        _projectId = Guid.NewGuid();
        _projectName = string.IsNullOrWhiteSpace(dataset.DisplayName) ? dataset.ResultDescriptor.Provenance.DatasetId : dataset.DisplayName.Trim();
        _projectFilePath = null;
        _referenceSourceDirectory = dataset.SourceDirectoryPath;
        _accessMode = ProjectAccessMode.ReadOnlyReference;
        _activeResult = RebindDescriptorToCurrentVersion(dataset.ResultDescriptor, ResultStalenessState.Current);
        _resultStaleness = ResultStalenessState.Current;
        _invalidationReasons.Clear();
        _savedBaselineInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
        _isDirty = false;

        NotifyWorkspaceChanged($"Loaded read-only reference '{_projectName}'.");
        return new ProjectTransitionResult(ExecutionStatus.Completed, false, BuildSnapshot(), dataset.Diagnostics);
    }

    private async Task<ProjectTransitionResult?> HandleDirtyGuardAsync(
        DirtyProjectTransitionKind transitionKind,
        CancellationToken cancellationToken)
    {
        if (!_isDirty)
        {
            return null;
        }

        var promptRequest = new DirtyProjectPromptRequest(
            ProjectName: _projectName,
            ProjectFilePath: _projectFilePath,
            TransitionKind: transitionKind,
            IsSaveSupported: _storagePort.IsAvailable);

        DirtyProjectDecision decision = await _dirtyPrompt.ConfirmAsync(promptRequest, cancellationToken);
        switch (decision)
        {
            case DirtyProjectDecision.Discard:
                return null;

            case DirtyProjectDecision.Save:
                ProjectTransitionResult saveOutcome = await SaveProjectAsync(cancellationToken: cancellationToken);
                if (!saveOutcome.IsSuccess)
                {
                    var combined = new List<Diagnostic>(saveOutcome.Diagnostics)
                    {
                        Diagnostic.Create(
                            WorkspaceDiagnosticCodes.DirtySaveFailedPreserved,
                            DiagnosticSeverity.Error,
                            AnalysisStage.Storage,
                            $"Transition '{transitionKind}' aborted because save failed; original project preserved.")
                    };
                    return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(), Array.AsReadOnly(combined.ToArray()));
                }

                return null;

            case DirtyProjectDecision.Cancel:
            default:
                var cancelDiag = Diagnostic.Create(
                    WorkspaceDiagnosticCodes.DirtyTransitionCancelled,
                    DiagnosticSeverity.Info,
                    AnalysisStage.Storage,
                    $"Transition '{transitionKind}' cancelled by user; unsaved edits preserved.");
                NotifyWorkspaceChanged($"Cancelled '{transitionKind}'; unsaved edits preserved.");
                return new ProjectTransitionResult(ExecutionStatus.Cancelled, true, BuildSnapshot(), [cancelDiag]);
        }
    }

    private void OnSubEditorInputChanged(object? sender, string reason)
    {
        if (_suppressEditorTracking || _disposed)
        {
            return;
        }

        // Pure display unit conversions pass string.Empty / null and keep CanonicalInputHash identical.
        string? currentHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
        if (string.IsNullOrWhiteSpace(reason) &&
            currentHash is not null &&
            string.Equals(currentHash, _savedBaselineInputHash, StringComparison.Ordinal) &&
            !_isDirty)
        {
            return;
        }

        HandleCanonicalEdit(string.IsNullOrWhiteSpace(reason) ? "Editor input modified." : reason);
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressEditorTracking || _disposed)
        {
            return;
        }

        if (e.PropertyName is nameof(DesktopEditorViewModel.CaseId)
            or nameof(DesktopEditorViewModel.CaseOrigin)
            or nameof(DesktopEditorViewModel.InputSource))
        {
            HandleCanonicalEdit($"Project metadata '{e.PropertyName}' modified.");
        }
    }

    private void HandleCanonicalEdit(string changeReason)
    {
        InvalidateAsyncAndClearSelection(bumpEditVersion: true, reason: changeReason);

        if (_accessMode == ProjectAccessMode.Editable)
        {
            _isDirty = true;
        }

        if (_activeResult is not null)
        {
            _resultStaleness = ResultStalenessState.StaleRequiresRecompute;
            _activeResult = RebindDescriptorToCurrentVersion(_activeResult, ResultStalenessState.StaleRequiresRecompute);
            if (!_invalidationReasons.Contains(changeReason, StringComparer.Ordinal))
            {
                _invalidationReasons.Add(changeReason);
            }
        }

        NotifyWorkspaceChanged(changeReason);
    }

    private void InvalidateAsyncAndClearSelection(bool bumpEditVersion, string reason)
    {
        lock (_asyncGate)
        {
            CancelAndReplaceOperationCtsLocked();
            _operationGeneration++;
            if (bumpEditVersion)
            {
                _editVersion++;
                _cfsmAnnotations.Clear();
                _cfsmAnnotationRevision++;
            }
        }

        ClearSelectionInternal(reason);
    }

    private bool ClearSelectionInternal(string reason)
    {
        if (_activeSelection is null)
        {
            return false;
        }

        ModeSelectionKey previous = _activeSelection;
        _activeSelection = null;
        _cfsmSelectionRevision++;
        SelectionChanged?.Invoke(this, new ModeSelectionChangedEventArgs(previous, null, reason));
        return true;
    }

    private void CancelAndReplaceOperationCtsLocked()
    {
        CancellationTokenSource oldCts = _activeOperationCts;
        _activeOperationCts = new CancellationTokenSource();
        try
        {
            oldCts.Cancel();
        }
        finally
        {
            oldCts.Dispose();
        }
    }

    private IReadOnlyList<Diagnostic> ValidateSelectionKeyAgainstActiveResult(ModeSelectionKey key)
    {
        var errors = new List<Diagnostic>();

        if (_activeResult is null)
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionNoActiveResult,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "No result is attached to the active workspace."));
            return errors;
        }

        if (_resultStaleness != ResultStalenessState.Current || _activeResult.StalenessState != ResultStalenessState.Current)
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionResultStale,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Active result is stale after edits; selection is blocked until recomputed or reloaded."));
        }

        if (key.SourceKind == ResultSourceKind.Synthetic && !_syntheticDevelopmentMode)
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionSyntheticRequiresDevMode,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Synthetic mode selection is blocked outside explicit development/test mode."));
        }

        ResultProvenanceDescriptor provenance = _activeResult.Provenance;
        if (key.SourceKind != provenance.SourceKind)
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionCrossSourceMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Selection source '{key.SourceKind}' does not match active result source '{provenance.SourceKind}'."));
        }

        if (!string.Equals(key.DatasetId, provenance.DatasetId, StringComparison.Ordinal))
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionDatasetMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Selection dataset '{key.DatasetId}' does not match active dataset '{provenance.DatasetId}'."));
        }

        if (!string.Equals(key.ModelId, provenance.ModelId, StringComparison.Ordinal))
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionModelMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Selection model '{key.ModelId}' does not match active model '{provenance.ModelId}'."));
        }

        if (!string.Equals(key.ResultDigestSha256, provenance.ResultDigestSha256, StringComparison.Ordinal))
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionDigestMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                "Selection result digest SHA-256 does not match active result digest."));
        }

        if (key.ProjectVersion != _editVersion)
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionProjectVersionMismatch,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Selection project version {key.ProjectVersion} does not match current workspace edit version {_editVersion}."));
        }

        if (_activeResult.LengthCount is int lengthCount && key.OriginalLengthIndex >= lengthCount)
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionIndexOutOfRange,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Original length index {key.OriginalLengthIndex} exceeds active result length count {lengthCount}."));
        }

        if (_activeResult.ModeCountPerLength is int modeCount && key.OriginalModeNumber > modeCount)
        {
            errors.Add(Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionIndexOutOfRange,
                DiagnosticSeverity.Error,
                AnalysisStage.ModeReconstruction,
                $"Original mode number {key.OriginalModeNumber} exceeds active result mode count {modeCount}."));
        }

        return errors;
    }

    private OperationResult<ResolvedEigenpair> RejectResolution(string code, string reason)
    {
        ClearSelectionInternal($"Resolution rejected: {code}");
        NotifyWorkspaceChanged($"Eigenpair resolution rejected ({code}).");
        return OperationResult<ResolvedEigenpair>.Failed([
            Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.ModeReconstruction, reason)
        ]);
    }

    private WorkspaceResultDescriptor RebindDescriptorToCurrentVersion(
        WorkspaceResultDescriptor descriptor,
        ResultStalenessState staleness)
    {
        return new WorkspaceResultDescriptor(
            resultId: descriptor.ResultId,
            provenance: descriptor.Provenance,
            boundProjectVersion: _editVersion,
            stalenessState: staleness,
            summaryClassificationStatus: descriptor.SummaryClassificationStatus,
            classificationNotice: descriptor.ClassificationNotice,
            isEligibleForDesignCodeInput: false,
            boundInputHash: descriptor.BoundInputHash,
            boundMeshHash: descriptor.BoundMeshHash,
            resultSectionMesh: descriptor.ResultSectionMesh,
            analysisResult: descriptor.AnalysisResult,
            lengthCount: descriptor.LengthCount,
            modeCountPerLength: descriptor.ModeCountPerLength)
        {
            IsRestoredFromProject = descriptor.IsRestoredFromProject
        };
    }

    private WorkspaceSnapshot BuildSnapshot()
    {
        return new WorkspaceSnapshot(
            ProjectId: _projectId,
            ProjectName: _projectName,
            ProjectFilePath: _projectFilePath,
            ReferenceSourceDirectory: _referenceSourceDirectory,
            AccessMode: _accessMode,
            IsDirty: _isDirty,
            EditVersion: _editVersion,
            OperationGeneration: _operationGeneration,
            CurrentInputHash: _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash,
            CurrentMeshHash: _editor.ActiveBuiltMesh?.ContentHash,
            IsInputValid: _editor.IsInputValid,
            ActiveResult: _activeResult,
            ActiveSelection: _activeSelection,
            ResultStaleness: _resultStaleness,
            DiscardedStaleAsyncResultCount: _discardedStaleAsyncResultCount,
            InvalidationReasons: Array.AsReadOnly(_invalidationReasons.ToArray()),
            LastChangeReason: _lastChangeReason);
    }

    private void NotifyWorkspaceChanged(string reason)
    {
        _lastChangeReason = reason;
        WorkspaceChanged?.Invoke(this, new WorkspaceChangedEventArgs(BuildSnapshot(), reason));
    }
}
