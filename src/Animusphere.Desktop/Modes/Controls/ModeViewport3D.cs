using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Animusphere.Desktop.Modes.Rendering;
using Animusphere.Desktop.Modes.Scene;

namespace Animusphere.Desktop.Modes.Controls;

/// <summary>
/// Safe managed Avalonia 12 3D buckling mode viewport control built on Task V / M-Preview's
/// double-buffered <see cref="WriteableBitmap"/> + multi-threaded CPU software rasterizer.
/// Supports orbit/pan/zoom, view reset (button / double-click / R), hover strip picking,
/// HiDPI scaling, stale-frame cancellation, explicit full clear on invalidation/error,
/// and provenance-stamped PNG export without any unsafe blocks.
/// </summary>
public sealed class ModeViewport3D : Control, IDisposable
{
    private static readonly IBrush DarkClearedBackgroundBrush = new SolidColorBrush(Color.FromRgb(22, 26, 34));
    private static readonly IBrush LightClearedBackgroundBrush = new SolidColorBrush(Color.FromRgb(236, 240, 246));
    private IBrush ClearedBackgroundBrush => ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light ? LightClearedBackgroundBrush : DarkClearedBackgroundBrush;
    private static readonly IBrush ExportBannerBackgroundBrush = new SolidColorBrush(Color.FromArgb(238, 12, 17, 26));
    private static readonly IBrush ExportBannerBorderBrush = new SolidColorBrush(Color.FromRgb(217, 119, 6));
    private static readonly IBrush ExportBannerLine2Brush = new SolidColorBrush(Color.FromRgb(253, 230, 138));
    private static readonly FontFamily BannerFontFamily = new("Microsoft YaHei UI, PingFang SC, Noto Sans CJK SC, Inter, Segoe UI, sans-serif");

    private readonly ModeCpuSoftwareRasterizer _rasterizer = new();
    private readonly ModeFrameBuffers _frameBuffers = new();
    private readonly ModeRenderFrameRequestManager _requestManager = new();

    private WriteableBitmap? _frontBitmap;
    private WriteableBitmap? _backBitmap;
    private int _bitmapWidth;
    private int _bitmapHeight;

    private ModeRenderScene? _scene;
    private readonly ModeCamera3D _camera = new();
    private ModeRenderOptions _options = new();

    private bool _isOrbiting;
    private bool _isPanning;
    private Point _lastPointerPos;

    private readonly double[] _recentFrameTimesMs = new double[64];
    private int _frameTimeCursor;
    private int _frameTimeCount;

    private int _bitmapAllocations;
    private int _bitmapDisposals;
    private bool _disposed;

    public ModeCamera3D Camera => _camera;
    public ModeRenderScene? CurrentScene => _scene;
    public bool HasRenderedFrame => _scene is not null && _frontBitmap is not null;
    public ModeRenderStats LastRenderStats { get; private set; }
    public double LastBitmapCopyMs { get; private set; }
    public double LastTotalPresentMs { get; private set; }
    public double CurrentDpiScale { get; private set; } = 1.0;
    public ModePickHitResult LastPickResult { get; private set; }
    public int BitmapAllocations => _bitmapAllocations;
    public int BitmapDisposals => _bitmapDisposals;
    public long DroppedFrames => _requestManager.DroppedFrameCount;

    public event Action<ModeRenderStats, double, double, double>? FramePresented;
    public event Action<ModePickHitResult>? HoverPicked;
    public event Action? ViewResetRequested;

    public ModeViewport3D()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) =>
        {
            _options = _options with { UseLightBackground = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light };
            if (_scene is not null)
            {
                RequestRenderNow();
            }
            else
            {
                InvalidateVisual();
            }
        };
    }

    public void SetScene(ModeRenderScene scene, bool fitCamera)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (_disposed)
        {
            return;
        }

        _scene = scene;
        if (fitCamera)
        {
            _camera.FitToScene(scene, ModeCameraPreset.Isometric);
        }

        RequestRenderNow();
    }

    /// <summary>
    /// Cancels pending renders, clears the active scene, wipes frame buffers, and disposes presented bitmaps
    /// so zero pixels from any previously shown mode can linger after invalidation, error, or cross-source rejection.
    /// </summary>
    public void ClearScene()
    {
        _requestManager.CancelPendingRequests();
        _scene = null;
        LastRenderStats = default;
        LastBitmapCopyMs = 0;
        LastTotalPresentMs = 0;
        LastPickResult = default;
        _frameBuffers.Clear(ModeFrameBuffers.PackBgra(18, 22, 30));
        DisposeBitmaps();
        HoverPicked?.Invoke(default);
        InvalidateVisual();
    }

    public void SetOptions(ModeRenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options with { UseLightBackground = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light };
        if (_scene is not null)
        {
            RequestRenderNow();
        }
    }

    public void ResetView()
    {
        if (_scene is null)
        {
            return;
        }

        _camera.ResetView(_scene);
        ViewResetRequested?.Invoke();
        RequestRenderNow();
    }

    public void ApplyCameraPreset(ModeCameraPreset preset)
    {
        if (_scene is null)
        {
            return;
        }

        _camera.FitToScene(_scene, preset);
        RequestRenderNow();
    }

    public void SetProjection(ModeProjectionKind projection)
    {
        _camera.Projection = projection;
        if (_scene is not null)
        {
            RequestRenderNow();
        }
    }

    public ModeCameraSnapshot CaptureCameraState() => _camera.CaptureSnapshot();

    public void RestoreCameraState(ModeCameraSnapshot snapshot)
    {
        _camera.RestoreSnapshot(snapshot);
        if (_scene is not null)
        {
            RequestRenderNow();
        }
    }

    public double GetRollingP95Ms()
    {
        if (_frameTimeCount == 0)
        {
            return 0;
        }

        var slice = _recentFrameTimesMs.AsSpan(0, _frameTimeCount).ToArray();
        Array.Sort(slice);
        int idx = Math.Clamp((int)Math.Ceiling(slice.Length * 0.95) - 1, 0, slice.Length - 1);
        return slice[idx];
    }

    public void ResetTelemetry()
    {
        _frameTimeCursor = 0;
        _frameTimeCount = 0;
    }

    public double RequestRenderNow(int? overridePixelWidth = null, int? overridePixelHeight = null)
    {
        if (_disposed || _scene is null)
        {
            return 0;
        }

        double dpiScale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        if (dpiScale <= 0)
        {
            dpiScale = 1.0;
        }

        CurrentDpiScale = dpiScale;

        int targetW = overridePixelWidth ?? Math.Max(64, (int)Math.Round(Bounds.Width * dpiScale));
        int targetH = overridePixelHeight ?? Math.Max(64, (int)Math.Round(Bounds.Height * dpiScale));
        if (targetW < 64 || targetH < 64)
        {
            return 0;
        }

        var (version, ct) = _requestManager.BeginNextRequest();
        var frameSw = Stopwatch.StartNew();

        ModeRenderStats stats;
        try
        {
            stats = _rasterizer.Render(_scene, _camera, _options, _frameBuffers, targetW, targetH, ct);
        }
        catch (OperationCanceledException)
        {
            return 0;
        }

        if (!_requestManager.TryAcceptCompletedFrame(version) || _scene is null)
        {
            return 0;
        }

        var copySw = Stopwatch.StartNew();
        EnsureBitmaps(_frameBuffers.Width, _frameBuffers.Height);
        CopyIntBufferToBitmap(_frameBuffers.ColorBuffer, _frameBuffers.Width, _frameBuffers.Height, _backBitmap!);
        SwapBitmaps();
        copySw.Stop();

        frameSw.Stop();
        LastRenderStats = stats;
        LastBitmapCopyMs = copySw.Elapsed.TotalMilliseconds;
        LastTotalPresentMs = frameSw.Elapsed.TotalMilliseconds;

        _recentFrameTimesMs[_frameTimeCursor] = LastTotalPresentMs;
        _frameTimeCursor = (_frameTimeCursor + 1) % _recentFrameTimesMs.Length;
        if (_frameTimeCount < _recentFrameTimesMs.Length)
        {
            _frameTimeCount++;
        }

        InvalidateVisual();
        FramePresented?.Invoke(stats, LastBitmapCopyMs, LastTotalPresentMs, GetRollingP95Ms());
        return LastTotalPresentMs;
    }

    /// <summary>
    /// Renders a full-resolution PNG with an embedded two-line provenance &amp; unclassified header strip
    /// and commits it atomically to a pre-reserved collision-free path.
    /// </summary>
    public void ExportViewportPngToReservedPath(
        string reservedOutputPath,
        string provenanceLine1,
        string provenanceLine2,
        int exportWidth = 1920,
        int exportHeight = 1080)
    {
        if (_scene is null)
        {
            throw new InvalidOperationException("Cannot export viewport PNG while no valid 3D scene is loaded.");
        }

        var exportBuffers = new ModeFrameBuffers();
        var exportOptions = _options with { EnableInteractiveHalfRes = false };
        _rasterizer.Render(_scene, _camera, exportOptions, exportBuffers, exportWidth, exportHeight);

        var size = new PixelSize(exportBuffers.Width, exportBuffers.Height);
        var dpi = new Vector(96, 96);

        ModePngExportPathAllocator.CommitPngToReservedPath(reservedOutputPath, tempPath =>
        {
            using var frame = new WriteableBitmap(size, dpi, PixelFormat.Bgra8888, AlphaFormat.Opaque);
            CopyIntBufferToBitmap(exportBuffers.ColorBuffer, exportBuffers.Width, exportBuffers.Height, frame);

            using var target = new RenderTargetBitmap(size, dpi);
            using (var dc = target.CreateDrawingContext())
            {
                dc.DrawImage(frame, new Rect(0, 0, size.Width, size.Height));

                double fontSize1 = Math.Clamp(size.Width / 85.0, 12, 22);
                double fontSize2 = Math.Clamp(size.Width / 92.0, 11, 20);
                double maxTextWidth = Math.Max(1, size.Width - 24);

                var line1Text = new FormattedText(
                    provenanceLine1,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(BannerFontFamily, FontStyle.Normal, FontWeight.SemiBold),
                    fontSize1,
                    Brushes.White)
                {
                    MaxTextWidth = maxTextWidth
                };

                var line2Text = new FormattedText(
                    provenanceLine2,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(BannerFontFamily, FontStyle.Normal, FontWeight.Bold),
                    fontSize2,
                    ExportBannerLine2Brush)
                {
                    MaxTextWidth = maxTextWidth
                };

                double bannerHeight = line1Text.Height + line2Text.Height + 20;
                dc.FillRectangle(ExportBannerBackgroundBrush, new Rect(0, 0, size.Width, bannerHeight));
                dc.FillRectangle(ExportBannerBorderBrush, new Rect(0, bannerHeight - 2, size.Width, 2));
                dc.DrawText(line1Text, new Point(12, 7));
                dc.DrawText(line2Text, new Point(12, 11 + line1Text.Height));
            }

            target.Save(tempPath, new PngBitmapEncoderOptions());
        });
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var rect = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (_scene is not null && _frontBitmap is not null && Bounds.Width > 1 && Bounds.Height > 1)
        {
            var srcRect = new Rect(0, 0, _frontBitmap.PixelSize.Width, _frontBitmap.PixelSize.Height);
            context.DrawImage(_frontBitmap, srcRect, rect);
        }
        else
        {
            context.FillRectangle(ClearedBackgroundBrush, rect);
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_scene is not null && e.NewSize.Width >= 64 && e.NewSize.Height >= 64)
        {
            RequestRenderNow();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.R && _scene is not null)
        {
            ResetView();
            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_scene is null)
        {
            return;
        }

        Focus();
        var props = e.GetCurrentPoint(this).Properties;
        _lastPointerPos = e.GetPosition(this);

        if (e.ClickCount == 2 && props.IsLeftButtonPressed)
        {
            ResetView();
            e.Handled = true;
            return;
        }

        bool shiftHeld = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed || (props.IsLeftButtonPressed && shiftHeld))
        {
            _isPanning = true;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed)
        {
            _isOrbiting = true;
            e.Pointer.Capture(this);
            UpdatePickAt(_lastPointerPos);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_scene is null)
        {
            return;
        }

        Point pos = e.GetPosition(this);
        float dx = (float)(pos.X - _lastPointerPos.X);
        float dy = (float)(pos.Y - _lastPointerPos.Y);
        _lastPointerPos = pos;

        if (_isOrbiting)
        {
            _camera.Orbit(dx, dy);
            RequestRenderNow();
            e.Handled = true;
        }
        else if (_isPanning)
        {
            _camera.Pan(dx, dy, Math.Max(1, (int)Bounds.Width), Math.Max(1, (int)Bounds.Height));
            RequestRenderNow();
            e.Handled = true;
        }
        else
        {
            UpdatePickAt(pos);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isOrbiting || _isPanning)
        {
            _isOrbiting = false;
            _isPanning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_scene is null)
        {
            return;
        }

        _camera.Zoom((float)e.Delta.Y);
        RequestRenderNow();
        e.Handled = true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DisposeBitmaps();
    }

    private void UpdatePickAt(Point logicalPoint)
    {
        if (_scene is null || Bounds.Width <= 1 || Bounds.Height <= 1 || _frameBuffers.Width <= 0)
        {
            return;
        }

        int px = (int)Math.Round(logicalPoint.X / Bounds.Width * _frameBuffers.Width);
        int py = (int)Math.Round(logicalPoint.Y / Bounds.Height * _frameBuffers.Height);
        var hit = ModeCpuSoftwareRasterizer.Pick(_scene, _frameBuffers, px, py);
        if (hit != LastPickResult)
        {
            LastPickResult = hit;
            HoverPicked?.Invoke(hit);
        }
    }

    private void EnsureBitmaps(int width, int height)
    {
        if (_frontBitmap is not null && _backBitmap is not null && _bitmapWidth == width && _bitmapHeight == height)
        {
            return;
        }

        DisposeBitmaps();
        var size = new PixelSize(width, height);
        var dpi = new Vector(96, 96);

        _frontBitmap = new WriteableBitmap(size, dpi, PixelFormat.Bgra8888, AlphaFormat.Opaque);
        _backBitmap = new WriteableBitmap(size, dpi, PixelFormat.Bgra8888, AlphaFormat.Opaque);
        _bitmapWidth = width;
        _bitmapHeight = height;
        _bitmapAllocations += 2;
    }

    private static void CopyIntBufferToBitmap(int[] pixels, int width, int height, WriteableBitmap bitmap)
    {
        using var locked = bitmap.Lock();
        int srcRowBytes = width * sizeof(int);
        int dstRowBytes = locked.RowBytes;

        if (dstRowBytes == srcRowBytes)
        {
            Marshal.Copy(pixels, 0, locked.Address, width * height);
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * width, locked.Address + y * dstRowBytes, width);
            }
        }
    }

    private void SwapBitmaps()
    {
        (_frontBitmap, _backBitmap) = (_backBitmap, _frontBitmap);
    }

    private void DisposeBitmaps()
    {
        if (_frontBitmap is not null)
        {
            _frontBitmap.Dispose();
            _frontBitmap = null;
            _bitmapDisposals++;
        }

        if (_backBitmap is not null)
        {
            _backBitmap.Dispose();
            _backBitmap = null;
            _bitmapDisposals++;
        }

        _bitmapWidth = 0;
        _bitmapHeight = 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeBitmaps();
        _requestManager.Dispose();
    }
}
