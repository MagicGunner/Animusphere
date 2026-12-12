using System.ComponentModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Modes.Localization;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Modes;

public enum ModeCfsmEvidenceLoadState
{
    ServiceUnavailable = 0,
    NoSelection = 1,
    Loading = 2,
    Ready = 3,
    Rejected = 4,
    Failed = 5
}

public sealed record ModeCfsmContributionItem(
    CfsmModalGroup Group,
    string GroupLabel,
    double ParticipationPercent,
    string ParticipationText,
    int BasisRank,
    string RankText,
    bool HasUsableComponentVector,
    string ComponentAvailabilityText,
    string? GroupNote);

public sealed record ModeCfsmClusterMemberTarget(
    int OriginalLengthIndex,
    int OriginalModeNumber,
    string Label,
    bool IsSelected,
    bool IsSelectable);

public sealed record ModeCfsmDiagnosticItem(
    string Code,
    DiagnosticSeverity Severity,
    AnalysisStage Stage,
    string Reason,
    string SummaryLine);

/// <summary>
/// K2-R3.3-UI presenter for optional cFSM decomposition evidence, single-root 3D component shape
/// selection (visual scaling only in 3D), cluster member navigation, and separate operator manual
/// annotations inside <see cref="Mode3DViewModel"/>.
/// Strictly binds via exact <see cref="ModeSelectionKey"/>, cancels in-flight requests on any
/// selection/workspace change, rejects stale or mismatched responses, forbids cluster component
/// shape display, and never alters ordinary FSM <see cref="ModeClassificationStatus.Unclassified"/>.
/// </summary>
public sealed class CfsmModeEvidenceViewModel : ObservableEditorObject, IDisposable
{
    private readonly IWorkspaceResultAccessor _workspace;
    private readonly ILocalizationService _localization;
    private readonly ICfsmModeEvidenceWorkspace? _evidenceWorkspace;
    private readonly Lock _gate = new();

    private CancellationTokenSource? _activeCts;
    private long _generation;
    private int _discardedStaleEvidenceCount;
    private bool _suppressShapeChanged;
    private bool _disposed;

    private ModeSelectionKey? _boundSelectionKey;
    private int? _expectedDofCount;
    private ModeCfsmEvidenceLoadState _loadState = ModeCfsmEvidenceLoadState.NoSelection;
    private CfsmModeEvidenceView? _loadedView;
    private string? _statusMessage;
    private IReadOnlyList<ModeCfsmContributionItem> _contributions = [];
    private IReadOnlyList<ModeCfsmClusterMemberTarget> _clusterMembers = [];
    private IReadOnlyList<ModeCfsmDiagnosticItem> _diagnostics = [];

    private IReadOnlyList<ModeLabeledOption<CfsmModalGroup?>> _shapeSourceOptions;
    private ModeLabeledOption<CfsmModalGroup?> _selectedShapeSourceOption;

    private readonly ModeLabeledOption<CfsmManualJudgment>[] _manualJudgmentOptions;
    private ModeLabeledOption<CfsmManualJudgment> _selectedManualJudgmentOption;
    private string _manualReasonText = string.Empty;
    private bool _isSavingManualAnnotation;
    private string? _manualSaveStatusMessage;
    private bool _manualSaveIsError;

    public CfsmModeEvidenceViewModel(
        IWorkspaceResultAccessor workspace,
        ILocalizationService localization,
        ICfsmModeEvidenceWorkspace? evidenceWorkspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(localization);

        _workspace = workspace;
        _localization = localization;
        _evidenceWorkspace = evidenceWorkspace;

        var fullModeOpt = new ModeLabeledOption<CfsmModalGroup?>(
            _localization.Get(ModesKeys.Cfsm.ShapeSourceFullMode),
            null);
        _shapeSourceOptions = [fullModeOpt];
        _selectedShapeSourceOption = fullModeOpt;

        _manualJudgmentOptions =
        [
            new(FormatManualJudgment(CfsmManualJudgment.Unclassified), CfsmManualJudgment.Unclassified),
            new(FormatManualJudgment(CfsmManualJudgment.Local), CfsmManualJudgment.Local),
            new(FormatManualJudgment(CfsmManualJudgment.Distortional), CfsmManualJudgment.Distortional),
            new(FormatManualJudgment(CfsmManualJudgment.Global), CfsmManualJudgment.Global),
            new(FormatManualJudgment(CfsmManualJudgment.Mixed), CfsmManualJudgment.Mixed),
            new(FormatManualJudgment(CfsmManualJudgment.Other), CfsmManualJudgment.Other)
        ];
        _selectedManualJudgmentOption = _manualJudgmentOptions[0];

        _localization.LanguageChanged += OnLanguageChanged;
        if (_evidenceWorkspace is ActiveProjectWorkspace annotationWorkspace)
            annotationWorkspace.CfsmAnnotationChanged += OnCfsmAnnotationChanged;
    }

    public event Action<CfsmModalGroup?>? ComponentShapeChanged;

    public bool IsServiceWired => _evidenceWorkspace is not null;

    public ModeCfsmEvidenceLoadState LoadState => _loadState;

    public ModeSelectionKey? BoundSelectionKey => _boundSelectionKey;

    public CfsmModeEvidenceView? LoadedView => _loadedView;

    public CfsmDecompositionResult? Decomposition => _loadedView?.Decomposition;

    public CfsmManualAnnotation? SavedManualAnnotation => _loadedView?.ManualAnnotation;

    public int DiscardedStaleEvidenceCount => Volatile.Read(ref _discardedStaleEvidenceCount);

    public long CurrentGeneration => Interlocked.Read(ref _generation);

    public bool HasActiveSelection => _boundSelectionKey is not null;

    public bool IsPanelVisible => _workspace.HasCurrentUsableResult && _boundSelectionKey is not null;

    public bool IsLoading => _loadState == ModeCfsmEvidenceLoadState.Loading;

    public bool HasLoadedEvidence => _loadState == ModeCfsmEvidenceLoadState.Ready && _loadedView is not null;

    public bool IsRejectedOrFailed => _loadState is ModeCfsmEvidenceLoadState.Rejected or ModeCfsmEvidenceLoadState.Failed;

    public bool IsDecompositionAvailable =>
        HasLoadedEvidence && _loadedView!.Decomposition.Status == CfsmDecompositionStatus.Available;

    public bool IsDecompositionUnclassified =>
        HasLoadedEvidence && _loadedView!.Decomposition.Status == CfsmDecompositionStatus.Unclassified;

    public bool IsDecompositionNotSupported =>
        HasLoadedEvidence && _loadedView!.Decomposition.Status == CfsmDecompositionStatus.NotSupported;

    public bool IsClusterSubspace =>
        HasLoadedEvidence && _loadedView!.Decomposition.OriginalModeNumbers.Count > 1;

    public bool HasContributions => _contributions.Count > 0;

    public IReadOnlyList<ModeCfsmContributionItem> Contributions => _contributions;

    public bool HasClusterMembers => _clusterMembers.Count > 0;

    public IReadOnlyList<ModeCfsmClusterMemberTarget> ClusterMembers => _clusterMembers;

    public bool HasDiagnostics => _diagnostics.Count > 0;

    public IReadOnlyList<ModeCfsmDiagnosticItem> Diagnostics => _diagnostics;

    public bool HasProjectionEvidence => HasLoadedEvidence && _loadedView!.Decomposition.Evidence is not null;

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(_statusMessage);

    public string StatusMessage => _statusMessage ?? string.Empty;

    // 3D Component Shape Selection (Strictly single-root only; never for clusters)
    public IReadOnlyList<ModeLabeledOption<CfsmModalGroup?>> ShapeSourceOptions => _shapeSourceOptions;

    public ModeLabeledOption<CfsmModalGroup?> SelectedShapeSourceOption
    {
        get => _selectedShapeSourceOption;
        set
        {
            if (value is null || ReferenceEquals(_selectedShapeSourceOption, value))
            {
                return;
            }

            // Defense-in-depth: never allow selecting a component shape on a cluster or non-available result.
            if (value.Value is not null && (!IsDecompositionAvailable || IsClusterSubspace))
            {
                return;
            }

            _selectedShapeSourceOption = value;
            RaiseAll();
            if (!_suppressShapeChanged)
            {
                ComponentShapeChanged?.Invoke(value.Value);
            }
        }
    }

    public CfsmModalGroup? SelectedComponentGroup => _selectedShapeSourceOption.Value;

    public bool HasUsableComponentShapes => _shapeSourceOptions.Count > 1 && IsDecompositionAvailable && !IsClusterSubspace;

    public bool ShowComponentAbsentNote =>
        IsDecompositionAvailable && !IsClusterSubspace && !HasUsableComponentShapes;

    // Localized Headings & Labels
    public string SectionComputedTitle => _localization.Get(ModesKeys.Cfsm.SectionComputed);
    public string SectionManualTitle => _localization.Get(ModesKeys.Cfsm.SectionManual);
    public string SolverBoundaryNoticeText => _localization.Get(ModesKeys.Cfsm.SolverBoundaryNotice);
    public string ComputedDisclaimerText => _localization.Get(ModesKeys.Cfsm.ComputedDisclaimer);
    public string ClusterMembersHeading => _localization.Get(ModesKeys.Cfsm.ClusterMembersHeading);
    public string ShapeSourceLabel => _localization.Get(ModesKeys.Cfsm.ShapeSourceLabel);
    public string ShapeSourceAbsentNoteText => _localization.Get(ModesKeys.Cfsm.ShapeSourceAbsentNote);
    public string ContributionsHeading => _localization.Get(ModesKeys.Cfsm.ContributionsHeading);
    public string ProjectionHeading => _localization.Get(ModesKeys.Cfsm.ProjectionHeading);
    public string DiagnosticsHeading => _localization.Get(ModesKeys.Cfsm.DiagnosticsHeading);
    public string ManualDisclaimerText => _localization.Get(ModesKeys.Cfsm.ManualDisclaimer);
    public string ManualJudgmentLabel => _localization.Get(ModesKeys.Cfsm.ManualJudgmentLabel);
    public string ManualReasonLabel => _localization.Get(ModesKeys.Cfsm.ManualReasonLabel);
    public string ManualReasonWatermark => _localization.Get(ModesKeys.Cfsm.ManualReasonWatermark);
    public string ManualSaveButtonText => _localization.Get(ModesKeys.Cfsm.ManualSaveButton);

    public string SelectionKeySummaryText
    {
        get
        {
            if (_boundSelectionKey is not { } key)
            {
                return _localization.Get(ModesKeys.Cfsm.NoSelectionNotice);
            }

            string cluster = string.IsNullOrWhiteSpace(key.ClusterOrBasisId) ? "—" : key.ClusterOrBasisId;
            return _localization.Format(
                ModesKeys.Cfsm.SelectionKeyFormat,
                key.DisplayLengthOrdinal,
                key.OriginalLengthIndex,
                key.OriginalModeNumber,
                cluster,
                key.DatasetId,
                key.ModelId,
                ShortDigest(key.ResultDigestSha256),
                key.ProjectVersion);
        }
    }

    public string DecompositionStatusBadgeText => _loadState switch
    {
        ModeCfsmEvidenceLoadState.ServiceUnavailable => _localization.Get(ModesKeys.Cfsm.StatusServiceUnavailable),
        ModeCfsmEvidenceLoadState.NoSelection => _localization.Get(ModesKeys.Cfsm.NoSelectionNotice),
        ModeCfsmEvidenceLoadState.Loading => _localization.Get(ModesKeys.Cfsm.StatusLoading),
        ModeCfsmEvidenceLoadState.Rejected => _localization.Get(ModesKeys.Cfsm.StatusRejected),
        ModeCfsmEvidenceLoadState.Failed => _localization.Get(ModesKeys.Cfsm.StatusFailed),
        ModeCfsmEvidenceLoadState.Ready when _loadedView is { } view => view.Decomposition.Status switch
        {
            CfsmDecompositionStatus.Available => _localization.Get(ModesKeys.Cfsm.StatusAvailable),
            CfsmDecompositionStatus.NotSupported => _localization.Get(ModesKeys.Cfsm.StatusNotSupported),
            _ => _localization.Get(ModesKeys.Cfsm.StatusUnclassified)
        },
        _ => _localization.Get(ModesKeys.Cfsm.StatusUnclassified)
    };

    public string RootScopeSummaryText
    {
        get
        {
            if (!HasLoadedEvidence)
            {
                return string.Empty;
            }

            CfsmDecompositionResult decomp = _loadedView!.Decomposition;
            if (decomp.OriginalModeNumbers.Count == 0)
            {
                var diagnostic = decomp.Diagnostics.FirstOrDefault();
                return diagnostic?.Code == "CfsmBasis.Rounded"
                    ? _localization.Get(ModesKeys.Cfsm.Rounded)
                    : diagnostic?.Reason ?? string.Empty;
            }

            if (IsClusterSubspace)
            {
                string clusterIdText = decomp.ClusterId is { } cid
                    ? cid.ToString(CultureInfo.InvariantCulture)
                    : (_boundSelectionKey?.ClusterOrBasisId ?? "—");
                string members = string.Join(", ", decomp.OriginalModeNumbers.Select(m => $"M{m}"));
                return _localization.Format(ModesKeys.Cfsm.ClusterScopeFormat, clusterIdText, members);
            }

            int modeNum = decomp.OriginalModeNumbers.Count == 1
                ? decomp.OriginalModeNumbers[0]
                : (_boundSelectionKey?.OriginalModeNumber ?? 0);
            return _localization.Format(
                ModesKeys.Cfsm.SimpleRootScopeFormat,
                modeNum,
                _localization.Get(HasUsableComponentShapes
                    ? ModesKeys.Cfsm.ComponentAvailableShort
                    : ModesKeys.Cfsm.ComponentAbsentShort));
        }
    }

    public string ClusterComponentNoticeText => IsClusterSubspace
        ? _localization.Get(ModesKeys.Cfsm.ClusterNoComponentNotice)
        : string.Empty;

    public string ProjectionMetricLineText => _loadedView?.Decomposition.Evidence is { } ev
        ? _localization.Format(
            ModesKeys.Cfsm.ProjectionMetricFormat,
            ev.Definition.MetricId,
            ev.Definition.BasisConfigurationId,
            ev.Definition.ToleranceVersion)
        : string.Empty;

    public string ProjectionReferenceLineText => _loadedView?.Decomposition.Evidence is { } ev
        ? _localization.Format(
            ModesKeys.Cfsm.ProjectionReferenceFormat,
            ev.Definition.MethodVersion,
            ShortDigest(ev.Definition.ReferenceCommit))
        : string.Empty;

    public string ReconstructionResidualText => _loadedView?.Decomposition.Evidence is { } ev
        ? _localization.Format(
            ModesKeys.Cfsm.ResidualFormat,
            ev.RelativeReconstructionResidual.ToString("E3", CultureInfo.InvariantCulture))
        : string.Empty;

    public string SubspaceAngleText
    {
        get
        {
            if (_loadedView?.Decomposition.Evidence is not { } ev)
            {
                return string.Empty;
            }

            return ev.MaximumSubspaceAngleRadians is { } rad
                ? _localization.Format(ModesKeys.Cfsm.SubspaceAngleFormat, rad.ToString("E3", CultureInfo.InvariantCulture))
                : _localization.Get(ModesKeys.Cfsm.SubspaceAngleAbsent);
        }
    }

    public string ReliabilityReasonText
    {
        get
        {
            if (_loadedView?.Decomposition.Evidence is not { } ev)
            {
                return string.Empty;
            }

            string reason = string.IsNullOrWhiteSpace(ev.ReliabilityReason) ? "—" : ev.ReliabilityReason.Trim();
            return _localization.Format(ModesKeys.Cfsm.ReliabilityReasonFormat, reason);
        }
    }

    // Separate Manual Annotation State & Draft
    public bool HasSavedManualAnnotation => HasLoadedEvidence && _loadedView!.ManualAnnotation is not null;

    public string SavedManualJudgmentBadgeText => SavedManualAnnotation is { } ann
        ? _localization.Format(ModesKeys.Cfsm.ManualSavedJudgmentFormat, FormatManualJudgment(ann.Judgment))
        : _localization.Get(ModesKeys.Cfsm.ManualDefaultUnclassified);

    public string SavedManualReasonText => SavedManualAnnotation is { } ann
        ? _localization.Format(ModesKeys.Cfsm.ManualSavedReasonFormat, ann.Reason)
        : string.Empty;

    public string SavedManualRecordedUtcText => SavedManualAnnotation is { } ann
        ? _localization.Format(ModesKeys.Cfsm.ManualSavedTimestampFormat, ann.RecordedUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture))
        : string.Empty;

    public IReadOnlyList<ModeLabeledOption<CfsmManualJudgment>> ManualJudgmentOptions => _manualJudgmentOptions;

    public ModeLabeledOption<CfsmManualJudgment> SelectedManualJudgmentOption
    {
        get => _selectedManualJudgmentOption;
        set
        {
            if (value is not null && !ReferenceEquals(_selectedManualJudgmentOption, value))
            {
                _selectedManualJudgmentOption = value;
                RaiseAll();
            }
        }
    }

    public string ManualReasonText
    {
        get => _manualReasonText;
        set
        {
            string next = value ?? string.Empty;
            if (!string.Equals(_manualReasonText, next, StringComparison.Ordinal))
            {
                _manualReasonText = next;
                RaiseAll();
            }
        }
    }

    public bool IsSavingManualAnnotation => _isSavingManualAnnotation;

    public bool CanEditManualAnnotation =>
        IsServiceWired &&
        _workspace.HasCurrentUsableResult &&
        _boundSelectionKey is not null &&
        HasLoadedEvidence &&
        !_isSavingManualAnnotation;

    public bool CanSaveManualAnnotation =>
        CanEditManualAnnotation &&
        !string.IsNullOrWhiteSpace(_manualReasonText);

    public string ManualReasonValidationHint =>
        CanEditManualAnnotation && string.IsNullOrWhiteSpace(_manualReasonText)
            ? _localization.Get(ModesKeys.Cfsm.ManualReasonRequiredHint)
            : string.Empty;

    public bool HasManualReasonValidationHint => !string.IsNullOrWhiteSpace(ManualReasonValidationHint);

    public bool HasManualSaveStatus => !string.IsNullOrWhiteSpace(_manualSaveStatusMessage);

    public string ManualSaveStatusText => _manualSaveStatusMessage ?? string.Empty;

    public bool ManualSaveIsError => _manualSaveIsError;

    public string FormatModalGroup(CfsmModalGroup group) => group switch
    {
        CfsmModalGroup.Local => _localization.Get(ModesKeys.Cfsm.GroupLocal),
        CfsmModalGroup.Distortional => _localization.Get(ModesKeys.Cfsm.GroupDistortional),
        CfsmModalGroup.Global => _localization.Get(ModesKeys.Cfsm.GroupGlobal),
        CfsmModalGroup.Other => _localization.Get(ModesKeys.Cfsm.GroupOther),
        _ => group.ToString()
    };

    /// <summary>
    /// Synchronizes evidence state with the active 3D scene's <see cref="ModeSelectionKey"/> and
    /// <see cref="DofMap.TotalDofCount"/>. Clears stale evidence and resets component shape to Full Mode
    /// whenever the scene is cleared or the selection changes.
    /// </summary>
    public void SynchronizeForSelection(ModeSelectionKey? selection, int? expectedDofCount)
    {
        if (_disposed)
        {
            return;
        }

        _expectedDofCount = expectedDofCount;

        WorkspaceSnapshot snapshot = _workspace.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _workspace.ActiveResult;

        bool hasUsableSelection =
            _workspace.HasCurrentUsableResult &&
            activeResult is not null &&
            selection is not null &&
            Equals(_workspace.ActiveSelection, selection) &&
            MatchesActiveResult(selection, activeResult, snapshot.EditVersion);

        if (!hasUsableSelection)
        {
            CancelInFlightAndBumpGeneration();
            ClearState(null, ModeCfsmEvidenceLoadState.NoSelection, null);
            return;
        }

        if (_evidenceWorkspace is null)
        {
            CancelInFlightAndBumpGeneration();
            ClearState(
                selection,
                ModeCfsmEvidenceLoadState.ServiceUnavailable,
                _localization.Get(ModesKeys.Cfsm.ServiceUnavailableDetail));
            return;
        }

        if (_loadState == ModeCfsmEvidenceLoadState.Ready &&
            _loadedView is not null &&
            Equals(_boundSelectionKey, selection))
        {
            return;
        }

        _ = RefreshEvidenceAsync();
    }

    public async Task<bool> RefreshEvidenceAsync(CancellationToken externalCancellationToken = default)
    {
        if (_disposed)
        {
            return false;
        }

        WorkspaceSnapshot snapshot = _workspace.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _workspace.ActiveResult;
        ModeSelectionKey? requestedKey = _workspace.ActiveSelection;

        if (!_workspace.HasCurrentUsableResult ||
            activeResult is null ||
            requestedKey is null ||
            !MatchesActiveResult(requestedKey, activeResult, snapshot.EditVersion))
        {
            CancelInFlightAndBumpGeneration();
            ClearState(null, ModeCfsmEvidenceLoadState.NoSelection, null);
            return false;
        }

        if (_evidenceWorkspace is null)
        {
            CancelInFlightAndBumpGeneration();
            ClearState(
                requestedKey,
                ModeCfsmEvidenceLoadState.ServiceUnavailable,
                _localization.Get(ModesKeys.Cfsm.ServiceUnavailableDetail));
            return false;
        }

        (long generation, CancellationToken syncToken) = BeginNextGeneration();
        using var linked = externalCancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(syncToken, externalCancellationToken)
            : null;
        CancellationToken ct = linked?.Token ?? syncToken;

        _boundSelectionKey = requestedKey;
        _loadedView = null;
        _contributions = [];
        _clusterMembers = [];
        _diagnostics = [];
        _loadState = ModeCfsmEvidenceLoadState.Loading;
        _statusMessage = null;
        _isSavingManualAnnotation = false;
        _manualSaveStatusMessage = null;
        _manualSaveIsError = false;
        ResetShapeSourceOptionsToFullOnly(notifyEvent: false);
        ResetManualDraftToDefault();
        RaiseAll();

        OperationResult<CfsmModeEvidenceView> outcome;
        try
        {
            outcome = await _evidenceWorkspace.ReadAsync(requestedKey, ct);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref _discardedStaleEvidenceCount);
            return false;
        }
        catch (Exception ex)
        {
            if (IsStale(generation, ct, requestedKey))
            {
                Interlocked.Increment(ref _discardedStaleEvidenceCount);
                return false;
            }

            _loadState = ModeCfsmEvidenceLoadState.Failed;
            _statusMessage = _localization.Format(ModesKeys.Cfsm.ReadFailedFormat, ex.Message);
            _diagnostics =
            [
                new ModeCfsmDiagnosticItem(
                    "CFSM_UI_READ_EXCEPTION",
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeClassification,
                    ex.Message,
                    $"CFSM_UI_READ_EXCEPTION: {ex.Message}")
            ];
            RaiseAll();
            return false;
        }

        if (IsStale(generation, ct, requestedKey))
        {
            Interlocked.Increment(ref _discardedStaleEvidenceCount);
            return false;
        }

        if (!outcome.IsSuccess || outcome.Value is null)
        {
            _loadedView = null;
            _contributions = [];
            _clusterMembers = [];
            _diagnostics = MapDiagnostics(outcome.Diagnostics);
            bool staleCode = outcome.Diagnostics.Any(d =>
                d.Code.Contains("STALE", StringComparison.OrdinalIgnoreCase) ||
                d.Code.Contains("MISMATCH", StringComparison.OrdinalIgnoreCase) ||
                d.Code.Contains("VERSION", StringComparison.OrdinalIgnoreCase));
            _loadState = staleCode ? ModeCfsmEvidenceLoadState.Rejected : ModeCfsmEvidenceLoadState.Failed;
            _statusMessage = outcome.Diagnostics.Count > 0
                ? string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"))
                : _localization.Get(ModesKeys.Cfsm.StatusFailed);
            if (staleCode)
            {
                Interlocked.Increment(ref _discardedStaleEvidenceCount);
            }

            RaiseAll();
            return false;
        }

        CfsmModeEvidenceView view = outcome.Value;
        string? validationFailure = ValidateEvidenceView(view, requestedKey);
        if (validationFailure is not null)
        {
            Interlocked.Increment(ref _discardedStaleEvidenceCount);
            _loadedView = null;
            _contributions = [];
            _clusterMembers = [];
            _loadState = ModeCfsmEvidenceLoadState.Rejected;
            _statusMessage = validationFailure;
            _diagnostics =
            [
                new ModeCfsmDiagnosticItem(
                    "CFSM_UI_STALE_OR_MISMATCHED_KEY",
                    DiagnosticSeverity.Error,
                    AnalysisStage.ModeClassification,
                    validationFailure,
                    $"CFSM_UI_STALE_OR_MISMATCHED_KEY: {validationFailure}")
            ];
            RaiseAll();
            return false;
        }

        ApplyValidatedView(view);
        return true;
    }

    public async Task<bool> SaveManualAnnotationAsync(CancellationToken externalCancellationToken = default)
    {
        if (_disposed)
        {
            return false;
        }

        if (_evidenceWorkspace is null)
        {
            _manualSaveIsError = true;
            _manualSaveStatusMessage = _localization.Get(ModesKeys.Cfsm.ServiceUnavailableDetail);
            RaiseAll();
            return false;
        }

        string trimmedReason = _manualReasonText.Trim();
        if (string.IsNullOrWhiteSpace(trimmedReason))
        {
            _manualSaveIsError = true;
            _manualSaveStatusMessage = _localization.Get(ModesKeys.Cfsm.ManualReasonRequiredHint);
            RaiseAll();
            return false;
        }

        WorkspaceSnapshot snapshot = _workspace.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _workspace.ActiveResult;
        ModeSelectionKey? requestedKey = _workspace.ActiveSelection;

        if (!_workspace.HasCurrentUsableResult ||
            activeResult is null ||
            requestedKey is null ||
            !HasLoadedEvidence ||
            !Equals(_boundSelectionKey, requestedKey) ||
            !MatchesActiveResult(requestedKey, activeResult, snapshot.EditVersion))
        {
            Interlocked.Increment(ref _discardedStaleEvidenceCount);
            _manualSaveIsError = true;
            _manualSaveStatusMessage = _localization.Get(ModesKeys.Cfsm.ManualSaveStaleRejected);
            RaiseAll();
            return false;
        }

        long expectedGeneration = Interlocked.Read(ref _generation);
        CancellationToken syncToken = GetCurrentCancellationToken();
        using var linked = externalCancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(syncToken, externalCancellationToken)
            : null;
        CancellationToken ct = linked?.Token ?? syncToken;

        CfsmManualJudgment judgment = _selectedManualJudgmentOption.Value;
        _isSavingManualAnnotation = true;
        _manualSaveIsError = false;
        _manualSaveStatusMessage = null;
        RaiseAll();

        OperationResult<CfsmManualAnnotation> saveOutcome;
        try
        {
            saveOutcome = await _evidenceWorkspace.SaveManualAnnotationAsync(requestedKey, judgment, trimmedReason, ct);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref _discardedStaleEvidenceCount);
            if (expectedGeneration == Interlocked.Read(ref _generation))
            {
                _isSavingManualAnnotation = false;
                RaiseAll();
            }

            return false;
        }
        catch (Exception ex)
        {
            if (IsStale(expectedGeneration, ct, requestedKey))
            {
                Interlocked.Increment(ref _discardedStaleEvidenceCount);
                return false;
            }

            _isSavingManualAnnotation = false;
            _manualSaveIsError = true;
            _manualSaveStatusMessage = _localization.Format(ModesKeys.Cfsm.ManualSaveFailedFormat, ex.Message);
            RaiseAll();
            return false;
        }

        if (IsStale(expectedGeneration, ct, requestedKey))
        {
            Interlocked.Increment(ref _discardedStaleEvidenceCount);
            return false;
        }

        _isSavingManualAnnotation = false;

        if (!saveOutcome.IsSuccess || saveOutcome.Value is null)
        {
            _manualSaveIsError = true;
            string detail = saveOutcome.Diagnostics.Count > 0
                ? string.Join("; ", saveOutcome.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"))
                : _localization.Get(ModesKeys.Cfsm.StatusFailed);
            _manualSaveStatusMessage = _localization.Format(ModesKeys.Cfsm.ManualSaveFailedFormat, detail);
            RaiseAll();
            return false;
        }

        if (_loadedView is not null)
        {
            _loadedView = _loadedView with { ManualAnnotation = saveOutcome.Value };
            SyncManualDraftFromSaved(saveOutcome.Value);
        }

        _manualSaveIsError = false;
        _manualSaveStatusMessage = _localization.Format(
            ModesKeys.Cfsm.ManualSaveSucceededFormat,
            FormatManualJudgment(saveOutcome.Value.Judgment));
        RaiseAll();
        return true;
    }

    public bool TrySelectClusterMember(int originalLengthIndex, int originalModeNumber)
    {
        WorkspaceSnapshot snapshot = _workspace.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _workspace.ActiveResult;
        ModeSelectionKey? currentKey = _boundSelectionKey ?? _workspace.ActiveSelection;
        if (!_workspace.HasCurrentUsableResult || activeResult is null || currentKey is null)
        {
            return false;
        }

        string? clusterId = currentKey.ClusterOrBasisId;
        LengthParameterKind lengthKind = currentKey.LengthKind;
        if (activeResult.AnalysisResult is { } ar &&
            originalLengthIndex >= 0 &&
            originalLengthIndex < ar.Points.Count)
        {
            LengthAnalysisPointResult pt = ar.Points[originalLengthIndex];
            lengthKind = pt.LengthKind;
            BucklingMode? mode = pt.Modes.FirstOrDefault(m => m.ModeIndex == originalModeNumber);
            if (mode is not null && mode.ClusterId > 0)
            {
                clusterId = mode.ClusterId.ToString(CultureInfo.InvariantCulture);
            }
        }
        else if (_loadedView?.Decomposition.ClusterId is { } cid)
        {
            clusterId = cid.ToString(CultureInfo.InvariantCulture);
        }

        var nextKey = new ModeSelectionKey(
            activeResult.Provenance.SourceKind,
            activeResult.Provenance.DatasetId,
            activeResult.Provenance.ModelId,
            activeResult.Provenance.ResultDigestSha256,
            lengthKind,
            originalLengthIndex,
            originalModeNumber,
            clusterId,
            snapshot.EditVersion);

        return _workspace.TrySelectMode(nextKey).IsSuccess;
    }

    public bool SelectComponentShape(CfsmModalGroup? group)
    {
        ModeLabeledOption<CfsmModalGroup?>? match = _shapeSourceOptions.FirstOrDefault(o => o.Value == group);
        if (match is null)
        {
            return false;
        }

        SelectedShapeSourceOption = match;
        return _selectedShapeSourceOption.Value == group;
    }

    public void SelectManualJudgment(CfsmManualJudgment judgment)
    {
        ModeLabeledOption<CfsmManualJudgment>? match = _manualJudgmentOptions.FirstOrDefault(o => o.Value == judgment);
        if (match is not null)
        {
            SelectedManualJudgmentOption = match;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _localization.LanguageChanged -= OnLanguageChanged;
        if (_evidenceWorkspace is ActiveProjectWorkspace annotationWorkspace)
            annotationWorkspace.CfsmAnnotationChanged -= OnCfsmAnnotationChanged;
        CancelInFlightAndBumpGeneration();
    }

    private void OnCfsmAnnotationChanged(ModeSelectionKey key, CfsmManualAnnotation annotation)
    {
        if (_loadedView is not { } current || current.Selection != key)
            return;
        _loadedView = current with { ManualAnnotation = annotation };
        SyncManualDraftFromSaved(annotation);
        RaiseAll();
    }

    private void ApplyValidatedView(CfsmModeEvidenceView view)
    {
        _loadedView = view;
        _boundSelectionKey = view.Selection;
        _loadState = ModeCfsmEvidenceLoadState.Ready;
        _statusMessage = null;
        RebuildProjectedCollectionsAndShapeOptions();

        if (view.ManualAnnotation is { } ann)
        {
            SyncManualDraftFromSaved(ann);
        }
        else
        {
            ResetManualDraftToDefault();
        }

        RaiseAll();
    }

    private void RebuildProjectedCollectionsAndShapeOptions()
    {
        if (_loadedView is not { } view)
        {
            _contributions = [];
            _clusterMembers = [];
            ResetShapeSourceOptionsToFullOnly(notifyEvent: false);
            return;
        }

        CfsmDecompositionResult decomp = view.Decomposition;
        bool isCluster = decomp.OriginalModeNumbers.Count > 1;
        var shapeOptions = new List<ModeLabeledOption<CfsmModalGroup?>>
        {
            new(_localization.Get(ModesKeys.Cfsm.ShapeSourceFullMode), null)
        };

        if (decomp.Status == CfsmDecompositionStatus.Available)
        {
            var items = new List<ModeCfsmContributionItem>(decomp.Contributions.Count);
            foreach (CfsmGroupContribution c in decomp.Contributions)
            {
                bool usableComponent = !isCluster && IsUsableComponentVector(c.ComponentVector, _expectedDofCount);
                string compText = isCluster
                    ? _localization.Get(ModesKeys.Cfsm.ClusterComponentForbiddenShort)
                    : _localization.Get(usableComponent
                        ? ModesKeys.Cfsm.ComponentAvailableShort
                        : ModesKeys.Cfsm.ComponentAbsentShort);
                string? groupNote = c.Group == CfsmModalGroup.Other
                    ? _localization.Get(ModesKeys.Cfsm.OtherSubspaceNote)
                    : null;

                string groupLabel = FormatModalGroup(c.Group);
                string pctText = string.Create(CultureInfo.InvariantCulture, $"{c.ParticipationPercent:F2}%");

                items.Add(new ModeCfsmContributionItem(
                    Group: c.Group,
                    GroupLabel: groupLabel,
                    ParticipationPercent: c.ParticipationPercent,
                    ParticipationText: pctText,
                    BasisRank: c.BasisRank,
                    RankText: _localization.Format(ModesKeys.Cfsm.BasisRankFormat, c.BasisRank),
                    HasUsableComponentVector: usableComponent,
                    ComponentAvailabilityText: compText,
                    GroupNote: groupNote));

                if (usableComponent)
                {
                    shapeOptions.Add(new ModeLabeledOption<CfsmModalGroup?>(
                        _localization.Format(ModesKeys.Cfsm.ShapeSourceComponentFormat, groupLabel, pctText),
                        c.Group));
                }
            }

            _contributions = items;
        }
        else
        {
            _contributions = [];
        }

        _suppressShapeChanged = true;
        try
        {
            CfsmModalGroup? priorGroup = _selectedShapeSourceOption.Value;
            _shapeSourceOptions = shapeOptions;
            _selectedShapeSourceOption = shapeOptions.FirstOrDefault(o => o.Value == priorGroup) ?? shapeOptions[0];
        }
        finally
        {
            _suppressShapeChanged = false;
        }

        if (isCluster)
        {
            var members = new List<ModeCfsmClusterMemberTarget>(decomp.OriginalModeNumbers.Count);
            foreach (int modeNumber in decomp.OriginalModeNumbers)
            {
                bool isSelected = modeNumber == view.Selection.OriginalModeNumber;
                members.Add(new ModeCfsmClusterMemberTarget(
                    OriginalLengthIndex: decomp.OriginalLengthIndex,
                    OriginalModeNumber: modeNumber,
                    Label: isSelected
                        ? string.Create(CultureInfo.InvariantCulture, $"M{modeNumber} *")
                        : string.Create(CultureInfo.InvariantCulture, $"M{modeNumber}"),
                    IsSelected: isSelected,
                    IsSelectable: true));
            }

            _clusterMembers = members;
        }
        else
        {
            _clusterMembers = [];
        }

        _diagnostics = MapDiagnostics(decomp.Diagnostics);
    }

    private string? ValidateEvidenceView(CfsmModeEvidenceView view, ModeSelectionKey expectedKey)
    {
        if (!Equals(view.Selection, expectedKey))
        {
            return _localization.Format(
                ModesKeys.Cfsm.RejectedKeyMismatchFormat,
                $"idx {view.Selection.OriginalLengthIndex}/M{view.Selection.OriginalModeNumber}/v{view.Selection.ProjectVersion}",
                $"idx {expectedKey.OriginalLengthIndex}/M{expectedKey.OriginalModeNumber}/v{expectedKey.ProjectVersion}");
        }

        CfsmDecompositionResult decomp = view.Decomposition;
        if (decomp.OriginalLengthIndex != expectedKey.OriginalLengthIndex)
        {
            return _localization.Format(
                ModesKeys.Cfsm.RejectedLengthMismatchFormat,
                decomp.OriginalLengthIndex,
                expectedKey.OriginalLengthIndex);
        }

        if (decomp.Status == CfsmDecompositionStatus.Available)
        {
            if (decomp.OriginalModeNumbers.Count == 0 ||
                !decomp.OriginalModeNumbers.Contains(expectedKey.OriginalModeNumber))
            {
                return _localization.Format(
                    ModesKeys.Cfsm.RejectedModeMismatchFormat,
                    expectedKey.OriginalModeNumber);
            }

            if (decomp.Contributions.Count == 0)
            {
                return _localization.Get(ModesKeys.Cfsm.RejectedMissingContributions);
            }

            foreach (CfsmGroupContribution c in decomp.Contributions)
            {
                if (!double.IsFinite(c.ParticipationPercent) || c.BasisRank < 0)
                {
                    return _localization.Get(ModesKeys.Cfsm.RejectedInvalidNumbers);
                }
            }
        }
        else
        {
            if (decomp.OriginalModeNumbers.Count > 0 &&
                !decomp.OriginalModeNumbers.Contains(expectedKey.OriginalModeNumber))
            {
                return _localization.Format(
                    ModesKeys.Cfsm.RejectedModeMismatchFormat,
                    expectedKey.OriginalModeNumber);
            }

            if (decomp.Contributions.Count > 0)
            {
                return _localization.Get(ModesKeys.Cfsm.RejectedUnexpectedContributions);
            }
        }

        if (decomp.ClusterId is { } cid &&
            !string.IsNullOrWhiteSpace(expectedKey.ClusterOrBasisId) &&
            int.TryParse(expectedKey.ClusterOrBasisId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int keyCluster) &&
            cid != keyCluster)
        {
            return _localization.Format(ModesKeys.Cfsm.RejectedClusterMismatchFormat, cid, keyCluster);
        }

        if (decomp.Evidence is { } ev)
        {
            if (!double.IsFinite(ev.RelativeReconstructionResidual) || ev.RelativeReconstructionResidual < 0.0)
            {
                return _localization.Get(ModesKeys.Cfsm.RejectedInvalidNumbers);
            }

            if (ev.MaximumSubspaceAngleRadians is { } angle && (!double.IsFinite(angle) || angle < 0.0))
            {
                return _localization.Get(ModesKeys.Cfsm.RejectedInvalidNumbers);
            }
        }

        return null;
    }

    private static bool IsUsableComponentVector(ReadOnlyMemory<double>? vector, int? expectedDofCount)
    {
        if (vector is not { IsEmpty: false } mem)
        {
            return false;
        }

        ReadOnlySpan<double> span = mem.Span;
        if (expectedDofCount is { } expected && span.Length != expected)
        {
            return false;
        }

        double maxAbs = 0.0;
        for (int i = 0; i < span.Length; i++)
        {
            double v = span[i];
            if (!double.IsFinite(v))
            {
                return false;
            }

            double a = Math.Abs(v);
            if (a > maxAbs)
            {
                maxAbs = a;
            }
        }

        return maxAbs > 1e-15;
    }

    private bool IsStale(long expectedGeneration, CancellationToken ct, ModeSelectionKey requestedKey)
    {
        if (_disposed || ct.IsCancellationRequested || expectedGeneration != Interlocked.Read(ref _generation))
        {
            return true;
        }

        WorkspaceSnapshot snapshot = _workspace.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _workspace.ActiveResult;
        return !_workspace.HasCurrentUsableResult ||
               activeResult is null ||
               !Equals(_workspace.ActiveSelection, requestedKey) ||
               !MatchesActiveResult(requestedKey, activeResult, snapshot.EditVersion);
    }

    private (long Generation, CancellationToken Token) BeginNextGeneration()
    {
        lock (_gate)
        {
            if (_activeCts is not null)
            {
                _activeCts.Cancel();
                _activeCts.Dispose();
            }

            _activeCts = new CancellationTokenSource();
            long gen = Interlocked.Increment(ref _generation);
            return (gen, _activeCts.Token);
        }
    }

    private CancellationToken GetCurrentCancellationToken()
    {
        lock (_gate)
        {
            return _activeCts?.Token ?? CancellationToken.None;
        }
    }

    private void CancelInFlightAndBumpGeneration()
    {
        lock (_gate)
        {
            if (_activeCts is not null)
            {
                _activeCts.Cancel();
                _activeCts.Dispose();
                _activeCts = null;
            }

            Interlocked.Increment(ref _generation);
        }
    }

    private void ClearState(ModeSelectionKey? selection, ModeCfsmEvidenceLoadState state, string? statusMessage)
    {
        _boundSelectionKey = selection;
        _loadState = state;
        _loadedView = null;
        _statusMessage = statusMessage;
        _contributions = [];
        _clusterMembers = [];
        _diagnostics = [];
        _isSavingManualAnnotation = false;
        _manualSaveStatusMessage = null;
        _manualSaveIsError = false;
        ResetShapeSourceOptionsToFullOnly(notifyEvent: false);
        ResetManualDraftToDefault();
        RaiseAll();
    }

    private void ResetShapeSourceOptionsToFullOnly(bool notifyEvent)
    {
        bool hadComponent = _selectedShapeSourceOption.Value is not null;
        _suppressShapeChanged = true;
        try
        {
            var fullOpt = new ModeLabeledOption<CfsmModalGroup?>(
                _localization.Get(ModesKeys.Cfsm.ShapeSourceFullMode),
                null);
            _shapeSourceOptions = [fullOpt];
            _selectedShapeSourceOption = fullOpt;
        }
        finally
        {
            _suppressShapeChanged = false;
        }

        if (notifyEvent && hadComponent)
        {
            ComponentShapeChanged?.Invoke(null);
        }
    }

    private void ResetManualDraftToDefault()
    {
        _selectedManualJudgmentOption = _manualJudgmentOptions[0];
        _manualReasonText = string.Empty;
    }

    private void SyncManualDraftFromSaved(CfsmManualAnnotation annotation)
    {
        ModeLabeledOption<CfsmManualJudgment>? match = _manualJudgmentOptions.FirstOrDefault(o => o.Value == annotation.Judgment);
        _selectedManualJudgmentOption = match ?? _manualJudgmentOptions[0];
        _manualReasonText = annotation.Reason;
    }

    private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e)
    {
        foreach (ModeLabeledOption<CfsmManualJudgment> opt in _manualJudgmentOptions)
        {
            opt.Label = FormatManualJudgment(opt.Value);
        }

        // Update shape source option labels in place so ComboBox SelectedItem never clears or flickers
        foreach (ModeLabeledOption<CfsmModalGroup?> opt in _shapeSourceOptions)
        {
            if (opt.Value is null)
            {
                opt.Label = _localization.Get(ModesKeys.Cfsm.ShapeSourceFullMode);
            }
            else if (_loadedView?.Decomposition.Contributions.FirstOrDefault(c => c.Group == opt.Value.Value) is { } contrib)
            {
                string pctText = string.Create(CultureInfo.InvariantCulture, $"{contrib.ParticipationPercent:F2}%");
                opt.Label = _localization.Format(
                    ModesKeys.Cfsm.ShapeSourceComponentFormat,
                    FormatModalGroup(contrib.Group),
                    pctText);
            }
        }

        if (_loadState == ModeCfsmEvidenceLoadState.ServiceUnavailable)
        {
            _statusMessage = _localization.Get(ModesKeys.Cfsm.ServiceUnavailableDetail);
        }

        if (_loadedView is not null)
        {
            RebuildProjectedCollectionsKeepShapeInstances();
        }

        RaiseAll();
    }

    private void RebuildProjectedCollectionsKeepShapeInstances()
    {
        if (_loadedView is not { } view)
        {
            return;
        }

        CfsmDecompositionResult decomp = view.Decomposition;
        bool isCluster = decomp.OriginalModeNumbers.Count > 1;
        if (decomp.Status == CfsmDecompositionStatus.Available)
        {
            var items = new List<ModeCfsmContributionItem>(decomp.Contributions.Count);
            foreach (CfsmGroupContribution c in decomp.Contributions)
            {
                bool usableComponent = !isCluster && IsUsableComponentVector(c.ComponentVector, _expectedDofCount);
                string compText = isCluster
                    ? _localization.Get(ModesKeys.Cfsm.ClusterComponentForbiddenShort)
                    : _localization.Get(usableComponent
                        ? ModesKeys.Cfsm.ComponentAvailableShort
                        : ModesKeys.Cfsm.ComponentAbsentShort);
                string? groupNote = c.Group == CfsmModalGroup.Other
                    ? _localization.Get(ModesKeys.Cfsm.OtherSubspaceNote)
                    : null;

                items.Add(new ModeCfsmContributionItem(
                    Group: c.Group,
                    GroupLabel: FormatModalGroup(c.Group),
                    ParticipationPercent: c.ParticipationPercent,
                    ParticipationText: string.Create(CultureInfo.InvariantCulture, $"{c.ParticipationPercent:F2}%"),
                    BasisRank: c.BasisRank,
                    RankText: _localization.Format(ModesKeys.Cfsm.BasisRankFormat, c.BasisRank),
                    HasUsableComponentVector: usableComponent,
                    ComponentAvailabilityText: compText,
                    GroupNote: groupNote));
            }

            _contributions = items;
        }
    }

    private string FormatManualJudgment(CfsmManualJudgment judgment) => judgment switch
    {
        CfsmManualJudgment.Unclassified => _localization.Get(ModesKeys.Cfsm.ManualJudgmentUnclassified),
        CfsmManualJudgment.Local => _localization.Get(ModesKeys.Cfsm.ManualJudgmentLocal),
        CfsmManualJudgment.Distortional => _localization.Get(ModesKeys.Cfsm.ManualJudgmentDistortional),
        CfsmManualJudgment.Global => _localization.Get(ModesKeys.Cfsm.ManualJudgmentGlobal),
        CfsmManualJudgment.Mixed => _localization.Get(ModesKeys.Cfsm.ManualJudgmentMixed),
        CfsmManualJudgment.Other => _localization.Get(ModesKeys.Cfsm.ManualJudgmentOther),
        _ => judgment.ToString()
    };

    private static IReadOnlyList<ModeCfsmDiagnosticItem> MapDiagnostics(IReadOnlyList<Diagnostic> diagnostics)
    {
        if (diagnostics.Count == 0)
        {
            return [];
        }

        var list = new List<ModeCfsmDiagnosticItem>(diagnostics.Count);
        foreach (Diagnostic d in diagnostics)
        {
            list.Add(new ModeCfsmDiagnosticItem(
                d.Code,
                d.Severity,
                d.Stage,
                d.Reason,
                $"[{d.Severity}] {d.Code}: {d.Reason}"));
        }

        return list;
    }

    private static bool MatchesActiveResult(
        ModeSelectionKey key,
        WorkspaceResultDescriptor activeResult,
        long currentEditVersion)
    {
        ResultProvenanceDescriptor prov = activeResult.Provenance;
        return key.SourceKind == prov.SourceKind &&
               string.Equals(key.DatasetId, prov.DatasetId, StringComparison.Ordinal) &&
               string.Equals(key.ModelId, prov.ModelId, StringComparison.Ordinal) &&
               string.Equals(key.ResultDigestSha256, prov.ResultDigestSha256, StringComparison.Ordinal) &&
               key.ProjectVersion == currentEditVersion;
    }

    private static string ShortDigest(string value)
        => string.IsNullOrWhiteSpace(value) ? "—" : (value.Length <= 12 ? value : $"{value[..12]}…");

    private void RaiseAll() => OnPropertyChanged(string.Empty);
}
