using System.ComponentModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves.Model;

public enum CurveCfsmEvidenceLoadState
{
    ServiceUnavailable = 0,
    NoSelection = 1,
    Loading = 2,
    Ready = 3,
    Rejected = 4,
    Failed = 5
}

public sealed record CurveCfsmContributionItem(
    CfsmModalGroup Group,
    string GroupLabel,
    double ParticipationPercent,
    string ParticipationText,
    double BarFillFraction,
    int BasisRank,
    string RankText,
    bool HasComponentVector,
    string ComponentAvailabilityText,
    string? GroupNote);

public sealed record CurveCfsmClusterMemberTarget(
    int OriginalLengthIndex,
    int OriginalModeNumber,
    string Label,
    bool IsSelected,
    bool IsSelectable);

public sealed record CurveCfsmDiagnosticItem(
    string Code,
    DiagnosticSeverity Severity,
    AnalysisStage Stage,
    string Reason,
    string SummaryLine);

/// <summary>
/// Bilingual option wrapper whose <see cref="Label"/> updates in place across language switches
/// so Avalonia ComboBox selection never clears or flickers.
/// </summary>
public sealed class CurveCfsmManualJudgmentOption : INotifyPropertyChanged
{
    private string _label;

    public CurveCfsmManualJudgmentOption(CfsmManualJudgment value, string label)
    {
        Value = value;
        _label = label;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public CfsmManualJudgment Value { get; }

    public string Label
    {
        get => _label;
        internal set
        {
            if (!string.Equals(_label, value, StringComparison.Ordinal))
            {
                _label = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
            }
        }
    }

    public override string ToString() => _label;
}

/// <summary>
/// K2-R3.3-UI presenter for optional cFSM decomposition evidence and separate operator manual
/// annotations in the buckling-curve module. Strictly binds via exact <see cref="ModeSelectionKey"/>,
/// cancels in-flight requests on selection/workspace change, rejects stale or mismatched responses,
/// preserves ordinary FSM <see cref="ModeClassificationStatus.Unclassified"/>, and enforces strict
/// visual and data separation between computed decomposition evidence and manual annotations.
/// </summary>
public sealed class CurveCfsmEvidenceViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IWorkspaceResultAccessor _accessor;
    private readonly CurveLabels _labels;
    private readonly ICfsmModeEvidenceWorkspace? _evidenceWorkspace;
    private readonly Func<int, int, bool> _selectByOriginalIndices;
    private readonly Lock _gate = new();

    private CancellationTokenSource? _activeCts;
    private long _generation;
    private int _discardedStaleEvidenceCount;
    private bool _disposed;

    private ModeSelectionKey? _boundSelectionKey;
    private CurveCfsmEvidenceLoadState _loadState = CurveCfsmEvidenceLoadState.NoSelection;
    private CfsmModeEvidenceView? _loadedView;
    private string? _statusMessage;
    private IReadOnlyList<CurveCfsmContributionItem> _contributions = [];
    private IReadOnlyList<CurveCfsmClusterMemberTarget> _clusterMembers = [];
    private IReadOnlyList<CurveCfsmDiagnosticItem> _diagnostics = [];

    private readonly CurveCfsmManualJudgmentOption[] _manualJudgmentOptions;
    private CurveCfsmManualJudgmentOption _selectedManualJudgmentOption;
    private string _manualReasonText = string.Empty;
    private bool _isSavingManualAnnotation;
    private string? _manualSaveStatusMessage;
    private bool _manualSaveIsError;

    public CurveCfsmEvidenceViewModel(
        IWorkspaceResultAccessor accessor,
        CurveLabels labels,
        ICfsmModeEvidenceWorkspace? evidenceWorkspace,
        Func<int, int, bool> selectByOriginalIndices)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(selectByOriginalIndices);

        _accessor = accessor;
        _labels = labels;
        _evidenceWorkspace = evidenceWorkspace;
        _selectByOriginalIndices = selectByOriginalIndices;

        _manualJudgmentOptions =
        [
            new(CfsmManualJudgment.Unclassified, FormatManualJudgment(CfsmManualJudgment.Unclassified)),
            new(CfsmManualJudgment.Local, FormatManualJudgment(CfsmManualJudgment.Local)),
            new(CfsmManualJudgment.Distortional, FormatManualJudgment(CfsmManualJudgment.Distortional)),
            new(CfsmManualJudgment.Global, FormatManualJudgment(CfsmManualJudgment.Global)),
            new(CfsmManualJudgment.Mixed, FormatManualJudgment(CfsmManualJudgment.Mixed)),
            new(CfsmManualJudgment.Other, FormatManualJudgment(CfsmManualJudgment.Other))
        ];
        _selectedManualJudgmentOption = _manualJudgmentOptions[0];

        _labels.PropertyChanged += OnLabelsChanged;
        if (_evidenceWorkspace is ActiveProjectWorkspace workspace)
            workspace.CfsmAnnotationChanged += OnCfsmAnnotationChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public CurveLabels Labels => _labels;

    public bool IsServiceWired => _evidenceWorkspace is not null;

    public CurveCfsmEvidenceLoadState LoadState => _loadState;

    public ModeSelectionKey? BoundSelectionKey => _boundSelectionKey;

    public CfsmModeEvidenceView? LoadedView => _loadedView;

    public CfsmDecompositionResult? Decomposition => _loadedView?.Decomposition;

    public CfsmManualAnnotation? SavedManualAnnotation => _loadedView?.ManualAnnotation;

    public int DiscardedStaleEvidenceCount => Volatile.Read(ref _discardedStaleEvidenceCount);

    public long CurrentGeneration => Interlocked.Read(ref _generation);

    public bool HasActiveSelection => _boundSelectionKey is not null;

    public bool IsPanelVisible => _accessor.HasCurrentUsableResult && _boundSelectionKey is not null;

    public bool IsLoading => _loadState == CurveCfsmEvidenceLoadState.Loading;

    public bool HasLoadedEvidence => _loadState == CurveCfsmEvidenceLoadState.Ready && _loadedView is not null;

    public bool IsRejectedOrFailed => _loadState is CurveCfsmEvidenceLoadState.Rejected or CurveCfsmEvidenceLoadState.Failed;

    public bool IsServiceUnavailable => _loadState == CurveCfsmEvidenceLoadState.ServiceUnavailable;

    public bool IsDecompositionAvailable =>
        HasLoadedEvidence && _loadedView!.Decomposition.Status == CfsmDecompositionStatus.Available;

    public bool IsDecompositionUnclassified =>
        HasLoadedEvidence && _loadedView!.Decomposition.Status == CfsmDecompositionStatus.Unclassified;

    public bool IsDecompositionNotSupported =>
        HasLoadedEvidence && _loadedView!.Decomposition.Status == CfsmDecompositionStatus.NotSupported;

    public bool IsClusterSubspace =>
        HasLoadedEvidence && _loadedView!.Decomposition.OriginalModeNumbers.Count > 1;

    public bool HasContributions => _contributions.Count > 0;

    public IReadOnlyList<CurveCfsmContributionItem> Contributions => _contributions;

    public bool HasClusterMembers => _clusterMembers.Count > 0;

    public IReadOnlyList<CurveCfsmClusterMemberTarget> ClusterMembers => _clusterMembers;

    public bool HasDiagnostics => _diagnostics.Count > 0;

    public IReadOnlyList<CurveCfsmDiagnosticItem> Diagnostics => _diagnostics;

    public bool HasProjectionEvidence => HasLoadedEvidence && _loadedView!.Decomposition.Evidence is not null;

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(_statusMessage);

    public string StatusMessage => _statusMessage ?? string.Empty;

    public string SolverClassificationBoundaryText => _labels.Text(CurveKeys.CfsmSolverBoundaryNotice);

    public string ComputedEvidenceDisclaimerText => _labels.Text(CurveKeys.CfsmComputedDisclaimer);

    public string SelectionKeySummaryText
    {
        get
        {
            if (_boundSelectionKey is not { } key)
            {
                return _labels.Text(CurveKeys.CfsmNoSelectionNotice);
            }

            string cluster = string.IsNullOrWhiteSpace(key.ClusterOrBasisId) ? "—" : key.ClusterOrBasisId;
            return _labels.Format(
                CurveKeys.CfsmSelectionKeyFormat,
                key.DisplayLengthOrdinal,
                key.OriginalLengthIndex,
                key.OriginalModeNumber,
                cluster,
                _labels.SourceKindName(key.SourceKind),
                key.DatasetId,
                key.ModelId,
                ShortDigest(key.ResultDigestSha256),
                key.ProjectVersion);
        }
    }

    public string DecompositionStatusBadgeText => _loadState switch
    {
        CurveCfsmEvidenceLoadState.ServiceUnavailable => _labels.Text(CurveKeys.CfsmStatusServiceUnavailable),
        CurveCfsmEvidenceLoadState.NoSelection => _labels.Text(CurveKeys.CfsmNoSelectionNotice),
        CurveCfsmEvidenceLoadState.Loading => _labels.Text(CurveKeys.CfsmStatusLoading),
        CurveCfsmEvidenceLoadState.Rejected => _labels.Text(CurveKeys.CfsmStatusRejected),
        CurveCfsmEvidenceLoadState.Failed => _labels.Text(CurveKeys.CfsmStatusFailed),
        CurveCfsmEvidenceLoadState.Ready when _loadedView is { } view => view.Decomposition.Status switch
        {
            CfsmDecompositionStatus.Available => _labels.Text(CurveKeys.CfsmStatusAvailable),
            CfsmDecompositionStatus.NotSupported => _labels.Text(CurveKeys.CfsmStatusNotSupported),
            _ => _labels.Text(CurveKeys.CfsmStatusUnclassified)
        },
        _ => _labels.Text(CurveKeys.CfsmStatusUnclassified)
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
                    ? _labels.Text(CurveKeys.CfsmRounded)
                    : diagnostic?.Reason ?? string.Empty;
            }

            if (IsClusterSubspace)
            {
                string clusterIdText = decomp.ClusterId is { } cid
                    ? cid.ToString(CultureInfo.InvariantCulture)
                    : (_boundSelectionKey?.ClusterOrBasisId ?? "—");
                string members = string.Join(", ", decomp.OriginalModeNumbers.Select(m => $"M{m}"));
                return _labels.Format(CurveKeys.CfsmClusterScopeFormat, clusterIdText, members);
            }

            int modeNum = decomp.OriginalModeNumbers.Count == 1
                ? decomp.OriginalModeNumbers[0]
                : (_boundSelectionKey?.OriginalModeNumber ?? 0);
            bool anyComponent = IsDecompositionAvailable &&
                                decomp.Contributions.Any(c => c.ComponentVector is { IsEmpty: false });
            return _labels.Format(
                CurveKeys.CfsmSimpleRootScopeFormat,
                modeNum,
                _labels.Text(anyComponent ? CurveKeys.CfsmComponentAvailableShort : CurveKeys.CfsmComponentAbsentShort));
        }
    }

    public string ClusterComponentNoticeText => IsClusterSubspace
        ? _labels.Text(CurveKeys.CfsmClusterNoComponentNotice)
        : string.Empty;

    public string ProjectionMetricLineText
    {
        get
        {
            if (_loadedView?.Decomposition.Evidence is not { } ev)
            {
                return string.Empty;
            }

            return _labels.Format(
                CurveKeys.CfsmProjectionMetricFormat,
                ev.Definition.MetricId,
                ev.Definition.BasisConfigurationId,
                ev.Definition.ToleranceVersion);
        }
    }

    public string ProjectionReferenceLineText
    {
        get
        {
            if (_loadedView?.Decomposition.Evidence is not { } ev)
            {
                return string.Empty;
            }

            return _labels.Format(
                CurveKeys.CfsmProjectionReferenceFormat,
                ev.Definition.MethodVersion,
                ShortDigest(ev.Definition.ReferenceCommit));
        }
    }

    public string ReconstructionResidualText
    {
        get
        {
            if (_loadedView?.Decomposition.Evidence is not { } ev)
            {
                return string.Empty;
            }

            return _labels.Format(
                CurveKeys.CfsmResidualFormat,
                ev.RelativeReconstructionResidual.ToString("E3", CultureInfo.InvariantCulture));
        }
    }

    public string SubspaceAngleText
    {
        get
        {
            if (_loadedView?.Decomposition.Evidence is not { } ev)
            {
                return string.Empty;
            }

            return ev.MaximumSubspaceAngleRadians is { } rad
                ? _labels.Format(CurveKeys.CfsmSubspaceAngleFormat, rad.ToString("E3", CultureInfo.InvariantCulture))
                : _labels.Text(CurveKeys.CfsmSubspaceAngleAbsent);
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
            return _labels.Format(CurveKeys.CfsmReliabilityReasonFormat, reason);
        }
    }

    // Separate Manual Annotation State & Draft
    public string ManualAnnotationDisclaimerText => _labels.Text(CurveKeys.CfsmManualDisclaimer);

    public bool HasSavedManualAnnotation => HasLoadedEvidence && _loadedView!.ManualAnnotation is not null;

    public string SavedManualJudgmentBadgeText => SavedManualAnnotation is { } ann
        ? _labels.Format(CurveKeys.CfsmManualSavedJudgmentFormat, FormatManualJudgment(ann.Judgment))
        : _labels.Text(CurveKeys.CfsmManualDefaultUnclassified);

    public string SavedManualReasonText => SavedManualAnnotation is { } ann
        ? _labels.Format(CurveKeys.CfsmManualSavedReasonFormat, ann.Reason)
        : string.Empty;

    public string SavedManualRecordedUtcText => SavedManualAnnotation is { } ann
        ? _labels.Format(CurveKeys.CfsmManualSavedTimestampFormat, ann.RecordedUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture))
        : string.Empty;

    public IReadOnlyList<CurveCfsmManualJudgmentOption> ManualJudgmentOptions => _manualJudgmentOptions;

    public CurveCfsmManualJudgmentOption SelectedManualJudgmentOption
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
        _accessor.HasCurrentUsableResult &&
        _boundSelectionKey is not null &&
        HasLoadedEvidence &&
        !_isSavingManualAnnotation;

    public bool CanSaveManualAnnotation =>
        CanEditManualAnnotation &&
        !string.IsNullOrWhiteSpace(_manualReasonText);

    public string ManualReasonValidationHint =>
        CanEditManualAnnotation && string.IsNullOrWhiteSpace(_manualReasonText)
            ? _labels.Text(CurveKeys.CfsmManualReasonRequiredHint)
            : string.Empty;

    public bool HasManualReasonValidationHint => !string.IsNullOrWhiteSpace(ManualReasonValidationHint);

    public bool HasManualSaveStatus => !string.IsNullOrWhiteSpace(_manualSaveStatusMessage);

    public string ManualSaveStatusText => _manualSaveStatusMessage ?? string.Empty;

    public bool ManualSaveIsError => _manualSaveIsError;

    /// <summary>
    /// Cancels any in-flight evidence request immediately, clears stale state when the selection or
    /// workspace changes, and kicks off an exact-key read when a valid selection is active.
    /// </summary>
    public void SynchronizeFromWorkspace()
    {
        if (_disposed)
        {
            return;
        }

        WorkspaceSnapshot snapshot = _accessor.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _accessor.ActiveResult;
        ModeSelectionKey? selection = _accessor.ActiveSelection;

        bool hasUsableSelection =
            _accessor.HasCurrentUsableResult &&
            activeResult is not null &&
            selection is not null &&
            MatchesActiveResult(selection, activeResult, snapshot.EditVersion);

        if (!hasUsableSelection)
        {
            CancelInFlightAndBumpGeneration();
            ClearState(
                selection: null,
                state: CurveCfsmEvidenceLoadState.NoSelection,
                statusMessage: null);
            return;
        }

        if (_evidenceWorkspace is null)
        {
            CancelInFlightAndBumpGeneration();
            ClearState(
                selection: selection,
                state: CurveCfsmEvidenceLoadState.ServiceUnavailable,
                statusMessage: _labels.Text(CurveKeys.CfsmServiceUnavailableDetail));
            return;
        }

        if (_loadState == CurveCfsmEvidenceLoadState.Ready &&
            _loadedView is not null &&
            Equals(_boundSelectionKey, selection))
        {
            return;
        }

        _ = RefreshEvidenceAsync();
    }

    /// <summary>
    /// Reads optional cFSM decomposition evidence and manual annotation strictly for the active
    /// <see cref="ModeSelectionKey"/>. Cancels any prior in-flight read and discards late or
    /// mismatched results without approximation.
    /// </summary>
    public async Task<bool> RefreshEvidenceAsync(CancellationToken externalCancellationToken = default)
    {
        if (_disposed)
        {
            return false;
        }

        WorkspaceSnapshot snapshot = _accessor.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _accessor.ActiveResult;
        ModeSelectionKey? requestedKey = _accessor.ActiveSelection;

        if (!_accessor.HasCurrentUsableResult ||
            activeResult is null ||
            requestedKey is null ||
            !MatchesActiveResult(requestedKey, activeResult, snapshot.EditVersion))
        {
            CancelInFlightAndBumpGeneration();
            ClearState(null, CurveCfsmEvidenceLoadState.NoSelection, null);
            return false;
        }

        if (_evidenceWorkspace is null)
        {
            CancelInFlightAndBumpGeneration();
            ClearState(
                requestedKey,
                CurveCfsmEvidenceLoadState.ServiceUnavailable,
                _labels.Text(CurveKeys.CfsmServiceUnavailableDetail));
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
        _loadState = CurveCfsmEvidenceLoadState.Loading;
        _statusMessage = null;
        _isSavingManualAnnotation = false;
        _manualSaveStatusMessage = null;
        _manualSaveIsError = false;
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

            _loadState = CurveCfsmEvidenceLoadState.Failed;
            _statusMessage = _labels.Format(CurveKeys.CfsmReadFailedFormat, ex.Message);
            _diagnostics =
            [
                new CurveCfsmDiagnosticItem(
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
            _loadState = staleCode ? CurveCfsmEvidenceLoadState.Rejected : CurveCfsmEvidenceLoadState.Failed;
            _statusMessage = outcome.Diagnostics.Count > 0
                ? string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"))
                : _labels.Text(CurveKeys.CfsmStatusFailed);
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
            _loadState = CurveCfsmEvidenceLoadState.Rejected;
            _statusMessage = validationFailure;
            _diagnostics =
            [
                new CurveCfsmDiagnosticItem(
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

    /// <summary>
    /// Explicitly saves an operator manual judgment and rationale for the exact active
    /// <see cref="ModeSelectionKey"/>. Never alters ordinary FSM solver classification or design-code
    /// eligibility; rejects empty rationales and stale completions.
    /// </summary>
    public async Task<bool> SaveManualAnnotationAsync(CancellationToken externalCancellationToken = default)
    {
        if (_disposed)
        {
            return false;
        }

        if (_evidenceWorkspace is null)
        {
            _manualSaveIsError = true;
            _manualSaveStatusMessage = _labels.Text(CurveKeys.CfsmServiceUnavailableDetail);
            RaiseAll();
            return false;
        }

        string trimmedReason = _manualReasonText.Trim();
        if (string.IsNullOrWhiteSpace(trimmedReason))
        {
            _manualSaveIsError = true;
            _manualSaveStatusMessage = _labels.Text(CurveKeys.CfsmManualReasonRequiredHint);
            RaiseAll();
            return false;
        }

        WorkspaceSnapshot snapshot = _accessor.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _accessor.ActiveResult;
        ModeSelectionKey? requestedKey = _accessor.ActiveSelection;

        if (!_accessor.HasCurrentUsableResult ||
            activeResult is null ||
            requestedKey is null ||
            !HasLoadedEvidence ||
            !Equals(_boundSelectionKey, requestedKey) ||
            !MatchesActiveResult(requestedKey, activeResult, snapshot.EditVersion))
        {
            Interlocked.Increment(ref _discardedStaleEvidenceCount);
            _manualSaveIsError = true;
            _manualSaveStatusMessage = _labels.Text(CurveKeys.CfsmManualSaveStaleRejected);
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
            _manualSaveStatusMessage = _labels.Format(CurveKeys.CfsmManualSaveFailedFormat, ex.Message);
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
                : _labels.Text(CurveKeys.CfsmStatusFailed);
            _manualSaveStatusMessage = _labels.Format(CurveKeys.CfsmManualSaveFailedFormat, detail);
            RaiseAll();
            return false;
        }

        if (_loadedView is not null)
        {
            _loadedView = _loadedView with { ManualAnnotation = saveOutcome.Value };
            SyncManualDraftFromSaved(saveOutcome.Value);
        }

        _manualSaveIsError = false;
        _manualSaveStatusMessage = _labels.Format(
            CurveKeys.CfsmManualSaveSucceededFormat,
            FormatManualJudgment(saveOutcome.Value.Judgment));
        RaiseAll();
        return true;
    }

    public bool TrySelectClusterMember(int originalLengthIndex, int originalModeNumber)
        => _selectByOriginalIndices(originalLengthIndex, originalModeNumber);

    public void SelectManualJudgment(CfsmManualJudgment judgment)
    {
        CurveCfsmManualJudgmentOption? match = _manualJudgmentOptions.FirstOrDefault(o => o.Value == judgment);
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
        _labels.PropertyChanged -= OnLabelsChanged;
        if (_evidenceWorkspace is ActiveProjectWorkspace workspace)
            workspace.CfsmAnnotationChanged -= OnCfsmAnnotationChanged;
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
        _loadState = CurveCfsmEvidenceLoadState.Ready;
        _statusMessage = null;
        RebuildProjectedCollections();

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

    private void RebuildProjectedCollections()
    {
        if (_loadedView is not { } view)
        {
            _contributions = [];
            _clusterMembers = [];
            return;
        }

        CfsmDecompositionResult decomp = view.Decomposition;
        bool isCluster = decomp.OriginalModeNumbers.Count > 1;

        if (decomp.Status == CfsmDecompositionStatus.Available)
        {
            var items = new List<CurveCfsmContributionItem>(decomp.Contributions.Count);
            foreach (CfsmGroupContribution c in decomp.Contributions)
            {
                // Contract: cluster results never expose arbitrary basis component vectors.
                bool hasComponent = !isCluster && c.ComponentVector is { IsEmpty: false };
                string compText = isCluster
                    ? _labels.Text(CurveKeys.CfsmClusterComponentForbiddenShort)
                    : _labels.Text(hasComponent ? CurveKeys.CfsmComponentAvailableShort : CurveKeys.CfsmComponentAbsentShort);
                string? groupNote = c.Group == CfsmModalGroup.Other
                    ? _labels.Text(CurveKeys.CfsmOtherSubspaceNote)
                    : null;

                items.Add(new CurveCfsmContributionItem(
                    Group: c.Group,
                    GroupLabel: FormatModalGroup(c.Group),
                    ParticipationPercent: c.ParticipationPercent,
                    ParticipationText: string.Create(CultureInfo.InvariantCulture, $"{c.ParticipationPercent:F2}%"),
                    BarFillFraction: Math.Clamp(c.ParticipationPercent / 100.0, 0.0, 1.0),
                    BasisRank: c.BasisRank,
                    RankText: _labels.Format(CurveKeys.CfsmBasisRankFormat, c.BasisRank),
                    HasComponentVector: hasComponent,
                    ComponentAvailabilityText: compText,
                    GroupNote: groupNote));
            }

            _contributions = items;
        }
        else
        {
            // Contract: Unclassified or NotSupported results carry no contributions.
            _contributions = [];
        }

        if (isCluster)
        {
            var members = new List<CurveCfsmClusterMemberTarget>(decomp.OriginalModeNumbers.Count);
            foreach (int modeNumber in decomp.OriginalModeNumbers)
            {
                bool isSelected = modeNumber == view.Selection.OriginalModeNumber;
                members.Add(new CurveCfsmClusterMemberTarget(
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
            return _labels.Format(
                CurveKeys.CfsmRejectedKeyMismatchFormat,
                $"idx {view.Selection.OriginalLengthIndex}/M{view.Selection.OriginalModeNumber}/v{view.Selection.ProjectVersion}",
                $"idx {expectedKey.OriginalLengthIndex}/M{expectedKey.OriginalModeNumber}/v{expectedKey.ProjectVersion}");
        }

        CfsmDecompositionResult decomp = view.Decomposition;
        if (decomp.OriginalLengthIndex != expectedKey.OriginalLengthIndex)
        {
            return _labels.Format(
                CurveKeys.CfsmRejectedLengthMismatchFormat,
                decomp.OriginalLengthIndex,
                expectedKey.OriginalLengthIndex);
        }

        if (decomp.Status == CfsmDecompositionStatus.Available)
        {
            if (decomp.OriginalModeNumbers.Count == 0 ||
                !decomp.OriginalModeNumbers.Contains(expectedKey.OriginalModeNumber))
            {
                return _labels.Format(
                    CurveKeys.CfsmRejectedModeMismatchFormat,
                    expectedKey.OriginalModeNumber);
            }

            if (decomp.Contributions.Count == 0)
            {
                return _labels.Text(CurveKeys.CfsmRejectedMissingContributions);
            }

            foreach (CfsmGroupContribution c in decomp.Contributions)
            {
                if (!double.IsFinite(c.ParticipationPercent) || c.BasisRank < 0)
                {
                    return _labels.Text(CurveKeys.CfsmRejectedInvalidNumbers);
                }
            }
        }
        else
        {
            if (decomp.OriginalModeNumbers.Count > 0 &&
                !decomp.OriginalModeNumbers.Contains(expectedKey.OriginalModeNumber))
            {
                return _labels.Format(
                    CurveKeys.CfsmRejectedModeMismatchFormat,
                    expectedKey.OriginalModeNumber);
            }

            if (decomp.Contributions.Count > 0)
            {
                return _labels.Text(CurveKeys.CfsmRejectedUnexpectedContributions);
            }
        }

        if (decomp.ClusterId is { } cid &&
            !string.IsNullOrWhiteSpace(expectedKey.ClusterOrBasisId) &&
            int.TryParse(expectedKey.ClusterOrBasisId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int keyCluster) &&
            cid != keyCluster)
        {
            return _labels.Format(CurveKeys.CfsmRejectedClusterMismatchFormat, cid, keyCluster);
        }

        if (decomp.Evidence is { } ev)
        {
            if (!double.IsFinite(ev.RelativeReconstructionResidual) || ev.RelativeReconstructionResidual < 0.0)
            {
                return _labels.Text(CurveKeys.CfsmRejectedInvalidNumbers);
            }

            if (ev.MaximumSubspaceAngleRadians is { } angle && (!double.IsFinite(angle) || angle < 0.0))
            {
                return _labels.Text(CurveKeys.CfsmRejectedInvalidNumbers);
            }
        }

        return null;
    }

    private bool IsStale(long expectedGeneration, CancellationToken ct, ModeSelectionKey requestedKey)
    {
        if (_disposed || ct.IsCancellationRequested || expectedGeneration != Interlocked.Read(ref _generation))
        {
            return true;
        }

        WorkspaceSnapshot snapshot = _accessor.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _accessor.ActiveResult;
        return !_accessor.HasCurrentUsableResult ||
               activeResult is null ||
               !Equals(_accessor.ActiveSelection, requestedKey) ||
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

    private void ClearState(ModeSelectionKey? selection, CurveCfsmEvidenceLoadState state, string? statusMessage)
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
        ResetManualDraftToDefault();
        RaiseAll();
    }

    private void ResetManualDraftToDefault()
    {
        _selectedManualJudgmentOption = _manualJudgmentOptions[0];
        _manualReasonText = string.Empty;
    }

    private void SyncManualDraftFromSaved(CfsmManualAnnotation annotation)
    {
        CurveCfsmManualJudgmentOption? match = _manualJudgmentOptions.FirstOrDefault(o => o.Value == annotation.Judgment);
        _selectedManualJudgmentOption = match ?? _manualJudgmentOptions[0];
        _manualReasonText = annotation.Reason;
    }

    private void OnLabelsChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (CurveCfsmManualJudgmentOption opt in _manualJudgmentOptions)
        {
            opt.Label = FormatManualJudgment(opt.Value);
        }

        if (_loadState == CurveCfsmEvidenceLoadState.ServiceUnavailable)
        {
            _statusMessage = _labels.Text(CurveKeys.CfsmServiceUnavailableDetail);
        }

        if (_loadedView is not null)
        {
            RebuildProjectedCollections();
        }

        RaiseAll();
    }

    private string FormatModalGroup(CfsmModalGroup group) => group switch
    {
        CfsmModalGroup.Local => _labels.Text(CurveKeys.CfsmGroupLocal),
        CfsmModalGroup.Distortional => _labels.Text(CurveKeys.CfsmGroupDistortional),
        CfsmModalGroup.Global => _labels.Text(CurveKeys.CfsmGroupGlobal),
        CfsmModalGroup.Other => _labels.Text(CurveKeys.CfsmGroupOther),
        _ => group.ToString()
    };

    private string FormatManualJudgment(CfsmManualJudgment judgment) => judgment switch
    {
        CfsmManualJudgment.Unclassified => _labels.Text(CurveKeys.CfsmManualJudgmentUnclassified),
        CfsmManualJudgment.Local => _labels.Text(CurveKeys.CfsmManualJudgmentLocal),
        CfsmManualJudgment.Distortional => _labels.Text(CurveKeys.CfsmManualJudgmentDistortional),
        CfsmManualJudgment.Global => _labels.Text(CurveKeys.CfsmManualJudgmentGlobal),
        CfsmManualJudgment.Mixed => _labels.Text(CurveKeys.CfsmManualJudgmentMixed),
        CfsmManualJudgment.Other => _labels.Text(CurveKeys.CfsmManualJudgmentOther),
        _ => judgment.ToString()
    };

    private static IReadOnlyList<CurveCfsmDiagnosticItem> MapDiagnostics(IReadOnlyList<Diagnostic> diagnostics)
    {
        if (diagnostics.Count == 0)
        {
            return [];
        }

        var list = new List<CurveCfsmDiagnosticItem>(diagnostics.Count);
        foreach (Diagnostic d in diagnostics)
        {
            list.Add(new CurveCfsmDiagnosticItem(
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

    private void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
