using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Animusphere.ModePreview3D.Rendering;
using Animusphere.ModePreview3D.Scene;
using PreviewRenderOptions = Animusphere.ModePreview3D.Rendering.RenderOptions;

namespace Animusphere.ModePreview3D.Controls;

/// <summary>
/// Reusable, independent Avalonia 3D buckling mode viewport control built on Task V's verified
/// double-buffered WriteableBitmap + multi-threaded CPU software rasterizer and Task F's sampled meshes.
/// Supports mouse orbit/pan/zoom, view reset (button / double-click / R key), hover strip picking,
/// HiDPI scaling, stale-frame cancellation, and PNG export.
/// </summary>
public sealed class BucklingModeViewport3D : Control, IDisposable
{
    private readonly CpuSoftwareRasterizer _rasterizer = new();
    private readonly FrameBuffers _frameBuffers = new();
    private readonly RenderFrameRequestManager _requestManager = new();

    private WriteableBitmap? _frontBitmap;
    private WriteableBitmap? _backBitmap;
    private int _bitmapWidth;
    private int _bitmapHeight;

    private BucklingRenderScene? _scene;
    private readonly Camera3D _camera = new();
    private PreviewRenderOptions _options = new();

    private bool _isOrbiting;
    private bool _isPanning;
    private Point _lastPointerPos;

    private readonly double[] _recentFrameTimesMs = new double[64];
    private int _frameTimeCursor;
    private int _frameTimeCount;

    private int _bitmapAllocations;
    private int _bitmapDisposals;
    private bool _disposed;

    public Camera3D Camera => _camera;
    public BucklingRenderScene? CurrentScene => _scene;
    public RenderStats LastRenderStats { get; private set; }
    public double LastBitmapCopyMs { get; private set; }
    public double LastTotalPresentMs { get; private set; }
    public double CurrentDpiScale { get; private set; } = 1.0;
    public PickHitResult LastPickResult { get; private set; }
    public int BitmapAllocations => _bitmapAllocations;
    public int BitmapDisposals => _bitmapDisposals;
    public long DroppedFrames => _requestManager.DroppedFrameCount;

    public event Action<RenderStats, double, double, double>? FramePresented;
    public event Action<PickHitResult>? HoverPicked;
    public event Action? ViewResetRequested;

    public BucklingModeViewport3D()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    public void SetScene(BucklingRenderScene scene, bool fitCamera)
    {
        _scene = scene;
        if (fitCamera)
        {
            _camera.FitToScene(scene, CameraPreset.Isometric);
        }

        RequestRenderNow();
    }

    public void ClearScene()
    {
        _requestManager.CancelPendingRequests();
        _scene = null;
        LastRenderStats = default;
        LastBitmapCopyMs = 0;
        LastTotalPresentMs = 0;
        LastPickResult = default;
        DisposeBitmaps();
        HoverPicked?.Invoke(default);
        InvalidateVisual();
    }

    public void SetOptions(PreviewRenderOptions options)
    {
        _options = options;
        RequestRenderNow();
    }

    public void ResetView()
    {
        if (_scene is null) return;
        _camera.ResetView(_scene);
        ViewResetRequested?.Invoke();
        RequestRenderNow();
    }

    public void ApplyCameraPreset(CameraPreset preset)
    {
        if (_scene is null) return;
        _camera.FitToScene(_scene, preset);
        RequestRenderNow();
    }

    public void SetProjection(ProjectionKind projection)
    {
        _camera.Projection = projection;
        RequestRenderNow();
    }

    public double GetRollingP95Ms()
    {
        if (_frameTimeCount == 0) return 0;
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
        if (dpiScale <= 0) dpiScale = 1.0;
        CurrentDpiScale = dpiScale;

        int targetW = overridePixelWidth ?? Math.Max(64, (int)Math.Round(Bounds.Width * dpiScale));
        int targetH = overridePixelHeight ?? Math.Max(64, (int)Math.Round(Bounds.Height * dpiScale));
        if (targetW < 64 || targetH < 64)
        {
            return 0;
        }

        var (version, ct) = _requestManager.BeginNextRequest();
        var frameSw = Stopwatch.StartNew();

        RenderStats stats;
        try
        {
            stats = _rasterizer.Render(_scene, _camera, _options, _frameBuffers, targetW, targetH, ct);
        }
        catch (OperationCanceledException)
        {
            return 0;
        }

        if (!_requestManager.TryAcceptCompletedFrame(version))
        {
            return 0;
        }

        var copySw = Stopwatch.StartNew();
        EnsureBitmaps(_frameBuffers.Width, _frameBuffers.Height);
        CopyFrameBufferToBackBitmap();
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

    public void ExportViewportPng(string outputPath, int exportWidth = 1920, int exportHeight = 1080)
    {
        if (_scene is null) return;

        var exportBuffers = new FrameBuffers();
        var exportOptions = _options with { EnableInteractiveHalfRes = false };
        _rasterizer.Render(_scene, _camera, exportOptions, exportBuffers, exportWidth, exportHeight);
        // The exported viewport must carry its source even when separated from the window.
        var size = new PixelSize(exportBuffers.Width, exportBuffers.Height);
        var dpi = new Vector(96, 96);
        var bannerFont = new FontFamily("Microsoft YaHei UI, PingFang SC, Noto Sans CJK SC, Inter, Segoe UI, sans-serif");
        PngExportPathAllocator.CommitPngToReservedPath(outputPath, tempPath =>
        {
            using var target = new RenderTargetBitmap(size, dpi);
            unsafe
            {
                fixed (uint* pixels = exportBuffers.ColorBuffer)
                {
                    using var frame = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Opaque,
                        (IntPtr)pixels, size, dpi, checked(size.Width * 4));
                    using var dc = target.CreateDrawingContext();
                    dc.DrawImage(frame, new Rect(0, 0, size.Width, size.Height));
                    var label = new FormattedText(
                        _scene.Provenance.BannerText + " · 未分类 · 禁止规范验算",
                        System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(bannerFont, FontStyle.Normal, FontWeight.SemiBold), Math.Clamp(size.Width / 75.0, 10, 24), Brushes.White)
                        { MaxTextWidth = Math.Max(1, size.Width - 16) };
                    dc.FillRectangle(Brushes.Black, new Rect(0, 0, size.Width, label.Height + 12));
                    dc.DrawText(label, new Point(8, 6));
                }
            }

            target.Save(tempPath, new PngBitmapEncoderOptions());
        });
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var rect = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (_frontBitmap is not null && Bounds.Width > 1 && Bounds.Height > 1)
        {
            var srcRect = new Rect(0, 0, _frontBitmap.PixelSize.Width, _frontBitmap.PixelSize.Height);
            context.DrawImage(_frontBitmap, srcRect, rect);
        }
        else
        {
            context.FillRectangle(Brushes.Black, rect);
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.NewSize.Width >= 64 && e.NewSize.Height >= 64)
        {
            RequestRenderNow();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.R)
        {
            ResetView();
            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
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
        var hit = CpuSoftwareRasterizer.Pick(_scene, _frameBuffers, px, py);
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

    private unsafe void CopyFrameBufferToBackBitmap()
    {
        if (_backBitmap is null) return;

        using var locked = _backBitmap.Lock();
        int width = _frameBuffers.Width;
        int height = _frameBuffers.Height;
        int srcRowBytes = width * sizeof(uint);
        int dstRowBytes = locked.RowBytes;

        fixed (uint* srcBase = _frameBuffers.ColorBuffer)
        {
            byte* srcPtr = (byte*)srcBase;
            byte* dstPtr = (byte*)locked.Address;

            if (dstRowBytes == srcRowBytes)
            {
                long totalBytes = (long)srcRowBytes * height;
                Buffer.MemoryCopy(srcPtr, dstPtr, totalBytes, totalBytes);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    Buffer.MemoryCopy(srcPtr + (long)y * srcRowBytes, dstPtr + (long)y * dstRowBytes, dstRowBytes, srcRowBytes);
                }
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
        if (_disposed) return;
        _disposed = true;
        DisposeBitmaps();
        _requestManager.Dispose();
    }
}
