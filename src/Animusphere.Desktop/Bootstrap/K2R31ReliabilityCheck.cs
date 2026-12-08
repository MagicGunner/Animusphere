using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Reconstruction;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Modes.Scene;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

// Qualification observations use the same registration, worker and publication as the desktop.
internal static class K2R31ReliabilityCheck
{
    private sealed record Load(string Name, FsmLoadCase Case, FsmLoadingPath Path, string N, string M);
    private static readonly Load[] Loads =
    [
        new("01-axial", FsmLoadCase.PureCompression, FsmLoadingPath.Proportional, "0", "1"),
        new("02-bending", FsmLoadCase.PureBending, FsmLoadingPath.Proportional, "0", "1"),
        new("03-fixed-compression", FsmLoadCase.CompressionBending, FsmLoadingPath.FixedAxialForce, "500", "1"),
        new("04-fixed-tension", FsmLoadCase.TensionBending, FsmLoadingPath.FixedAxialForce, "-500", "1"),
        new("05-proportional-compression", FsmLoadCase.CompressionBending, FsmLoadingPath.Proportional, "500", "100000"),
        new("06-proportional-tension", FsmLoadCase.TensionBending, FsmLoadingPath.Proportional, "-500", "100000")
    ];

    private sealed record Measured(AnalysisInput Input, AnalysisResult Result, long ElapsedMs, long CpuMs,
        long ManagedAllocatedBytes, long DesktopPeakWorkingSetBytes);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    internal static int Run(string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            Verify(output);
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), error.ToString());
            return 2;
        }
    }

    private static void Verify(string output)
    {
        var registration = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(registration);
        registration.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
        using var services = registration.BuildServiceProvider();
        using var process = Process.GetCurrentProcess();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var curves = services.GetRequiredService<CurveWorkspaceViewModel>();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        Require(service is InternalFsmAnalysisService &&
            services.GetRequiredService<IFsmAnalysisService>() is LockedFsmAnalysisService, "Product registrations");

        foreach (var load in Loads)
        {
            Configure(load, 3);
            K2R3AdaptiveCheck.SetSweep(editor, 48);
            var measured = Solve(load.Name);
            var result = measured.Result;
            Require(result.SignatureScan is { Passes.Count: > 1 } trace &&
                trace.Passes[0].HalfWavelengthsMm.Count == 48 &&
                trace.Regions.Any(r => r.IsMinimum) &&
                result.Points[0].LengthMm == 40 && result.Points[^1].LengthMm == 10000 &&
                result.Points.All(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes),
                load.Name + " complete certified range and measured valleys");
            var valley = result.SignatureScan!.Regions.First(r => r.IsMinimum);
            int index = result.Points.ToList().FindIndex(p => p.LengthMm == valley.SampleMm);
            var mode = Lowest(result.Points[index]);
            Require(curves.LogX && !curves.LogY &&
                curves.ActiveVerticalAxis == (load.Case == FsmLoadCase.PureCompression
                    ? CurveVerticalAxisKind.CriticalCompressiveStressMpa
                    : CurveVerticalAxisKind.CriticalMomentMagnitudeKnm) &&
                curves.TrySelectByOriginalIndices(index, mode.ModeIndex), load.Name + " curve identity and unit");
            var resolved = workspace.TryResolveSelectedEigenpair().Value!;
            var scene = ResolvedEigenpairSceneAdapter.ValidateAndSample(resolved, workspace.ActiveResult!,
                workspace.ActiveSelection!, 24, 4, false).Value;
            Require(scene is not null && scene.SelectionKey == workspace.ActiveSelection &&
                scene.Eigenpair.Mode == mode && scene.Eigenpair.LengthMm == valley.SampleMm &&
                scene.TriangleCount > 0, load.Name + " actual 3D field and same-run selection");

            File.WriteAllText(Path.Combine(output, load.Name + ".csv"), curves.BuildCsv()!);
            string sample = Path.Combine(output, load.Name + ".animusphere");
            var save = workspace.SaveProjectAsync(sample, overwriteExisting: false).GetAwaiter().GetResult();
            Require(save.IsSuccess, load.Name + " sample save: " + string.Join(" | ", save.Diagnostics));
            Require(workspace.CloseProjectAsync().GetAwaiter().GetResult().IsSuccess &&
                workspace.OpenProjectAsync(sample).GetAwaiter().GetResult().IsSuccess &&
                workspace.ActiveResult is { IsRestoredFromProject: true } reopened &&
                reopened.AnalysisResult?.Points.Count == result.Points.Count &&
                workspace.TryResolveSelectedEigenpair().Value?.Mode.RawEigenvector.Span.SequenceEqual(mode.RawEigenvector.Span) == true,
                load.Name + " sample round trip");
        }

        Configure(Loads[1], 3);
        SetLengths(Enumerable.Range(0, 25).Select(i => i == 24 ? 10000 : 3000 * Math.Pow(10.0 / 3, i / 24.0)));
        Solve("long-branch");

        for (int n = 3; n <= 6; n++)
        {
            Configure(Loads[1], n);
            Refine(n, "short", n == 3 ? 54 : 45, n == 3 ? 58 : 75);
            Refine(n, "middle", n == 3 ? 555 : 480, n == 3 ? 580 : 680);
            SetLengths([3000, 6000, 10000]);
            Solve($"mesh-{n}-long");
        }

        void Refine(int n, string band, double lo, double hi)
        {
            var steps = new List<object>();
            double? previousLength = null, previousMoment = null;
            int qualifyingSteps = 0;
            double[] shape = [];
            for (int round = 0; round < 6 && qualifyingSteps < 2; round++)
            {
                SetLengths(Enumerable.Range(0, 9).Select(i => i == 8 ? hi : lo * Math.Pow(hi / lo, i / 8.0)));
                var measured = Solve($"mesh-{n}-{band}-{round}");
                var points = measured.Result.Points;
                var peak = points.MinBy(p => Lowest(p).LoadFactorLambda)!;
                int best = points.ToList().IndexOf(peak);
                Require(best > 0 && best + 1 < points.Count, $"Unbracketed {band} mesh={n} round={round}");
                lo = points[best - 1].LengthMm;
                hi = points[best + 1].LengthMm;
                var mode = Lowest(peak);
                double a = peak.LengthMm;
                double m = mode.CriticalMomentXMxNmm;
                double? lengthDelta = previousLength is double lastA ? Math.Abs(a / lastA - 1) : null;
                double? valueDelta = previousMoment is double lastM ? Math.Abs(m / lastM - 1) : null;
                double bracket = hi / lo - 1;
                qualifyingSteps = lengthDelta <= .0025 && valueDelta <= .0002 && bracket <= .005
                    ? qualifyingSteps + 1 : 0;
                steps.Add(new { round, a, lambda = mode.LoadFactorLambda, mx = m, sigma = Stress(measured.Result, mode),
                    lengthDelta, valueDelta, lo, hi, bracket, measured.ElapsedMs, measured.CpuMs,
                    measured.ManagedAllocatedBytes, measured.DesktopPeakWorkingSetBytes });
                previousLength = a;
                previousMoment = m;
                shape = SampleCommonField(measured.Input.Mesh, n, a, mode);
            }
            Write($"mesh-{n}-{band}-summary", new { mesh = n, band, converged = qualifyingSteps >= 2, steps, shape });
        }

        void Configure(Load load, int mesh)
        {
            K2R3SignatureCheck.ConfigurePreset(editor);
            editor.Section.StraightSubdivisionsText = mesh.ToString(CultureInfo.InvariantCulture);
            editor.Loading.ForceUnit = ForceDisplayUnit.Newton;
            editor.Loading.MomentUnit = MomentDisplayUnit.NewtonMillimeter;
            editor.Loading.SelectedLoadCase = load.Case;
            editor.Loading.SelectedLoadingPath = load.Path;
            editor.Loading.K2AxialForceText = load.N;
            editor.Loading.K2ReferenceMomentMagnitudeText = load.M;
        }

        void SetLengths(IEnumerable<double> lengths) =>
            editor.AnalysisMode.HalfWavelengthsText =
                string.Join(", ", lengths.Select(a => a.ToString("R", CultureInfo.InvariantCulture)));

        Measured Solve(string name)
        {
            editor.CaseId = name;
            var input = editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput
                ?? throw new InvalidDataException("Could not freeze " + name);
            var token = workspace.BeginAsyncOperation(name);
            File.AppendAllText(Path.Combine(output, "timing.jsonl"), JsonSerializer.Serialize(
                new { name, start = DateTimeOffset.UtcNow }) + Environment.NewLine);
            var timer = Stopwatch.StartNew();
            long allocated = GC.GetTotalAllocatedBytes();
            process.Refresh();
            var cpu = process.TotalProcessorTime;
            var response = service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            process.Refresh();
            var published = workspace.TryPublishInternalResult(token, input, response);
            Require(response.IsSuccess && published.IsSuccess && response.Result is not null,
                name + ": " + string.Join(" | ", response.Diagnostics.Concat(published.Diagnostics)));
            var result = response.Result!;
            var measured = new Measured(input, result, timer.ElapsedMilliseconds,
                (long)(process.TotalProcessorTime - cpu).TotalMilliseconds,
                GC.GetTotalAllocatedBytes() - allocated, process.PeakWorkingSet64);
            Write(name, new
            {
                name, result.Manifest, input.Material, input.FixedAxialForceN, input.Mesh.Nodes, input.Mesh.Strips,
                result.ReferenceStress, result.FixedStress, result.SignatureScan,
                measured.ElapsedMs, measured.CpuMs, measured.ManagedAllocatedBytes, measured.DesktopPeakWorkingSetBytes,
                points = result.Points.Select((p, index) =>
                {
                    var m = Lowest(p);
                    var variable = result.ReferenceStress!;
                    Require(m.CriticalAxialForceN == (input.FixedAxialForceN ?? m.LoadFactorLambda * variable.ReferenceAxialForceN)
                        && m.CriticalMomentXMxNmm == m.LoadFactorLambda * variable.ReferenceMomentXMxNmm
                        && m.CriticalMomentZMzNmm == m.LoadFactorLambda * variable.ReferenceMomentZMzNmm,
                        name + " load path reconstruction");
                    return new { a = p.LengthMm, index, status = p.BucklingStatus?.ToString(),
                        lambda = m.LoadFactorLambda, n = m.CriticalAxialForceN, mx = m.CriticalMomentXMxNmm,
                        mz = m.CriticalMomentZMzNmm, sigma = Stress(result, m), mode = m.RawEigenvector.ToArray(),
                        m.ModeIndex, m.ClusterId, m.NormalizedResidual };
                }).ToArray()
            });
            File.AppendAllText(Path.Combine(output, "timing.jsonl"), JsonSerializer.Serialize(
                new { name, end = DateTimeOffset.UtcNow, measured.ElapsedMs }) + Environment.NewLine);
            return measured;
        }

        void Write(string name, object value) =>
            File.WriteAllText(Path.Combine(output, name + ".json"), JsonSerializer.Serialize(value, Json));
    }

    private static double[] SampleCommonField(SectionMesh mesh, int n, double a, BucklingMode mode)
    {
        var v = new List<double>();
        for (int plate = 0; plate < 5; plate++)
        for (int j = 0; j < 24; j++)
        {
            double stripCoordinate = n * (j + 0.5) / 24;
            int strip = (int)stripCoordinate;
            foreach (double xi in new[] { 0.25, 0.5, 0.75 })
            {
                var u = ModeShapeSampler.EvaluateStripPoint(mesh, mode, LengthParameterKind.HalfWavelength,
                    a, EndConditionKind.SimplySupported, plate * n + strip, xi, stripCoordinate - strip)
                    .UnscaledGlobalDisplacement;
                v.AddRange([u.X, u.Y, u.Z]);
            }
        }
        return v.ToArray();
    }

    private static BucklingMode Lowest(LengthAnalysisPointResult p) =>
        p.Modes.MinBy(x => x.LoadFactorLambda) ??
        throw new InvalidDataException($"No certified positive root at {p.LengthMm:R} mm ({p.BucklingStatus}).");

    private static double Stress(AnalysisResult result, BucklingMode m)
    {
        double fixedStress = result.FixedStress?.NodalStresses[0].LongitudinalStressMpa ?? 0;
        return fixedStress + m.LoadFactorLambda * result.ReferenceStress!.NodalStresses.Max(n => n.LongitudinalStressMpa);
    }

    private static void Require(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidDataException(detail);
    }
}

