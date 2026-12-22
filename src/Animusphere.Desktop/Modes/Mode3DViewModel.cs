using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Modes.Localization;
using Animusphere.Desktop.Modes.Rendering;
using Animusphere.Desktop.Modes.Scene;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Modes;

public interface IModeLabeledOption : System.ComponentModel.INotifyPropertyChanged
{
    string Label { get; }
}

public sealed class ModeLabeledOption<T> : ObservableEditorObject, IModeLabeledOption
{
    private string _label;

    public ModeLabeledOption(string label, T value)
    {
        _label = label;
        Value = value;
    }

    public string Label
    {
        get => _label;
        internal set => SetProperty(ref _label, value);
    }

    public T Value { get; }

    public override string ToString() => _label;
}

public sealed class ModeSamplingDensityOption : ObservableEditorObject, IModeLabeledOption
{
    private string _label;

    public ModeSamplingDensityOption(
        string key,
        string label,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip)
    {
        Key = key;
        _label = label;
        LongitudinalSegmentsPerHalfWave = longitudinalSegmentsPerHalfWave;
        TransverseSegmentsPerStrip = transverseSegmentsPerStrip;
    }

    public string Key { get; }

    public string Label
    {
        get => _label;
        internal set => SetProperty(ref _label, value);
    }

    public int LongitudinalSegmentsPerHalfWave { get; }
    public int TransverseSegmentsPerStrip { get; }

    public override string ToString() => _label;
}

/// <summary>
/// Product-path ViewModel for the ALPHA-M 3D buckling mode view.
/// Strictly consumes single-source eigenpairs from <see cref="IWorkspaceResultAccessor"/>:
/// never reads files directly, never clamps indices, never interpolates missing vectors,
/// and never falls back to synthetic data. Clears the old 3D scene immediately on invalidation,
/// missing eigenvector, out-of-range index, or cross-source mismatch.
/// </summary>
public sealed class Mode3DViewModel : ObservableEditorObject, IDisposable
{
    private readonly IWorkspaceResultAccessor _workspace;
    private readonly ILocalizationService _localization;
    private readonly CfsmModeEvidenceViewModel _cfsmEvidence;
    private readonly string _defaultExportDirectory;
    private readonly Lock _syncGate = new();

    private CancellationTokenSource? _activeSyncCts;
    private long _syncGeneration;
    private int _discardedStaleSceneCount;

    private ModeRenderScene? _activeScene;
    private string? _clearedDiagnosticCode;
    private string? _clearedDetailMessage;
    private string? _stickyRejectionCode;
    private string? _stickyRejectionDetail;
    private long _stickyRejectionEditVersion = -1;
    private string? _lastModelSignature;

    private bool _suppressOptionRebuild;
    private bool _disposed;

    // Localized option collections
    private IReadOnlyList<ModeSamplingDensityOption> _densityOptions = [];
    private IReadOnlyList<ModeLabeledOption<ModeSurfaceDisplayMode>> _displayModeOptions = [];
    private IReadOnlyList<ModeLabeledOption<ModeColorMapKind>> _colorMapOptions = [];
    private IReadOnlyList<ModeLabeledOption<ModeDisplacementComponent>> _componentOptions = [];
    private IReadOnlyList<ModeLabeledOption<ModeProjectionKind>> _projectionOptions = [];

    // Display & interaction settings (preserved across language switches!)
    private ModeSamplingDensityOption _selectedDensityOption = null!;
    private ModeLabeledOption<ModeSurfaceDisplayMode> _selectedDisplayModeOption = null!;
    private ModeLabeledOption<ModeColorMapKind> _selectedColorMapOption = null!;
    private ModeLabeledOption<ModeDisplacementComponent> _selectedComponentOption = null!;
    private ModeLabeledOption<ModeProjectionKind> _selectedProjectionOption = null!;

    private bool _reverseLongitudinalDisplay;
    private double _deformationScale = 1.25;
    private int _modeDirectionSign = 1;
    private bool _showSectionNodes = true;
    private bool _showUndeformedOverlay = true;
    private bool _showSlicePlane;
    private double _sliceRatioY = 0.50;
    private bool _showOrientationTriad = true;
    private bool _showWorldAxes = true;

    // Animation state
    private bool _isAnimating;
    private double _animationSpeedHz = 0.85;
    private double _animationPhaseRadians;
    private float _animationFactor = 1.0f;

    // Telemetry, hover pick, and export feedback
    private ModeRenderStats? _lastRenderStats;
    private double _lastTotalPresentMs;
    private double _lastRollingP95Ms;
    private double _lastDpiScale = 1.0;
    private ModePickHitResult _lastPick;
    private string? _lastExportedPath;
    private bool _lastExportWasViewport;
    private string? _lastExportErrorCode;
    private string? _lastExportErrorDetail;

    public Mode3DViewModel(
        IWorkspaceResultAccessor workspace,
        ILocalizationService localization,
        string? defaultExportDirectory = null,
        ICfsmModeEvidenceWorkspace? cfsmEvidenceWorkspace = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(localization);

        _workspace = workspace;
        _localization = localization;
        _cfsmEvidence = new CfsmModeEvidenceViewModel(workspace, localization, cfsmEvidenceWorkspace);
        _defaultExportDirectory = string.IsNullOrWhiteSpace(defaultExportDirectory)
            ? Path.Combine(Environment.CurrentDirectory, "exports")
            : defaultExportDirectory.Trim();

        InitializeLocalizedOptions();

        _workspace.WorkspaceChanged += OnWorkspaceChanged;
        _workspace.SelectionChanged += OnSelectionChanged;
        _localization.LanguageChanged += OnLanguageChanged;
        _cfsmEvidence.ComponentShapeChanged += OnCfsmComponentShapeChanged;

        SynchronizeFromWorkspace();
    }

    public event Action<ModeRenderScene, bool>? SceneUpdated;
    public event Action<string, string>? SceneCleared;
    public event Action<ModeRenderOptions>? OptionsChanged;
    public event Action<ModeProjectionKind>? ProjectionChanged;

    public IWorkspaceResultAccessor Workspace => _workspace;
    public ILocalizationService Localization => _localization;
    public CfsmModeEvidenceViewModel CfsmEvidence => _cfsmEvidence;
    public string DefaultExportDirectory => _defaultExportDirectory;

    public ModeRenderScene? ActiveScene => _activeScene;
    public bool HasActiveScene => _activeScene is not null;
    public bool IsViewportCleared => _activeScene is null;
    public bool CanExportPng => _activeScene is not null;

    public string CompactHalfWaveReadout => _activeScene is { } s
        ? $"{s.Eigenpair.LengthMm.ToString("G5", CultureInfo.InvariantCulture)} mm" : "—";

    public string CompactModeOrderReadout => _activeScene is { } s
        ? $"#{s.SelectionKey.OriginalModeNumber}" : "—";

    public string CompactLambdaReadout => _activeScene is { } s
        ? $"λ = {s.Eigenpair.Mode.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture)}" : "—";

    public string CompactOverlayHeadline => _activeScene is { } s
        ? $"{s.Provenance.ModelId}  ·  M{s.SelectionKey.OriginalModeNumber}" : string.Empty;

    public string CompactOverlaySubline
    {
        get
        {
            if (_activeScene is not { } s) return string.Empty;
            string sym = s.Eigenpair.LengthKind == LengthParameterKind.HalfWavelength ? "a" : "L";
            string dir = _modeDirectionSign < 0 ? "-1" : "+1";
            return $"{sym} = {s.Eigenpair.LengthMm.ToString("G5", CultureInfo.InvariantCulture)} mm  |  λ = {s.Eigenpair.Mode.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture)}  |  ×{_deformationScale.ToString("F2", CultureInfo.InvariantCulture)} ({dir})";
        }
    }

    public bool CanStepPreviousMode => TryResolveAdjacentMode(-1, out _);
    public bool CanStepNextMode => TryResolveAdjacentMode(+1, out _);

    public void StepMode(int delta)
    {
        if (TryResolveAdjacentMode(delta, out ModeSelectionKey? nextKey) && nextKey is not null)
        {
            _ = _workspace.TrySelectMode(nextKey);
        }
    }

    private bool TryResolveAdjacentMode(int delta, out ModeSelectionKey? nextKey)
    {
        nextKey = null;
        if (_activeScene is not { } scene || _workspace.ActiveResult?.AnalysisResult is not { } ar)
        {
            return false;
        }

        int lenIdx = scene.SelectionKey.OriginalLengthIndex;
        if (lenIdx < 0 || lenIdx >= ar.Points.Count) return false;
        var modes = ar.Points[lenIdx].Modes;
        int curIdx = -1;
        for (int i = 0; i < modes.Count; i++)
        {
            if (modes[i].ModeIndex == scene.SelectionKey.OriginalModeNumber)
            {
                curIdx = i;
                break;
            }
        }

        int targetIdx = curIdx + delta;
        if (curIdx < 0 || targetIdx < 0 || targetIdx >= modes.Count) return false;
        BucklingMode targetMode = modes[targetIdx];
        ModeSelectionKey cur = scene.SelectionKey;
        nextKey = new ModeSelectionKey(
            cur.SourceKind,
            cur.DatasetId,
            cur.ModelId,
            cur.ResultDigestSha256,
            cur.LengthKind,
            cur.OriginalLengthIndex,
            targetMode.ModeIndex,
            targetMode.ClusterId > 0 ? targetMode.ClusterId.ToString(CultureInfo.InvariantCulture) : null,
            cur.ProjectVersion);
        return true;
    }
    public string? ClearedDiagnosticCode => _clearedDiagnosticCode;
    public int DiscardedStaleSceneCount => Volatile.Read(ref _discardedStaleSceneCount);
    public long CurrentSyncGeneration => Interlocked.Read(ref _syncGeneration);

    // Localized option collections
    public IReadOnlyList<ModeSamplingDensityOption> DensityOptions => _densityOptions;
    public IReadOnlyList<ModeLabeledOption<ModeSurfaceDisplayMode>> DisplayModeOptions => _displayModeOptions;
    public IReadOnlyList<ModeLabeledOption<ModeColorMapKind>> ColorMapOptions => _colorMapOptions;
    public IReadOnlyList<ModeLabeledOption<ModeDisplacementComponent>> ComponentOptions => _componentOptions;
    public IReadOnlyList<ModeLabeledOption<ModeProjectionKind>> ProjectionOptions => _projectionOptions;

    public ModeSamplingDensityOption SelectedDensityOption
    {
        get => _selectedDensityOption;
        set
        {
            if (value is not null && SetProperty(ref _selectedDensityOption, value) && !_suppressOptionRebuild)
            {
                SynchronizeFromWorkspace(forceFitCamera: false);
            }
        }
    }

    public bool ReverseLongitudinalDisplay
    {
        get => _reverseLongitudinalDisplay;
        set
        {
            if (SetProperty(ref _reverseLongitudinalDisplay, value) && !_suppressOptionRebuild)
            {
                SynchronizeFromWorkspace(forceFitCamera: false);
            }
        }
    }

    public bool CanReverseEndDisplay =>
        _activeScene is not null &&
        _activeScene.Eigenpair.EndCondition == EndConditionKind.SimplySupportedClamped &&
        _activeScene.Eigenpair.LengthKind == LengthParameterKind.PhysicalMemberLength;

    public ModeLabeledOption<ModeSurfaceDisplayMode> SelectedDisplayModeOption
    {
        get => _selectedDisplayModeOption;
        set
        {
            if (value is not null && SetProperty(ref _selectedDisplayModeOption, value) && !_suppressOptionRebuild)
            {
                NotifyOptionsChanged();
            }
        }
    }

    public ModeLabeledOption<ModeColorMapKind> SelectedColorMapOption
    {
        get => _selectedColorMapOption;
        set
        {
            if (value is not null && SetProperty(ref _selectedColorMapOption, value) && !_suppressOptionRebuild)
            {
                NotifyOptionsChanged();
            }
        }
    }

    public ModeLabeledOption<ModeDisplacementComponent> SelectedComponentOption
    {
        get => _selectedComponentOption;
        set
        {
            if (value is not null && SetProperty(ref _selectedComponentOption, value) && !_suppressOptionRebuild)
            {
                RaiseLegendProperties();
                NotifyOptionsChanged();
            }
        }
    }

    public ModeLabeledOption<ModeProjectionKind> SelectedProjectionOption
    {
        get => _selectedProjectionOption;
        set
        {
            if (value is not null && SetProperty(ref _selectedProjectionOption, value) && !_suppressOptionRebuild)
            {
                ProjectionChanged?.Invoke(value.Value);
            }
        }
    }

    public double DeformationScale
    {
        get => _deformationScale;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 3.0);
            if (SetProperty(ref _deformationScale, clamped))
            {
                OnPropertyChanged(nameof(DeformationScaleText));
                OnPropertyChanged(nameof(CompactOverlaySubline));
                NotifyOptionsChanged();
            }
        }
    }

    public int ModeDirectionSign
    {
        get => _modeDirectionSign;
        set
        {
            int normalized = value < 0 ? -1 : 1;
            if (SetProperty(ref _modeDirectionSign, normalized))
            {
                OnPropertyChanged(nameof(ModeDirectionText));
                OnPropertyChanged(nameof(ModeDirectionButtonLabel));
                OnPropertyChanged(nameof(OverlayMetricsText));
                NotifyOptionsChanged();
            }
        }
    }

    public bool ShowSectionNodes
    {
        get => _showSectionNodes;
        set { if (SetProperty(ref _showSectionNodes, value)) NotifyOptionsChanged(); }
    }

    public bool ShowUndeformedOverlay
    {
        get => _showUndeformedOverlay;
        set { if (SetProperty(ref _showUndeformedOverlay, value)) NotifyOptionsChanged(); }
    }

    public bool ShowSlicePlane
    {
        get => _showSlicePlane;
        set { if (SetProperty(ref _showSlicePlane, value)) NotifyOptionsChanged(); }
    }

    public double SliceRatioY
    {
        get => _sliceRatioY;
        set
        {
            double clamped = Math.Clamp(value, 0.08, 1.0);
            if (SetProperty(ref _sliceRatioY, clamped))
            {
                OnPropertyChanged(nameof(SliceRatioText));
                NotifyOptionsChanged();
            }
        }
    }

    public bool ShowOrientationTriad
    {
        get => _showOrientationTriad;
        set { if (SetProperty(ref _showOrientationTriad, value)) NotifyOptionsChanged(); }
    }

    public bool ShowWorldAxes
    {
        get => _showWorldAxes;
        set { if (SetProperty(ref _showWorldAxes, value)) NotifyOptionsChanged(); }
    }

    public bool IsAnimating
    {
        get => _isAnimating;
        set
        {
            if (value && _activeScene is null)
            {
                value = false;
            }

            if (SetProperty(ref _isAnimating, value))
            {
                OnPropertyChanged(nameof(AnimationToggleLabel));
                if (!value)
                {
                    _animationFactor = 1.0f;
                    OnPropertyChanged(nameof(AnimationPhaseText));
                    NotifyOptionsChanged();
                }
            }
        }
    }

    public double AnimationSpeedHz
    {
        get => _animationSpeedHz;
        set
        {
            double clamped = Math.Clamp(value, 0.25, 2.5);
            if (SetProperty(ref _animationSpeedHz, clamped))
            {
                OnPropertyChanged(nameof(AnimationSpeedText));
            }
        }
    }

    // Localized Header & Section Strings
    public string HeaderTitle => _localization.Get(ModesKeys.Header.Title);
    public string HeaderSubtitle => _localization.Get(ModesKeys.Header.Subtitle);
    public string ResetViewText => _localization.Get(ModesKeys.Header.ResetView);
    public string PresetIsometricText => _localization.Get(ModesKeys.Header.PresetIsometric);
    public string PresetFrontText => _localization.Get(ModesKeys.Header.PresetFront);
    public string PresetSideText => _localization.Get(ModesKeys.Header.PresetSide);
    public string PresetTopText => _localization.Get(ModesKeys.Header.PresetTop);
    public string PresetCloseEndText => _localization.Get(ModesKeys.Header.PresetCloseEnd);

    public string SectionProvenanceTitle => _localization.Get(ModesKeys.Section.Provenance);
    public string SectionDisplayTitle => _localization.Get(ModesKeys.Section.Display);
    public string SectionColormapTitle => _localization.Get(ModesKeys.Section.Colormap);
    public string SectionAnimationTitle => _localization.Get(ModesKeys.Section.Animation);
    public string SectionExportTitle => _localization.Get(ModesKeys.Section.Export);

    public string SamplingDensityLabel => _localization.Get(ModesKeys.Label.SamplingDensity);
    public string ReverseEndDisplayLabel => _localization.Get(ModesKeys.Label.ReverseEndDisplay);
    public string DisplayModeLabel => _localization.Get(ModesKeys.Label.DisplayMode);
    public string ShowNodesLabel => _localization.Get(ModesKeys.Label.ShowNodes);
    public string ShowUndeformedLabel => _localization.Get(ModesKeys.Label.ShowUndeformed);
    public string DeformationScaleLabel => _localization.Get(ModesKeys.Label.DeformationScale);
    public string ColormapLabel => _localization.Get(ModesKeys.Label.Colormap);
    public string ComponentLabel => _localization.Get(ModesKeys.Label.Component);
    public string ProjectionLabel => _localization.Get(ModesKeys.Label.Projection);
    public string ShowTriadLabel => _localization.Get(ModesKeys.Label.ShowTriad);
    public string ShowAxesLabel => _localization.Get(ModesKeys.Label.ShowAxes);
    public string ShowSliceLabel => _localization.Get(ModesKeys.Label.ShowSlice);
    public string SlicePositionLabel => _localization.Get(ModesKeys.Label.SlicePosition);
    public string AnimationSpeedLabel => _localization.Get(ModesKeys.Label.AnimSpeed);
    public string ExportViewportButtonText => _localization.Get(ModesKeys.Label.ExportViewportPng);
    public string ExportPanelButtonText => _localization.Get(ModesKeys.Label.ExportPanelPng);
    public string InteractionHintText => _localization.Get(ModesKeys.Label.InteractionHint);
    public string LegendRelativeNote => _localization.Get(ModesKeys.Legend.RelativeNote);
    public string DesignLockNoticeText => _localization.Get(ModesKeys.Label.DesignLockNotice);

    // Dynamic Provenance & Selection Readouts
    public string ProvenanceBadgeText
    {
        get
        {
            ResultProvenanceDescriptor? prov = _activeScene?.Provenance ?? _workspace.ActiveResult?.Provenance;
            return prov is null
                ? _localization.Get(ModesKeys.Source.None)
                : FormatProvenanceSource(prov);
        }
    }

    public string ProvenanceBadgeBackground => (_activeScene?.Provenance.SourceKind ?? _workspace.ActiveResult?.Provenance.SourceKind) switch
    {
        ResultSourceKind.FrozenMatlab or ResultSourceKind.ExternalImport => "#17344E",
        ResultSourceKind.Autonomous => "#064E3B",
        ResultSourceKind.Synthetic => "#4D3308",
        _ => "#262E3D"
    };

    public string ProvenanceBadgeBorder => (_activeScene?.Provenance.SourceKind ?? _workspace.ActiveResult?.Provenance.SourceKind) switch
    {
        ResultSourceKind.FrozenMatlab or ResultSourceKind.ExternalImport => "#3E8EDE",
        ResultSourceKind.Autonomous => "#10B981",
        ResultSourceKind.Synthetic => "#D99B26",
        _ => "#64748B"
    };

    public string ProvenanceBadgeForeground => (_activeScene?.Provenance.SourceKind ?? _workspace.ActiveResult?.Provenance.SourceKind) switch
    {
        ResultSourceKind.FrozenMatlab or ResultSourceKind.ExternalImport => "#CFE8FF",
        ResultSourceKind.Autonomous => "#A7F3D0",
        ResultSourceKind.Synthetic => "#FDE68A",
        _ => "#E2E8F0"
    };

    public string ClassificationBadgeText
    {
        get
        {
            ModeClassificationStatus status = _activeScene?.ClassificationStatus
                ?? _workspace.ActiveResult?.SummaryClassificationStatus
                ?? ModeClassificationStatus.Unclassified;
            return _localization.Format(ModesKeys.Classification.BannerBadgeFormat, FormatClassificationStatus(status));
        }
    }

    public string SourceLineText => _localization.Format(ModesKeys.Label.SourceFormat, ProvenanceBadgeText);

    public string DatasetModelLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.DatasetModelFormat, "-", "-")
        : _localization.Format(ModesKeys.Label.DatasetModelFormat, _activeScene.Provenance.DatasetId, _activeScene.Provenance.ModelId);

    public string DigestLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.DigestFormat, "-")
        : _localization.Format(ModesKeys.Label.DigestFormat, ShortDigest(_activeScene.Provenance.ResultDigestSha256));

    public string SelectionLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.SelectionFormat, "-", "-", "-", _workspace.CurrentSnapshot.EditVersion)
        : _localization.Format(
            ModesKeys.Label.SelectionFormat,
            _activeScene.SelectionKey.DisplayLengthOrdinal,
            _activeScene.SelectionKey.OriginalLengthIndex,
            _activeScene.SelectionKey.OriginalModeNumber,
            _activeScene.SelectionKey.ProjectVersion);

    public string LengthLineText
    {
        get
        {
            if (_activeScene is null)
            {
                return "-";
            }

            ResolvedEigenpair ep = _activeScene.Eigenpair;
            return ep.LengthKind == LengthParameterKind.HalfWavelength
                ? _localization.Format(ModesKeys.Label.LengthHalfWaveFormat, ep.LengthMm.ToString("F2", CultureInfo.InvariantCulture))
                : _localization.Format(ModesKeys.Label.LengthPhysicalFormat, ep.LengthMm.ToString("F1", CultureInfo.InvariantCulture));
        }
    }

    public string LoadFactorLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.LoadFactorFormat, "-")
        : _localization.Format(ModesKeys.Label.LoadFactorFormat, _activeScene.Eigenpair.Mode.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture));

    public string CriticalLoadLineText
    {
        get
        {
            if (_activeScene is null)
            {
                return _localization.Format(ModesKeys.Label.CriticalLoadFormat, "-", "-");
            }

            BucklingMode mode = _activeScene.Eigenpair.Mode;
            if (_workspace.ActiveResult?.AnalysisResult is { } ar)
            {
                K2ResultLoadContext ctx = K2StressSummaryHelper.AnalyzeResultLoadContext(ar);
                if (ctx.HasBendingMoment || ctx.IsFixedAxialPath)
                {
                    return _localization.Format(
                        ModesKeys.Label.CriticalLoadsSignedFormat,
                        K2StressSummaryHelper.FormatSignedCriticalLoadsCompact(mode, ctx),
                        mode.NormalizedResidual.ToString("E2", CultureInfo.InvariantCulture));
                }
            }

            return _localization.Format(
                ModesKeys.Label.CriticalLoadFormat,
                mode.CriticalAxialForceN.ToString("G6", CultureInfo.InvariantCulture),
                mode.NormalizedResidual.ToString("E2", CultureInfo.InvariantCulture));
        }
    }

    public bool HasStressCompositionLines =>
        _activeScene is not null && _workspace.ActiveResult?.AnalysisResult?.ReferenceStress is not null;

    public string LoadingPathLineText
    {
        get
        {
            if (_activeScene is null || _workspace.ActiveResult?.AnalysisResult is not { } ar || ar.ReferenceStress is null)
            {
                return string.Empty;
            }

            K2ResultLoadContext ctx = K2StressSummaryHelper.AnalyzeResultLoadContext(ar);
            if (ctx.IsFixedAxialPath && ctx.FixedAxialForceN is { } n0)
            {
                return _localization.Format(ModesKeys.Label.LoadPathFixedFormat, K2StressSummaryHelper.FormatSignedForce(n0));
            }

            var parts = new List<string>(3);
            if (Math.Abs(ctx.ReferenceAxialForceN) > 1e-12 || !ctx.HasBendingMoment)
            {
                parts.Add($"Nref={K2StressSummaryHelper.FormatSignedForce(ctx.ReferenceAxialForceN)}");
            }

            if (Math.Abs(ctx.ReferenceMomentXMxNmm) > 1e-12)
            {
                parts.Add($"Mx,ref={K2StressSummaryHelper.FormatSignedMomentShort(ctx.ReferenceMomentXMxNmm)}");
            }

            if (Math.Abs(ctx.ReferenceMomentZMzNmm) > 1e-12)
            {
                parts.Add($"Mz,ref={K2StressSummaryHelper.FormatSignedMomentShort(ctx.ReferenceMomentZMzNmm)}");
            }

            return _localization.Format(ModesKeys.Label.LoadPathProportionalFormat, parts.Count > 0 ? string.Join(", ", parts) : "—");
        }
    }

    public string FixedStressLineText
    {
        get
        {
            if (_activeScene is null || _workspace.ActiveResult?.AnalysisResult is not { } ar || ar.ReferenceStress is null)
            {
                return string.Empty;
            }

            K2StressFieldExtrema? ext = K2StressSummaryHelper.SummarizeStressResult(ar.FixedStress);
            return ext is { } f
                ? _localization.Format(ModesKeys.Label.StressFixedFormat, f.FormatRangeCompact())
                : _localization.Get(ModesKeys.Label.StressFixedNone);
        }
    }

    public string VariableStressLineText
    {
        get
        {
            if (_activeScene is null || _workspace.ActiveResult?.AnalysisResult is not { } ar)
            {
                return string.Empty;
            }

            K2StressFieldExtrema? ext = K2StressSummaryHelper.SummarizeStressResult(ar.ReferenceStress);
            return ext is { } v
                ? _localization.Format(ModesKeys.Label.StressVariableFormat, v.FormatRangeCompact())
                : string.Empty;
        }
    }

    public string CriticalTotalStressLineText
    {
        get
        {
            if (_activeScene is null || _workspace.ActiveResult?.AnalysisResult is not { } ar)
            {
                return string.Empty;
            }

            K2StressFieldExtrema? ext = K2StressSummaryHelper.ComputeCriticalTotalStress(
                ar.FixedStress,
                ar.ReferenceStress,
                _activeScene.Eigenpair.Mode.LoadFactorLambda);
            return ext is { } t
                ? _localization.Format(ModesKeys.Label.StressTotalCriticalFormat, t.FormatRangeCompact())
                : string.Empty;
        }
    }

    public string RunBindingLineText
    {
        get
        {
            if (_activeScene is null)
            {
                return _localization.Format(ModesKeys.Label.RunBindingFormat, "-", "-");
            }

            string inputHash = string.IsNullOrWhiteSpace(_workspace.ActiveResult?.BoundInputHash)
                ? "-"
                : ShortDigest(_workspace.ActiveResult!.BoundInputHash!);
            string meshHash = string.IsNullOrWhiteSpace(_activeScene.Eigenpair.Mesh.ContentHash)
                ? "-"
                : ShortDigest(_activeScene.Eigenpair.Mesh.ContentHash!);
            return _localization.Format(ModesKeys.Label.RunBindingFormat, inputHash, meshHash);
        }
    }

    public string EndConditionLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.EndConditionFormat, "-")
        : _localization.Format(ModesKeys.Label.EndConditionFormat, FormatEndCondition(_activeScene.Eigenpair.EndCondition, _activeScene.IsLongitudinalDisplayReversed));

    public string TermsLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.TermsFormat, "-")
        : _localization.Format(ModesKeys.Label.TermsFormat, string.Join(", ", _activeScene.Eigenpair.LongitudinalTerms));

    public string UnitsLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.UnitsFormat, "-")
        : _localization.Format(ModesKeys.Label.UnitsFormat, _activeScene.Eigenpair.UnitsNote);

    public string ClusterLineText
    {
        get
        {
            if (_activeScene is null)
            {
                return _localization.Get(ModesKeys.Label.ClusterUnknown);
            }

            string? clusterId = _activeScene.SelectionKey.ClusterOrBasisId;
            return string.IsNullOrWhiteSpace(clusterId)
                ? _localization.Get(ModesKeys.Label.ClusterUnknown)
                : _localization.Format(ModesKeys.Label.ClusterKnownFormat, clusterId);
        }
    }

    public string ClassificationLineText
    {
        get
        {
            ModeClassificationStatus status = _activeScene?.ClassificationStatus ?? ModeClassificationStatus.Unclassified;
            string note = _activeScene?.ClassificationNotice ?? _localization.Get(ModesKeys.Label.DesignLockNotice);
            return _localization.Format(ModesKeys.Label.ClassificationFormat, FormatClassificationStatus(status), note);
        }
    }

    public string MeshSummaryLineText => _activeScene is null
        ? _localization.Format(ModesKeys.Label.MeshSummaryFormat, 0, 0, 0)
        : _localization.Format(ModesKeys.Label.MeshSummaryFormat, _activeScene.SectionNodeCount, _activeScene.SectionStripCount, _activeScene.TriangleCount);

    public string OverlayTitleText => _activeScene is null
        ? string.Empty
        : _localization.Format(
            ModesKeys.Status.OverlayTitleFormat,
            _activeScene.Provenance.ModelId,
            $"len_{_activeScene.SelectionKey.DisplayLengthOrdinal:D3}",
            _activeScene.SelectionKey.OriginalModeNumber);

    public string OverlayMetricsText
    {
        get
        {
            if (_activeScene is null)
            {
                return string.Empty;
            }

            return _localization.Format(
                ModesKeys.Status.OverlayMetricsFormat,
                LengthLineText,
                _activeScene.Eigenpair.Mode.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture),
                _modeDirectionSign > 0 ? "+1" : "-1",
                _activeScene.SectionNodeCount,
                _activeScene.SectionStripCount,
                _activeScene.TriangleCount);
        }
    }

    public bool HasOverlayCfsmShapeLine => _activeScene?.DisplayedComponentGroup is not null;

    public string OverlayCfsmShapeLineText => _activeScene?.DisplayedComponentGroup is { } group
        ? _localization.Format(ModesKeys.Cfsm.OverlayComponentFormat, _cfsmEvidence.FormatModalGroup(group))
        : string.Empty;

    // Cleared / Error Card Strings
    public string ClearedTitleText => _localization.Get(ModesKeys.Status.ClearedTitle);
    public string ClearedNoFallbackNoteText => _localization.Get(ModesKeys.Status.ClearedNoFallbackNote);

    public string ClearedCodeLineText => _localization.Format(
        ModesKeys.Status.CodeLineFormat,
        _clearedDiagnosticCode ?? ModesDiagnosticCodes.NoSelection);

    public string ClearedReasonLineText
    {
        get
        {
            string code = _clearedDiagnosticCode ?? ModesDiagnosticCodes.NoSelection;
            string key = ModesKeys.ErrorKeyFor(code);
            return _localization.Lookup(key).Source == LookupSource.Missing
                ? (_clearedDetailMessage ?? code)
                : _localization.Get(key);
        }
    }

    public string ClearedDetailLineText => string.IsNullOrWhiteSpace(_clearedDetailMessage)
        ? string.Empty
        : _localization.Format(ModesKeys.Status.DetailLineFormat, _clearedDetailMessage);

    // Formatting Readouts
    public string DeformationScaleText => string.Create(CultureInfo.InvariantCulture, $"{_deformationScale:F2}×");
    public string ModeDirectionText => _localization.Get(_modeDirectionSign > 0 ? ModesKeys.Label.ModeSignPos : ModesKeys.Label.ModeSignNeg);
    public string ModeDirectionButtonLabel => _localization.Get(_modeDirectionSign > 0 ? ModesKeys.Label.ToggleSignToNeg : ModesKeys.Label.ToggleSignToPos);

    public string SliceRatioText
    {
        get
        {
            float lengthMm = _activeScene?.MemberLengthMm ?? 0f;
            return _localization.Format(
                ModesKeys.Label.SliceRatioFormat,
                _sliceRatioY.ToString("F2", CultureInfo.InvariantCulture),
                (_sliceRatioY * lengthMm).ToString("F0", CultureInfo.InvariantCulture));
        }
    }

    public string AnimationToggleLabel => _localization.Get(_isAnimating ? ModesKeys.Label.AnimPause : ModesKeys.Label.AnimPlay);
    public string AnimationSpeedText => string.Create(CultureInfo.InvariantCulture, $"{_animationSpeedHz:F2} Hz");
    public string AnimationPhaseText => _isAnimating
        ? _localization.Format(ModesKeys.Label.AnimPhaseFormat, _animationFactor.ToString("+0.00;-0.00", CultureInfo.InvariantCulture))
        : _localization.Get(ModesKeys.Label.AnimStatic);

    public string LegendTitle => _selectedComponentOption.Value switch
    {
        ModeDisplacementComponent.Magnitude => _localization.Get(ModesKeys.Legend.Magnitude),
        ModeDisplacementComponent.Ux => _localization.Get(ModesKeys.Legend.Ux),
        ModeDisplacementComponent.Uy => _localization.Get(ModesKeys.Legend.Uy),
        ModeDisplacementComponent.Uz => _localization.Get(ModesKeys.Legend.Uz),
        _ => _localization.Get(ModesKeys.Legend.Magnitude)
    };

    public string LegendMaxText => _selectedComponentOption.Value == ModeDisplacementComponent.Magnitude ? "1.00" : "+1.00";
    public string LegendMidText => _selectedComponentOption.Value == ModeDisplacementComponent.Magnitude ? "0.50" : "0.00";
    public string LegendMinText => _selectedComponentOption.Value == ModeDisplacementComponent.Magnitude ? "0.00" : "-1.00";

    public string TelemetrySummary
    {
        get
        {
            if (_activeScene is null || _lastRenderStats is not { } stats)
            {
                return _localization.Get(ModesKeys.Status.TelemetryIdle);
            }

            double fps = _lastTotalPresentMs > 0.05 ? 1000.0 / _lastTotalPresentMs : 0;
            return _localization.Format(
                ModesKeys.Status.TelemetryFormat,
                stats.ThreadCount,
                stats.RenderWidth,
                stats.RenderHeight,
                _lastDpiScale.ToString("F2", CultureInfo.InvariantCulture),
                _lastTotalPresentMs.ToString("F2", CultureInfo.InvariantCulture),
                fps.ToString("F1", CultureInfo.InvariantCulture),
                _lastRollingP95Ms.ToString("F2", CultureInfo.InvariantCulture),
                stats.VisibleTriangles,
                stats.InputTriangles,
                stats.RenderedNodes,
                DiscardedStaleSceneCount);
        }
    }

    public string PickSummary => !_lastPick.Hit
        ? _localization.Get(ModesKeys.Status.PickIdle)
        : _localization.Format(
            ModesKeys.Status.PickFormat,
            _lastPick.StripId,
            _lastPick.RegionId,
            _lastPick.RegionKind,
            _lastPick.LongitudinalXi.ToString("F2", CultureInfo.InvariantCulture),
            _lastPick.TransverseEta.ToString("F2", CultureInfo.InvariantCulture),
            _lastPick.RelativeDisplacementMagnitude.ToString("F3", CultureInfo.InvariantCulture));

    public bool HasExportStatus => !string.IsNullOrWhiteSpace(_lastExportErrorCode) || !string.IsNullOrWhiteSpace(_lastExportedPath);
    public bool IsLastExportError => !string.IsNullOrWhiteSpace(_lastExportErrorCode);

    public string ExportStatusText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_lastExportErrorCode))
            {
                string baseText = _localization.Get(ModesKeys.ErrorKeyFor(_lastExportErrorCode));
                return string.IsNullOrWhiteSpace(_lastExportErrorDetail)
                    ? baseText
                    : $"{baseText} ({_lastExportErrorDetail})";
            }

            if (!string.IsNullOrWhiteSpace(_lastExportedPath))
            {
                string key = _lastExportWasViewport
                    ? ModesKeys.Label.ExportViewportSuccessFormat
                    : ModesKeys.Label.ExportPanelSuccessFormat;
                return _localization.Format(key, _lastExportedPath);
            }

            return _localization.Get(ModesKeys.Label.ExportReady);
        }
    }

    public void ToggleModeDirection() => ModeDirectionSign = -ModeDirectionSign;

    public void StepAnimation(double dtSeconds)
    {
        if (!_isAnimating || _activeScene is null)
        {
            return;
        }

        _animationPhaseRadians = (_animationPhaseRadians + dtSeconds * _animationSpeedHz * Math.Tau) % Math.Tau;
        _animationFactor = (float)Math.Sin(_animationPhaseRadians);
        OnPropertyChanged(nameof(AnimationPhaseText));
        NotifyOptionsChanged();
    }

    public ModeRenderOptions BuildRenderOptions() => new()
    {
        DisplayMode = _selectedDisplayModeOption.Value,
        ColorMap = _selectedColorMapOption.Value,
        Component = _selectedComponentOption.Value,
        DeformationScale = (float)_deformationScale,
        ModeDirectionSign = _modeDirectionSign,
        AnimationFactor = _isAnimating ? _animationFactor : 1.0f,
        ShowSectionNodes = _showSectionNodes,
        ShowUndeformedOverlay = _showUndeformedOverlay,
        ShowSlicePlane = _showSlicePlane,
        SliceRatioY = (float)_sliceRatioY,
        ShowOrientationTriad = _showOrientationTriad,
        ShowWorldAxes = _showWorldAxes
    };

    public (string Line1, string Line2) BuildExportProvenanceLines()
    {
        if (_activeScene is null)
        {
            throw new InvalidOperationException("Cannot build export provenance lines without an active scene.");
        }

        ResolvedEigenpair ep = _activeScene.Eigenpair;
        string sourceText = FormatProvenanceSource(_activeScene.Provenance);
        string line1 = _localization.Format(
            ModesKeys.Status.PngBannerLine1Format,
            sourceText,
            _activeScene.Provenance.DatasetId,
            _activeScene.Provenance.ModelId,
            ShortDigest(_activeScene.Provenance.ResultDigestSha256));

        string line2 = _localization.Format(
            ModesKeys.Status.PngBannerLine2Format,
            $"{LengthLineText} (len_{_activeScene.SelectionKey.DisplayLengthOrdinal:D3})",
            _activeScene.SelectionKey.OriginalModeNumber,
            ep.Mode.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture),
            ep.UnitsNote,
            FormatClassificationStatus(_activeScene.ClassificationStatus));

        return (line1, line2);
    }

    public string ReserveExportPath(string prefix, string? directoryOverride = null, DateTimeOffset? timestampLocal = null)
    {
        string targetDir = string.IsNullOrWhiteSpace(directoryOverride) ? _defaultExportDirectory : directoryOverride.Trim();
        return ModePngExportPathAllocator.ReserveUniquePngPath(targetDir, prefix, timestampLocal);
    }

    public void RecordExportSuccess(string path, bool isViewport)
    {
        _lastExportErrorCode = null;
        _lastExportErrorDetail = null;
        _lastExportedPath = path;
        _lastExportWasViewport = isViewport;
        OnPropertyChanged(nameof(HasExportStatus));
        OnPropertyChanged(nameof(IsLastExportError));
        OnPropertyChanged(nameof(ExportStatusText));
    }

    public void RecordExportFailure(string diagnosticCode, string? detail = null)
    {
        _lastExportErrorCode = diagnosticCode;
        _lastExportErrorDetail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim();
        OnPropertyChanged(nameof(HasExportStatus));
        OnPropertyChanged(nameof(IsLastExportError));
        OnPropertyChanged(nameof(ExportStatusText));
    }

    public void UpdateTelemetry(ModeRenderStats stats, double copyMs, double totalPresentMs, double rollingP95Ms, double dpiScale)
    {
        _ = copyMs;
        _lastRenderStats = stats;
        _lastTotalPresentMs = totalPresentMs;
        _lastRollingP95Ms = rollingP95Ms;
        _lastDpiScale = dpiScale;
        OnPropertyChanged(nameof(TelemetrySummary));
    }

    public void UpdatePick(ModePickHitResult hit)
    {
        _lastPick = hit;
        OnPropertyChanged(nameof(PickSummary));
    }

    /// <summary>
    /// Synchronizes the 3D scene from <see cref="IWorkspaceResultAccessor"/>.
    /// Any invalidation, missing vector, out-of-range index, or cross-source mismatch immediately
    /// rejects pairing and clears any previously rendered scene.
    /// </summary>
    public void SynchronizeFromWorkspace(bool? forceFitCamera = null, string? changeReason = null)
    {
        if (_disposed)
        {
            return;
        }

        (long generation, CancellationToken ct) = BeginNextSyncGeneration();

        WorkspaceSnapshot snapshot = _workspace.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _workspace.ActiveResult;
        if (activeResult is null)
        {
            ClearStickyRejection();
            ClearSceneInternal(ModesDiagnosticCodes.NoActiveResult, snapshot.LastChangeReason);
            return;
        }

        if (snapshot.ResultStaleness != ResultStalenessState.Current ||
            activeResult.StalenessState != ResultStalenessState.Current)
        {
            ClearStickyRejection();
            string reason = snapshot.InvalidationReasons.Count > 0
                ? string.Join("; ", snapshot.InvalidationReasons)
                : snapshot.LastChangeReason;
            ClearSceneInternal(ModesDiagnosticCodes.ResultStale, reason);
            return;
        }

        if (activeResult.Provenance.SourceKind == ResultSourceKind.Synthetic && !_workspace.IsSyntheticDevelopmentModeEnabled)
        {
            ClearStickyRejection();
            ClearSceneInternal(
                ModesDiagnosticCodes.SyntheticDevModeRequired,
                "Synthetic result requires explicit dev/test mode.");
            return;
        }

        ModeSelectionKey? selection = _workspace.ActiveSelection;
        if (selection is null)
        {
            string? extractedCode = ExtractRejectionCodeFromReason(changeReason ?? snapshot.LastChangeReason);
            if (extractedCode is not null)
            {
                SetStickyRejection(extractedCode, changeReason ?? snapshot.LastChangeReason, snapshot.EditVersion);
                ClearSceneInternal(extractedCode, changeReason ?? snapshot.LastChangeReason);
                return;
            }

            if (_stickyRejectionCode is not null &&
                _stickyRejectionEditVersion == snapshot.EditVersion &&
                IsTrailingResolutionClearReason(changeReason ?? snapshot.LastChangeReason))
            {
                ClearSceneInternal(_stickyRejectionCode, _stickyRejectionDetail);
                return;
            }

            ClearStickyRejection();
            ClearSceneInternal(ModesDiagnosticCodes.NoSelection, changeReason ?? snapshot.LastChangeReason);
            return;
        }

        ClearStickyRejection();

        // Pre-resolution cross-source / edit-version guard
        if (!MatchesActiveResult(selection, activeResult, snapshot.EditVersion))
        {
            string detail = $"Selection key ({selection.SourceKind}/{selection.DatasetId}/{selection.ModelId}/v{selection.ProjectVersion}) does not match active result ({activeResult.Provenance.SourceKind}/{activeResult.Provenance.DatasetId}/{activeResult.Provenance.ModelId}/v{snapshot.EditVersion}).";
            SetStickyRejection(ModesDiagnosticCodes.CrossSourceMismatch, detail, snapshot.EditVersion);
            ClearSceneInternal(ModesDiagnosticCodes.CrossSourceMismatch, detail);
            return;
        }

        OperationResult<ResolvedEigenpair> resolvedResult = _workspace.TryResolveEigenpair(selection);
        if (!resolvedResult.IsSuccess || resolvedResult.Value is null)
        {
            string? firstCode = resolvedResult.Diagnostics.FirstOrDefault()?.Code;
            string mapped = MapDiagnosticCode(firstCode);
            string detail = string.Join("; ", resolvedResult.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"));
            SetStickyRejection(mapped, detail, snapshot.EditVersion);
            ClearSceneInternal(mapped, detail);
            return;
        }

        OperationResult<ModeRenderScene> sceneResult;
        try
        {
            if (_cfsmEvidence.SelectedComponentGroup is { } componentGroup &&
                _cfsmEvidence.Decomposition is { } decomposition &&
                !_cfsmEvidence.IsClusterSubspace &&
                Equals(_cfsmEvidence.BoundSelectionKey, selection))
            {
                sceneResult = ResolvedEigenpairSceneAdapter.ValidateAndSampleComponent(
                    resolvedResult.Value,
                    activeResult,
                    selection,
                    decomposition,
                    componentGroup,
                    _selectedDensityOption.LongitudinalSegmentsPerHalfWave,
                    _selectedDensityOption.TransverseSegmentsPerStrip,
                    _reverseLongitudinalDisplay,
                    ct);
            }
            else
            {
                sceneResult = ResolvedEigenpairSceneAdapter.ValidateAndSample(
                    resolvedResult.Value,
                    activeResult,
                    selection,
                    _selectedDensityOption.LongitudinalSegmentsPerHalfWave,
                    _selectedDensityOption.TransverseSegmentsPerStrip,
                    _reverseLongitudinalDisplay,
                    ct);
            }
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref _discardedStaleSceneCount);
            return;
        }

        if (ct.IsCancellationRequested || generation != Interlocked.Read(ref _syncGeneration))
        {
            Interlocked.Increment(ref _discardedStaleSceneCount);
            return;
        }

        if (!sceneResult.IsSuccess || sceneResult.Value is null)
        {
            string? firstCode = sceneResult.Diagnostics.FirstOrDefault()?.Code;
            string mapped = MapDiagnosticCode(firstCode);
            string detail = string.Join("; ", sceneResult.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"));
            SetStickyRejection(mapped, detail, snapshot.EditVersion);
            ClearSceneInternal(mapped, detail);
            return;
        }

        CommitSceneIfCurrent(generation, sceneResult.Value, forceFitCamera);
    }

    /// <summary>
    /// Asynchronous cancellable fast-switch entry point: cancels any previous sampling task immediately
    /// and discards stale completions if a newer selection arrives before sampling finishes.
    /// </summary>
    public async Task<bool> SynchronizeFromWorkspaceAsync(
        Func<CancellationToken, Task>? testDelayHook = null,
        CancellationToken externalCancellationToken = default)
    {
        if (_disposed)
        {
            return false;
        }

        (long generation, CancellationToken syncToken) = BeginNextSyncGeneration();
        using var linked = externalCancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(syncToken, externalCancellationToken)
            : null;
        CancellationToken ct = linked?.Token ?? syncToken;

        WorkspaceSnapshot snapshot = _workspace.CurrentSnapshot;
        WorkspaceResultDescriptor? activeResult = _workspace.ActiveResult;
        ModeSelectionKey? selection = _workspace.ActiveSelection;

        if (activeResult is null ||
            snapshot.ResultStaleness != ResultStalenessState.Current ||
            activeResult.StalenessState != ResultStalenessState.Current ||
            (activeResult.Provenance.SourceKind == ResultSourceKind.Synthetic && !_workspace.IsSyntheticDevelopmentModeEnabled) ||
            selection is null ||
            !MatchesActiveResult(selection, activeResult, snapshot.EditVersion))
        {
            SynchronizeFromWorkspace();
            return false;
        }

        OperationResult<ResolvedEigenpair> resolvedResult = _workspace.TryResolveEigenpair(selection);
        if (!resolvedResult.IsSuccess || resolvedResult.Value is null)
        {
            string? firstCode = resolvedResult.Diagnostics.FirstOrDefault()?.Code;
            string detail = string.Join("; ", resolvedResult.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"));
            ClearSceneInternal(MapDiagnosticCode(firstCode), detail);
            return false;
        }

        int longSegs = _selectedDensityOption.LongitudinalSegmentsPerHalfWave;
        int transSegs = _selectedDensityOption.TransverseSegmentsPerStrip;
        bool reverse = _reverseLongitudinalDisplay;

        OperationResult<ModeRenderScene> sceneResult;
        try
        {
            if (testDelayHook is not null)
            {
                await testDelayHook(ct).ConfigureAwait(false);
            }

            sceneResult = await Task.Run(
                () => ResolvedEigenpairSceneAdapter.ValidateAndSample(
                    resolvedResult.Value,
                    activeResult,
                    selection,
                    longSegs,
                    transSegs,
                    reverse,
                    ct),
                ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref _discardedStaleSceneCount);
            return false;
        }

        if (ct.IsCancellationRequested || generation != Interlocked.Read(ref _syncGeneration))
        {
            Interlocked.Increment(ref _discardedStaleSceneCount);
            return false;
        }

        // Re-verify workspace still matches after async sampling
        if (!Equals(_workspace.ActiveSelection, selection) || !_workspace.HasCurrentUsableResult)
        {
            Interlocked.Increment(ref _discardedStaleSceneCount);
            return false;
        }

        if (!sceneResult.IsSuccess || sceneResult.Value is null)
        {
            string? firstCode = sceneResult.Diagnostics.FirstOrDefault()?.Code;
            string detail = string.Join("; ", sceneResult.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"));
            ClearSceneInternal(MapDiagnosticCode(firstCode), detail);
            return false;
        }

        return CommitSceneIfCurrent(generation, sceneResult.Value, forceFitCamera: null);
    }

    private (long Generation, CancellationToken Token) BeginNextSyncGeneration()
    {
        lock (_syncGate)
        {
            if (_activeSyncCts is not null)
            {
                _activeSyncCts.Cancel();
                _activeSyncCts.Dispose();
            }

            _activeSyncCts = new CancellationTokenSource();
            long gen = Interlocked.Increment(ref _syncGeneration);
            return (gen, _activeSyncCts.Token);
        }
    }

    private bool CommitSceneIfCurrent(long generation, ModeRenderScene scene, bool? forceFitCamera)
    {
        if (generation != Interlocked.Read(ref _syncGeneration))
        {
            Interlocked.Increment(ref _discardedStaleSceneCount);
            return false;
        }

        string modelSignature = string.Create(
            CultureInfo.InvariantCulture,
            $"{scene.Provenance.DatasetId}|{scene.Provenance.ModelId}|{scene.SectionNodeCount}|{scene.SectionStripCount}|{scene.MemberLengthMm:F2}");

        bool shouldFitCamera = forceFitCamera ?? (_activeScene is null || !string.Equals(_lastModelSignature, modelSignature, StringComparison.Ordinal));
        _lastModelSignature = modelSignature;

        _activeScene = scene;
        _clearedDiagnosticCode = null;
        _clearedDetailMessage = null;
        ClearStickyRejection();
        _lastPick = default;

        RaiseAllSceneAndStatusProperties();
        _cfsmEvidence.SynchronizeForSelection(scene.SelectionKey, scene.Eigenpair.Mode.DofMap.TotalDofCount);
        SceneUpdated?.Invoke(scene, shouldFitCamera);
        return true;
    }

    private void ClearSceneInternal(string diagnosticCode, string? detail)
    {
        bool hadScene = _activeScene is not null;
        _activeScene = null;
        _clearedDiagnosticCode = diagnosticCode;
        _clearedDetailMessage = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim();
        _lastRenderStats = null;
        _lastPick = default;

        if (_isAnimating)
        {
            _isAnimating = false;
            _animationFactor = 1.0f;
            OnPropertyChanged(nameof(IsAnimating));
            OnPropertyChanged(nameof(AnimationToggleLabel));
            OnPropertyChanged(nameof(AnimationPhaseText));
        }

        RaiseAllSceneAndStatusProperties();
        _cfsmEvidence.SynchronizeForSelection(null, null);
        if (hadScene || !string.IsNullOrWhiteSpace(diagnosticCode))
        {
            SceneCleared?.Invoke(diagnosticCode, ClearedReasonLineText);
        }
    }

    private void OnWorkspaceChanged(object? sender, WorkspaceChangedEventArgs e)
    {
        SynchronizeFromWorkspace(changeReason: e.Reason);
    }

    private void OnSelectionChanged(object? sender, ModeSelectionChangedEventArgs e)
    {
        SynchronizeFromWorkspace(changeReason: e.Reason);
    }

    private void OnCfsmComponentShapeChanged(CfsmModalGroup? group)
    {
        _ = group;
        SynchronizeFromWorkspace(forceFitCamera: false);
    }

    private void SetStickyRejection(string code, string? detail, long editVersion)
    {
        _stickyRejectionCode = code;
        _stickyRejectionDetail = detail;
        _stickyRejectionEditVersion = editVersion;
    }

    private void ClearStickyRejection()
    {
        _stickyRejectionCode = null;
        _stickyRejectionDetail = null;
        _stickyRejectionEditVersion = -1;
    }

    private static bool IsTrailingResolutionClearReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return false;
        }

        return reason.StartsWith("Selected length #", StringComparison.Ordinal) ||
               reason.StartsWith("Reference eigenpair resolution failed", StringComparison.Ordinal) ||
               reason.StartsWith("Eigenpair resolution rejected", StringComparison.Ordinal) ||
               reason.StartsWith("Selection rejected", StringComparison.Ordinal);
    }

    private static string? ExtractRejectionCodeFromReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }

        string[] knownCodes =
        [
            WorkspaceDiagnosticCodes.SelectionMissingEigenvector,
            WorkspaceDiagnosticCodes.SelectionIndexOutOfRange,
            WorkspaceDiagnosticCodes.SelectionCrossSourceMismatch,
            WorkspaceDiagnosticCodes.SelectionDatasetMismatch,
            WorkspaceDiagnosticCodes.SelectionModelMismatch,
            WorkspaceDiagnosticCodes.SelectionDigestMismatch,
            WorkspaceDiagnosticCodes.SelectionProjectVersionMismatch,
            WorkspaceDiagnosticCodes.SelectionSyntheticRequiresDevMode,
            WorkspaceDiagnosticCodes.SelectionResultStale,
            WorkspaceDiagnosticCodes.ReferencePortUnavailable
        ];

        foreach (string code in knownCodes)
        {
            if (reason.Contains(code, StringComparison.Ordinal))
            {
                return MapDiagnosticCode(code);
            }
        }

        return null;
    }

    private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e)
    {
        // ADR-0008: Language switch preserves active scene, selection, camera viewpoint, and display options.
        // Update option labels in place so Avalonia ComboBox SelectedItem never clears or flickers.
        UpdateOptionLabelsInPlace();
        RaiseAllLocalizedTextProperties();
    }

    private void InitializeLocalizedOptions()
    {
        _suppressOptionRebuild = true;
        try
        {
            _densityOptions =
            [
                new("standard", _localization.Get(ModesKeys.Option.DensityStandard), 12, 2),
                new("fine", _localization.Get(ModesKeys.Option.DensityFine), 20, 4),
                new("high", _localization.Get(ModesKeys.Option.DensityHigh), 36, 5)
            ];

            _displayModeOptions =
            [
                new(_localization.Get(ModesKeys.Option.SurfaceStrip), ModeSurfaceDisplayMode.SolidWithStripMesh),
                new(_localization.Get(ModesKeys.Option.SurfaceFine), ModeSurfaceDisplayMode.SolidWithFineMesh),
                new(_localization.Get(ModesKeys.Option.SurfaceSolid), ModeSurfaceDisplayMode.SolidOnly),
                new(_localization.Get(ModesKeys.Option.SurfaceWireframe), ModeSurfaceDisplayMode.WireframeOnly)
            ];

            _colorMapOptions =
            [
                new(_localization.Get(ModesKeys.Option.ColormapTurbo), ModeColorMapKind.Turbo),
                new(_localization.Get(ModesKeys.Option.ColormapViridis), ModeColorMapKind.Viridis),
                new(_localization.Get(ModesKeys.Option.ColormapCoolwarm), ModeColorMapKind.Coolwarm)
            ];

            _componentOptions =
            [
                new(_localization.Get(ModesKeys.Option.ComponentMagnitude), ModeDisplacementComponent.Magnitude),
                new(_localization.Get(ModesKeys.Option.ComponentUx), ModeDisplacementComponent.Ux),
                new(_localization.Get(ModesKeys.Option.ComponentUy), ModeDisplacementComponent.Uy),
                new(_localization.Get(ModesKeys.Option.ComponentUz), ModeDisplacementComponent.Uz)
            ];

            _projectionOptions =
            [
                new(_localization.Get(ModesKeys.Option.ProjectionPerspective), ModeProjectionKind.Perspective),
                new(_localization.Get(ModesKeys.Option.ProjectionOrthographic), ModeProjectionKind.Orthographic)
            ];

            _selectedDensityOption = _densityOptions[1];
            _selectedDisplayModeOption = _displayModeOptions[0];
            _selectedColorMapOption = _colorMapOptions[0];
            _selectedComponentOption = _componentOptions[0];
            _selectedProjectionOption = _projectionOptions[0];
        }
        finally
        {
            _suppressOptionRebuild = false;
        }
    }

    private void UpdateOptionLabelsInPlace()
    {
        _densityOptions[0].Label = _localization.Get(ModesKeys.Option.DensityStandard);
        _densityOptions[1].Label = _localization.Get(ModesKeys.Option.DensityFine);
        _densityOptions[2].Label = _localization.Get(ModesKeys.Option.DensityHigh);

        _displayModeOptions[0].Label = _localization.Get(ModesKeys.Option.SurfaceStrip);
        _displayModeOptions[1].Label = _localization.Get(ModesKeys.Option.SurfaceFine);
        _displayModeOptions[2].Label = _localization.Get(ModesKeys.Option.SurfaceSolid);
        _displayModeOptions[3].Label = _localization.Get(ModesKeys.Option.SurfaceWireframe);

        _colorMapOptions[0].Label = _localization.Get(ModesKeys.Option.ColormapTurbo);
        _colorMapOptions[1].Label = _localization.Get(ModesKeys.Option.ColormapViridis);
        _colorMapOptions[2].Label = _localization.Get(ModesKeys.Option.ColormapCoolwarm);

        _componentOptions[0].Label = _localization.Get(ModesKeys.Option.ComponentMagnitude);
        _componentOptions[1].Label = _localization.Get(ModesKeys.Option.ComponentUx);
        _componentOptions[2].Label = _localization.Get(ModesKeys.Option.ComponentUy);
        _componentOptions[3].Label = _localization.Get(ModesKeys.Option.ComponentUz);

        _projectionOptions[0].Label = _localization.Get(ModesKeys.Option.ProjectionPerspective);
        _projectionOptions[1].Label = _localization.Get(ModesKeys.Option.ProjectionOrthographic);
    }

    private void RaiseAllSceneAndStatusProperties()
    {
        OnPropertyChanged(nameof(ActiveScene));
        OnPropertyChanged(nameof(HasActiveScene));
        OnPropertyChanged(nameof(IsViewportCleared));
        OnPropertyChanged(nameof(CanExportPng));
        OnPropertyChanged(nameof(CanReverseEndDisplay));
        OnPropertyChanged(nameof(ClearedDiagnosticCode));
        OnPropertyChanged(nameof(ClearedCodeLineText));
        OnPropertyChanged(nameof(ClearedReasonLineText));
        OnPropertyChanged(nameof(ClearedDetailLineText));
        OnPropertyChanged(nameof(ProvenanceBadgeText));
        OnPropertyChanged(nameof(ProvenanceBadgeBackground));
        OnPropertyChanged(nameof(ProvenanceBadgeBorder));
        OnPropertyChanged(nameof(ProvenanceBadgeForeground));
        OnPropertyChanged(nameof(ClassificationBadgeText));
        OnPropertyChanged(nameof(SourceLineText));
        OnPropertyChanged(nameof(DatasetModelLineText));
        OnPropertyChanged(nameof(DigestLineText));
        OnPropertyChanged(nameof(SelectionLineText));
        OnPropertyChanged(nameof(LengthLineText));
        OnPropertyChanged(nameof(LoadFactorLineText));
        OnPropertyChanged(nameof(CriticalLoadLineText));
        OnPropertyChanged(nameof(HasStressCompositionLines));
        OnPropertyChanged(nameof(LoadingPathLineText));
        OnPropertyChanged(nameof(FixedStressLineText));
        OnPropertyChanged(nameof(VariableStressLineText));
        OnPropertyChanged(nameof(CriticalTotalStressLineText));
        OnPropertyChanged(nameof(RunBindingLineText));
        OnPropertyChanged(nameof(EndConditionLineText));
        OnPropertyChanged(nameof(TermsLineText));
        OnPropertyChanged(nameof(UnitsLineText));
        OnPropertyChanged(nameof(ClusterLineText));
        OnPropertyChanged(nameof(ClassificationLineText));
        OnPropertyChanged(nameof(MeshSummaryLineText));
        OnPropertyChanged(nameof(OverlayTitleText));
        OnPropertyChanged(nameof(OverlayMetricsText));
        OnPropertyChanged(nameof(HasOverlayCfsmShapeLine));
        OnPropertyChanged(nameof(OverlayCfsmShapeLineText));
        OnPropertyChanged(nameof(SliceRatioText));
        OnPropertyChanged(nameof(TelemetrySummary));
        OnPropertyChanged(nameof(PickSummary));
    }

    private void RaiseAllLocalizedTextProperties()
    {
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(HeaderSubtitle));
        OnPropertyChanged(nameof(ResetViewText));
        OnPropertyChanged(nameof(PresetIsometricText));
        OnPropertyChanged(nameof(PresetFrontText));
        OnPropertyChanged(nameof(PresetSideText));
        OnPropertyChanged(nameof(PresetTopText));
        OnPropertyChanged(nameof(PresetCloseEndText));
        OnPropertyChanged(nameof(SectionProvenanceTitle));
        OnPropertyChanged(nameof(SectionDisplayTitle));
        OnPropertyChanged(nameof(SectionColormapTitle));
        OnPropertyChanged(nameof(SectionAnimationTitle));
        OnPropertyChanged(nameof(SectionExportTitle));
        OnPropertyChanged(nameof(SamplingDensityLabel));
        OnPropertyChanged(nameof(ReverseEndDisplayLabel));
        OnPropertyChanged(nameof(DisplayModeLabel));
        OnPropertyChanged(nameof(ShowNodesLabel));
        OnPropertyChanged(nameof(ShowUndeformedLabel));
        OnPropertyChanged(nameof(DeformationScaleLabel));
        OnPropertyChanged(nameof(ModeDirectionText));
        OnPropertyChanged(nameof(ModeDirectionButtonLabel));
        OnPropertyChanged(nameof(ColormapLabel));
        OnPropertyChanged(nameof(ComponentLabel));
        OnPropertyChanged(nameof(ProjectionLabel));
        OnPropertyChanged(nameof(ShowTriadLabel));
        OnPropertyChanged(nameof(ShowAxesLabel));
        OnPropertyChanged(nameof(ShowSliceLabel));
        OnPropertyChanged(nameof(SlicePositionLabel));
        OnPropertyChanged(nameof(AnimationToggleLabel));
        OnPropertyChanged(nameof(AnimationSpeedLabel));
        OnPropertyChanged(nameof(AnimationPhaseText));
        OnPropertyChanged(nameof(ExportViewportButtonText));
        OnPropertyChanged(nameof(ExportPanelButtonText));
        OnPropertyChanged(nameof(ExportStatusText));
        OnPropertyChanged(nameof(InteractionHintText));
        OnPropertyChanged(nameof(LegendRelativeNote));
        OnPropertyChanged(nameof(DesignLockNoticeText));
        OnPropertyChanged(nameof(ClearedTitleText));
        OnPropertyChanged(nameof(ClearedNoFallbackNoteText));
        RaiseLegendProperties();
        RaiseAllSceneAndStatusProperties();
    }

    private void RaiseLegendProperties()
    {
        OnPropertyChanged(nameof(LegendTitle));
        OnPropertyChanged(nameof(LegendMaxText));
        OnPropertyChanged(nameof(LegendMidText));
        OnPropertyChanged(nameof(LegendMinText));
    }

    private void NotifyOptionsChanged()
    {
        OnPropertyChanged(nameof(OverlayMetricsText));
        OptionsChanged?.Invoke(BuildRenderOptions());
    }

    private string FormatProvenanceSource(ResultProvenanceDescriptor prov)
    {
        if (prov.SourceKind == ResultSourceKind.ExternalImport &&
            prov.UnderlyingFrozenSourceKind == ResultSourceKind.FrozenMatlab &&
            !string.IsNullOrWhiteSpace(prov.ImportChannel))
        {
            return _localization.Format(ModesKeys.Source.ExternalFrozenFormat, prov.ImportChannel);
        }

        return prov.SourceKind switch
        {
            ResultSourceKind.FrozenMatlab => _localization.Get(ModesKeys.Source.FrozenMatlab),
            ResultSourceKind.ExternalImport => _localization.Get(ModesKeys.Source.ExternalImport),
            ResultSourceKind.Synthetic => _localization.Get(ModesKeys.Source.SyntheticDev),
            ResultSourceKind.Autonomous => _localization.Get(ModesKeys.Source.Autonomous),
            ResultSourceKind.InternalMatlabExperiment => _localization.Get(ModesKeys.Source.InternalMatlab),
            _ => _localization.Get(ModesKeys.Source.None)
        };
    }

    private string FormatClassificationStatus(ModeClassificationStatus status) => status switch
    {
        ModeClassificationStatus.NotRun => _localization.Get(ModesKeys.Classification.NotRun),
        ModeClassificationStatus.Unclassified => _localization.Get(ModesKeys.Classification.Unclassified),
        ModeClassificationStatus.Classified => _localization.Get(ModesKeys.Classification.Classified),
        ModeClassificationStatus.Mixed => _localization.Get(ModesKeys.Classification.Mixed),
        ModeClassificationStatus.NotApplicable => _localization.Get(ModesKeys.Classification.NotApplicable),
        ModeClassificationStatus.Failed => _localization.Get(ModesKeys.Classification.Failed),
        _ => _localization.Get(ModesKeys.Classification.Unclassified)
    };

    private string FormatEndCondition(EndConditionKind bc, bool reversed) => bc switch
    {
        EndConditionKind.SimplySupported => _localization.Get(ModesKeys.EndCondition.SimplySupported),
        EndConditionKind.ClampedClamped => _localization.Get(ModesKeys.EndCondition.ClampedClamped),
        EndConditionKind.SimplySupportedClamped => _localization.Get(
            reversed ? ModesKeys.EndCondition.SimplySupportedClampedReversed : ModesKeys.EndCondition.SimplySupportedClamped),
        _ => bc.ToString()
    };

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

    private static string MapDiagnosticCode(string? code) => code switch
    {
        WorkspaceDiagnosticCodes.SelectionNoActiveResult => ModesDiagnosticCodes.NoActiveResult,
        WorkspaceDiagnosticCodes.SelectionResultStale => ModesDiagnosticCodes.ResultStale,
        WorkspaceDiagnosticCodes.SelectionSyntheticRequiresDevMode => ModesDiagnosticCodes.SyntheticDevModeRequired,
        WorkspaceDiagnosticCodes.SelectionCrossSourceMismatch
            or WorkspaceDiagnosticCodes.SelectionDatasetMismatch
            or WorkspaceDiagnosticCodes.SelectionModelMismatch
            or WorkspaceDiagnosticCodes.SelectionDigestMismatch
            or WorkspaceDiagnosticCodes.SelectionProjectVersionMismatch => ModesDiagnosticCodes.CrossSourceMismatch,
        WorkspaceDiagnosticCodes.SelectionIndexOutOfRange => ModesDiagnosticCodes.SelectionIndexOutOfRange,
        WorkspaceDiagnosticCodes.SelectionMissingEigenvector => ModesDiagnosticCodes.MissingEigenvector,
        WorkspaceDiagnosticCodes.ReferencePortUnavailable => ModesDiagnosticCodes.ReferencePortUnavailable,
        ModesDiagnosticCodes.CrossSourceMismatch => ModesDiagnosticCodes.CrossSourceMismatch,
        ModesDiagnosticCodes.MissingEigenvector => ModesDiagnosticCodes.MissingEigenvector,
        ModesDiagnosticCodes.InvalidEigenvector => ModesDiagnosticCodes.InvalidEigenvector,
        ModesDiagnosticCodes.SamplingFailed => ModesDiagnosticCodes.SamplingFailed,
        _ => ModesDiagnosticCodes.SamplingFailed
    };

    private static string ShortDigest(string digest) =>
        digest.Length <= 16 ? digest : $"{digest[..16]}…";

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _workspace.WorkspaceChanged -= OnWorkspaceChanged;
        _workspace.SelectionChanged -= OnSelectionChanged;
        _localization.LanguageChanged -= OnLanguageChanged;
        _cfsmEvidence.ComponentShapeChanged -= OnCfsmComponentShapeChanged;
        _cfsmEvidence.Dispose();

        lock (_syncGate)
        {
            if (_activeSyncCts is not null)
            {
                _activeSyncCts.Cancel();
                _activeSyncCts.Dispose();
                _activeSyncCts = null;
            }
        }
    }
}
