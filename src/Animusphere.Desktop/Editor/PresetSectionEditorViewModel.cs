using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Desktop.Editor;

// Keep the option identity stable across language changes. Avalonia snapshots
// the selected ComboBoxItem content when it is a string.
public sealed class ClosedPresetOption(EditorLabels labels, string key) : ObservableEditorObject
{
    public string Title => labels.Text(key);
    internal void Refresh() => OnPropertyChanged(nameof(Title));
}

/// <summary>
/// Preset geometry and mesh subdivision editor.
/// Delegates midline geometry generation and topological validation directly to <see cref="SectionMeshBuilder"/>.
/// Does not provide a general manual node-strip editor.
/// </summary>
public sealed class PresetSectionEditorViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<PresetSectionKind> SupportedPresets = Array.AsReadOnly([
        PresetSectionKind.RoundedCornerSquareTube,
        PresetSectionKind.RectangularTube,
        PresetSectionKind.RegularOctagonalTube,
        PresetSectionKind.ChamferedOctagonalTube,
        PresetSectionKind.Channel,
        PresetSectionKind.LippedChannel
    ]);

    private static readonly IReadOnlyList<PresetSectionKind> SupportedOpenPresets = Array.AsReadOnly([
        PresetSectionKind.Channel,
        PresetSectionKind.LippedChannel
    ]);

    private static readonly System.Collections.ObjectModel.ReadOnlyCollection<PresetSectionKind> SupportedClosedPresets = Array.AsReadOnly([
        PresetSectionKind.RoundedCornerSquareTube,
        PresetSectionKind.RectangularTube,
        PresetSectionKind.RegularOctagonalTube,
        PresetSectionKind.ChamferedOctagonalTube
    ]);

    private static readonly IReadOnlyList<CornerRadiusBasis> SupportedCornerBases = Array.AsReadOnly([
        CornerRadiusBasis.OuterRadius,
        CornerRadiusBasis.MidlineRadius
    ]);

    private static readonly IReadOnlyList<LengthDisplayUnit> SupportedLengthUnits = Array.AsReadOnly([
        LengthDisplayUnit.Millimeter,
        LengthDisplayUnit.Meter
    ]);

    private readonly EditorLabels _labels;
    private string _sectionId = "sec-st170-t40";
    private string _sectionName = "ST170x170x4.0 R40";
    private string _materialId = "steel-default";
    private PresetSectionKind _selectedPreset = PresetSectionKind.RoundedCornerSquareTube;
    private LengthDisplayUnit _lengthUnit = LengthDisplayUnit.Millimeter;

    // Shared / preset-specific dimension text fields (in active LengthUnit)
    private string _primaryHeightOrSideText = "170";
    private string _secondaryWidthText = "100";
    private string _chamferXText = "35";
    private string _chamferYText = "30";
    private string _rotationDegreesText = "0";
    private bool _linkRegularDimensions;
    private string _lipLengthText = "20";
    private string _thicknessText = "4";
    private string _cornerRadiusText = "40";
    private CornerRadiusBasis _cornerRadiusBasis = CornerRadiusBasis.OuterRadius;

    // Discretization controls
    private string _straightSubdivisionsText = "6";
    private string _cornerSubdivisionsText = "6";
    private int _termCount = 1;
    private MeshDensityRecommendations _choices;
    private IReadOnlyDictionary<string, int>? _regionSubdivisions;

    // ST170 integer tenth-mm thickness index (20..60 => 2.0..6.0 mm)
    private string _st170ThicknessTenthsText = "40";

    private SectionDefinition? _validatedSectionDefinition;
    private SectionMesh? _builtMesh;
    private SectionMeshTopologyReport? _topologyReport;
    private IReadOnlyList<Diagnostic> _diagnostics = [];
    private bool _suppressChangeNotification;

    public PresetSectionEditorViewModel(EditorLabels? labels = null)
    {
        _labels = labels ?? new EditorLabels();
        ClosedOptions = SupportedClosedPresets.Select(kind => new ClosedPresetOption(_labels, kind switch
        {
            PresetSectionKind.RoundedCornerSquareTube => EditorKeys.SectionRoundedSquareTube,
            PresetSectionKind.RectangularTube => EditorKeys.SectionRectangularTube,
            PresetSectionKind.RegularOctagonalTube => EditorKeys.OctagonRegular,
            PresetSectionKind.ChamferedOctagonalTube => EditorKeys.OctagonChamfered,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        })).ToArray();
        _labels.PropertyChanged += OnLabelsChanged;
        FlatUpCommand = new EditorRelayCommand(() => RotationDegreesText = "0");
        VertexUpCommand = new EditorRelayCommand(() => RotationDegreesText = "22.5");
        ApplySt170Command = new EditorRelayCommand(ApplySt170FromIndexField);
        ApplyCoarseMeshCommand = DensityCommand(() => _choices.Coarse);
        ApplyStandardMeshCommand = DensityCommand(() => _choices.Standard);
        ApplyFineMeshCommand = DensityCommand(() => _choices.Fine);
        Revalidate(notifyParent: false, changeReason: null);
    }

    public event EventHandler<string>? InputChanged;

    public IReadOnlyList<PresetSectionKind> AvailablePresets => SupportedPresets;

    public IReadOnlyList<PresetSectionKind> AvailableOpenPresets => SupportedOpenPresets;

    public IReadOnlyList<PresetSectionKind> AvailableClosedPresets => SupportedClosedPresets;

    public bool IsClosedPreset => SupportedClosedPresets.Contains(_selectedPreset);

    public IReadOnlyList<ClosedPresetOption> ClosedOptions { get; }

    public int ClosedPresetIndex
    {
        get => SupportedClosedPresets.IndexOf(_selectedPreset);
        set
        {
            if (value >= 0 && value < SupportedClosedPresets.Count)
                SelectedPreset = SupportedClosedPresets[value];
        }
    }

    public bool IsChamfered => _selectedPreset == PresetSectionKind.ChamferedOctagonalTube;
    public bool IsOctagon => IsChamfered || _selectedPreset == PresetSectionKind.RegularOctagonalTube;
    public bool HasRegularGeometry => IsOctagon && (!IsChamfered || LinkRegularDimensions);
    public EditorRelayCommand FlatUpCommand { get; }
    public EditorRelayCommand VertexUpCommand { get; }

    public string CornerRadiusLabel => IsOctagon ? _labels.Text(EditorKeys.OctagonRadius) : _labels.SectionCornerRadius;

    public string OctagonDimensions => _validatedSectionDefinition?.PresetParameters switch
    {
        RegularOctagonalTubeSectionParameters p => FormattableString.Invariant(
            $"D {p.OuterAcrossFlatsMm:G6} · t {p.ThicknessMm:G6} · Ro {p.OuterCornerRadiusMm:G6} mm · θ {p.RotationDegrees:G6}°"),
        ChamferedOctagonalTubeSectionParameters p => FormattableString.Invariant(
            $"B×H {p.OuterWidthMm:G6}×{p.OuterHeightMm:G6} · Cx×Cy {p.ChamferXMm:G6}×{p.ChamferYMm:G6} · t {p.ThicknessMm:G6} · Ro {p.OuterCornerRadiusMm:G6} mm · θ {p.RotationDegrees:G6}°"),
        _ => string.Empty
    };

    public string OctagonAreaSummary
    {
        get
        {
            if (_validatedSectionDefinition?.PresetParameters is not OctagonalTubeSectionParameters p ||
                _topologyReport is null)
                return string.Empty;

            double area = p.AnalyticAreaMm2;
            double meshArea = p.ThicknessMm * _topologyReport.TotalMidlineLengthMm;
            return _labels.Format(EditorKeys.OctagonArea, area, meshArea, 100 * (meshArea - area) / area);
        }
    }

    public bool LinkRegularDimensions
    {
        get => _linkRegularDimensions;
        set
        {
            if (SetProperty(ref _linkRegularDimensions, IsChamfered && value))
            {
                RaisePresetVisibilityProperties();
                Revalidate(true, "Regular dimension link changed.");
            }
        }
    }

    public string ChamferXText
    {
        get => _chamferXText;
        set
        {
            if (SetProperty(ref _chamferXText, value ?? string.Empty))
                Revalidate(true, "Horizontal chamfer changed.");
        }
    }

    public string ChamferYText
    {
        get => _chamferYText;
        set
        {
            if (SetProperty(ref _chamferYText, value ?? string.Empty))
                Revalidate(true, "Vertical chamfer changed.");
        }
    }

    public string RotationDegreesText
    {
        get => _rotationDegreesText;
        set
        {
            if (SetProperty(ref _rotationDegreesText, value ?? string.Empty))
                Revalidate(true, "Section rotation changed.");
        }
    }

    internal void NotifyExternalSectionDraftModified(string reason)
    {
        if (!_suppressChangeNotification)
        {
            InputChanged?.Invoke(this, reason);
        }
    }

    public IReadOnlyList<CornerRadiusBasis> AvailableCornerRadiusBases => SupportedCornerBases;

    public IReadOnlyList<LengthDisplayUnit> AvailableLengthUnits => SupportedLengthUnits;

    public EditorRelayCommand ApplySt170Command { get; }

    public EditorRelayCommand ApplyCoarseMeshCommand { get; }

    public EditorRelayCommand ApplyStandardMeshCommand { get; }

    public EditorRelayCommand ApplyFineMeshCommand { get; }

    public string PresetOnlyNotice => _labels.Text(EditorKeys.NoticePresetOnly);

    public string St170AssumptionNotice => _labels.Text(EditorKeys.NoticeSt170);

    public string MeshConvergenceNotice => _labels.Text(EditorKeys.NoticeMeshConvergence);

    public bool IsCustomSectionEditorAvailable => false;

    public string SectionId
    {
        get => _sectionId;
        set
        {
            if (SetProperty(ref _sectionId, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Section ID changed.");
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
                Revalidate(notifyParent: true, changeReason: "Section name changed.");
            }
        }
    }

    public PresetSectionKind SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (_selectedPreset == value)
            {
                return;
            }

            _selectedPreset = value;
            ApplyPresetDefaults(value);
            RaisePresetVisibilityProperties();
            Revalidate(notifyParent: true, changeReason: $"Preset section type switched to {value}.");
        }
    }

    public LengthDisplayUnit LengthUnit
    {
        get => _lengthUnit;
        set
        {
            if (_lengthUnit == value)
            {
                return;
            }

            LengthDisplayUnit previousUnit = _lengthUnit;
            _lengthUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LengthUnitSymbol));

            _suppressChangeNotification = true;
            try
            {
                ConvertLengthField(ref _primaryHeightOrSideText, previousUnit, value, nameof(PrimaryHeightOrSideText));
                ConvertLengthField(ref _secondaryWidthText, previousUnit, value, nameof(SecondaryWidthText));
                ConvertLengthField(ref _chamferXText, previousUnit, value, nameof(ChamferXText));
                ConvertLengthField(ref _chamferYText, previousUnit, value, nameof(ChamferYText));
                ConvertLengthField(ref _lipLengthText, previousUnit, value, nameof(LipLengthText));
                ConvertLengthField(ref _thicknessText, previousUnit, value, nameof(ThicknessText));
                ConvertLengthField(ref _cornerRadiusText, previousUnit, value, nameof(CornerRadiusText));
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            Revalidate(notifyParent: true, changeReason: null);
        }
    }

    public string LengthUnitSymbol => EditorUnitConverter.GetSymbol(_lengthUnit);

    public string PrimaryDimensionLabel => _selectedPreset switch
    {
        PresetSectionKind.RegularOctagonalTube => _labels.Text(EditorKeys.OctagonAcrossFlats),
        PresetSectionKind.Channel => _labels.Text(EditorKeys.SectionDimOuterDepthH),
        PresetSectionKind.LippedChannel => _labels.Text(EditorKeys.SectionDimOuterDepthH),
        PresetSectionKind.RectangularTube => _labels.Text(EditorKeys.SectionDimOuterHeightH),
        PresetSectionKind.RoundedCornerSquareTube => _labels.Text(EditorKeys.SectionDimOuterSideB),
        _ => _labels.Text(EditorKeys.SectionDimOuterHeightH)
    };

    public string SecondaryDimensionLabel => _selectedPreset switch
    {
        PresetSectionKind.Channel => _labels.Text(EditorKeys.SectionDimOuterFlangeB),
        PresetSectionKind.LippedChannel => _labels.Text(EditorKeys.SectionDimOuterFlangeB),
        PresetSectionKind.RectangularTube => _labels.Text(EditorKeys.SectionDimOuterWidthB),
        _ => _labels.Text(EditorKeys.SectionDimOuterWidthB)
    };

    public bool ShowSecondaryWidth => _selectedPreset is not
        (PresetSectionKind.RoundedCornerSquareTube or PresetSectionKind.RegularOctagonalTube);

    public bool ShowLipLength => _selectedPreset == PresetSectionKind.LippedChannel;

    public bool ShowCornerRadiusBasis =>
        _selectedPreset is PresetSectionKind.RectangularTube or PresetSectionKind.RoundedCornerSquareTube;

    public bool ShowSt170Helper => _selectedPreset == PresetSectionKind.RoundedCornerSquareTube;

    public string PrimaryHeightOrSideText
    {
        get => _primaryHeightOrSideText;
        set
        {
            if (SetProperty(ref _primaryHeightOrSideText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: $"{PrimaryDimensionLabel} changed.");
            }
        }
    }

    public string SecondaryWidthText
    {
        get => _secondaryWidthText;
        set
        {
            if (SetProperty(ref _secondaryWidthText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: $"{SecondaryDimensionLabel} changed.");
            }
        }
    }

    public string LipLengthText
    {
        get => _lipLengthText;
        set
        {
            if (SetProperty(ref _lipLengthText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Outer lip length D changed.");
            }
        }
    }

    public string ThicknessText
    {
        get => _thicknessText;
        set
        {
            if (SetProperty(ref _thicknessText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Wall thickness t changed.");
            }
        }
    }

    public string CornerRadiusText
    {
        get => _cornerRadiusText;
        set
        {
            if (SetProperty(ref _cornerRadiusText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Corner radius R changed.");
            }
        }
    }

    public CornerRadiusBasis CornerRadiusBasis
    {
        get => _cornerRadiusBasis;
        set
        {
            if (SetProperty(ref _cornerRadiusBasis, value))
            {
                Revalidate(notifyParent: true, changeReason: $"Corner radius basis changed to {value}.");
            }
        }
    }

    public string StraightSubdivisionsText
    {
        get => _straightSubdivisionsText;
        set
        {
            if (SetProperty(ref _straightSubdivisionsText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Straight segment subdivisions changed.");
            }
        }
    }

    public string CornerSubdivisionsText
    {
        get => _cornerSubdivisionsText;
        set
        {
            if (SetProperty(ref _cornerSubdivisionsText, value ?? string.Empty))
            {
                Revalidate(notifyParent: true, changeReason: "Corner arc subdivisions changed.");
            }
        }
    }

    public string St170ThicknessTenthsText
    {
        get => _st170ThicknessTenthsText;
        set => SetProperty(ref _st170ThicknessTenthsText, value ?? string.Empty);
    }

    public SectionDefinition? ValidatedSectionDefinition => _validatedSectionDefinition;

    public SectionMesh? BuiltMesh => _builtMesh;

    public SectionMeshTopologyReport? TopologyReport => _topologyReport;

    internal IReadOnlyDictionary<string, int>? RegionSubdivisions => _regionSubdivisions;

    internal void ApplyRegionSubdivisions(IReadOnlyDictionary<string, int>? subdivisions, string? reason = null)
    {
        _regionSubdivisions = subdivisions is { Count: > 0 }
            ? new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(
                new Dictionary<string, int>(subdivisions, StringComparer.Ordinal))
            : null;
        Revalidate(notifyParent: true, changeReason: reason);
    }

    public bool IsValid => _builtMesh is not null && _validatedSectionDefinition is not null;

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    public string MeshPreviewSummary
    {
        get
        {
            if (_builtMesh is null || _topologyReport is null)
            {
                return _labels.Text(EditorKeys.SectionMeshUnavailable);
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

    /// <summary>
    /// Applies standardized ST170x170 R40 geometry using integer tenth-mm thickness index [20..60] (2.0..6.0 mm)
    /// via <see cref="RoundedCornerSquareTubeParameters.CreateStandardSt170"/> to avoid floating-point step drift.
    /// </summary>
    public bool ApplyStandardSt170(int thicknessTenthsMm, int? straightSubdivisions = null, int? cornerSubdivisions = null)
    {
        if (thicknessTenthsMm < 20 || thicknessTenthsMm > 60)
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.OutOfRangeValue,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                $"ST170 thickness index must be in [20, 60] (2.0 to 6.0 mm); received {thicknessTenthsMm}.",
                numericValue: thicknessTenthsMm,
                unit: CanonicalUnits.Dimensionless);
            _diagnostics = [err];
            OnPropertyChanged(nameof(Diagnostics));
            return false;
        }

        int straight = straightSubdivisions ?? (int.TryParse(_straightSubdivisionsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) && s >= 1 ? s : 6);
        int corner = cornerSubdivisions ?? (int.TryParse(_cornerSubdivisionsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c) && c >= 1 ? c : 6);

        RoundedCornerSquareTubeParameters st170 = RoundedCornerSquareTubeParameters.CreateStandardSt170(
            thicknessTenthsMm,
            _materialId,
            straight,
            corner);

        _suppressChangeNotification = true;
        try
        {
            if (_selectedPreset != PresetSectionKind.RoundedCornerSquareTube || straightSubdivisions.HasValue || cornerSubdivisions.HasValue)
            {
                _regionSubdivisions = null;
            }
            _linkRegularDimensions = false;
            _selectedPreset = PresetSectionKind.RoundedCornerSquareTube;
            _sectionId = $"sec-st170-t{thicknessTenthsMm.ToString(CultureInfo.InvariantCulture)}";
            _sectionName = $"ST170x170x{st170.ThicknessMm.ToString("F1", CultureInfo.InvariantCulture)} R40";
            _st170ThicknessTenthsText = thicknessTenthsMm.ToString(CultureInfo.InvariantCulture);
            _primaryHeightOrSideText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(st170.OuterSideLengthMm, _lengthUnit));
            _cornerRadiusText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(st170.CornerRadiusMm, _lengthUnit));
            _thicknessText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(st170.ThicknessMm, _lengthUnit));
            _cornerRadiusBasis = st170.CornerRadiusBasis;
            _straightSubdivisionsText = st170.StraightSubdivisions.ToString(CultureInfo.InvariantCulture);
            _cornerSubdivisionsText = st170.CornerSubdivisions.ToString(CultureInfo.InvariantCulture);

            OnPropertyChanged(nameof(SelectedPreset));
            OnPropertyChanged(nameof(SectionId));
            OnPropertyChanged(nameof(SectionName));
            OnPropertyChanged(nameof(St170ThicknessTenthsText));
            OnPropertyChanged(nameof(PrimaryHeightOrSideText));
            OnPropertyChanged(nameof(CornerRadiusText));
            OnPropertyChanged(nameof(ThicknessText));
            OnPropertyChanged(nameof(CornerRadiusBasis));
            OnPropertyChanged(nameof(StraightSubdivisionsText));
            OnPropertyChanged(nameof(CornerSubdivisionsText));
            RaisePresetVisibilityProperties();
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: $"Applied standardized ST170 preset (t = {st170.ThicknessMm.ToString("F1", CultureInfo.InvariantCulture)} mm).");
        return IsValid;
    }

    public Diagnostic RejectCustomSectionEditorRequest()
    {
        return Diagnostic.Create(
            EditorDiagnosticCodes.CustomSectionEditorUnavailable,
            DiagnosticSeverity.Error,
            AnalysisStage.InputValidation,
            PresetOnlyNotice);
    }

    private void ApplySt170FromIndexField()
    {
        if (!EditorInputParsing.TryParseIntInRange(_st170ThicknessTenthsText, "ST170 thickness index (0.1 mm)", 20, 60, out int index, out Diagnostic? error))
        {
            if (error is not null)
            {
                _diagnostics = [error];
                ReplaceErrors(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    [nameof(St170ThicknessTenthsText)] = [error.Reason]
                });
                OnPropertyChanged(nameof(Diagnostics));
            }

            return;
        }

        ApplyStandardSt170(index);
    }

    public string CoarseMeshLabel => MeshLabel(_labels.SectionMeshCoarse, _choices.Coarse);
    public string StandardMeshLabel => MeshLabel(_labels.SectionMeshStandard, _choices.Standard);
    public string FineMeshLabel => MeshLabel(_labels.SectionMeshFine, _choices.Fine);

    public string CoarseMeshShortLabel => MeshShortLabel(_labels.SectionMeshCoarse, _choices.Coarse);
    public string StandardMeshShortLabel => MeshShortLabel(_labels.SectionMeshStandard, _choices.Standard);
    public string FineMeshShortLabel => MeshShortLabel(_labels.SectionMeshFine, _choices.Fine);

    public string CoarseMeshDofLabel => MeshDofLabel(_choices.Coarse);
    public string StandardMeshDofLabel => MeshDofLabel(_choices.Standard);
    public string FineMeshDofLabel => MeshDofLabel(_choices.Fine);

    private string MeshLabel(string name, MeshDensity? density) => density is null
        ? $"{name} —"
        : _labels.Format(EditorKeys.MeshChoice, name, density.Straight, density.Corner, density.Order);

    private static string MeshShortLabel(string name, MeshDensity? density) => density is null
        ? $"{name} —"
        : $"{name} {density.Straight}/{density.Corner}";

    private string MeshDofLabel(MeshDensity? density) => density is null
        ? "—"
        : (_labels.K1TabGeometry == "Section"
            ? $"{density.Order} DOF"
            : $"{density.Order} 阶");

    internal MeshDensity? SuggestedDensity => _choices.Standard ?? _choices.Coarse;

    internal void SetMeshTermCount(int count)
    {
        if (_termCount == count)
            return;

        _termCount = count;
        RefreshRecommendations();
    }

    private void RefreshRecommendations()
    {
        _choices = EditorInputParsing.TryParseFiniteDouble(_cornerRadiusText, "R", out double radius, out _) &&
            (radius > 0 || (radius == 0 && !ShowSt170Helper))
            ? MeshDensityRecommendations.For(SelectedPreset, radius > 0, _termCount, DesktopEditorViewModel.MeshOrderLimit)
            : default;
        RaiseMeshLabels();
        ApplyCoarseMeshCommand.RaiseCanExecuteChanged();
        ApplyStandardMeshCommand.RaiseCanExecuteChanged();
        ApplyFineMeshCommand.RaiseCanExecuteChanged();
    }

    private void RaiseMeshLabels()
    {
        OnPropertyChanged(nameof(CoarseMeshLabel));
        OnPropertyChanged(nameof(StandardMeshLabel));
        OnPropertyChanged(nameof(FineMeshLabel));
        OnPropertyChanged(nameof(CoarseMeshShortLabel));
        OnPropertyChanged(nameof(StandardMeshShortLabel));
        OnPropertyChanged(nameof(FineMeshShortLabel));
        OnPropertyChanged(nameof(CoarseMeshDofLabel));
        OnPropertyChanged(nameof(StandardMeshDofLabel));
        OnPropertyChanged(nameof(FineMeshDofLabel));
    }

    private EditorRelayCommand DensityCommand(Func<MeshDensity?> getChoice) =>
        new(() => ApplyMeshDensityPreset(getChoice()!), () => getChoice() is not null);

    private void ApplyMeshDensityPreset(MeshDensity choice)
    {
        var (straightSubdivisions, effectiveCorner, _) = choice;

        _suppressChangeNotification = true;
        try
        {
            _regionSubdivisions = null;
            _straightSubdivisionsText = straightSubdivisions.ToString(CultureInfo.InvariantCulture);
            _cornerSubdivisionsText = effectiveCorner.ToString(CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(StraightSubdivisionsText));
            OnPropertyChanged(nameof(CornerSubdivisionsText));
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: $"Applied preset mesh discretization ({straightSubdivisions} straight / {effectiveCorner} corner).");
    }

    private void ApplyPresetDefaults(PresetSectionKind preset)
    {
        _suppressChangeNotification = true;
        try
        {
            _regionSubdivisions = null;
            _linkRegularDimensions = false;
            switch (preset)
            {
                case PresetSectionKind.Channel:
                    _sectionId = "sec-channel-default";
                    _sectionName = "Channel C200x75x2.5";
                    _primaryHeightOrSideText = FormatFromMm(200.0);
                    _secondaryWidthText = FormatFromMm(75.0);
                    _thicknessText = FormatFromMm(2.5);
                    _cornerRadiusText = FormatFromMm(0.0);
                    _straightSubdivisionsText = "4";
                    _cornerSubdivisionsText = "0";
                    break;

                case PresetSectionKind.LippedChannel:
                    _sectionId = "sec-lipped-channel-default";
                    _sectionName = "Lipped Channel C200x75x20x2.5";
                    _primaryHeightOrSideText = FormatFromMm(200.0);
                    _secondaryWidthText = FormatFromMm(75.0);
                    _lipLengthText = FormatFromMm(20.0);
                    _thicknessText = FormatFromMm(2.5);
                    _cornerRadiusText = FormatFromMm(5.0);
                    _straightSubdivisionsText = "4";
                    _cornerSubdivisionsText = "4";
                    break;

                case PresetSectionKind.RegularOctagonalTube:
                case PresetSectionKind.ChamferedOctagonalTube:
                    _sectionId = IsChamfered ? "sec-octagon-chamfered" : "sec-octagon-regular";
                    _sectionName = IsChamfered ? "Chamfered Octagonal Tube" : "Regular Octagonal Tube";
                    _primaryHeightOrSideText = FormatFromMm(IsChamfered ? 150 : 160);
                    _secondaryWidthText = FormatFromMm(IsChamfered ? 170 : 160);
                    _chamferXText = FormatFromMm(35);
                    _chamferYText = FormatFromMm(30);
                    _rotationDegreesText = "0";
                    _thicknessText = FormatFromMm(IsChamfered ? 2.5 : 2);
                    _cornerRadiusText = FormatFromMm(IsChamfered ? 8 : 6);
                    _cornerRadiusBasis = CornerRadiusBasis.OuterRadius;
                    _straightSubdivisionsText = "4";
                    _cornerSubdivisionsText = "2";
                    OnPropertyChanged(nameof(ChamferXText));
                    OnPropertyChanged(nameof(ChamferYText));
                    OnPropertyChanged(nameof(RotationDegreesText));
                    break;

                case PresetSectionKind.RectangularTube:
                    _sectionId = "sec-rect-tube-default";
                    _sectionName = "Rectangular Tube 150x100x4.0";
                    _primaryHeightOrSideText = FormatFromMm(150.0);
                    _secondaryWidthText = FormatFromMm(100.0);
                    _thicknessText = FormatFromMm(4.0);
                    _cornerRadiusText = FormatFromMm(8.0);
                    _cornerRadiusBasis = CornerRadiusBasis.OuterRadius;
                    _straightSubdivisionsText = "6";
                    _cornerSubdivisionsText = "4";
                    break;

                case PresetSectionKind.RoundedCornerSquareTube:
                    _sectionId = "sec-st170-t40";
                    _sectionName = "ST170x170x4.0 R40";
                    _primaryHeightOrSideText = FormatFromMm(170.0);
                    _thicknessText = FormatFromMm(4.0);
                    _cornerRadiusText = FormatFromMm(40.0);
                    _cornerRadiusBasis = CornerRadiusBasis.OuterRadius;
                    _straightSubdivisionsText = "6";
                    _cornerSubdivisionsText = "6";
                    _st170ThicknessTenthsText = "40";
                    break;
            }

            OnPropertyChanged(nameof(SelectedPreset));
            OnPropertyChanged(nameof(SectionId));
            OnPropertyChanged(nameof(SectionName));
            OnPropertyChanged(nameof(PrimaryHeightOrSideText));
            OnPropertyChanged(nameof(SecondaryWidthText));
            OnPropertyChanged(nameof(LipLengthText));
            OnPropertyChanged(nameof(ThicknessText));
            OnPropertyChanged(nameof(CornerRadiusText));
            OnPropertyChanged(nameof(CornerRadiusBasis));
            OnPropertyChanged(nameof(StraightSubdivisionsText));
            OnPropertyChanged(nameof(CornerSubdivisionsText));
            OnPropertyChanged(nameof(St170ThicknessTenthsText));
        }
        finally
        {
            _suppressChangeNotification = false;
        }
    }

    private string FormatFromMm(double mm)
        => EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(mm, _lengthUnit));

    private void ConvertLengthField(
        ref string field,
        LengthDisplayUnit oldUnit,
        LengthDisplayUnit newUnit,
        string propertyName)
    {
        if (EditorInputParsing.TryParseFiniteDouble(field, propertyName, out double parsed, out _))
        {
            double canonicalMm = EditorUnitConverter.ToCanonicalLengthMm(parsed, oldUnit);
            field = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalLengthMm(canonicalMm, newUnit));
            OnPropertyChanged(propertyName);
        }
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        foreach (var option in ClosedOptions) option.Refresh();
        OnPropertyChanged(nameof(OctagonAreaSummary));
        OnPropertyChanged(nameof(CornerRadiusLabel));
        OnPropertyChanged(nameof(PresetOnlyNotice));
        OnPropertyChanged(nameof(St170AssumptionNotice));
        OnPropertyChanged(nameof(MeshConvergenceNotice));
        RaiseMeshLabels();
        OnPropertyChanged(nameof(PrimaryDimensionLabel));
        OnPropertyChanged(nameof(SecondaryDimensionLabel));
        OnPropertyChanged(nameof(MeshPreviewSummary));
    }

    private void RaisePresetVisibilityProperties()
    {
        OnPropertyChanged(nameof(PrimaryDimensionLabel));
        OnPropertyChanged(nameof(SecondaryDimensionLabel));
        OnPropertyChanged(nameof(ClosedPresetIndex));
        OnPropertyChanged(nameof(IsOctagon));
        OnPropertyChanged(nameof(IsChamfered));
        OnPropertyChanged(nameof(HasRegularGeometry));
        OnPropertyChanged(nameof(LinkRegularDimensions));
        OnPropertyChanged(nameof(CornerRadiusLabel));
        OnPropertyChanged(nameof(ShowSecondaryWidth));
        OnPropertyChanged(nameof(ShowLipLength));
        OnPropertyChanged(nameof(ShowCornerRadiusBasis));
        OnPropertyChanged(nameof(ShowSt170Helper));
    }

    private void Revalidate(bool notifyParent, string? changeReason)
    {
        var diagnostics = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(_sectionId))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(SectionId), EditorDiagnosticCodes.InputRequired, "Section ID must be non-empty.");
        }

        if (string.IsNullOrWhiteSpace(_sectionName))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(SectionName), EditorDiagnosticCodes.InputRequired, "Section name must be non-empty.");
        }

        double primaryMm = ParsePositiveLength(_primaryHeightOrSideText, PrimaryDimensionLabel, nameof(PrimaryHeightOrSideText), fieldErrors, diagnostics);
        double rotationDegrees = 0;
        if (IsOctagon && !EditorInputParsing.TryParseFiniteDouble(
                _rotationDegreesText, "θ (°)", out rotationDegrees, out Diagnostic? rotationError) && rotationError is not null)
            AddFieldError(fieldErrors, diagnostics, nameof(RotationDegreesText), rotationError);

        // In regular mode the horizontal flat has length H tan(π/8). Derive both
        // cuts in canonical units so that formatting the fields never perturbs the mesh.
        double cx = 0, cy = 0;
        if (IsChamfered && LinkRegularDimensions)
        {
            cx = cy = primaryMm * ((1 - Math.Tan(Math.PI / 8)) / 2);
            string cut = primaryMm > 0 ? FormatFromMm(cx) : string.Empty;
            SetProperty(ref _chamferXText, cut, nameof(ChamferXText));
            SetProperty(ref _chamferYText, cut, nameof(ChamferYText));
            SetProperty(ref _secondaryWidthText, _primaryHeightOrSideText, nameof(SecondaryWidthText));
        }
        else if (IsChamfered)
        {
            cx = ParsePositiveLength(_chamferXText, "Cx", nameof(ChamferXText), fieldErrors, diagnostics);
            cy = ParsePositiveLength(_chamferYText, "Cy", nameof(ChamferYText), fieldErrors, diagnostics);
        }

        double secondaryMm = ShowSecondaryWidth
            ? ParsePositiveLength(_secondaryWidthText, SecondaryDimensionLabel, nameof(SecondaryWidthText), fieldErrors, diagnostics)
            : 0.0;
        double lipMm = ShowLipLength
            ? ParsePositiveLength(_lipLengthText, "Outer Lip Length D", nameof(LipLengthText), fieldErrors, diagnostics)
            : 0.0;
        double thicknessMm = ParsePositiveLength(_thicknessText, "Wall Thickness t", nameof(ThicknessText), fieldErrors, diagnostics);

        double cornerRadiusMm = 0.0;
        if (_selectedPreset == PresetSectionKind.RoundedCornerSquareTube)
        {
            cornerRadiusMm = ParsePositiveLength(_cornerRadiusText, "Corner Radius R", nameof(CornerRadiusText), fieldErrors, diagnostics);
        }
        else if (EditorInputParsing.TryParseNonNegativeDouble(_cornerRadiusText, "Corner Radius R", LengthUnitSymbol, out double parsedR, out Diagnostic? rError))
        {
            cornerRadiusMm = EditorUnitConverter.ToCanonicalLengthMm(parsedR, _lengthUnit);
            if (!double.IsFinite(cornerRadiusMm))
            {
                AddFieldError(fieldErrors, diagnostics, nameof(CornerRadiusText), EditorDiagnosticCodes.OutOfRangeValue, "Corner radius overflows canonical mm range.");
            }
        }
        else if (rError is not null)
        {
            AddFieldError(fieldErrors, diagnostics, nameof(CornerRadiusText), rError);
        }

        if (!EditorInputParsing.TryParseIntInRange(_straightSubdivisionsText, "Straight subdivisions", 1, 200, out int straightSubdivisions, out Diagnostic? straightErr) &&
            straightErr is not null)
        {
            AddFieldError(fieldErrors, diagnostics, nameof(StraightSubdivisionsText), straightErr);
        }

        int minCornerSub = _selectedPreset == PresetSectionKind.RoundedCornerSquareTube ? 1 : 0;
        if (!EditorInputParsing.TryParseIntInRange(_cornerSubdivisionsText, "Corner subdivisions", minCornerSub, 200, out int cornerSubdivisions, out Diagnostic? cornerErr) &&
            cornerErr is not null)
        {
            AddFieldError(fieldErrors, diagnostics, nameof(CornerSubdivisionsText), cornerErr);
        }

        SectionDefinition? definition = null;
        SectionMesh? mesh = null;
        SectionMeshTopologyReport? topologyReport = null;

        if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            try
            {
                PresetSectionParameters parameters = _selectedPreset switch
                {
                    PresetSectionKind.Channel => new ChannelSectionParameters(
                        outerDepthMm: primaryMm,
                        outerFlangeWidthMm: secondaryMm,
                        thicknessMm: thicknessMm,
                        materialId: _materialId,
                        outerCornerRadiusMm: cornerRadiusMm,
                        straightSubdivisions: straightSubdivisions,
                        cornerSubdivisions: cornerSubdivisions),

                    PresetSectionKind.LippedChannel => new LippedChannelSectionParameters(
                        outerDepthMm: primaryMm,
                        outerFlangeWidthMm: secondaryMm,
                        outerLipLengthMm: lipMm,
                        thicknessMm: thicknessMm,
                        materialId: _materialId,
                        outerCornerRadiusMm: cornerRadiusMm,
                        straightSubdivisions: straightSubdivisions,
                        cornerSubdivisions: cornerSubdivisions),

                    PresetSectionKind.RegularOctagonalTube => new RegularOctagonalTubeSectionParameters(
                        primaryMm, thicknessMm, _materialId, cornerRadiusMm, rotationDegrees,
                        straightSubdivisions, cornerSubdivisions),

                    PresetSectionKind.ChamferedOctagonalTube => new ChamferedOctagonalTubeSectionParameters(
                        secondaryMm, primaryMm, cx, cy, thicknessMm, _materialId, cornerRadiusMm, rotationDegrees,
                        straightSubdivisions, cornerSubdivisions),

                    PresetSectionKind.RectangularTube => new RectangularTubeSectionParameters(
                        outerWidthMm: secondaryMm,
                        outerHeightMm: primaryMm,
                        thicknessMm: thicknessMm,
                        materialId: _materialId,
                        cornerRadiusMm: cornerRadiusMm,
                        cornerRadiusBasis: _cornerRadiusBasis,
                        straightSubdivisions: straightSubdivisions,
                        cornerSubdivisions: cornerSubdivisions),

                    PresetSectionKind.RoundedCornerSquareTube => new RoundedCornerSquareTubeParameters(
                        outerSideLengthMm: primaryMm,
                        cornerRadiusMm: cornerRadiusMm,
                        thicknessMm: thicknessMm,
                        materialId: _materialId,
                        cornerRadiusBasis: _cornerRadiusBasis,
                        straightSubdivisions: straightSubdivisions,
                        cornerSubdivisions: cornerSubdivisions),

                    _ => throw new ArgumentOutOfRangeException(nameof(SelectedPreset), _selectedPreset, "Unsupported preset kind.")
                };

                definition = SectionDefinition.FromPreset(_sectionId.Trim(), _sectionName.Trim(),
                    parameters with { RegionSubdivisions = _regionSubdivisions });
                OperationResult<SectionMesh> buildResult = SectionMeshBuilder.BuildMesh(definition);
                diagnostics.AddRange(buildResult.Diagnostics);

                if (buildResult.IsSuccess && buildResult.Value is not null)
                {
                    mesh = buildResult.Value;
                    topologyReport = SectionGeometryValidator.Analyze(mesh);
                }
                else
                {
                    foreach (Diagnostic err in buildResult.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
                    {
                        string mappedProperty = MapGeometryDiagnosticToProperty(err.Code);
                        AppendFieldErrorOnly(fieldErrors, mappedProperty, err.Reason);
                    }
                }
            }
            catch (ArgumentException ex)
            {
                AddFieldError(
                    fieldErrors,
                    diagnostics,
                    nameof(ThicknessText),
                    EditorDiagnosticCodes.PresetParameterInvalid,
                    ex.Message);
            }
        }

        _validatedSectionDefinition = mesh is not null ? definition : null;
        _builtMesh = mesh;
        RefreshRecommendations();
        _topologyReport = topologyReport;
        _diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        ReplaceErrors(fieldErrors);

        OnPropertyChanged(nameof(OctagonAreaSummary));
        OnPropertyChanged(nameof(OctagonDimensions));
        OnPropertyChanged(nameof(ValidatedSectionDefinition));
        OnPropertyChanged(nameof(BuiltMesh));
        OnPropertyChanged(nameof(TopologyReport));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(Diagnostics));
        OnPropertyChanged(nameof(MeshPreviewSummary));

        if (notifyParent && !_suppressChangeNotification)
        {
            InputChanged?.Invoke(this, changeReason ?? string.Empty);
        }
    }

    private double ParsePositiveLength(
        string text,
        string label,
        string propertyName,
        Dictionary<string, IReadOnlyList<string>> fieldErrors,
        List<Diagnostic> diagnostics)
    {
        if (!EditorInputParsing.TryParsePositiveDouble(text, label, LengthUnitSymbol, out double parsed, out Diagnostic? error))
        {
            if (error is not null)
            {
                AddFieldError(fieldErrors, diagnostics, propertyName, error);
            }

            return 0.0;
        }

        double canonicalMm = EditorUnitConverter.ToCanonicalLengthMm(parsed, _lengthUnit);
        if (!double.IsFinite(canonicalMm) || canonicalMm <= 0.0)
        {
            AddFieldError(fieldErrors, diagnostics, propertyName, EditorDiagnosticCodes.OutOfRangeValue, $"{label} overflows canonical mm range.");
            return 0.0;
        }

        return canonicalMm;
    }

    private static string MapGeometryDiagnosticToProperty(string code) => code switch
    {
        GeometryDiagnosticCodes.InvalidWallThickness => nameof(ThicknessText),
        GeometryDiagnosticCodes.InvalidMidlineCornerRadius => nameof(CornerRadiusText),
        GeometryDiagnosticCodes.InvalidInnerCornerRadius => nameof(CornerRadiusText),
        GeometryDiagnosticCodes.CornerSubdivisionsRequired => nameof(CornerSubdivisionsText),
        GeometryDiagnosticCodes.InvalidLipLength => nameof(LipLengthText),
        GeometryDiagnosticCodes.LipInterference => nameof(LipLengthText),
        GeometryDiagnosticCodes.NonPositiveFlatLength => nameof(CornerRadiusText),
        GeometryDiagnosticCodes.StripTooShort => nameof(StraightSubdivisionsText),
        _ => nameof(PrimaryHeightOrSideText)
    };

    private static void AddFieldError(
        Dictionary<string, IReadOnlyList<string>> fieldErrors,
        List<Diagnostic> diagnostics,
        string propertyName,
        string code,
        string reason)
    {
        AddFieldError(
            fieldErrors,
            diagnostics,
            propertyName,
            Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.InputValidation, reason));
    }

    private static void AddFieldError(
        Dictionary<string, IReadOnlyList<string>> fieldErrors,
        List<Diagnostic> diagnostics,
        string propertyName,
        Diagnostic diagnostic)
    {
        diagnostics.Add(diagnostic);
        AppendFieldErrorOnly(fieldErrors, propertyName, diagnostic.Reason);
    }

    private static void AppendFieldErrorOnly(
        Dictionary<string, IReadOnlyList<string>> fieldErrors,
        string propertyName,
        string reason)
    {
        if (fieldErrors.TryGetValue(propertyName, out IReadOnlyList<string>? existing))
        {
            fieldErrors[propertyName] = [.. existing, reason];
        }
        else
        {
            fieldErrors[propertyName] = [reason];
        }
    }
}
