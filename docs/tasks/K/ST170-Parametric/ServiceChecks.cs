using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Animusphere.Desktop.Editor;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170ParametricServiceChecks
{
    public static void Run(string folder, double criticalN)
    {
        var service = new InternalFsmAnalysisService(new WindowsG3Backend());
        var steel = MaterialDefinition.CreateDefaultSteel();
        var preset = new RoundedCornerSquareTubeParameters(170,40,3.14159,steel.Id,straightSubdivisions:1,cornerSubdivisions:2);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170","ST170",preset)).Value!;
        var p = new SolverPrecisionOptions();
        double area = SectionPropertiesCalculator.ComputeProperties(mesh).Value!.AreaMm2;
        var pure = K2LoadingPreparation.Prepare(mesh,new(FsmLoadCase.PureBending,FsmLoadingPath.Proportional,
            CoordinateAxis.SectionHorizontalX,1,null,null)).Value!;
        double moment = pure.VariableStress.ReferenceMomentXMxNmm;

        AnalysisInput Input(double[] lengths,double n=0,double mx=1,double? fixedN=null,string? forged=null)
        {
            var load=LoadingDefinition.FromCentroidalResultants("review",new(n,mx*moment,0),"centroidal");
            var sweep=new SignatureSweepSpecification(lengths);
            var hash=EditorInputFingerprint.Compute("review",CaseOriginKind.Derived,steel,mesh,load,
                AnalysisType.SignatureCurve,sweep,null,p,"ST170",fixedN);
            return AnalysisInput.CreateSignatureSweep("review",CaseOriginKind.Derived,steel,mesh,load,sweep,p,"ST170",forged??hash,fixedN);
        }

        var invalid=new List<object>();
        foreach (double[] lengths in new double[][] { [40],[40,40],[83,40],[39.99,40],[40,10000.01],
            [40,double.NaN],[40,double.PositiveInfinity],[40,double.NegativeInfinity],Enumerable.Range(40,61).Select(x=>(double)x).ToArray() })
        {
            try
            {
                var d=service.EvaluateAdmission(Input(lengths));
                if(d.IsAllowed) throw new InvalidDataException("Unqualified sweep admitted");
                invalid.Add(new {count=lengths.Length,d.Diagnostics});
            }
            catch(ArgumentOutOfRangeException ex) { invalid.Add(new {count=lengths.Length,reason=ex.Message}); }
        }
        foreach (var bad in new[] { Input([40,10000],mx:-1),Input([40,10000],forged:"stale") })
        {
            var d=service.EvaluateAdmission(bad);
            if(d.IsAllowed) throw new InvalidDataException("Invalid identity or sign admitted");
            invalid.Add(d.Diagnostics);
        }
        File.WriteAllText(Path.Combine(folder,"refusals.json"),JsonSerializer.Serialize(invalid));
        double[] span=[40,83.125,113.375,667,9999,10000];
        var probes=new[] {
            ("axial",Input([40,10000],area,0)),("bend",Input(span)),("fixedZero",Input(span,fixedN:0)),
            ("fixedPlus",Input(span,fixedN:10*area)),("fixedMinus",Input(span,fixedN:-10*area)),
            ("propPlus",Input(span,10*area,20)),("propMinus",Input(span,-10*area,20)),
            ("propScaled",Input(span,30*area,60)),("allTension",Input(span,-10*area,1)),
            ("below",Input([40,83.125],fixedN:.8*criticalN)),("near",Input([40,83.125],fixedN:criticalN)),
            ("above",Input([40,83.125],fixedN:1.2*criticalN)) };
        foreach(var (id,input) in probes)
        {
            var clock=Stopwatch.StartNew();
            var response=service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            var result=response.Result ?? throw new InvalidDataException(id+string.Join(" ",response.Diagnostics));
            if(result.Points.Count!=input.SignatureSweep!.HalfWavelengthsMm.Count)
                throw new InvalidDataException("Incomplete sweep "+id);
            var points=result.Points.Select(point=>new {point.LengthMm,status=point.BucklingStatus.ToString(),point.Diagnostics,
                modes=point.Modes.Select(m=>new {m.ClusterId,m.LoadFactorLambda,m.CriticalAxialForceN,m.CriticalMomentXMxNmm})});
            File.WriteAllText(Path.Combine(folder,id+".json"),JsonSerializer.Serialize(new {id,wallMs=clock.Elapsed.TotalMilliseconds,
                status=response.ExecutionStatus.ToString(),input.InputHash,points}));
        }
    }
}
