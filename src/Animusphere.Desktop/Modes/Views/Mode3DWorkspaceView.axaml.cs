using System.Diagnostics;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Animusphere.Desktop.Controls;
using Animusphere.Desktop.Modes.Controls;
using Animusphere.Desktop.Modes.Rendering;
using Animusphere.Desktop.Modes.Scene;

namespace Animusphere.Desktop.Modes.Views;

/// <summary>
/// Avalonia 12 product view hosting <see cref="ModeViewport3D"/> and binding to <see cref="Mode3DViewModel"/>.
/// Supports real-time orbit/pan/zoom, deformation scaling, harmonic animation, live bilingual switching
/// (preserving camera viewpoint), explicit viewport clearing on invalidation/mismatch, and collision-safe
/// provenance-stamped PNG export.
/// </summary>
public sealed partial class Mode3DWorkspaceView : UserControl
{
    private readonly DispatcherTimer _animationTimer;
    private readonly Stopwatch _animClock = Stopwatch.StartNew();
    private Mode3DViewModel? _viewModel;
    private double _lastAnimTimeSec;

    public Mode3DViewModel ViewModel => _viewModel
        ?? throw new InvalidOperationException("Mode3DWorkspaceView has not been bound to a Mode3DViewModel.");

    public ModeViewport3D Viewport => Viewport3D;

    public Mode3DWorkspaceView()
    {
        InitializeComponent();

        _animationTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _animationTimer.Tick += (_, _) =>
        {
            if (_viewModel is null)
            {
                return;
            }

            double now = _animClock.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _lastAnimTimeSec, 0.0, 0.1);
            _lastAnimTimeSec = now;
            _viewModel.StepAnimation(dt);
        };
    }

    public Mode3DWorkspaceView(Mode3DViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        AttachViewModel(viewModel);
    }

    private void AttachViewModel(Mode3DViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;

        viewModel.SceneUpdated += OnSceneUpdated;
        viewModel.SceneCleared += OnSceneCleared;
        viewModel.OptionsChanged += OnOptionsChanged;
        viewModel.ProjectionChanged += OnProjectionChanged;

        Viewport3D.FramePresented += (stats, copyMs, totalMs, p95Ms) =>
        {
            viewModel.UpdateTelemetry(stats, copyMs, totalMs, p95Ms, Viewport3D.CurrentDpiScale);
        };
        Viewport3D.HoverPicked += hit => viewModel.UpdatePick(hit);

        Viewport3D.SetOptions(viewModel.BuildRenderOptions());
        UpdateLegendGradient(viewModel.SelectedColorMapOption.Value);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(Mode3DViewModel.ResetViewText))
            {
                ApplyLocalizedChromeAndToolTips();
            }
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(Mode3DViewModel.IsLastExportError))
            {
                UpdateExportStatusBrush();
            }
        };
        ApplyLocalizedChromeAndToolTips();
        UpdateExportStatusBrush();
        if (viewModel.ActiveScene is { } initialScene)
        {
            Viewport3D.SetScene(initialScene, fitCamera: true);
        }
        else
        {
            Viewport3D.ClearScene();
        }
    }

    public string ExportViewportPng(
        string? directoryOverride = null,
        DateTimeOffset? timestampOverride = null,
        int width = 1920,
        int height = 1080)
    {
        Mode3DViewModel vm = ViewModel;
        if (!vm.HasActiveScene)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportNoScene);
            throw new InvalidOperationException("Cannot export PNG without an active valid 3D scene.");
        }

        string reservedPath = vm.ReserveExportPath("animusphere-mode3d-viewport", directoryOverride, timestampOverride);
        try
        {
            var (line1, line2) = vm.BuildExportProvenanceLines();
            Viewport3D.ExportViewportPngToReservedPath(reservedPath, line1, line2, width, height);
            vm.RecordExportSuccess(reservedPath, isViewport: true);
            return reservedPath;
        }
        catch (Exception ex)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportFailed, ex.Message);
            throw;
        }
    }

    public bool TryExportViewportPngWithFeedback(ShellViewModel? shell = null, string? directoryOverride = null)
    {
        ShellViewModel? resolvedShell = shell ?? FindShellViewModel();
        Mode3DViewModel vm = ViewModel;
        if (!vm.HasActiveScene)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportNoScene);
            resolvedShell?.PostStatusNotice(
                resolvedShell.Localization.GetString("shell.notice.export3dNoScene"),
                ShellStatusSeverity.Error);
            return false;
        }

        try
        {
            string savedPath = ExportViewportPng(directoryOverride);
            resolvedShell?.PostStatusNotice(
                resolvedShell.Localization.Format("shell.notice.export3dSuccessFormat", savedPath),
                ShellStatusSeverity.Normal);
            return true;
        }
        catch (Exception ex)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportFailed, ex.Message);
            resolvedShell?.PostStatusNotice(
                resolvedShell.Localization.Format("shell.notice.export3dFailedFormat", ex.Message),
                ShellStatusSeverity.Error);
            return false;
        }
    }

    public bool TryExportPanelPngWithFeedback(ShellViewModel? shell = null, string? directoryOverride = null)
    {
        ShellViewModel? resolvedShell = shell ?? FindShellViewModel();
        Mode3DViewModel vm = ViewModel;
        if (!vm.HasActiveScene)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportNoScene);
            resolvedShell?.PostStatusNotice(
                resolvedShell.Localization.GetString("shell.notice.export3dNoScene"),
                ShellStatusSeverity.Error);
            return false;
        }

        try
        {
            string savedPath = ExportPanelPng(directoryOverride);
            resolvedShell?.PostStatusNotice(
                resolvedShell.Localization.Format("shell.notice.export3dSuccessFormat", savedPath),
                ShellStatusSeverity.Normal);
            return true;
        }
        catch (Exception ex)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportFailed, ex.Message);
            resolvedShell?.PostStatusNotice(
                resolvedShell.Localization.Format("shell.notice.export3dFailedFormat", ex.Message),
                ShellStatusSeverity.Error);
            return false;
        }
    }

    private ShellViewModel? FindShellViewModel()
        => this.FindLogicalAncestorOfType<ShellWorkspaceView>()?.DataContext as ShellViewModel;

    private void UpdateExportStatusBrush()
    {
        if (Mode3DExportStatusBlock is null || _viewModel is null) return;
        string brushKey = _viewModel.IsLastExportError ? "DangerTextBrush" : "AccentTextBrush";
        Mode3DExportStatusBlock.Bind(TextBlock.ForegroundProperty, Mode3DExportStatusBlock.GetResourceObservable(brushKey));
    }

    public string ExportPanelPng(
        string? directoryOverride = null,
        DateTimeOffset? timestampOverride = null)
    {
        Mode3DViewModel vm = ViewModel;
        if (!vm.HasActiveScene)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportNoScene);
            throw new InvalidOperationException("Cannot export panel PNG without an active valid 3D scene.");
        }

        string reservedPath = vm.ReserveExportPath("animusphere-mode3d-view", directoryOverride, timestampOverride);
        try
        {
            double scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
            if (scaling <= 0) scaling = 1.0;

            int pixelW = Math.Max(64, (int)Math.Round(Bounds.Width * scaling));
            int pixelH = Math.Max(64, (int)Math.Round(Bounds.Height * scaling));
            double dpi = 96.0 * scaling;

            ModePngExportPathAllocator.CommitPngToReservedPath(reservedPath, tempPath =>
            {
                using var rtb = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(dpi, dpi));
                rtb.Render(this);
                rtb.Save(tempPath, new PngBitmapEncoderOptions());
            });

            vm.RecordExportSuccess(reservedPath, isViewport: false);
            return reservedPath;
        }
        catch (Exception ex)
        {
            vm.RecordExportFailure(ModesDiagnosticCodes.ExportFailed, ex.Message);
            throw;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _animationTimer.Stop();
    }

    private void OnSceneUpdated(ModeRenderScene scene, bool fitCamera)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplySceneOnUiThread(scene, fitCamera);
        }
        else
        {
            Dispatcher.UIThread.Post(() => ApplySceneOnUiThread(scene, fitCamera));
        }
    }

    private void ApplySceneOnUiThread(ModeRenderScene scene, bool fitCamera)
    {
        if (_viewModel is null)
        {
            return;
        }

        Viewport3D.SetOptions(_viewModel.BuildRenderOptions());
        Viewport3D.SetScene(scene, fitCamera);
        UpdateLegendGradient(_viewModel.SelectedColorMapOption.Value);
    }

    private void OnSceneCleared(string diagnosticCode, string reason)
    {
        _ = diagnosticCode;
        _ = reason;

        if (Dispatcher.UIThread.CheckAccess())
        {
            ClearViewportOnUiThread();
        }
        else
        {
            Dispatcher.UIThread.Post(ClearViewportOnUiThread);
        }
    }

    private void ClearViewportOnUiThread()
    {
        _animationTimer.Stop();
        Viewport3D.ClearScene();
    }

    private void OnOptionsChanged(ModeRenderOptions options)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Viewport3D.SetOptions(options);
            UpdateLegendGradient(options.ColorMap);
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                Viewport3D.SetOptions(options);
                UpdateLegendGradient(options.ColorMap);
            });
        }
    }

    private void OnProjectionChanged(ModeProjectionKind projection)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Viewport3D.SetProjection(projection);
        }
        else
        {
            Dispatcher.UIThread.Post(() => Viewport3D.SetProjection(projection));
        }
    }

    private void UpdateLegendGradient(ModeColorMapKind kind)
    {
        var stops = new GradientStops();
        const int steps = 12;
        for (int i = 0; i <= steps; i++)
        {
            float offset = (float)i / steps;
            var (r, g, b) = ModeColorMap.Sample(kind, 1f - offset);
            stops.Add(new GradientStop(Color.FromRgb(r, g, b), offset));
        }

        ColorLegendBar.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
            GradientStops = stops
        };
    }

    private void OnResetView(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.SelectedProjectionOption = _viewModel.ProjectionOptions[0];
        }

        Viewport3D.ResetView();
    }

    private void OnPresetIsometric(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(ModeCameraPreset.Isometric);
    private void OnPresetFront(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.SelectedProjectionOption = _viewModel.ProjectionOptions.Single(o => o.Value == ModeProjectionKind.Orthographic);
        Viewport3D.ApplyCameraPreset(ModeCameraPreset.FrontSection);
    }
    private void OnPresetSide(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(ModeCameraPreset.SideElevation);
    private void OnPresetTop(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(ModeCameraPreset.TopPlan);
    private void OnPresetCloseEnd(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(ModeCameraPreset.CloseEndView);

    private void OnToggleModeDirection(object? sender, RoutedEventArgs e) => _viewModel?.ToggleModeDirection();
    private void OnPrevMode(object? sender, RoutedEventArgs e) => _viewModel?.StepMode(-1);
    private void OnNextMode(object? sender, RoutedEventArgs e) => _viewModel?.StepMode(+1);

    private void OnToggleRightPane(object? sender, RoutedEventArgs e)
    {
        bool next = !Mode3DRightPane.IsVisible;
        Mode3DRightPane.IsVisible = next;
        Mode3DSplitter.IsVisible = next;
        Mode3DMainGrid.ColumnDefinitions[2].Width = next ? new GridLength(272) : new GridLength(0);
        Mode3DMainGrid.ColumnDefinitions[1].Width = next ? new GridLength(3) : new GridLength(0);
    }

    private void ApplyLocalizedChromeAndToolTips()
    {
        bool isEn = _viewModel?.Localization.CurrentLanguage == Animusphere.Desktop.Localization.AppLanguage.En;
        ModeResultCardTitle.Text = isEn ? "Mode Summary" : "模态结果";
        ModeDisplayExpander.Header = isEn ? "Display Settings" : "显示设置";
        ModeDensityLabel.Text = isEn ? "Sampling Density" : "网格采样密度";
        ModeExportViewportBtn.Content = isEn ? "Viewport PNG" : "导出视口";
        ModeExportPanelBtn.Content = isEn ? "Full View PNG" : "导出视图";
        ModeDetailsExpander.Header = isEn ? "Calculation Details & Notes" : "计算详情与人工标注";

        RichToolTipBuilder.Apply(PresetIsoBtn, isEn ? "Isometric View" : "等轴测视图");
        RichToolTipBuilder.Apply(PresetFrontBtn, isEn ? "Front Section View" : "截面正视图");
        RichToolTipBuilder.Apply(PresetSideBtn, isEn ? "Side Elevation View" : "侧视图");
        RichToolTipBuilder.Apply(PresetTopBtn, isEn ? "Top Plan View" : "俯视图");
        RichToolTipBuilder.Apply(PresetEndBtn, isEn ? "End Close-Up View" : "端部特写");
        RichToolTipBuilder.Apply(ResetViewBtn, isEn ? "Reset 3D View" : "重置三维视角", "R");
        RichToolTipBuilder.Apply(ToggleUndeformedBtn, isEn ? "Undeformed Outline" : "显示原始未变形轮廓");
        RichToolTipBuilder.Apply(ToggleNodesBtn, isEn ? "Section Nodes" : "显示截面节点");
        RichToolTipBuilder.Apply(ToggleAxesBtn, isEn ? "World Axes" : "显示全局坐标轴");
        RichToolTipBuilder.Apply(ToggleSliceBtn, isEn ? "Cross-Section Slice" : "启用截面剖切面");
        RichToolTipBuilder.Apply(ExportViewportBtn, isEn ? "Export Viewport PNG" : "导出三维视口图片");
        RichToolTipBuilder.Apply(ToggleRightPaneBtn, isEn ? "Toggle Display Panel" : "折叠 / 展开显示设置面板");
        RichToolTipBuilder.Apply(PrevModeBtn, isEn ? "Previous Mode" : "上一阶模态");
        RichToolTipBuilder.Apply(NextModeBtn, isEn ? "Next Mode" : "下一阶模态");
        RichToolTipBuilder.Apply(FlipDirectionBtn, isEn ? "Flip Deformation Sign (±1)" : "反转变形方向 (±1)");
        RichToolTipBuilder.Apply(AnimateToggleBtn, isEn ? "Play / Pause Harmonic Animation" : "播放 / 暂停谐波振型动画");
    }

    private void OnToggleAnimation(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.IsAnimating = !_viewModel.IsAnimating;
        if (_viewModel.IsAnimating)
        {
            _lastAnimTimeSec = _animClock.Elapsed.TotalSeconds;
            _animationTimer.Start();
        }
        else
        {
            _animationTimer.Stop();
        }
    }

    private void OnExportViewportPng(object? sender, RoutedEventArgs e)
    {
        _ = TryExportViewportPngWithFeedback();
    }

    private void OnExportPanelPng(object? sender, RoutedEventArgs e)
    {
        _ = TryExportPanelPngWithFeedback();
    }

    private void OnCfsmClusterMemberClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ModeCfsmClusterMemberTarget { IsSelectable: true } member })
        {
            _ = _viewModel?.CfsmEvidence.TrySelectClusterMember(member.OriginalLengthIndex, member.OriginalModeNumber);
        }
    }

    private async void OnSaveCfsmManualAnnotation(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is { } vm)
        {
            await vm.CfsmEvidence.SaveManualAnnotationAsync();
        }
    }
}
