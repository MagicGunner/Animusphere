using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Animusphere.Visualization3D.Prototype.Models;
using Animusphere.Visualization3D.Prototype.Rendering;

namespace Animusphere.Visualization3D.Prototype.Benchmarking;

public sealed record BenchmarkCaseResult(
    string CaseName,
    string Section,
    string Mode,
    string DisplayMode,
    string Projection,
    int TargetTriangles,
    int VisibleTrianglesAvg,
    int ViewportWidth,
    int ViewportHeight,
    int RenderWidth,
    int RenderHeight,
    bool Parallel,
    bool InteractiveHalfRes,
    bool ShowOverlay,
    int MeasuredFrames,
    double AvgMs,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double MaxMs,
    double EquivalentFpsAtP95,
    double TransformMsAvg,
    double SetupMsAvg,
    double RasterMsAvg,
    double OverlayMsAvg,
    double PeakManagedMb,
    double PeakWorkingSetMb,
    bool Meets33MsP95Target);

public sealed record BenchmarkSuiteReport(
    string GeneratedAtUtc,
    string RuntimeIdentifier,
    string OsDescription,
    string ProcessArchitecture,
    string FrameworkDescription,
    int LogicalProcessorCount,
    string DataProvenance,
    IReadOnlyList<BenchmarkCaseResult> Cases);

public static class BenchmarkRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static BenchmarkSuiteReport RunFullSuite(string outputDirectory, int framesPerCase = 40)
    {
        Directory.CreateDirectory(outputDirectory);
        string rid = RuntimeInformation.RuntimeIdentifier;

        Console.WriteLine($"[Task V Benchmark] Starting CPU 3D rasterizer benchmark suite on {rid} ({Environment.ProcessorCount} logical CPUs)...");

        var cases = new List<BenchmarkCaseResult>();
        var rasterizer = new CpuSoftwareRasterizer();
        var buffers = new FrameBuffers();

        // 1. Primary 1080p mesh-scaling sweep (ST170 closed tube, SolidWithMesh + UndeformedOverlay)
        foreach (var tier in new[]
        {
            MeshDensityTier.Coarse2k,
            MeshDensityTier.Target10k,
            MeshDensityTier.Medium30k,
            MeshDensityTier.High50k,
            MeshDensityTier.Stress100k,
            MeshDensityTier.Extreme200k
        })
        {
            cases.Add(RunSingleCase(
                rasterizer, buffers,
                caseName: $"Scale_1080p_ST170_{tier}_SolidMeshOverlay",
                section: SectionKind.St170Tube,
                mode: SyntheticModeKind.LocalBuckling,
                density: tier,
                width: 1920, height: 1080,
                options: new RenderOptions
                {
                    DisplayMode = SurfaceDisplayMode.SolidWithMesh,
                    ShowUndeformedOverlay = true,
                    EnableParallelRasterization = true,
                    EnableInteractiveHalfRes = false
                },
                projection: ProjectionKind.Perspective,
                frames: tier >= MeshDensityTier.Stress100k ? Math.Min(framesPerCase, 25) : framesPerCase));
        }

        // 2. 1080p / 10k section comparison (C-section, Hat-section, ST170)
        foreach (var section in new[] { SectionKind.CSection, SectionKind.HatSection })
        {
            cases.Add(RunSingleCase(
                rasterizer, buffers,
                caseName: $"Section_1080p_{section}_10k_SolidMeshOverlay",
                section: section,
                mode: section == SectionKind.HatSection ? SyntheticModeKind.DistortionalBuckling : SyntheticModeKind.LocalBuckling,
                density: MeshDensityTier.Target10k,
                width: 1920, height: 1080,
                options: new RenderOptions
                {
                    DisplayMode = SurfaceDisplayMode.SolidWithMesh,
                    ShowUndeformedOverlay = true,
                    EnableParallelRasterization = true
                },
                projection: ProjectionKind.Perspective,
                frames: framesPerCase));
        }

        // 3. Render mode comparison at 1080p (10k and 100k): SolidOnly vs SolidWithMesh vs HalfRes LOD vs Single-Threaded
        cases.Add(RunSingleCase(
            rasterizer, buffers,
            caseName: "Mode_1080p_ST170_10k_SolidOnly",
            section: SectionKind.St170Tube,
            mode: SyntheticModeKind.LocalBuckling,
            density: MeshDensityTier.Target10k,
            width: 1920, height: 1080,
            options: new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidOnly,
                ShowUndeformedOverlay = false,
                EnableParallelRasterization = true
            },
            projection: ProjectionKind.Perspective,
            frames: framesPerCase));

        cases.Add(RunSingleCase(
            rasterizer, buffers,
            caseName: "Mode_1080p_ST170_10k_SingleThread",
            section: SectionKind.St170Tube,
            mode: SyntheticModeKind.LocalBuckling,
            density: MeshDensityTier.Target10k,
            width: 1920, height: 1080,
            options: new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithMesh,
                ShowUndeformedOverlay = true,
                EnableParallelRasterization = false
            },
            projection: ProjectionKind.Perspective,
            frames: framesPerCase));

        cases.Add(RunSingleCase(
            rasterizer, buffers,
            caseName: "Mode_1080p_ST170_10k_Orthographic",
            section: SectionKind.St170Tube,
            mode: SyntheticModeKind.LocalBuckling,
            density: MeshDensityTier.Target10k,
            width: 1920, height: 1080,
            options: new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithMesh,
                ShowUndeformedOverlay = true,
                EnableParallelRasterization = true
            },
            projection: ProjectionKind.Orthographic,
            frames: framesPerCase));

        cases.Add(RunSingleCase(
            rasterizer, buffers,
            caseName: "Mode_1080p_ST170_100k_SolidOnly",
            section: SectionKind.St170Tube,
            mode: SyntheticModeKind.LocalBuckling,
            density: MeshDensityTier.Stress100k,
            width: 1920, height: 1080,
            options: new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidOnly,
                ShowUndeformedOverlay = false,
                EnableParallelRasterization = true
            },
            projection: ProjectionKind.Perspective,
            frames: 25));

        cases.Add(RunSingleCase(
            rasterizer, buffers,
            caseName: "Mode_1080p_ST170_100k_HalfResLOD",
            section: SectionKind.St170Tube,
            mode: SyntheticModeKind.LocalBuckling,
            density: MeshDensityTier.Stress100k,
            width: 1920, height: 1080,
            options: new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidOnly,
                ShowUndeformedOverlay = true,
                EnableParallelRasterization = true,
                EnableInteractiveHalfRes = true
            },
            projection: ProjectionKind.Perspective,
            frames: 25));

        // 4. Resolution & HiDPI scaling matrix (720p, 1440p, 4K/200% HiDPI, 4K HalfRes LOD)
        foreach (var (resLabel, w, h) in new[]
        {
            ("720p", 1280, 720),
            ("1440p", 2560, 1440),
            ("4K_HiDPI", 3840, 2160)
        })
        {
            cases.Add(RunSingleCase(
                rasterizer, buffers,
                caseName: $"DPI_{resLabel}_ST170_10k_SolidMeshOverlay",
                section: SectionKind.St170Tube,
                mode: SyntheticModeKind.LocalBuckling,
                density: MeshDensityTier.Target10k,
                width: w, height: h,
                options: new RenderOptions
                {
                    DisplayMode = SurfaceDisplayMode.SolidWithMesh,
                    ShowUndeformedOverlay = true,
                    EnableParallelRasterization = true
                },
                projection: ProjectionKind.Perspective,
                frames: w >= 3840 ? 25 : framesPerCase));
        }

        cases.Add(RunSingleCase(
            rasterizer, buffers,
            caseName: "DPI_4K_HiDPI_ST170_10k_HalfResLOD",
            section: SectionKind.St170Tube,
            mode: SyntheticModeKind.LocalBuckling,
            density: MeshDensityTier.Target10k,
            width: 3840, height: 2160,
            options: new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithMesh,
                ShowUndeformedOverlay = true,
                EnableParallelRasterization = true,
                EnableInteractiveHalfRes = true
            },
            projection: ProjectionKind.Perspective,
            frames: 30));

        cases.Add(RunSingleCase(
            rasterizer, buffers,
            caseName: "DPI_4K_HiDPI_ST170_100k_SolidOnly",
            section: SectionKind.St170Tube,
            mode: SyntheticModeKind.LocalBuckling,
            density: MeshDensityTier.Stress100k,
            width: 3840, height: 2160,
            options: new RenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidOnly,
                ShowUndeformedOverlay = false,
                EnableParallelRasterization = true
            },
            projection: ProjectionKind.Perspective,
            frames: 20));

        var report = new BenchmarkSuiteReport(
            GeneratedAtUtc: DateTime.UtcNow.ToString("O"),
            RuntimeIdentifier: rid,
            OsDescription: RuntimeInformation.OSDescription,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            FrameworkDescription: RuntimeInformation.FrameworkDescription,
            LogicalProcessorCount: Environment.ProcessorCount,
            DataProvenance: SyntheticMeshData.SyntheticDataTag,
            Cases: cases);

        string jsonPath = Path.Combine(outputDirectory, $"{rid}-benchmark.json");
        string csvPath = Path.Combine(outputDirectory, $"{rid}-benchmark.csv");

        File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, JsonOptions), Encoding.UTF8);
        WriteCsv(csvPath, cases);

        Console.WriteLine($"[Task V Benchmark] Saved JSON: {jsonPath}");
        Console.WriteLine($"[Task V Benchmark] Saved CSV : {csvPath}");
        return report;
    }

    private static BenchmarkCaseResult RunSingleCase(
        CpuSoftwareRasterizer rasterizer,
        FrameBuffers buffers,
        string caseName,
        SectionKind section,
        SyntheticModeKind mode,
        MeshDensityTier density,
        int width,
        int height,
        RenderOptions options,
        ProjectionKind projection,
        int frames)
    {
        var mesh = SyntheticSectionFactory.Create(section, mode, BoundaryConditionKind.SimplySupported, density);
        var camera = new Camera3D { Projection = projection };
        camera.FitToMesh(mesh, CameraPreset.Isometric);

        // Warmup frames to stabilize JIT and pre-allocated buffers
        for (int w = 0; w < 5; w++)
        {
            camera.Orbit(3f, 0.5f);
            rasterizer.Render(mesh, camera, options, buffers, width, height);
        }

        camera.FitToMesh(mesh, CameraPreset.Isometric);
        var times = new double[frames];
        double sumTransform = 0, sumSetup = 0, sumRaster = 0, sumOverlay = 0;
        long sumVisible = 0;
        double peakManagedMb = 0;
        double peakWorkingSetMb = 0;
        int renderW = 0, renderH = 0;

        using var proc = Process.GetCurrentProcess();

        for (int f = 0; f < frames; f++)
        {
            // Simulate continuous interactive orbit + harmonic buckling animation each frame
            camera.Orbit(4.5f, MathF.Sin(f * 0.25f) * 1.2f);
            var frameOptions = options with
            {
                AnimationFactor = MathF.Cos(f * 0.2f),
                DeformationScale = 1.2f
            };

            var stats = rasterizer.Render(mesh, camera, frameOptions, buffers, width, height);
            times[f] = stats.TotalMs;
            sumTransform += stats.TransformMs;
            sumSetup += stats.SetupMs;
            sumRaster += stats.RasterMs;
            sumOverlay += stats.OverlayMs;
            sumVisible += stats.VisibleTriangles;
            renderW = stats.RenderWidth;
            renderH = stats.RenderHeight;

            if ((f & 7) == 0 || f == frames - 1)
            {
                proc.Refresh();
                peakManagedMb = Math.Max(peakManagedMb, GC.GetTotalMemory(false) / (1024.0 * 1024.0));
                peakWorkingSetMb = Math.Max(peakWorkingSetMb, proc.WorkingSet64 / (1024.0 * 1024.0));
            }
        }

        Array.Sort(times);
        double avg = times.Average();
        double p50 = Percentile(times, 0.50);
        double p95 = Percentile(times, 0.95);
        double p99 = Percentile(times, 0.99);
        double max = times[^1];
        double eqFps = p95 > 0.01 ? 1000.0 / p95 : 0;

        var result = new BenchmarkCaseResult(
            CaseName: caseName,
            Section: section.ToString(),
            Mode: mode.ToString(),
            DisplayMode: options.DisplayMode.ToString(),
            Projection: projection.ToString(),
            TargetTriangles: mesh.TriangleCount,
            VisibleTrianglesAvg: (int)(sumVisible / frames),
            ViewportWidth: width,
            ViewportHeight: height,
            RenderWidth: renderW,
            RenderHeight: renderH,
            Parallel: options.EnableParallelRasterization,
            InteractiveHalfRes: options.EnableInteractiveHalfRes,
            ShowOverlay: options.ShowUndeformedOverlay,
            MeasuredFrames: frames,
            AvgMs: Math.Round(avg, 3),
            P50Ms: Math.Round(p50, 3),
            P95Ms: Math.Round(p95, 3),
            P99Ms: Math.Round(p99, 3),
            MaxMs: Math.Round(max, 3),
            EquivalentFpsAtP95: Math.Round(eqFps, 1),
            TransformMsAvg: Math.Round(sumTransform / frames, 3),
            SetupMsAvg: Math.Round(sumSetup / frames, 3),
            RasterMsAvg: Math.Round(sumRaster / frames, 3),
            OverlayMsAvg: Math.Round(sumOverlay / frames, 3),
            PeakManagedMb: Math.Round(peakManagedMb, 2),
            PeakWorkingSetMb: Math.Round(peakWorkingSetMb, 2),
            Meets33MsP95Target: p95 <= 33.0);

        Console.WriteLine(
            $"  {caseName,-44} | {mesh.TriangleCount,7:N0} tris | {renderW}x{renderH,-4} | " +
            $"Avg {avg,6:F2} ms | P95 {p95,6:F2} ms ({eqFps,5:F1} FPS) | <=33ms: {(result.Meets33MsP95Target ? "PASS" : "FAIL")}");

        return result;
    }

    private static double Percentile(double[] sorted, double p)
    {
        int idx = Math.Clamp((int)Math.Ceiling(sorted.Length * p) - 1, 0, sorted.Length - 1);
        return sorted[idx];
    }

    private static void WriteCsv(string path, IReadOnlyList<BenchmarkCaseResult> cases)
    {
        var sb = new StringBuilder();
        sb.AppendLine("CaseName,Section,Mode,DisplayMode,Projection,TargetTriangles,VisibleTrianglesAvg,ViewportWidth,ViewportHeight,RenderWidth,RenderHeight,Parallel,InteractiveHalfRes,ShowOverlay,MeasuredFrames,AvgMs,P50Ms,P95Ms,P99Ms,MaxMs,EquivalentFpsAtP95,TransformMsAvg,SetupMsAvg,RasterMsAvg,OverlayMsAvg,PeakManagedMb,PeakWorkingSetMb,Meets33MsP95Target");
        var ci = CultureInfo.InvariantCulture;

        foreach (var c in cases)
        {
            sb.AppendLine(string.Join(',',
                c.CaseName,
                c.Section,
                c.Mode,
                c.DisplayMode,
                c.Projection,
                c.TargetTriangles.ToString(ci),
                c.VisibleTrianglesAvg.ToString(ci),
                c.ViewportWidth.ToString(ci),
                c.ViewportHeight.ToString(ci),
                c.RenderWidth.ToString(ci),
                c.RenderHeight.ToString(ci),
                c.Parallel,
                c.InteractiveHalfRes,
                c.ShowOverlay,
                c.MeasuredFrames.ToString(ci),
                c.AvgMs.ToString("F3", ci),
                c.P50Ms.ToString("F3", ci),
                c.P95Ms.ToString("F3", ci),
                c.P99Ms.ToString("F3", ci),
                c.MaxMs.ToString("F3", ci),
                c.EquivalentFpsAtP95.ToString("F1", ci),
                c.TransformMsAvg.ToString("F3", ci),
                c.SetupMsAvg.ToString("F3", ci),
                c.RasterMsAvg.ToString("F3", ci),
                c.OverlayMsAvg.ToString("F3", ci),
                c.PeakManagedMb.ToString("F2", ci),
                c.PeakWorkingSetMb.ToString("F2", ci),
                c.Meets33MsP95Target));
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }
}
