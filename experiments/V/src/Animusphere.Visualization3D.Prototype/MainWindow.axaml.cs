using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Animusphere.Visualization3D.Prototype.Controls;
using Animusphere.Visualization3D.Prototype.Rendering;
using Animusphere.Visualization3D.Prototype.ViewModels;

namespace Animusphere.Visualization3D.Prototype;

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly DispatcherTimer _animTimer;
    private readonly Stopwatch _animStopwatch = new();
    private int _selectedStripId = -1;

    public MainViewModel ViewModel => _vm;
    public Viewport3DControl Viewport => Viewport3D;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;

        _vm.SceneNeedsRebuild += fitCamera =>
        {
            _selectedStripId = -1;
            Viewport3D.SetScene(_vm.CurrentMesh, fitCamera);
            SyncOptionsToViewport();
        };

        _vm.RenderOptionsChanged += () =>
        {
            UpdateLegendGradient();
            SyncOptionsToViewport();
        };

        _vm.ProjectionChanged += proj => Viewport3D.SetProjection(proj);

        Viewport3D.FramePresented += (stats, copyMs, totalMs, p95Ms) =>
        {
            _vm.UpdateTelemetry(stats, copyMs, totalMs, p95Ms, Viewport3D.CurrentDpiScale);
        };

        Viewport3D.HoverPicked += hit =>
        {
            _vm.UpdatePickInfo(hit);
            int nextStrip = hit.Hit ? hit.StripId : -1;
            if (nextStrip != _selectedStripId)
            {
                _selectedStripId = nextStrip;
            }
        };

        _animTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _animTimer.Tick += (_, _) =>
        {
            if (!_vm.IsAnimating) return;
            double dt = _animStopwatch.Elapsed.TotalSeconds;
            _animStopwatch.Restart();
            _vm.AdvanceAnimation(Math.Clamp(dt, 0.001, 0.1));
        };

        Opened += (_, _) =>
        {
            UpdateLegendGradient();
            Viewport3D.SetScene(_vm.CurrentMesh, fitCamera: true);
            SyncOptionsToViewport();
        };

        Closed += (_, _) =>
        {
            _animTimer.Stop();
            Viewport3D.Dispose();
        };
    }

    public void SyncOptionsToViewport()
    {
        Viewport3D.SetOptions(_vm.BuildRenderOptions(_selectedStripId));
    }

    public void UpdateLegendGradient()
    {
        var kind = _vm.SelectedColorMapOption.Value;
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1.0, RelativeUnit.Relative)
        };

        // Top = 1.0 (max displacement), Bottom = 0.0 (zero displacement)
        const int stops = 8;
        for (int i = 0; i <= stops; i++)
        {
            double offset = (double)i / stops;
            float t = (float)(1.0 - offset);
            var (r, g, b) = ColorMap.Sample(kind, t);
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(r, g, b), offset));
        }

        ColorLegendBar.Background = brush;
    }

    public void CaptureFullWindowPng(string outputPath)
    {
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        double scale = RenderScaling <= 0 ? 1.0 : RenderScaling;
        int pixelW = Math.Max(64, (int)Math.Round(Bounds.Width * scale));
        int pixelH = Math.Max(64, (int)Math.Round(Bounds.Height * scale));
        var dpi = new Vector(96.0 * scale, 96.0 * scale);

        using var rtb = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), dpi);
        rtb.Render(this);
        rtb.Save(outputPath);
    }

    private void OnToggleAnimation(object? sender, RoutedEventArgs e)
    {
        _vm.IsAnimating = !_vm.IsAnimating;
        if (_vm.IsAnimating)
        {
            _animStopwatch.Restart();
            _animTimer.Start();
        }
        else
        {
            _animTimer.Stop();
        }
    }

    private void OnPresetIsometric(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.Isometric);
    private void OnPresetFront(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.FrontSection);
    private void OnPresetSide(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.SideElevation);
    private void OnPresetTop(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.TopPlan);
    private void OnPresetCloseEnd(object? sender, RoutedEventArgs e) => Viewport3D.ApplyCameraPreset(CameraPreset.CloseEndView);

    private async void OnExportViewportPng(object? sender, RoutedEventArgs e)
    {
        string defaultName = $"viewport-{_vm.CurrentMesh.CaseId}-{DateTime.Now:yyyyMMdd-HHmmss}.png";
        string? path = await PickSavePngPathAsync(defaultName);
        if (string.IsNullOrWhiteSpace(path)) return;

        Viewport3D.ExportViewportPng(path, 1920, 1080);
        _vm.ExportStatus = $"已导出 1920×1080 视口 PNG: {path}";
    }

    private async void OnExportWindowPng(object? sender, RoutedEventArgs e)
    {
        string defaultName = $"window-{_vm.CurrentMesh.CaseId}-{DateTime.Now:yyyyMMdd-HHmmss}.png";
        string? path = await PickSavePngPathAsync(defaultName);
        if (string.IsNullOrWhiteSpace(path)) return;

        CaptureFullWindowPng(path);
        _vm.ExportStatus = $"已导出完整界面截图 PNG: {path}";
    }

    private async Task<string?> PickSavePngPathAsync(string suggestedFileName)
    {
        if (StorageProvider is { CanSave: true })
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出 PNG 图片",
                SuggestedFileName = suggestedFileName,
                DefaultExtension = "png",
                FileTypeChoices =
                [
                    new FilePickerFileType("PNG 图像") { Patterns = ["*.png"] }
                ]
            });
            return file?.TryGetLocalPath();
        }

        string fallbackDir = Path.Combine(AppContext.BaseDirectory, "exports");
        Directory.CreateDirectory(fallbackDir);
        return Path.Combine(fallbackDir, suggestedFileName);
    }
}
