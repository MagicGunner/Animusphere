using Animusphere.Desktop.Workspace;
using System.Collections.ObjectModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Read-only display item for diagnostics rendered in the desktop editor panel.
/// </summary>
public sealed record EditorDiagnosticDisplayItem(
    DiagnosticSeverity Severity,
    string Code,
    AnalysisStage Stage,
    string Reason,
    string? EntityId)
{
    public string Badge => Severity switch
    {
        DiagnosticSeverity.Error => "ERROR",
        DiagnosticSeverity.Warning => "WARN",
        _ => "INFO"
    };

    public bool IsError => Severity == DiagnosticSeverity.Error;

    public bool IsWarning => Severity == DiagnosticSeverity.Warning;

    public string SummaryLine => string.IsNullOrWhiteSpace(EntityId)
        ? $"[{Badge}] {Code}: {Reason}"
        : $"[{Badge}] {Code} ({EntityId}): {Reason}";
}

/// <summary>
/// Root ViewModel for Animusphere desktop section modeling and input editing (Task H + K1-UI).
/// Coordinates open/closed preset sections, custom section drawing &amp; editing, material,
/// mutually exclusive loading, boundary conditions, real-time mesh &amp; property preview,
/// and core geometry/topology diagnostics while keeping K2 FSM solver and A-01 entrypoints locked.
/// </summary>
public sealed class DesktopEditorViewModel : ObservableEditorObject, ICustomPlateDraftEditor
{
    private static readonly IReadOnlyList<CaseOriginKind> SupportedCaseOrigins = Array.AsReadOnly([
        CaseOriginKind.Standardized,
        CaseOriginKind.Derived,
        CaseOriginKind.Official,
        CaseOriginKind.RealProject
    ]);

    private readonly EditorResultStateTracker _resultTracker;
    private readonly EditorLabels _labels;
    private readonly IK1SectionModelingPort _modelingPort;

    private string _caseId = "ST170-T40-L6000-SS-MX1";
    private CaseOriginKind _caseOrigin = CaseOriginKind.Standardized;
    private string _inputSource = "DesktopEditor";

    private SectionEditorMode _activeSectionMode = SectionEditorMode.ClosedPreset;
    private SectionCanvasTool _activeCanvasTool = SectionCanvasTool.Select;
    private bool _showNodeIds = true;
    private bool _showStripIds = true;
    private bool _showThickness = true;
    private bool _showGrid = true;
    private bool _showCentroidAndDims = true;
    private bool _showRestraints = true;
    private bool _showStressPreview;
    private int _fitRequestToken;
    private int _zoomInRequestToken;
    private int _zoomOutRequestToken;
    private int? _selectedNodeId;
    private int? _selectedStripId;
    private string _canvasCursorText = "x = — mm, z = — mm | Zoom 100%";
    private string _cursorCoordsText = "x = —, z = — mm";
    private string _canvasZoomText = "100%";

    private EditorValidationSummary _validationSummary;
    private EditorResultLifecycleSnapshot _resultLifecycle;
    private FrozenEditorInputSnapshot? _lastFrozenSnapshot;
    private SectionPreviewData? _sectionPreviewData;
    private SectionPreviewData? _livePreviewData;
    private bool _isForwardingCustomChange;
    private bool _isSwitchingSectionMode;
    private K2InternalAnalysisViewModel _internalAnalysis;
    private bool _ownsInternalAnalysis;

    internal static readonly int MeshOrderLimit = new G3BudgetV1().MaxOrder;
    private readonly Stack<SectionDefinition> _meshUndo = new();
    private readonly Stack<SectionDefinition> _meshRedo = new();
    private bool _isMeshEditing;
    private bool _applyingMeshEdit;
    private string? _meshRegionId;
    private int? _meshPlateId;
    private string? _meshEditFeedback;

    private sealed record SectionPreviewData(
        bool HasProperties,
        double AreaMm2,
        double CentroidXMm,
        double CentroidZMm,
        double IxxMm4,
        double IzzMm4,
        bool HasStress,
        double MinStressMpa,
        double MaxStressMpa,
        bool HasFixedStress = false,
        double FixedMinStressMpa = 0,
        double FixedMaxStressMpa = 0);

    public DesktopEditorViewModel(
        MaterialEditorViewModel materialEditor,
        PresetSectionEditorViewModel sectionEditor,
        LoadingEditorViewModel loadingEditor,
        AnalysisModeEditorViewModel analysisModeEditor,
        EditorResultStateTracker resultTracker,
        EditorLabels? labels = null,
        CustomSectionEditorViewModel? customSectionEditor = null,
        IK1SectionModelingPort? modelingPort = null)
    {
        ArgumentNullException.ThrowIfNull(materialEditor);
        ArgumentNullException.ThrowIfNull(sectionEditor);
        ArgumentNullException.ThrowIfNull(loadingEditor);
        ArgumentNullException.ThrowIfNull(analysisModeEditor);
        ArgumentNullException.ThrowIfNull(resultTracker);

        _modelingPort = modelingPort ?? new CoreBackedK1SectionModelingPort();
        _labels = labels ?? new EditorLabels();
        _labels.PropertyChanged += OnLabelsChanged;

        Material = materialEditor;
        Section = sectionEditor;
        CustomSection = customSectionEditor ?? new CustomSectionEditorViewModel(_modelingPort, _labels);
        Loading = loadingEditor;
        AnalysisMode = analysisModeEditor;
        _resultTracker = resultTracker;

        _activeSectionMode = Section.IsClosedPreset
            ? SectionEditorMode.ClosedPreset
            : SectionEditorMode.OpenPreset;

        FreezeInputCommand = new EditorRelayCommand(FreezeCurrentInput, () => ValidationSummary.IsValid);
        RunSingleAnalysisCommand = new EditorRelayCommand(ExecuteLockedSolverStub, () => IsSolverExecutionUnlocked);
        RunBatchAnalysisCommand = new EditorRelayCommand(ExecuteLockedSolverStub, () => IsSolverExecutionUnlocked);
        ClearAttachedResultCommand = new EditorRelayCommand(ClearAttachedResult, () => ResultLifecycle.Freshness != EditorResultFreshness.None);

        SwitchToOpenPresetCommand = new EditorRelayCommand(() => SetSectionMode(SectionEditorMode.OpenPreset));
        SwitchToClosedPresetCommand = new EditorRelayCommand(() => SetSectionMode(SectionEditorMode.ClosedPreset));
        SwitchToCustomSectionCommand = new EditorRelayCommand(() => SetSectionMode(SectionEditorMode.CustomSection));
        CopyPresetToCustomCommand = new EditorRelayCommand(CopyCurrentPresetToCustom, () => Section.BuiltMesh is not null);

        SelectToolSelectCommand = new EditorRelayCommand(() => ActiveCanvasTool = SectionCanvasTool.Select);
        SelectToolAddNodeCommand = new EditorRelayCommand(() => ActiveCanvasTool = SectionCanvasTool.AddNode, () => IsCustomSectionMode);
        SelectToolAddStripCommand = new EditorRelayCommand(() => ActiveCanvasTool = SectionCanvasTool.AddStrip, () => IsCustomSectionMode);
        SelectToolDeleteCommand = new EditorRelayCommand(() => ActiveCanvasTool = SectionCanvasTool.Delete, () => IsCustomSectionMode);
        FitCanvasCommand = new EditorRelayCommand(RequestCanvasFit);
        ZoomInCanvasCommand = new EditorRelayCommand(() => { _zoomInRequestToken++; OnPropertyChanged(nameof(ZoomInRequestToken)); });
        ZoomOutCanvasCommand = new EditorRelayCommand(() => { _zoomOutRequestToken++; OnPropertyChanged(nameof(ZoomOutRequestToken)); });
        UndoMeshEditCommand = new EditorRelayCommand(() => ReplayMeshEdit(_meshUndo, _meshRedo),
            () => IsMeshEditing && _meshUndo.Count > 0 && CanEditMesh);
        RedoMeshEditCommand = new EditorRelayCommand(() => ReplayMeshEdit(_meshRedo, _meshUndo),
            () => IsMeshEditing && _meshRedo.Count > 0 && CanEditMesh);
        RestoreMeshDefaultsCommand = new EditorRelayCommand(RestoreMeshDefaults, () => IsMeshEditing && CanEditMesh);

        Material.InputChanged += OnMaterialChanged;
        Section.InputChanged += OnSectionChanged;
        CustomSection.InputChanged += OnCustomSectionChanged;
        Loading.InputChanged += OnLoadingChanged;
        AnalysisMode.InputChanged += OnAnalysisModeChanged;

        // Initial cross-section sync
        Section.UpdateMaterialId(Material.MaterialId);
        CustomSection.UpdateMaterialId(Material.MaterialId);
        Loading.SyncWithMesh(ActiveBuiltMesh);

        _validationSummary = new EditorValidationSummary(false, null, []);
        _resultLifecycle = _resultTracker.GetSnapshot();
        _internalAnalysis = new K2InternalAnalysisViewModel(this, workspace: null, internalAnalysisService: null, labels: _labels, attachToEditor: false);
        _ownsInternalAnalysis = true;
        EvaluateAll(changeReason: null);
    }

    public MaterialEditorViewModel Material { get; }

    public PresetSectionEditorViewModel Section { get; }

    public CustomSectionEditorViewModel CustomSection { get; }

    public LoadingEditorViewModel Loading { get; }

    public AnalysisModeEditorViewModel AnalysisMode { get; }

    public EditorLabels Labels => _labels;

    public K2InternalAnalysisViewModel InternalAnalysis => _internalAnalysis;

    public void AttachInternalAnalysisCoordinator(K2InternalAnalysisViewModel coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        if (ReferenceEquals(_internalAnalysis, coordinator))
        {
            return;
        }

        if (_ownsInternalAnalysis)
        {
            _internalAnalysis.Dispose();
        }

        _internalAnalysis = coordinator;
        _ownsInternalAnalysis = false;
        OnPropertyChanged(nameof(InternalAnalysis));
    }

    public IReadOnlyList<CaseOriginKind> AvailableCaseOrigins => SupportedCaseOrigins;

    public ObservableCollection<EditorDiagnosticDisplayItem> DiagnosticItems { get; } = [];

    public ObservableCollection<string> InvalidationReasonItems { get; } = [];

    public ObservableCollection<SectionNodeDisplayItem> ActiveNodeItems { get; } = [];

    public ObservableCollection<SectionStripDisplayItem> ActiveStripItems { get; } = [];

    public EditorRelayCommand FreezeInputCommand { get; }

    /// <summary>Locked in Task H &amp; K1; CanExecute is permanently false until verified K2/N acceptance.</summary>
    public EditorRelayCommand RunSingleAnalysisCommand { get; }

    /// <summary>Locked in Task H &amp; K1; CanExecute is permanently false until verified K2/N/M acceptance.</summary>
    public EditorRelayCommand RunBatchAnalysisCommand { get; }

    public EditorRelayCommand ClearAttachedResultCommand { get; }

    public EditorRelayCommand SwitchToOpenPresetCommand { get; }
    public EditorRelayCommand SwitchToClosedPresetCommand { get; }
    public EditorRelayCommand SwitchToCustomSectionCommand { get; }
    public EditorRelayCommand CopyPresetToCustomCommand { get; }

    public EditorRelayCommand SelectToolSelectCommand { get; }
    public EditorRelayCommand SelectToolAddNodeCommand { get; }
    public EditorRelayCommand SelectToolAddStripCommand { get; }
    public EditorRelayCommand SelectToolDeleteCommand { get; }
    public EditorRelayCommand FitCanvasCommand { get; }
    public EditorRelayCommand ZoomInCanvasCommand { get; }
    public EditorRelayCommand ZoomOutCanvasCommand { get; }

    public int ZoomInRequestToken => _zoomInRequestToken;
    public int ZoomOutRequestToken => _zoomOutRequestToken;
    public string CursorCoordsText { get => _cursorCoordsText; private set => SetProperty(ref _cursorCoordsText, value); }
    public string CanvasZoomText { get => _canvasZoomText; private set => SetProperty(ref _canvasZoomText, value); }

    public int ActiveNodeCount => ActiveBuiltMesh?.Nodes.Count ?? (IsCustomSectionMode ? CustomSection.Nodes.Count : 0);
    public int ActiveStripCount => ActiveBuiltMesh?.Strips.Count ?? (IsCustomSectionMode ? CustomSection.Strips.Count : 0);
    public int ActiveMatrixOrder => ActiveBuiltMesh is { } mesh && AnalysisMode.ActiveTermCount > 0
        ? SectionMeshBuilder.CountDegreesOfFreedom(mesh, MeshBudgetTerms).TotalDofCount
        : ActiveNodeCount * 4;
    public bool IsMatrixOrderExceeded => ActiveMatrixOrder > MeshOrderLimit;
    public bool HasAnyDiagnostics => DiagnosticItems.Count > 0;
    public int ErrorCount => DiagnosticItems.Count(d => d.IsError);
    public int WarningCount => DiagnosticItems.Count(d => d.IsWarning);

    public string LiveAreaText => _livePreviewData is { HasProperties: true } d
        ? $"{d.AreaMm2.ToString("F2", CultureInfo.InvariantCulture)} mm²" : "—";
    public bool HasOctagonAreaComparison =>
        IsPresetMode &&
        Section.ValidatedSectionDefinition?.PresetParameters is OctagonalTubeSectionParameters &&
        _livePreviewData is { HasProperties: true };
    public double? LiveOctagonAnalyticAreaMm2 =>
        HasOctagonAreaComparison && Section.ValidatedSectionDefinition?.PresetParameters is OctagonalTubeSectionParameters p
            ? p.AnalyticAreaMm2
            : null;
    public double? LiveOctagonMeshAreaMm2 =>
        HasOctagonAreaComparison && _livePreviewData is { HasProperties: true } d
            ? d.AreaMm2
            : null;
    public double? LiveOctagonAreaDeviationPercent =>
        LiveOctagonAnalyticAreaMm2 is { } a and > 0.0 && LiveOctagonMeshAreaMm2 is { } m
            ? 100.0 * (m - a) / a
            : null;
    public string LiveOctagonAnalyticAreaText =>
        LiveOctagonAnalyticAreaMm2 is { } a
            ? $"{a.ToString("F4", CultureInfo.InvariantCulture)} mm²"
            : "—";
    public string LiveOctagonMeshAreaDetailText =>
        LiveOctagonMeshAreaMm2 is { } m
            ? $"{m.ToString("F4", CultureInfo.InvariantCulture)} mm²"
            : "—";
    public string LiveOctagonAreaDeviationText =>
        LiveOctagonAreaDeviationPercent is { } dev
            ? $"{dev.ToString("+0.0000;-0.0000;0.0000", CultureInfo.InvariantCulture)}%"
            : "—";
    public string LiveOctagonAreaTooltipText
    {
        get
        {
            if (LiveOctagonAnalyticAreaMm2 is { } a &&
                LiveOctagonMeshAreaMm2 is { } m &&
                LiveOctagonAreaDeviationPercent is { } dev)
            {
                return Labels.Format(EditorKeys.OctagonArea, a, m, dev);
            }

            return Labels.K1TabGeometry == "Section"
                ? "Cross-section area integrated from the active finite-strip midline mesh."
                : "由当前有限条中线网格积分计算的截面面积。";
        }
    }
    public string LiveCentroidText => _livePreviewData is { HasProperties: true } d
        ? $"({d.CentroidXMm.ToString("F2", CultureInfo.InvariantCulture)}, {d.CentroidZMm.ToString("F2", CultureInfo.InvariantCulture)}) mm" : "—";
    public string LiveIxxText => _livePreviewData is { HasProperties: true } d
        ? $"{d.IxxMm4.ToString("N0", CultureInfo.InvariantCulture)} mm⁴" : "—";
    public string LiveIzzText => _livePreviewData is { HasProperties: true } d
        ? $"{d.IzzMm4.ToString("N0", CultureInfo.InvariantCulture)} mm⁴" : "—";
    public string LiveStressRangeText => _livePreviewData is { HasStress: true } d
        ? $"{d.MinStressMpa.ToString("F3", CultureInfo.InvariantCulture)} … {d.MaxStressMpa.ToString("F3", CultureInfo.InvariantCulture)} MPa" : "—";
    public string LiveBoxText => ActiveBuiltMesh is { Nodes.Count: > 0 } m
        ? $"{(m.Nodes.Max(n => n.XMm) - m.Nodes.Min(n => n.XMm)).ToString("F1", CultureInfo.InvariantCulture)} × {(m.Nodes.Max(n => n.ZMm) - m.Nodes.Min(n => n.ZMm)).ToString("F1", CultureInfo.InvariantCulture)} mm"
        : "—";

    public EditorRelayCommand UndoMeshEditCommand { get; }
    public EditorRelayCommand RedoMeshEditCommand { get; }
    public EditorRelayCommand RestoreMeshDefaultsCommand { get; }

    public bool CanEditMesh => ActiveSectionDefinition is { PresetParameters: not null } or { PlateLayout: not null };

    public bool IsMeshEditing
    {
        get => _isMeshEditing;
        set
        {
            if (SetProperty(ref _isMeshEditing, value && CanEditMesh))
            {
                UpdateMeshHover(null);
                MeshEditFeedback = null;
                RefreshMeshEditState();
            }
        }
    }

    private IReadOnlyList<int> MeshBudgetTerms => AnalysisMode.SelectedAnalysisType == AnalysisType.GeneralBoundaryMember
        ? AnalysisMode.ValidatedMemberAnalysis?.LongitudinalTerms ?? [1]
        : [1];

    public string MeshBudgetSummary
    {
        get
        {
            if (ActiveBuiltMesh is not { } mesh)
            {
                return string.Empty;
            }

            if (AnalysisMode.ActiveTermCount == 0)
                return _labels.Text(EditorKeys.MeshInvalidTerms);

            IReadOnlyList<int> terms = MeshBudgetTerms;
            var (nodes, total, order) = SectionMeshBuilder.CountDegreesOfFreedom(mesh, terms);
            string summary = _labels.Format(EditorKeys.MeshBudget, nodes, total, order, MeshOrderLimit, terms.Count);
            if (total <= MeshOrderLimit)
                return summary;

            int maxNodes = MeshOrderLimit / (4 * terms.Count);
            string advice = IsCustomSectionMode
                ? _labels.Format(EditorKeys.MeshCustomLimit, maxNodes)
                : Section.SuggestedDensity is { } choice
                    ? _labels.Format(EditorKeys.MeshSuggestion, choice.Straight, choice.Corner, choice.Order)
                    : _labels.Format(EditorKeys.MeshNoChoice, maxNodes);
            if (!AnalysisMode.IsSignatureCurveMode)
                advice += " " + _labels.Text(EditorKeys.MeshMemberScope);
            return summary + Environment.NewLine + advice;
        }
    }

    public string? MeshEditFeedback
    {
        get => _meshEditFeedback;
        private set => SetProperty(ref _meshEditFeedback, value);
    }

    private SectionRegionGroup? HoveredMeshRegion => _meshRegionId is { } region && ActiveBuiltMesh is { } mesh
        ? SectionMeshGrouping.FromMesh(mesh).Groups.FirstOrDefault(group => group.RegionId == region)
        : null;

    public IReadOnlyList<int> MeshHighlightStripIds => _meshPlateId is int plateId
        ? [plateId]
        : HoveredMeshRegion?.StripIds ?? [];

    public string MeshRegionSummary
    {
        get
        {
            if (_meshPlateId is int plateId &&
                ActiveSectionDefinition?.PlateLayout?.Plates.FirstOrDefault(plate => plate.Id == plateId) is { } plate)
            {
                return _labels.Format(EditorKeys.MeshRegionSegments, _labels.Format(EditorKeys.MeshCustomPlate, plate.Id),
                    plate.Subdivisions);
            }

            if (HoveredMeshRegion is { } region)
            {
                return _labels.Format(region.IsCorner ? EditorKeys.MeshRegionChords : EditorKeys.MeshRegionSegments,
                    _labels.MeshRegionName(region.RegionId), region.StripIds.Count);
            }

            return _labels.Text(EditorKeys.MeshEditHint);
        }
    }

    internal void UpdateMeshHover(int? stripId)
    {
        string? region = null;
        int? plateId = null;
        if (IsMeshEditing && stripId is int id)
        {
            if (IsCustomSectionMode)
            {
                plateId = id;
            }
            else
            {
                region = ActiveBuiltMesh?.Strips.FirstOrDefault(strip => strip.Id == id)?.RegionId;
            }
        }

        if (_meshRegionId == region && _meshPlateId == plateId)
        {
            return;
        }

        _meshRegionId = region;
        _meshPlateId = plateId;
        OnPropertyChanged(nameof(MeshHighlightStripIds));
        OnPropertyChanged(nameof(MeshRegionSummary));
    }

    internal void AdjustMeshSubdivision(int stripId, int delta)
    {
        if (!IsMeshEditing || delta is not (1 or -1) || ActiveSectionDefinition is not { } current)
        {
            return;
        }

        UpdateMeshHover(stripId);
        if (current.PresetParameters is { } preset && HoveredMeshRegion is { } region)
        {
            int count = region.StripIds.Count;
            if (!CanAdjustMeshCount(count, delta, max: int.MaxValue))
            {
                return;
            }

            var overrides = preset.RegionSubdivisions is { } saved
                ? new Dictionary<string, int>(saved, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal);
            int defaultCount = region.IsCorner ? preset.CornerSubdivisions : preset.StraightSubdivisions;
            int next = count + delta;
            if (next == defaultCount)
            {
                overrides.Remove(region.RegionId);
            }
            else
            {
                overrides[region.RegionId] = next;
            }

            CommitMeshEdit(current, SectionDefinition.FromPreset(current.Id, current.Name,
                preset with { RegionSubdivisions = overrides }));
        }
        else if (current.PlateLayout is { } layout && _meshPlateId is int plateId &&
            layout.Plates.FirstOrDefault(plate => plate.Id == plateId) is { } plate)
        {
            if (CanAdjustMeshCount(plate.Subdivisions, delta, max: 32))
            {
                CommitMeshEdit(current, WithPlateCounts(current, layout, row => row.Id == plateId
                    ? row with { Subdivisions = row.Subdivisions + delta }
                    : row));
            }
        }
    }

    internal void ResetMeshEditing()
    {
        IsMeshEditing = false;
        ClearMeshHistory();
    }

    private bool CanAdjustMeshCount(int count, int delta, int max)
    {
        if (delta < 0 && count == 1)
        {
            MeshEditFeedback = _labels.Text(EditorKeys.MeshMinimum);
            return false;
        }

        if (delta > 0 && count == max)
        {
            MeshEditFeedback = _labels.Format(EditorKeys.MeshMaximum, max);
            return false;
        }

        return true;
    }

    private void RestoreMeshDefaults()
    {
        if (ActiveSectionDefinition is not { } current)
        {
            return;
        }

        if (current.PresetParameters is { RegionSubdivisions: not null } preset)
        {
            CommitMeshEdit(current, SectionDefinition.FromPreset(current.Id, current.Name,
                preset with { RegionSubdivisions = null }), restoringDefaults: true);
        }
        else if (current.PlateLayout is { } layout && layout.Plates.Any(plate => plate.Subdivisions != 1))
        {
            CommitMeshEdit(current, WithPlateCounts(current, layout, plate => plate with { Subdivisions = 1 }),
                restoringDefaults: true);
        }
        else
        {
            MeshEditFeedback = null;
        }
    }

    private static SectionDefinition WithPlateCounts(SectionDefinition section, CustomPlateLayout layout,
        Func<SectionPlate, SectionPlate> change) => SectionDefinition.FromCustomPlates(section.Id, section.Name,
        new CustomPlateLayout(layout.Joints, layout.Plates.Select(change).ToArray(), layout.DeclaredTopology, layout.Version));

    private void CommitMeshEdit(SectionDefinition current, SectionDefinition candidate, bool restoringDefaults = false)
    {
        if (ApplyMeshCandidate(candidate, restoringDefaults))
        {
            _meshUndo.Push(current);
            _meshRedo.Clear();
            RefreshMeshEditState();
        }
    }

    private void ReplayMeshEdit(Stack<SectionDefinition> from, Stack<SectionDefinition> to)
    {
        if (ActiveSectionDefinition is { } current && from.TryPeek(out SectionDefinition? candidate) &&
            ApplyMeshCandidate(candidate, restoringDefaults: false))
        {
            from.Pop();
            to.Push(current);
            RefreshMeshEditState();
        }
    }

    private bool ApplyMeshCandidate(SectionDefinition candidate, bool restoringDefaults)
    {
        if (ActiveBuiltMesh is not { } currentMesh)
        {
            return false;
        }

        OperationResult<SectionMesh> built = SectionMeshBuilder.BuildMesh(candidate);
        if (!built.IsSuccess || built.Value is not { } candidateMesh)
        {
            MeshEditFeedback = built.Diagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error)?.Reason;
            return false;
        }

        if (AnalysisMode.ActiveTermCount == 0)
        {
            MeshEditFeedback = _labels.Text(EditorKeys.MeshInvalidTerms);
            return false;
        }

        IReadOnlyList<int> terms = MeshBudgetTerms;
        int currentOrder = SectionMeshBuilder.CountDegreesOfFreedom(currentMesh, terms).TotalDofCount;
        int candidateOrder = SectionMeshBuilder.CountDegreesOfFreedom(candidateMesh, terms).TotalDofCount;
        if (candidateOrder > MeshOrderLimit && candidateOrder > currentOrder)
        {
            MeshEditFeedback = _labels.Format(restoringDefaults ? EditorKeys.MeshDefaultOverBudget : EditorKeys.MeshOverBudget,
                currentOrder, candidateOrder, MeshOrderLimit);
            return false;
        }

        _applyingMeshEdit = true;
        try
        {
            SelectedNodeId = null;
            SelectedStripId = null;
            MeshEditFeedback = null;
            const string change = "Mesh subdivisions changed.";
            if (candidate.PresetParameters is { } preset)
            {
                Section.ApplyRegionSubdivisions(preset.RegionSubdivisions, change);
            }
            else if (candidate.PlateLayout is { } plates)
            {
                CustomSection.ApplyMeshSubdivisions(plates, change);
            }
        }
        finally
        {
            _applyingMeshEdit = false;
        }

        return true;
    }

    private void ClearMeshHistory()
    {
        if (_applyingMeshEdit)
        {
            return;
        }

        _meshUndo.Clear();
        _meshRedo.Clear();
        MeshEditFeedback = null;
        UpdateMeshHover(null);
        RefreshMeshEditState();
    }

    private void RefreshMeshEditState()
    {
        OnPropertyChanged(nameof(CanEditMesh));
        OnPropertyChanged(nameof(MeshBudgetSummary));
        OnPropertyChanged(nameof(MeshHighlightStripIds));
        OnPropertyChanged(nameof(MeshRegionSummary));
        UndoMeshEditCommand.RaiseCanExecuteChanged();
        RedoMeshEditCommand.RaiseCanExecuteChanged();
        RestoreMeshDefaultsCommand.RaiseCanExecuteChanged();
    }

    public bool IsSolverExecutionUnlocked => false;

    public bool IsPrincipalAxisLocked => EditorDiagnosticCodes.IsPrincipalAxisLocked;

    public string SolverLockNotice => _labels.Text(EditorKeys.NoticeSolverLock);

    public string A01LockNotice => _labels.Text(EditorKeys.NoticeA01Lock);

    public string ContractSchemaVersion => ContractMetadata.ContractSchemaVersion;

    public string PinnedUpstreamCommit => ContractMetadata.PinnedUpstreamCommit;

    public SectionEditorMode ActiveSectionMode
    {
        get => _activeSectionMode;
        set => SetSectionMode(value);
    }

    public bool IsOpenPresetMode => _activeSectionMode == SectionEditorMode.OpenPreset;

    public bool IsClosedPresetMode => _activeSectionMode == SectionEditorMode.ClosedPreset;

    public bool IsPresetMode => _activeSectionMode is SectionEditorMode.OpenPreset or SectionEditorMode.ClosedPreset;

    public bool IsCustomSectionMode => _activeSectionMode == SectionEditorMode.CustomSection;

    public IReadOnlyList<PresetSectionKind> ActiveModePresets => _activeSectionMode switch
    {
        SectionEditorMode.OpenPreset => Section.AvailableOpenPresets,
        SectionEditorMode.ClosedPreset => Section.AvailableClosedPresets,
        _ => Section.AvailablePresets
    };

    public SectionMesh? ActiveBuiltMesh => IsCustomSectionMode ? CustomSection.BuiltMesh : Section.BuiltMesh;

    public SectionMeshTopologyReport? ActiveTopologyReport => IsCustomSectionMode ? CustomSection.TopologyReport : Section.TopologyReport;

    public SectionDefinition? ActiveSectionDefinition => IsCustomSectionMode ? CustomSection.ValidatedSectionDefinition : Section.ValidatedSectionDefinition;

    public IReadOnlyList<SectionCanvasDraftNode>? ActiveDraftNodes => IsCustomSectionMode ? CustomSection.DraftNodes : null;

    public IReadOnlyList<SectionCanvasDraftStrip>? ActiveDraftStrips => IsCustomSectionMode ? CustomSection.DraftStrips : null;

    public SectionCanvasTool ActiveCanvasTool
    {
        get => _activeCanvasTool;
        set
        {
            SectionCanvasTool coerced = IsCustomSectionMode ? value : SectionCanvasTool.Select;
            if (SetProperty(ref _activeCanvasTool, coerced))
            {
                OnPropertyChanged(nameof(IsToolSelectActive));
                OnPropertyChanged(nameof(IsToolAddNodeActive));
                OnPropertyChanged(nameof(IsToolAddStripActive));
                OnPropertyChanged(nameof(IsToolDeleteActive));
            }
        }
    }

    public bool IsToolSelectActive => _activeCanvasTool == SectionCanvasTool.Select;
    public bool IsToolAddNodeActive => _activeCanvasTool == SectionCanvasTool.AddNode;
    public bool IsToolAddStripActive => _activeCanvasTool == SectionCanvasTool.AddStrip;
    public bool IsToolDeleteActive => _activeCanvasTool == SectionCanvasTool.Delete;

    public bool ShowNodeIds
    {
        get => _showNodeIds;
        set => SetProperty(ref _showNodeIds, value);
    }

    public bool ShowStripIds
    {
        get => _showStripIds;
        set => SetProperty(ref _showStripIds, value);
    }

    public bool ShowThickness
    {
        get => _showThickness;
        set => SetProperty(ref _showThickness, value);
    }

    public bool ShowGrid
    {
        get => _showGrid;
        set => SetProperty(ref _showGrid, value);
    }

    public bool ShowCentroidAndDims
    {
        get => _showCentroidAndDims;
        set => SetProperty(ref _showCentroidAndDims, value);
    }

    public bool ShowRestraints
    {
        get => _showRestraints;
        set => SetProperty(ref _showRestraints, value);
    }

    public bool ShowStressPreview
    {
        get => _showStressPreview;
        set => SetProperty(ref _showStressPreview, value);
    }

    public ReferenceStressResult? ActivePreviewVariableStress =>
        Loading.IsK2LoadCaseMode ? Loading.CurrentLoadingPreview?.VariableStress : null;

    public ReferenceStressResult? ActivePreviewFixedStress =>
        Loading.IsK2LoadCaseMode ? Loading.CurrentLoadingPreview?.FixedStress : null;

    public int FitRequestToken
    {
        get => _fitRequestToken;
        private set => SetProperty(ref _fitRequestToken, value);
    }

    public int? SelectedNodeId
    {
        get => _selectedNodeId;
        private set => SetProperty(ref _selectedNodeId, value);
    }

    public int? SelectedStripId
    {
        get => _selectedStripId;
        private set => SetProperty(ref _selectedStripId, value);
    }

    public string CanvasCursorText
    {
        get => _canvasCursorText;
        private set => SetProperty(ref _canvasCursorText, value);
    }

    public string CanvasHintText => IsCustomSectionMode
        ? _labels.Text(EditorKeys.K1CanvasHintCustom)
        : _labels.Text(EditorKeys.K1CanvasHintPreset);

    public string ProjectPersistenceNotice => IsCustomSectionMode
        ? _labels.Text(EditorKeys.K1PersistenceCustomNote)
        : _labels.Text(EditorKeys.K1PersistencePresetNote);

    public double? LiveCentroidXMm => _livePreviewData is { HasProperties: true } p ? p.CentroidXMm : null;

    public double? LiveCentroidZMm => _livePreviewData is { HasProperties: true } p ? p.CentroidZMm : null;

    public string LivePropertiesSummary
    {
        get
        {
            if (_livePreviewData is not { HasProperties: true } p)
            {
                return _labels.Text(EditorKeys.K1LivePreviewUnavailable);
            }

            string propsLine = _labels.Format(
                EditorKeys.K1LivePreviewFormat,
                p.AreaMm2.ToString("F2", CultureInfo.InvariantCulture),
                p.CentroidXMm.ToString("F2", CultureInfo.InvariantCulture),
                p.CentroidZMm.ToString("F2", CultureInfo.InvariantCulture),
                p.IxxMm4.ToString("G7", CultureInfo.InvariantCulture),
                p.IzzMm4.ToString("G7", CultureInfo.InvariantCulture));

            if (!p.HasStress)
            {
                return propsLine;
            }

            string stressLine = _labels.Format(
                EditorKeys.K1LivePreviewStressFormat,
                p.MinStressMpa.ToString("F3", CultureInfo.InvariantCulture),
                p.MaxStressMpa.ToString("F3", CultureInfo.InvariantCulture));
            if (p.HasFixedStress)
            {
                string fixedRange = Math.Abs(p.FixedMaxStressMpa - p.FixedMinStressMpa) <= 1e-6 * Math.Max(1.0, Math.Abs(p.FixedMaxStressMpa))
                    ? string.Create(CultureInfo.InvariantCulture, $"σ_fixed = {p.FixedMaxStressMpa:+0.###;-0.###;0} MPa")
                    : string.Create(CultureInfo.InvariantCulture, $"σ_fixed = {p.FixedMinStressMpa:F3} … {p.FixedMaxStressMpa:F3} MPa");
                return propsLine + " | " + fixedRange + " | " + stressLine;
            }

            return propsLine + " | " + stressLine;
        }
    }

    public string LiveTopologySummary
    {
        get
        {
            if (ActiveTopologyReport is not { } r)
            {
                return _labels.Text(EditorKeys.K1TopologyUnavailable);
            }

            double boxW = Math.Max(0.0, r.BoundingBoxMaxXMm - r.BoundingBoxMinXMm);
            double boxH = Math.Max(0.0, r.BoundingBoxMaxZMm - r.BoundingBoxMinZMm);
            return _labels.Format(
                EditorKeys.K1TopologyDetailFormat,
                r.DetectedTopology,
                r.ConnectedComponentCount,
                r.CycleRank,
                r.IsConsistentlyOriented ? "Yes" : "No",
                r.NodeCount,
                r.StripCount,
                r.TotalMidlineLengthMm.ToString("F2", CultureInfo.InvariantCulture),
                r.MinStripLengthMm.ToString("F2", CultureInfo.InvariantCulture),
                r.MaxStripLengthMm.ToString("F2", CultureInfo.InvariantCulture),
                boxW.ToString("F1", CultureInfo.InvariantCulture),
                boxH.ToString("F1", CultureInfo.InvariantCulture));
        }
    }

    public bool HasNoDiagnostics => DiagnosticItems.Count == 0;

    public string ActiveNodesTabHeader => $"{_labels.Text(EditorKeys.K1TabNodes)} ({ActiveNodeItems.Count})";

    public string ActiveStripsTabHeader => $"{_labels.Text(EditorKeys.K1TabStrips)} ({ActiveStripItems.Count})";

    public string ActiveDiagnosticsTabHeader => $"{_labels.Text(EditorKeys.K1TabQualityDiag)} ({_validationSummary.ErrorCount}E/{_validationSummary.WarningCount}W)";

    public string SectionPreview => FormatSectionPreview(_sectionPreviewData ?? _livePreviewData);

    public string CaseId
    {
        get => _caseId;
        set
        {
            if (SetProperty(ref _caseId, value ?? string.Empty))
            {
                EvaluateAll("Case ID changed.");
            }
        }
    }

    public CaseOriginKind CaseOrigin
    {
        get => _caseOrigin;
        set
        {
            if (SetProperty(ref _caseOrigin, value))
            {
                EvaluateAll($"Case origin changed to {value}.");
            }
        }
    }

    public string InputSource
    {
        get => _inputSource;
        set
        {
            if (SetProperty(ref _inputSource, value ?? string.Empty))
            {
                EvaluateAll("Input source note changed.");
            }
        }
    }

    public EditorValidationSummary ValidationSummary => _validationSummary;

    public EditorResultLifecycleSnapshot ResultLifecycle => _resultLifecycle;

    public FrozenEditorInputSnapshot? LastFrozenSnapshot => _lastFrozenSnapshot;

    public bool IsInputValid => _validationSummary.IsValid;

    public string InputValidationBanner => _validationSummary.IsValid
        ? _labels.Format(
            EditorKeys.StatusInputValid,
            ShortHash(_validationSummary.FrozenSnapshot!.CanonicalInputHash),
            _validationSummary.WarningCount)
        : _labels.Format(
            EditorKeys.StatusInputInvalid,
            _validationSummary.ErrorCount,
            _validationSummary.WarningCount);

    public string MatrixSizeEstimateSummary
    {
        get
        {
            if (_validationSummary.FrozenSnapshot is not { } snap)
            {
                return _labels.Text(EditorKeys.StatusMatrixUnavailable);
            }

            double mb = snap.EstimatedDensePairBytes / (1024.0 * 1024.0);
            return _labels.Format(
                EditorKeys.StatusMatrixEstimate,
                snap.AnalysisInput.Mesh.Nodes.Count,
                AnalysisMode.ActiveTermCount,
                snap.UnreducedDofCount,
                mb.ToString("F2", CultureInfo.InvariantCulture));
        }
    }

    public string LastFrozenSummary => _lastFrozenSnapshot is null
        ? _labels.Text(EditorKeys.StatusNoFrozenSnapshot)
        : _labels.Format(
            EditorKeys.StatusFrozenSnapshot,
            _lastFrozenSnapshot.AnalysisInput.CaseId,
            _lastFrozenSnapshot.AnalysisInput.AnalysisType,
            ShortHash(_lastFrozenSnapshot.CanonicalInputHash),
            _lastFrozenSnapshot.AnalysisInput.SchemaVersion);

    public string ResultFreshnessLabel => _resultLifecycle.Freshness switch
    {
        EditorResultFreshness.None => _labels.Text(EditorKeys.ResultStateNone),
        EditorResultFreshness.Current => _labels.Text(EditorKeys.ResultStateCurrent),
        EditorResultFreshness.Stale => _labels.Text(EditorKeys.ResultStateStale),
        _ => _labels.Text(EditorKeys.ResultStateUnknown)
    };

    public string ResultLifecycleSummary => _resultLifecycle.Freshness switch
    {
        EditorResultFreshness.None => _labels.Text(EditorKeys.ResultSummaryNone),
        EditorResultFreshness.Current => _labels.Format(
            EditorKeys.ResultSummaryCurrent,
            _resultLifecycle.AttachedCaseId ?? string.Empty,
            ShortHash(_resultLifecycle.ResultInputHash ?? string.Empty)),
        EditorResultFreshness.Stale => _labels.Format(
            EditorKeys.ResultSummaryStale,
            _resultLifecycle.AttachedCaseId ?? string.Empty,
            ShortHash(_resultLifecycle.ResultInputHash ?? string.Empty),
            string.IsNullOrEmpty(_resultLifecycle.CurrentInputHash) ? "<invalid>" : ShortHash(_resultLifecycle.CurrentInputHash)),
        _ => _resultLifecycle.StatusSummary
    };

    /// <summary>
    /// Explicitly rejects any solver execution request while solver verification (K2/N) is locked.
    /// </summary>
    public OperationResult<AnalysisResult> TryRequestSolverExecution()
    {
        return OperationResult<AnalysisResult>.Failed([
            Diagnostic.Create(
                EditorDiagnosticCodes.SolverEntryLocked,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                SolverLockNotice,
                caseId: string.IsNullOrWhiteSpace(_caseId) ? null : _caseId.Trim())
        ]);
    }

    /// <summary>
    /// Validates and freezes the current editor state into an immutable <see cref="FrozenEditorInputSnapshot"/>.
    /// Does not invoke any solver.
    /// </summary>
    public EditorValidationSummary ValidateAndFreeze()
    {
        EvaluateAll(changeReason: null);
        if (_validationSummary.IsValid && _validationSummary.FrozenSnapshot is not null)
        {
            _lastFrozenSnapshot = _validationSummary.FrozenSnapshot;
            OnPropertyChanged(nameof(LastFrozenSnapshot));
            OnPropertyChanged(nameof(LastFrozenSummary));
            _sectionPreviewData = ComputeSectionPreview(_lastFrozenSnapshot);
            OnPropertyChanged(nameof(SectionPreview));
        }

        return _validationSummary;
    }

    public EditorResultLifecycleSnapshot AttachResult(AnalysisResult result, string resultInputHash)
    {
        _resultLifecycle = _resultTracker.AttachResult(result, resultInputHash);
        SyncResultLifecycleToUi();
        return _resultLifecycle;
    }

    public void ClearAttachedResult()
    {
        _resultLifecycle = _resultTracker.ClearResult();
        SyncResultLifecycleToUi();
    }

    public void SetSectionMode(SectionEditorMode mode)
    {
        if (_activeSectionMode == mode)
        {
            return;
        }

        ResetMeshEditing();
        _isSwitchingSectionMode = true;
        try
        {
            _activeSectionMode = mode;
            if (mode == SectionEditorMode.OpenPreset && Section.IsClosedPreset)
            {
                Section.SelectedPreset = PresetSectionKind.LippedChannel;
            }
            else if (mode == SectionEditorMode.ClosedPreset && !Section.IsClosedPreset)
            {
                Section.SelectedPreset = PresetSectionKind.RoundedCornerSquareTube;
            }

            if (mode != SectionEditorMode.CustomSection)
            {
                ActiveCanvasTool = SectionCanvasTool.Select;
            }

            _selectedNodeId = null;
            _selectedStripId = null;
            RaiseSectionModeProperties();
        }
        finally
        {
            _isSwitchingSectionMode = false;
        }

        Loading.SyncWithMesh(ActiveBuiltMesh);
        EvaluateAll($"Section editor mode switched to {mode}.");
        NotifyWorkspaceCustomEdit($"Section editor mode switched to {mode}.");

        RequestCanvasFit();
    }

    public CustomPlateDraft? CaptureCustomPlateDraft() =>
        IsCustomSectionMode ? CustomSection.CaptureDraft() : null;

    public void RestoreCustomPlateDraft(CustomPlateDraft? draft)
    {
        CustomSection.RestoreDraft(draft);
        SetSectionMode(draft?.IsSelected == true
            ? SectionEditorMode.CustomSection
            : Section.IsClosedPreset ? SectionEditorMode.ClosedPreset : SectionEditorMode.OpenPreset);
        Loading.SyncWithMesh(ActiveBuiltMesh);
        EvaluateAll(null);
        RequestCanvasFit();
    }

    public K2LoadingDraftState? CaptureK2LoadingDraft() => Loading.CaptureK2LoadingDraft();

    public void RestoreK2LoadingDraft(K2LoadingDraftState? draft)
    {
        Loading.RestoreK2LoadingDraft(draft);
        EvaluateAll(null);
    }

    public void CopyCurrentPresetToCustom()
    {
        if (Section.BuiltMesh is not { } mesh)
        {
            return;
        }

        CustomSection.LoadFromMesh(mesh, $"{Section.SectionName} (Custom)");
        SetSectionMode(SectionEditorMode.CustomSection);
    }

    public void RequestCanvasFit() => FitRequestToken++;

    public void HandleCanvasNodeSelected(int? nodeId)
    {
        SelectedNodeId = nodeId;
        if (IsCustomSectionMode)
        {
            CustomSection.SelectNodeById(nodeId);
            RaiseActiveCanvasDraftChanged();
        }

        RebuildEntityDisplayLists();
    }

    public void HandleCanvasStripSelected(int? stripId)
    {
        SelectedStripId = stripId;
        if (IsCustomSectionMode)
        {
            CustomSection.SelectStripById(stripId);
            RaiseActiveCanvasDraftChanged();
        }

        RebuildEntityDisplayLists();
    }

    public void HandleCanvasCustomNodeRequested(double xMm, double zMm)
    {
        if (!IsCustomSectionMode)
        {
            return;
        }

        int newId = CustomSection.AddNodeAt(xMm, zMm);
        SelectedNodeId = newId;
        SelectedStripId = null;
    }

    public void HandleCanvasCustomNodeMoved(int nodeId, double xMm, double zMm)
    {
        if (!IsCustomSectionMode)
        {
            return;
        }

        _ = CustomSection.MoveNode(nodeId, xMm, zMm);
    }

    public void HandleCanvasCustomStripRequested(int startNodeId, int endNodeId)
    {
        if (!IsCustomSectionMode)
        {
            return;
        }

        int? stripId = CustomSection.AddStripBetween(startNodeId, endNodeId);
        SelectedStripId = stripId;
    }

    public void HandleCanvasCustomNodeDeleteRequested(int nodeId)
    {
        if (!IsCustomSectionMode)
        {
            return;
        }

        if (CustomSection.DeleteNodeById(nodeId) && SelectedNodeId == nodeId)
        {
            SelectedNodeId = null;
        }
    }

    public void HandleCanvasCustomStripDeleteRequested(int stripId)
    {
        if (!IsCustomSectionMode)
        {
            return;
        }

        if (CustomSection.DeleteStripById(stripId) && SelectedStripId == stripId)
        {
            SelectedStripId = null;
        }
    }

    public void UpdateCanvasTelemetry(double? xMm, double? zMm, double zoomPercent)
    {
        string zoomStr = Math.Round(zoomPercent).ToString("F0", CultureInfo.InvariantCulture);
        CanvasZoomText = $"{zoomStr}%";
        if (xMm is double x && zMm is double z && double.IsFinite(x) && double.IsFinite(z))
        {
            CursorCoordsText = $"x = {x.ToString("F1", CultureInfo.InvariantCulture)}, z = {z.ToString("F1", CultureInfo.InvariantCulture)} mm";
            CanvasCursorText = $"x = {x.ToString("F1", CultureInfo.InvariantCulture)} mm, z = {z.ToString("F1", CultureInfo.InvariantCulture)} mm | Zoom {zoomStr}%";
        }
        else
        {
            CursorCoordsText = "x = —, z = — mm";
            CanvasCursorText = $"x = — mm, z = — mm | Zoom {zoomStr}%";
        }
    }

    private SectionPreviewData ComputeSectionPreview(FrozenEditorInputSnapshot snapshot)
    {
        AnalysisInput input = snapshot.AnalysisInput;
        OperationResult<SectionPropertiesResult> properties = _modelingPort.ComputeSectionProperties(input.Mesh);
        if (!properties.IsSuccess || properties.Value is not { } p)
        {
            return new SectionPreviewData(false, 0, 0, 0, 0, 0, false, 0, 0);
        }

        if (Loading.IsK2LoadCaseMode && Loading.CurrentLoadingPreview is { VariableStress.NodalStresses.Count: > 0 } preview)
        {
            double varMin = preview.VariableStress.NodalStresses.Min(n => n.LongitudinalStressMpa);
            double varMax = preview.VariableStress.NodalStresses.Max(n => n.LongitudinalStressMpa);
            if (preview.FixedStress is { NodalStresses.Count: > 0 } fixedStress)
            {
                double fixMin = fixedStress.NodalStresses.Min(n => n.LongitudinalStressMpa);
                double fixMax = fixedStress.NodalStresses.Max(n => n.LongitudinalStressMpa);
                return new SectionPreviewData(true, p.AreaMm2, p.CentroidXMm, p.CentroidZMm, p.IxxMm4, p.IzzMm4, true, varMin, varMax, true, fixMin, fixMax);
            }

            return new SectionPreviewData(true, p.AreaMm2, p.CentroidXMm, p.CentroidZMm, p.IxxMm4, p.IzzMm4, true, varMin, varMax);
        }

        OperationResult<ReferenceStressResult> stress = _modelingPort.BuildReferenceStress(input.Mesh, input.Loading, p);
        if (!stress.IsSuccess || stress.Value is not { } result)
        {
            return new SectionPreviewData(true, p.AreaMm2, p.CentroidXMm, p.CentroidZMm, p.IxxMm4, p.IzzMm4, false, 0, 0);
        }

        double minSigma = result.NodalStresses.Min(n => n.LongitudinalStressMpa);
        double maxSigma = result.NodalStresses.Max(n => n.LongitudinalStressMpa);
        return new SectionPreviewData(true, p.AreaMm2, p.CentroidXMm, p.CentroidZMm, p.IxxMm4, p.IzzMm4, true, minSigma, maxSigma);
    }

    private string FormatSectionPreview(SectionPreviewData? data)
    {
        if (data is null)
        {
            return _labels.Text(EditorKeys.PreviewNeedsFreeze);
        }

        if (!data.HasProperties)
        {
            return _labels.Text(EditorKeys.PreviewPropsUnavailable);
        }

        string summary = _labels.Format(
            EditorKeys.PreviewPropsSummary,
            data.AreaMm2.ToString("G8", CultureInfo.InvariantCulture),
            data.IxxMm4.ToString("G8", CultureInfo.InvariantCulture),
            data.IzzMm4.ToString("G8", CultureInfo.InvariantCulture));
        if (!data.HasStress)
        {
            return summary + "\n" + _labels.Text(EditorKeys.PreviewStressUnavailable);
        }

        string variableLine = _labels.Format(
            EditorKeys.PreviewStressSummary,
            data.MinStressMpa.ToString("G7", CultureInfo.InvariantCulture),
            data.MaxStressMpa.ToString("G7", CultureInfo.InvariantCulture));
        if (data.HasFixedStress)
        {
            string fixedLine = string.Create(
                CultureInfo.InvariantCulture,
                $"Fixed σ (+comp): {data.FixedMinStressMpa:G7} … {data.FixedMaxStressMpa:G7} MPa");
            return summary + "\n" + fixedLine + "\n" + variableLine;
        }

        return summary + "\n" + variableLine;
    }

    private void FreezeCurrentInput() => _ = ValidateAndFreeze();

    private void ExecuteLockedSolverStub()
    {
        // Permanently locked in Task H & K1; CanExecute is false and TryRequestSolverExecution returns structured failure.
    }

    private void OnMaterialChanged(object? sender, string reason)
    {
        ClearMeshHistory();
        Section.UpdateMaterialId(Material.MaterialId);
        CustomSection.UpdateMaterialId(Material.MaterialId);
        Loading.SyncWithMesh(ActiveBuiltMesh);
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void OnSectionChanged(object? sender, string reason)
    {
        if (_isForwardingCustomChange)
        {
            return;
        }

        ClearMeshHistory();

        // Synchronize active Open/Closed preset mode whenever PresetSectionEditorViewModel is edited
        // directly (including via EditorDraftSnapshot.ApplyTo or ProductCheck/ShellCheck).
        if (!_isSwitchingSectionMode)
        {
            SectionEditorMode targetPresetMode = Section.IsClosedPreset
                ? SectionEditorMode.ClosedPreset
                : SectionEditorMode.OpenPreset;
            if (_activeSectionMode != targetPresetMode)
            {
                ResetMeshEditing();
                _activeSectionMode = targetPresetMode;
                ActiveCanvasTool = SectionCanvasTool.Select;
                RaiseSectionModeProperties();
            }
        }

        Loading.SyncWithMesh(ActiveBuiltMesh);
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void OnCustomSectionChanged(object? sender, string reason)
    {
        if (!IsCustomSectionMode)
        {
            return;
        }

        ClearMeshHistory();
        Loading.SyncWithMesh(ActiveBuiltMesh);
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
        NotifyWorkspaceCustomEdit(string.IsNullOrWhiteSpace(reason) ? "Custom section modified." : reason);
    }

    private void NotifyWorkspaceCustomEdit(string reason)
    {
        _isForwardingCustomChange = true;
        try
        {
            Section.NotifyExternalSectionDraftModified(reason);
        }
        finally
        {
            _isForwardingCustomChange = false;
        }
    }

    private void OnLoadingChanged(object? sender, string reason)
    {
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void OnAnalysisModeChanged(object? sender, string reason)
    {
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void EvaluateAll(string? changeReason)
    {
        Section.SetMeshTermCount(AnalysisMode.ActiveTermCount);
        var allDiagnostics = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(_caseId))
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Case ID must be non-empty.");
            allDiagnostics.Add(err);
            fieldErrors[nameof(CaseId)] = [err.Reason];
        }

        if (string.IsNullOrWhiteSpace(_inputSource))
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Input source must be non-empty.");
            allDiagnostics.Add(err);
            fieldErrors[nameof(InputSource)] = [err.Reason];
        }

        allDiagnostics.AddRange(Material.Diagnostics);
        allDiagnostics.AddRange(IsCustomSectionMode ? CustomSection.Diagnostics : Section.Diagnostics);
        allDiagnostics.AddRange(Loading.Diagnostics);
        allDiagnostics.AddRange(AnalysisMode.Diagnostics);

        SectionDefinition? activeSectionDef = ActiveSectionDefinition;
        SectionMesh? activeMesh = ActiveBuiltMesh;
        SectionMeshTopologyReport? activeReport = ActiveTopologyReport;

        double? fixedAxialForceN = Loading.EffectiveFixedAxialForceN;
        FrozenEditorInputSnapshot? frozenSnapshot = null;
        if (!allDiagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) &&
            Material.ValidatedMaterial is { } material &&
            activeSectionDef is { } sectionDef &&
            activeMesh is { } mesh &&
            activeReport is { } topologyReport &&
            Loading.ValidatedLoading is { } loading &&
            AnalysisMode.ValidatedPrecision is { } precision)
        {
            try
            {
                string trimmedCaseId = _caseId.Trim();
                string trimmedSource = _inputSource.Trim();

                string inputHash = EditorInputFingerprint.Compute(
                    caseId: trimmedCaseId,
                    caseOrigin: _caseOrigin,
                    material: material,
                    mesh: mesh,
                    loading: loading,
                    analysisType: AnalysisMode.SelectedAnalysisType,
                    signatureSweep: AnalysisMode.SelectedAnalysisType == AnalysisType.SignatureCurve
                        ? AnalysisMode.ValidatedSignatureSweep
                        : null,
                    memberAnalysis: AnalysisMode.SelectedAnalysisType == AnalysisType.GeneralBoundaryMember
                        ? AnalysisMode.ValidatedMemberAnalysis
                        : null,
                    precision: precision,
                    source: trimmedSource,
                    fixedAxialForceN: fixedAxialForceN);

                AnalysisInput analysisInput = AnalysisMode.SelectedAnalysisType == AnalysisType.SignatureCurve
                    ? AnalysisInput.CreateSignatureSweep(
                        caseId: trimmedCaseId,
                        caseOrigin: _caseOrigin,
                        material: material,
                        mesh: mesh,
                        loading: loading,
                        signatureSweep: AnalysisMode.ValidatedSignatureSweep!,
                        precision: precision,
                        source: trimmedSource,
                        inputHash: inputHash,
                        fixedAxialForceN: fixedAxialForceN)
                    : AnalysisInput.CreateMemberAnalysis(
                        caseId: trimmedCaseId,
                        caseOrigin: _caseOrigin,
                        material: material,
                        mesh: mesh,
                        loading: loading,
                        memberAnalysis: AnalysisMode.ValidatedMemberAnalysis!,
                        precision: precision,
                        source: trimmedSource,
                        inputHash: inputHash,
                        fixedAxialForceN: fixedAxialForceN);

                int termsCount = AnalysisMode.SelectedAnalysisType == AnalysisType.SignatureCurve
                    ? 1
                    : AnalysisMode.ValidatedMemberAnalysis!.LongitudinalTerms.Count;

                long unreducedDofLong = 4L * mesh.Nodes.Count * termsCount;
                if (unreducedDofLong > int.MaxValue)
                {
                    allDiagnostics.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.OutOfRangeValue,
                        DiagnosticSeverity.Error,
                        AnalysisStage.InputValidation,
                        "Unreduced DOF count exceeds 32-bit integer bounds."));
                }
                else
                {
                    int unreducedDofs = (int)unreducedDofLong;
                    long densePairBytes = checked(16L * unreducedDofLong * unreducedDofLong);
                    Diagnostic[] warnings = allDiagnostics
                        .Where(d => d.Severity == DiagnosticSeverity.Warning)
                        .ToArray();

                    frozenSnapshot = new FrozenEditorInputSnapshot(
                        AnalysisInput: analysisInput,
                        SectionDefinition: sectionDef,
                        TopologyReport: topologyReport,
                        CanonicalInputHash: inputHash,
                        UnreducedDofCount: unreducedDofs,
                        EstimatedDensePairBytes: densePairBytes,
                        Warnings: Array.AsReadOnly(warnings));
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or OverflowException)
            {
                allDiagnostics.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.PresetParameterInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    ex.Message));
            }
        }

        _validationSummary = new EditorValidationSummary(
            IsValid: frozenSnapshot is not null && !allDiagnostics.Any(d => d.Severity == DiagnosticSeverity.Error),
            FrozenSnapshot: frozenSnapshot,
            Diagnostics: Array.AsReadOnly(allDiagnostics.ToArray()));

        _resultLifecycle = _resultTracker.EvaluateInputChange(
            currentInputHash: frozenSnapshot?.CanonicalInputHash,
            changeReason: changeReason);

        ReplaceErrors(fieldErrors);

        DiagnosticItems.Clear();
        foreach (Diagnostic d in _validationSummary.Diagnostics)
        {
            DiagnosticItems.Add(new EditorDiagnosticDisplayItem(d.Severity, d.Code, d.Stage, d.Reason, d.EntityId));
        }

        // Real-time section properties & stress preview whenever mesh is valid
        if (frozenSnapshot is not null)
        {
            _livePreviewData = ComputeSectionPreview(frozenSnapshot);
        }
        else if (activeMesh is not null)
        {
            OperationResult<SectionPropertiesResult> props = _modelingPort.ComputeSectionProperties(activeMesh);
            _livePreviewData = props.IsSuccess && props.Value is { } p
                ? new SectionPreviewData(true, p.AreaMm2, p.CentroidXMm, p.CentroidZMm, p.IxxMm4, p.IzzMm4, false, 0, 0)
                : null;
        }
        else
        {
            _livePreviewData = null;
        }

        RebuildEntityDisplayLists();
        SyncResultLifecycleToUi();

        _sectionPreviewData = null;
        OnPropertyChanged(nameof(ActiveBuiltMesh));
        OnPropertyChanged(nameof(ActiveTopologyReport));
        OnPropertyChanged(nameof(ActiveSectionDefinition));
        RaiseActiveCanvasDraftChanged();
        OnPropertyChanged(nameof(LiveCentroidXMm));
        OnPropertyChanged(nameof(LiveCentroidZMm));
        OnPropertyChanged(nameof(ActivePreviewVariableStress));
        OnPropertyChanged(nameof(ActivePreviewFixedStress));
        OnPropertyChanged(nameof(LivePropertiesSummary));
        OnPropertyChanged(nameof(LiveTopologySummary));
        OnPropertyChanged(nameof(HasNoDiagnostics));
        OnPropertyChanged(nameof(HasAnyDiagnostics));
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(WarningCount));
        OnPropertyChanged(nameof(ActiveNodeCount));
        OnPropertyChanged(nameof(ActiveStripCount));
        OnPropertyChanged(nameof(ActiveMatrixOrder));
        OnPropertyChanged(nameof(IsMatrixOrderExceeded));
        OnPropertyChanged(nameof(LiveAreaText));
        OnPropertyChanged(nameof(HasOctagonAreaComparison));
        OnPropertyChanged(nameof(LiveOctagonAnalyticAreaMm2));
        OnPropertyChanged(nameof(LiveOctagonMeshAreaMm2));
        OnPropertyChanged(nameof(LiveOctagonAreaDeviationPercent));
        OnPropertyChanged(nameof(LiveOctagonAnalyticAreaText));
        OnPropertyChanged(nameof(LiveOctagonMeshAreaDetailText));
        OnPropertyChanged(nameof(LiveOctagonAreaDeviationText));
        OnPropertyChanged(nameof(LiveOctagonAreaTooltipText));
        OnPropertyChanged(nameof(LiveCentroidText));
        OnPropertyChanged(nameof(LiveIxxText));
        OnPropertyChanged(nameof(LiveIzzText));
        OnPropertyChanged(nameof(LiveStressRangeText));
        OnPropertyChanged(nameof(LiveBoxText));
        OnPropertyChanged(nameof(ActiveNodesTabHeader));
        OnPropertyChanged(nameof(ActiveStripsTabHeader));
        OnPropertyChanged(nameof(ActiveDiagnosticsTabHeader));
        OnPropertyChanged(nameof(SectionPreview));
        OnPropertyChanged(nameof(ValidationSummary));
        OnPropertyChanged(nameof(IsInputValid));
        OnPropertyChanged(nameof(InputValidationBanner));
        OnPropertyChanged(nameof(MatrixSizeEstimateSummary));
        if (!CanEditMesh)
        {
            IsMeshEditing = false;
        }
        RefreshMeshEditState();
        FreezeInputCommand.RaiseCanExecuteChanged();
        CopyPresetToCustomCommand.RaiseCanExecuteChanged();
        RunSingleAnalysisCommand.RaiseCanExecuteChanged();
        RunBatchAnalysisCommand.RaiseCanExecuteChanged();
    }

    private void RebuildEntityDisplayLists()
    {
        ActiveNodeItems.Clear();
        ActiveStripItems.Clear();

        if (ActiveBuiltMesh is { } mesh)
        {
            foreach (SectionNode n in mesh.Nodes)
            {
                ActiveNodeItems.Add(new SectionNodeDisplayItem(
                    n.Id,
                    n.XMm,
                    n.ZMm,
                    n.DofFlags,
                    IsSelected: SelectedNodeId == n.Id,
                    HasError: false));
            }

            foreach (SectionStrip s in mesh.Strips)
            {
                double len = 0.0;
                if (mesh.ExternalNodeIdToIndex.TryGetValue(s.StartNodeId, out int u) &&
                    mesh.ExternalNodeIdToIndex.TryGetValue(s.EndNodeId, out int v))
                {
                    SectionNode a = mesh.Nodes[u];
                    SectionNode b = mesh.Nodes[v];
                    len = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm);
                }

                ActiveStripItems.Add(new SectionStripDisplayItem(
                    s.Id,
                    s.StartNodeId,
                    s.EndNodeId,
                    s.ThicknessMm,
                    len,
                    s.RegionKind,
                    s.RegionId,
                    s.MaterialId,
                    IsSelected: SelectedStripId == s.Id,
                    HasError: false));
            }
        }
        else if (IsCustomSectionMode)
        {
            var coordMap = new Dictionary<int, (double X, double Z)>(CustomSection.DraftNodes.Count);
            foreach (SectionCanvasDraftNode n in CustomSection.DraftNodes)
            {
                coordMap[n.NodeId] = (n.XMm, n.ZMm);
                ActiveNodeItems.Add(new SectionNodeDisplayItem(n.NodeId, n.XMm, n.ZMm, n.DofFlags, n.IsSelected, n.HasError));
            }

            foreach (SectionCanvasDraftStrip s in CustomSection.DraftStrips)
            {
                double len = coordMap.TryGetValue(s.StartNodeId, out var a) && coordMap.TryGetValue(s.EndNodeId, out var b)
                    ? double.Hypot(b.X - a.X, b.Z - a.Z)
                    : 0.0;
                ActiveStripItems.Add(new SectionStripDisplayItem(
                    s.StripId,
                    s.StartNodeId,
                    s.EndNodeId,
                    s.ThicknessMm,
                    len,
                    s.RegionKind,
                    s.RegionId,
                    Material.MaterialId,
                    s.IsSelected,
                    s.HasError));
            }
        }
    }

    private void RaiseSectionModeProperties()
    {
        OnPropertyChanged(nameof(ActiveSectionMode));
        OnPropertyChanged(nameof(IsOpenPresetMode));
        OnPropertyChanged(nameof(IsClosedPresetMode));
        OnPropertyChanged(nameof(IsPresetMode));
        OnPropertyChanged(nameof(IsCustomSectionMode));
        OnPropertyChanged(nameof(ActiveModePresets));
        OnPropertyChanged(nameof(CanvasHintText));
        OnPropertyChanged(nameof(ProjectPersistenceNotice));
        SelectToolAddNodeCommand.RaiseCanExecuteChanged();
        SelectToolAddStripCommand.RaiseCanExecuteChanged();
        SelectToolDeleteCommand.RaiseCanExecuteChanged();
    }

    private void RaiseActiveCanvasDraftChanged()
    {
        OnPropertyChanged(nameof(ActiveDraftNodes));
        OnPropertyChanged(nameof(ActiveDraftStrips));
    }

    private void SyncResultLifecycleToUi()
    {
        InvalidationReasonItems.Clear();
        foreach (string reason in _resultLifecycle.InvalidationReasons)
        {
            InvalidationReasonItems.Add(reason);
        }

        OnPropertyChanged(nameof(ResultLifecycle));
        OnPropertyChanged(nameof(ResultFreshnessLabel));
        OnPropertyChanged(nameof(ResultLifecycleSummary));
        ClearAttachedResultCommand.RaiseCanExecuteChanged();
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Language switches refresh display labels only; never re-validate, mutate drafts, or touch dirty/hash state.
        OnPropertyChanged(nameof(MeshBudgetSummary));
        OnPropertyChanged(nameof(LiveOctagonAreaTooltipText));
        OnPropertyChanged(nameof(MeshRegionSummary));
        OnPropertyChanged(nameof(SolverLockNotice));
        OnPropertyChanged(nameof(A01LockNotice));
        OnPropertyChanged(nameof(InputValidationBanner));
        OnPropertyChanged(nameof(MatrixSizeEstimateSummary));
        OnPropertyChanged(nameof(LastFrozenSummary));
        OnPropertyChanged(nameof(ResultFreshnessLabel));
        OnPropertyChanged(nameof(ResultLifecycleSummary));
        OnPropertyChanged(nameof(SectionPreview));
        OnPropertyChanged(nameof(LivePropertiesSummary));
        OnPropertyChanged(nameof(LiveTopologySummary));
        OnPropertyChanged(nameof(CanvasHintText));
        OnPropertyChanged(nameof(ProjectPersistenceNotice));
        OnPropertyChanged(nameof(ActiveNodesTabHeader));
        OnPropertyChanged(nameof(ActiveStripsTabHeader));
        OnPropertyChanged(nameof(ActiveDiagnosticsTabHeader));
    }

    private static string ShortHash(string hash) => hash.Length <= 12 ? hash : hash[..12];
}
