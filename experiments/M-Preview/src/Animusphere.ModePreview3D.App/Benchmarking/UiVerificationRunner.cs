using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.Controls;
using Animusphere.ModePreview3D.DataSources;
using Animusphere.ModePreview3D.Rendering;
using Animusphere.ModePreview3D.Scene;
using PreviewRenderOptions = Animusphere.ModePreview3D.Rendering.RenderOptions;

namespace Animusphere.ModePreview3D.App.Benchmarking;

public sealed record UiVerifyConfig(
    string BenchmarkOutputDir,
    string ScreenshotOutputDir);

public sealed record ScreenshotManifestEntry(
    string FileName,
    string CaptureKind,
    int Width,
    int Height,
    long SizeBytes,
    string Sha256,
    string Description);

public sealed record UiVerificationReport(
    string GeneratedAtUtc,
    string RuntimeIdentifier,
    string OsDescription,
    double WindowRenderScaling,
    double WindowLogicalWidth,
    double WindowLogicalHeight,
    int ViewportPhysicalWidth,
    int ViewportPhysicalHeight,
    double Live10kRasterAvgMs,
    double Live10kBitmapCopyAvgMs,
    double Live10kTotalP95Ms,
    double Live100kRasterAvgMs,
    double Live100kBitmapCopyAvgMs,
    double Live100kTotalP95Ms,
    int SwitchIterations,
    double SwitchP95Ms,
    double WorkingSetBeforeMb,
    double WorkingSetPeakMb,
    double WorkingSetAfterGcMb,
    double ManagedHeapBeforeMb,
    double ManagedHeapAfterGcMb,
    int HandleCountBefore,
    int HandleCountAfter,
    int BitmapAllocationsDuringRun,
    int BitmapDisposalsDuringRun,
    int ActiveBitmapsAtEnd,
    bool DepthOcclusionPickVerified,
    string DepthOcclusionPickDetail,
    bool ViewResetVerified,
    IReadOnlyList<ScreenshotManifestEntry> Screenshots);

public static class UiVerificationRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static async Task RunLiveUiVerificationAsync(MainWindow window, UiVerifyConfig config)
    {
        Directory.CreateDirectory(config.BenchmarkOutputDir);
        Directory.CreateDirectory(config.ScreenshotOutputDir);

        await WaitUiFramesAsync(6);
        for (int w = 0; w < 4; w++)
        {
            window.Viewport.RequestRenderNow();
        }

        window.Viewport.ResetTelemetry();

        var vm = window.ViewModel;
        var vp = window.Viewport;
        var screenshots = new List<ScreenshotManifestEntry>();

        // 1a. Frozen MATLAB Official C-Section Local Buckling (full Avalonia window)
        vm.SetProgrammaticScene("frozen-official-c-local", modeIndex: 1, boundary: null, densityPresetIndex: 1, reverseLongitudinal: false, fitCamera: true);
        vm.SelectedDisplayModeOption = vm.DisplayModeOptions.First(x => x.Value == SurfaceDisplayMode.SolidWithStripMesh);
        vm.SelectedColorMapOption = vm.ColorMapOptions.First(x => x.Value == ColorMapKind.Turbo);
        vm.SelectedComponentOption = vm.ComponentOptions.First(x => x.Value == DisplacementComponent.Magnitude);
        vm.DeformationScale = 1.45;
        vm.ModeDirectionSign = 1;
        vm.ShowSectionNodes = true;
        vm.ShowUndeformedOverlay = true;
        vm.ShowWorldAxes = true;
        vm.ShowOrientationTriad = true;
        vm.ShowSlicePlane = false;
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "01-ui-frozen-official-c-local.png",
            "Avalonia 12 完整界面：冻结 MATLAB 官方 C 截面 (official_batchcufsm5, len_020 局部屈曲) + Task F 重构 + 节点/条带网格 + 未变形叠加 + 坐标轴 + Turbo 位移幅值云图",
            screenshots);

        // 1b. Frozen MATLAB Official C-Section Distortional Buckling (Viridis)
        vm.SetProgrammaticScene("frozen-official-c-distortional", modeIndex: 1, boundary: null, densityPresetIndex: 1, reverseLongitudinal: false, fitCamera: true);
        vm.SelectedColorMapOption = vm.ColorMapOptions.First(x => x.Value == ColorMapKind.Viridis);
        vm.DeformationScale = 1.50;
        vm.ModeDirectionSign = 1;
        vm.ShowSectionNodes = true;
        vm.ShowUndeformedOverlay = true;
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "02-ui-frozen-official-c-distortional.png",
            "Avalonia 12 完整界面：冻结 MATLAB 官方 C 截面 (official_batchcufsm5, len_048 畸变屈曲) + Task F 重构 + 节点/条带网格 + Viridis 位移幅值云图",
            screenshots);

        // 1c. Synthetic Closed ST170x170 R40 Tube Local Buckling (C-C multi-term [1,3,5])
        vm.SetProgrammaticScene("synthetic-closed-st170-local", modeIndex: 1, boundary: EndConditionKind.ClampedClamped, densityPresetIndex: 1, reverseLongitudinal: false, fitCamera: true);
        vm.SelectedColorMapOption = vm.ColorMapOptions.First(x => x.Value == ColorMapKind.Turbo);
        vm.DeformationScale = 1.45;
        vm.ShowSectionNodes = true;
        vm.ShowUndeformedOverlay = true;
        vm.ShowSlicePlane = false;
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "03-ui-synthetic-st170-closed-local.png",
            "Avalonia 12 完整界面：合成预览闭口大圆角方管 ST170x170 R40 (Task D + Task F, C-C 多项 [1,3,5]) + 节点/条带网格 + 未变形叠加 + 合成数据警示条",
            screenshots);

        // 1d. Synthetic Closed ST170x170 R40 Longitudinal Slice Close-End View (proves Z-buffer depth occlusion)
        vm.ShowSlicePlane = true;
        vm.SliceRatioY = 0.52;
        vm.ShowSectionNodes = true;
        vm.ShowUndeformedOverlay = true;
        vm.DeformationScale = 1.55;
        vp.ApplyCameraPreset(CameraPreset.CloseEndView);
        vp.Camera.Orbit(-26f, 12f);
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "04-ui-synthetic-st170-slice-occlusion.png",
            "Avalonia 12 完整界面：ST170x170 R40 闭口方管纵向切片 (y/L=0.52) 端部特写，验证闭口内外壁 Z-buffer 深度遮挡、节点与切割轮廓",
            screenshots);

        // 2. Verify View Reset programmatically
        float preResetYaw = vp.Camera.YawRadians;
        vp.Camera.Orbit(140f, -60f);
        vp.Camera.Zoom(3f);
        vp.ResetView();
        bool viewResetVerified = MathF.Abs(vp.Camera.YawRadians - (-0.82f)) < 1e-4f
            && MathF.Abs(vp.Camera.PitchRadians - 0.36f) < 1e-4f
            && vp.Camera.Projection == ProjectionKind.Perspective
            && MathF.Abs(preResetYaw - vp.Camera.YawRadians) > 0.05f;

        // 3. Verify live ST170 side-view depth occlusion ID pick
        vm.ShowSlicePlane = false;
        vm.ShowUndeformedOverlay = false;
        vp.ApplyCameraPreset(CameraPreset.SideElevation);
        vp.RequestRenderNow();
        var pickBuf = RenderToTempBuffers(vm.CurrentScene, vp.Camera, vm.BuildRenderOptions(), 1280, 720);
        var centerPick = CpuSoftwareRasterizer.Pick(vm.CurrentScene, pickBuf, 640, 360);
        bool occlusionVerified = false;
        string occlusionDetail = "No hit";
        if (centerPick.Hit)
        {
            var tri = vm.CurrentScene.Triangles[centerPick.TriangleIndex];
            float avgX = (vm.CurrentScene.ReferencePositions[tri.V0].X
                          + vm.CurrentScene.ReferencePositions[tri.V1].X
                          + vm.CurrentScene.ReferencePositions[tri.V2].X) / 3f;
            occlusionVerified = avgX > 40f;
            occlusionDetail = string.Create(CultureInfo.InvariantCulture,
                $"Hit Strip #{centerPick.StripId} ({centerPick.RegionId}/{centerPick.RegionKind}), avgX={avgX:F2} mm (>40mm front wall), Z={centerPick.Depth:F5}");
        }

        // 4. Export 1080p diagnostic viewport PNGs proving +1/-1 sign toggle, deformation scale, 4-phase animation, and 100k stress
        ExportPositiveVsNegativeDirectionPng(vm.Catalog, config.ScreenshotOutputDir, "05-viewport-positive-vs-negative-direction.png", screenshots);
        ExportScaleComparisonPng(vm.Catalog, config.ScreenshotOutputDir, "06-viewport-scale-and-overlay-comparison.png", screenshots);
        ExportAnimationFourPhasePng(vm.Catalog, config.ScreenshotOutputDir, "07-viewport-animation-4phase.png", screenshots);
        ExportSt170Stress100kPng(vm.Catalog, config.ScreenshotOutputDir, "08-viewport-st170-100k-stress.png", screenshots);

        // 5. Measure real Avalonia WriteableBitmap end-to-end frame timing at ~10k and ~100k triangles
        var scene10k = vm.Catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 10_000, EndConditionKind.ClampedClamped);
        vm.ApplyCustomScene(scene10k, fitCamera: true);
        vm.SelectedDisplayModeOption = vm.DisplayModeOptions.First(x => x.Value == SurfaceDisplayMode.SolidWithStripMesh);
        vm.ShowSectionNodes = true;
        vm.ShowUndeformedOverlay = true;
        vm.ShowSlicePlane = false;
        var (r10k, c10k, p9510k) = MeasureLiveViewportFrames(vp, frames: 30);

        var scene100k = vm.Catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 100_000, EndConditionKind.ClampedClamped);
        vm.ApplyCustomScene(scene100k, fitCamera: false);
        var (r100k, c100k, p95100k) = MeasureLiveViewportFrames(vp, frames: 20);

        int vpPhysW = vp.LastRenderStats.RenderWidth;
        int vpPhysH = vp.LastRenderStats.RenderHeight;

        // 6. Execute 100 consecutive switches across frozen + synthetic open/closed cases & check memory/bitmap stability
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        using var proc = Process.GetCurrentProcess();
        proc.Refresh();
        double wsBeforeMb = proc.WorkingSet64 / (1024.0 * 1024.0);
        double heapBeforeMb = GC.GetTotalMemory(true) / (1024.0 * 1024.0);
        int handlesBefore = proc.HandleCount;

        double wsPeakMb = wsBeforeMb;
        const int switchCount = 100;
        var switchTimes = new double[switchCount];
        string[] caseKeys = vm.CaseOptions.Select(c => c.CaseKey).ToArray();
        EndConditionKind[] bcs = [EndConditionKind.SimplySupported, EndConditionKind.ClampedClamped, EndConditionKind.SimplySupportedClamped];

        var sw = new Stopwatch();
        for (int i = 0; i < switchCount; i++)
        {
            sw.Restart();
            vm.SetProgrammaticScene(
                caseKey: caseKeys[i % caseKeys.Length],
                modeIndex: (i % 3) + 1,
                boundary: bcs[i % bcs.Length],
                densityPresetIndex: i % 2,
                reverseLongitudinal: (i % 6) == 5,
                fitCamera: (i % 5) == 0);
            vm.DeformationScale = 0.6 + (i % 5) * 0.4;
            vm.ModeDirectionSign = (i % 2) == 0 ? 1 : -1;
            vp.Camera.Orbit(6f, 1.5f);
            vp.RequestRenderNow();
            sw.Stop();
            switchTimes[i] = sw.Elapsed.TotalMilliseconds;

            if ((i % 10) == 0)
            {
                proc.Refresh();
                wsPeakMb = Math.Max(wsPeakMb, proc.WorkingSet64 / (1024.0 * 1024.0));
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            }
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        proc.Refresh();

        double wsAfterMb = proc.WorkingSet64 / (1024.0 * 1024.0);
        double heapAfterMb = GC.GetTotalMemory(true) / (1024.0 * 1024.0);
        int handlesAfter = proc.HandleCount;

        Array.Sort(switchTimes);
        double switchP95 = switchTimes[Math.Clamp((int)Math.Ceiling(switchTimes.Length * 0.95) - 1, 0, switchTimes.Length - 1)];

        WriteScreenshotManifest(Path.Combine(config.ScreenshotOutputDir, "manifest.tsv"), screenshots);

        string rid = RuntimeInformation.RuntimeIdentifier;
        var uiReport = new UiVerificationReport(
            GeneratedAtUtc: DateTime.UtcNow.ToString("O"),
            RuntimeIdentifier: rid,
            OsDescription: RuntimeInformation.OSDescription,
            WindowRenderScaling: window.RenderScaling,
            WindowLogicalWidth: window.Bounds.Width,
            WindowLogicalHeight: window.Bounds.Height,
            ViewportPhysicalWidth: vpPhysW,
            ViewportPhysicalHeight: vpPhysH,
            Live10kRasterAvgMs: Math.Round(r10k, 3),
            Live10kBitmapCopyAvgMs: Math.Round(c10k, 3),
            Live10kTotalP95Ms: Math.Round(p9510k, 3),
            Live100kRasterAvgMs: Math.Round(r100k, 3),
            Live100kBitmapCopyAvgMs: Math.Round(c100k, 3),
            Live100kTotalP95Ms: Math.Round(p95100k, 3),
            SwitchIterations: switchCount,
            SwitchP95Ms: Math.Round(switchP95, 3),
            WorkingSetBeforeMb: Math.Round(wsBeforeMb, 2),
            WorkingSetPeakMb: Math.Round(wsPeakMb, 2),
            WorkingSetAfterGcMb: Math.Round(wsAfterMb, 2),
            ManagedHeapBeforeMb: Math.Round(heapBeforeMb, 2),
            ManagedHeapAfterGcMb: Math.Round(heapAfterMb, 2),
            HandleCountBefore: handlesBefore,
            HandleCountAfter: handlesAfter,
            BitmapAllocationsDuringRun: vp.BitmapAllocations,
            BitmapDisposalsDuringRun: vp.BitmapDisposals,
            ActiveBitmapsAtEnd: vp.BitmapAllocations - vp.BitmapDisposals,
            DepthOcclusionPickVerified: occlusionVerified,
            DepthOcclusionPickDetail: occlusionDetail,
            ViewResetVerified: viewResetVerified,
            Screenshots: screenshots);

        string reportPath = Path.Combine(config.BenchmarkOutputDir, $"{rid}-ui-verification.json");
        File.WriteAllText(reportPath, JsonSerializer.Serialize(uiReport, JsonOptions), Encoding.UTF8);
        Console.WriteLine($"[M-Preview UI Verify] Saved UI report: {reportPath}");
        Console.WriteLine($"[M-Preview UI Verify] Live 10k P95={p9510k:F2} ms (copy={c10k:F2} ms), Live 100k P95={p95100k:F2} ms, 100-switch P95={switchP95:F2} ms, ActiveBitmaps={uiReport.ActiveBitmapsAtEnd}, OcclusionPick={occlusionVerified}, ViewReset={viewResetVerified}");
    }

    private static (double RasterAvg, double CopyAvg, double TotalP95) MeasureLiveViewportFrames(BucklingModeViewport3D vp, int frames)
    {
        for (int w = 0; w < 4; w++)
        {
            vp.Camera.Orbit(4f, 0.5f);
            vp.RequestRenderNow();
        }

        var totals = new double[frames];
        double rasterSum = 0;
        double copySum = 0;
        for (int i = 0; i < frames; i++)
        {
            vp.Camera.Orbit(7f, MathF.Sin(i * 0.25f) * 1.5f);
            totals[i] = vp.RequestRenderNow();
            rasterSum += vp.LastRenderStats.TotalMs;
            copySum += vp.LastBitmapCopyMs;
        }

        Array.Sort(totals);
        int p95Idx = Math.Clamp((int)Math.Ceiling(totals.Length * 0.95) - 1, 0, totals.Length - 1);
        return (rasterSum / frames, copySum / frames, totals[p95Idx]);
    }

    private static void ExportPositiveVsNegativeDirectionPng(
        PreviewDataSourceCatalog catalog,
        string dir,
        string fileName,
        List<ScreenshotManifestEntry> manifest)
    {
        var pkg = catalog.FrozenLoader.IsAvailable
            ? catalog.FrozenLoader.LoadPreset("frozen-official-c-distortional", 1, 20, 4)
            : catalog.SyntheticFactory.CreateCase("synthetic-open-lipped-c", 2, EndConditionKind.SimplySupported, 20, 4, false);
        var scene = SampledModeRenderAdapter.SampleAndBuild(pkg);
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);

        var rast = new CpuSoftwareRasterizer();
        var leftBuf = new FrameBuffers();
        var rightBuf = new FrameBuffers();
        var baseOpts = new PreviewRenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
            ColorMap = ColorMapKind.Coolwarm,
            Component = DisplacementComponent.Ux,
            DeformationScale = 1.65f,
            ShowSectionNodes = true,
            ShowUndeformedOverlay = true,
            ShowWorldAxes = true
        };

        rast.Render(scene, cam, baseOpts with { ModeDirectionSign = 1 }, leftBuf, 960, 1080);
        rast.Render(scene, cam, baseOpts with { ModeDirectionSign = -1 }, rightBuf, 960, 1080);

        var combined = StitchHorizontal(leftBuf, rightBuf);
        string path = Path.Combine(dir, fileName);
        PngWriter.SaveBgra(path, combined, 1920, 1080);
        RecordFile(path, "1080p Viewport Export", 1920, 1080,
            "正负模态方向切换对比 (左 +1 正向模态 vs 右 -1 反向模态, Coolwarm Ux 色带 + 原始形状叠加 + 节点)", manifest);
    }

    private static void ExportScaleComparisonPng(
        PreviewDataSourceCatalog catalog,
        string dir,
        string fileName,
        List<ScreenshotManifestEntry> manifest)
    {
        var pkg = catalog.SyntheticFactory.CreateCase("synthetic-open-lipped-c", 1, EndConditionKind.SimplySupported, 20, 3, false);
        var scene = SampledModeRenderAdapter.SampleAndBuild(pkg);
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);

        var rast = new CpuSoftwareRasterizer();
        var leftBuf = new FrameBuffers();
        var rightBuf = new FrameBuffers();
        var baseOpts = new PreviewRenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
            ColorMap = ColorMapKind.Turbo,
            ShowSectionNodes = true,
            ShowUndeformedOverlay = true,
            ShowWorldAxes = true
        };

        rast.Render(scene, cam, baseOpts with { DeformationScale = 0.45f }, leftBuf, 960, 1080);
        rast.Render(scene, cam, baseOpts with { DeformationScale = 2.25f }, rightBuf, 960, 1080);

        var combined = StitchHorizontal(leftBuf, rightBuf);
        string path = Path.Combine(dir, fileName);
        PngWriter.SaveBgra(path, combined, 1920, 1080);
        RecordFile(path, "1080p Viewport Export", 1920, 1080,
            "变形放大倍数与原始叠加对比 (左 0.45x vs 右 2.25x, 开口 C 型钢 + 节点 + 未变形参考线框)", manifest);
    }

    private static void ExportAnimationFourPhasePng(
        PreviewDataSourceCatalog catalog,
        string dir,
        string fileName,
        List<ScreenshotManifestEntry> manifest)
    {
        var pkg = catalog.SyntheticFactory.CreateCase("synthetic-closed-st170-local", 1, EndConditionKind.ClampedClamped, 16, 2, false);
        var scene = SampledModeRenderAdapter.SampleAndBuild(pkg);
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);

        var rast = new CpuSoftwareRasterizer();
        float[] phases = [0.0f, 1.0f, -0.5f, -1.0f];
        var bufs = new FrameBuffers[4];
        for (int i = 0; i < 4; i++)
        {
            bufs[i] = new FrameBuffers();
            rast.Render(scene, cam, new PreviewRenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                ColorMap = ColorMapKind.Turbo,
                DeformationScale = 1.65f,
                AnimationFactor = phases[i],
                ShowSectionNodes = true,
                ShowUndeformedOverlay = true,
                ShowWorldAxes = false
            }, bufs[i], 960, 540);
        }

        var combined = StitchGrid2x2(bufs[0], bufs[1], bufs[2], bufs[3]);
        string path = Path.Combine(dir, fileName);
        PngWriter.SaveBgra(path, combined, 1920, 1080);
        RecordFile(path, "1080p Viewport Export", 1920, 1080,
            "ST170 闭口方管模态变形动画四相位合成 (sin=0.0 / +1.0 / -0.5 / -1.0, 叠加原始未变形线框)", manifest);
    }

    private static void ExportSt170Stress100kPng(
        PreviewDataSourceCatalog catalog,
        string dir,
        string fileName,
        List<ScreenshotManifestEntry> manifest)
    {
        var scene = catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 100_000, EndConditionKind.ClampedClamped);
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);

        var rast = new CpuSoftwareRasterizer();
        var buf = new FrameBuffers();
        rast.Render(scene, cam, new PreviewRenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
            ColorMap = ColorMapKind.Turbo,
            DeformationScale = 1.50f,
            ShowSectionNodes = true,
            ShowUndeformedOverlay = true,
            ShowWorldAxes = true
        }, buf, 1920, 1080);

        string path = Path.Combine(dir, fileName);
        PngWriter.SaveBgra(path, buf.ColorBuffer, 1920, 1080);
        RecordFile(path, "1080p Viewport Export", 1920, 1080,
            $"闭口 ST170 压力场景 1080p 导出 ({scene.TriangleCount:N0} 三角形, Task D + Task F 采样, 节点/条带网格/原始叠加/坐标轴)", manifest);
    }

    private static FrameBuffers RenderToTempBuffers(BucklingRenderScene scene, Camera3D camera, PreviewRenderOptions options, int w, int h)
    {
        var buf = new FrameBuffers();
        var r = new CpuSoftwareRasterizer();
        r.Render(scene, camera, options, buf, w, h);
        return buf;
    }

    private static uint[] StitchHorizontal(FrameBuffers left, FrameBuffers right)
    {
        int w = left.Width + right.Width;
        int h = left.Height;
        var output = new uint[w * h];
        uint divider = FrameBuffers.PackBgra(60, 78, 106);

        for (int y = 0; y < h; y++)
        {
            Array.Copy(left.ColorBuffer, y * left.Width, output, y * w, left.Width);
            Array.Copy(right.ColorBuffer, y * right.Width, output, y * w + left.Width, right.Width);
            output[y * w + left.Width] = divider;
            if (left.Width > 1) output[y * w + left.Width - 1] = divider;
        }

        return output;
    }

    private static uint[] StitchGrid2x2(FrameBuffers tl, FrameBuffers tr, FrameBuffers bl, FrameBuffers br)
    {
        int halfW = tl.Width;
        int halfH = tl.Height;
        int w = halfW * 2;
        int h = halfH * 2;
        var output = new uint[w * h];
        uint divider = FrameBuffers.PackBgra(60, 78, 106);

        for (int y = 0; y < halfH; y++)
        {
            Array.Copy(tl.ColorBuffer, y * halfW, output, y * w, halfW);
            Array.Copy(tr.ColorBuffer, y * halfW, output, y * w + halfW, halfW);
            Array.Copy(bl.ColorBuffer, y * halfW, output, (y + halfH) * w, halfW);
            Array.Copy(br.ColorBuffer, y * halfW, output, (y + halfH) * w + halfW, halfW);
        }

        for (int y = 0; y < h; y++) output[y * w + halfW] = divider;
        for (int x = 0; x < w; x++) output[halfH * w + x] = divider;
        return output;
    }

    private static void CaptureWindowAndRecord(
        MainWindow window,
        string dir,
        string fileName,
        string description,
        List<ScreenshotManifestEntry> manifest)
    {
        string path = Path.Combine(dir, fileName);
        window.CaptureWindowPng(path);

        double scaling = window.RenderScaling > 0 ? window.RenderScaling : 1.0;
        int w = Math.Max(1, (int)Math.Round(window.Bounds.Width * scaling));
        int h = Math.Max(1, (int)Math.Round(window.Bounds.Height * scaling));
        RecordFile(path, "Full Avalonia Window", w, h, description, manifest);
    }

    private static void RecordFile(
        string path,
        string captureKind,
        int width,
        int height,
        string description,
        List<ScreenshotManifestEntry> manifest)
    {
        byte[] bytes = File.ReadAllBytes(path);
        string sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        manifest.Add(new ScreenshotManifestEntry(
            FileName: Path.GetFileName(path),
            CaptureKind: captureKind,
            Width: width,
            Height: height,
            SizeBytes: bytes.Length,
            Sha256: sha256,
            Description: description));
    }

    private static void WriteScreenshotManifest(string path, IReadOnlyList<ScreenshotManifestEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("file\tcapture_kind\twidth\theight\tbytes\tsha256\tdescription");
        foreach (var e in entries)
        {
            sb.AppendLine($"{e.FileName}\t{e.CaptureKind}\t{e.Width}\t{e.Height}\t{e.SizeBytes}\t{e.Sha256}\t{e.Description}");
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }

    private static async Task WaitUiFramesAsync(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Task.Delay(35);
        }
    }
}
