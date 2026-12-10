using System.Text.Json;
using Animusphere.Desktop.Workspace;
using System.Collections.ObjectModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Read-only display row for nodes in the active section mesh (used for unified node list inspection).
/// </summary>
public sealed record SectionNodeDisplayItem(
    int NodeId,
    double XMm,
    double ZMm,
    NodeDofFlags DofFlags,
    bool IsSelected,
    bool HasError)
{
    public string IdLabel => $"N{NodeId}";

    public string CoordinatesLabel =>
        $"({XMm.ToString("F2", CultureInfo.InvariantCulture)}, {ZMm.ToString("F2", CultureInfo.InvariantCulture)})";

    public string DofLabel
    {
        get
        {
            if (DofFlags.FreeU && DofFlags.FreeV && DofFlags.FreeW && DofFlags.FreeR)
            {
                return "Free";
            }

            var fixedDofs = new List<string>(4);
            if (!DofFlags.FreeU) fixedDofs.Add("u");
            if (!DofFlags.FreeV) fixedDofs.Add("v");
            if (!DofFlags.FreeW) fixedDofs.Add("w");
            if (!DofFlags.FreeR) fixedDofs.Add("r");
            return "Fix:" + string.Join(",", fixedDofs);
        }
    }
}

/// <summary>
/// Read-only display row for plate strips in the active section mesh (used for unified strip list inspection).
/// </summary>
public sealed record SectionStripDisplayItem(
    int StripId,
    int StartNodeId,
    int EndNodeId,
    double ThicknessMm,
    double LengthMm,
    SectionRegionKind RegionKind,
    string RegionId,
    string MaterialId,
    bool IsSelected,
    bool HasError)
{
    public string IdLabel => $"S{StripId}";

    public string ConnectivityLabel => $"N{StartNodeId} → N{EndNodeId}";

    public string ThicknessLabel => $"{ThicknessMm.ToString("F2", CultureInfo.InvariantCulture)} mm";

    public string LengthLabel => $"{LengthMm.ToString("F2", CultureInfo.InvariantCulture)} mm";
}

/// <summary>
/// Editable midline node row for custom section drawing and tabular editing.
/// </summary>
public sealed class EditableSectionNodeViewModel : ObservableEditorObject
{
    private readonly Action<string> _onChanged;
    private string _xMmText;
    private string _zMmText;
    private bool _freeU;
    private bool _freeV;
    private bool _freeW;
    private bool _freeR;
    private bool _isSelected;
    private bool _hasDiagnosticError;

    public EditableSectionNodeViewModel(
        int nodeId,
        double xMm,
        double zMm,
        NodeDofFlags dofFlags,
        Action<string> onChanged)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        NodeId = nodeId;
        _xMmText = EditorInputParsing.FormatNumber(xMm);
        _zMmText = EditorInputParsing.FormatNumber(zMm);
        _freeU = dofFlags.FreeU;
        _freeV = dofFlags.FreeV;
        _freeW = dofFlags.FreeW;
        _freeR = dofFlags.FreeR;
        _onChanged = onChanged;
    }

    public int NodeId { get; }

    public string IdLabel => $"N{NodeId}";

    public string XMmText
    {
        get => _xMmText;
        set
        {
            if (SetProperty(ref _xMmText, value ?? string.Empty))
            {
                _onChanged($"Custom node N{NodeId} X coordinate edited.");
            }
        }
    }

    public string ZMmText
    {
        get => _zMmText;
        set
        {
            if (SetProperty(ref _zMmText, value ?? string.Empty))
            {
                _onChanged($"Custom node N{NodeId} Z coordinate edited.");
            }
        }
    }

    public bool FreeU
    {
        get => _freeU;
        set
        {
            if (SetProperty(ref _freeU, value))
            {
                OnPropertyChanged(nameof(DofSummary));
                _onChanged($"Custom node N{NodeId} DOF u restraint changed.");
            }
        }
    }

    public bool FreeV
    {
        get => _freeV;
        set
        {
            if (SetProperty(ref _freeV, value))
            {
                OnPropertyChanged(nameof(DofSummary));
                _onChanged($"Custom node N{NodeId} DOF v restraint changed.");
            }
        }
    }

    public bool FreeW
    {
        get => _freeW;
        set
        {
            if (SetProperty(ref _freeW, value))
            {
                OnPropertyChanged(nameof(DofSummary));
                _onChanged($"Custom node N{NodeId} DOF w restraint changed.");
            }
        }
    }

    public bool FreeR
    {
        get => _freeR;
        set
        {
            if (SetProperty(ref _freeR, value))
            {
                OnPropertyChanged(nameof(DofSummary));
                _onChanged($"Custom node N{NodeId} DOF r restraint changed.");
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool HasDiagnosticError
    {
        get => _hasDiagnosticError;
        set => SetProperty(ref _hasDiagnosticError, value);
    }

    public NodeDofFlags DofFlags => new(_freeU, _freeV, _freeW, _freeR);

    public string DofSummary
    {
        get
        {
            if (_freeU && _freeV && _freeW && _freeR)
            {
                return "Free";
            }

            var fixedDofs = new List<string>(4);
            if (!_freeU) fixedDofs.Add("u");
            if (!_freeV) fixedDofs.Add("v");
            if (!_freeW) fixedDofs.Add("w");
            if (!_freeR) fixedDofs.Add("r");
            return "Fix:" + string.Join(",", fixedDofs);
        }
    }

    public void SetCoordinatesSilently(double xMm, double zMm)
    {
        _xMmText = EditorInputParsing.FormatNumber(xMm);
        _zMmText = EditorInputParsing.FormatNumber(zMm);
        OnPropertyChanged(nameof(XMmText));
        OnPropertyChanged(nameof(ZMmText));
    }
}

/// <summary>
/// Editable plate-strip row for custom section drawing and tabular editing.
/// </summary>
public sealed class EditableSectionStripViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<SectionRegionKind> SupportedRegions = Array.AsReadOnly([
        SectionRegionKind.Web,
        SectionRegionKind.Flange,
        SectionRegionKind.Lip,
        SectionRegionKind.Corner,
        SectionRegionKind.Flat,
        SectionRegionKind.Custom
    ]);

    private readonly Action<string> _onChanged;
    private string _startNodeIdText;
    private string _endNodeIdText;
    private string _thicknessMmText;
    private SectionRegionKind _regionKind;
    private string _regionId;
    private double? _computedLengthMm;
    private bool _isSelected;
    private bool _hasDiagnosticError;

    public EditableSectionStripViewModel(
        int stripId,
        int startNodeId,
        int endNodeId,
        double thicknessMm,
        SectionRegionKind regionKind,
        string regionId,
        Action<string> onChanged)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        StripId = stripId;
        _startNodeIdText = startNodeId.ToString(CultureInfo.InvariantCulture);
        _endNodeIdText = endNodeId.ToString(CultureInfo.InvariantCulture);
        _thicknessMmText = EditorInputParsing.FormatNumber(thicknessMm);
        _regionKind = regionKind;
        _regionId = string.IsNullOrWhiteSpace(regionId) ? $"strip-{stripId}" : regionId.Trim();
        _onChanged = onChanged;
    }

    public int StripId { get; }

    public int Subdivisions { get; private set; } = 1;

    internal void SetSubdivisions(int count)
    {
        Subdivisions = count;
        OnPropertyChanged(nameof(IdLabel));
        _onChanged($"Plate S{StripId} subdivisions changed.");
    }

    public string IdLabel => $"S{StripId} × {Subdivisions}";

    public IReadOnlyList<SectionRegionKind> AvailableRegionKinds => SupportedRegions;

    public string StartNodeIdText
    {
        get => _startNodeIdText;
        set
        {
            if (SetProperty(ref _startNodeIdText, value ?? string.Empty))
            {
                _onChanged($"Custom strip S{StripId} start node changed.");
            }
        }
    }

    public string EndNodeIdText
    {
        get => _endNodeIdText;
        set
        {
            if (SetProperty(ref _endNodeIdText, value ?? string.Empty))
            {
                _onChanged($"Custom strip S{StripId} end node changed.");
            }
        }
    }

    public string ThicknessMmText
    {
        get => _thicknessMmText;
        set
        {
            if (SetProperty(ref _thicknessMmText, value ?? string.Empty))
            {
                _onChanged($"Custom strip S{StripId} thickness changed.");
            }
        }
    }

    public SectionRegionKind RegionKind
    {
        get => _regionKind;
        set
        {
            if (SetProperty(ref _regionKind, value))
            {
                _onChanged($"Custom strip S{StripId} region kind changed.");
            }
        }
    }

    public string RegionId
    {
        get => _regionId;
        set
        {
            if (SetProperty(ref _regionId, value ?? string.Empty))
            {
                _onChanged($"Custom strip S{StripId} region ID changed.");
            }
        }
    }

    public double? ComputedLengthMm
    {
        get => _computedLengthMm;
        private set
        {
            if (SetProperty(ref _computedLengthMm, value))
            {
                OnPropertyChanged(nameof(LengthDisplay));
            }
        }
    }

    public string LengthDisplay => _computedLengthMm is double len && double.IsFinite(len)
        ? $"{len.ToString("F2", CultureInfo.InvariantCulture)} mm"
        : "—";

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool HasDiagnosticError
    {
        get => _hasDiagnosticError;
        set => SetProperty(ref _hasDiagnosticError, value);
    }

    public void SetThicknessSilently(double thicknessMm)
    {
        _thicknessMmText = EditorInputParsing.FormatNumber(thicknessMm);
        OnPropertyChanged(nameof(ThicknessMmText));
    }

    internal void UpdateComputedLength(double? lengthMm) => ComputedLengthMm = lengthMm;
}

/// <summary>
/// ViewModel for interactive custom thin-walled section drawing, tabular node/strip editing,
/// per-node DOF boundary conditions, and per-strip wall thickness.
/// Delegates all topological validation and <see cref="SectionMesh"/> construction to <see cref="IK1SectionModelingPort"/>.
/// Kept cleanly separated from <see cref="PresetSectionEditorViewModel"/> to preserve Task H guards and backward compatibility.
/// </summary>
public sealed class CustomSectionEditorViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<SectionTopologyKind> SupportedDeclaredTopologies = Array.AsReadOnly([
        SectionTopologyKind.Unknown,
        SectionTopologyKind.Open,
        SectionTopologyKind.ClosedSingleLoop,
        SectionTopologyKind.MultiCell,
        SectionTopologyKind.Branched
    ]);

    private static readonly IReadOnlyList<SectionRegionKind> SupportedRegions = Array.AsReadOnly([
        SectionRegionKind.Web,
        SectionRegionKind.Flange,
        SectionRegionKind.Lip,
        SectionRegionKind.Corner,
        SectionRegionKind.Flat,
        SectionRegionKind.Custom
    ]);

    private static readonly IReadOnlyList<double> SupportedSnapSteps = Array.AsReadOnly([0.0, 1.0, 2.0, 5.0, 10.0]);

    private readonly IK1SectionModelingPort _modelingPort;
    private readonly EditorLabels _labels;

    private string _sectionId = "sec-custom-c160";
    private string _sectionName = "Custom Lipped Channel 160x60x20 t=2.0";
    private string _materialId = "steel-default";
    private SectionTopologyKind _declaredTopology = SectionTopologyKind.Unknown;
    private string _defaultThicknessText = "2.0";
    private string _uniformThicknessText = "2.0";
    private string _subdivideCountText = "2";
    private SectionRegionKind _defaultRegionKind = SectionRegionKind.Custom;
    private double _snapStepMm = 5.0;

    private EditableSectionNodeViewModel? _selectedNode;
    private EditableSectionStripViewModel? _selectedStrip;
    private SectionDefinition? _validatedSectionDefinition;
    private SectionMesh? _builtMesh;
    private SectionMeshTopologyReport? _topologyReport;
    private IReadOnlyList<Diagnostic> _diagnostics = [];
    private IReadOnlyList<SectionCanvasDraftNode> _draftNodes = [];
    private IReadOnlyList<SectionCanvasDraftStrip> _draftStrips = [];
    private bool _suppressRevalidate;

    public CustomSectionEditorViewModel(
        IK1SectionModelingPort? modelingPort = null,
        EditorLabels? labels = null)
    {
        _modelingPort = modelingPort ?? new CoreBackedK1SectionModelingPort();
        _labels = labels ?? new EditorLabels();
        _labels.PropertyChanged += OnLabelsChanged;

        AddNodeCommand = new EditorRelayCommand(AddNodeOffset);
        RemoveSelectedNodeCommand = new EditorRelayCommand(RemoveSelectedNode, () => SelectedNode is not null);
        AddStripCommand = new EditorRelayCommand(AddStripFromLatestNodes);
        RemoveSelectedStripCommand = new EditorRelayCommand(RemoveSelectedStrip, () => SelectedStrip is not null);
        SubdivideSelectedStripCommand = new EditorRelayCommand(SubdivideSelectedStrip, () => SelectedStrip is not null);
        CloseLoopCommand = new EditorRelayCommand(CloseOpenLoop, () => Nodes.Count >= 3);
        ApplyUniformThicknessCommand = new EditorRelayCommand(ApplyUniformThickness);
        ClearAllCommand = new EditorRelayCommand(ClearAllGeometry);

        LoadOpenChannelStarterCommand = new EditorRelayCommand(LoadOpenChannelStarter);
        LoadClosedBoxStarterCommand = new EditorRelayCommand(LoadClosedBoxStarter);
        LoadZSectionStarterCommand = new EditorRelayCommand(LoadZSectionStarter);
        LoadHatSectionStarterCommand = new EditorRelayCommand(LoadHatSectionStarter);
        LoadInvalidIntersectionDemoCommand = new EditorRelayCommand(LoadInvalidIntersectionDemo);

        LoadOpenChannelStarterCore(notifyParent: false, changeReason: null);
    }

    public event EventHandler<string>? InputChanged;

    public ObservableCollection<EditableSectionNodeViewModel> Nodes { get; } = [];

    public ObservableCollection<EditableSectionStripViewModel> Strips { get; } = [];

    public IReadOnlyList<SectionTopologyKind> AvailableDeclaredTopologies => SupportedDeclaredTopologies;

    public IReadOnlyList<SectionRegionKind> AvailableRegionKinds => SupportedRegions;

    public IReadOnlyList<double> AvailableSnapSteps => SupportedSnapSteps;

    public EditorRelayCommand AddNodeCommand { get; }
    public EditorRelayCommand RemoveSelectedNodeCommand { get; }
    public EditorRelayCommand AddStripCommand { get; }
    public EditorRelayCommand RemoveSelectedStripCommand { get; }
    public EditorRelayCommand SubdivideSelectedStripCommand { get; }
    public EditorRelayCommand CloseLoopCommand { get; }
    public EditorRelayCommand ApplyUniformThicknessCommand { get; }
    public EditorRelayCommand ClearAllCommand { get; }

    public EditorRelayCommand LoadOpenChannelStarterCommand { get; }
    public EditorRelayCommand LoadClosedBoxStarterCommand { get; }
    public EditorRelayCommand LoadZSectionStarterCommand { get; }
    public EditorRelayCommand LoadHatSectionStarterCommand { get; }
    public EditorRelayCommand LoadInvalidIntersectionDemoCommand { get; }

    public string SectionId
    {
        get => _sectionId;
        set
        {
            if (SetProperty(ref _sectionId, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Custom section ID changed.");
            }
        }
    }

    public string SectionName
    {
        get => _sectionName;
        set
        {
            if (SetProperty(ref _sectionName, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Custom section name changed.");
            }
        }
    }

    public SectionTopologyKind DeclaredTopology
    {
        get => _declaredTopology;
        set
        {
            if (SetProperty(ref _declaredTopology, value))
            {
                Revalidate(notifyParent: true, changeReason: $"Custom declared topology set to {value}.");
            }
        }
    }

    public string DefaultThicknessText
    {
        get => _defaultThicknessText;
        set => SetProperty(ref _defaultThicknessText, value ?? string.Empty);
    }

    public string UniformThicknessText
    {
        get => _uniformThicknessText;
        set => SetProperty(ref _uniformThicknessText, value ?? string.Empty);
    }

    public string SubdivideCountText
    {
        get => _subdivideCountText;
        set => SetProperty(ref _subdivideCountText, value ?? string.Empty);
    }

    public SectionRegionKind DefaultRegionKind
    {
        get => _defaultRegionKind;
        set => SetProperty(ref _defaultRegionKind, value);
    }

    public double SnapStepMm
    {
        get => _snapStepMm;
        set => SetProperty(ref _snapStepMm, value);
    }

    public EditableSectionNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (ReferenceEquals(_selectedNode, value))
            {
                return;
            }

            if (_selectedNode is not null)
            {
                _selectedNode.IsSelected = false;
            }

            _selectedNode = value;
            if (_selectedNode is not null)
            {
                _selectedNode.IsSelected = true;
            }

            OnPropertyChanged();
            RemoveSelectedNodeCommand.RaiseCanExecuteChanged();
            RebuildCanvasDraftLists();
        }
    }

    public EditableSectionStripViewModel? SelectedStrip
    {
        get => _selectedStrip;
        set
        {
            if (ReferenceEquals(_selectedStrip, value))
            {
                return;
            }

            if (_selectedStrip is not null)
            {
                _selectedStrip.IsSelected = false;
            }

            _selectedStrip = value;
            if (_selectedStrip is not null)
            {
                _selectedStrip.IsSelected = true;
            }

            OnPropertyChanged();
            RemoveSelectedStripCommand.RaiseCanExecuteChanged();
            SubdivideSelectedStripCommand.RaiseCanExecuteChanged();
            RebuildCanvasDraftLists();
        }
    }

    public SectionDefinition? ValidatedSectionDefinition => _validatedSectionDefinition;

    public SectionMesh? BuiltMesh => _builtMesh;

    public SectionMeshTopologyReport? TopologyReport => _topologyReport;

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    public IReadOnlyList<SectionCanvasDraftNode> DraftNodes => _draftNodes;

    public IReadOnlyList<SectionCanvasDraftStrip> DraftStrips => _draftStrips;

    public bool IsValid => _builtMesh is not null && _validatedSectionDefinition is not null;

    public string CustomMeshSummary
    {
        get
        {
            if (_builtMesh is null || _topologyReport is null)
            {
                int errCount = _diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error);
                return _labels.Format(EditorKeys.CustomMeshInvalidSummary, Nodes.Count, Strips.Count, errCount);
            }

            string shortHash = string.IsNullOrEmpty(_builtMesh.ContentHash)
                ? "none"
                : _builtMesh.ContentHash.Length <= 12 ? _builtMesh.ContentHash : _builtMesh.ContentHash[..12];

            return _labels.Format(
                EditorKeys.SectionMeshSummary,
                _builtMesh.TopologyKind,
                _builtMesh.Nodes.Count,
                _builtMesh.Strips.Count,
                _builtMesh.CornerStripIds.Count,
                _topologyReport.TotalMidlineLengthMm.ToString("F2", CultureInfo.InvariantCulture),
                _topologyReport.MinStripLengthMm.ToString("F3", CultureInfo.InvariantCulture),
                _topologyReport.MaxStripLengthMm.ToString("F3", CultureInfo.InvariantCulture),
                shortHash);
        }
    }

    public void UpdateMaterialId(string materialId)
    {
        string normalized = string.IsNullOrWhiteSpace(materialId) ? "steel-default" : materialId.Trim();
        if (string.Equals(_materialId, normalized, StringComparison.Ordinal))
        {
            return;
        }

        _materialId = normalized;
        Revalidate(notifyParent: false, changeReason: null);
    }

    public double SnapCoordinate(double valueMm)
    {
        if (_snapStepMm <= 0.0 || !double.IsFinite(_snapStepMm))
        {
            return Math.Round(valueMm, 2);
        }

        return Math.Round(valueMm / _snapStepMm) * _snapStepMm;
    }

    public int AddNodeAt(double xMm, double zMm)
    {
        double sx = SnapCoordinate(xMm);
        double sz = SnapCoordinate(zMm);
        int nextId = Nodes.Count == 0 ? 1 : Nodes.Max(n => n.NodeId) + 1;
        var node = new EditableSectionNodeViewModel(nextId, sx, sz, NodeDofFlags.AllFree, OnItemMutated);
        Nodes.Add(node);
        SelectedNode = node;
        CloseLoopCommand.RaiseCanExecuteChanged();
        Revalidate(notifyParent: true, changeReason: $"Added custom node N{nextId} at ({sx:F1}, {sz:F1}) mm.");
        return nextId;
    }

    public bool MoveNode(int nodeId, double xMm, double zMm)
    {
        EditableSectionNodeViewModel? node = Nodes.FirstOrDefault(n => n.NodeId == nodeId);
        if (node is null)
        {
            return false;
        }

        double sx = SnapCoordinate(xMm);
        double sz = SnapCoordinate(zMm);
        _suppressRevalidate = true;
        try
        {
            node.SetCoordinatesSilently(sx, sz);
        }
        finally
        {
            _suppressRevalidate = false;
        }

        Revalidate(notifyParent: true, changeReason: $"Moved custom node N{nodeId} to ({sx:F1}, {sz:F1}) mm.");
        return true;
    }

    public int? AddStripBetween(int startNodeId, int endNodeId)
    {
        if (startNodeId == endNodeId)
        {
            return null;
        }

        double thickness = EditorInputParsing.TryParsePositiveDouble(_defaultThicknessText, "t", "mm", out double t, out _)
            ? t
            : 2.0;
        int nextId = Strips.Count == 0 ? 1 : Strips.Max(s => s.StripId) + 1;
        var strip = new EditableSectionStripViewModel(
            nextId,
            startNodeId,
            endNodeId,
            thickness,
            _defaultRegionKind,
            $"custom-{nextId}",
            OnItemMutated);
        Strips.Add(strip);
        SelectedStrip = strip;
        Revalidate(notifyParent: true, changeReason: $"Added custom strip S{nextId} (N{startNodeId} -> N{endNodeId}).");
        return nextId;
    }

    public bool DeleteNodeById(int nodeId)
    {
        EditableSectionNodeViewModel? target = Nodes.FirstOrDefault(n => n.NodeId == nodeId);
        if (target is null)
        {
            return false;
        }

        _suppressRevalidate = true;
        try
        {
            if (ReferenceEquals(SelectedNode, target))
            {
                SelectedNode = null;
            }

            Nodes.Remove(target);

            string idStr = nodeId.ToString(CultureInfo.InvariantCulture);
            EditableSectionStripViewModel[] incident = Strips
                .Where(s => string.Equals(s.StartNodeIdText.Trim(), idStr, StringComparison.Ordinal) ||
                            string.Equals(s.EndNodeIdText.Trim(), idStr, StringComparison.Ordinal))
                .ToArray();
            foreach (EditableSectionStripViewModel strip in incident)
            {
                if (ReferenceEquals(SelectedStrip, strip))
                {
                    SelectedStrip = null;
                }

                Strips.Remove(strip);
            }
        }
        finally
        {
            _suppressRevalidate = false;
        }

        CloseLoopCommand.RaiseCanExecuteChanged();
        Revalidate(notifyParent: true, changeReason: $"Deleted custom node N{nodeId} and incident strips.");
        return true;
    }

    public bool DeleteStripById(int stripId)
    {
        EditableSectionStripViewModel? target = Strips.FirstOrDefault(s => s.StripId == stripId);
        if (target is null)
        {
            return false;
        }

        if (ReferenceEquals(SelectedStrip, target))
        {
            SelectedStrip = null;
        }

        Strips.Remove(target);
        Revalidate(notifyParent: true, changeReason: $"Deleted custom strip S{stripId}.");
        return true;
    }

    public void SelectNodeById(int? nodeId)
    {
        SelectedNode = nodeId is int id ? Nodes.FirstOrDefault(n => n.NodeId == id) : null;
    }

    public void SelectStripById(int? stripId)
    {
        SelectedStrip = stripId is int id ? Strips.FirstOrDefault(s => s.StripId == id) : null;
    }

    /// <summary>
    /// Copies an existing validated <see cref="SectionMesh"/> (e.g. from an Open/Closed preset)
    /// into the editable custom node/strip tables so the engineer can customize it directly.
    /// </summary>
    internal void ApplyMeshSubdivisions(CustomPlateLayout layout, string reason)
    {
        var counts = layout.Plates.ToDictionary(plate => plate.Id, plate => plate.Subdivisions);
        _suppressRevalidate = true;
        try
        {
            foreach (EditableSectionStripViewModel row in Strips)
            {
                int count = counts[row.StripId];
                if (count != row.Subdivisions)
                {
                    row.SetSubdivisions(count);
                }
            }
        }
        finally
        {
            _suppressRevalidate = false;
        }

        Revalidate(notifyParent: true, changeReason: reason);
    }

    internal CustomPlateDraft CaptureDraft() => new(
        true,
        JsonSerializer.Serialize(Nodes.Select(n => new JointDraft(n.NodeId, n.XMmText, n.ZMmText, n.DofFlags))),
        JsonSerializer.Serialize(new PlateEditorDraft(
            _sectionId, _sectionName, _defaultThicknessText, _uniformThicknessText, _subdivideCountText,
            _defaultRegionKind, _snapStepMm,
            Strips.Select(p => new PlateRowDraft(p.StripId, p.StartNodeIdText, p.EndNodeIdText,
                p.ThicknessMmText, p.RegionKind, p.RegionId, p.Subdivisions)).ToArray())),
        _declaredTopology);

    internal static bool CanRestoreDraft(CustomPlateDraft draft)
    {
        try
        {
            _ = ReadDraft(draft);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal void RestoreDraft(CustomPlateDraft? draft)
    {
        if (draft is null || !draft.IsSelected)
        {
            LoadOpenChannelStarterCore(notifyParent: false, changeReason: null);
            return;
        }

        (JointDraft[] joints, PlateEditorDraft data) = ReadDraft(draft);
        _suppressRevalidate = true;
        try
        {
            Nodes.Clear();
            Strips.Clear();
            SelectedNode = null;
            SelectedStrip = null;
            _sectionId = data.SectionId;
            _sectionName = data.Name;
            _declaredTopology = draft.DeclaredTopology;
            _defaultThicknessText = data.DefaultThickness;
            _uniformThicknessText = data.UniformThickness;
            _subdivideCountText = data.SubdivisionText;
            _defaultRegionKind = data.DefaultRegion;
            _snapStepMm = data.SnapStepMm;

            foreach (JointDraft joint in joints)
            {
                var node = new EditableSectionNodeViewModel(joint.Id, 0, 0, joint.Dofs, OnItemMutated)
                {
                    XMmText = joint.X,
                    ZMmText = joint.Z
                };
                Nodes.Add(node);
            }

            foreach (PlateRowDraft plate in data.Plates)
            {
                var row = new EditableSectionStripViewModel(plate.Id, 1, 1, 1, plate.Kind, plate.RegionId, OnItemMutated)
                {
                    StartNodeIdText = plate.Start,
                    EndNodeIdText = plate.End,
                    ThicknessMmText = plate.Thickness,
                    RegionId = plate.RegionId
                };
                row.SetSubdivisions(plate.Subdivisions);
                Strips.Add(row);
            }

            RaiseBulkMetadataChanged();
            OnPropertyChanged(nameof(SubdivideCountText));
            OnPropertyChanged(nameof(DefaultRegionKind));
            OnPropertyChanged(nameof(SnapStepMm));
        }
        finally
        {
            _suppressRevalidate = false;
        }

        Revalidate(notifyParent: false, changeReason: null);
    }

    private static (JointDraft[], PlateEditorDraft) ReadDraft(CustomPlateDraft draft)
    {
        JointDraft[]? joints = JsonSerializer.Deserialize<JointDraft[]>(draft.JointRowsText);
        PlateEditorDraft? data = JsonSerializer.Deserialize<PlateEditorDraft>(draft.PlateRowsText);
        if (joints is null || data is null || data.Plates is null ||
            data.SectionId is null || data.Name is null || data.DefaultThickness is null ||
            data.UniformThickness is null || data.SubdivisionText is null ||
            !SupportedRegions.Contains(data.DefaultRegion) || !SupportedSnapSteps.Contains(data.SnapStepMm) ||
            !SupportedDeclaredTopologies.Contains(draft.DeclaredTopology) ||
            joints.Any(j => j is null || j.Id < 1 || j.X is null || j.Z is null) ||
            data.Plates.Any(p => p is null || p.Id < 1 || p.Start is null || p.End is null ||
                p.Thickness is null || p.RegionId is null || !Enum.IsDefined(p.Kind) || p.Subdivisions is < 1 or > 32) ||
            joints.Select(j => j.Id).Distinct().Count() != joints.Length ||
            data.Plates.Select(p => p.Id).Distinct().Count() != data.Plates.Length)
        {
            throw new JsonException("Invalid K1 editor draft.");
        }
        return (joints, data);
    }

    private sealed record JointDraft(int Id, string X, string Z, NodeDofFlags Dofs);

    private sealed record PlateRowDraft(
        int Id, string Start, string End, string Thickness, SectionRegionKind Kind, string RegionId, int Subdivisions);

    private sealed record PlateEditorDraft(
        string SectionId, string Name, string DefaultThickness, string UniformThickness, string SubdivisionText,
        SectionRegionKind DefaultRegion, double SnapStepMm, PlateRowDraft[] Plates);

    public void LoadFromMesh(SectionMesh mesh, string? customName = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        _suppressRevalidate = true;
        try
        {
            Nodes.Clear();
            Strips.Clear();
            _selectedNode = null;
            _selectedStrip = null;

            _sectionId = $"{mesh.SectionId}-custom";
            _sectionName = string.IsNullOrWhiteSpace(customName) ? $"{mesh.SectionId} (Custom)" : customName.Trim();
            _declaredTopology = mesh.TopologyKind;

            foreach (SectionNode n in mesh.Nodes)
            {
                Nodes.Add(new EditableSectionNodeViewModel(n.Id, n.XMm, n.ZMm, n.DofFlags, OnItemMutated));
            }

            foreach (SectionStrip s in mesh.Strips)
            {
                Strips.Add(new EditableSectionStripViewModel(
                    s.Id,
                    s.StartNodeId,
                    s.EndNodeId,
                    s.ThicknessMm,
                    s.RegionKind,
                    s.RegionId,
                    OnItemMutated));
            }

            if (mesh.Strips.Count > 0)
            {
                _defaultThicknessText = EditorInputParsing.FormatNumber(mesh.Strips[0].ThicknessMm);
                _uniformThicknessText = _defaultThicknessText;
            }

            RaiseBulkMetadataChanged();
        }
        finally
        {
            _suppressRevalidate = false;
        }

        Revalidate(notifyParent: true, changeReason: $"Copied mesh '{mesh.SectionId}' into custom section editor.");
    }

    public void LoadOpenChannelStarter()
        => LoadOpenChannelStarterCore(notifyParent: true, changeReason: "Loaded Custom Open Lipped Channel starter.");

    public void LoadClosedBoxStarter()
    {
        LoadStarter(
            id: "sec-custom-box150x100",
            name: "Custom Closed Box 150x100 t=3.0",
            declaredTopology: SectionTopologyKind.ClosedSingleLoop,
            thicknessMm: 3.0,
            nodes:
            [
                (1, 0.0, 0.0),
                (2, 50.0, 0.0),
                (3, 100.0, 0.0),
                (4, 100.0, 75.0),
                (5, 100.0, 150.0),
                (6, 50.0, 150.0),
                (7, 0.0, 150.0),
                (8, 0.0, 75.0)
            ],
            strips:
            [
                (1, 1, 2, SectionRegionKind.Flange, "bottom-flange"),
                (2, 2, 3, SectionRegionKind.Flange, "bottom-flange"),
                (3, 3, 4, SectionRegionKind.Web, "right-web"),
                (4, 4, 5, SectionRegionKind.Web, "right-web"),
                (5, 5, 6, SectionRegionKind.Flange, "top-flange"),
                (6, 6, 7, SectionRegionKind.Flange, "top-flange"),
                (7, 7, 8, SectionRegionKind.Web, "left-web"),
                (8, 8, 1, SectionRegionKind.Web, "left-web")
            ],
            notifyParent: true,
            changeReason: "Loaded Custom Closed Box starter.");
    }

    public void LoadZSectionStarter()
    {
        LoadStarter(
            id: "sec-custom-z180",
            name: "Custom Open Z-Section 180x65x20 t=2.0",
            declaredTopology: SectionTopologyKind.Open,
            thicknessMm: 2.0,
            nodes:
            [
                (1, -65.0, 20.0),
                (2, -65.0, 0.0),
                (3, -32.5, 0.0),
                (4, 0.0, 0.0),
                (5, 0.0, 60.0),
                (6, 0.0, 120.0),
                (7, 0.0, 180.0),
                (8, 32.5, 180.0),
                (9, 65.0, 180.0),
                (10, 65.0, 160.0)
            ],
            strips:
            [
                (1, 1, 2, SectionRegionKind.Lip, "bottom-lip"),
                (2, 2, 3, SectionRegionKind.Flange, "bottom-flange"),
                (3, 3, 4, SectionRegionKind.Flange, "bottom-flange"),
                (4, 4, 5, SectionRegionKind.Web, "web"),
                (5, 5, 6, SectionRegionKind.Web, "web"),
                (6, 6, 7, SectionRegionKind.Web, "web"),
                (7, 7, 8, SectionRegionKind.Flange, "top-flange"),
                (8, 8, 9, SectionRegionKind.Flange, "top-flange"),
                (9, 9, 10, SectionRegionKind.Lip, "top-lip")
            ],
            notifyParent: true,
            changeReason: "Loaded Custom Open Z-Section starter.");
    }

    public void LoadHatSectionStarter()
    {
        LoadStarter(
            id: "sec-custom-hat120",
            name: "Custom Open Hat/Omega 120x80x30 t=2.0",
            declaredTopology: SectionTopologyKind.Open,
            thicknessMm: 2.0,
            nodes:
            [
                (1, -70.0, 0.0),
                (2, -40.0, 0.0),
                (3, -40.0, 60.0),
                (4, -40.0, 120.0),
                (5, 0.0, 120.0),
                (6, 40.0, 120.0),
                (7, 40.0, 60.0),
                (8, 40.0, 0.0),
                (9, 70.0, 0.0)
            ],
            strips:
            [
                (1, 1, 2, SectionRegionKind.Lip, "left-brim"),
                (2, 2, 3, SectionRegionKind.Web, "left-web"),
                (3, 3, 4, SectionRegionKind.Web, "left-web"),
                (4, 4, 5, SectionRegionKind.Flange, "top-flange"),
                (5, 5, 6, SectionRegionKind.Flange, "top-flange"),
                (6, 6, 7, SectionRegionKind.Web, "right-web"),
                (7, 7, 8, SectionRegionKind.Web, "right-web"),
                (8, 8, 9, SectionRegionKind.Lip, "right-brim")
            ],
            notifyParent: true,
            changeReason: "Loaded Custom Open Hat/Omega starter.");
    }

    public void LoadInvalidIntersectionDemo()
    {
        LoadStarter(
            id: "sec-custom-invalid-demo",
            name: "Invalid Geometry Diagnostic Demo (Self-Intersecting)",
            declaredTopology: SectionTopologyKind.ClosedSingleLoop,
            thicknessMm: 2.5,
            nodes:
            [
                (1, 0.0, 0.0),
                (2, 100.0, 100.0),
                (3, 100.0, 0.0),
                (4, 0.0, 100.0)
            ],
            strips:
            [
                (1, 1, 2, SectionRegionKind.Web, "diag-1"),
                (2, 2, 3, SectionRegionKind.Flange, "side-1"),
                (3, 3, 4, SectionRegionKind.Web, "diag-2")
            ],
            notifyParent: true,
            changeReason: "Loaded invalid self-intersecting diagnostic demo.");
    }

    private void LoadOpenChannelStarterCore(bool notifyParent, string? changeReason)
    {
        LoadStarter(
            id: "sec-custom-c160",
            name: "Custom Lipped Channel 160x60x20 t=2.0",
            declaredTopology: SectionTopologyKind.Open,
            thicknessMm: 2.0,
            nodes:
            [
                (1, 60.0, 20.0),
                (2, 60.0, 0.0),
                (3, 30.0, 0.0),
                (4, 0.0, 0.0),
                (5, 0.0, 40.0),
                (6, 0.0, 80.0),
                (7, 0.0, 120.0),
                (8, 0.0, 160.0),
                (9, 30.0, 160.0),
                (10, 60.0, 160.0),
                (11, 60.0, 140.0)
            ],
            strips:
            [
                (1, 1, 2, SectionRegionKind.Lip, "bottom-lip"),
                (2, 2, 3, SectionRegionKind.Flange, "bottom-flange"),
                (3, 3, 4, SectionRegionKind.Flange, "bottom-flange"),
                (4, 4, 5, SectionRegionKind.Web, "web"),
                (5, 5, 6, SectionRegionKind.Web, "web"),
                (6, 6, 7, SectionRegionKind.Web, "web"),
                (7, 7, 8, SectionRegionKind.Web, "web"),
                (8, 8, 9, SectionRegionKind.Flange, "top-flange"),
                (9, 9, 10, SectionRegionKind.Flange, "top-flange"),
                (10, 10, 11, SectionRegionKind.Lip, "top-lip")
            ],
            notifyParent: notifyParent,
            changeReason: changeReason);
    }

    private void LoadStarter(
        string id,
        string name,
        SectionTopologyKind declaredTopology,
        double thicknessMm,
        IReadOnlyList<(int Id, double X, double Z)> nodes,
        IReadOnlyList<(int Id, int Start, int End, SectionRegionKind Kind, string RegionId)> strips,
        bool notifyParent,
        string? changeReason)
    {
        _suppressRevalidate = true;
        try
        {
            Nodes.Clear();
            Strips.Clear();
            _selectedNode = null;
            _selectedStrip = null;

            _sectionId = id;
            _sectionName = name;
            _declaredTopology = declaredTopology;
            _defaultThicknessText = EditorInputParsing.FormatNumber(thicknessMm);
            _uniformThicknessText = _defaultThicknessText;

            foreach ((int nid, double x, double z) in nodes)
            {
                Nodes.Add(new EditableSectionNodeViewModel(nid, x, z, NodeDofFlags.AllFree, OnItemMutated));
            }

            foreach ((int sid, int u, int v, SectionRegionKind kind, string regionId) in strips)
            {
                Strips.Add(new EditableSectionStripViewModel(sid, u, v, thicknessMm, kind, regionId, OnItemMutated));
            }

            RaiseBulkMetadataChanged();
        }
        finally
        {
            _suppressRevalidate = false;
        }

        Revalidate(notifyParent, changeReason);
    }

    private void AddNodeOffset()
    {
        double x = 0.0;
        double z = 0.0;
        if (Nodes.Count > 0)
        {
            EditableSectionNodeViewModel last = Nodes[^1];
            if (EditorInputParsing.TryParseFiniteDouble(last.XMmText, "X", out double lx, out _)) x = lx + 25.0;
            if (EditorInputParsing.TryParseFiniteDouble(last.ZMmText, "Z", out double lz, out _)) z = lz;
        }

        AddNodeAt(x, z);
    }

    private void RemoveSelectedNode()
    {
        if (SelectedNode is not null)
        {
            DeleteNodeById(SelectedNode.NodeId);
        }
    }

    private void AddStripFromLatestNodes()
    {
        if (Nodes.Count < 2)
        {
            return;
        }

        int startId = Nodes[^2].NodeId;
        int endId = Nodes[^1].NodeId;
        AddStripBetween(startId, endId);
    }

    private void RemoveSelectedStrip()
    {
        if (SelectedStrip is not null)
        {
            DeleteStripById(SelectedStrip.StripId);
        }
    }

    private void SubdivideSelectedStrip()
    {
        if (SelectedStrip is { } plate &&
            EditorInputParsing.TryParseIntInRange(_subdivideCountText, "Subdivisions", 1, 32, out int segments, out _))
        {
            plate.SetSubdivisions(segments);
        }
    }

    private void CloseOpenLoop()
    {
        if (Nodes.Count < 3)
        {
            return;
        }

        int firstId = Nodes[0].NodeId;
        int lastId = Nodes[^1].NodeId;
        bool exists = Strips.Any(s =>
            (s.StartNodeIdText.Trim() == lastId.ToString(CultureInfo.InvariantCulture) && s.EndNodeIdText.Trim() == firstId.ToString(CultureInfo.InvariantCulture)) ||
            (s.StartNodeIdText.Trim() == firstId.ToString(CultureInfo.InvariantCulture) && s.EndNodeIdText.Trim() == lastId.ToString(CultureInfo.InvariantCulture)));
        if (exists)
        {
            return;
        }

        _declaredTopology = SectionTopologyKind.ClosedSingleLoop;
        OnPropertyChanged(nameof(DeclaredTopology));
        AddStripBetween(lastId, firstId);
    }

    private void ApplyUniformThickness()
    {
        if (!EditorInputParsing.TryParsePositiveDouble(_uniformThicknessText, "Uniform thickness t", "mm", out double t, out Diagnostic? error))
        {
            if (error is not null)
            {
                _diagnostics = [.. _diagnostics, error];
                OnPropertyChanged(nameof(Diagnostics));
            }

            return;
        }

        _suppressRevalidate = true;
        try
        {
            _defaultThicknessText = EditorInputParsing.FormatNumber(t);
            OnPropertyChanged(nameof(DefaultThicknessText));
            foreach (EditableSectionStripViewModel strip in Strips)
            {
                strip.SetThicknessSilently(t);
            }
        }
        finally
        {
            _suppressRevalidate = false;
        }

        Revalidate(notifyParent: true, changeReason: $"Applied uniform thickness t = {t:F2} mm to all custom strips.");
    }

    private void ClearAllGeometry()
    {
        _suppressRevalidate = true;
        try
        {
            Nodes.Clear();
            Strips.Clear();
            _selectedNode = null;
            _selectedStrip = null;
            OnPropertyChanged(nameof(SelectedNode));
            OnPropertyChanged(nameof(SelectedStrip));
        }
        finally
        {
            _suppressRevalidate = false;
        }

        RemoveSelectedNodeCommand.RaiseCanExecuteChanged();
        RemoveSelectedStripCommand.RaiseCanExecuteChanged();
        SubdivideSelectedStripCommand.RaiseCanExecuteChanged();
        CloseLoopCommand.RaiseCanExecuteChanged();
        Revalidate(notifyParent: true, changeReason: "Cleared custom section nodes and strips.");
    }

    private void OnItemMutated(string reason)
    {
        if (_suppressRevalidate)
        {
            return;
        }

        Revalidate(notifyParent: true, changeReason: reason);
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CustomMeshSummary));
    }

    private void RaiseBulkMetadataChanged()
    {
        OnPropertyChanged(nameof(SectionId));
        OnPropertyChanged(nameof(SectionName));
        OnPropertyChanged(nameof(DeclaredTopology));
        OnPropertyChanged(nameof(DefaultThicknessText));
        OnPropertyChanged(nameof(UniformThicknessText));
        OnPropertyChanged(nameof(SelectedNode));
        OnPropertyChanged(nameof(SelectedStrip));
        RemoveSelectedNodeCommand.RaiseCanExecuteChanged();
        RemoveSelectedStripCommand.RaiseCanExecuteChanged();
        SubdivideSelectedStripCommand.RaiseCanExecuteChanged();
        CloseLoopCommand.RaiseCanExecuteChanged();
    }

    private void Revalidate(bool notifyParent, string? changeReason)
    {
        var diagnostics = new List<Diagnostic>();
        var errorNodeIds = new HashSet<int>();
        var errorStripIds = new HashSet<int>();

        if (string.IsNullOrWhiteSpace(_sectionId))
        {
            diagnostics.Add(Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Custom section ID must be non-empty."));
        }

        if (string.IsNullOrWhiteSpace(_sectionName))
        {
            diagnostics.Add(Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Custom section name must be non-empty."));
        }

        var parsedNodes = new List<SectionNode>(Nodes.Count);
        var nodeCoords = new Dictionary<int, (double X, double Z)>(Nodes.Count);
        foreach (EditableSectionNodeViewModel row in Nodes)
        {
            bool xOk = EditorInputParsing.TryParseFiniteDouble(row.XMmText, $"Node N{row.NodeId} X", out double xMm, out Diagnostic? xErr);
            bool zOk = EditorInputParsing.TryParseFiniteDouble(row.ZMmText, $"Node N{row.NodeId} Z", out double zMm, out Diagnostic? zErr);
            if (!xOk && xErr is not null)
            {
                diagnostics.Add(xErr with { EntityId = row.NodeId.ToString(CultureInfo.InvariantCulture) });
                errorNodeIds.Add(row.NodeId);
            }

            if (!zOk && zErr is not null)
            {
                diagnostics.Add(zErr with { EntityId = row.NodeId.ToString(CultureInfo.InvariantCulture) });
                errorNodeIds.Add(row.NodeId);
            }

            if (xOk && zOk)
            {
                parsedNodes.Add(new SectionNode(row.NodeId, xMm, zMm, row.DofFlags));
                nodeCoords[row.NodeId] = (xMm, zMm);
            }
        }

        var plates = new List<SectionPlate>(Strips.Count);
        foreach (EditableSectionStripViewModel row in Strips)
        {
            bool uOk = EditorInputParsing.TryParseIntInRange(row.StartNodeIdText, $"Strip S{row.StripId} Start Node", 1, int.MaxValue, out int uId, out Diagnostic? uErr);
            bool vOk = EditorInputParsing.TryParseIntInRange(row.EndNodeIdText, $"Strip S{row.StripId} End Node", 1, int.MaxValue, out int vId, out Diagnostic? vErr);
            bool tOk = EditorInputParsing.TryParsePositiveDouble(row.ThicknessMmText, $"Strip S{row.StripId} Thickness t", CanonicalUnits.Length, out double tMm, out Diagnostic? tErr);

            if (!uOk && uErr is not null)
            {
                diagnostics.Add(uErr with { EntityId = row.StripId.ToString(CultureInfo.InvariantCulture) });
                errorStripIds.Add(row.StripId);
            }

            if (!vOk && vErr is not null)
            {
                diagnostics.Add(vErr with { EntityId = row.StripId.ToString(CultureInfo.InvariantCulture) });
                errorStripIds.Add(row.StripId);
            }

            if (!tOk && tErr is not null)
            {
                diagnostics.Add(tErr with { EntityId = row.StripId.ToString(CultureInfo.InvariantCulture) });
                errorStripIds.Add(row.StripId);
            }

            if (uOk && vOk && nodeCoords.TryGetValue(uId, out (double X, double Z) a) && nodeCoords.TryGetValue(vId, out (double X, double Z) b))
            {
                row.UpdateComputedLength(double.Hypot(b.X - a.X, b.Z - a.Z));
            }
            else
            {
                row.UpdateComputedLength(null);
            }

            if (uOk && vOk && tOk)
            {
                string regionId = string.IsNullOrWhiteSpace(row.RegionId)
                    ? $"strip-{row.StripId}"
                    : row.RegionId.Trim();
                plates.Add(new SectionPlate(row.StripId, uId, vId, tMm, _materialId, row.Subdivisions)
                {
                    RegionId = regionId,
                    RegionKind = row.RegionKind
                });
            }
        }

        SectionDefinition? definition = null;
        SectionMesh? mesh = null;
        SectionMeshTopologyReport? report = null;

        if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            var layout = new CustomPlateLayout(parsedNodes, plates, _declaredTopology);
            definition = SectionDefinition.FromCustomPlates(_sectionId.Trim(), _sectionName.Trim(), layout);
            OperationResult<SectionMesh> built = _modelingPort.BuildMesh(definition);
            diagnostics.AddRange(built.Diagnostics);
            MarkEntitiesFromCoreDiagnostics(built.Diagnostics, errorNodeIds, errorStripIds);
            if (built.IsSuccess && built.Value is { } valid)
            {
                mesh = valid;
                report = _modelingPort.AnalyzeTopology(mesh.Nodes, mesh.Strips, _declaredTopology);
            }
        }

        foreach (EditableSectionNodeViewModel node in Nodes)
        {
            node.HasDiagnosticError = errorNodeIds.Contains(node.NodeId);
        }

        foreach (EditableSectionStripViewModel strip in Strips)
        {
            strip.HasDiagnosticError = errorStripIds.Contains(strip.StripId);
        }

        _validatedSectionDefinition = mesh is not null ? definition : null;
        _builtMesh = mesh;
        _topologyReport = report;
        _diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        RebuildCanvasDraftLists();

        OnPropertyChanged(nameof(ValidatedSectionDefinition));
        OnPropertyChanged(nameof(BuiltMesh));
        OnPropertyChanged(nameof(TopologyReport));
        OnPropertyChanged(nameof(Diagnostics));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(CustomMeshSummary));

        if (notifyParent)
        {
            InputChanged?.Invoke(this, changeReason ?? string.Empty);
        }
    }

    private void RebuildCanvasDraftLists()
    {
        var nodes = new List<SectionCanvasDraftNode>(Nodes.Count);
        foreach (EditableSectionNodeViewModel n in Nodes)
        {
            if (EditorInputParsing.TryParseFiniteDouble(n.XMmText, "X", out double x, out _) &&
                EditorInputParsing.TryParseFiniteDouble(n.ZMmText, "Z", out double z, out _))
            {
                nodes.Add(new SectionCanvasDraftNode(n.NodeId, x, z, n.DofFlags, n.IsSelected, n.HasDiagnosticError));
            }
        }

        var strips = new List<SectionCanvasDraftStrip>(Strips.Count);
        foreach (EditableSectionStripViewModel s in Strips)
        {
            if (int.TryParse(s.StartNodeIdText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int u) &&
                int.TryParse(s.EndNodeIdText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
            {
                double t = EditorInputParsing.TryParsePositiveDouble(s.ThicknessMmText, "t", "mm", out double parsedT, out _)
                    ? parsedT
                    : 2.0;
                strips.Add(new SectionCanvasDraftStrip(s.StripId, u, v, t, s.RegionKind, s.RegionId, s.IsSelected, s.HasDiagnosticError));
            }
        }

        _draftNodes = Array.AsReadOnly(nodes.ToArray());
        _draftStrips = Array.AsReadOnly(strips.ToArray());
        OnPropertyChanged(nameof(DraftNodes));
        OnPropertyChanged(nameof(DraftStrips));
    }

    private static void MarkEntitiesFromCoreDiagnostics(
        IReadOnlyList<Diagnostic> diagnostics,
        HashSet<int> errorNodeIds,
        HashSet<int> errorStripIds)
    {
        foreach (Diagnostic d in diagnostics)
        {
            if (d.Severity != DiagnosticSeverity.Error || string.IsNullOrWhiteSpace(d.EntityId))
            {
                continue;
            }

            string[] parts = d.EntityId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            bool isNodeCode = d.Code is GeometryDiagnosticCodes.CoincidentNodes
                or GeometryDiagnosticCodes.IsolatedNode
                or "MESH_DUPLICATE_NODE_ID";

            foreach (string part in parts)
            {
                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                {
                    continue;
                }

                if (isNodeCode)
                {
                    errorNodeIds.Add(id);
                }
                else
                {
                    errorStripIds.Add(id);
                }
            }
        }
    }
}
