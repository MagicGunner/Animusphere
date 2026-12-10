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

internal static class GeneralCheck
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal)) return Program.Main(args);
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args[0] is "examples" or "reopen")
            return GeneralExamples.Run(args[1], args[2], args[0] == "reopen");
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        var steel = MaterialDefinition.CreateDefaultSteel();
        foreach (var line in File.ReadLines(args[0]).Skip(1))
        {
            string[] cells = line.Split(',');
            string id = cells[0], name = cells[2];
            double t = double.Parse(cells[3]), a = double.Parse(cells[4]);
            var definition = Section(cells, steel.Id);
            var mesh = SectionMeshBuilder.BuildMesh(definition).Value ?? throw new InvalidDataException(id);
            string file = Path.Combine(args[1], id + ".json");
            var problems = GeneralSectionDomain.CheckMesh(mesh, steel, new G3BudgetV1().MaxOrder);
            if (problems.Count > 0)
            {
                File.WriteAllText(file, JsonSerializer.Serialize(new { id, status="Rejected", problems, order=4L*mesh.Nodes.Count }));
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
                "near" => new(FsmLoadCase.CompressionBending,FsmLoadingPath.FixedAxialForce,x,1,double.Parse(cells[13]),null),
                "allTension" => new(FsmLoadCase.TensionBending,prop,x,1,-10*area,mx),
                "fixedPlus" or "fixedMinus" => new(kind,FsmLoadingPath.FixedAxialForce,x,1,sign*10*area,null),
                "propPlus" or "propMinus" => new(kind,prop,x,1,sign*10*area,20*mx),
                _ => throw new InvalidDataException(name)
            };
            var load = K2LoadingPreparation.Prepare(mesh,request).Value!;
            var lengths = a == 40 ? new[] { a, 10000d } : new[] { 40d, a };
            var input = AnalysisInput.CreateSignatureSweep(id, CaseOriginKind.Derived, steel, mesh, load.VariableLoading,
                new SignatureSweepSpecification(lengths), fixedAxialForceN: load.FixedAxialForceN);
            var diagnostics = GeneralSectionDomain.Check(input, new G3BudgetV1().MaxOrder);
            if (diagnostics.Count > 0) throw new InvalidDataException(JsonSerializer.Serialize(diagnostics));
            using var session = new WindowsG3Backend().Open();
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier,session.Budget);
            var timer = Stopwatch.StartNew();
            using var deadline = new CancellationTokenSource(SignatureScanPlanner.AdaptiveDeadline);
            AssembledSystemMatrices Assemble(LoadingDefinition loading) => GlobalMatrixAssembler.Assemble(mesh,steel,loading,
                LongitudinalExpansionSpec.ForHalfWavelength(a),mesh.TopologyKind == SectionTopologyKind.ClosedSingleLoop ? AssemblyConstraintSpec.St170SingleTerm : null,cancellationToken:deadline.Token).Value!;
            var system = Assemble(load.VariableLoading);
            var reduced = system.ReducedSystem;
            if (Math.Max(reduced.ReducedElasticSymmetry.RelativeFrobeniusAsymmetry,
                    reduced.ReducedGeometricSymmetry.RelativeFrobeniusAsymmetry) > input.Precision.SymmetryTolerance)
                throw new InvalidDataException("Original pencil symmetry: " + id);
            var preload = load.FixedAxialForceN is double n ? Assemble(K2LoadingPreparation.Axial(n)) : null;
            var point = K2CertifiedPoint.Solve(system,a,new(),solver,deadline.Token,preload);
            var r = system.ReducedSystem;
            var env = solver.LastEnvelope!;
            File.WriteAllText(file,JsonSerializer.Serialize(new { id,t,a,name,mesh.Nodes,mesh.Strips,mesh.ContentHash,AreaMm2=area,
                load.FixedAxialForceN,load.FixedStress,load.VariableStress,session.Budget,elapsedMs=timer.Elapsed.TotalMilliseconds,
                order=r.ReducedElasticStiffness.RowCount,storage=r.ReducedElasticStiffness.StorageOrder.ToString(),
                K=r.ReducedElasticStiffness.Values,G=r.ReducedGeometricStiffness.Values,F=preload?.ReducedSystem.ReducedGeometricStiffness.Values,
                publishedLeft=env.Certification.PublishedLeftVectorsColMajor, status=point.Value?.BucklingStatus.ToString() ?? point.Status.ToString(),Diagnostics=point.Value?.Diagnostics ?? point.Diagnostics,env,
                modes=point.Value?.Modes.Select(m=> new {m.ClusterId,m.LoadFactorLambda,m.RawEigenvector,m.CriticalAxialForceN,
                    m.CriticalMomentXMxNmm,m.CriticalMomentZMzNmm,m.NormalizedResidual}) },options));
        }
        return 0;
    }

    internal static SectionDefinition Section(string[] cells, string material)
    {
        string id = cells[0], shape = cells[1];
        double t = double.Parse(cells[3]), h = double.Parse(cells[5]), b = double.Parse(cells[6]);
        double lip = double.Parse(cells[7]), radius = double.Parse(cells[8]);
        int flat = int.Parse(cells[9]), corner = int.Parse(cells[10]);
        if (shape is "Z" or "Hat")
        {
            (double x, double z)[] vertices = shape == "Z"
                ? [(b,-h/2+lip),(b,-h/2),(0,-h/2),(0,h/2),(-b,h/2),(-b,h/2-lip)]
                : [(-b/2-lip,0),(-b/2,0),(-b/3,h),(b/3,h),(b/2,0),(b/2+lip,0)];
            var nodes = vertices.Select((p,i) => new SectionNode(1+i*flat,p.x,p.z)).ToArray();
            var plates = Enumerable.Range(0,nodes.Length-1).Select(i =>
                new SectionPlate(i+1,nodes[i].Id,nodes[i+1].Id,t+i*double.Parse(cells[14]),material,flat)).ToArray();
            return SectionDefinition.FromCustomPlates(id,shape,new(nodes,plates,SectionTopologyKind.Open));
        }
        PresetSectionParameters preset = shape switch
        {
            "C" or "CustomC" => new LippedChannelSectionParameters(h,b,lip,t,material,straightSubdivisions:flat),
            "ST170" or "CustomST" or "Square" when b == h => new RoundedCornerSquareTubeParameters(h,radius,t,material,
                straightSubdivisions:flat,cornerSubdivisions:corner),
            "Rect" => new RectangularTubeSectionParameters(b,h,t,material,radius,straightSubdivisions:flat,cornerSubdivisions:corner),
            _ => throw new InvalidDataException(shape)
        };
        int extra = int.Parse(cells[12]);
        if (extra > 0)
            preset = preset with { RegionSubdivisions = new Dictionary<string,int> { ["flat-top"] = flat + extra } };
        var section = SectionDefinition.FromPreset(id,shape,preset);
        if (shape is not ("CustomC" or "CustomST")) return section;
        var equivalent = SectionMeshBuilder.BuildMesh(section).Value!;
        return SectionDefinition.FromCustomMesh(id,shape,new(equivalent.Nodes,equivalent.Strips,equivalent.TopologyKind));
    }
}
