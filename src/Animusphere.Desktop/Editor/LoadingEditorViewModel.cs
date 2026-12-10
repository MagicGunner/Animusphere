using System.Collections.ObjectModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Editable row representing one node's longitudinal reference stress in MPa (compression positive).
/// </summary>
public sealed class NodalStressRowViewModel : ObservableEditorObject
{
    private readonly Action<int> _onStressChanged;
    private string _stressMpaText;

    public NodalStressRowViewModel(int nodeId, double xMm, double zMm, double initialStressMpa, Action<int> onStressChanged)
    {
        ArgumentNullException.ThrowIfNull(onStressChanged);
        NodeId = nodeId;
        XMm = xMm;
        ZMm = zMm;
        _stressMpaText = EditorInputParsing.FormatNumber(initialStressMpa);
        _onStressChanged = onStressChanged;
    }

    public int NodeId { get; }

    public double XMm { get; }

    public double ZMm { get; }

    public string CoordinatesDisplay =>
        $"({XMm.ToString("F2", CultureInfo.InvariantCulture)}, {ZMm.ToString("F2", CultureInfo.InvariantCulture)}) mm";

    public string StressMpaText
    {
        get => _stressMpaText;
        set
        {
            if (SetProperty(ref _stressMpaText, value ?? string.Empty))
            {
                _onStressChanged(NodeId);
            }
        }
    }

    public void SetStressSilently(double stressMpa)
    {
        string formatted = EditorInputParsing.FormatNumber(stressMpa);
        if (!string.Equals(_stressMpaText, formatted, StringComparison.Ordinal))
        {
            _stressMpaText = formatted;
            OnPropertyChanged(nameof(StressMpaText));
        }
    }
}

/// <summary>
/// Editor ViewModel for reference loading inputs:
/// (1) K2-R3 structured 4-load-case inputs (Pure Compression, Pure Bending, Compression+Bending, Tension+Bending)
///     with default Fixed Axial Force N0 and optional Proportional Nref/Mref, backed by
///     <see cref="IInternalFsmLoadingPreviewService.PrepareLoading"/>; OR
/// (2) Legacy mutually exclusive Centroidal geometric-axis resultants (N, Mx, Mz) / Nodal longitudinal stresses (MPa).
/// Locks principal-axis moments (M11/M22) pending A-01 verification.
/// </summary>
public sealed class LoadingEditorViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<LoadingInputKind> SupportedLoadingKinds = Array.AsReadOnly([
        LoadingInputKind.CentroidalResultants,
        LoadingInputKind.NodalLongitudinalStress
    ]);

    private static readonly IReadOnlyList<ForceDisplayUnit> SupportedForceUnits = Array.AsReadOnly([
        ForceDisplayUnit.Kilonewton,
        ForceDisplayUnit.Newton
    ]);

    private static readonly IReadOnlyList<MomentDisplayUnit> SupportedMomentUnits = Array.AsReadOnly([
        MomentDisplayUnit.KilonewtonMeter,
        MomentDisplayUnit.NewtonMillimeter
    ]);

    private static readonly IReadOnlyList<FsmLoadCase> SupportedK2LoadCases = Array.AsReadOnly([
        FsmLoadCase.PureCompression,
        FsmLoadCase.PureBending,
        FsmLoadCase.CompressionBending,
        FsmLoadCase.TensionBending
    ]);

    private static readonly IReadOnlyList<FsmLoadingPath> SupportedK2LoadingPaths = Array.AsReadOnly([
        FsmLoadingPath.FixedAxialForce,
        FsmLoadingPath.Proportional
    ]);

    private static readonly IReadOnlyList<CoordinateAxis> SupportedK2BendingAxes = Array.AsReadOnly([
        CoordinateAxis.SectionHorizontalX,
        CoordinateAxis.SectionVerticalZ
    ]);

    private readonly EditorLabels _labels;
    private IInternalFsmLoadingPreviewService? _loadingPreviewService;

    // Legacy manual fields (preserved for backward compatibility with Task H / K1 / R1 / R2 drafts)
    private string _loadingId = "load-pure-bending-mx1";
    private string _source = "ADR06 default pure bending +Mx = 1 kN*m";
    private LoadingInputKind _selectedLoadingKind = LoadingInputKind.CentroidalResultants;
    private ForceDisplayUnit _forceUnit = ForceDisplayUnit.Kilonewton;
    private MomentDisplayUnit _momentUnit = MomentDisplayUnit.KilonewtonMeter;
    private string _axialForceText = "0";
    private string _momentXText = "1";
    private string _momentZText = "0";
    private string _uniformStressFillText = "1";

    // K2-R3 structured 4-load-case fields
    private bool _useK2LoadCaseMode;
    private FsmLoadCase _selectedLoadCase = FsmLoadCase.PureCompression;
    private FsmLoadingPath _selectedLoadingPath = FsmLoadingPath.FixedAxialForce;
    private CoordinateAxis _selectedBendingAxis = CoordinateAxis.SectionHorizontalX;
    private int _bendingDirection = 1;
    private string _k2AxialForceText = "10";
    private string _k2ReferenceMomentMagnitudeText = "1";
    private string _averageAxialStressHelperText = string.Empty;

    private SectionMesh? _currentMesh;
    private double _currentMeshAreaMm2;
    private LoadingDefinition? _validatedLoading;
    private FsmLoadingRequest? _validatedLoadingRequest;
    private FsmLoadingPreview? _currentLoadingPreview;
    private double? _parsedFixedAxialForceN;
    private SectionMesh? _lastPreviewMesh;
    private string? _lastPreviewMeshHash;
    private FsmLoadingRequest? _lastPreviewRequest;
    private IReadOnlyList<Diagnostic> _lastPreviewDiagnostics = [];
    private bool _lastPreviewSucceeded;
    private IReadOnlyList<Diagnostic> _diagnostics = [];
    private Diagnostic? _a01AttemptDiagnostic;
    private bool _suppressChangeNotification;

    public LoadingEditorViewModel(
        EditorLabels? labels = null,
        IInternalFsmLoadingPreviewService? loadingPreviewService = null)
    {
        _labels = labels ?? new EditorLabels();
        _loadingPreviewService = loadingPreviewService;
        _labels.PropertyChanged += OnLabelsChanged;

        ApplyAdr06PureBendingCommand = new EditorRelayCommand(ApplyAdr06PureBendingPreset);
        ApplyUniformCompressionCommand = new EditorRelayCommand(ApplyUniformNodalStressFromField);
        SelectStructuredLoadModeCommand = new EditorRelayCommand(() => UseK2LoadCaseMode = true);
        SelectLegacyLoadModeCommand = new EditorRelayCommand(() => UseK2LoadCaseMode = false);

        SelectPureCompressionCommand = new EditorRelayCommand(() => SelectK2LoadCase(FsmLoadCase.PureCompression));
        SelectPureBendingCommand = new EditorRelayCommand(() => SelectK2LoadCase(FsmLoadCase.PureBending));
        SelectCompressionBendingCommand = new EditorRelayCommand(() => SelectK2LoadCase(FsmLoadCase.CompressionBending));
        SelectTensionBendingCommand = new EditorRelayCommand(() => SelectK2LoadCase(FsmLoadCase.TensionBending));

        SelectFixedAxialPathCommand = new EditorRelayCommand(() => SelectedLoadingPath = FsmLoadingPath.FixedAxialForce);
        SelectProportionalPathCommand = new EditorRelayCommand(() => SelectedLoadingPath = FsmLoadingPath.Proportional);

        SelectAxisHorizontalXCommand = new EditorRelayCommand(() => SelectedBendingAxis = CoordinateAxis.SectionHorizontalX);
        SelectAxisVerticalZCommand = new EditorRelayCommand(() => SelectedBendingAxis = CoordinateAxis.SectionVerticalZ);

        SelectBendingPositiveCommand = new EditorRelayCommand(() => BendingDirection = 1);
        SelectBendingNegativeCommand = new EditorRelayCommand(() => BendingDirection = -1);

        ApplyAverageAxialStressCommand = new EditorRelayCommand(
            ApplyAverageAxialStressHelper,
            () => ShowAverageAxialStressHelper && _currentMeshAreaMm2 > 0.0);

        Revalidate(notifyParent: false, changeReason: null);
    }

    public event EventHandler<string>? InputChanged;

    public IReadOnlyList<LoadingInputKind> AvailableLoadingKinds => SupportedLoadingKinds;

    public IReadOnlyList<ForceDisplayUnit> AvailableForceUnits => SupportedForceUnits;

    public IReadOnlyList<MomentDisplayUnit> AvailableMomentUnits => SupportedMomentUnits;

    public IReadOnlyList<FsmLoadCase> AvailableK2LoadCases => SupportedK2LoadCases;

    public IReadOnlyList<FsmLoadingPath> AvailableK2LoadingPaths => SupportedK2LoadingPaths;

    public IReadOnlyList<CoordinateAxis> AvailableK2BendingAxes => SupportedK2BendingAxes;

    public ObservableCollection<NodalStressRowViewModel> NodalStressRows { get; } = [];

    public ObservableCollection<K2PreviewStressNodeRow> PreviewStressRows { get; } = [];

    public EditorRelayCommand ApplyAdr06PureBendingCommand { get; }

    public EditorRelayCommand ApplyUniformCompressionCommand { get; }

    public EditorRelayCommand SelectStructuredLoadModeCommand { get; }

    public EditorRelayCommand SelectLegacyLoadModeCommand { get; }

    public EditorRelayCommand SelectPureCompressionCommand { get; }

    public EditorRelayCommand SelectPureBendingCommand { get; }

    public EditorRelayCommand SelectCompressionBendingCommand { get; }

    public EditorRelayCommand SelectTensionBendingCommand { get; }

    public EditorRelayCommand SelectFixedAxialPathCommand { get; }

    public EditorRelayCommand SelectProportionalPathCommand { get; }

    public EditorRelayCommand SelectAxisHorizontalXCommand { get; }

    public EditorRelayCommand SelectAxisVerticalZCommand { get; }

    public EditorRelayCommand SelectBendingPositiveCommand { get; }

    public EditorRelayCommand SelectBendingNegativeCommand { get; }

    public EditorRelayCommand ApplyAverageAxialStressCommand { get; }

    public bool IsPrincipalAxisLocked => EditorDiagnosticCodes.IsPrincipalAxisLocked;

    public bool HasLoadingPreviewService => _loadingPreviewService is not null;

    public string A01LockNotice => _labels.Text(EditorKeys.NoticeA01Lock);

    public string SignConventionNotice => _labels.Text(EditorKeys.NoticeSignConvention);

    public MomentAxisConvention ActiveMomentAxisConvention => MomentAxisConvention.CentroidalGeometricAxes;

    public void AttachLoadingPreviewService(IInternalFsmLoadingPreviewService? service)
    {
        if (ReferenceEquals(_loadingPreviewService, service))
        {
            return;
        }

        _loadingPreviewService = service;
        InvalidatePreviewCache();
        OnPropertyChanged(nameof(HasLoadingPreviewService));
        Revalidate(notifyParent: _useK2LoadCaseMode, changeReason: _useK2LoadCaseMode ? "Loading preview service attached." : null);
    }

    public bool UseK2LoadCaseMode
    {
        get => _useK2LoadCaseMode;
        set
        {
            if (SetProperty(ref _useK2LoadCaseMode, value))
            {
                if (value && _selectedLoadingKind != LoadingInputKind.CentroidalResultants)
                {
                    _selectedLoadingKind = LoadingInputKind.CentroidalResultants;
                    OnPropertyChanged(nameof(SelectedLoadingKind));
                    OnPropertyChanged(nameof(IsCentroidalMode));
                    OnPropertyChanged(nameof(IsNodalStressMode));
                }

                RaiseK2ModeVisibilityProperties();
                Revalidate(notifyParent: true, changeReason: value ? "Switched to K2-R3 structured load case mode." : "Switched to manual loading mode.");
            }
        }
    }

    public bool IsK2LoadCaseMode => _useK2LoadCaseMode;

    public bool IsLegacyManualMode => !_useK2LoadCaseMode;

    public FsmLoadCase SelectedLoadCase
    {
        get => _selectedLoadCase;
        set => SelectK2LoadCase(value);
    }

    public bool IsPureCompressionSelected => _selectedLoadCase == FsmLoadCase.PureCompression;

    public bool IsPureBendingSelected => _selectedLoadCase == FsmLoadCase.PureBending;

    public bool IsCompressionBendingSelected => _selectedLoadCase == FsmLoadCase.CompressionBending;

    public bool IsTensionBendingSelected => _selectedLoadCase == FsmLoadCase.TensionBending;

    public bool IsCombinedLoadCase => _selectedLoadCase is FsmLoadCase.CompressionBending or FsmLoadCase.TensionBending;

    public FsmLoadingPath SelectedLoadingPath
    {
        get => _selectedLoadingPath;
        set
        {
            if (!Enum.IsDefined(value))
            {
                return;
            }

            if (SetProperty(ref _selectedLoadingPath, value))
            {
                RaiseK2ModeVisibilityProperties();
                Revalidate(notifyParent: _useK2LoadCaseMode, changeReason: $"Combined loading path changed to {value}.");
            }
        }
    }

    public FsmLoadingPath EffectiveLoadingPath => IsCombinedLoadCase
        ? _selectedLoadingPath
        : FsmLoadingPath.Proportional;

    public bool ShowLoadingPathSelector => _useK2LoadCaseMode && IsCombinedLoadCase;

    public bool IsFixedAxialPathSelected => _useK2LoadCaseMode && IsCombinedLoadCase && _selectedLoadingPath == FsmLoadingPath.FixedAxialForce;

    public bool IsProportionalCombinedPathSelected => _useK2LoadCaseMode && IsCombinedLoadCase && _selectedLoadingPath == FsmLoadingPath.Proportional;

    public bool ShowBendingControls => _useK2LoadCaseMode && _selectedLoadCase != FsmLoadCase.PureCompression;

    public bool ShowK2AxialForceInput => _useK2LoadCaseMode && IsCombinedLoadCase;

    public bool ShowAverageAxialStressHelper => IsFixedAxialPathSelected;

    public bool ShowK2ReferenceMomentMagnitudeInput => IsProportionalCombinedPathSelected;

    public bool ShowPureCompressionAutoNote => _useK2LoadCaseMode && _selectedLoadCase == FsmLoadCase.PureCompression;

    public bool ShowPureBendingAutoNote => _useK2LoadCaseMode && _selectedLoadCase == FsmLoadCase.PureBending;

    public CoordinateAxis SelectedBendingAxis
    {
        get => _selectedBendingAxis;
        set
        {
            if (value is not (CoordinateAxis.SectionHorizontalX or CoordinateAxis.SectionVerticalZ))
            {
                return;
            }

            if (SetProperty(ref _selectedBendingAxis, value))
            {
                OnPropertyChanged(nameof(IsAxisHorizontalXSelected));
                OnPropertyChanged(nameof(IsAxisVerticalZSelected));
                OnPropertyChanged(nameof(K2BendingSignHint));
                OnPropertyChanged(nameof(K2SignedReferenceMomentPreview));
                Revalidate(notifyParent: _useK2LoadCaseMode, changeReason: $"Bending axis changed to {value}.");
            }
        }
    }

    public bool IsAxisHorizontalXSelected => _selectedBendingAxis == CoordinateAxis.SectionHorizontalX;

    public bool IsAxisVerticalZSelected => _selectedBendingAxis == CoordinateAxis.SectionVerticalZ;

    public int BendingDirection
    {
        get => _bendingDirection;
        set
        {
            int normalized = value < 0 ? -1 : 1;
            if (SetProperty(ref _bendingDirection, normalized))
            {
                OnPropertyChanged(nameof(IsBendingPositiveSelected));
                OnPropertyChanged(nameof(IsBendingNegativeSelected));
                OnPropertyChanged(nameof(K2BendingSignHint));
                OnPropertyChanged(nameof(K2SignedReferenceMomentPreview));
                Revalidate(notifyParent: _useK2LoadCaseMode, changeReason: $"Bending direction changed to {(normalized > 0 ? "+1" : "-1")}.");
            }
        }
    }

    public bool IsBendingPositiveSelected => _bendingDirection > 0;

    public bool IsBendingNegativeSelected => _bendingDirection < 0;

    public string K2AxialForceText
    {
        get => _k2AxialForceText;
        set
        {
            if (SetProperty(ref _k2AxialForceText, value ?? string.Empty))
            {
                Revalidate(notifyParent: _useK2LoadCaseMode, changeReason: "K2 axial force changed.");
            }
        }
    }

    public string K2ReferenceMomentMagnitudeText
    {
        get => _k2ReferenceMomentMagnitudeText;
        set
        {
            if (SetProperty(ref _k2ReferenceMomentMagnitudeText, value ?? string.Empty))
            {
                Revalidate(notifyParent: _useK2LoadCaseMode, changeReason: "K2 reference moment magnitude changed.");
            }
        }
    }

    public string AverageAxialStressHelperText
    {
        get => _averageAxialStressHelperText;
        set => SetProperty(ref _averageAxialStressHelperText, value ?? string.Empty);
    }

    public double? FixedAxialForceN => _useK2LoadCaseMode && IsFixedAxialPathSelected
        ? _parsedFixedAxialForceN
        : null;

    public double? EffectiveFixedAxialForceN => _useK2LoadCaseMode
        ? _currentLoadingPreview?.FixedAxialForceN
        : null;

    public FsmLoadingRequest? CurrentLoadingRequest => _validatedLoadingRequest;

    public FsmLoadingPreview? CurrentLoadingPreview => _currentLoadingPreview;

    public bool HasLoadingPreview => _useK2LoadCaseMode && _currentLoadingPreview is not null;

    public bool HasFixedStressPreview => _useK2LoadCaseMode && _currentLoadingPreview?.FixedStress is not null;

    public bool HasPreviewStressRows => _useK2LoadCaseMode && PreviewStressRows.Count > 0;

    public string K2AxialSignHint => _labels.Text(EditorKeys.K2R3SignHintAxial);

    public string K2BendingSignHint => (_selectedBendingAxis, _bendingDirection >= 0) switch
    {
        (CoordinateAxis.SectionHorizontalX, true) => _labels.Text(EditorKeys.K2R3SignHintMxPos),
        (CoordinateAxis.SectionHorizontalX, false) => _labels.Text(EditorKeys.K2R3SignHintMxNeg),
        (CoordinateAxis.SectionVerticalZ, true) => _labels.Text(EditorKeys.K2R3SignHintMzPos),
        _ => _labels.Text(EditorKeys.K2R3SignHintMzNeg)
    };

    public string K2LoadingPathHint => _selectedLoadingPath == FsmLoadingPath.FixedAxialForce
        ? _labels.Text(EditorKeys.K2R3PathFixedHint)
        : _labels.Text(EditorKeys.K2R3PathProportionalHint);

    public string K2AxialForceFieldLabel => _selectedLoadingPath == FsmLoadingPath.FixedAxialForce
        ? _labels.Format(EditorKeys.K2R3FixedAxialForceLabel, ForceUnitSymbol)
        : _labels.Format(EditorKeys.K2R3RefAxialForceLabel, ForceUnitSymbol);

    public string K2ReferenceMomentMagnitudeFieldLabel =>
        _labels.Format(EditorKeys.K2R3RefMomentMagLabel, MomentUnitSymbol);

    public string K2SignedReferenceMomentPreview
    {
        get
        {
            if (!ShowK2ReferenceMomentMagnitudeInput)
            {
                return string.Empty;
            }

            if (!EditorInputParsing.TryParseFiniteDouble(_k2ReferenceMomentMagnitudeText, "|Mref|", out double rawMag, out _) || rawMag <= 0.0)
            {
                return string.Empty;
            }

            double canonicalMagNmm = EditorUnitConverter.ToCanonicalMomentNmm(rawMag, _momentUnit);
            if (!double.IsFinite(canonicalMagNmm) || canonicalMagNmm <= 0.0)
            {
                return string.Empty;
            }

            double signedNmm = _bendingDirection * canonicalMagNmm;
            string axisSym = _selectedBendingAxis == CoordinateAxis.SectionHorizontalX ? "Mx,ref" : "Mz,ref";
            return _labels.Format(
                EditorKeys.K2R3SignedRefMomentFormat,
                axisSym,
                K2StressSummaryHelper.FormatSignedMoment(signedNmm));
        }
    }

    public string FixedAxialAverageStressReadout
    {
        get
        {
            if (!ShowAverageAxialStressHelper || _parsedFixedAxialForceN is not { } n0 || _currentMeshAreaMm2 <= 0.0)
            {
                return string.Empty;
            }

            double avgStress = n0 / _currentMeshAreaMm2;
            return _labels.Format(
                EditorKeys.K2R3AvgStressReadoutFormat,
                avgStress.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture),
                _currentMeshAreaMm2.ToString("F2", CultureInfo.InvariantCulture));
        }
    }

    public string PreviewNormalizedLoadText
    {
        get
        {
            if (!_useK2LoadCaseMode)
            {
                return string.Empty;
            }

            if (_loadingPreviewService is null)
            {
                return _labels.Text(EditorKeys.K2R3PreviewServiceMissing);
            }

            if (_currentLoadingPreview is not { } p)
            {
                return _labels.Text(EditorKeys.K2R3PreviewUnavailable);
            }

            var parts = new List<string>(4);
            if (p.FixedAxialForceN is { } n0)
            {
                parts.Add($"N0 = {K2StressSummaryHelper.FormatSignedForce(n0)} (fixed)");
            }

            if (p.VariableLoading.CentroidalLoading is { } c)
            {
                if (Math.Abs(c.AxialForceN) > 1e-12 || (Math.Abs(c.MomentXMxNmm) <= 1e-12 && Math.Abs(c.MomentZMzNmm) <= 1e-12))
                {
                    parts.Add($"Nref = {K2StressSummaryHelper.FormatSignedForce(c.AxialForceN)}");
                }

                if (Math.Abs(c.MomentXMxNmm) > 1e-12)
                {
                    parts.Add($"Mx,ref = {K2StressSummaryHelper.FormatSignedMoment(c.MomentXMxNmm)}");
                }

                if (Math.Abs(c.MomentZMzNmm) > 1e-12)
                {
                    parts.Add($"Mz,ref = {K2StressSummaryHelper.FormatSignedMoment(c.MomentZMzNmm)}");
                }
            }

            return _labels.Format(EditorKeys.K2R3PreviewNormalizedLoadFormat, string.Join(" · ", parts));
        }
    }

    public string PreviewFixedStressText
    {
        get
        {
            if (_currentLoadingPreview is not { FixedStress: { } fixedStress, FixedAxialForceN: { } n0 })
            {
                return string.Empty;
            }

            K2StressFieldExtrema? ext = K2StressSummaryHelper.SummarizeStressResult(fixedStress);
            string range = ext?.FormatRangeCompact() ?? "—";
            return _labels.Format(
                EditorKeys.K2R3PreviewFixedStressFormat,
                K2StressSummaryHelper.FormatSignedForce(n0),
                range);
        }
    }

    public string PreviewVariableStressText
    {
        get
        {
            if (_currentLoadingPreview is not { VariableStress: { } varStress })
            {
                return string.Empty;
            }

            K2StressFieldExtrema? ext = K2StressSummaryHelper.SummarizeStressResult(varStress);
            string range = ext?.FormatRangeCompact() ?? "—";
            return _labels.Format(EditorKeys.K2R3PreviewVariableStressFormat, range);
        }
    }

    public string LoadingId
    {
        get => _loadingId;
        set
        {
            if (SetProperty(ref _loadingId, value ?? string.Empty))
            {
                Revalidate(notifyParent: !_useK2LoadCaseMode, changeReason: "Loading ID changed.");
            }
        }
    }

    public string Source
    {
        get => _source;
        set
        {
            if (SetProperty(ref _source, value ?? string.Empty))
            {
                Revalidate(notifyParent: !_useK2LoadCaseMode, changeReason: "Loading source note changed.");
            }
        }
    }

    public LoadingInputKind SelectedLoadingKind
    {
        get => _selectedLoadingKind;
        set
        {
            if (SetProperty(ref _selectedLoadingKind, value))
            {
                if (value == LoadingInputKind.NodalLongitudinalStress && _useK2LoadCaseMode)
                {
                    _useK2LoadCaseMode = false;
                    RaiseK2ModeVisibilityProperties();
                }

                OnPropertyChanged(nameof(IsCentroidalMode));
                OnPropertyChanged(nameof(IsNodalStressMode));
                Revalidate(notifyParent: true, changeReason: $"Loading mode switched to {value}.");
            }
        }
    }

    public bool IsCentroidalMode => _selectedLoadingKind == LoadingInputKind.CentroidalResultants;

    public bool IsNodalStressMode => _selectedLoadingKind == LoadingInputKind.NodalLongitudinalStress;

    public ForceDisplayUnit ForceUnit
    {
        get => _forceUnit;
        set
        {
            if (_forceUnit == value)
            {
                return;
            }

            ForceDisplayUnit previous = _forceUnit;
            _forceUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ForceUnitSymbol));
            OnPropertyChanged(nameof(K2AxialForceFieldLabel));

            _suppressChangeNotification = true;
            try
            {
                if (EditorInputParsing.TryParseFiniteDouble(_axialForceText, "N", out double parsed, out _))
                {
                    double canonicalN = EditorUnitConverter.ToCanonicalForceN(parsed, previous);
                    _axialForceText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalForceN(canonicalN, value));
                    OnPropertyChanged(nameof(AxialForceText));
                }

                if (EditorInputParsing.TryParseFiniteDouble(_k2AxialForceText, "N", out double parsedK2, out _))
                {
                    double canonicalK2N = EditorUnitConverter.ToCanonicalForceN(parsedK2, previous);
                    _k2AxialForceText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalForceN(canonicalK2N, value));
                    OnPropertyChanged(nameof(K2AxialForceText));
                }
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            // Display-unit conversion preserves physical value and canonical input hash.
            Revalidate(notifyParent: true, changeReason: null);
        }
    }

    public string ForceUnitSymbol => EditorUnitConverter.GetSymbol(_forceUnit);

    public MomentDisplayUnit MomentUnit
    {
        get => _momentUnit;
        set
        {
            if (_momentUnit == value)
            {
                return;
            }

            MomentDisplayUnit previous = _momentUnit;
            _momentUnit = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MomentUnitSymbol));
            OnPropertyChanged(nameof(K2ReferenceMomentMagnitudeFieldLabel));

            _suppressChangeNotification = true;
            try
            {
                if (EditorInputParsing.TryParseFiniteDouble(_momentXText, "Mx", out double parsedMx, out _))
                {
                    double canonicalMx = EditorUnitConverter.ToCanonicalMomentNmm(parsedMx, previous);
                    _momentXText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(canonicalMx, value));
                    OnPropertyChanged(nameof(MomentXText));
                }

                if (EditorInputParsing.TryParseFiniteDouble(_momentZText, "Mz", out double parsedMz, out _))
                {
                    double canonicalMz = EditorUnitConverter.ToCanonicalMomentNmm(parsedMz, previous);
                    _momentZText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(canonicalMz, value));
                    OnPropertyChanged(nameof(MomentZText));
                }

                if (EditorInputParsing.TryParseFiniteDouble(_k2ReferenceMomentMagnitudeText, "|Mref|", out double parsedMag, out _))
                {
                    double canonicalMag = EditorUnitConverter.ToCanonicalMomentNmm(parsedMag, previous);
                    _k2ReferenceMomentMagnitudeText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(canonicalMag, value));
                    OnPropertyChanged(nameof(K2ReferenceMomentMagnitudeText));
                }
            }
            finally
            {
                _suppressChangeNotification = false;
            }

            // Display-unit conversion preserves physical value and canonical input hash.
            Revalidate(notifyParent: true, changeReason: null);
        }
    }

    public string MomentUnitSymbol => EditorUnitConverter.GetSymbol(_momentUnit);

    public string AxialForceText
    {
        get => _axialForceText;
        set
        {
            if (SetProperty(ref _axialForceText, value ?? string.Empty))
            {
                Revalidate(notifyParent: !_useK2LoadCaseMode, changeReason: "Reference axial force N changed.");
            }
        }
    }

    public string MomentXText
    {
        get => _momentXText;
        set
        {
            if (SetProperty(ref _momentXText, value ?? string.Empty))
            {
                Revalidate(notifyParent: !_useK2LoadCaseMode, changeReason: "Reference moment Mx changed.");
            }
        }
    }

    public string MomentZText
    {
        get => _momentZText;
        set
        {
            if (SetProperty(ref _momentZText, value ?? string.Empty))
            {
                Revalidate(notifyParent: !_useK2LoadCaseMode, changeReason: "Reference moment Mz changed.");
            }
        }
    }

    public string UniformStressFillText
    {
        get => _uniformStressFillText;
        set => SetProperty(ref _uniformStressFillText, value ?? string.Empty);
    }

    public LoadingDefinition? ValidatedLoading => _useK2LoadCaseMode
        ? _currentLoadingPreview?.VariableLoading
        : _validatedLoading;

    public bool IsValid => ValidatedLoading is not null && !_diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics;

    public string CanonicalLoadingSummary
    {
        get
        {
            LoadingDefinition? active = ValidatedLoading;
            if (active is null)
            {
                return _labels.Text(EditorKeys.LoadingCanonicalInvalid);
            }

            if (active.CentroidalLoading is { } c)
            {
                string baseLine = _labels.Format(
                    EditorKeys.LoadingCanonicalCentroidal,
                    c.AxisConvention,
                    c.AxialForceN.ToString("G12", CultureInfo.InvariantCulture),
                    c.MomentXMxNmm.ToString("G12", CultureInfo.InvariantCulture),
                    c.MomentZMzNmm.ToString("G12", CultureInfo.InvariantCulture));
                return EffectiveFixedAxialForceN is { } fixedN
                    ? $"{baseLine} | Fixed N0 = {fixedN.ToString("G12", CultureInfo.InvariantCulture)} N"
                    : baseLine;
            }

            IReadOnlyList<NodalStressEntry> entries = active.NodalStresses ?? [];
            double minStress = entries.Min(e => e.LongitudinalStressMpa);
            double maxStress = entries.Max(e => e.LongitudinalStressMpa);
            return _labels.Format(
                EditorKeys.LoadingCanonicalNodal,
                entries.Count,
                minStress.ToString("G12", CultureInfo.InvariantCulture),
                maxStress.ToString("G12", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Captures the K2-R3 structured loading draft state for P3 <c>EditorDraftSnapshot</c> persistence.
    /// Returns <see langword="null"/> when legacy manual mode is active so old R1/R2 projects remain unaffected.
    /// </summary>
    public K2LoadingDraftState? CaptureK2LoadingDraft()
    {
        if (!_useK2LoadCaseMode)
        {
            return null;
        }

        return new K2LoadingDraftState(
            UseK2LoadCaseMode: true,
            LoadCase: _selectedLoadCase,
            LoadingPath: EffectiveLoadingPath,
            BendingAxis: _selectedLoadCase == FsmLoadCase.PureCompression ? null : _selectedBendingAxis,
            BendingDirection: _selectedLoadCase == FsmLoadCase.PureCompression ? 0 : _bendingDirection,
            FixedAxialForceN: FixedAxialForceN,
            K2AxialForceText: _k2AxialForceText,
            K2ReferenceMomentMagnitudeText: _k2ReferenceMomentMagnitudeText,
            AverageAxialStressHelperText: _averageAxialStressHelperText);
    }

    /// <summary>
    /// Restores the K2-R3 structured loading draft state. When <paramref name="draft"/> is
    /// <see langword="null"/> (e.g. reopening a legacy R1/R2 project), resets structured mode to off
    /// so the existing legacy centroidal/nodal draft path is preserved.
    /// </summary>
    public void RestoreK2LoadingDraft(K2LoadingDraftState? draft)
    {
        _suppressChangeNotification = true;
        try
        {
            if (draft is null || !draft.UseK2LoadCaseMode)
            {
                _useK2LoadCaseMode = false;
                _selectedLoadCase = FsmLoadCase.PureCompression;
                _selectedLoadingPath = FsmLoadingPath.FixedAxialForce;
                _selectedBendingAxis = CoordinateAxis.SectionHorizontalX;
                _bendingDirection = 1;
                _k2AxialForceText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalForceN(10_000.0, _forceUnit));
                _k2ReferenceMomentMagnitudeText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(1_000_000.0, _momentUnit));
                _averageAxialStressHelperText = string.Empty;
                InvalidatePreviewCache();
            }
            else
            {
                _useK2LoadCaseMode = true;
                _selectedLoadingKind = LoadingInputKind.CentroidalResultants;
                _selectedLoadCase = Enum.IsDefined(draft.LoadCase) ? draft.LoadCase : FsmLoadCase.PureCompression;
                _selectedLoadingPath = IsCombinedLoadCase && Enum.IsDefined(draft.LoadingPath)
                    ? draft.LoadingPath
                    : FsmLoadingPath.FixedAxialForce;
                _selectedBendingAxis = draft.BendingAxis is CoordinateAxis.SectionHorizontalX or CoordinateAxis.SectionVerticalZ
                    ? draft.BendingAxis.Value
                    : CoordinateAxis.SectionHorizontalX;
                _bendingDirection = draft.BendingDirection < 0 ? -1 : 1;

                if (!string.IsNullOrWhiteSpace(draft.K2AxialForceText))
                {
                    _k2AxialForceText = draft.K2AxialForceText;
                }
                else if (draft.FixedAxialForceN is { } canonicalN0 && double.IsFinite(canonicalN0))
                {
                    _k2AxialForceText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalForceN(canonicalN0, _forceUnit));
                }
                else
                {
                    _k2AxialForceText = string.Empty;
                }

                _k2ReferenceMomentMagnitudeText = draft.K2ReferenceMomentMagnitudeText ?? string.Empty;
                _averageAxialStressHelperText = draft.AverageAxialStressHelperText ?? string.Empty;
                InvalidatePreviewCache();
            }

            OnPropertyChanged(nameof(SelectedLoadingKind));
            OnPropertyChanged(nameof(IsCentroidalMode));
            OnPropertyChanged(nameof(IsNodalStressMode));
            OnPropertyChanged(nameof(SelectedLoadCase));
            OnPropertyChanged(nameof(SelectedLoadingPath));
            OnPropertyChanged(nameof(SelectedBendingAxis));
            OnPropertyChanged(nameof(BendingDirection));
            OnPropertyChanged(nameof(K2AxialForceText));
            OnPropertyChanged(nameof(K2ReferenceMomentMagnitudeText));
            OnPropertyChanged(nameof(AverageAxialStressHelperText));
            RaiseK2ModeVisibilityProperties();
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: false, changeReason: null);
    }

    public void SelectK2LoadCase(FsmLoadCase loadCase)
    {
        if (!Enum.IsDefined(loadCase))
        {
            return;
        }

        bool wasStructured = _useK2LoadCaseMode;
        bool wasCombined = IsCombinedLoadCase;
        FsmLoadCase previousCase = _selectedLoadCase;

        if (wasStructured && previousCase == loadCase)
        {
            return;
        }

        _suppressChangeNotification = true;
        try
        {
            _useK2LoadCaseMode = true;
            if (_selectedLoadingKind != LoadingInputKind.CentroidalResultants)
            {
                _selectedLoadingKind = LoadingInputKind.CentroidalResultants;
                OnPropertyChanged(nameof(SelectedLoadingKind));
                OnPropertyChanged(nameof(IsCentroidalMode));
                OnPropertyChanged(nameof(IsNodalStressMode));
            }

            _selectedLoadCase = loadCase;

            // Combined load cases default to Fixed Axial Force when entered from pure compression or pure bending.
            if (loadCase is FsmLoadCase.CompressionBending or FsmLoadCase.TensionBending)
            {
                if (!wasStructured || !wasCombined)
                {
                    _selectedLoadingPath = FsmLoadingPath.FixedAxialForce;
                }

                AdjustAxialTextSignForCaseSwitch(loadCase);
            }

            OnPropertyChanged(nameof(UseK2LoadCaseMode));
            OnPropertyChanged(nameof(SelectedLoadCase));
            OnPropertyChanged(nameof(SelectedLoadingPath));
            OnPropertyChanged(nameof(K2AxialForceText));
            RaiseK2ModeVisibilityProperties();
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: $"K2 load case switched to {loadCase}.");
    }

    /// <summary>
    /// Explicitly rejects any attempt to select PrincipalAxes (M11/M22) while A-01 remains unverified.
    /// </summary>
    public bool TrySelectMomentAxisConvention(MomentAxisConvention requestedConvention, out Diagnostic? rejectionDiagnostic)
    {
        if (requestedConvention == MomentAxisConvention.CentroidalGeometricAxes)
        {
            _a01AttemptDiagnostic = null;
            rejectionDiagnostic = null;
            Revalidate(notifyParent: false, changeReason: null);
            return true;
        }

        rejectionDiagnostic = Diagnostic.Create(
            EditorDiagnosticCodes.PrincipalAxesLockedA01,
            DiagnosticSeverity.Error,
            AnalysisStage.InputValidation,
            A01LockNotice);
        _a01AttemptDiagnostic = rejectionDiagnostic;
        Revalidate(notifyParent: false, changeReason: null);
        return false;
    }

    public void ClearPrincipalAxisAttemptNotice()
    {
        if (_a01AttemptDiagnostic is not null)
        {
            _a01AttemptDiagnostic = null;
            Revalidate(notifyParent: false, changeReason: null);
        }
    }

    /// <summary>
    /// Synchronizes per-node stress rows and K2-R3 reference stress preview with the active section mesh.
    /// Preserves fixed axial force N0 when the section changes, recomputing N0 / A and re-preparing preview.
    /// </summary>
    public void SyncWithMesh(SectionMesh? mesh)
    {
        _currentMesh = mesh;
        _currentMeshAreaMm2 = mesh is null ? 0.0 : ComputeMidlineAreaMm2(mesh);

        var previousValues = new Dictionary<int, string>(NodalStressRows.Count);
        foreach (NodalStressRowViewModel row in NodalStressRows)
        {
            previousValues[row.NodeId] = row.StressMpaText;
        }

        NodalStressRows.Clear();
        if (mesh is not null)
        {
            double defaultStress = EditorInputParsing.TryParseFiniteDouble(_uniformStressFillText, "Uniform stress", out double parsedFill, out _)
                ? parsedFill
                : 1.0;

            foreach (SectionNode node in mesh.Nodes)
            {
                var row = new NodalStressRowViewModel(node.Id, node.XMm, node.ZMm, defaultStress, OnNodalStressRowChanged);
                if (previousValues.TryGetValue(node.Id, out string? existingText))
                {
                    row.StressMpaText = existingText;
                }

                NodalStressRows.Add(row);
            }
        }

        ApplyAverageAxialStressCommand.RaiseCanExecuteChanged();
        Revalidate(notifyParent: false, changeReason: null);
    }

    public void ApplyAverageAxialStressHelper()
    {
        if (!ShowAverageAxialStressHelper || _currentMeshAreaMm2 <= 0.0)
        {
            return;
        }

        if (!EditorInputParsing.TryParseFiniteDouble(_averageAxialStressHelperText, "Average axial stress σ_avg", out double sigmaAvgMpa, out Diagnostic? error))
        {
            if (error is not null)
            {
                var diags = new List<Diagnostic>(_diagnostics) { error };
                _diagnostics = Array.AsReadOnly(diags.ToArray());
                ReplaceErrors(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    [nameof(AverageAxialStressHelperText)] = [error.Reason]
                });
                OnPropertyChanged(nameof(Diagnostics));
            }

            return;
        }

        double canonicalN0 = sigmaAvgMpa * _currentMeshAreaMm2;
        if (!double.IsFinite(canonicalN0))
        {
            return;
        }

        double inDisplayUnit = EditorUnitConverter.FromCanonicalForceN(canonicalN0, _forceUnit);
        K2AxialForceText = EditorInputParsing.FormatNumber(inDisplayUnit);
    }

    public void ApplyAdr06PureBendingPreset()
    {
        _suppressChangeNotification = true;
        try
        {
            _useK2LoadCaseMode = false;
            _selectedLoadingKind = LoadingInputKind.CentroidalResultants;
            _loadingId = "load-pure-bending-mx1";
            _source = "ADR06 default pure bending +Mx = 1 kN*m";
            _axialForceText = "0";
            _momentXText = EditorInputParsing.FormatNumber(EditorUnitConverter.FromCanonicalMomentNmm(1_000_000.0, _momentUnit));
            _momentZText = "0";
            _a01AttemptDiagnostic = null;

            RaiseK2ModeVisibilityProperties();
            OnPropertyChanged(nameof(SelectedLoadingKind));
            OnPropertyChanged(nameof(IsCentroidalMode));
            OnPropertyChanged(nameof(IsNodalStressMode));
            OnPropertyChanged(nameof(LoadingId));
            OnPropertyChanged(nameof(Source));
            OnPropertyChanged(nameof(AxialForceText));
            OnPropertyChanged(nameof(MomentXText));
            OnPropertyChanged(nameof(MomentZText));
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: "Applied ADR06 pure bending (+Mx = 1 kN*m) reference load.");
    }

    public void ApplyUniformNodalStress(double stressMpa)
    {
        UnitConverter.RequireFinite(stressMpa, nameof(stressMpa));
        _suppressChangeNotification = true;
        try
        {
            _useK2LoadCaseMode = false;
            _selectedLoadingKind = LoadingInputKind.NodalLongitudinalStress;
            _loadingId = $"load-uniform-stress-{stressMpa.ToString("G6", CultureInfo.InvariantCulture)}mpa";
            _source = $"Uniform nodal longitudinal stress = {stressMpa.ToString("G12", CultureInfo.InvariantCulture)} MPa";
            _uniformStressFillText = EditorInputParsing.FormatNumber(stressMpa);
            foreach (NodalStressRowViewModel row in NodalStressRows)
            {
                row.SetStressSilently(stressMpa);
            }

            RaiseK2ModeVisibilityProperties();
            OnPropertyChanged(nameof(SelectedLoadingKind));
            OnPropertyChanged(nameof(IsCentroidalMode));
            OnPropertyChanged(nameof(IsNodalStressMode));
            OnPropertyChanged(nameof(LoadingId));
            OnPropertyChanged(nameof(Source));
            OnPropertyChanged(nameof(UniformStressFillText));
        }
        finally
        {
            _suppressChangeNotification = false;
        }

        Revalidate(notifyParent: true, changeReason: $"Applied uniform nodal stress ({stressMpa.ToString("G12", CultureInfo.InvariantCulture)} MPa).");
    }

    private void AdjustAxialTextSignForCaseSwitch(FsmLoadCase targetCase)
    {
        bool parsedOk = EditorInputParsing.TryParseFiniteDouble(_k2AxialForceText, "N", out double currentDisplay, out _);
        double defaultDisplayMag = EditorUnitConverter.FromCanonicalForceN(10_000.0, _forceUnit);

        if (targetCase == FsmLoadCase.CompressionBending)
        {
            if (!parsedOk)
            {
                _k2AxialForceText = EditorInputParsing.FormatNumber(defaultDisplayMag);
            }
            else if (currentDisplay < 0.0)
            {
                _k2AxialForceText = EditorInputParsing.FormatNumber(Math.Abs(currentDisplay));
            }
        }
        else if (targetCase == FsmLoadCase.TensionBending)
        {
            if (!parsedOk || currentDisplay == 0.0)
            {
                _k2AxialForceText = EditorInputParsing.FormatNumber(-defaultDisplayMag);
            }
            else if (currentDisplay > 0.0)
            {
                _k2AxialForceText = EditorInputParsing.FormatNumber(-currentDisplay);
            }
        }
    }

    private void ApplyUniformNodalStressFromField()
    {
        if (!EditorInputParsing.TryParseFiniteDouble(_uniformStressFillText, "Uniform nodal stress", out double stressMpa, out Diagnostic? error))
        {
            if (error is not null)
            {
                _diagnostics = [error];
                ReplaceErrors(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
                {
                    [nameof(UniformStressFillText)] = [error.Reason]
                });
                OnPropertyChanged(nameof(Diagnostics));
            }

            return;
        }

        ApplyUniformNodalStress(stressMpa);
    }

    private void OnNodalStressRowChanged(int nodeId)
    {
        if (_suppressChangeNotification)
        {
            return;
        }

        Revalidate(notifyParent: true, changeReason: $"Nodal longitudinal stress changed at node {nodeId}.");
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Language switch refreshes display labels only; never re-validates, mutates drafts, or calls PrepareLoading.
        OnPropertyChanged(nameof(A01LockNotice));
        OnPropertyChanged(nameof(SignConventionNotice));
        OnPropertyChanged(nameof(CanonicalLoadingSummary));
        OnPropertyChanged(nameof(K2AxialSignHint));
        OnPropertyChanged(nameof(K2BendingSignHint));
        OnPropertyChanged(nameof(K2LoadingPathHint));
        OnPropertyChanged(nameof(K2AxialForceFieldLabel));
        OnPropertyChanged(nameof(K2ReferenceMomentMagnitudeFieldLabel));
        OnPropertyChanged(nameof(K2SignedReferenceMomentPreview));
        OnPropertyChanged(nameof(FixedAxialAverageStressReadout));
        OnPropertyChanged(nameof(PreviewNormalizedLoadText));
        OnPropertyChanged(nameof(PreviewFixedStressText));
        OnPropertyChanged(nameof(PreviewVariableStressText));
    }

    private void RaiseK2ModeVisibilityProperties()
    {
        OnPropertyChanged(nameof(UseK2LoadCaseMode));
        OnPropertyChanged(nameof(IsK2LoadCaseMode));
        OnPropertyChanged(nameof(IsLegacyManualMode));
        OnPropertyChanged(nameof(IsPureCompressionSelected));
        OnPropertyChanged(nameof(IsPureBendingSelected));
        OnPropertyChanged(nameof(IsCompressionBendingSelected));
        OnPropertyChanged(nameof(IsTensionBendingSelected));
        OnPropertyChanged(nameof(IsCombinedLoadCase));
        OnPropertyChanged(nameof(EffectiveLoadingPath));
        OnPropertyChanged(nameof(ShowLoadingPathSelector));
        OnPropertyChanged(nameof(IsFixedAxialPathSelected));
        OnPropertyChanged(nameof(IsProportionalCombinedPathSelected));
        OnPropertyChanged(nameof(ShowBendingControls));
        OnPropertyChanged(nameof(ShowK2AxialForceInput));
        OnPropertyChanged(nameof(ShowAverageAxialStressHelper));
        OnPropertyChanged(nameof(ShowK2ReferenceMomentMagnitudeInput));
        OnPropertyChanged(nameof(ShowPureCompressionAutoNote));
        OnPropertyChanged(nameof(ShowPureBendingAutoNote));
        OnPropertyChanged(nameof(IsAxisHorizontalXSelected));
        OnPropertyChanged(nameof(IsAxisVerticalZSelected));
        OnPropertyChanged(nameof(IsBendingPositiveSelected));
        OnPropertyChanged(nameof(IsBendingNegativeSelected));
        OnPropertyChanged(nameof(K2AxialSignHint));
        OnPropertyChanged(nameof(K2BendingSignHint));
        OnPropertyChanged(nameof(K2LoadingPathHint));
        OnPropertyChanged(nameof(K2AxialForceFieldLabel));
        OnPropertyChanged(nameof(K2ReferenceMomentMagnitudeFieldLabel));
        OnPropertyChanged(nameof(K2SignedReferenceMomentPreview));
        OnPropertyChanged(nameof(FixedAxialAverageStressReadout));
        ApplyAverageAxialStressCommand.RaiseCanExecuteChanged();
    }

    private void InvalidatePreviewCache()
    {
        _lastPreviewMesh = null;
        _lastPreviewMeshHash = null;
        _lastPreviewRequest = null;
        _lastPreviewDiagnostics = [];
        _lastPreviewSucceeded = false;
    }

    private void Revalidate(bool notifyParent, string? changeReason)
    {
        var diagnostics = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        if (_a01AttemptDiagnostic is not null)
        {
            diagnostics.Add(_a01AttemptDiagnostic);
        }

        LoadingDefinition? builtLegacy = null;
        _validatedLoadingRequest = null;
        _parsedFixedAxialForceN = null;

        if (_useK2LoadCaseMode)
        {
            ValidateStructuredK2Loading(diagnostics, fieldErrors);
        }
        else
        {
            ClearStructuredPreview();
            builtLegacy = ValidateLegacyLoading(diagnostics, fieldErrors);
        }

        _validatedLoading = builtLegacy;
        _diagnostics = Array.AsReadOnly(diagnostics.ToArray());
        ReplaceErrors(fieldErrors);

        OnPropertyChanged(nameof(ValidatedLoading));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(Diagnostics));
        OnPropertyChanged(nameof(CanonicalLoadingSummary));
        OnPropertyChanged(nameof(FixedAxialForceN));
        OnPropertyChanged(nameof(EffectiveFixedAxialForceN));
        OnPropertyChanged(nameof(CurrentLoadingRequest));
        OnPropertyChanged(nameof(CurrentLoadingPreview));
        OnPropertyChanged(nameof(HasLoadingPreview));
        OnPropertyChanged(nameof(HasFixedStressPreview));
        OnPropertyChanged(nameof(HasPreviewStressRows));
        OnPropertyChanged(nameof(K2SignedReferenceMomentPreview));
        OnPropertyChanged(nameof(FixedAxialAverageStressReadout));
        OnPropertyChanged(nameof(PreviewNormalizedLoadText));
        OnPropertyChanged(nameof(PreviewFixedStressText));
        OnPropertyChanged(nameof(PreviewVariableStressText));
        ApplyAverageAxialStressCommand.RaiseCanExecuteChanged();

        if (notifyParent && !_suppressChangeNotification)
        {
            InputChanged?.Invoke(this, changeReason ?? string.Empty);
        }
    }

    private void ValidateStructuredK2Loading(
        List<Diagnostic> diagnostics,
        Dictionary<string, IReadOnlyList<string>> fieldErrors)
    {
        FsmLoadingRequest? request = null;

        if (_selectedLoadCase == FsmLoadCase.PureCompression)
        {
            request = new FsmLoadingRequest(
                LoadCase: FsmLoadCase.PureCompression,
                LoadingPath: FsmLoadingPath.Proportional,
                BendingAxis: null,
                BendingDirection: 0,
                AxialForceN: null,
                ReferenceMomentMagnitudeNmm: null);
        }
        else if (_selectedLoadCase == FsmLoadCase.PureBending)
        {
            if (_selectedBendingAxis is not (CoordinateAxis.SectionHorizontalX or CoordinateAxis.SectionVerticalZ))
            {
                AddFieldError(fieldErrors, diagnostics, nameof(SelectedBendingAxis), EditorDiagnosticCodes.K2BendingAxisRequired,
                    "Pure bending requires centroidal geometric axis Mx (SectionHorizontalX) or Mz (SectionVerticalZ).");
            }
            else
            {
                request = new FsmLoadingRequest(
                    LoadCase: FsmLoadCase.PureBending,
                    LoadingPath: FsmLoadingPath.Proportional,
                    BendingAxis: _selectedBendingAxis,
                    BendingDirection: _bendingDirection < 0 ? -1 : 1,
                    AxialForceN: null,
                    ReferenceMomentMagnitudeNmm: null);
            }
        }
        else
        {
            bool isCompression = _selectedLoadCase == FsmLoadCase.CompressionBending;
            bool isFixed = _selectedLoadingPath == FsmLoadingPath.FixedAxialForce;

            if (_selectedBendingAxis is not (CoordinateAxis.SectionHorizontalX or CoordinateAxis.SectionVerticalZ))
            {
                AddFieldError(fieldErrors, diagnostics, nameof(SelectedBendingAxis), EditorDiagnosticCodes.K2BendingAxisRequired,
                    "Combined bending requires centroidal geometric axis Mx (SectionHorizontalX) or Mz (SectionVerticalZ).");
            }

            bool nOk = EditorInputParsing.TryParseFiniteDouble(_k2AxialForceText, isFixed ? "Fixed axial force N0" : "Reference axial force Nref", out double rawN, out Diagnostic? nErr);
            double canonicalN = 0.0;
            if (!nOk)
            {
                if (nErr is not null)
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(K2AxialForceText), nErr);
                }
            }
            else
            {
                canonicalN = EditorUnitConverter.ToCanonicalForceN(rawN, _forceUnit);
                if (!double.IsFinite(canonicalN))
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(K2AxialForceText), EditorDiagnosticCodes.OutOfRangeValue,
                        "Axial force overflows canonical N range.");
                    nOk = false;
                }
                else
                {
                    if (canonicalN == 0.0)
                    {
                        canonicalN = 0.0; // normalize -0.0
                    }

                    if (isCompression)
                    {
                        if (isFixed && canonicalN < 0.0)
                        {
                            AddFieldError(fieldErrors, diagnostics, nameof(K2AxialForceText), EditorDiagnosticCodes.K2AxialSignMismatch,
                                "Compression + Bending requires non-negative axial force (+ compression, or 0 for zero-preload verification). Switch to Tension + Bending for negative tension.");
                            nOk = false;
                        }
                        else if (!isFixed && canonicalN <= 0.0)
                        {
                            AddFieldError(fieldErrors, diagnostics, nameof(K2AxialForceText), EditorDiagnosticCodes.K2AxialSignMismatch,
                                "Proportional Compression + Bending requires positive compressive reference axial force Nref > 0.");
                            nOk = false;
                        }
                    }
                    else
                    {
                        if (canonicalN >= 0.0)
                        {
                            AddFieldError(fieldErrors, diagnostics, nameof(K2AxialForceText), EditorDiagnosticCodes.K2AxialSignMismatch,
                                "Tension + Bending requires negative axial force (tension is negative, e.g. -10 kN). Switch to Compression + Bending for compressive or zero axial force.");
                            nOk = false;
                        }
                    }
                }
            }

            if (nOk && isFixed)
            {
                _parsedFixedAxialForceN = canonicalN;
            }

            double? refMomentMagNmm = null;
            bool mOk = true;
            if (!isFixed)
            {
                mOk = EditorInputParsing.TryParseFiniteDouble(_k2ReferenceMomentMagnitudeText, "Reference moment magnitude |Mref|", out double rawMag, out Diagnostic? mErr);
                if (!mOk)
                {
                    if (mErr is not null)
                    {
                        AddFieldError(fieldErrors, diagnostics, nameof(K2ReferenceMomentMagnitudeText), mErr);
                    }
                }
                else
                {
                    double canonicalMag = EditorUnitConverter.ToCanonicalMomentNmm(rawMag, _momentUnit);
                    if (!double.IsFinite(canonicalMag) || canonicalMag <= 0.0)
                    {
                        AddFieldError(fieldErrors, diagnostics, nameof(K2ReferenceMomentMagnitudeText), EditorDiagnosticCodes.K2ReferenceMomentInvalid,
                            "Proportional combined bending requires a strictly positive reference moment magnitude |Mref| > 0 (sign is determined by bending direction).");
                        mOk = false;
                    }
                    else
                    {
                        refMomentMagNmm = canonicalMag;
                    }
                }
            }

            if (nOk && mOk && !diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            {
                request = new FsmLoadingRequest(
                    LoadCase: _selectedLoadCase,
                    LoadingPath: _selectedLoadingPath,
                    BendingAxis: _selectedBendingAxis,
                    BendingDirection: _bendingDirection < 0 ? -1 : 1,
                    AxialForceN: canonicalN,
                    ReferenceMomentMagnitudeNmm: refMomentMagNmm);
            }
        }

        _validatedLoadingRequest = request;

        if (request is null || diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            ClearStructuredPreview();
            return;
        }

        if (_currentMesh is null)
        {
            ClearStructuredPreview();
            diagnostics.Add(Diagnostic.Create(
                EditorDiagnosticCodes.MeshGenerationFailed,
                DiagnosticSeverity.Error,
                AnalysisStage.ReferenceStress,
                "A valid section mesh is required before K2-R3 loading preview can be prepared."));
            return;
        }

        if (_loadingPreviewService is null)
        {
            ClearStructuredPreview();
            diagnostics.Add(Diagnostic.Create(
                EditorDiagnosticCodes.K2PreviewServiceUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.ReferenceStress,
                _labels.Text(EditorKeys.K2R3PreviewServiceMissing)));
            return;
        }

        bool canReuseCache = _lastPreviewMesh is not null &&
                             ReferenceEquals(_lastPreviewMesh, _currentMesh) &&
                             string.Equals(_lastPreviewMeshHash, _currentMesh.ContentHash, StringComparison.Ordinal) &&
                             Equals(_lastPreviewRequest, request);

        if (!canReuseCache)
        {
            PrepareStructuredPreview(_currentMesh, request);
        }

        if (_lastPreviewDiagnostics.Count > 0)
        {
            diagnostics.AddRange(_lastPreviewDiagnostics);
        }

        if (!_lastPreviewSucceeded || _currentLoadingPreview is null)
        {
            if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            {
                diagnostics.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.K2PreviewServiceUnavailable,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    "Loading preview service failed to prepare normalized K2-R3 loading."));
            }
        }
    }

    private void PrepareStructuredPreview(SectionMesh mesh, FsmLoadingRequest request)
    {
        _lastPreviewMesh = mesh;
        _lastPreviewMeshHash = mesh.ContentHash;
        _lastPreviewRequest = request;
        _lastPreviewDiagnostics = [];
        _lastPreviewSucceeded = false;

        OperationResult<FsmLoadingPreview> previewRes;
        try
        {
            previewRes = _loadingPreviewService!.PrepareLoading(mesh, request);
        }
        catch (Exception ex)
        {
            _currentLoadingPreview = null;
            PreviewStressRows.Clear();
            _lastPreviewDiagnostics =
            [
                Diagnostic.Create(
                    EditorDiagnosticCodes.K2PreviewServiceUnavailable,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Loading preview preparation failed: {ex.Message}")
            ];
            return;
        }

        if (!previewRes.IsSuccess || previewRes.Value is not { } preview)
        {
            _currentLoadingPreview = null;
            PreviewStressRows.Clear();
            _lastPreviewDiagnostics = previewRes.Diagnostics.Count > 0
                ? previewRes.Diagnostics
                : [Diagnostic.Create(
                    EditorDiagnosticCodes.K2PreviewServiceUnavailable,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    "Loading preview service rejected the loading request.")];
            return;
        }

        var integrityErrors = ValidatePreviewIntegrity(mesh, request, preview);
        if (integrityErrors.Count > 0)
        {
            _currentLoadingPreview = null;
            PreviewStressRows.Clear();
            _lastPreviewDiagnostics = integrityErrors;
            return;
        }

        _currentLoadingPreview = preview;
        _lastPreviewDiagnostics = previewRes.Diagnostics;
        _lastPreviewSucceeded = true;
        RebuildPreviewStressRows(mesh, preview);
    }

    private static IReadOnlyList<Diagnostic> ValidatePreviewIntegrity(
        SectionMesh mesh,
        FsmLoadingRequest request,
        FsmLoadingPreview preview)
    {
        var errors = new List<Diagnostic>();

        if (preview.VariableLoading is null || preview.VariableStress is null)
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.K2PreviewServiceUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.ReferenceStress,
                "Loading preview is missing normalized variable loading or variable stress."));
            return errors;
        }

        if (request.LoadingPath == FsmLoadingPath.FixedAxialForce)
        {
            if (preview.FixedAxialForceN is not { } n0 || !double.IsFinite(n0) || preview.FixedStress is null)
            {
                errors.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.K2PreviewServiceUnavailable,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    "Fixed-axial loading preview must supply a finite FixedAxialForceN and FixedStress."));
                return errors;
            }
        }
        else if (preview.FixedAxialForceN is not null || preview.FixedStress is not null)
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.K2PreviewServiceUnavailable,
                DiagnosticSeverity.Error,
                AnalysisStage.ReferenceStress,
                "Proportional loading preview must have null FixedAxialForceN and null FixedStress."));
            return errors;
        }

        if (!CoversExactMeshNodes(mesh, preview.VariableStress.NodalStresses))
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.NodalStressIncomplete,
                DiagnosticSeverity.Error,
                AnalysisStage.ReferenceStress,
                "Variable reference stress preview does not match active mesh node IDs."));
        }

        if (preview.FixedStress is not null && !CoversExactMeshNodes(mesh, preview.FixedStress.NodalStresses))
        {
            errors.Add(Diagnostic.Create(
                EditorDiagnosticCodes.NodalStressIncomplete,
                DiagnosticSeverity.Error,
                AnalysisStage.ReferenceStress,
                "Fixed reference stress preview does not match active mesh node IDs."));
        }

        return errors;
    }

    private static bool CoversExactMeshNodes(SectionMesh mesh, IReadOnlyList<NodalStressEntry> entries)
    {
        if (entries.Count != mesh.Nodes.Count)
        {
            return false;
        }

        var seen = new HashSet<int>(entries.Count);
        foreach (NodalStressEntry entry in entries)
        {
            if (!double.IsFinite(entry.LongitudinalStressMpa) ||
                !mesh.ExternalNodeIdToIndex.ContainsKey(entry.NodeId) ||
                !seen.Add(entry.NodeId))
            {
                return false;
            }
        }

        return seen.Count == mesh.Nodes.Count;
    }

    private void RebuildPreviewStressRows(SectionMesh mesh, FsmLoadingPreview preview)
    {
        PreviewStressRows.Clear();

        var varByNode = new Dictionary<int, double>(preview.VariableStress.NodalStresses.Count);
        foreach (NodalStressEntry entry in preview.VariableStress.NodalStresses)
        {
            varByNode[entry.NodeId] = entry.LongitudinalStressMpa;
        }

        Dictionary<int, double>? fixedByNode = null;
        if (preview.FixedStress is { NodalStresses: { } fixedEntries })
        {
            fixedByNode = new Dictionary<int, double>(fixedEntries.Count);
            foreach (NodalStressEntry entry in fixedEntries)
            {
                fixedByNode[entry.NodeId] = entry.LongitudinalStressMpa;
            }
        }

        foreach (SectionNode node in mesh.Nodes)
        {
            double varSigma = varByNode.TryGetValue(node.Id, out double v) ? v : 0.0;
            double? fixedSigma = fixedByNode is not null && fixedByNode.TryGetValue(node.Id, out double f) ? f : null;
            PreviewStressRows.Add(new K2PreviewStressNodeRow(node.Id, node.XMm, node.ZMm, fixedSigma, varSigma));
        }
    }

    private void ClearStructuredPreview()
    {
        _currentLoadingPreview = null;
        PreviewStressRows.Clear();
        InvalidatePreviewCache();
    }

    private LoadingDefinition? ValidateLegacyLoading(
        List<Diagnostic> diagnostics,
        Dictionary<string, IReadOnlyList<string>> fieldErrors)
    {
        if (string.IsNullOrWhiteSpace(_loadingId))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(LoadingId), EditorDiagnosticCodes.InputRequired, "Loading ID must be non-empty.");
        }

        if (string.IsNullOrWhiteSpace(_source))
        {
            AddFieldError(fieldErrors, diagnostics, nameof(Source), EditorDiagnosticCodes.InputRequired, "Loading source note must be non-empty.");
        }

        LoadingDefinition? built = null;
        if (_selectedLoadingKind == LoadingInputKind.CentroidalResultants)
        {
            bool nOk = EditorInputParsing.TryParseFiniteDouble(_axialForceText, "Axial Force N", out double rawN, out Diagnostic? nErr);
            if (!nOk && nErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(AxialForceText), nErr);

            bool mxOk = EditorInputParsing.TryParseFiniteDouble(_momentXText, "Moment Mx", out double rawMx, out Diagnostic? mxErr);
            if (!mxOk && mxErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(MomentXText), mxErr);

            bool mzOk = EditorInputParsing.TryParseFiniteDouble(_momentZText, "Moment Mz", out double rawMz, out Diagnostic? mzErr);
            if (!mzOk && mzErr is not null) AddFieldError(fieldErrors, diagnostics, nameof(MomentZText), mzErr);

            if (nOk && mxOk && mzOk)
            {
                double canonicalN = EditorUnitConverter.ToCanonicalForceN(rawN, _forceUnit);
                double canonicalMx = EditorUnitConverter.ToCanonicalMomentNmm(rawMx, _momentUnit);
                double canonicalMz = EditorUnitConverter.ToCanonicalMomentNmm(rawMz, _momentUnit);

                if (!double.IsFinite(canonicalN))
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(AxialForceText), EditorDiagnosticCodes.OutOfRangeValue, "Axial force N overflows canonical N range.");
                }

                if (!double.IsFinite(canonicalMx))
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(MomentXText), EditorDiagnosticCodes.OutOfRangeValue, "Moment Mx overflows canonical N*mm range.");
                }

                if (!double.IsFinite(canonicalMz))
                {
                    AddFieldError(fieldErrors, diagnostics, nameof(MomentZText), EditorDiagnosticCodes.OutOfRangeValue, "Moment Mz overflows canonical N*mm range.");
                }

                if (canonicalN == 0.0 && canonicalMx == 0.0 && canonicalMz == 0.0)
                {
                    diagnostics.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.ZeroReferenceLoadingWarning,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.InputValidation,
                        "All centroidal reference loads (N, Mx, Mz) are zero; elastic buckling requires a non-zero reference stress state."));
                }

                if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
                {
                    built = LoadingDefinition.FromCentroidalResultants(
                        id: _loadingId.Trim(),
                        centroidalLoading: new CentroidalLoadingInput(
                            axialForceN: canonicalN,
                            momentXMxNmm: canonicalMx,
                            momentZMzNmm: canonicalMz,
                            axisConvention: MomentAxisConvention.CentroidalGeometricAxes),
                        source: _source.Trim());
                }
            }
        }
        else
        {
            if (_currentMesh is null)
            {
                diagnostics.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.NodalStressIncomplete,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    "A valid section mesh is required before nodal longitudinal stresses can be validated."));
            }
            else if (NodalStressRows.Count != _currentMesh.Nodes.Count)
            {
                diagnostics.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.NodalStressIncomplete,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    $"Nodal stress table has {NodalStressRows.Count} rows, but active mesh requires exactly {_currentMesh.Nodes.Count} nodes."));
            }
            else
            {
                var entries = new List<NodalStressEntry>(NodalStressRows.Count);
                var seenIds = new HashSet<int>();
                bool anyNonZero = false;

                foreach (NodalStressRowViewModel row in NodalStressRows)
                {
                    if (!seenIds.Add(row.NodeId))
                    {
                        diagnostics.Add(Diagnostic.Create(
                            EditorDiagnosticCodes.NodalStressDuplicateNode,
                            DiagnosticSeverity.Error,
                            AnalysisStage.InputValidation,
                            $"Duplicate nodal stress entry for node ID {row.NodeId}.",
                            entityId: row.NodeId.ToString(CultureInfo.InvariantCulture)));
                        continue;
                    }

                    if (!_currentMesh.ExternalNodeIdToIndex.ContainsKey(row.NodeId))
                    {
                        diagnostics.Add(Diagnostic.Create(
                            EditorDiagnosticCodes.NodalStressIncomplete,
                            DiagnosticSeverity.Error,
                            AnalysisStage.InputValidation,
                            $"Nodal stress entry references unknown node ID {row.NodeId}.",
                            entityId: row.NodeId.ToString(CultureInfo.InvariantCulture)));
                        continue;
                    }

                    if (!EditorInputParsing.TryParseFiniteDouble(row.StressMpaText, $"Node {row.NodeId} stress σ", out double stressMpa, out Diagnostic? stressErr))
                    {
                        if (stressErr is not null)
                        {
                            diagnostics.Add(stressErr with { EntityId = row.NodeId.ToString(CultureInfo.InvariantCulture) });
                        }

                        continue;
                    }

                    if (stressMpa != 0.0)
                    {
                        anyNonZero = true;
                    }

                    entries.Add(new NodalStressEntry(row.NodeId, stressMpa));
                }

                if (!anyNonZero && entries.Count == _currentMesh.Nodes.Count)
                {
                    diagnostics.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.ZeroReferenceLoadingWarning,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.InputValidation,
                        "All nodal longitudinal stresses are zero; elastic buckling requires a non-zero reference stress state."));
                }

                if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
                {
                    built = LoadingDefinition.FromNodalStresses(
                        id: _loadingId.Trim(),
                        nodalStresses: entries,
                        source: _source.Trim());
                }
            }
        }

        return built;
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
        if (fieldErrors.TryGetValue(propertyName, out IReadOnlyList<string>? existing))
        {
            fieldErrors[propertyName] = [.. existing, diagnostic.Reason];
        }
        else
        {
            fieldErrors[propertyName] = [diagnostic.Reason];
        }
    }
}
