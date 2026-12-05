using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.DataSources;
using Animusphere.ModePreview3D.Rendering;
using Animusphere.ModePreview3D.Scene;
using PreviewRenderOptions = Animusphere.ModePreview3D.Rendering.RenderOptions;

namespace Animusphere.ModePreview3D.App.Benchmarking;

public sealed record BenchmarkCaseResult(
    string CaseName,
    string DataSourceTag,
    string SectionSummary,
    int SectionNodes,
    int SectionStrips,
    int TriangleCount,
    int RenderWidth,
    int RenderHeight,
    string DisplayMode,
    bool ShowNodes,
    bool ShowOverlay,
    bool ParallelRaster,
    bool ParallelSetup,
    bool HalfResInteractive,
    double SceneBuildMs,
    int MeasuredFrames,
    double AvgMs,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double MinMs,
    double MaxMs,
    double EffectiveFpsP95,
    double AvgTransformMs,
    double AvgSetupMs,
    double AvgRasterMs,
    double AvgOverlayMs,
    double PeakWorkingSetMb,
    bool Meets33MsTarget);

public sealed record BenchmarkSuiteReport(
    string GeneratedAtUtc,
    string RuntimeIdentifier,
    string OsDescription,
    string ProcessArchitecture,
    string FrameworkDescription,
    int LogicalProcessors,
    IReadOnlyList<BenchmarkCaseResult> Results);

public static class BenchmarkRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static BenchmarkSuiteReport RunFullSuite(string outputDirectory, int framesPerCase = 40)
    {
        Directory.CreateDirectory(outputDirectory);
        var catalog = new PreviewDataSourceCatalog();
        var results = new List<BenchmarkCaseResult>();

        Console.WriteLine($"[M-Preview Benchmark] OS={RuntimeInformation.OSDescription}, RID={RuntimeInformation.RuntimeIdentifier}, Cores={Environment.ProcessorCount}, .NET={RuntimeInformation.FrameworkDescription}");

        // 1. Frozen MATLAB official C-section (real Task F sampling of official_batchcufsm5)
        if (catalog.FrozenLoader.IsAvailable)
        {
            results.Add(MeasureBuiltScene(
                "Frozen_OfficialC_Local_1080p_NodesAndOverlay",
                () =>
                {
                    var pkg = catalog.FrozenLoader.LoadPreset("frozen-official-c-local", 1, 20, 4);
                    return SampledModeRenderAdapter.SampleAndBuild(pkg);
                },
                1920, 1080,
                new PreviewRenderOptions
                {
                    DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                    ShowSectionNodes = true,
                    ShowUndeformedOverlay = true,
                    ShowWorldAxes = true
                },
                ProjectionKind.Perspective,
                framesPerCase));

            results.Add(MeasureBuiltScene(
                "Frozen_OfficialC_Distortional_1080p_FineMesh",
                () =>
                {
                    var pkg = catalog.FrozenLoader.LoadPreset("frozen-official-c-distortional", 1, 32, 4);
                    return SampledModeRenderAdapter.SampleAndBuild(pkg);
                },
                1920, 1080,
                new PreviewRenderOptions
                {
                    DisplayMode = SurfaceDisplayMode.SolidWithFineMesh,
                    ShowSectionNodes = true,
                    ShowUndeformedOverlay = true,
                    ShowWorldAxes = true
                },
                ProjectionKind.Perspective,
                framesPerCase));
        }

        // 2. Open & Closed Task D + Task F scalability matrix at 1080p (2k, 10k, 30k, 50k, 100k, 200k)
        int[] tiers = [2_000, 10_000, 30_000, 50_000, 100_000, 200_000];
        foreach (int targetTris in tiers)
        {
            int frames = targetTris >= 100_000 ? Math.Max(20, framesPerCase / 2) : framesPerCase;
            results.Add(MeasureBuiltScene(
                $"ST170_Closed_{targetTris / 1000}k_1080p_StripMeshNodesOverlay",
                () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", targetTris, EndConditionKind.ClampedClamped),
                1920, 1080,
                new PreviewRenderOptions
                {
                    DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                    ShowSectionNodes = true,
                    ShowUndeformedOverlay = true,
                    ShowWorldAxes = true,
                    EnableParallelRasterization = true,
                    EnableParallelTriangleSetup = true
                },
                ProjectionKind.Perspective,
                frames));
        }

        // 3. Open C-section 10k & Closed RHS 10k
        results.Add(MeasureBuiltScene(
            "Open_LippedC_10k_1080p_StripMeshNodesOverlay",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-open-lipped-c", 10_000, EndConditionKind.SimplySupported),
            1920, 1080,
            new PreviewRenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                ShowSectionNodes = true,
                ShowUndeformedOverlay = true,
                ShowWorldAxes = true
            },
            ProjectionKind.Perspective,
            framesPerCase));

        results.Add(MeasureBuiltScene(
            "Closed_RHS_10k_1080p_StripMeshNodesOverlay",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-rhs-160x100", 10_000, EndConditionKind.SimplySupported),
            1920, 1080,
            new PreviewRenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                ShowSectionNodes = true,
                ShowUndeformedOverlay = true,
                ShowWorldAxes = true
            },
            ProjectionKind.Perspective,
            framesPerCase));

        // 4. Parallelism & optimization comparisons (Parallel Setup ON vs OFF at 100k, Single-Thread at 10k, SolidOnly)
        results.Add(MeasureBuiltScene(
            "ST170_Closed_10k_1080p_SingleThread",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 10_000, EndConditionKind.ClampedClamped),
            1920, 1080,
            new PreviewRenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                ShowSectionNodes = true,
                ShowUndeformedOverlay = true,
                EnableParallelRasterization = false,
                EnableParallelTriangleSetup = false
            },
            ProjectionKind.Perspective,
            framesPerCase));

        results.Add(MeasureBuiltScene(
            "ST170_Closed_100k_1080p_SeqSetupVsParRaster",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 100_000, EndConditionKind.ClampedClamped),
            1920, 1080,
            new PreviewRenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                ShowSectionNodes = true,
                ShowUndeformedOverlay = true,
                EnableParallelRasterization = true,
                EnableParallelTriangleSetup = false
            },
            ProjectionKind.Perspective,
            Math.Max(20, framesPerCase / 2)));

        results.Add(MeasureBuiltScene(
            "ST170_Closed_100k_1080p_SolidOnly",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 100_000, EndConditionKind.ClampedClamped),
            1920, 1080,
            new PreviewRenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidOnly,
                ShowSectionNodes = false,
                ShowUndeformedOverlay = false,
                EnableParallelRasterization = true,
                EnableParallelTriangleSetup = true
            },
            ProjectionKind.Perspective,
            Math.Max(20, framesPerCase / 2)));

        results.Add(MeasureBuiltScene(
            "ST170_Closed_100k_1080p_HalfResInteractive",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 100_000, EndConditionKind.ClampedClamped),
            1920, 1080,
            new PreviewRenderOptions
            {
                DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
                ShowSectionNodes = true,
                ShowUndeformedOverlay = true,
                EnableInteractiveHalfRes = true
            },
            ProjectionKind.Perspective,
            Math.Max(20, framesPerCase / 2)));

        // 5. Resolution / DPI scaling (720p, 1440p, 4K, 4K + 0.5x half-res, 4K + 100k)
        results.Add(MeasureBuiltScene(
            "ST170_Closed_10k_720p",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 10_000, EndConditionKind.ClampedClamped),
            1280, 720,
            new PreviewRenderOptions { DisplayMode = SurfaceDisplayMode.SolidWithStripMesh, ShowSectionNodes = true, ShowUndeformedOverlay = true },
            ProjectionKind.Perspective,
            framesPerCase));

        results.Add(MeasureBuiltScene(
            "ST170_Closed_10k_1440p",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 10_000, EndConditionKind.ClampedClamped),
            2560, 1440,
            new PreviewRenderOptions { DisplayMode = SurfaceDisplayMode.SolidWithStripMesh, ShowSectionNodes = true, ShowUndeformedOverlay = true },
            ProjectionKind.Perspective,
            framesPerCase));

        results.Add(MeasureBuiltScene(
            "ST170_Closed_10k_4K_Native",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 10_000, EndConditionKind.ClampedClamped),
            3840, 2160,
            new PreviewRenderOptions { DisplayMode = SurfaceDisplayMode.SolidWithStripMesh, ShowSectionNodes = true, ShowUndeformedOverlay = true },
            ProjectionKind.Perspective,
            Math.Max(20, framesPerCase / 2)));

        results.Add(MeasureBuiltScene(
            "ST170_Closed_10k_4K_HalfResInteractive",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 10_000, EndConditionKind.ClampedClamped),
            3840, 2160,
            new PreviewRenderOptions { DisplayMode = SurfaceDisplayMode.SolidWithStripMesh, ShowSectionNodes = true, ShowUndeformedOverlay = true, EnableInteractiveHalfRes = true },
            ProjectionKind.Perspective,
            Math.Max(20, framesPerCase / 2)));

        results.Add(MeasureBuiltScene(
            "ST170_Closed_100k_4K_Native",
            () => catalog.SyntheticFactory.CreateBenchmarkScene("synthetic-closed-st170-local", 100_000, EndConditionKind.ClampedClamped),
            3840, 2160,
            new PreviewRenderOptions { DisplayMode = SurfaceDisplayMode.SolidOnly, ShowSectionNodes = false, ShowUndeformedOverlay = false },
            ProjectionKind.Perspective,
            Math.Max(15, framesPerCase / 3)));

        var report = new BenchmarkSuiteReport(
            GeneratedAtUtc: DateTime.UtcNow.ToString("O"),
            RuntimeIdentifier: RuntimeInformation.RuntimeIdentifier,
            OsDescription: RuntimeInformation.OSDescription,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            FrameworkDescription: RuntimeInformation.FrameworkDescription,
            LogicalProcessors: Environment.ProcessorCount,
            Results: results);

        string rid = RuntimeInformation.RuntimeIdentifier;
        string jsonPath = Path.Combine(outputDirectory, $"{rid}-benchmark.json");
        string csvPath = Path.Combine(outputDirectory, $"{rid}-benchmark.csv");

        File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, JsonOptions), Encoding.UTF8);
        WriteCsv(csvPath, results);

        Console.WriteLine($"[M-Preview Benchmark] Completed {results.Count} benchmark scenarios.");
        Console.WriteLine($"[M-Preview Benchmark] JSON: {jsonPath}");
        Console.WriteLine($"[M-Preview Benchmark] CSV : {csvPath}");
        return report;
    }

    private static BenchmarkCaseResult MeasureBuiltScene(
        string caseName,
        Func<BucklingRenderScene> buildScene,
        int width,
        int height,
        PreviewRenderOptions options,
        ProjectionKind projection,
        int frames)
    {
        var buildSw = Stopwatch.StartNew();
        BucklingRenderScene scene = buildScene();
        buildSw.Stop();

        var rasterizer = new CpuSoftwareRasterizer();
        var buffers = new FrameBuffers();
        var camera = new Camera3D { Projection = projection };
        camera.FitToScene(scene, CameraPreset.Isometric);

        for (int w = 0; w < 5; w++)
        {
            camera.Orbit(5f, 0.5f);
            rasterizer.Render(scene, camera, options, buffers, width, height);
        }

        var totals = new double[frames];
        double sumTransform = 0, sumSetup = 0, sumRaster = 0, sumOverlay = 0;
        long peakWs = 0;
        using var proc = Process.GetCurrentProcess();

        for (int i = 0; i < frames; i++)
        {
            camera.Orbit(8f, MathF.Sin(i * 0.25f) * 2f);
            float phase = MathF.Sin(i * 0.35f);
            int sign = (i % 10 < 5) ? 1 : -1;
            var frameOptions = options with { AnimationFactor = 0.65f + 0.35f * phase, ModeDirectionSign = sign };

            var stats = rasterizer.Render(scene, camera, frameOptions, buffers, width, height);
            totals[i] = stats.TotalMs;
            sumTransform += stats.TransformMs;
            sumSetup += stats.SetupMs;
            sumRaster += stats.RasterMs;
            sumOverlay += stats.OverlayMs;

            if ((i & 7) == 0)
            {
                proc.Refresh();
                peakWs = Math.Max(peakWs, proc.WorkingSet64);
            }
        }

        Array.Sort(totals);
        double avg = totals.Average();
        double p50 = Percentile(totals, 0.50);
        double p95 = Percentile(totals, 0.95);
        double p99 = Percentile(totals, 0.99);
        double fpsP95 = p95 > 0.001 ? 1000.0 / p95 : 0;

        var result = new BenchmarkCaseResult(
            CaseName: caseName,
            DataSourceTag: scene.Provenance.ProvenanceTag,
            SectionSummary: scene.Provenance.SectionSummary,
            SectionNodes: scene.SectionNodeCount,
            SectionStrips: scene.SectionStripCount,
            TriangleCount: scene.TriangleCount,
            RenderWidth: buffers.Width,
            RenderHeight: buffers.Height,
            DisplayMode: options.DisplayMode.ToString(),
            ShowNodes: options.ShowSectionNodes,
            ShowOverlay: options.ShowUndeformedOverlay,
            ParallelRaster: options.EnableParallelRasterization,
            ParallelSetup: options.EnableParallelTriangleSetup,
            HalfResInteractive: options.EnableInteractiveHalfRes,
            SceneBuildMs: Math.Round(buildSw.Elapsed.TotalMilliseconds, 3),
            MeasuredFrames: frames,
            AvgMs: Math.Round(avg, 3),
            P50Ms: Math.Round(p50, 3),
            P95Ms: Math.Round(p95, 3),
            P99Ms: Math.Round(p99, 3),
            MinMs: Math.Round(totals[0], 3),
            MaxMs: Math.Round(totals[^1], 3),
            EffectiveFpsP95: Math.Round(fpsP95, 1),
            AvgTransformMs: Math.Round(sumTransform / frames, 3),
            AvgSetupMs: Math.Round(sumSetup / frames, 3),
            AvgRasterMs: Math.Round(sumRaster / frames, 3),
            AvgOverlayMs: Math.Round(sumOverlay / frames, 3),
            PeakWorkingSetMb: Math.Round(peakWs / (1024.0 * 1024.0), 2),
            Meets33MsTarget: p95 <= 33.0);

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  {caseName,-48} | {scene.TriangleCount,7:N0} tris | {buffers.Width,4}x{buffers.Height,-4} | Build={result.SceneBuildMs,5:F1}ms | Avg={result.AvgMs,6:F2}ms | P95={result.P95Ms,6:F2}ms ({result.EffectiveFpsP95,5:F1} FPS) | S={result.AvgSetupMs:F2} R={result.AvgRasterMs:F2} | {(result.Meets33MsTarget ? "PASS" : "FAIL")}"));

        return result;
    }

    private static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        int idx = Math.Clamp((int)Math.Ceiling(sorted.Length * p) - 1, 0, sorted.Length - 1);
        return sorted[idx];
    }

    private static void WriteCsv(string path, IReadOnlyList<BenchmarkCaseResult> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("CaseName,DataSourceTag,SectionNodes,SectionStrips,TriangleCount,RenderWidth,RenderHeight,DisplayMode,ShowNodes,ShowOverlay,ParallelRaster,ParallelSetup,HalfResInteractive,SceneBuildMs,MeasuredFrames,AvgMs,P50Ms,P95Ms,P99Ms,MinMs,MaxMs,EffectiveFpsP95,AvgTransformMs,AvgSetupMs,AvgRasterMs,AvgOverlayMs,PeakWorkingSetMb,Meets33MsTarget");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",",
                r.CaseName,
                r.DataSourceTag,
                r.SectionNodes,
                r.SectionStrips,
                r.TriangleCount,
                r.RenderWidth,
                r.RenderHeight,
                r.DisplayMode,
                r.ShowNodes,
                r.ShowOverlay,
                r.ParallelRaster,
                r.ParallelSetup,
                r.HalfResInteractive,
                r.SceneBuildMs.ToString(CultureInfo.InvariantCulture),
                r.MeasuredFrames,
                r.AvgMs.ToString(CultureInfo.InvariantCulture),
                r.P50Ms.ToString(CultureInfo.InvariantCulture),
                r.P95Ms.ToString(CultureInfo.InvariantCulture),
                r.P99Ms.ToString(CultureInfo.InvariantCulture),
                r.MinMs.ToString(CultureInfo.InvariantCulture),
                r.MaxMs.ToString(CultureInfo.InvariantCulture),
                r.EffectiveFpsP95.ToString(CultureInfo.InvariantCulture),
                r.AvgTransformMs.ToString(CultureInfo.InvariantCulture),
                r.AvgSetupMs.ToString(CultureInfo.InvariantCulture),
                r.AvgRasterMs.ToString(CultureInfo.InvariantCulture),
                r.AvgOverlayMs.ToString(CultureInfo.InvariantCulture),
                r.PeakWorkingSetMb.ToString(CultureInfo.InvariantCulture),
                r.Meets33MsTarget));
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }
}
