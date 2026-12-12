using Animusphere.Cufsm.Engineering;
using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Bootstrap;
using Animusphere.Desktop.Editor;
using Animusphere.Experiments.G3;

internal static class Probe
{
    internal static Dictionary<string, double> Ms = [];
    internal static int Calls, HostNativeCalls, Started, SolverCalls;
    internal static List<object> Points = [];
    private static List<object> pairs = [];
    private static long started;
    private static double length;
    private static int order;
    internal static long Start() => Stopwatch.GetTimestamp();
    internal static void End(string key, long start) =>
        Ms[key] = Ms.GetValueOrDefault(key) + Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    internal static IDisposable Time(string key) => new TimerScope(key, Start());
    private sealed class TimerScope(string key, long start) : IDisposable
    {
        public void Dispose() => End(key, start);
    }

    internal static void Reset() { Ms = []; Calls = 0; }
    internal static void BeginPoint(double a)
    {
        Reset();
        pairs = [];
        Started++;
        length = a;
        started = Start();
    }
    internal static void Assembled(int n) { order = n; End("assembly", started); }
    internal static void Capture(G3CertificationEnvelope env)
    {
        SolverCalls++;
        var c = env.Certification;
        pairs.Add(new { c.ReasonCode, c.PositiveCount, c.NegativeCount, c.PublishedCount,
            c.TotalElapsedMilliseconds, c.WorkerPeakWorkingSetBytes, c.WorkerPeakJobCommitBytes,
            outOfInterval = c.PublishedClusters?.Sum(cluster => cluster.LambdaMidValues.Count(x =>
                !(x >= cluster.LambdaLoDown && x <= cluster.LambdaHiUp))),
            env.Profile, route = env.Attempts.Select(x => new { x.MethodId, x.ReasonCode, x.ElapsedMilliseconds }) });
    }
    internal static void Finish(LengthAnalysisPointResult point)
    {
        Points.Add(new { length, order, elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            hostMs = Ms, pairs, status = point.BucklingStatus.ToString(),
            trace = point.Diagnostics.Where(d => d.Code == "K2.RejectedColumns" || d.Code == "K2.SpectrumRefused").Select(d => d.Reason),
            roots = point.Modes.Select(m => new { m.LoadFactorLambda, m.NormalizedResidual, m.ClusterId }) });
    }
}

internal static class Benchmark
{
    internal static int Run(string[] args)
    {
        string name = args[1], file = args[5];
        int count = int.Parse(args[2]), k = int.Parse(args[3]);
        bool diagnostic = args[4] == "off";
        Environment.SetEnvironmentVariable("BENCH_SKIP_CHAIN", diagnostic ? "1" : null);
        var steel = MaterialDefinition.CreateDefaultSteel();
        PresetSectionParameters preset = name switch
        {
            "A" => new LippedChannelSectionParameters(121,81,15.5,1,steel.Id,0,4,0),
            "A2" => new LippedChannelSectionParameters(200,100,20,3,steel.Id,0,4,0),
            "B6" => new RoundedCornerSquareTubeParameters(170,40,4,steel.Id,straightSubdivisions:6,cornerSubdivisions:6),
            "D" => new LippedChannelSectionParameters(200,100,20,3,steel.Id,6,8,8),
            "T" => new RoundedCornerSquareTubeParameters(170,40,4,steel.Id,straightSubdivisions:1,cornerSubdivisions:2),
            "B" => new RoundedCornerSquareTubeParameters(170,40,4,steel.Id,straightSubdivisions:4,cornerSubdivisions:8),
            _ => throw new ArgumentException(name)
        };
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(name,name,preset)).Value!;
        var loading = name == "T" ? new FsmLoadingRequest(FsmLoadCase.TensionBending,FsmLoadingPath.Proportional,
            CoordinateAxis.SectionHorizontalX,1,-30000,1000) :
            new FsmLoadingRequest(FsmLoadCase.PureCompression,FsmLoadingPath.Proportional,null,0,null,null);
        var prepared = K2LoadingPreparation.Prepare(mesh,loading).Value!;
        var load = prepared.VariableLoading;
        double upper = args.Length > 6 ? double.Parse(args[6]) : 10000;
        double[] lengths = count == 1 ? [303.219] : Enumerable.Range(0,count)
            .Select(i => i == count-1 ? upper : 40 * Math.Pow(upper / 40,(double)i/(count-1))).ToArray();
        var precision = new SolverPrecisionOptions(k);
        var backend = new WindowsG3Backend();
        if (name == "D" && (diagnostic || count < 2 || k != 10)) throw new InvalidDataException("Use product admission for D.");
        bool service = k == 10 && count > 1 && args[4] == "on";
        var watch = Stopwatch.StartNew();
        string status;
        if (service)
        {
            var sweep = new SignatureSweepSpecification(lengths);
            var hash = EditorInputFingerprint.Compute(name,CaseOriginKind.Derived,steel,mesh,load,
                AnalysisType.SignatureCurve,sweep,null,precision,"Bench",null);
            var input = AnalysisInput.CreateSignatureSweep(name,CaseOriginKind.Derived,steel,mesh,load,sweep,precision,"Bench",hash);
            var response = new InternalFsmAnalysisService(backend).Run(input,null,default);
            status = response.ExecutionStatus + " " + string.Join(" ",response.Diagnostics.Select(x=>x.Code+" "+x.Reason));
        }
        else
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            using var session = backend.Open();
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
            status = "DiagnosticOnly";
            foreach (var a in lengths)
            {
                Probe.BeginPoint(a);
                var assembled = GlobalMatrixAssembler.Assemble(mesh,steel,load,LongitudinalExpansionSpec.ForHalfWavelength(a),
                    mesh.TopologyKind == SectionTopologyKind.ClosedSingleLoop ? AssemblyConstraintSpec.St170SingleTerm : null,
                    cancellationToken:deadline.Token);
                var system = assembled.Value!;
                Probe.Assembled(system.ReducedSystem.ReducedElasticStiffness.RowCount);
                var point = K2CertifiedPoint.Solve(system,a,precision,solver,deadline.Token);
                if (point.Value == null) { status = string.Join(" ",point.Diagnostics); break; }
                Probe.Finish(point.Value);
            }
        }
        watch.Stop();
        using var process = Process.GetCurrentProcess();
        File.WriteAllText(file, JsonSerializer.Serialize(new { name, count, k, diagnostic, service, mesh.ContentHash,
            order = 4*mesh.Nodes.Count, upper, Probe.Started, Probe.SolverCalls, Probe.HostNativeCalls, status, scanMs = watch.Elapsed.TotalMilliseconds,
            hostPeak = process.PeakWorkingSet64, points = Probe.Points }));
        return 0;
    }
}
