using System.ComponentModel;
using System.Runtime.CompilerServices;
using Animusphere.Visualization3D.Prototype.Models;
using Animusphere.Visualization3D.Prototype.Rendering;

namespace Animusphere.Visualization3D.Prototype.ViewModels;

public sealed record NamedOption<T>(T Value, string Label);

/// <summary>
/// MVVM state container for the Task V Avalonia 3D verification prototype.
/// All displayed buckling data is explicitly labeled synthetic.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private SectionKind _selectedSection = SectionKind.CSection;
    private SyntheticModeKind _selectedMode = SyntheticModeKind.LocalBuckling;
    private BoundaryConditionKind _selectedBoundary = BoundaryConditionKind.SimplySupported;
    private MeshDensityTier _selectedDensity = MeshDensityTier.Target10k;
    private SurfaceDisplayMode _displayMode = SurfaceDisplayMode.SolidWithMesh;
    private ProjectionKind _projection = ProjectionKind.Perspective;
    private ColorMapKind _colorMap = ColorMapKind.Turbo;
    private DisplacementComponent _displacementComponent = DisplacementComponent.Magnitude;

    private double _deformationScale = 1.20;
    private bool _showUndeformedOverlay = true;
    private bool _showSlicePlane;
    private double _sliceRatioY = 0.55;
    private bool _enableParallel = true;
    private bool _enableInteractiveHalfRes;

    private bool _isAnimating;
    private double _animationSpeedHz = 0.75;
    private double _animationPhaseRadians;

    private SyntheticMeshData _currentMesh;
    private string _telemetrySummary = "初始化中...";
    private string _pickSummary = "悬停或点击构件以通过 ID 缓冲拾取条带信息";
    private string _exportStatus = "支持 1080p 视口导出与全窗口截图导出 (PNG)";
    private string _legendTitle = "相对振型 |u| (模拟数据)";
    private string _legendMaxText = "1.00";
    private string _legendMidText = "0.50";
    private string _legendMinText = "0.00";

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<bool>? SceneNeedsRebuild;
    public event Action? RenderOptionsChanged;
    public event Action<ProjectionKind>? ProjectionChanged;

    public IReadOnlyList<NamedOption<SectionKind>> SectionOptions { get; } =
    [
        new(SectionKind.CSection, "C 型钢 C200×75×20 (开口 · 模拟)"),
        new(SectionKind.HatSection, "几字型钢 Hat140×80×30 (开口 · 模拟)"),
        new(SectionKind.St170Tube, "ST170×170 R40 方管 (闭口 · 模拟)")
    ];

    public IReadOnlyList<NamedOption<SyntheticModeKind>> ModeOptions { get; } =
    [
        new(SyntheticModeKind.LocalBuckling, "模拟局部屈曲 (Local)"),
        new(SyntheticModeKind.DistortionalBuckling, "模拟畸变/壁板失稳 (Distortional)"),
        new(SyntheticModeKind.GlobalFlexural, "模拟整体弯曲 (Global Flexural)"),
        new(SyntheticModeKind.GlobalFlexuralTorsional, "模拟整体弯扭 (Flexural-Torsional)")
    ];

    public IReadOnlyList<NamedOption<BoundaryConditionKind>> BoundaryOptions { get; } =
    [
        new(BoundaryConditionKind.SimplySupported, "S-S 两端简支"),
        new(BoundaryConditionKind.ClampedClamped, "C-C 两端固定"),
        new(BoundaryConditionKind.SimplyClamped, "S-C (y=0 简支, y=L 固定)")
    ];

    public IReadOnlyList<NamedOption<MeshDensityTier>> DensityOptions { get; } =
    [
        new(MeshDensityTier.Coarse2k, "2,000 三角形 (粗网格)"),
        new(MeshDensityTier.Target10k, "10,000 三角形 (04 文档基准目标)"),
        new(MeshDensityTier.Medium30k, "30,000 三角形 (中等加密)"),
        new(MeshDensityTier.High50k, "49,920 三角形 (高密)"),
        new(MeshDensityTier.Stress100k, "100,000 三角形 (04 文档压力目标)"),
        new(MeshDensityTier.Extreme200k, "200,192 三角形 (极限评估)")
    ];

    public IReadOnlyList<NamedOption<SurfaceDisplayMode>> DisplayModeOptions { get; } =
    [
        new(SurfaceDisplayMode.SolidWithMesh, "三维曲面 + 网格线"),
        new(SurfaceDisplayMode.SolidOnly, "仅三维曲面"),
        new(SurfaceDisplayMode.WireframeOnly, "仅线框网格")
    ];

    public IReadOnlyList<NamedOption<ProjectionKind>> ProjectionOptions { get; } =
    [
        new(ProjectionKind.Perspective, "透视投影 (Perspective)"),
        new(ProjectionKind.Orthographic, "正交投影 (Orthographic)")
    ];

    public IReadOnlyList<NamedOption<ColorMapKind>> ColorMapOptions { get; } =
    [
        new(ColorMapKind.Turbo, "Turbo (结构工程彩虹)"),
        new(ColorMapKind.Viridis, "Viridis (感知均匀)"),
        new(ColorMapKind.Coolwarm, "Coolwarm (蓝白红对称)")
    ];

    public IReadOnlyList<NamedOption<DisplacementComponent>> ComponentOptions { get; } =
    [
        new(DisplacementComponent.Magnitude, "合位移 |u|"),
        new(DisplacementComponent.Ux, "截面横向 Ux"),
        new(DisplacementComponent.Uy, "构件纵向 Uy"),
        new(DisplacementComponent.Uz, "截面竖向 Uz")
    ];

    public MainViewModel()
    {
        _currentMesh = SyntheticSectionFactory.Create(_selectedSection, _selectedMode, _selectedBoundary, _selectedDensity);
    }

    public SyntheticMeshData CurrentMesh
    {
        get => _currentMesh;
        private set
        {
            _currentMesh = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentCaseTitle));
            OnPropertyChanged(nameof(CurrentSectionDescription));
            OnPropertyChanged(nameof(CurrentModeDescription));
            OnPropertyChanged(nameof(ProvenanceBanner));
        }
    }

    public string CurrentCaseTitle => CurrentMesh.DisplayName;
    public string CurrentSectionDescription => CurrentMesh.SectionDescription;
    public string CurrentModeDescription => CurrentMesh.ModeDescription;
    public string ProvenanceBanner => $"⚠ {CurrentMesh.ProvenanceNotice}";

    public NamedOption<SectionKind> SelectedSectionOption
    {
        get => SectionOptions.First(x => x.Value == _selectedSection);
        set
        {
            if (value is null || value.Value == _selectedSection) return;
            _selectedSection = value.Value;
            OnPropertyChanged();
            RebuildMesh(fitCamera: true);
        }
    }

    public NamedOption<SyntheticModeKind> SelectedModeOption
    {
        get => ModeOptions.First(x => x.Value == _selectedMode);
        set
        {
            if (value is null || value.Value == _selectedMode) return;
            _selectedMode = value.Value;
            OnPropertyChanged();
            RebuildMesh(fitCamera: false);
        }
    }

    public NamedOption<BoundaryConditionKind> SelectedBoundaryOption
    {
        get => BoundaryOptions.First(x => x.Value == _selectedBoundary);
        set
        {
            if (value is null || value.Value == _selectedBoundary) return;
            _selectedBoundary = value.Value;
            OnPropertyChanged();
            RebuildMesh(fitCamera: false);
        }
    }

    public NamedOption<MeshDensityTier> SelectedDensityOption
    {
        get => DensityOptions.First(x => x.Value == _selectedDensity);
        set
        {
            if (value is null || value.Value == _selectedDensity) return;
            _selectedDensity = value.Value;
            OnPropertyChanged();
            RebuildMesh(fitCamera: false);
        }
    }

    public NamedOption<SurfaceDisplayMode> SelectedDisplayModeOption
    {
        get => DisplayModeOptions.First(x => x.Value == _displayMode);
        set
        {
            if (value is null || value.Value == _displayMode) return;
            _displayMode = value.Value;
            OnPropertyChanged();
            RenderOptionsChanged?.Invoke();
        }
    }

    public NamedOption<ProjectionKind> SelectedProjectionOption
    {
        get => ProjectionOptions.First(x => x.Value == _projection);
        set
        {
            if (value is null || value.Value == _projection) return;
            _projection = value.Value;
            OnPropertyChanged();
            ProjectionChanged?.Invoke(_projection);
        }
    }

    public NamedOption<ColorMapKind> SelectedColorMapOption
    {
        get => ColorMapOptions.First(x => x.Value == _colorMap);
        set
        {
            if (value is null || value.Value == _colorMap) return;
            _colorMap = value.Value;
            OnPropertyChanged();
            RenderOptionsChanged?.Invoke();
        }
    }

    public NamedOption<DisplacementComponent> SelectedComponentOption
    {
        get => ComponentOptions.First(x => x.Value == _displacementComponent);
        set
        {
            if (value is null || value.Value == _displacementComponent) return;
            _displacementComponent = value.Value;
            OnPropertyChanged();
            UpdateLegendLabels();
            RenderOptionsChanged?.Invoke();
        }
    }

    public double DeformationScale
    {
        get => _deformationScale;
        set
        {
            if (Math.Abs(_deformationScale - value) < 1e-4) return;
            _deformationScale = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DeformationScaleText));
            RenderOptionsChanged?.Invoke();
        }
    }

    public string DeformationScaleText => $"{DeformationScale:F2}×";

    public bool ShowUndeformedOverlay
    {
        get => _showUndeformedOverlay;
        set
        {
            if (_showUndeformedOverlay == value) return;
            _showUndeformedOverlay = value;
            OnPropertyChanged();
            RenderOptionsChanged?.Invoke();
        }
    }

    public bool ShowSlicePlane
    {
        get => _showSlicePlane;
        set
        {
            if (_showSlicePlane == value) return;
            _showSlicePlane = value;
            OnPropertyChanged();
            RenderOptionsChanged?.Invoke();
        }
    }

    public double SliceRatioY
    {
        get => _sliceRatioY;
        set
        {
            if (Math.Abs(_sliceRatioY - value) < 1e-4) return;
            _sliceRatioY = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SliceRatioText));
            RenderOptionsChanged?.Invoke();
        }
    }

    public string SliceRatioText => $"y/L = {SliceRatioY:F2} ({SliceRatioY * CurrentMesh.MemberLengthMm:F0} mm)";

    public bool EnableParallel
    {
        get => _enableParallel;
        set
        {
            if (_enableParallel == value) return;
            _enableParallel = value;
            OnPropertyChanged();
            RenderOptionsChanged?.Invoke();
        }
    }

    public bool EnableInteractiveHalfRes
    {
        get => _enableInteractiveHalfRes;
        set
        {
            if (_enableInteractiveHalfRes == value) return;
            _enableInteractiveHalfRes = value;
            OnPropertyChanged();
            RenderOptionsChanged?.Invoke();
        }
    }

    public bool IsAnimating
    {
        get => _isAnimating;
        set
        {
            if (_isAnimating == value) return;
            _isAnimating = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AnimationToggleLabel));
            if (!_isAnimating)
            {
                _animationPhaseRadians = 0;
                OnPropertyChanged(nameof(AnimationPhaseText));
                RenderOptionsChanged?.Invoke();
            }
        }
    }

    public string AnimationToggleLabel => IsAnimating ? "暂停屈曲动画" : "播放屈曲动画";

    public double AnimationSpeedHz
    {
        get => _animationSpeedHz;
        set
        {
            if (Math.Abs(_animationSpeedHz - value) < 1e-4) return;
            _animationSpeedHz = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AnimationSpeedText));
        }
    }

    public string AnimationSpeedText => $"{AnimationSpeedHz:F2} Hz";

    public string AnimationPhaseText => IsAnimating
        ? $"sin(ωt) = {Math.Sin(_animationPhaseRadians):+0.00;-0.00;0.00}"
        : "静态峰值 (1.00)";

    public string TelemetrySummary
    {
        get => _telemetrySummary;
        set { _telemetrySummary = value; OnPropertyChanged(); }
    }

    public string PickSummary
    {
        get => _pickSummary;
        set { _pickSummary = value; OnPropertyChanged(); }
    }

    public string ExportStatus
    {
        get => _exportStatus;
        set { _exportStatus = value; OnPropertyChanged(); }
    }

    public string LegendTitle
    {
        get => _legendTitle;
        private set { _legendTitle = value; OnPropertyChanged(); }
    }

    public string LegendMaxText
    {
        get => _legendMaxText;
        private set { _legendMaxText = value; OnPropertyChanged(); }
    }

    public string LegendMidText
    {
        get => _legendMidText;
        private set { _legendMidText = value; OnPropertyChanged(); }
    }

    public string LegendMinText
    {
        get => _legendMinText;
        private set { _legendMinText = value; OnPropertyChanged(); }
    }

    public void AdvanceAnimation(double deltaSeconds)
    {
        if (!IsAnimating) return;
        _animationPhaseRadians = (_animationPhaseRadians + deltaSeconds * AnimationSpeedHz * Math.PI * 2.0) % (Math.PI * 2.0);
        OnPropertyChanged(nameof(AnimationPhaseText));
        RenderOptionsChanged?.Invoke();
    }

    public void SetProgrammaticScene(
        SectionKind section,
        SyntheticModeKind mode,
        BoundaryConditionKind bc,
        MeshDensityTier density,
        bool fitCamera)
    {
        _selectedSection = section;
        _selectedMode = mode;
        _selectedBoundary = bc;
        _selectedDensity = density;
        OnPropertyChanged(nameof(SelectedSectionOption));
        OnPropertyChanged(nameof(SelectedModeOption));
        OnPropertyChanged(nameof(SelectedBoundaryOption));
        OnPropertyChanged(nameof(SelectedDensityOption));
        RebuildMesh(fitCamera);
    }

    public RenderOptions BuildRenderOptions(int selectedStripId = -1) => new()
    {
        DisplayMode = _displayMode,
        ColorMap = _colorMap,
        Component = _displacementComponent,
        DeformationScale = (float)_deformationScale,
        AnimationFactor = _isAnimating ? (float)Math.Sin(_animationPhaseRadians) : 1.0f,
        ShowUndeformedOverlay = _showUndeformedOverlay,
        ShowSlicePlane = _showSlicePlane,
        SliceRatioY = (float)_sliceRatioY,
        ShowOrientationTriad = true,
        EnableParallelRasterization = _enableParallel,
        EnableInteractiveHalfRes = _enableInteractiveHalfRes,
        SelectedStripId = selectedStripId
    };

    public void UpdateTelemetry(RenderStats stats, double copyMs, double totalMs, double p95Ms, double dpiScale)
    {
        double fps = totalMs > 0.01 ? 1000.0 / totalMs : 0;
        double managedMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
        TelemetrySummary =
            $"网格: {stats.InputTriangles:N0} 三角形 (可见 {stats.VisibleTriangles:N0}, 近面裁剪 {stats.ClippedTriangles}) | " +
            $"像素: {stats.RenderWidth}×{stats.RenderHeight} (DPI {dpiScale:F2}×) | " +
            $"渲染: {stats.TotalMs:F2} ms + 位图拷贝: {copyMs:F2} ms = {totalMs:F2} ms ({fps:F1} FPS) | " +
            $"P95: {p95Ms:F2} ms | 托管堆: {managedMb:F1} MB";
    }

    public void UpdatePickInfo(PickHitResult hit)
    {
        PickSummary = hit.Hit
            ? $"拾取命中: 条带 #{hit.StripId} [{hit.RegionLabel}] | 轴向段 #{hit.AxialSliceIndex} | 相对位移 |u| = {hit.RelativeDisplacement:F3} | Z = {hit.Depth:F4}"
            : "背景区域（悬停或点击构件表面以通过 ID 缓冲拾取条带）";
    }

    private void RebuildMesh(bool fitCamera)
    {
        CurrentMesh = SyntheticSectionFactory.Create(_selectedSection, _selectedMode, _selectedBoundary, _selectedDensity);
        OnPropertyChanged(nameof(SliceRatioText));
        SceneNeedsRebuild?.Invoke(fitCamera);
    }

    private void UpdateLegendLabels()
    {
        switch (_displacementComponent)
        {
            case DisplacementComponent.Magnitude:
                LegendTitle = "相对振型 |u| (模拟)";
                LegendMaxText = "1.00";
                LegendMidText = "0.50";
                LegendMinText = "0.00";
                break;
            case DisplacementComponent.Ux:
                LegendTitle = "相对位移 Ux (模拟)";
                LegendMaxText = "+1.00";
                LegendMidText = "0.00";
                LegendMinText = "-1.00";
                break;
            case DisplacementComponent.Uy:
                LegendTitle = "相对位移 Uy (模拟)";
                LegendMaxText = "+1.00";
                LegendMidText = "0.00";
                LegendMinText = "-1.00";
                break;
            case DisplacementComponent.Uz:
                LegendTitle = "相对位移 Uz (模拟)";
                LegendMaxText = "+1.00";
                LegendMidText = "0.00";
                LegendMinText = "-1.00";
                break;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
