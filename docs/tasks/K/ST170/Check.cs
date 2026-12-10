using System.Diagnostics;
using System.Globalization;
using Animusphere.Desktop.Editor;
using Animusphere.Experiments.G3;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Section;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170Check
{
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--worker") return Program.Main(args);
        if (args.Length < 2 || args[1] is not ("mesh-minimum" or "prefix-replay" or "matrix-trace" or "fixed-thickness" or "stages" or "trace" or "fine" or "pure" or "mixed" or "initial" or "guards" or "editor" or "reopen" or "witness"))
            throw new ArgumentException("Expected output directory and pure, mixed, initial or guards.");
        var output = Directory.CreateDirectory(args[0]).FullName;
        if (args[1] == "prefix-replay") return St170PreloadCheck.ReplayPrefixes(output,args[2],args[3]);
        if (args[1] == "matrix-trace") return St170MatrixTrace.Run(output,args[2]);
        if (args[1] == "stages") return St170PreloadCheck.Run(output,args[2]);
        var steel = MaterialDefinition.CreateDefaultSteel();
        if (args[1] is "editor" or "reopen") return St170EditorCheck.Run(output, args[1] == "reopen");
        if (args[1] == "guards") return Guards(output, steel);
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        foreach (int density in args[1] switch { "fine" => new[] { 4, 5 }, "mesh-minimum" => new[] { 4 }, _ => new[] { 1, 2, 3 } })
        foreach (int t in new[] { 2, 4, 6 })
        {
            var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170", "ST170",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(t * 10, steel.Id, density, 2*density))).Value!;
            var properties = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;
            var prop = FsmLoadingPath.Proportional;
            var x = CoordinateAxis.SectionHorizontalX;
            var bend = new FsmLoadingRequest(FsmLoadCase.PureBending, prop, x, 1, null, null);
            var mx = K2LoadingPreparation.Prepare(mesh, bend).Value!.VariableStress.ReferenceMomentXMxNmm;
            double n = 10 * properties.AreaMm2;
            var cases = new List<(string Name, FsmLoadingRequest Request)>();
            if (args[1] == "mesh-minimum") cases.Add(("mx",bend));
            if (args[1] is "pure" or "fine" or "trace")
            {
                cases.Add(("axial",new(FsmLoadCase.PureCompression,prop,null,0,null,null)));
                cases.Add(("mx",bend));
            }
            if (args[1] is ("mixed" or "trace") && density == 1 && t == 4)
            {
                cases.Add(("reverse",new(FsmLoadCase.PureBending,prop,x,-1,null,null)));
                foreach (int sign in new[] { 1, -1 })
                {
                    var kind = sign > 0 ? FsmLoadCase.CompressionBending : FsmLoadCase.TensionBending;
                    cases.Add(("fixed"+sign,new(kind,FsmLoadingPath.FixedAxialForce,x,1,sign*n,null)));
                    cases.Add(("prop"+sign,new(kind,prop,x,1,sign*n,20*mx)));
                }
                cases.Add(("scaled",new(FsmLoadCase.CompressionBending,prop,x,1,3*n,60*mx)));
                cases.Add(("fixedZero",new(FsmLoadCase.CompressionBending,FsmLoadingPath.FixedAxialForce,x,1,0,null)));
                cases.Add(("allTension",new(FsmLoadCase.TensionBending,prop,x,1,-n,mx)));
            }
            if (args[1] == "fixed-thickness" && density == 1 && t != 4)
            {
                cases.Add(("fixed1",new(FsmLoadCase.CompressionBending,FsmLoadingPath.FixedAxialForce,x,1,n,null)));
                cases.Add(("fixed-1",new(FsmLoadCase.TensionBending,FsmLoadingPath.FixedAxialForce,x,1,-n,null)));
            }
            if (args[1] == "witness" && density == 1 && t == 4)
                ScalingWitness(output,mesh,steel,n,mx);
            if (args[1] == "initial" && density == 1 && t == 2)
            {
                // Independent CUFSM critical axial resultant at 40 mm (supplied by replay).
                double critical = double.Parse(args[2], CultureInfo.InvariantCulture);
                foreach (var (name, scale) in new[] { ("near",1.0), ("above",1.2), ("below",0.8) })
                    cases.Add((name,new(FsmLoadCase.CompressionBending,FsmLoadingPath.FixedAxialForce,x,1,scale*critical,null)));
            }
            foreach (var (name, request) in cases)
            {
                var load = K2LoadingPreparation.Prepare(mesh, request).Value!;
                using var session = new WindowsG3Backend().Open();
                var scanTimer = Stopwatch.StartNew();
                using var deadline = new CancellationTokenSource(SignatureScanPlanner.AdaptiveDeadline);
                var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier,session.Budget);
                // Nested logarithmic grids. Start with the short, intermediate and long witnesses.
                foreach (int i in new[]{0,8,16,4,12,2,6,10,14,1,3,5,7,9,11,13,15})
                {
                    if (args[1] == "mesh-minimum" && i != (t == 2 ? 2 : 3)) continue;
                    if (args[1] == "trace" && (t != 4 || density != 1 ||
                        !(name == "axial" && i == 0 || name is ("fixed1" or "fixed-1") && i <= 1))) continue;
                    if (args[1] == "initial" && i != 0) continue;
                    double a = i == 16 ? 10000 : 40*Math.Pow(250,i/16.0);
                    var timer = Stopwatch.StartNew();
                    string path = Path.Combine(output,$"{name}-t{t}-s{density}-i{i}.json");
                    if (deadline.IsCancellationRequested)
                    {
                        File.WriteAllText(path, JsonSerializer.Serialize(new { t,density,name,i,a,status="ScanDeadline" }));
                        continue;
                    }
                    var token = deadline.Token;
                    var snapshots = new List<DebugMatrixSnapshot>();
                    bool trace = args[1] == "trace";
                    AssembledSystemMatrices Assemble(LoadingDefinition loading) => GlobalMatrixAssembler.Assemble(
                        mesh,steel,loading,LongitudinalExpansionSpec.ForHalfWavelength(a),trace ? new(emitElementDebugSnapshots:true) : AssemblyConstraintSpec.St170SingleTerm,trace ? snapshots.Add : null,token).Value!;
                    try
                    {
                        var system = Assemble(load.VariableLoading);
                        var fixedSystem = load.FixedAxialForceN is double f ? Assemble(K2LoadingPreparation.Axial(f)) : null;
                        var point = K2CertifiedPoint.Solve(system,a,new SolverPrecisionOptions(),solver,token,fixedSystem);
                        if (trace)
                            File.WriteAllText(path + ".trace", JsonSerializer.Serialize(snapshots,options));
                        var r = system.ReducedSystem;
                        var env = solver.LastEnvelope!;
                        File.WriteAllText(path,JsonSerializer.Serialize(new { t,density,name,i,a,mesh.Nodes,mesh.Strips,
                            properties.AreaMm2,steel,load.FixedAxialForceN,load.FixedStress,load.VariableStress,session.Budget,elapsedMs=timer.Elapsed.TotalMilliseconds,scanElapsedMs=scanTimer.Elapsed.TotalMilliseconds,
                            order=r.ReducedElasticStiffness.RowCount,storage=r.ReducedElasticStiffness.StorageOrder.ToString(),
                            K=r.ReducedElasticStiffness.Values,G=r.ReducedGeometricStiffness.Values,
                            F=fixedSystem?.ReducedSystem.ReducedGeometricStiffness.Values,
                            publishedLeft=env.Certification.PublishedLeftVectorsColMajor,
                            status=point.Value?.BucklingStatus.ToString() ?? point.Status.ToString(),
                            diagnostics=point.Diagnostics,pointDiagnostics=point.Value?.Diagnostics,modes=point.Value?.Modes.Select(m=>new {m.ClusterId,m.LoadFactorLambda,m.RawEigenvector,m.CriticalAxialForceN,m.CriticalMomentXMxNmm,m.CriticalMomentZMzNmm,m.NormalizedResidual}),env },options));
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        File.WriteAllText(path,JsonSerializer.Serialize(new { t,density,name,i,a,status="ScanDeadline" }));
                    }
                }
            }
        }
        return 0;
    }
    private static void ScalingWitness(string output, SectionMesh mesh, MaterialDefinition steel, double n, double mx)
    {
        double a = 40*Math.Pow(250,1/16.0);
        AssembledSystemMatrices Assemble(LoadingDefinition loading) => GlobalMatrixAssembler.Assemble(mesh,steel,loading,
            LongitudinalExpansionSpec.ForHalfWavelength(a),AssemblyConstraintSpec.St170SingleTerm).Value!;
        using var session = new WindowsG3Backend().Open();
        var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier,session.Budget);
        var preload = Assemble(K2LoadingPreparation.Axial(n));
        var variable = Assemble(LoadingDefinition.FromCentroidalResultants("bend",new(0,mx,0),"ST170"));
        var scaled = Assemble(LoadingDefinition.FromCentroidalResultants("scaled",new(0,3*mx,0),"ST170"));
        var first = K2CertifiedPoint.Solve(variable,a,new(),solver,default,preload).Value!;
        var second = K2CertifiedPoint.Solve(scaled,a,new(),solver,default,preload).Value!;
        if(first.Modes.Count<10 || first.Modes.Count!=second.Modes.Count || first.Modes.Zip(second.Modes).Any(pair =>
            pair.First.CriticalAxialForceN!=n || pair.Second.CriticalAxialForceN!=n ||
            Math.Abs(pair.First.CriticalMomentXMxNmm / pair.Second.CriticalMomentXMxNmm-1)>1e-6))
            throw new InvalidDataException("Fixed N0 reference moment scaling failed");
        // Exact analytical component check, separate from the near-critical ST170 experiment.
        int order=variable.ReducedSystem.ReducedElasticStiffness.RowCount;
        var diagonal=new double[order*order];
        for(int j=0;j<order;j++) diagonal[j*(order+1)]=j+1;
        var identity=Animusphere.Cufsm.Elements.DenseMatrixBuffer.Create(order,order,diagonal);
        var exact=variable with {ReducedSystem=variable.ReducedSystem with {ReducedElasticStiffness=identity, ReducedGeometricStiffness=identity}};
        var critical=K2CertifiedPoint.Solve(exact,a,new(),solver,default,exact).Value!;
        if(critical.BucklingStatus!=FsmBucklingPointStatus.InitialCritical || critical.Modes.Count!=0)
            throw new InvalidDataException("Analytical critical state was not preserved");
        // K/F on the leading two coordinates has exact multipliers 1 and 3.
        // Capture the frozen enclosure at 1 on a coupled (non-diagonal) fixture.
        var coupledK = (double[])diagonal.Clone();
        coupledK[0] = coupledK[order+1] = 2;
        coupledK[order] = coupledK[1] = 1;
        var unitF = new double[order*order];
        for (int j=0; j<order; j++) unitF[j*(order+1)]=1;
        var coupled = exact with {ReducedSystem=exact.ReducedSystem with {
            ReducedElasticStiffness=Animusphere.Cufsm.Elements.DenseMatrixBuffer.Create(order,order,coupledK),
            ReducedGeometricStiffness=Animusphere.Cufsm.Elements.DenseMatrixBuffer.Create(order,order,unitF)}};
        var boundary=K2CertifiedPoint.Solve(coupled,a,new(),solver,default,coupled).Value!;
        if (boundary.Modes.Count!=0 || boundary.BucklingStatus is not
            (FsmBucklingPointStatus.InitialCritical or FsmBucklingPointStatus.InitialIndeterminate))
            throw new InvalidDataException("Coupled critical preload must not publish modes");
        File.WriteAllText(Path.Combine(output,"coupled-boundary.json"),JsonSerializer.Serialize(new {
            coupledK,unitF,status=boundary.BucklingStatus.ToString(),boundary.Diagnostics,
            solver.LastEnvelope },new JsonSerializerOptions { NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals }));
        File.WriteAllText(Path.Combine(output,"witness.json"),JsonSerializer.Serialize(new {
            a,n,mx,scale=3,first=first.Modes.Select(m=>m.CriticalMomentXMxNmm),
            second=second.Modes.Select(m=>m.CriticalMomentXMxNmm),analytic=critical.BucklingStatus.ToString() }));
    }

    private static int Guards(string output, MaterialDefinition steel)
    {
        var service = new InternalFsmAnalysisService(new WindowsG3Backend());
        var sweep = new SignatureSweepSpecification([40,100]);
        foreach (int d in new[]{1,6,8})
        {
            var template = RoundedCornerSquareTubeParameters.CreateStandardSt170(40,steel.Id,d,d==6 ? 12 : d==8 ? 8 : 2);
            var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170","ST170",template)).Value!;
            var p = new SolverPrecisionOptions();
            var loading = service.PrepareLoading(mesh,new(FsmLoadCase.PureCompression,FsmLoadingPath.Proportional,null,0,null,null)).Value!.VariableLoading;
            var hash = EditorInputFingerprint.Compute("guards",CaseOriginKind.Derived,steel,mesh,loading,AnalysisType.SignatureCurve,sweep,null,p,"ST170",null);
            var input = AnalysisInput.CreateSignatureSweep("guards",CaseOriginKind.Derived,steel,mesh,loading,sweep,p,"ST170",hash,null);
            var denied = service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            var cancelled = service.RunSingleAnalysisAsync(input,cancellationToken:new CancellationToken(true)).GetAwaiter().GetResult();
            if (denied.Result is not null || !denied.Diagnostics.Any(diagnostic => diagnostic.Code == "K2.NotSupported" &&
                diagnostic.Reason.Contains(d==8 ? "256" : d==6 ? "288" : "closed", StringComparison.OrdinalIgnoreCase)) ||
                cancelled.ExecutionStatus != ExecutionStatus.Cancelled || cancelled.Result is not null)
                throw new InvalidDataException("Unexpected desktop admission or cancellation outcome.");
            File.WriteAllText(Path.Combine(output,$"guard-{d}.json"),JsonSerializer.Serialize(new { mesh.Nodes.Count,denied.Diagnostics,cancelled=cancelled.Diagnostics }));
        }
        return 0;
    }
}
