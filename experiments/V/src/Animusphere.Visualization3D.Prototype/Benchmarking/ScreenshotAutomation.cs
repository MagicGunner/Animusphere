using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using Animusphere.Visualization3D.Prototype.Models;
using Animusphere.Visualization3D.Prototype.Rendering;

namespace Animusphere.Visualization3D.Prototype.Benchmarking;

public sealed record UiVerifyConfig(
    string BenchmarkOutputDir,
    string ScreenshotOutputDir);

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
    IReadOnlyList<ScreenshotManifestEntry> Screenshots);

public sealed record ScreenshotManifestEntry(
    string FileName,
    string CaptureKind,
    int Width,
    int Height,
    long SizeBytes,
    string Sha256,
    string Description);

public static class ScreenshotAutomation
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static async Task RunLiveUiVerificationAsync(MainWindow window, UiVerifyConfig config)
    {
        Directory.CreateDirectory(config.BenchmarkOutputDir);
        Directory.CreateDirectory(config.ScreenshotOutputDir);

        // Allow Avalonia layout & initial paint to settle, then warm up & reset rolling telemetry
        await WaitUiFramesAsync(6);
        for (int w = 0; w < 4; w++)
        {
            window.Viewport.RequestRenderNow();
        }
        window.Viewport.ResetTelemetry();

        var vm = window.ViewModel;
        var vp = window.Viewport;
        var screenshots = new List<ScreenshotManifestEntry>();

        // 1. Capture 4 Full Avalonia Window UI Screenshots (all clearly tagged synthetic data)
        // 1a. C-section Local Buckling 10k + Undeformed Overlay + Turbo Colormap
        vm.SetProgrammaticScene(SectionKind.CSection, SyntheticModeKind.LocalBuckling, BoundaryConditionKind.SimplySupported, MeshDensityTier.Target10k, fitCamera: true);
        vm.SelectedColorMapOption = vm.ColorMapOptions.First(x => x.Value == ColorMapKind.Turbo);
        vm.SelectedDisplayModeOption = vm.DisplayModeOptions.First(x => x.Value == SurfaceDisplayMode.SolidWithMesh);
        vm.DeformationScale = 1.45;
        vm.ShowUndeformedOverlay = true;
        vm.ShowSlicePlane = false;
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "01-ui-csection-local-10k.png",
            "Avalonia 桌面完整界面：C 型钢 C200x75x20 模拟局部屈曲 (10k 三角形, Turbo 位移云图, 网格线 + 原始未变形叠加)", screenshots);

        // 1b. Hat / 几字型钢 Distortional Buckling 10k + Viridis Colormap + S-C boundary
        vm.SetProgrammaticScene(SectionKind.HatSection, SyntheticModeKind.DistortionalBuckling, BoundaryConditionKind.SimplyClamped, MeshDensityTier.Target10k, fitCamera: true);
        vm.SelectedColorMapOption = vm.ColorMapOptions.First(x => x.Value == ColorMapKind.Viridis);
        vm.DeformationScale = 1.55;
        vm.ShowUndeformedOverlay = true;
        vm.ShowSlicePlane = false;
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "02-ui-hat-distortional-10k.png",
            "Avalonia 桌面完整界面：几字型钢 Hat140x80x30 模拟畸变屈曲 (10k 三角形, S-C 边界, Viridis 色带 + 原始形状叠加)", screenshots);

        // 1c. ST170x170 R40 Closed Square Tube Local Buckling 10k
        vm.SetProgrammaticScene(SectionKind.St170Tube, SyntheticModeKind.LocalBuckling, BoundaryConditionKind.SimplySupported, MeshDensityTier.Target10k, fitCamera: true);
        vm.SelectedColorMapOption = vm.ColorMapOptions.First(x => x.Value == ColorMapKind.Turbo);
        vm.DeformationScale = 1.50;
        vm.ShowUndeformedOverlay = false;
        vm.ShowSlicePlane = false;
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "03-ui-st170-local-10k.png",
            "Avalonia 桌面完整界面：ST170x170 R40 大圆角方管模拟局部屈曲 (10k 三角形, 闭口截面深度遮挡与大圆角着色)", screenshots);

        // 1d. ST170x170 R40 Cross-Section Slice & Close-End View (proves interior & back-face Z-buffer occlusion)
        vm.ShowSlicePlane = true;
        vm.SliceRatioY = 0.52;
        vm.ShowUndeformedOverlay = true;
        vm.DeformationScale = 1.65;
        vp.ApplyCameraPreset(CameraPreset.CloseEndView);
        vp.Camera.Orbit(-28f, 12f);
        vp.RequestRenderNow();
        await WaitUiFramesAsync(4);
        CaptureWindowAndRecord(window, config.ScreenshotOutputDir, "04-ui-st170-slice-occlusion.png",
            "Avalonia 桌面完整界面：ST170x170 R40 纵向截面切片 (y/L=0.52) 端部特写，验证闭口管内外壁 Z-buffer 深度遮挡与切割轮廓", screenshots);

        // 2. Verify live depth occlusion pick on ST170 side view
        vm.ShowSlicePlane = false;
        vm.ShowUndeformedOverlay = false;
        vp.ApplyCameraPreset(CameraPreset.SideElevation);
        vp.RequestRenderNow();
        var centerPick = CpuSoftwareRasterizer.Pick(
            vm.CurrentMesh,
            RenderToTempBuffers(vm.CurrentMesh, vp.Camera, vm.BuildRenderOptions(), 1280, 720),
            640, 360);
        bool occlusionVerified = false;
        string occlusionDetail = "No hit";
        if (centerPick.Hit)
        {
            var tri = vm.CurrentMesh.Triangles[centerPick.TriangleIndex];
            float avgX = (vm.CurrentMesh.BasePositions[tri.V0].X
                          + vm.CurrentMesh.BasePositions[tri.V1].X
                          + vm.CurrentMesh.BasePositions[tri.V2].X) / 3f;
            occlusionVerified = avgX > 40f;
            occlusionDetail = $"Hit Strip #{centerPick.StripId} ({centerPick.RegionLabel}), avgX={avgX:F2} mm (>40mm front wall), Z={centerPick.Depth:F5}";
        }

        // 3. Export high-resolution 1920x1080 raw viewport PNGs (scale comparison, 4-phase animation, 100k stress)
        ExportScaleComparisonPng(config.ScreenshotOutputDir, "05-viewport-csection-scale-comparison.png", screenshots);
        ExportAnimationFourPhasePng(config.ScreenshotOutputDir, "06-viewport-animation-4phase.png", screenshots);
        ExportSt170Stress100kPng(config.ScreenshotOutputDir, "07-viewport-st170-100k-stress.png", screenshots);

        // 4. Measure live Avalonia WriteableBitmap frame timing at 10k and 100k on the actual window
        vm.SetProgrammaticScene(SectionKind.St170Tube, SyntheticModeKind.LocalBuckling, BoundaryConditionKind.SimplySupported, MeshDensityTier.Target10k, fitCamera: true);
        vm.ShowUndeformedOverlay = true;
        vm.ShowSlicePlane = false;
        vm.SelectedDisplayModeOption = vm.DisplayModeOptions.First(x => x.Value == SurfaceDisplayMode.SolidWithMesh);

        var (r10k, c10k, p9510k) = MeasureLiveViewportFrames(vp, frames: 30);

        vm.SetProgrammaticScene(SectionKind.St170Tube, SyntheticModeKind.LocalBuckling, BoundaryConditionKind.SimplySupported, MeshDensityTier.Stress100k, fitCamera: false);
        var (r100k, c100k, p95100k) = MeasureLiveViewportFrames(vp, frames: 20);

        int vpPhysW = vp.LastRenderStats.RenderWidth;
        int vpPhysH = vp.LastRenderStats.RenderHeight;

        // 5. Execute 100 consecutive scene/mode/density switches & measure resource delta (per docs/04-visualization.md)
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
        var sections = new[] { SectionKind.CSection, SectionKind.HatSection, SectionKind.St170Tube };
        var modes = new[] { SyntheticModeKind.LocalBuckling, SyntheticModeKind.DistortionalBuckling, SyntheticModeKind.GlobalFlexural, SyntheticModeKind.GlobalFlexuralTorsional };
        var bcs = new[] { BoundaryConditionKind.SimplySupported, BoundaryConditionKind.ClampedClamped, BoundaryConditionKind.SimplyClamped };
        var densities = new[] { MeshDensityTier.Coarse2k, MeshDensityTier.Target10k, MeshDensityTier.Medium30k, MeshDensityTier.Target10k };

        var sw = new Stopwatch();
        for (int i = 0; i < switchCount; i++)
        {
            sw.Restart();
            vm.SetProgrammaticScene(
                sections[i % sections.Length],
                modes[i % modes.Length],
                bcs[i % bcs.Length],
                densities[i % densities.Length],
                fitCamera: (i % 5) == 0);
            vm.DeformationScale = 0.6 + (i % 5) * 0.4;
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

        // Save manifest.tsv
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
            Screenshots: screenshots);

        string reportPath = Path.Combine(config.BenchmarkOutputDir, $"{rid}-ui-verification.json");
        File.WriteAllText(reportPath, JsonSerializer.Serialize(uiReport, JsonOptions), Encoding.UTF8);
        Console.WriteLine($"[Task V UI Verify] Saved UI verification report: {reportPath}");
        Console.WriteLine($"[Task V UI Verify] Live 10k P95={p9510k:F2} ms (copy={c10k:F2} ms), Live 100k P95={p95100k:F2} ms, 100-switch WS delta={(wsAfterMb - wsBeforeMb):+0.00;-0.00} MB, ActiveBitmaps={uiReport.ActiveBitmapsAtEnd}");
    }

    private static (double RasterAvgMs, double CopyAvgMs, double TotalP95Ms) MeasureLiveViewportFrames(
        Controls.Viewport3DControl vp,
        int frames)
    {
        for (int w = 0; w < 4; w++)
        {
            vp.Camera.Orbit(2.5f, 0f);
            vp.RequestRenderNow();
        }

        var totals = new double[frames];
        double sumRaster = 0;
        double sumCopy = 0;
        for (int i = 0; i < frames; i++)
        {
            vp.Camera.Orbit(4.0f, MathF.Sin(i * 0.25f));
            totals[i] = vp.RequestRenderNow();
            sumRaster += vp.LastRenderStats.TotalMs;
            sumCopy += vp.LastBitmapCopyMs;
        }

        Array.Sort(totals);
        double p95 = totals[Math.Clamp((int)Math.Ceiling(totals.Length * 0.95) - 1, 0, totals.Length - 1)];
        return (sumRaster / frames, sumCopy / frames, p95);
    }

    private static FrameBuffers RenderToTempBuffers(
        SyntheticMeshData mesh,
        Camera3D camera,
        RenderOptions options,
        int width,
        int height)
    {
        var r = new CpuSoftwareRasterizer();
        var b = new FrameBuffers();
        r.Render(mesh, camera, options, b, width, height);
        return b;
    }

    private static void CaptureWindowAndRecord(
        MainWindow window,
        string dir,
        string fileName,
        string description,
        List<ScreenshotManifestEntry> manifest)
    {
        string path = Path.Combine(dir, fileName);
        window.CaptureFullWindowPng(path);

        double scale = window.RenderScaling <= 0 ? 1.0 : window.RenderScaling;
        int w = Math.Max(64, (int)Math.Round(window.Bounds.Width * scale));
        int h = Math.Max(64, (int)Math.Round(window.Bounds.Height * scale));
        manifest.Add(BuildManifestEntry(path, fileName, "FullAvaloniaWindow", w, h, description));
    }

    private static void ExportScaleComparisonPng(string dir, string fileName, List<ScreenshotManifestEntry> manifest)
    {
        var mesh = SyntheticSectionFactory.Create(SectionKind.CSection, SyntheticModeKind.DistortionalBuckling, BoundaryConditionKind.SimplySupported, MeshDensityTier.Target10k);
        var camera = new Camera3D();
        camera.FitToMesh(mesh, CameraPreset.Isometric);
        camera.Distance *= 1.38f;

        var r = new CpuSoftwareRasterizer();
        var leftBuf = new FrameBuffers();
        var rightBuf = new FrameBuffers();

        r.Render(mesh, camera, new RenderOptions { DeformationScale = 0.4f, ShowUndeformedOverlay = true, ColorMap = ColorMapKind.Turbo }, leftBuf, 960, 1080);
        r.Render(mesh, camera, new RenderOptions { DeformationScale = 2.5f, ShowUndeformedOverlay = true, ColorMap = ColorMapKind.Turbo }, rightBuf, 960, 1080);

        var combined = new uint[1920 * 1080];
        BlitPanel(combined, 1920, leftBuf.ColorBuffer, 960, 1080, 0, 0);
        BlitPanel(combined, 1920, rightBuf.ColorBuffer, 960, 1080, 960, 0);
        // Thin vertical divider line
        uint divider = FrameBuffers.PackBgra(100, 125, 160);
        for (int y = 0; y < 1080; y++)
        {
            combined[y * 1920 + 959] = divider;
            combined[y * 1920 + 960] = divider;
        }

        string path = Path.Combine(dir, fileName);
        PngWriter.SaveBgra(path, combined, 1920, 1080);
        manifest.Add(BuildManifestEntry(path, fileName, "ViewportExport1080p", 1920, 1080,
            "1920x1080 变形放大系数对比导出 (模拟 C 型钢畸变屈曲)：左 0.4x vs 右 2.5x，均叠加原始未变形线框"));
    }

    private static void ExportAnimationFourPhasePng(string dir, string fileName, List<ScreenshotManifestEntry> manifest)
    {
        var mesh = SyntheticSectionFactory.Create(SectionKind.CSection, SyntheticModeKind.GlobalFlexuralTorsional, BoundaryConditionKind.SimplySupported, MeshDensityTier.Target10k);
        var camera = new Camera3D();
        camera.FitToMesh(mesh, CameraPreset.Isometric);
        camera.Distance *= 0.92f;

        var r = new CpuSoftwareRasterizer();
        var combined = new uint[1920 * 1080];
        var phases = new (float Factor, int Ox, int Oy)[]
        {
            (0.0f, 0, 0),
            (1.0f, 960, 0),
            (-0.5f, 0, 540),
            (-1.0f, 960, 540)
        };

        var panelBuf = new FrameBuffers();
        foreach (var (factor, ox, oy) in phases)
        {
            r.Render(mesh, camera, new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidOnly,
                DeformationScale = 2.6f,
                AnimationFactor = factor,
                ShowUndeformedOverlay = true,
                ColorMap = ColorMapKind.Turbo,
                Component = DisplacementComponent.Magnitude
            }, panelBuf, 960, 540);
            BlitPanel(combined, 1920, panelBuf.ColorBuffer, 960, 540, ox, oy);
        }

        uint divider = FrameBuffers.PackBgra(100, 125, 160);
        for (int y = 0; y < 1080; y++) combined[y * 1920 + 960] = divider;
        for (int x = 0; x < 1920; x++) combined[540 * 1920 + x] = divider;

        string path = Path.Combine(dir, fileName);
        PngWriter.SaveBgra(path, combined, 1920, 1080);
        manifest.Add(BuildManifestEntry(path, fileName, "ViewportExport1080p", 1920, 1080,
            "1920x1080 屈曲谐波动画四相位合成导出 (模拟 C 型钢弯扭屈曲, sin=0 / +1.0 / -0.5 / -1.0, Turbo |u| + 原始未变形叠加)"));
    }

    private static void ExportSt170Stress100kPng(string dir, string fileName, List<ScreenshotManifestEntry> manifest)
    {
        var mesh = SyntheticSectionFactory.Create(SectionKind.St170Tube, SyntheticModeKind.LocalBuckling, BoundaryConditionKind.SimplySupported, MeshDensityTier.Stress100k);
        var camera = new Camera3D();
        camera.FitToMesh(mesh, CameraPreset.Isometric);

        var r = new CpuSoftwareRasterizer();
        var buf = new FrameBuffers();
        r.Render(mesh, camera, new RenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidOnly,
            ShowUndeformedOverlay = true,
            DeformationScale = 1.55f,
            ColorMap = ColorMapKind.Turbo
        }, buf, 1920, 1080);

        string path = Path.Combine(dir, fileName);
        PngWriter.SaveBgra(path, buf.ColorBuffer, 1920, 1080);
        manifest.Add(BuildManifestEntry(path, fileName, "ViewportExport1080p", 1920, 1080,
            "1920x1080 压力网格导出：ST170x170 R40 闭口方管 100,000 三角形模拟局部屈曲 + 原始未变形线框叠加"));
    }

    private static void BlitPanel(uint[] dst, int dstW, uint[] src, int srcW, int srcH, int ox, int oy)
    {
        for (int y = 0; y < srcH; y++)
        {
            Array.Copy(src, y * srcW, dst, (oy + y) * dstW + ox, srcW);
        }
    }

    private static ScreenshotManifestEntry BuildManifestEntry(
        string fullPath,
        string fileName,
        string kind,
        int w,
        int h,
        string description)
    {
        byte[] bytes = File.ReadAllBytes(fullPath);
        string sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return new ScreenshotManifestEntry(fileName, kind, w, h, bytes.LongLength, sha256, description);
    }

    private static void WriteScreenshotManifest(string manifestPath, IReadOnlyList<ScreenshotManifestEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("file\tcapture_kind\twidth\theight\tsize_bytes\tsha256\tdescription");
        foreach (var e in entries)
        {
            sb.AppendLine($"{e.FileName}\t{e.CaptureKind}\t{e.Width}\t{e.Height}\t{e.SizeBytes}\t{e.Sha256}\t{e.Description}");
        }
        File.WriteAllText(manifestPath, sb.ToString(), Encoding.UTF8);
    }

    private static async Task WaitUiFramesAsync(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Task.Delay(45);
        }
    }
}
