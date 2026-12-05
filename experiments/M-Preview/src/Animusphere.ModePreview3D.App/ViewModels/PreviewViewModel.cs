using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.Contracts;
using Animusphere.ModePreview3D.DataSources;
using Animusphere.ModePreview3D.Rendering;
using Animusphere.ModePreview3D.Scene;
using PreviewRenderOptions = Animusphere.ModePreview3D.Rendering.RenderOptions;

namespace Animusphere.ModePreview3D.App.ViewModels;

public sealed record LabeledOption<T>(string Label, T Value);

public sealed record SamplingDensityPreset(
    string Label,
    int LongitudinalSegmentsPerHalfWave,
    int TransverseSegmentsPerStrip);

public sealed class PreviewViewModel : INotifyPropertyChanged
{
    private readonly PreviewDataSourceCatalog _catalog = new();
    private BucklingRenderScene _currentScene = null!;
    private bool _suppressRebuild;

    private ModePreviewCaseDescriptor _selectedCase;
    private LabeledOption<int> _selectedModeIndexOption;
    private LabeledOption<EndConditionKind> _selectedBoundaryOption;
    private SamplingDensityPreset _selectedDensityPreset;
    private bool _reverseLongitudinalDisplay;

    private LabeledOption<SurfaceDisplayMode> _selectedDisplayModeOption;
    private LabeledOption<ColorMapKind> _selectedColorMapOption;
    private LabeledOption<DisplacementComponent> _selectedComponentOption;
    private LabeledOption<ProjectionKind> _selectedProjectionOption;

    private double _deformationScale = 1.25;
    private int _modeDirectionSign = 1;
    private bool _showSectionNodes = true;
    private bool _showUndeformedOverlay = true;
    private bool _showSlicePlane;
    private double _sliceRatioY = 0.50;
    private bool _showOrientationTriad = true;
    private bool _showWorldAxes = true;
    private bool _enableParallel = true;
    private bool _enableParallelSetup = true;
    private bool _enableInteractiveHalfRes;

    private bool _isAnimating;
    private double _animationSpeedHz = 0.85;
    private double _animationPhaseRadians;
    private float _animationFactor = 1.0f;

    private string _telemetrySummary = "就绪 — 等待首帧渲染";
    private string _pickSummary = "悬停三维构件以通过 ID 缓冲拾取条带与相对位移";
    private string _exportStatus = "支持 1080p 无损视口 PNG 与完整 Avalonia 窗口 PNG 导出";

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<BucklingRenderScene, bool>? SceneRebuilt;
    public event Action<PreviewRenderOptions>? OptionsChanged;
    public event Action<ProjectionKind>? ProjectionChanged;

    public PreviewDataSourceCatalog Catalog => _catalog;
    public BucklingRenderScene CurrentScene => _currentScene;

    public IReadOnlyList<ModePreviewCaseDescriptor> CaseOptions { get; }
    public IReadOnlyList<LabeledOption<int>> ModeIndexOptions { get; }
    public IReadOnlyList<LabeledOption<EndConditionKind>> BoundaryOptions { get; }
    public IReadOnlyList<SamplingDensityPreset> DensityPresets { get; }
    public IReadOnlyList<LabeledOption<SurfaceDisplayMode>> DisplayModeOptions { get; }
    public IReadOnlyList<LabeledOption<ColorMapKind>> ColorMapOptions { get; }
    public IReadOnlyList<LabeledOption<DisplacementComponent>> ComponentOptions { get; }
    public IReadOnlyList<LabeledOption<ProjectionKind>> ProjectionOptions { get; }

    public PreviewViewModel()
    {
        CaseOptions = _catalog.GetAvailableCases();
        ModeIndexOptions =
        [
            new("第 1 阶模态 (Mode #1)", 1),
            new("第 2 阶模态 (Mode #2)", 2),
            new("第 3 阶模态 (Mode #3)", 3),
            new("第 4 阶模态 (Mode #4)", 4)
        ];

        BoundaryOptions =
        [
            new("S-S（两端简支）", EndConditionKind.SimplySupported),
            new("C-C（两端固支）", EndConditionKind.ClampedClamped),
            new("S-C（y=0 简支 / y=L 固支）", EndConditionKind.SimplySupportedClamped)
        ];

        DensityPresets =
        [
            new("标准采样（12 段/半波 × 2 横向段）", 12, 2),
            new("精细采样（20 段/半波 × 4 横向段）", 20, 4),
            new("高密采样（36 段/半波 × 5 横向段）", 36, 5)
        ];

        DisplayModeOptions =
        [
            new("曲面 + 条带网格 (Strip Mesh)", SurfaceDisplayMode.SolidWithStripMesh),
            new("曲面 + 细分网格 (Fine Mesh)", SurfaceDisplayMode.SolidWithFineMesh),
            new("仅曲面 (Solid Only)", SurfaceDisplayMode.SolidOnly),
            new("仅条带线框 (Wireframe)", SurfaceDisplayMode.WireframeOnly)
        ];

        ColorMapOptions =
        [
            new("Turbo（推荐工程云图）", ColorMapKind.Turbo),
            new("Viridis（色盲友好）", ColorMapKind.Viridis),
            new("Coolwarm（正负对称）", ColorMapKind.Coolwarm)
        ];

        ComponentOptions =
        [
            new("总位移幅值 |u|", DisplacementComponent.Magnitude),
            new("截面水平位移 Ux", DisplacementComponent.Ux),
            new("构件纵向位移 Uy", DisplacementComponent.Uy),
            new("截面竖向位移 Uz", DisplacementComponent.Uz)
        ];

        ProjectionOptions =
        [
            new("透视投影 (Perspective)", ProjectionKind.Perspective),
            new("正交投影 (Orthographic)", ProjectionKind.Orthographic)
        ];

        _selectedCase = CaseOptions[0];
        _selectedModeIndexOption = ModeIndexOptions[0];
        _selectedBoundaryOption = BoundaryOptions[0];
        _selectedDensityPreset = DensityPresets[1];
        _selectedDisplayModeOption = DisplayModeOptions[0];
        _selectedColorMapOption = ColorMapOptions[0];
        _selectedComponentOption = ComponentOptions[0];
        _selectedProjectionOption = ProjectionOptions[0];

        RebuildScene(fitCamera: true);
    }

    public ModePreviewCaseDescriptor SelectedCase
    {
        get => _selectedCase;
        set
        {
            if (SetField(ref _selectedCase, value))
            {
                OnPropertyChanged(nameof(IsBoundaryEditable));
                OnPropertyChanged(nameof(CanReverseEndDisplay));
                RebuildScene(fitCamera: true);
            }
        }
    }

    public LabeledOption<int> SelectedModeIndexOption
    {
        get => _selectedModeIndexOption;
        set
        {
            if (SetField(ref _selectedModeIndexOption, value))
            {
                RebuildScene(fitCamera: false);
            }
        }
    }

    public LabeledOption<EndConditionKind> SelectedBoundaryOption
    {
        get => _selectedBoundaryOption;
        set
        {
            if (SetField(ref _selectedBoundaryOption, value))
            {
                OnPropertyChanged(nameof(CanReverseEndDisplay));
                RebuildScene(fitCamera: false);
            }
        }
    }

    public SamplingDensityPreset SelectedDensityPreset
    {
        get => _selectedDensityPreset;
        set
        {
            if (SetField(ref _selectedDensityPreset, value))
            {
                RebuildScene(fitCamera: false);
            }
        }
    }

    public bool ReverseLongitudinalDisplay
    {
        get => _reverseLongitudinalDisplay;
        set
        {
            if (SetField(ref _reverseLongitudinalDisplay, value))
            {
                RebuildScene(fitCamera: false);
            }
        }
    }

    public bool IsBoundaryEditable => _selectedCase.ProvenanceKind == PreviewDataProvenanceKind.SyntheticPreview;

    public bool CanReverseEndDisplay
        => IsBoundaryEditable && _selectedBoundaryOption.Value == EndConditionKind.SimplySupportedClamped;

    public LabeledOption<SurfaceDisplayMode> SelectedDisplayModeOption
    {
        get => _selectedDisplayModeOption;
        set { if (SetField(ref _selectedDisplayModeOption, value)) NotifyOptionsChanged(); }
    }

    public LabeledOption<ColorMapKind> SelectedColorMapOption
    {
        get => _selectedColorMapOption;
        set { if (SetField(ref _selectedColorMapOption, value)) NotifyOptionsChanged(); }
    }

    public LabeledOption<DisplacementComponent> SelectedComponentOption
    {
        get => _selectedComponentOption;
        set
        {
            if (SetField(ref _selectedComponentOption, value))
            {
                OnPropertyChanged(nameof(LegendTitle));
                OnPropertyChanged(nameof(LegendMinText));
                OnPropertyChanged(nameof(LegendMidText));
                OnPropertyChanged(nameof(LegendMaxText));
                NotifyOptionsChanged();
            }
        }
    }

    public LabeledOption<ProjectionKind> SelectedProjectionOption
    {
        get => _selectedProjectionOption;
        set
        {
            if (SetField(ref _selectedProjectionOption, value))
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
            if (SetField(ref _deformationScale, clamped))
            {
                OnPropertyChanged(nameof(DeformationScaleText));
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
            if (SetField(ref _modeDirectionSign, normalized))
            {
                OnPropertyChanged(nameof(ModeDirectionText));
                OnPropertyChanged(nameof(ModeDirectionButtonLabel));
                NotifyOptionsChanged();
            }
        }
    }

    public bool ShowSectionNodes
    {
        get => _showSectionNodes;
        set { if (SetField(ref _showSectionNodes, value)) NotifyOptionsChanged(); }
    }

    public bool ShowUndeformedOverlay
    {
        get => _showUndeformedOverlay;
        set { if (SetField(ref _showUndeformedOverlay, value)) NotifyOptionsChanged(); }
    }

    public bool ShowSlicePlane
    {
        get => _showSlicePlane;
        set { if (SetField(ref _showSlicePlane, value)) NotifyOptionsChanged(); }
    }

    public double SliceRatioY
    {
        get => _sliceRatioY;
        set
        {
            double clamped = Math.Clamp(value, 0.08, 1.0);
            if (SetField(ref _sliceRatioY, clamped))
            {
                OnPropertyChanged(nameof(SliceRatioText));
                NotifyOptionsChanged();
            }
        }
    }

    public bool ShowOrientationTriad
    {
        get => _showOrientationTriad;
        set { if (SetField(ref _showOrientationTriad, value)) NotifyOptionsChanged(); }
    }

    public bool ShowWorldAxes
    {
        get => _showWorldAxes;
        set { if (SetField(ref _showWorldAxes, value)) NotifyOptionsChanged(); }
    }

    public bool EnableParallel
    {
        get => _enableParallel;
        set { if (SetField(ref _enableParallel, value)) NotifyOptionsChanged(); }
    }

    public bool EnableParallelSetup
    {
        get => _enableParallelSetup;
        set { if (SetField(ref _enableParallelSetup, value)) NotifyOptionsChanged(); }
    }

    public bool EnableInteractiveHalfRes
    {
        get => _enableInteractiveHalfRes;
        set { if (SetField(ref _enableInteractiveHalfRes, value)) NotifyOptionsChanged(); }
    }

    public bool IsAnimating
    {
        get => _isAnimating;
        set
        {
            if (SetField(ref _isAnimating, value))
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
            if (SetField(ref _animationSpeedHz, Math.Clamp(value, 0.25, 2.5)))
            {
                OnPropertyChanged(nameof(AnimationSpeedText));
            }
        }
    }

    public string ProvenanceBanner => _currentScene.Provenance.BannerText;
    public bool IsFrozenFixture => _currentScene.Provenance.ProvenanceKind == PreviewDataProvenanceKind.FrozenBenchmarkFixture;
    public string ProvenanceBadgeBackground => IsFrozenFixture ? "#17344E" : "#4D3308";
    public string ProvenanceBadgeBorder => IsFrozenFixture ? "#3E8EDE" : "#D99B26";
    public string ProvenanceBadgeForeground => IsFrozenFixture ? "#A8D5FF" : "#FFD57E";

    public string CurrentCaseTitle => _currentScene.Provenance.DisplayTitle;
    public string CurrentSectionDescription => _currentScene.Provenance.SectionSummary;

    public string CurrentModeDescription
    {
        get
        {
            var p = _currentScene.Provenance;
            string lambdaPart = p.ReferenceLoadFactorLambda.HasValue
                ? $"参考 λ={p.ReferenceLoadFactorLambda.Value:F4} | "
                : string.Empty;
            string lengthLabel = p.LengthKind == LengthParameterKind.HalfWavelength
                ? $"半波长 a={p.LengthMm:F1} mm"
                : $"构件实长 L={p.LengthMm:F0} mm";
            return $"{lambdaPart}{lengthLabel} | 方向 {(ModeDirectionSign > 0 ? "+1" : "-1")} | {_currentScene.SectionNodeCount} 节点 / {_currentScene.SectionStripCount} 条带 / {_currentScene.TriangleCount:N0} 三角形";
        }
    }

    public string ClassificationNotice => _currentScene.Provenance.ClassificationNote;

    public string DeformationScaleText => string.Create(CultureInfo.InvariantCulture, $"{_deformationScale:F2}×");
    public string ModeDirectionText => _modeDirectionSign > 0 ? "+1（正向模态）" : "-1（反向模态）";
    public string ModeDirectionButtonLabel => _modeDirectionSign > 0 ? "切换为负向模态 (-1)" : "切换为正向模态 (+1)";
    public string SliceRatioText => string.Create(CultureInfo.InvariantCulture, $"y/L = {_sliceRatioY:F2} ({_sliceRatioY * _currentScene.MemberLengthMm:F0} mm)");
    public string AnimationToggleLabel => _isAnimating ? "暂停模态动画" : "播放模态动画";
    public string AnimationSpeedText => string.Create(CultureInfo.InvariantCulture, $"{_animationSpeedHz:F2} Hz");
    public string AnimationPhaseText => _isAnimating
        ? string.Create(CultureInfo.InvariantCulture, $"sin(ωt) = {_animationFactor:+0.00;-0.00}")
        : "静态 (×1.00)";

    public string LegendTitle => _selectedComponentOption.Value switch
    {
        DisplacementComponent.Magnitude => "位移幅值 |u| (相对)",
        DisplacementComponent.Ux => "横向位移 Ux (相对)",
        DisplacementComponent.Uy => "纵向位移 Uy (相对)",
        DisplacementComponent.Uz => "竖向位移 Uz (相对)",
        _ => "位移幅值 |u| (相对)"
    };

    public string LegendMaxText => _selectedComponentOption.Value == DisplacementComponent.Magnitude ? "1.00" : "+1.00";
    public string LegendMidText => _selectedComponentOption.Value == DisplacementComponent.Magnitude ? "0.50" : "0.00";
    public string LegendMinText => _selectedComponentOption.Value == DisplacementComponent.Magnitude ? "0.00" : "-1.00";

    public string TelemetrySummary
    {
        get => _telemetrySummary;
        private set => SetField(ref _telemetrySummary, value);
    }

    public string PickSummary
    {
        get => _pickSummary;
        private set => SetField(ref _pickSummary, value);
    }

    public string ExportStatus
    {
        get => _exportStatus;
        set => SetField(ref _exportStatus, value);
    }

    public void ToggleModeDirection()
    {
        ModeDirectionSign = -ModeDirectionSign;
    }

    public void StepAnimation(double dtSeconds)
    {
        if (!_isAnimating) return;
        _animationPhaseRadians = (_animationPhaseRadians + dtSeconds * _animationSpeedHz * Math.Tau) % Math.Tau;
        _animationFactor = (float)Math.Sin(_animationPhaseRadians);
        OnPropertyChanged(nameof(AnimationPhaseText));
        NotifyOptionsChanged();
    }

    public void SetProgrammaticScene(
        string caseKey,
        int modeIndex,
        EndConditionKind? boundary,
        int densityPresetIndex,
        bool reverseLongitudinal,
        bool fitCamera)
    {
        _suppressRebuild = true;
        try
        {
            _selectedCase = CaseOptions.First(c => string.Equals(c.CaseKey, caseKey, StringComparison.Ordinal));
            _selectedModeIndexOption = ModeIndexOptions.First(m => m.Value == Math.Clamp(modeIndex, 1, 4));
            if (boundary.HasValue)
            {
                _selectedBoundaryOption = BoundaryOptions.First(b => b.Value == boundary.Value);
            }

            _selectedDensityPreset = DensityPresets[Math.Clamp(densityPresetIndex, 0, DensityPresets.Count - 1)];
            _reverseLongitudinalDisplay = reverseLongitudinal;
        }
        finally
        {
            _suppressRebuild = false;
        }

        OnPropertyChanged(nameof(SelectedCase));
        OnPropertyChanged(nameof(SelectedModeIndexOption));
        OnPropertyChanged(nameof(SelectedBoundaryOption));
        OnPropertyChanged(nameof(SelectedDensityPreset));
        OnPropertyChanged(nameof(ReverseLongitudinalDisplay));
        OnPropertyChanged(nameof(IsBoundaryEditable));
        OnPropertyChanged(nameof(CanReverseEndDisplay));
        RebuildScene(fitCamera);
    }

    public void ApplyCustomScene(BucklingRenderScene customScene, bool fitCamera)
    {
        _currentScene = customScene;
        RaiseSceneHeaderProperties();
        SceneRebuilt?.Invoke(_currentScene, fitCamera);
    }

    public PreviewRenderOptions BuildRenderOptions() => new()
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
        ShowWorldAxes = _showWorldAxes,
        EnableParallelRasterization = _enableParallel,
        EnableParallelTriangleSetup = _enableParallelSetup,
        EnableInteractiveHalfRes = _enableInteractiveHalfRes
    };

    public void UpdateTelemetry(RenderStats stats, double copyMs, double totalPresentMs, double rollingP95Ms, double dpiScale)
    {
        double fps = totalPresentMs > 0.05 ? 1000.0 / totalPresentMs : 0;
        TelemetrySummary = string.Create(CultureInfo.InvariantCulture,
            $"CPU 多核软件光栅化 ({stats.ThreadCount}T) | {stats.RenderWidth}×{stats.RenderHeight} (DPI {dpiScale:F2}×) | " +
            $"帧时 {totalPresentMs:F2} ms ({fps:F1} FPS, P95 {rollingP95Ms:F2} ms) | " +
            $"阶段 T:{stats.TransformMs:F2} S:{stats.SetupMs:F2} R:{stats.RasterMs:F2} O:{stats.OverlayMs:F2} Copy:{copyMs:F2} ms | " +
            $"三角 {stats.VisibleTriangles:N0}/{stats.InputTriangles:N0} | 节点 {stats.RenderedNodes} | 线 {stats.RenderedLines:N0}");
    }

    public void UpdatePick(PickHitResult hit)
    {
        if (!hit.Hit)
        {
            PickSummary = "悬停三维构件以通过 ID 缓冲拾取条带、区域与相对位移";
            return;
        }

        PickSummary = string.Create(CultureInfo.InvariantCulture,
            $"拾取命中: Strip #{hit.StripId} ({hit.RegionId} / {hit.RegionKind}) | ξ={hit.LongitudinalXi:F2}, η={hit.TransverseEta:F2} | 相对位移 |u|={hit.RelativeDisplacementMagnitude:F3} | Z={hit.Depth:F4}");
    }

    private void RebuildScene(bool fitCamera)
    {
        if (_suppressRebuild) return;

        bool reverse = CanReverseEndDisplay && _reverseLongitudinalDisplay;
        ModePreviewInputPackage pkg = _catalog.LoadCase(
            caseKey: _selectedCase.CaseKey,
            modeIndex: _selectedModeIndexOption.Value,
            overrideEndCondition: IsBoundaryEditable ? _selectedBoundaryOption.Value : null,
            longitudinalSegmentsPerHalfWave: _selectedDensityPreset.LongitudinalSegmentsPerHalfWave,
            transverseSegmentsPerStrip: _selectedDensityPreset.TransverseSegmentsPerStrip,
            reverseLongitudinalDisplay: reverse);

        _currentScene = SampledModeRenderAdapter.SampleAndBuild(pkg);
        RaiseSceneHeaderProperties();
        SceneRebuilt?.Invoke(_currentScene, fitCamera);
    }

    private void RaiseSceneHeaderProperties()
    {
        OnPropertyChanged(nameof(ProvenanceBanner));
        OnPropertyChanged(nameof(IsFrozenFixture));
        OnPropertyChanged(nameof(ProvenanceBadgeBackground));
        OnPropertyChanged(nameof(ProvenanceBadgeBorder));
        OnPropertyChanged(nameof(ProvenanceBadgeForeground));
        OnPropertyChanged(nameof(CurrentCaseTitle));
        OnPropertyChanged(nameof(CurrentSectionDescription));
        OnPropertyChanged(nameof(CurrentModeDescription));
        OnPropertyChanged(nameof(ClassificationNotice));
        OnPropertyChanged(nameof(SliceRatioText));
    }

    private void NotifyOptionsChanged()
    {
        OnPropertyChanged(nameof(CurrentModeDescription));
        OptionsChanged?.Invoke(BuildRenderOptions());
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
