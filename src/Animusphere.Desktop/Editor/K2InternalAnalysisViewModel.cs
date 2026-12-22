using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;
using Avalonia;
using Avalonia.Threading;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Execution lifecycle state for the scoped K2-R1 internal verification runner.
/// Strictly separate from the permanently locked public <see cref="IFsmAnalysisService"/>.
/// </summary>
public enum K2RunLifecycleState
{
    Idle = 0,
    Running = 1,
    Cancelling = 2,
    Completed = 3,
    Cancelled = 4,
    Failed = 5,
    Stale = 6
}

/// <summary>
/// Immutable display row representing one half-wavelength (or physical length) point from
/// the current K2 <see cref="ResultSourceKind.Autonomous"/> run. Clicking selects the exact
/// original length index and original mode number of that run.
/// </summary>
public sealed record K2PointSummaryItem(
    int OriginalLengthIndex,
    int DisplayLengthOrdinal,
    double LengthMm,
    LengthParameterKind LengthKind,
    int GoverningModeNumber,
    double? GoverningLoadFactor,
    double? GoverningCriticalAxialForceN,
    double? GoverningCriticalStressMpa,
    double? GoverningResidual,
    string? GoverningClusterId,
    int ValidPositiveRootCount,
    int RequestedModeCount,
    int MissingRootCount,
    bool IsSelectable,
    bool IsSelected,
    FsmBucklingPointStatus? BucklingStatus = null,
    string? PointStatusLabel = null,
    string? CriticalLoadsDisplay = null,
    string? PointDiagnosticSummary = null,
    string? LongWavelengthTag = null)
{
    public bool HasLongWavelengthTag => !string.IsNullOrWhiteSpace(LongWavelengthTag);
    public string LengthLabel => LengthKind == LengthParameterKind.HalfWavelength
        ? string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} · a = {LengthMm:G6} mm")
        : string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} · L = {LengthMm:G6} mm");

    public string LambdaLabel => IsSelectable && GoverningLoadFactor is { } lf
        ? string.Create(CultureInfo.InvariantCulture, $"M{GoverningModeNumber} · λ = {lf:G6}")
        : (!string.IsNullOrWhiteSpace(PointStatusLabel) ? PointStatusLabel : "—");

    public string ForceStressLabel
    {
        get
        {
            if (!IsSelectable)
            {
                return !string.IsNullOrWhiteSpace(PointDiagnosticSummary)
                    ? PointDiagnosticSummary
                    : (!string.IsNullOrWhiteSpace(PointStatusLabel) ? PointStatusLabel : "—");
            }

            if (!string.IsNullOrWhiteSpace(CriticalLoadsDisplay))
            {
                return CriticalLoadsDisplay;
            }

            if (GoverningCriticalAxialForceN is not { } ncr)
            {
                return "—";
            }

            return GoverningCriticalStressMpa is { } scr
                ? string.Create(CultureInfo.InvariantCulture, $"Ncr = {ncr:G6} N · σcr = {scr:G6} MPa")
                : string.Create(CultureInfo.InvariantCulture, $"Ncr = {ncr:G6} N");
        }
    }

    public string MetaLabel
    {
        get
        {
            if (!IsSelectable)
            {
                string statusTag = string.IsNullOrWhiteSpace(PointStatusLabel) ? "unselectable" : PointStatusLabel;
                return string.Create(CultureInfo.InvariantCulture, $"[{statusTag}] · roots {ValidPositiveRootCount}/{RequestedModeCount} (miss {MissingRootCount})");
            }

            string cluster = string.IsNullOrWhiteSpace(GoverningClusterId) ? "cluster —" : $"cluster {GoverningClusterId}";
            string res = GoverningResidual is { } r
                ? string.Create(CultureInfo.InvariantCulture, $"res {r:E2}")
                : "res —";
            return string.Create(CultureInfo.InvariantCulture, $"roots {ValidPositiveRootCount}/{RequestedModeCount} (miss {MissingRootCount}) · {cluster} · {res}");
        }
    }
}

/// <summary>
/// Coordinates scoped Windows x64 K2-R1 internal FSM analysis exclusively through
/// <see cref="IInternalFsmAnalysisService"/> while preserving the public production lock.
/// Manages progress, completion, failure, cancellation, input-change invalidation,
/// late-result rejection via <see cref="WorkspaceAsyncToken"/> / <see cref="IActiveProjectWorkspace.TryCommitAsyncResult"/>,
/// and same-run half-wavelength/eigenpair binding for Curves and 3D Mode views.
/// </summary>
public sealed class K2InternalAnalysisViewModel : ObservableEditorObject, IDisposable
{
    public const string NotSupportedCode = "K2.NotSupported";
    public const string BlockedCode = "K2.Blocked";
    public const string CancelledCode = "K2.Cancelled";
    public const string ExecutionFailedCode = "K2.ExecutionFailed";
    public const string InvalidSourceKindCode = "K2.InvalidSourceKind";
    public const string HashMismatchCode = "K2.HashMismatch";
    public const string CertificationRejectedCode = "K2.CertificationRejected";
    public const string LateResultRejectedCode = "K2.LateResultRejected";

    public static readonly double[] DefaultK2R1HalfWavelengthsMm =
    [
        60.0, 100.0, 300.0, 600.0, 1200.0, 3000.0, 6000.0
    ];


    private readonly DesktopEditorViewModel _editor;
    private readonly IActiveProjectWorkspace? _workspace;
    private readonly IInternalFsmAnalysisService? _internalAnalysisService;
    private readonly EditorLabels _labels;

    private readonly Lock _runGate = new();
    private CancellationTokenSource? _activeRunCts;
    private long _runSequence;
    private long _activeRunId;
    private WorkspaceAsyncToken? _activeRunToken;
    private string? _activeRunInputHash;
    private string? _activeRunMeshHash;
    private bool _isCommittingActiveRun;
    private bool _disposed;

    private K2RunLifecycleState _runState = K2RunLifecycleState.Idle;
    private ExecutionStatus _lastExecutionStatus = ExecutionStatus.NotRun;
    private AnalysisStage _currentStage = AnalysisStage.InputValidation;
    private double _progressFraction;
    private string _progressDetail = string.Empty;
    private string? _progressResourceKey;
    private AnalysisAdmissionDecision? _liveAdmission;
    private int _discardedLateResultCount;

    private Guid _activeResultProjectId;
    private Guid _lastObservedProjectId;
    private bool _lastRunWasRejected;
    private string? _activeRunResultId;
    private string? _activeRunDigestSha256;
    private string? _activeRunBoundInputHash;
    private string? _activeRunBoundMeshHash;
    private string? _activeRunBackendSummary;
    private TimeSpan? _activeResultElapsed;
    private string _currentPointStatusSummary = string.Empty;
    private string _currentPointLongWaveSummary = string.Empty;
    private string _longWavelengthEndpointAlertText = string.Empty;

    public K2InternalAnalysisViewModel(
        DesktopEditorViewModel editor,
        IActiveProjectWorkspace? workspace = null,
        IInternalFsmAnalysisService? internalAnalysisService = null,
        EditorLabels? labels = null,
        bool attachToEditor = true)
    {
        ArgumentNullException.ThrowIfNull(editor);

        _editor = editor;
        _workspace = workspace;
        _internalAnalysisService = internalAnalysisService;
        _labels = labels ?? editor.Labels;

        RunInternalAnalysisCommand = new EditorRelayCommand(
            () => _ = RunInternalAnalysisAsync(),
            () => CanRunInternalAnalysis);
        CancelInternalAnalysisCommand = new EditorRelayCommand(
            () => CancelInternalAnalysis(),
            () => CanCancelInternalAnalysis);
        ApplyK2R1Baseline100Command = new EditorRelayCommand(
            () => ApplyK2R1BaselinePreset(1.00),
            () => !IsRunning && !IsReadOnlyReference);
        ApplyK2R1Baseline125Command = new EditorRelayCommand(
            () => ApplyK2R1BaselinePreset(1.25),
            () => !IsRunning && !IsReadOnlyReference);
        SyncUnitStressAxialLoadCommand = new EditorRelayCommand(
            SyncUnitStressAxialLoadFromCurrentMesh,
            () => !IsRunning && !IsReadOnlyReference && _editor.ActiveBuiltMesh is not null);
        ApplyLogSweepCommand = new EditorRelayCommand(
            () => _editor.AnalysisMode.GenerateLogHalfWavelengths(),
            () => !IsRunning && !IsReadOnlyReference && _editor.AnalysisMode.IsSignatureCurveMode);

        _labels.PropertyChanged += OnLabelsChanged;
        _editor.PropertyChanged += OnEditorPropertyChanged;
        _editor.AnalysisMode.PropertyChanged += OnAnalysisModePropertyChanged;
        if (_workspace is not null)
        {
            _workspace.WorkspaceChanged += OnWorkspaceChanged;
            _workspace.SelectionChanged += OnSelectionChanged;
        }

        if (attachToEditor)
        {
            _editor.AttachInternalAnalysisCoordinator(this);
        }

        if (internalAnalysisService is IInternalFsmLoadingPreviewService previewService &&
            !_editor.Loading.HasLoadingPreviewService)
        {
            _editor.Loading.AttachLoadingPreviewService(previewService);
        }

        RefreshAdmissionPreview();
        SyncSameRunSummaryFromWorkspace();
    }

    public event EventHandler? StateChanged;

    public DesktopEditorViewModel Editor => _editor;
    public IActiveProjectWorkspace? Workspace => _workspace;
    public EditorLabels Labels => _labels;

    public ObservableCollection<EditorDiagnosticDisplayItem> RunDiagnostics { get; } = [];
    public ObservableCollection<K2PointSummaryItem> SameRunPointItems { get; } = [];

    public EditorRelayCommand RunInternalAnalysisCommand { get; }
    public EditorRelayCommand CancelInternalAnalysisCommand { get; }
    public EditorRelayCommand ApplyK2R1Baseline100Command { get; }
    public EditorRelayCommand ApplyK2R1Baseline125Command { get; }
    public EditorRelayCommand SyncUnitStressAxialLoadCommand { get; }
    public EditorRelayCommand ApplyLogSweepCommand { get; }

    public bool IsServiceRegistered => _internalAnalysisService is not null;
    public bool IsReadOnlyReference => _workspace?.IsReadOnlyReference == true;
    public bool IsRunning => _runState is K2RunLifecycleState.Running or K2RunLifecycleState.Cancelling;
    public bool CanRunInternalAnalysis => IsAdmissionAllowed && !IsRunning && _editor.IsInputValid && !IsReadOnlyReference;
    public bool CanCancelInternalAnalysis => _runState == K2RunLifecycleState.Running;

    public K2RunLifecycleState RunState => _runState;
    public ExecutionStatus LastExecutionStatus => _lastExecutionStatus;
    public bool IsLastRunRejected => _runState == K2RunLifecycleState.Failed && (_lastRunWasRejected || _liveAdmission is { IsAllowed: false });
    public string LastFailureReason
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_progressDetail))
            {
                return _progressDetail.Trim();
            }

            if (RunDiagnostics.Count > 0 && !string.IsNullOrWhiteSpace(RunDiagnostics[0].Reason))
            {
                return RunDiagnostics[0].Reason.Trim();
            }

            return _labels.Text(EditorKeys.K2StatusFailedDefault);
        }
    }
    public AnalysisStage CurrentStage => _currentStage;
    public double ProgressFraction => _progressFraction;
    public double ProgressPercent => Math.Round(_progressFraction * 100.0, 1);
    public bool ShowProgressBar => IsRunning || _progressFraction > 0.0;

    public int DiscardedLateResultCount => _discardedLateResultCount;
    public int WorkspaceDiscardedStaleCount => _workspace?.DiscardedStaleAsyncResultCount ?? 0;

    public string? ActiveRunResultId => _activeRunResultId;
    public string? ActiveRunDigestSha256 => _activeRunDigestSha256;
    public string? ActiveRunBoundInputHash => _activeRunBoundInputHash;
    public string? ActiveRunBoundMeshHash => _activeRunBoundMeshHash;

    public bool HasCurrentAutonomousResult =>
        _workspace is not null
            ? _workspace.HasCurrentUsableResult && _workspace.ActiveResult?.Provenance.SourceKind == ResultSourceKind.Autonomous
            : _runState == K2RunLifecycleState.Completed && _editor.ResultLifecycle.Freshness == EditorResultFreshness.Current;

    public bool IsResultStale =>
        _runState == K2RunLifecycleState.Stale ||
        (_workspace is not null &&
         _workspace.ActiveResult?.Provenance.SourceKind == ResultSourceKind.Autonomous &&
         _workspace.CurrentSnapshot.ResultStaleness != ResultStalenessState.Current);

    public bool HasRunDiagnostics => RunDiagnostics.Count > 0;
    public bool HasSameRunPoints => SameRunPointItems.Count > 0;
    public bool HasUnappliedLogSweepSettings => _editor.AnalysisMode.HasUnappliedLogSweepSettings;
    public string UnappliedLogSweepNotice => _editor.AnalysisMode.UnappliedLogSweepNotice;
    public string ActiveHalfWavelengthSummary => _editor.AnalysisMode.ActiveHalfWavelengthSummary;
    public string SignedScanLimitNotice => _editor.AnalysisMode.SignedScanLimitNotice;
    public string ScanRangeBoundaryNotice => _editor.AnalysisMode.ScanRangeBoundaryNotice;
    public bool HasScanRangeBoundaryAlert => _editor.AnalysisMode.HasScanRangeBoundaryAlert;
    public bool HasScanRangeBoundaryNotice => !string.IsNullOrWhiteSpace(ScanRangeBoundaryNotice);
    public string CurrentPointStatusSummary => string.IsNullOrWhiteSpace(_currentPointStatusSummary)
        ? _labels.Text(EditorKeys.K2R32CurrentPointStatusNone)
        : _currentPointStatusSummary;
    public string CurrentPointLongWaveSummary => _currentPointLongWaveSummary;
    public bool HasCurrentPointLongWaveSummary => !string.IsNullOrWhiteSpace(_currentPointLongWaveSummary);
    public string LongWavelengthEndpointAlertText => _longWavelengthEndpointAlertText;
    public bool HasLongWavelengthEndpointAlert => !string.IsNullOrWhiteSpace(_longWavelengthEndpointAlertText);
    public bool IsLippedChannelPresetActive => _editor.IsOpenPresetMode && _editor.Section.SelectedPreset == PresetSectionKind.LippedChannel;

    public bool NeedsUnitStressSync
    {
        get
        {
            if (IsReadOnlyReference || _editor.Loading.IsK2LoadCaseMode || _editor.ActiveBuiltMesh is not { } mesh)
            {
                return false;
            }

            double areaMm2 = ComputeMidlineAreaMm2(mesh);
            if (!double.IsFinite(areaMm2) || areaMm2 <= 0.0)
            {
                return false;
            }

            LoadingDefinition? loading = _editor.Loading.ValidatedLoading;
            if (loading?.CentroidalLoading is not { } c)
            {
                return true;
            }

            double tol = 1e-6 * Math.Max(1.0, areaMm2);
            return Math.Abs(c.AxialForceN - areaMm2) > tol ||
                   Math.Abs(c.MomentXMxNmm) > 1e-9 ||
                   Math.Abs(c.MomentZMzNmm) > 1e-9;
        }
    }

    public string UnitStressSyncNotice
    {
        get
        {
            if (!NeedsUnitStressSync || _editor.ActiveBuiltMesh is not { } mesh)
            {
                return string.Empty;
            }

            double areaMm2 = ComputeMidlineAreaMm2(mesh);
            return _labels.Format(
                EditorKeys.K2R2UnitStressSyncNeededFormat,
                areaMm2.ToString("G7", CultureInfo.InvariantCulture));
        }
    }

    public string R2LiveSectionParametersSummary
    {
        get
        {
            if (_editor.IsPresetMode &&
                _editor.Section.ValidatedSectionDefinition?.PresetParameters is LippedChannelSectionParameters lc &&
                _editor.ActiveBuiltMesh is { } mesh)
            {
                double h = lc.OuterDepthMm;
                double b = lc.OuterFlangeWidthMm;
                double d = lc.OuterLipLengthMm;
                double t = lc.ThicknessMm;
                double bh = h > 0.0 ? b / h : 0.0;
                double db = b > 0.0 ? d / b : 0.0;
                double hm = h - t;
                double bm = b - t;
                double dm = d - (t * 0.5);
                int dofs = mesh.Nodes.Count * 4;
                return _labels.Format(
                    EditorKeys.K2R2LiveParamsSectionFormat,
                    h.ToString("G6", CultureInfo.InvariantCulture),
                    b.ToString("G6", CultureInfo.InvariantCulture),
                    d.ToString("G6", CultureInfo.InvariantCulture),
                    t.ToString("G6", CultureInfo.InvariantCulture),
                    bh.ToString("F3", CultureInfo.InvariantCulture),
                    db.ToString("F3", CultureInfo.InvariantCulture),
                    hm.ToString("G6", CultureInfo.InvariantCulture),
                    bm.ToString("G6", CultureInfo.InvariantCulture),
                    dm.ToString("G6", CultureInfo.InvariantCulture),
                    lc.StraightSubdivisions,
                    mesh.Strips.Count,
                    mesh.Nodes.Count,
                    dofs,
                    lc.OuterCornerRadiusMm.ToString("G6", CultureInfo.InvariantCulture));
            }

            return _labels.Text(EditorKeys.K2R2LiveParamsOtherSection);
        }
    }

    public AnalysisAdmissionDecision? LiveAdmission => _liveAdmission;
    public bool IsAdmissionAllowed => _workspace is not null && _liveAdmission?.IsAllowed == true;
    public string AdmissionCode => _liveAdmission?.Code ?? (IsServiceRegistered ? string.Empty : BlockedCode);

    public string RunStateBadgeText => _runState switch
    {
        K2RunLifecycleState.Idle => _labels.Text(EditorKeys.K2StateIdle),
        K2RunLifecycleState.Running => _labels.Text(EditorKeys.K2StateRunning),
        K2RunLifecycleState.Cancelling => _labels.Text(EditorKeys.K2StateCancelling),
        K2RunLifecycleState.Completed => _labels.Text(EditorKeys.K2StateCompleted),
        K2RunLifecycleState.Cancelled => _labels.Text(EditorKeys.K2StateCancelled),
        K2RunLifecycleState.Failed => _labels.Text(EditorKeys.K2StateFailed),
        K2RunLifecycleState.Stale => _labels.Text(EditorKeys.K2StateStale),
        _ => _labels.Text(EditorKeys.K2StateIdle)
    };

    public string RunStateBadgeBackground => _runState switch
    {
        K2RunLifecycleState.Running or K2RunLifecycleState.Cancelling => "#172554",
        K2RunLifecycleState.Completed => "#064E3B",
        K2RunLifecycleState.Cancelled => "#334155",
        K2RunLifecycleState.Failed => "#450A0A",
        K2RunLifecycleState.Stale => "#451A03",
        _ => "#1E293B"
    };

    public string RunStateBadgeBorder => _runState switch
    {
        K2RunLifecycleState.Running or K2RunLifecycleState.Cancelling => "#38BDF8",
        K2RunLifecycleState.Completed => "#10B981",
        K2RunLifecycleState.Cancelled => "#94A3B8",
        K2RunLifecycleState.Failed => "#EF4444",
        K2RunLifecycleState.Stale => "#F59E0B",
        _ => "#64748B"
    };

    public string RunStateBadgeForeground => _runState switch
    {
        K2RunLifecycleState.Running or K2RunLifecycleState.Cancelling => "#E0F2FE",
        K2RunLifecycleState.Completed => "#A7F3D0",
        K2RunLifecycleState.Cancelled => "#E2E8F0",
        K2RunLifecycleState.Failed => "#FECACA",
        K2RunLifecycleState.Stale => "#FEF3C7",
        _ => "#CBD5E1"
    };

    public string CompactAdmissionSummaryText => IsAdmissionAllowed
        ? _labels.Text(EditorKeys.K2ReadyShort) : AdmissionSummaryText;

    public string AdmissionSummaryText
    {
        get
        {
            if (!IsServiceRegistered || _workspace is null)
            {
                return _labels.Text(EditorKeys.K2ServiceUnavailable);
            }

            if (IsReadOnlyReference)
            {
                return _labels.Text(EditorKeys.K2ReadOnlyBlocked);
            }

            if (!_editor.IsInputValid)
            {
                return _labels.Text(EditorKeys.K2InputInvalidNotice);
            }

            if (_liveAdmission is null)
            {
                return _labels.Text(EditorKeys.K2StateIdle);
            }

            return _liveAdmission.IsAllowed
                ? _labels.Format(EditorKeys.K2AdmissionAllowedFormat, _liveAdmission.Code, _liveAdmission.Reason)
                : _labels.Format(EditorKeys.K2AdmissionRejectedFormat, _liveAdmission.Code, _liveAdmission.Reason);
        }
    }

    public string ProgressSummaryText
    {
        get
        {
            string detail = _progressResourceKey is { } resourceKey
                ? _labels.Format(resourceKey, _progressDetail)
                : _progressDetail;

            if (_runState == K2RunLifecycleState.Running)
            {
                string stage = _currentStage switch
                {
                    AnalysisStage.InputValidation => _labels.Text(EditorKeys.K2StageValidation),
                    AnalysisStage.Assembly => _labels.Text(EditorKeys.K2StageAssembly),
                    AnalysisStage.EigenSolve => _labels.Text(EditorKeys.K2StageSolve),
                    _ => _currentStage.ToString()
                };
                return _labels.Format(
                    EditorKeys.K2ProgressRunningFormat,
                    stage,
                    ProgressPercent.ToString("F0", CultureInfo.InvariantCulture),
                    string.IsNullOrWhiteSpace(detail) ? "..." : detail);
            }

            if (_runState == K2RunLifecycleState.Completed && _workspace?.ActiveResult is { } attached &&
                attached.AnalysisResult is { } result && HasCurrentAutonomousResult)
            {
                var unavailable = result.Points.Where(p => !p.Modes.Any(m => K2StressSummaryHelper.IsModeSelectable(p, m))).ToArray();
                int selectable = result.Points.Count - unavailable.Length;
                string rangeWarning = SignatureScanPlanner.LowestAtLowerBoundary(result)
                    ? " " + _labels.Text(EditorKeys.ShortWaveWarning) : string.Empty;
                if (selectable > 0 && unavailable.Length > 0)
                {
                    string lengths = string.Join(", ", unavailable.Take(6).Select(p =>
                        p.LengthMm.ToString("G8", CultureInfo.InvariantCulture)));
                    return _labels.Format(EditorKeys.K2StatusPartialSummary, selectable, result.Points.Count,
                        lengths + (unavailable.Length > 6 ? "…" : string.Empty)) + rangeWarning;
                }
                if (selectable == 0)
                {
                    if (unavailable.All(p => p.BucklingStatus == FsmBucklingPointStatus.NoPositiveRoot))
                        return _labels.Format(EditorKeys.K2R3StatusCompletedNoModesFormat, result.Points.Count);
                    var reasons = unavailable.GroupBy(p => p.BucklingStatus)
                        .Select(g => $"{_labels.FormatBucklingPointStatus(g.Key)} × {g.Count()}");
                    return _labels.Format(EditorKeys.K2R3StatusNoCertifiedModesFormat, string.Join(", ", reasons));
                }
                string key = attached.IsRestoredFromProject
                    ? EditorKeys.K2StatusRestoredSummaryFormat : EditorKeys.K2StatusCompletedSummaryFormat;
                int modeCount = result.Points.Sum(p => p.Modes.Count(m => K2StressSummaryHelper.IsModeSelectable(p, m)));
                return _labels.Format(key, result.Points.Count, modeCount) + rangeWarning;
            }

            if (!string.IsNullOrWhiteSpace(detail))
            {
                return detail;
            }

            return _runState switch
            {
                K2RunLifecycleState.Completed => _labels.Text(EditorKeys.K2StatusCompletedDefault),
                K2RunLifecycleState.Cancelled => _labels.Text(EditorKeys.K2StatusCancelledDefault),
                K2RunLifecycleState.Failed => _labels.Text(EditorKeys.K2StatusFailedDefault),
                K2RunLifecycleState.Stale => _labels.Text(EditorKeys.K2StatusStaleDefault),
                _ => _labels.Text(EditorKeys.K2StatusIdleDefault)
            };
        }
    }

    public string RunIdentitySummaryText
    {
        get
        {
            if (!HasCurrentAutonomousResult || string.IsNullOrWhiteSpace(_activeRunResultId))
            {
                return _labels.Format(
                    EditorKeys.K2IdentityEmptyFormat,
                    _discardedLateResultCount,
                    WorkspaceDiscardedStaleCount);
            }

            string elapsed = _activeResultElapsed is { } ts
                ? string.Create(CultureInfo.InvariantCulture, $"{ts.TotalMilliseconds:F0} ms")
                : "—";
            return _labels.Format(
                EditorKeys.K2IdentityActiveFormat,
                _activeRunBackendSummary ?? "K2-Internal",
                ShortHash(_activeRunBoundInputHash ?? string.Empty),
                ShortHash(_activeRunBoundMeshHash ?? string.Empty),
                ShortHash(_activeRunDigestSha256 ?? string.Empty),
                elapsed,
                _discardedLateResultCount,
                WorkspaceDiscardedStaleCount,
                _activeRunResultId,
                _labels.Text(_workspace?.ActiveResult?.IsRestoredFromProject == true
                    ? EditorKeys.K2SourceRestored : EditorKeys.K2SourceCalculated));
        }
    }

    /// <summary>
    /// Populates the K2-R1 Windows verification preset in the K1 editor:
    /// Sharp-corner LippedChannel H/B/D = 121/81/15.5 mm, t = 1.00 or 1.25 mm,
    /// 3 straight subdivisions, R = 0, default steel E = 210000 MPa, ν = 0.30,
    /// SignatureCurve a = [60, 100, 300, 600, 1200, 3000, 6000] mm,
    /// and uniform centroidal axial compression σref = 1 MPa (Nref = A × 1 MPa, Mx = Mz = 0).
    /// </summary>
    public void ApplyK2R1BaselinePreset(double thicknessMm = 1.00)
    {
        if (IsRunning || IsReadOnlyReference)
        {
            return;
        }

        UnitConverter.RequirePositiveFinite(thicknessMm, nameof(thicknessMm));

        _editor.SetSectionMode(SectionEditorMode.OpenPreset);
        _editor.Material.ResetDefaultSteelCommand.Execute(null);

        _editor.Section.SelectedPreset = PresetSectionKind.LippedChannel;
        _editor.Section.LengthUnit = LengthDisplayUnit.Millimeter;
        _editor.Section.SectionId = string.Create(CultureInfo.InvariantCulture, $"k2-r1-c120-t{thicknessMm:F2}").Replace('.', '_');
        _editor.Section.SectionName = string.Create(CultureInfo.InvariantCulture, $"K2-R1 LippedChannel 121x81x15.5 t={thicknessMm:F2} mm");
        _editor.Section.PrimaryHeightOrSideText = "121";
        _editor.Section.SecondaryWidthText = "81";
        _editor.Section.LipLengthText = "15.5";
        _editor.Section.ThicknessText = thicknessMm.ToString("F2", CultureInfo.InvariantCulture);
        _editor.Section.CornerRadiusText = "0";
        _editor.Section.StraightSubdivisionsText = "3";
        _editor.Section.CornerSubdivisionsText = "0";

        _editor.AnalysisMode.SelectedAnalysisType = AnalysisType.SignatureCurve;
        _editor.AnalysisMode.HalfWavelengthUnit = LengthDisplayUnit.Millimeter;
        _editor.AnalysisMode.ApplyExplicitHalfWavelengthListMm(
            DefaultK2R1HalfWavelengthsMm,
            "Applied K2-R1 example half-wavelength sequence.");
        _editor.AnalysisMode.RequestedModeCountText = "10";
        _editor.AnalysisMode.IncludeClusterCompletion = true;

        _editor.CaseId = string.Create(CultureInfo.InvariantCulture, $"K2-R1-C120x80x15-T{thicknessMm:F2}-SS");
        _editor.CaseOrigin = CaseOriginKind.Derived;

        if (_editor.Loading.HasLoadingPreviewService)
        {
            _editor.Loading.SelectK2LoadCase(FsmLoadCase.PureCompression);
        }
        else
        {
            SyncUnitStressAxialLoadFromCurrentMesh();
        }

        _editor.RequestCanvasFit();
    }

    /// <summary>
    /// Computes Nref = AreaMm2 * 1.0 MPa strictly from the CURRENT built mesh (never reusing previous area)
    /// and configures uniform centroidal axial compression (Mx = 0, Mz = 0).
    /// In K2-R3 structured mode with a registered preview service, selects Pure Compression directly.
    /// </summary>
    public void SyncUnitStressAxialLoadFromCurrentMesh()
    {
        if (IsRunning || IsReadOnlyReference || _editor.ActiveBuiltMesh is not { } mesh)
        {
            return;
        }

        if (_editor.Loading.IsK2LoadCaseMode && _editor.Loading.HasLoadingPreviewService)
        {
            _editor.Loading.SelectK2LoadCase(FsmLoadCase.PureCompression);
            return;
        }

        double areaMm2 = ComputeMidlineAreaMm2(mesh);
        if (!double.IsFinite(areaMm2) || areaMm2 <= 0.0)
        {
            return;
        }

        _editor.Loading.UseK2LoadCaseMode = false;
        _editor.Loading.SelectedLoadingKind = LoadingInputKind.CentroidalResultants;
        _editor.Loading.ForceUnit = ForceDisplayUnit.Newton;
        _editor.Loading.MomentUnit = MomentDisplayUnit.NewtonMillimeter;
        _editor.Loading.LoadingId = "k2-axial-1mpa";
        _editor.Loading.Source = "K2 uniform axial compression (sigma_ref = 1.0 MPa)";
        _editor.Loading.AxialForceText = areaMm2.ToString("G15", CultureInfo.InvariantCulture);
        _editor.Loading.MomentXText = "0";
        _editor.Loading.MomentZText = "0";
    }

    /// <summary>
    /// Executes one scoped K2 internal FSM analysis against the current frozen editor input.
    /// Uses <see cref="WorkspaceAsyncToken"/> and <see cref="IActiveProjectWorkspace.TryCommitAsyncResult"/>
    /// to reject late results after input edits, project transitions, cancellation, or superseded runs.
    /// </summary>
    public Task<ExecutionStatus> RunInternalAnalysisAsync(CancellationToken externalCancellationToken = default) =>
        RunAsync(null, externalCancellationToken);

    internal bool CanRefine => _internalAnalysisService is IInternalFsmSignatureRefinement && CanRunInternalAnalysis;

    internal Task<ExecutionStatus> RefineInternalAnalysisAsync(double selectedLengthMm) =>
        RunAsync(selectedLengthMm, default);

    private async Task<ExecutionStatus> RunAsync(double? selectedLengthMm, CancellationToken externalCancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_internalAnalysisService is null || _workspace is null)
        {
            await DispatchToUiAsync(() =>
            {
                SetFailedState(
                    [Diagnostic.Create(
                        BlockedCode,
                        DiagnosticSeverity.Error,
                        AnalysisStage.EigenSolve,
                        "Internal K2 verification requires both the internal solver service and the active workspace.")],
                    _labels.Text(EditorKeys.K2ServiceUnavailable));
            }).ConfigureAwait(false);
            return ExecutionStatus.Failed;
        }

        if (IsReadOnlyReference)
        {
            await DispatchToUiAsync(() =>
            {
                _lastRunWasRejected = true;
                SetFailedState(
                    [Diagnostic.Create(
                        NotSupportedCode,
                        DiagnosticSeverity.Error,
                        AnalysisStage.InputValidation,
                        "Cannot run K2 internal analysis on a read-only reference project.")],
                    _labels.Text(EditorKeys.K2ReadOnlyBlocked));
            }).ConfigureAwait(false);
            return ExecutionStatus.Failed;
        }

        EditorValidationSummary validation = await DispatchToUiAsync(_editor.ValidateAndFreeze).ConfigureAwait(false);
        if (!validation.IsValid || validation.FrozenSnapshot is not { } frozen)
        {
            await DispatchToUiAsync(() =>
            {
                SetFailedState(
                    validation.Diagnostics.Count > 0
                        ? validation.Diagnostics
                        : [Diagnostic.Create(
                            EditorDiagnosticCodes.InputRequired,
                            DiagnosticSeverity.Error,
                            AnalysisStage.InputValidation,
                            "Current editor inputs are invalid; fix validation errors before running K2 internal analysis.")],
                    _labels.Text(EditorKeys.K2InputInvalidNotice));
            }).ConfigureAwait(false);
            return ExecutionStatus.Failed;
        }

        AnalysisInput input = frozen.AnalysisInput;
        string capturedInputHash = frozen.CanonicalInputHash;
        string capturedMeshHash = input.Mesh.ContentHash ?? string.Empty;

        AnalysisResult? previous = selectedLengthMm.HasValue && _workspace.HasCurrentUsableResult
            ? _workspace.ActiveResult?.AnalysisResult : null;
        if (selectedLengthMm.HasValue && (previous is null || _internalAnalysisService is not IInternalFsmSignatureRefinement || IsRunning))
            return ExecutionStatus.Failed;

        AnalysisAdmissionDecision admission = EvaluateAdmission(_internalAnalysisService, input);
        await DispatchToUiAsync(() =>
        {
            _liveAdmission = admission;
            OnPropertyChanged(nameof(LiveAdmission));
            OnPropertyChanged(nameof(IsAdmissionAllowed));
            OnPropertyChanged(nameof(AdmissionCode));
            OnPropertyChanged(nameof(AdmissionSummaryText));
            OnPropertyChanged(nameof(CompactAdmissionSummaryText));
            OnPropertyChanged(nameof(CanRunInternalAnalysis));
            RunInternalAnalysisCommand.RaiseCanExecuteChanged();
        }).ConfigureAwait(false);

        if (!admission.IsAllowed)
        {
            IReadOnlyList<Diagnostic> rejectionDiags = admission.Diagnostics.Count > 0
                ? admission.Diagnostics
                : [Diagnostic.Create(
                    string.IsNullOrWhiteSpace(admission.Code) ? NotSupportedCode : admission.Code,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    string.IsNullOrWhiteSpace(admission.Reason) ? "Input rejected by K2 internal admission." : admission.Reason,
                    caseId: input.CaseId)];

            await DispatchToUiAsync(() =>
            {
                _lastRunWasRejected = true;
                SetFailedState(rejectionDiags, $"{admission.Code}: {admission.Reason}");
            }).ConfigureAwait(false);
            return ExecutionStatus.Failed;
        }

        var runCts = new CancellationTokenSource();
        CancellationTokenSource? linkedExternalCts = externalCancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(runCts.Token, externalCancellationToken)
            : null;
        CancellationToken runLocalToken = linkedExternalCts?.Token ?? runCts.Token;

        long runId;
        WorkspaceAsyncToken? wsToken;
        CancellationToken effectiveToken;

        lock (_runGate)
        {
            CancelPreviousRunCtsLocked();
            runId = Interlocked.Increment(ref _runSequence);
            _activeRunId = runId;
            _activeRunCts = runCts;
            _activeRunInputHash = capturedInputHash;
            _activeRunMeshHash = capturedMeshHash;
            wsToken = _workspace?.BeginAsyncOperation("K2InternalFsmAnalysis", runLocalToken);
            _activeRunToken = wsToken;
            effectiveToken = wsToken?.CancellationToken ?? runLocalToken;
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        await DispatchToUiAsync(() =>
        {
            _runState = K2RunLifecycleState.Running;
            _lastRunWasRejected = false;
            _lastExecutionStatus = ExecutionStatus.NotRun;
            _currentStage = AnalysisStage.InputValidation;
            _progressFraction = 0.0;
            SetProgressMessage(EditorKeys.K2ProgressStarting);
            ReplaceRunDiagnostics([]);
            RaiseAllProperties();
        }).ConfigureAwait(false);

        var progress = new DirectProgress<AnalysisProgressReport>(report =>
        {
            if (report is null)
            {
                return;
            }

            DispatchToUi(() => HandleProgressReport(runId, wsToken, capturedInputHash, capturedMeshHash, report));
        });

        AnalysisExecutionResponse? response = null;
        Exception? failureException = null;
        bool threwCancellation = false;

        try
        {
            response = previous is not null && selectedLengthMm is double focus &&
                _internalAnalysisService is IInternalFsmSignatureRefinement refinement
                ? await refinement.RefineAsync(input, previous, focus, progress, effectiveToken).ConfigureAwait(false)
                : await _internalAnalysisService.RunSingleAnalysisAsync(input, progress, effectiveToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            threwCancellation = true;
        }
        catch (Exception ex)
        {
            failureException = ex;
        }
        finally
        {
            stopwatch.Stop();
        }

        try
        {
            return await DispatchToUiAsync(() => FinalizeRunOnUiThread(
                runId,
                wsToken,
                runCts,
                externalCancellationToken,
                input,
                capturedInputHash,
                capturedMeshHash,
                response,
                threwCancellation,
                failureException,
                stopwatch.Elapsed)).ConfigureAwait(false);
        }
        finally
        {
            lock (_runGate)
            {
                if (ReferenceEquals(_activeRunCts, runCts))
                {
                    _activeRunCts = null;
                    _activeRunToken = null;
                    _activeRunInputHash = null;
                    _activeRunMeshHash = null;
                }
            }

            linkedExternalCts?.Dispose();
            runCts.Dispose();
        }
    }

    /// <summary>
    /// Cancels any currently running K2 internal analysis immediately. Any late result from the
    /// cancelled run is guaranteed to be rejected and will never bind to workspace, curves, or 3D mode.
    /// </summary>
    public void CancelInternalAnalysis(string? reason = null)
    {
        CancellationTokenSource? ctsToCancel;
        lock (_runGate)
        {
            ctsToCancel = _activeRunCts;
        }

        if (ctsToCancel is null)
        {
            return;
        }

        try
        {
            ctsToCancel.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already completed and disposed.
        }

        DispatchToUi(() =>
        {
            if (_runState == K2RunLifecycleState.Running)
            {
                _runState = K2RunLifecycleState.Cancelling;
                if (string.IsNullOrWhiteSpace(reason))
                    SetProgressMessage(EditorKeys.K2ProgressCancelling);
                else
                    SetProgressMessage(detail: reason.Trim());
                RaiseAllProperties();
            }
        });
    }

    /// <summary>
    /// Selects a specific (OriginalLengthIndex, OriginalModeNumber) eigenpair strictly from the
    /// currently attached <see cref="ResultSourceKind.Autonomous"/> run, binding both Curves and 3D Mode.
    /// </summary>
    public bool TrySelectPointFromCurrentRun(int originalLengthIndex, int originalModeNumber)
    {
        if (_workspace is null ||
            !_workspace.HasCurrentUsableResult ||
            _workspace.ActiveResult is not { } active ||
            active.Provenance.SourceKind != ResultSourceKind.Autonomous ||
            active.AnalysisResult is not { } ar ||
            originalLengthIndex < 0 ||
            originalLengthIndex >= ar.Points.Count)
        {
            return false;
        }

        LengthAnalysisPointResult pt = ar.Points[originalLengthIndex];
        if (!K2StressSummaryHelper.IsPointCertified(pt))
        {
            return false;
        }

        BucklingMode? mode = pt.Modes.FirstOrDefault(m => m.ModeIndex == originalModeNumber);
        if (!K2StressSummaryHelper.IsModeSelectable(pt, mode))
        {
            return false;
        }

        string? clusterId = mode!.ClusterId > 0
            ? mode.ClusterId.ToString(CultureInfo.InvariantCulture)
            : null;

        var key = new ModeSelectionKey(
            sourceKind: active.Provenance.SourceKind,
            datasetId: active.Provenance.DatasetId,
            modelId: active.Provenance.ModelId,
            resultDigestSha256: active.Provenance.ResultDigestSha256,
            lengthKind: pt.LengthKind,
            originalLengthIndex: originalLengthIndex,
            originalModeNumber: mode.ModeIndex,
            clusterOrBasisId: clusterId,
            projectVersion: active.BoundProjectVersion);

        OperationResult<ModeSelectionKey> selection = _workspace.TrySelectMode(key);
        SyncSameRunSummaryFromWorkspace();
        return selection.IsSuccess;
    }

    private ExecutionStatus FinalizeRunOnUiThread(
        long runId,
        WorkspaceAsyncToken? wsToken,
        CancellationTokenSource runCts,
        CancellationToken externalCancellationToken,
        AnalysisInput submittedInput,
        string capturedInputHash,
        string capturedMeshHash,
        AnalysisExecutionResponse? response,
        bool threwCancellation,
        Exception? failureException,
        TimeSpan elapsed)
    {
        bool isLatestRun = runId == Interlocked.Read(ref _activeRunId);
        bool localCancelled = runCts.IsCancellationRequested || externalCancellationToken.CanBeCanceled && externalCancellationToken.IsCancellationRequested;
        bool workspaceTokenStillValid = wsToken is not { } token || (_workspace?.CanApplyAsyncResult(token) ?? true);
        string? currentInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
        string? currentMeshHash = _editor.ActiveBuiltMesh?.ContentHash;
        bool inputStillMatches = string.Equals(currentInputHash, capturedInputHash, StringComparison.Ordinal) &&
                                 string.Equals(currentMeshHash, capturedMeshHash, StringComparison.Ordinal);

        // 1. Late / superseded / invalidated / cancelled guard
        if (!isLatestRun || localCancelled || !workspaceTokenStillValid || !inputStillMatches)
        {
            bool wasLateCompletedPayload = !threwCancellation &&
                                           failureException is null &&
                                           response is { ExecutionStatus: ExecutionStatus.Completed, Result: not null };

            Diagnostic? staleDiag = null;
            if (wasLateCompletedPayload)
            {
                _discardedLateResultCount++;
                if (_workspace is not null && wsToken is { } staleToken)
                {
                    _ = _workspace.TryCommitAsyncResult(staleToken, static () => { }, out staleDiag);
                }
            }

            if (isLatestRun)
            {
                if (!inputStillMatches || (!workspaceTokenStillValid && !localCancelled))
                {
                    _runState = IsResultStale ? K2RunLifecycleState.Stale : K2RunLifecycleState.Cancelled;
                    _lastExecutionStatus = ExecutionStatus.Cancelled;
                    _progressFraction = 0.0;
                    SetProgressMessage(wasLateCompletedPayload
                        ? EditorKeys.K2LateResultDiscardedNotice
                        : EditorKeys.K2InvalidatedDuringRunNotice);
                }
                else
                {
                    _runState = K2RunLifecycleState.Cancelled;
                    _lastExecutionStatus = ExecutionStatus.Cancelled;
                    _progressFraction = 0.0;
                    SetProgressMessage(wasLateCompletedPayload
                        ? EditorKeys.K2LateResultDiscardedNotice
                        : EditorKeys.K2StatusCancelledDefault);
                }

                var diags = new List<Diagnostic>();
                if (staleDiag is not null)
                {
                    diags.Add(staleDiag);
                }

                diags.Add(Diagnostic.Create(
                    wasLateCompletedPayload ? LateResultRejectedCode : CancelledCode,
                    DiagnosticSeverity.Info,
                    AnalysisStage.EigenSolve,
                    wasLateCompletedPayload
                        ? "Discarded late K2 analysis completion because inputs changed, workspace state changed, or the run was cancelled."
                        : "K2 internal analysis was cancelled before completion; no result was bound.",
                    caseId: submittedInput.CaseId));

                ReplaceRunDiagnostics(diags);
                RaiseAllProperties();
            }
            else if (wasLateCompletedPayload)
            {
                OnPropertyChanged(nameof(DiscardedLateResultCount));
                OnPropertyChanged(nameof(WorkspaceDiscardedStaleCount));
                OnPropertyChanged(nameof(RunIdentitySummaryText));
                StateChanged?.Invoke(this, EventArgs.Empty);
            }

            return ExecutionStatus.Cancelled;
        }

        // 2. Cancellation thrown or returned by service
        if (threwCancellation || response is { ExecutionStatus: ExecutionStatus.Cancelled })
        {
            _runState = K2RunLifecycleState.Cancelled;
            _lastExecutionStatus = ExecutionStatus.Cancelled;
            _progressFraction = 0.0;
            SetProgressMessage(EditorKeys.K2StatusCancelledDefault);

            IReadOnlyList<Diagnostic> cancelDiags = response?.Diagnostics is { Count: > 0 } rd
                ? rd
                : [Diagnostic.Create(
                    CancelledCode,
                    DiagnosticSeverity.Info,
                    AnalysisStage.EigenSolve,
                    "K2 internal analysis was cancelled; no result was bound and reference data was not substituted.",
                    caseId: submittedInput.CaseId)];
            ReplaceRunDiagnostics(cancelDiags);
            RaiseAllProperties();
            return ExecutionStatus.Cancelled;
        }

        // 3. Unhandled exception or Failed / null result
        if (failureException is not null)
        {
            SetFailedState(
                [Diagnostic.Create(
                    ExecutionFailedCode,
                    DiagnosticSeverity.Error,
                    AnalysisStage.EigenSolve,
                    $"K2 internal analysis failed with exception: {failureException.Message}",
                    caseId: submittedInput.CaseId)],
                failureException.Message);
            return ExecutionStatus.Failed;
        }

        if (response is null || response.ExecutionStatus != ExecutionStatus.Completed || response.Result is null)
        {
            IReadOnlyList<Diagnostic> failDiags = response?.Diagnostics is { Count: > 0 } rd
                ? rd
                : [Diagnostic.Create(
                    ExecutionFailedCode,
                    DiagnosticSeverity.Error,
                    AnalysisStage.EigenSolve,
                    "K2 internal analysis failed with no bindable result.",
                    caseId: submittedInput.CaseId)];
            string summary = failDiags.Count > 0 ? $"{failDiags[0].Code}: {failDiags[0].Reason}" : _labels.Text(EditorKeys.K2StatusFailedDefault);
            SetFailedState(failDiags, summary);
            return ExecutionStatus.Failed;
        }

        // 4. Publication precondition verification (source kind, certification, input/mesh hash, length integrity)
        IReadOnlyList<Diagnostic> publishErrors = ValidatePublicationPreconditions(submittedInput, response, capturedInputHash, capturedMeshHash);
        if (publishErrors.Count > 0)
        {
            var combined = new List<Diagnostic>(publishErrors);
            combined.AddRange(response.Diagnostics);
            SetFailedState(combined, $"{publishErrors[0].Code}: {publishErrors[0].Reason}");
            return ExecutionStatus.Failed;
        }

        AnalysisResult result = response.Result;
        if (_workspace is null || wsToken is not { } commitToken)
        {
            SetFailedState([Diagnostic.Create(BlockedCode, DiagnosticSeverity.Error, AnalysisStage.EigenSolve,
                "Internal K2 verification requires the active workspace.")], _labels.Text(EditorKeys.K2ServiceUnavailable));
            return ExecutionStatus.Failed;
        }

        OperationResult<WorkspaceResultDescriptor> publication;
        _isCommittingActiveRun = true;
        try
        {
            publication = _workspace.TryPublishInternalResult(commitToken, submittedInput, response);
        }
        finally
        {
            _isCommittingActiveRun = false;
        }

        if (!publication.IsSuccess || publication.Value is not { } attachedDescriptor)
        {
            if (!_workspace.CanApplyAsyncResult(commitToken))
            {
                _discardedLateResultCount++;
                _runState = IsResultStale ? K2RunLifecycleState.Stale : K2RunLifecycleState.Cancelled;
                _lastExecutionStatus = ExecutionStatus.Cancelled;
                _progressFraction = 0.0;
                SetProgressMessage(EditorKeys.K2LateResultDiscardedNotice);
                ReplaceRunDiagnostics(publication.Diagnostics);
                RaiseAllProperties();
                return ExecutionStatus.Cancelled;
            }

            SetFailedState(publication.Diagnostics, "Workspace rejected K2 result attachment.");
            return ExecutionStatus.Failed;
        }

        _runState = K2RunLifecycleState.Completed;
        _lastExecutionStatus = ExecutionStatus.Completed;
        _currentStage = AnalysisStage.EigenSolve;
        _progressFraction = 1.0;
        _activeResultElapsed = elapsed;
        _activeResultProjectId = commitToken.ProjectId;
        _activeRunResultId = attachedDescriptor.ResultId;
        _activeRunDigestSha256 = attachedDescriptor.Provenance.ResultDigestSha256;
        _activeRunBoundInputHash = capturedInputHash;
        _activeRunBoundMeshHash = capturedMeshHash;
        _activeRunBackendSummary = $"{result.Manifest.SolverBackendName} {result.Manifest.SolverBackendVersion}".Trim();

        var runDiags = new List<Diagnostic>(response.Diagnostics);
        foreach (Diagnostic d in result.Diagnostics)
        {
            if (!runDiags.Contains(d))
            {
                runDiags.Add(d);
            }
        }

        for (int i = 0; i < result.Points.Count; i++)
        {
            LengthAnalysisPointResult pt = result.Points[i];
            if (!K2StressSummaryHelper.IsPointCertified(pt) || pt.Diagnostics.Count > 0)
            {
                foreach (Diagnostic d in pt.Diagnostics)
                {
                    if (!runDiags.Contains(d))
                    {
                        runDiags.Add(d);
                    }
                }
            }
        }

        ReplaceRunDiagnostics(runDiags);

        // Bind initial governing eigenpair (lowest positive finite lambda with eigenvector on a certified point) from THIS exact run.
        bool boundAnyMode = false;
        if (_workspace is not null && TryFindGoverningModeKey(attachedDescriptor, out ModeSelectionKey? governingKey) && governingKey is not null)
        {
            _isCommittingActiveRun = true;
            try
            {
                boundAnyMode = _workspace.TrySelectMode(governingKey).IsSuccess;
            }
            finally
            {
                _isCommittingActiveRun = false;
            }
        }

        SyncSameRunSummaryFromWorkspace();
        SetProgressMessage();
        _ = boundAnyMode;
        RaiseAllProperties();
        return ExecutionStatus.Completed;
    }

    private void HandleProgressReport(
        long runId,
        WorkspaceAsyncToken? wsToken,
        string capturedInputHash,
        string capturedMeshHash,
        AnalysisProgressReport report)
    {
        if (_disposed || runId != Interlocked.Read(ref _activeRunId) || _runState != K2RunLifecycleState.Running)
        {
            return;
        }

        if (wsToken is { } token && _workspace is not null && !_workspace.CanApplyAsyncResult(token))
        {
            return;
        }

        if (!string.Equals(_editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash, capturedInputHash, StringComparison.Ordinal) ||
            !string.Equals(_editor.ActiveBuiltMesh?.ContentHash, capturedMeshHash, StringComparison.Ordinal))
        {
            return;
        }

        _currentStage = report.Stage;
        _progressFraction = double.IsFinite(report.FractionComplete)
            ? Math.Clamp(report.FractionComplete, 0.0, 1.0)
            : _progressFraction;
        SetProgressMessage(detail: string.IsNullOrWhiteSpace(report.Detail) ? report.StatusKey : report.Detail.Trim());

        OnPropertyChanged(nameof(CurrentStage));
        OnPropertyChanged(nameof(ProgressFraction));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ShowProgressBar));
        OnPropertyChanged(nameof(ProgressSummaryText));
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnWorkspaceChanged(object? sender, WorkspaceChangedEventArgs e)
    {
        if (_disposed || _isCommittingActiveRun)
        {
            return;
        }

        DispatchToUi(() =>
        {
            HandlePossibleInvalidation(e.Reason);
            RefreshAdmissionPreview();
            SyncSameRunSummaryFromWorkspace();
            RaiseAllProperties();
        });
    }

    private void OnSelectionChanged(object? sender, ModeSelectionChangedEventArgs e)
    {
        if (_disposed || _isCommittingActiveRun)
        {
            return;
        }

        DispatchToUi(() =>
        {
            SyncSameRunSummaryFromWorkspace();
            OnPropertyChanged(nameof(HasSameRunPoints));
            OnPropertyChanged(nameof(CurrentPointStatusSummary));
            OnPropertyChanged(nameof(CurrentPointLongWaveSummary));
            OnPropertyChanged(nameof(HasCurrentPointLongWaveSummary));
            OnPropertyChanged(nameof(LongWavelengthEndpointAlertText));
            OnPropertyChanged(nameof(HasLongWavelengthEndpointAlert));
            StateChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed || _isCommittingActiveRun)
        {
            return;
        }

        if (e.PropertyName is nameof(DesktopEditorViewModel.ValidationSummary)
            or nameof(DesktopEditorViewModel.IsInputValid)
            or nameof(DesktopEditorViewModel.ActiveBuiltMesh)
            or nameof(DesktopEditorViewModel.ResultLifecycle))
        {
            HandlePossibleInvalidation("Editor input changed.");
            RefreshAdmissionPreview();
            RaiseAllProperties();
        }
    }

    private void OnAnalysisModePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed || _isCommittingActiveRun)
        {
            return;
        }

        if (e.PropertyName is nameof(AnalysisModeEditorViewModel.HasUnappliedLogSweepSettings)
            or nameof(AnalysisModeEditorViewModel.UnappliedLogSweepNotice)
            or nameof(AnalysisModeEditorViewModel.ActiveHalfWavelengthSummary)
            or nameof(AnalysisModeEditorViewModel.SignedScanLimitNotice)
            or nameof(AnalysisModeEditorViewModel.ScanRangeBoundaryNotice)
            or nameof(AnalysisModeEditorViewModel.HasScanRangeBoundaryAlert)
            or nameof(AnalysisModeEditorViewModel.IsSignatureCurveMode))
        {
            OnPropertyChanged(nameof(HasUnappliedLogSweepSettings));
            OnPropertyChanged(nameof(UnappliedLogSweepNotice));
            OnPropertyChanged(nameof(ActiveHalfWavelengthSummary));
            OnPropertyChanged(nameof(SignedScanLimitNotice));
            OnPropertyChanged(nameof(ScanRangeBoundaryNotice));
            OnPropertyChanged(nameof(HasScanRangeBoundaryAlert));
            OnPropertyChanged(nameof(HasScanRangeBoundaryNotice));
            ApplyLogSweepCommand.RaiseCanExecuteChanged();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnLabelsChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Language switch updates localized labels only; never mutates run state, drafts, or hashes.
        OnPropertyChanged(nameof(RunStateBadgeText));
        OnPropertyChanged(nameof(AdmissionSummaryText));
        OnPropertyChanged(nameof(CompactAdmissionSummaryText));
        OnPropertyChanged(nameof(ProgressSummaryText));
        OnPropertyChanged(nameof(RunIdentitySummaryText));
        OnPropertyChanged(nameof(UnappliedLogSweepNotice));
        OnPropertyChanged(nameof(ActiveHalfWavelengthSummary));
        OnPropertyChanged(nameof(SignedScanLimitNotice));
        OnPropertyChanged(nameof(ScanRangeBoundaryNotice));
        OnPropertyChanged(nameof(HasScanRangeBoundaryAlert));
        OnPropertyChanged(nameof(HasScanRangeBoundaryNotice));
        OnPropertyChanged(nameof(R2LiveSectionParametersSummary));
        OnPropertyChanged(nameof(UnitStressSyncNotice));
        SyncSameRunSummaryFromWorkspace();
        OnPropertyChanged(nameof(CurrentPointStatusSummary));
        OnPropertyChanged(nameof(CurrentPointLongWaveSummary));
        OnPropertyChanged(nameof(HasCurrentPointLongWaveSummary));
        OnPropertyChanged(nameof(LongWavelengthEndpointAlertText));
        OnPropertyChanged(nameof(HasLongWavelengthEndpointAlert));
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void HandlePossibleInvalidation(string reason)
    {
        bool invalidateInFlight = false;
        CancellationTokenSource? ctsToCancel = null;

        lock (_runGate)
        {
            if (_activeRunCts is not null)
            {
                bool wsInvalid = _activeRunToken is { } token && _workspace is not null && !_workspace.CanApplyAsyncResult(token);
                string? curInputHash = _editor.ValidationSummary.FrozenSnapshot?.CanonicalInputHash;
                string? curMeshHash = _editor.ActiveBuiltMesh?.ContentHash;
                bool hashChanged = !string.Equals(curInputHash, _activeRunInputHash, StringComparison.Ordinal) ||
                                   !string.Equals(curMeshHash, _activeRunMeshHash, StringComparison.Ordinal);

                if (wsInvalid || hashChanged)
                {
                    invalidateInFlight = true;
                    ctsToCancel = _activeRunCts;
                }
            }
        }

        if (invalidateInFlight && ctsToCancel is not null)
        {
            try
            {
                ctsToCancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            _runState = K2RunLifecycleState.Cancelled;
            _lastExecutionStatus = ExecutionStatus.Cancelled;
            _progressFraction = 0.0;
            SetProgressMessage(EditorKeys.K2InvalidatedDuringRunNotice);
            return;
        }

        // If a previous autonomous result is now stale after edits, reflect Stale immediately.
        bool workspaceAutonomousStale = _workspace is not null &&
                                        _workspace.ActiveResult?.Provenance.SourceKind == ResultSourceKind.Autonomous &&
                                        _workspace.CurrentSnapshot.ResultStaleness != ResultStalenessState.Current;
        bool standaloneStale = _workspace is null &&
                               _runState == K2RunLifecycleState.Completed &&
                               _editor.ResultLifecycle.Freshness != EditorResultFreshness.Current;

        if (workspaceAutonomousStale || standaloneStale)
        {
            _runState = K2RunLifecycleState.Stale;
            _progressFraction = 0.0;
            if (string.IsNullOrWhiteSpace(reason))
                SetProgressMessage(EditorKeys.K2StatusStaleDefault);
            else
                SetProgressMessage(EditorKeys.K2StatusStaleReasonFormat, reason);
            SameRunPointItems.Clear();
        }
        else if (_workspace is not null &&
                 _workspace.HasCurrentUsableResult &&
                 _workspace.ActiveResult is { } reopenedActive &&
                 reopenedActive.Provenance.SourceKind == ResultSourceKind.Autonomous &&
                 reopenedActive.AnalysisResult is { } reopenedResult &&
                 !IsRunning &&
                 (_workspace.CurrentSnapshot.ProjectId != _activeResultProjectId ||
                  reopenedActive.ResultId != _activeRunResultId ||
                  reopenedActive.Provenance.ResultDigestSha256 != _activeRunDigestSha256 ||
                  _runState == K2RunLifecycleState.Stale))
        {
            _runState = K2RunLifecycleState.Completed;
            _lastExecutionStatus = reopenedResult.ExecutionStatus;
            _progressFraction = 1.0;
            if (reopenedActive.IsRestoredFromProject)
            {
                _activeResultElapsed = null;
            }
            ReplaceRunDiagnostics(reopenedResult.Diagnostics);
            _activeResultProjectId = _workspace.CurrentSnapshot.ProjectId;
            _activeRunResultId = reopenedActive.ResultId;
            _activeRunDigestSha256 = reopenedActive.Provenance.ResultDigestSha256;
            _activeRunBoundInputHash = reopenedActive.BoundInputHash;
            _activeRunBoundMeshHash = reopenedActive.BoundMeshHash;
            _activeRunBackendSummary = $"{reopenedResult.Manifest.SolverBackendName} {reopenedResult.Manifest.SolverBackendVersion}".Trim();
            SetProgressMessage();
        }
        else if (_workspace is not null &&
                 (_workspace.ActiveResult is null || _workspace.ActiveResult.Provenance.SourceKind != ResultSourceKind.Autonomous) &&
                 (_runState is K2RunLifecycleState.Completed or K2RunLifecycleState.Stale ||
                  (_workspace.CurrentSnapshot.ProjectId != _lastObservedProjectId && _runState is K2RunLifecycleState.Failed or K2RunLifecycleState.Cancelled)))
        {
            _runState = K2RunLifecycleState.Idle;
            _lastRunWasRejected = false;
            _progressFraction = 0.0;
            SetProgressMessage();
            _activeRunResultId = null;
            _activeRunDigestSha256 = null;
            _activeRunBoundInputHash = null;
            _activeRunBoundMeshHash = null;
            SameRunPointItems.Clear();
        }

        if (_workspace is not null)
        {
            _lastObservedProjectId = _workspace.CurrentSnapshot.ProjectId;
        }
    }

    private void RefreshAdmissionPreview()
    {
        if (_internalAnalysisService is null || _workspace is null || IsReadOnlyReference || !_editor.IsInputValid || _editor.ValidationSummary.FrozenSnapshot is not { } snap)
        {
            _liveAdmission = null;
            return;
        }

        _liveAdmission = EvaluateAdmission(_internalAnalysisService, snap.AnalysisInput);
    }

    private static AnalysisAdmissionDecision EvaluateAdmission(IInternalFsmAnalysisService service, AnalysisInput input)
    {
        try
        {
            if (input.AnalysisType == AnalysisType.SignatureCurve)
            {
                bool coveredPrecision = input.Precision == SolverPrecisionOptions.Default ||
                    input.Precision == new SolverPrecisionOptions(requestedModeCount: 3) &&
                    Animusphere.Cufsm.Analysis.K2VerificationDomain.MatchesEditorMesh(input.Mesh, input.Material.Id);
                if (!coveredPrecision ||
                    !Animusphere.Cufsm.Analysis.GeneralSectionDomain.SupportsDirection(input))
                {
                    const string reason = "V1 半波长分析使用归一化纯压或正 Mx 工况（八角管及 ST170 R40 纯弯、压弯另支持 ±Mx、±Mz）及默认认证设置。卷边 C 型已验证子域可请求 3 个模态。";
                    const string english = "V1 signature analysis requires normalized axial compression or positive Mx (also ±Mx or ±Mz for octagons and for ST170 R40 bending with optional compression) and default certification settings. The verified lipped C domain also supports three requested modes.";
                    return new(false, AnalysisInvocationOrigin.EditorPanelCommand, NotSupportedCode, $"{reason} {english}",
                        [Diagnostic.Create(NotSupportedCode, DiagnosticSeverity.Error, AnalysisStage.InputValidation,
                            $"{reason} {english}", input.CaseId)]);
                }
            }
            return service.EvaluateAdmission(input);
        }
        catch (Exception ex)
        {
            return new AnalysisAdmissionDecision(
                IsAllowed: false,
                Origin: AnalysisInvocationOrigin.EditorPanelCommand,
                Code: BlockedCode,
                Reason: ex.Message,
                Diagnostics: [Diagnostic.Create(BlockedCode, DiagnosticSeverity.Error, AnalysisStage.InputValidation, ex.Message)]);
        }
    }

    private void SyncSameRunSummaryFromWorkspace()
    {
        SameRunPointItems.Clear();
        _currentPointStatusSummary = string.Empty;
        _currentPointLongWaveSummary = string.Empty;
        _longWavelengthEndpointAlertText = string.Empty;

        if (_workspace is null ||
            !_workspace.HasCurrentUsableResult ||
            _workspace.ActiveResult is not { } active ||
            active.Provenance.SourceKind != ResultSourceKind.Autonomous ||
            active.AnalysisResult is not { } ar)
        {
            return;
        }

        ModeSelectionKey? selected = _workspace.ActiveSelection;
        K2ResultLoadContext loadContext = K2StressSummaryHelper.AnalyzeResultLoadContext(ar);
        double? refStressMpa = loadContext.UniformVariableReferenceStressMpa;
        LongWavelengthSignatureTrace? longWave = ar.SignatureScan?.LongWavelength;

        if (longWave is not null && ar.Points.Count > 0)
        {
            var endpointAlerts = new List<string>(2);
            AppendEndpointAlertIfUndetermined(ar.Points, 0, isUpper: false, endpointAlerts);
            if (ar.Points.Count > 1)
            {
                AppendEndpointAlertIfUndetermined(ar.Points, ar.Points.Count - 1, isUpper: true, endpointAlerts);
            }

            _longWavelengthEndpointAlertText = string.Join("\n", endpointAlerts);
        }

        for (int i = 0; i < ar.Points.Count; i++)
        {
            LengthAnalysisPointResult pt = ar.Points[i];
            bool pointCertified = K2StressSummaryHelper.IsPointCertified(pt);
            BucklingMode? governing = pointCertified
                ? pt.Modes
                    .Where(m => K2StressSummaryHelper.IsModeSelectable(pt, m))
                    .OrderBy(m => m.ModeIndex == 1 ? 0 : 1)
                    .ThenBy(m => m.LoadFactorLambda)
                    .FirstOrDefault()
                : null;

            bool isSelectable = pointCertified && governing is not null;
            bool isSelected = isSelectable &&
                              selected is not null &&
                              selected.OriginalLengthIndex == i &&
                              selected.OriginalModeNumber == governing!.ModeIndex &&
                              string.Equals(selected.ResultDigestSha256, active.Provenance.ResultDigestSha256, StringComparison.Ordinal);

            double? criticalStressMpa = governing is not null && refStressMpa is { } sigmaRef && !loadContext.HasBendingMoment && !loadContext.IsFixedAxialPath
                ? governing.LoadFactorLambda * sigmaRef
                : null;

            string statusLabel = _labels.FormatBucklingPointStatus(pt.BucklingStatus);
            string? criticalLoadsDisplay = governing is not null
                ? K2StressSummaryHelper.FormatSignedCriticalLoadsCompact(governing, loadContext)
                : null;
            string? pointDiagSummary = pt.Diagnostics.Count > 0
                ? string.Join("; ", pt.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"))
                : (!isSelectable ? statusLabel : null);
            string? longWaveTag = longWave is not null
                ? BuildPointLongWavelengthTag(ar, longWave, i, governing?.ModeIndex)
                : null;

            SameRunPointItems.Add(new K2PointSummaryItem(
                OriginalLengthIndex: i,
                DisplayLengthOrdinal: i + 1,
                LengthMm: pt.LengthMm,
                LengthKind: pt.LengthKind,
                GoverningModeNumber: governing?.ModeIndex ?? 0,
                GoverningLoadFactor: governing?.LoadFactorLambda,
                GoverningCriticalAxialForceN: governing?.CriticalAxialForceN,
                GoverningCriticalStressMpa: criticalStressMpa,
                GoverningResidual: governing?.NormalizedResidual,
                GoverningClusterId: governing is { ClusterId: > 0 } g ? g.ClusterId.ToString(CultureInfo.InvariantCulture) : null,
                ValidPositiveRootCount: pt.ValidPositiveRootCount,
                RequestedModeCount: pt.RequestedModeCount,
                MissingRootCount: pt.MissingRootCount,
                IsSelectable: isSelectable,
                IsSelected: isSelected,
                BucklingStatus: pt.BucklingStatus,
                PointStatusLabel: statusLabel,
                CriticalLoadsDisplay: criticalLoadsDisplay,
                PointDiagnosticSummary: pointDiagSummary,
                LongWavelengthTag: longWaveTag));
        }

        if (selected is not null &&
            string.Equals(selected.ResultDigestSha256, active.Provenance.ResultDigestSha256, StringComparison.Ordinal) &&
            selected.OriginalLengthIndex >= 0 &&
            selected.OriginalLengthIndex < ar.Points.Count)
        {
            LengthAnalysisPointResult selPt = ar.Points[selected.OriginalLengthIndex];
            string lengthSym = selPt.LengthKind == LengthParameterKind.HalfWavelength ? "a" : "L";
            _currentPointStatusSummary = _labels.Format(
                EditorKeys.K2R32CurrentPointStatusFormat,
                selected.OriginalLengthIndex + 1,
                selected.OriginalLengthIndex,
                lengthSym,
                selPt.LengthMm.ToString("G6", CultureInfo.InvariantCulture),
                selected.OriginalModeNumber,
                _labels.FormatBucklingPointStatus(selPt.BucklingStatus));

            if (longWave is not null)
            {
                _currentPointLongWaveSummary = BuildSelectedPointLongWavelengthSummary(
                    ar,
                    longWave,
                    selected.OriginalLengthIndex,
                    selected.OriginalModeNumber);
            }
        }
    }

    private void AppendEndpointAlertIfUndetermined(
        IReadOnlyList<LengthAnalysisPointResult> points,
        int endpointIndex,
        bool isUpper,
        List<string> alerts)
    {
        LengthAnalysisPointResult pt = points[endpointIndex];
        bool certified = K2StressSummaryHelper.IsPointCertified(pt) &&
                         pt.Modes.Any(m => K2StressSummaryHelper.IsModeSelectable(pt, m));
        if (certified)
        {
            return;
        }

        string endpointName = _labels.Text(isUpper ? EditorKeys.K2R32LongWaveUpperEndpointName : EditorKeys.K2R32LongWaveLowerEndpointName);
        alerts.Add(_labels.Format(
            EditorKeys.K2R32LongWaveEndpointAlertFormat,
            endpointName,
            endpointIndex,
            pt.LengthMm.ToString("G6", CultureInfo.InvariantCulture),
            _labels.FormatBucklingPointStatus(pt.BucklingStatus)));
    }

    private string? BuildPointLongWavelengthTag(
        AnalysisResult ar,
        LongWavelengthSignatureTrace trace,
        int lengthIndex,
        int? governingModeNumber)
    {
        var tags = new List<string>(2);
        foreach (SignatureSampledMinimum m in trace.Minima)
        {
            if (m.Mode.OriginalLengthIndex != lengthIndex)
            {
                continue;
            }

            if (m.Location == SignatureMinimumLocation.LowerScanBoundary && lengthIndex == 0 && m.Bracket is null)
            {
                tags.Add(_labels.Text(EditorKeys.K2R32LongWaveBoundaryLowerTag));
            }
            else if (m.Location == SignatureMinimumLocation.UpperScanBoundary && lengthIndex == ar.Points.Count - 1 && m.Bracket is null)
            {
                tags.Add(_labels.Text(EditorKeys.K2R32LongWaveBoundaryUpperTag));
            }
            else if (m.Location == SignatureMinimumLocation.Interior &&
                     m.Bracket is { } b &&
                     b.LowerLengthIndex >= 0 &&
                     b.LowerLengthIndex < lengthIndex &&
                     lengthIndex < b.UpperLengthIndex &&
                     b.UpperLengthIndex < ar.Points.Count)
            {
                tags.Add(_labels.Format(
                    EditorKeys.K2R32LongWaveInteriorTagFormat,
                    ar.Points[b.LowerLengthIndex].LengthMm.ToString("G6", CultureInfo.InvariantCulture),
                    ar.Points[b.UpperLengthIndex].LengthMm.ToString("G6", CultureInfo.InvariantCulture),
                    _labels.FormatRegionState(b.State)));
            }
        }

        foreach (SignatureBranchTrack track in trace.Branches)
        {
            SignatureBranchObservation? obs = track.Observations.FirstOrDefault(o =>
                o.OriginalLengthIndex == lengthIndex &&
                (governingModeNumber is null || o.OriginalModeNumbers.Contains(governingModeNumber.Value)));
            if (obs is not null)
            {
                string modes = string.Join("/", obs.OriginalModeNumbers.Select(n => $"M{n}"));
                tags.Add($"{track.TrackId} [{modes}] · {_labels.FormatLongWaveBehavior(track.Behavior)} · {_labels.FormatLongWaveContinuity(obs.Continuity)}");
            }
        }

        return tags.Count > 0 ? string.Join(" | ", tags) : null;
    }

    private string BuildSelectedPointLongWavelengthSummary(
        AnalysisResult ar,
        LongWavelengthSignatureTrace trace,
        int originalLengthIndex,
        int originalModeNumber)
    {
        var lines = new List<string>(3);

        foreach (SignatureSampledMinimum m in trace.Minima)
        {
            if (m.Mode.OriginalLengthIndex != originalLengthIndex || m.Mode.OriginalModeNumber != originalModeNumber)
            {
                continue;
            }

            if (m.Location == SignatureMinimumLocation.LowerScanBoundary && originalLengthIndex == 0 && m.Bracket is null)
            {
                lines.Add(_labels.Text(EditorKeys.K2R32LongWaveBoundaryLowerTag));
            }
            else if (m.Location == SignatureMinimumLocation.UpperScanBoundary && originalLengthIndex == ar.Points.Count - 1 && m.Bracket is null)
            {
                lines.Add(_labels.Text(EditorKeys.K2R32LongWaveBoundaryUpperTag));
            }
            else if (m.Location == SignatureMinimumLocation.Interior &&
                     m.Bracket is { } b &&
                     b.LowerLengthIndex >= 0 &&
                     b.LowerLengthIndex < originalLengthIndex &&
                     originalLengthIndex < b.UpperLengthIndex &&
                     b.UpperLengthIndex < ar.Points.Count)
            {
                lines.Add(_labels.Format(
                    EditorKeys.K2R32LongWaveInteriorTagFormat,
                    ar.Points[b.LowerLengthIndex].LengthMm.ToString("G6", CultureInfo.InvariantCulture),
                    ar.Points[b.UpperLengthIndex].LengthMm.ToString("G6", CultureInfo.InvariantCulture),
                    _labels.FormatRegionState(b.State)));
            }
        }

        bool anyBranch = false;
        foreach (SignatureBranchTrack track in trace.Branches)
        {
            foreach (SignatureBranchObservation obs in track.Observations)
            {
                if (obs.OriginalLengthIndex == originalLengthIndex && obs.OriginalModeNumbers.Contains(originalModeNumber))
                {
                    anyBranch = true;
                    string evRef = string.IsNullOrWhiteSpace(track.EvidenceReference) ? "—" : track.EvidenceReference.Trim();
                    lines.Add(_labels.Format(
                        EditorKeys.K2R32LongWaveBranchTagFormat,
                        track.TrackId,
                        _labels.FormatLongWaveBehavior(track.Behavior),
                        _labels.FormatLongWaveContinuity(obs.Continuity),
                        evRef));
                }
            }
        }

        if (!anyBranch)
        {
            lines.Add(_labels.Text(EditorKeys.K2R32LongWaveBranchUnassigned));
        }

        return string.Join("\n", lines);
    }

    private void SetProgressMessage(string? resourceKey = null, string detail = "")
    {
        _progressResourceKey = resourceKey;
        _progressDetail = detail;
    }

    private void SetFailedState(IReadOnlyList<Diagnostic> diagnostics, string detail)
    {
        _runState = K2RunLifecycleState.Failed;
        _lastExecutionStatus = ExecutionStatus.Failed;
        _progressFraction = 0.0;
        SetProgressMessage(detail: detail);
        ReplaceRunDiagnostics(diagnostics);
        RaiseAllProperties();
    }

    private void ReplaceRunDiagnostics(IReadOnlyList<Diagnostic> diagnostics)
    {
        RunDiagnostics.Clear();
        foreach (Diagnostic d in diagnostics)
        {
            RunDiagnostics.Add(new EditorDiagnosticDisplayItem(d.Severity, d.Code, d.Stage, d.Reason, d.EntityId));
        }

        OnPropertyChanged(nameof(HasRunDiagnostics));
    }

    private void RaiseAllProperties()
    {
        OnPropertyChanged(nameof(IsServiceRegistered));
        OnPropertyChanged(nameof(IsReadOnlyReference));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(CanRunInternalAnalysis));
        OnPropertyChanged(nameof(CanCancelInternalAnalysis));
        OnPropertyChanged(nameof(RunState));
        OnPropertyChanged(nameof(LastExecutionStatus));
        OnPropertyChanged(nameof(CurrentStage));
        OnPropertyChanged(nameof(ProgressFraction));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ShowProgressBar));
        OnPropertyChanged(nameof(DiscardedLateResultCount));
        OnPropertyChanged(nameof(WorkspaceDiscardedStaleCount));
        OnPropertyChanged(nameof(ActiveRunResultId));
        OnPropertyChanged(nameof(ActiveRunDigestSha256));
        OnPropertyChanged(nameof(ActiveRunBoundInputHash));
        OnPropertyChanged(nameof(ActiveRunBoundMeshHash));
        OnPropertyChanged(nameof(HasCurrentAutonomousResult));
        OnPropertyChanged(nameof(IsResultStale));
        OnPropertyChanged(nameof(HasRunDiagnostics));
        OnPropertyChanged(nameof(HasSameRunPoints));
        OnPropertyChanged(nameof(HasUnappliedLogSweepSettings));
        OnPropertyChanged(nameof(UnappliedLogSweepNotice));
        OnPropertyChanged(nameof(ActiveHalfWavelengthSummary));
        OnPropertyChanged(nameof(SignedScanLimitNotice));
        OnPropertyChanged(nameof(ScanRangeBoundaryNotice));
        OnPropertyChanged(nameof(HasScanRangeBoundaryAlert));
        OnPropertyChanged(nameof(HasScanRangeBoundaryNotice));
        OnPropertyChanged(nameof(CurrentPointStatusSummary));
        OnPropertyChanged(nameof(CurrentPointLongWaveSummary));
        OnPropertyChanged(nameof(HasCurrentPointLongWaveSummary));
        OnPropertyChanged(nameof(LongWavelengthEndpointAlertText));
        OnPropertyChanged(nameof(HasLongWavelengthEndpointAlert));
        OnPropertyChanged(nameof(IsLippedChannelPresetActive));
        OnPropertyChanged(nameof(NeedsUnitStressSync));
        OnPropertyChanged(nameof(UnitStressSyncNotice));
        OnPropertyChanged(nameof(R2LiveSectionParametersSummary));
        OnPropertyChanged(nameof(LiveAdmission));
        OnPropertyChanged(nameof(IsAdmissionAllowed));
        OnPropertyChanged(nameof(AdmissionCode));
        OnPropertyChanged(nameof(RunStateBadgeText));
        OnPropertyChanged(nameof(RunStateBadgeBackground));
        OnPropertyChanged(nameof(RunStateBadgeBorder));
        OnPropertyChanged(nameof(RunStateBadgeForeground));
        OnPropertyChanged(nameof(AdmissionSummaryText));
        OnPropertyChanged(nameof(CompactAdmissionSummaryText));
        OnPropertyChanged(nameof(ProgressSummaryText));
        OnPropertyChanged(nameof(RunIdentitySummaryText));

        RunInternalAnalysisCommand.RaiseCanExecuteChanged();
        CancelInternalAnalysisCommand.RaiseCanExecuteChanged();
        ApplyK2R1Baseline100Command.RaiseCanExecuteChanged();
        ApplyK2R1Baseline125Command.RaiseCanExecuteChanged();
        SyncUnitStressAxialLoadCommand.RaiseCanExecuteChanged();
        ApplyLogSweepCommand.RaiseCanExecuteChanged();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CancelPreviousRunCtsLocked()
    {
        if (_activeRunCts is not null)
        {
            try
            {
                _activeRunCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private static IReadOnlyList<Diagnostic> ValidatePublicationPreconditions(
        AnalysisInput submittedInput,
        AnalysisExecutionResponse response,
        string expectedInputHash,
        string expectedMeshHash)
    {
        var errors = new List<Diagnostic>();
        AnalysisResult result = response.Result!;

        if (response.SourceKind != ResultSourceKind.Autonomous)
        {
            errors.Add(Diagnostic.Create(
                InvalidSourceKindCode,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                $"K2 internal verification requires ResultSourceKind.Autonomous; received '{response.SourceKind}'.",
                caseId: result.CaseId));
        }

        if (result.ExecutionStatus != ExecutionStatus.Completed)
        {
            errors.Add(Diagnostic.Create(
                ExecutionFailedCode,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                $"AnalysisResult execution status is '{result.ExecutionStatus}', not Completed.",
                caseId: result.CaseId));
        }

        if (!InternalFsmPublication.HasPublishableOutcomes(response))
        {
            errors.Add(Diagnostic.Create(
                CertificationRejectedCode,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                "The solver did not provide publishable certification or consistent point outcomes.",
                caseId: result.CaseId));
        }

        if (!string.Equals(result.Manifest.InputHash, expectedInputHash, StringComparison.Ordinal))
        {
            errors.Add(Diagnostic.Create(
                HashMismatchCode,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"Result manifest InputHash ({ShortHash(result.Manifest.InputHash)}) does not match frozen input hash ({ShortHash(expectedInputHash)}).",
                caseId: result.CaseId));
        }

        if (!string.Equals(result.Manifest.MeshHash, expectedMeshHash, StringComparison.Ordinal))
        {
            errors.Add(Diagnostic.Create(
                HashMismatchCode,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Result manifest MeshHash ({ShortHash(result.Manifest.MeshHash)}) does not match frozen mesh hash ({ShortHash(expectedMeshHash)}).",
                caseId: result.CaseId));
        }

        if (result.Points.Count == 0)
        {
            errors.Add(Diagnostic.Create(
                ExecutionFailedCode,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                "AnalysisResult contains zero length points.",
                caseId: result.CaseId));
        }
        else
        {
            LengthParameterKind firstKind = result.Points[0].LengthKind;
            if (result.Points.Any(p => p.LengthKind != firstKind))
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.LengthSeparationViolation,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    "AnalysisResult mixes HalfWavelength and PhysicalMemberLength points.",
                    caseId: result.CaseId));
            }

            if (submittedInput.SignatureSweep is { HalfWavelengthsMm: { Count: > 0 } submittedLengths })
            {
                if (result.SignatureScan is not null)
                {
                    if (!SignatureScanPlanner.Matches(result, submittedLengths))
                    {
                        errors.Add(Diagnostic.Create(HashMismatchCode, DiagnosticSeverity.Error, AnalysisStage.InputValidation,
                            "Scan history does not match the submitted sequence and published point identities.", caseId: result.CaseId));
                    }
                }
                else if (result.Points.Count != submittedLengths.Count)
                {
                    errors.Add(Diagnostic.Create(
                        HashMismatchCode,
                        DiagnosticSeverity.Error,
                        AnalysisStage.InputValidation,
                        $"AnalysisResult length point count ({result.Points.Count}) does not match submitted signature sweep count ({submittedLengths.Count}).",
                        caseId: result.CaseId));
                }
                else
                {
                    for (int i = 0; i < submittedLengths.Count; i++)
                    {
                        LengthAnalysisPointResult pt = result.Points[i];
                        double expectedA = submittedLengths[i];
                        double tol = 1e-9 * Math.Max(1.0, Math.Abs(expectedA));
                        if (pt.LengthKind != LengthParameterKind.HalfWavelength ||
                            Math.Abs(pt.LengthMm - expectedA) > tol)
                        {
                            errors.Add(Diagnostic.Create(
                                HashMismatchCode,
                                DiagnosticSeverity.Error,
                                AnalysisStage.InputValidation,
                                $"AnalysisResult point #{i} ({pt.LengthKind} {pt.LengthMm:G12} mm) does not match submitted half-wavelength {expectedA:G12} mm.",
                                caseId: result.CaseId));
                            break;
                        }
                    }
                }
            }
            else if (submittedInput.MemberAnalysis is { } member &&
                     (result.SignatureScan is not null || result.Points.Count != 1 ||
                      firstKind != LengthParameterKind.PhysicalMemberLength ||
                      result.Points[0].EndCondition != member.EndCondition ||
                      !double.IsFinite(result.Points[0].LengthMm) ||
                      Math.Abs(result.Points[0].LengthMm - member.MemberLengthMm) > 1e-9 * Math.Max(1.0, member.MemberLengthMm) ||
                      !result.Points[0].LongitudinalTerms.SequenceEqual(member.LongitudinalTerms)))
            {
                errors.Add(Diagnostic.Create(HashMismatchCode, DiagnosticSeverity.Error, AnalysisStage.InputValidation,
                    "Result does not match the submitted physical member length and longitudinal term set.", caseId: result.CaseId));
            }
        }

        return errors;
    }

    private static bool TryFindGoverningModeKey(WorkspaceResultDescriptor attached, out ModeSelectionKey? key)
    {
        key = null;
        if (attached.AnalysisResult is not { } ar || ar.Points.Count == 0)
        {
            return false;
        }

        int bestLengthIndex = -1;
        BucklingMode? bestMode = null;

        for (int i = 0; i < ar.Points.Count; i++)
        {
            LengthAnalysisPointResult pt = ar.Points[i];
            if (!K2StressSummaryHelper.IsPointCertified(pt))
            {
                continue;
            }

            BucklingMode? candidate = pt.Modes
                .Where(m => K2StressSummaryHelper.IsModeSelectable(pt, m))
                .OrderBy(m => m.ModeIndex == 1 ? 0 : 1)
                .ThenBy(m => m.LoadFactorLambda)
                .FirstOrDefault();

            if (candidate is null)
            {
                continue;
            }

            if (bestMode is null || candidate.LoadFactorLambda < bestMode.LoadFactorLambda)
            {
                bestMode = candidate;
                bestLengthIndex = i;
            }
        }

        if (bestMode is null || bestLengthIndex < 0)
        {
            return false;
        }

        LengthAnalysisPointResult governingPoint = ar.Points[bestLengthIndex];
        string? clusterId = bestMode.ClusterId > 0
            ? bestMode.ClusterId.ToString(CultureInfo.InvariantCulture)
            : null;

        key = new ModeSelectionKey(
            sourceKind: attached.Provenance.SourceKind,
            datasetId: attached.Provenance.DatasetId,
            modelId: attached.Provenance.ModelId,
            resultDigestSha256: attached.Provenance.ResultDigestSha256,
            lengthKind: governingPoint.LengthKind,
            originalLengthIndex: bestLengthIndex,
            originalModeNumber: bestMode.ModeIndex,
            clusterOrBasisId: clusterId,
            projectVersion: attached.BoundProjectVersion);
        return true;
    }

    private static double ComputeMidlineAreaMm2(SectionMesh mesh)
    {
        double area = 0.0;
        foreach (SectionStrip strip in mesh.Strips)
        {
            if (mesh.ExternalNodeIdToIndex.TryGetValue(strip.StartNodeId, out int u) &&
                mesh.ExternalNodeIdToIndex.TryGetValue(strip.EndNodeId, out int v))
            {
                SectionNode a = mesh.Nodes[u];
                SectionNode b = mesh.Nodes[v];
                area += double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm) * strip.ThicknessMm;
            }
        }

        return area;
    }

    private static string ShortHash(string hash) =>
        string.IsNullOrEmpty(hash) ? "—" : (hash.Length <= 12 ? hash : hash[..12]);

    private static void DispatchToUi(Action action)
    {
        if (Application.Current is not null && !Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(action);
        }
        else
        {
            action();
        }
    }

    private static Task DispatchToUiAsync(Action action)
    {
        if (Application.Current is not null && !Dispatcher.UIThread.CheckAccess())
        {
            return Dispatcher.UIThread.InvokeAsync(action).GetTask();
        }

        action();
        return Task.CompletedTask;
    }

    private static Task<T> DispatchToUiAsync<T>(Func<T> func)
    {
        if (Application.Current is not null && !Dispatcher.UIThread.CheckAccess())
        {
            return Dispatcher.UIThread.InvokeAsync(func).GetTask();
        }

        return Task.FromResult(func());
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _labels.PropertyChanged -= OnLabelsChanged;
        _editor.PropertyChanged -= OnEditorPropertyChanged;
        _editor.AnalysisMode.PropertyChanged -= OnAnalysisModePropertyChanged;
        if (_workspace is not null)
        {
            _workspace.WorkspaceChanged -= OnWorkspaceChanged;
            _workspace.SelectionChanged -= OnSelectionChanged;
        }

        lock (_runGate)
        {
            CancelPreviousRunCtsLocked();
        }
    }

    private sealed class DirectProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
