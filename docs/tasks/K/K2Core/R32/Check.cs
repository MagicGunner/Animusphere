using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Bootstrap;

internal static class R32Check
{
    private static double[] Grid(double lo, double hi, int n) => Enumerable.Range(0, n)
        .Select(i => i == n - 1 ? hi : lo * Math.Pow(hi / lo, i / (n - 1.0))).ToArray();

    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--worker") return Program.Main(args);
        var output = Directory.CreateDirectory(args[0]).FullName;
        var service = new InternalFsmAnalysisService(new WindowsG3Backend());
        var material = MaterialDefinition.CreateDefaultSteel();
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C",
            new LippedChannelSectionParameters(100, 60, 12, 0.8, material.Id, straightSubdivisions: 3))).Value!;
        var x = CoordinateAxis.SectionHorizontalX;
        var prop = FsmLoadingPath.Proportional;
        var fixedPath = FsmLoadingPath.FixedAxialForce;
        var loads = new (string Name, FsmLoadingRequest Request)[] {
            ("bending", new(FsmLoadCase.PureBending, prop, x, 1, null, null)),
            ("axial", new(FsmLoadCase.PureCompression, prop, null, 0, null, null)),
            ("fixed-compression", new(FsmLoadCase.CompressionBending, fixedPath, x, 1, 500, null)),
            ("fixed-tension", new(FsmLoadCase.TensionBending, fixedPath, x, 1, -500, null)),
            ("prop-compression", new(FsmLoadCase.CompressionBending, prop, x, 1, 500, 100000)),
            ("prop-tension", new(FsmLoadCase.TensionBending, prop, x, 1, -500, 100000))
        };
        foreach (var (load, request) in loads)
        {
            if (args[1] == "baseline" && load != "bending") continue;
            var bands = args[1] switch
            {
                "torsion" when load == "axial" => new[] { ("torsion", Grid(3000, 9000, 33)) },
                "baseline" => new[] { ("baseline", Grid(3000, 10000, 25)) },
                "bands" => new[] { ("before", Grid(9000, 10000, 3)), ("20k", Grid(10000, 20000, 17)),
                    ("40k", Grid(20000, 40000, 17)) },
                "witness" when load == "axial" => new[] { ("crossing", Grid(14500, 14660, 33)), ("tail", Grid(20000, Math.Sqrt(800000000), 9)) },
                "witness" when load == "bending" => new[] { ("tail", Grid(20000, Math.Sqrt(800000000), 9)) },
                "valley" when load == "bending" => new[] { ("valley", Grid(54, 58, 25)) },
                _ => Array.Empty<(string, double[])>()
            };
            foreach (var (band, lengths) in bands)
            {
                var name = load + "-" + band;
                var file = Path.Combine(output, name + ".json");
                if (File.Exists(file)) throw new IOException("Existing evidence: " + file);
                var preview = service.PrepareLoading(mesh, request).Value!;
                var sweep = new SignatureSweepSpecification(lengths);
                var precision = new SolverPrecisionOptions();
                var hash = EditorInputFingerprint.Compute(name, CaseOriginKind.Derived, material, mesh,
                    preview.VariableLoading, AnalysisType.SignatureCurve, sweep, null, precision, "R32", preview.FixedAxialForceN);
                var input = AnalysisInput.CreateSignatureSweep(name, CaseOriginKind.Derived, material, mesh,
                    preview.VariableLoading, sweep, precision, "R32", hash, preview.FixedAxialForceN);
                var normal = service.EvaluateAdmission(input);
                if (normal.IsAllowed != (lengths[^1] <= 10000)) throw new InvalidDataException("Normal admission: " + normal);
                var observations = new SortedDictionary<double, object>();
                var clock = Stopwatch.StartNew();
                var qualification = new K2R32Qualification((a, point, workingSet, jobCommit) =>
                    observations.Add(a, new { a, workingSet, jobCommit, elapsedMs = clock.ElapsedMilliseconds,
                        status = point?.BucklingStatus?.ToString(), point?.Diagnostics,
                        modes = point?.Modes.Select(m => new { m.ModeIndex, m.ClusterId, lambda = m.LoadFactorLambda,
                            n = m.CriticalAxialForceN, mx = m.CriticalMomentXMxNmm, mz = m.CriticalMomentZMzNmm,
                            vector = m.RawEigenvector, m.NormalizedResidual }).ToArray() }));
                if (band == "baseline")
                {
                    using var cancel = new CancellationTokenSource();
                    cancel.Cancel();
                    var cancelled = service.Run(input, null, cancel.Token, qualification: qualification);
                    var timeout = service.Run(input, null, default, desktopDeadline: TimeSpan.FromMilliseconds(1),
                        qualification: qualification);
                    var tooLong = new SignatureSweepSpecification([10000, 40001]);
                    string badHash = EditorInputFingerprint.Compute(name, CaseOriginKind.Derived, material, mesh,
                        preview.VariableLoading, AnalysisType.SignatureCurve, tooLong, null, precision, "R32", null);
                    var overflow = AnalysisInput.CreateSignatureSweep(name, CaseOriginKind.Derived, material, mesh,
                        preview.VariableLoading, tooLong, precision, "R32", badHash);
                    var refused = service.Run(overflow, null, default, qualification: qualification);
                    if (!cancelled.Diagnostics.Any(d => d.Code == "K2.Cancelled") ||
                        !timeout.Diagnostics.Any(d => d.Code == "K2.BatchTimeout") ||
                        !refused.Diagnostics.Any(d => d.Code == "K2.NotSupported") ||
                        new[] { cancelled, timeout, refused }.Any(r => r.Result != null))
                        throw new InvalidDataException("Qualification guard regression");
                    File.WriteAllText(Path.Combine(output, "../guards.json"), JsonSerializer.Serialize(new {
                        cancellation = cancelled.Diagnostics, timeout = timeout.Diagnostics, overflow = refused.Diagnostics }));
                    observations.Clear();
                    clock.Restart();
                }
                var response = service.Run(input, null, default, qualification: qualification);
                clock.Stop();
                var result = response.Result;
                File.WriteAllText(file, JsonSerializer.Serialize(new { name, load, lengths, hash, request,
                    mesh.Nodes, mesh.Strips, material, preview.FixedAxialForceN, result?.Manifest, result?.ReferenceStress,
                    result?.FixedStress, result?.SignatureScan, status = response.ExecutionStatus.ToString(),
                    response.Diagnostics, elapsedMs = clock.ElapsedMilliseconds, points = observations.Values }));
            }
        }
        return 0;
    }
}
