using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Animusphere.ModePreview3D.App.ViewModels;
using Animusphere.ModePreview3D.Controls;
using Animusphere.ModePreview3D.Rendering;
using PreviewRenderOptions = Animusphere.ModePreview3D.Rendering.RenderOptions;

namespace Animusphere.ModePreview3D.App;

public sealed partial class MainWindow : Window
{
    private readonly PreviewViewModel _viewModel = new();
    private readonly DispatcherTimer _animationTimer;
    private readonly Stopwatch _animClock = Stopwatch.StartNew();
    private double _lastAnimTimeSec;

    public PreviewViewModel ViewModel => _viewModel;
    public BucklingModeViewport3D Viewport => Viewport3D;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;

        _viewModel.SceneRebuilt += (scene, fitCamera) =>
        {
            Viewport3D.SetOptions(_viewModel.BuildRenderOptions());
            Viewport3D.SetScene(scene, fitCamera);
            UpdateLegendGradient(_viewModel.SelectedColorMapOption.Value);
        };

        _viewModel.OptionsChanged += options =>
        {
            Viewport3D.SetOptions(options);
            UpdateLegendGradient(options.ColorMap);
        };

        _viewModel.ProjectionChanged += proj => Viewport3D.SetProjection(proj);

        Viewport3D.FramePresented += (stats, copyMs, totalMs, p95Ms) =>
        {
            _viewModel.UpdateTelemetry(stats, copyMs, totalMs, p95Ms, Viewport3D.CurrentDpiScale);
        };

        Viewport3D.HoverPicked += hit => _viewModel.UpdatePick(hit);

        Viewport3D.SetOptions(_viewModel.BuildRenderOptions());
        Viewport3D.SetScene(_viewModel.CurrentScene, fitCamera: true);
        UpdateLegendGradient(_viewModel.SelectedColorMapOption.Value);

        _animationTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _animationTimer.Tick += (_, _) =>
        {
            double now = _animClock.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _lastAnimTimeSec, 0.0, 0.1);
            _lastAnimTimeSec = now;
            _viewModel.StepAnimation(dt);
        };

        Closed += (_, _) =>
        {
            _animationTimer.Stop();
            Viewport3D.Dispose();
        };
    }

    private void UpdateLegendGradient(ColorMapKind kind)
    {
        var stops = new GradientStops();
        const int steps = 12;
        for (int i = 0; i <= steps; i++)
        {
            float offset = (float)i / steps;
            var (r, g, b) = ColorMap.Sample(kind, 1f - offset);
            stops.Add(new GradientStop(Color.FromRgb(r, g, b), offset));
        }

        ColorLegendBar.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1.0, RelativeUnit.Relative),
            GradientStops = stops
        };
    }

    public void CaptureWindowPng(string outputPath)
    {
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        double scaling = RenderScaling > 0 ? RenderScaling : 1.0;
        int pixelW = Math.Max(1, (int)Math.Round(Bounds.Width * scaling));
        int pixelH = Math.Max(1, (int)Math.Round(Bounds.Height * scaling));
        double dpi = 96.0 * scaling;

        using var rtb = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(dpi, dpi));
        rtb.Render(this);
        rtb.Save(outputPath, new PngBitmapEncoderOptions());
    }

    private void OnResetView(object? sender, RoutedEventArgs e)
    {
        _viewModel.SelectedProjectionOption = _viewModel.ProjectionOptions[0];
        Viewport3D.ResetView();
    }

    private void OnPresetIsometric(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.Isometric);
    private void OnPresetFront(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.FrontSection);
    private void OnPresetSide(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.SideElevation);
    private void OnPresetTop(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.TopPlan);
    private void OnPresetCloseEnd(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.CloseEndView);

    private void OnToggleModeDirection(object? sender, RoutedEventArgs e) => _viewModel.ToggleModeDirection();

    private void OnToggleAnimation(object? sender, RoutedEventArgs e)
    {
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
        string dir = Path.Combine(Environment.CurrentDirectory, "exports");
        string path = PngExportPathAllocator.ReserveUniquePngPath(dir, "m-preview-viewport");
        Viewport3D.ExportViewportPng(path, 1920, 1080);
        _viewModel.ExportStatus = $"已导出 1080p 视口 PNG: {path}";
    }

    private void OnExportWindowPng(object? sender, RoutedEventArgs e)
    {
        string dir = Path.Combine(Environment.CurrentDirectory, "exports");
        string path = PngExportPathAllocator.ReserveUniquePngPath(dir, "m-preview-window");
        PngExportPathAllocator.CommitPngToReservedPath(path, CaptureWindowPng);
        _viewModel.ExportStatus = $"已导出完整界面 PNG: {path}";
    }
}
