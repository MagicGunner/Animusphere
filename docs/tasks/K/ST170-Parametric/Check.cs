using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Cufsm.Section;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170ParametricCheck
{
    private static readonly string[] Regions = ["flat-bottom","corner-bottom-right","flat-right","corner-top-right",
        "flat-top","corner-top-left","flat-left","corner-bottom-left"];

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal)) return Program.Main(args);
        if (args[0] == "service")
        {
            St170ParametricServiceChecks.Run(args[1],double.Parse(args[2],CultureInfo.InvariantCulture));
            return 0;
        }
        if (args[0] == "stages")
        {
            St170ParametricStageCheck.Run(args[1],args[2]);
            return 0;
        }
        if (args[0] is "editor" or "reopen") return St170ParametricEditorCheck.Run(args[1], args[0]=="reopen");
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        var steel = MaterialDefinition.CreateDefaultSteel();
        foreach (var line in File.ReadLines(args[0]).Skip(1))
        {
            var cells = line.Split(',');
            if (cells[1] != args[2]) continue;
            string id = cells[0], name = cells[2];
            double t = double.Parse(cells[3],CultureInfo.InvariantCulture);
            double a = double.Parse(cells[4],CultureInfo.InvariantCulture);
            var counts = Regions.Zip(cells.Skip(5), (key,value) => (key,count:int.Parse(value)))
                .ToDictionary(pair => pair.key, pair => pair.count);
            var preset = new RoundedCornerSquareTubeParameters(170,40,t,steel.Id) { RegionSubdivisions = counts };
            var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170","ST170",preset)).Value!;
            int maxOrder = new G3BudgetV1().MaxOrder;
            bool allowed = St170ParametricMesh.Matches(mesh,steel.Id,maxOrder);
            string file = Path.Combine(args[1],id+".json");
            if (!allowed)
            {
                File.WriteAllText(file,JsonSerializer.Serialize(new { id,status="MeshRejected",order=4*mesh.Nodes.Count }));
                continue;
            }
            var x = CoordinateAxis.SectionHorizontalX;
            var prop = FsmLoadingPath.Proportional;
            var bend = new FsmLoadingRequest(FsmLoadCase.PureBending,prop,x,1,null,null);
            double mx = K2LoadingPreparation.Prepare(mesh,bend).Value!.VariableStress.ReferenceMomentXMxNmm;
            double area = SectionPropertiesCalculator.ComputeProperties(mesh).Value!.AreaMm2;
            int sign = name.EndsWith("Minus",StringComparison.Ordinal) ? -1 : 1;
            var kind = sign > 0 ? FsmLoadCase.CompressionBending : FsmLoadCase.TensionBending;
            var request = name switch
            {
                "mx" => bend,
                "axial" => new(FsmLoadCase.PureCompression,prop,null,0,null,null),
                "fixedPlus" or "fixedMinus" => new(kind,FsmLoadingPath.FixedAxialForce,x,1,sign*10*area,null),
                "propPlus" or "propMinus" => new(kind,prop,x,1,sign*10*area,20*mx),
                _ => throw new InvalidDataException(name)
            };
            var load = K2LoadingPreparation.Prepare(mesh,request).Value!;
            using var session = new WindowsG3Backend().Open();
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier,session.Budget);
            var timer = Stopwatch.StartNew();
            using var deadline = new CancellationTokenSource(SignatureScanPlanner.AdaptiveDeadline);
            AssembledSystemMatrices Assemble(LoadingDefinition loading) => GlobalMatrixAssembler.Assemble(mesh,steel,loading,
                LongitudinalExpansionSpec.ForHalfWavelength(a),AssemblyConstraintSpec.St170SingleTerm,cancellationToken:deadline.Token).Value!;
            var system = Assemble(load.VariableLoading);
            var preload = load.FixedAxialForceN is double n ? Assemble(K2LoadingPreparation.Axial(n)) : null;
            var point = K2CertifiedPoint.Solve(system,a,new(),solver,deadline.Token,preload);
            var r = system.ReducedSystem;
            var env = solver.LastEnvelope!;
            File.WriteAllText(file,JsonSerializer.Serialize(new { id,t,a,name,mesh.Nodes,mesh.Strips,mesh.ContentHash,AreaMm2=area,
                load.FixedAxialForceN,load.FixedStress,load.VariableStress,session.Budget,elapsedMs=timer.Elapsed.TotalMilliseconds,
                order=r.ReducedElasticStiffness.RowCount,storage=r.ReducedElasticStiffness.StorageOrder.ToString(),
                K=r.ReducedElasticStiffness.Values,G=r.ReducedGeometricStiffness.Values,F=preload?.ReducedSystem.ReducedGeometricStiffness.Values,
                publishedLeft=env.Certification.PublishedLeftVectorsColMajor, status=point.Value?.BucklingStatus.ToString() ?? point.Status.ToString(),point.Diagnostics,env,
                modes=point.Value?.Modes.Select(m=> new {m.ClusterId,m.LoadFactorLambda,m.RawEigenvector,m.CriticalAxialForceN,
                    m.CriticalMomentXMxNmm,m.CriticalMomentZMzNmm,m.NormalizedResidual}) },options));
        }
        return 0;
    }
}
