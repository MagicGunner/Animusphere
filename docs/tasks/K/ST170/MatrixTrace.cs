using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;

namespace Animusphere.Desktop.Bootstrap;

internal static class St170MatrixTrace
{
    public static int Run(string output, string history)
    {
        foreach (string file in Directory.EnumerateFiles(history,"*-i*.json").Order())
        {
            string id=Path.GetFileNameWithoutExtension(file);
            if (!(id.StartsWith("axial-") || id.StartsWith("fixed1-") || id.StartsWith("fixed-1-"))) continue;
            using var doc=JsonDocument.Parse(File.ReadAllText(file));
            var d=doc.RootElement;
            if (id.StartsWith("axial-") && d.GetProperty("status").GetString()!="Uncertified") continue;
            int t=d.GetProperty("t").GetInt32(), density=d.GetProperty("density").GetInt32();
            var steel=MaterialDefinition.CreateDefaultSteel();
            var mesh=SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170","ST170",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(10*t,steel.Id,density,2*density))).Value!;
            double a=d.GetProperty("a").GetDouble();
            bool fixedLoad=!id.StartsWith("axial-");
            var loading=fixedLoad ? K2LoadingPreparation.Axial(d.GetProperty("FixedAxialForceN").GetDouble()) :
                K2LoadingPreparation.Prepare(mesh,new(FsmLoadCase.PureCompression,FsmLoadingPath.Proportional,null,0,null,null)).Value!.VariableLoading;
            var snapshots=new List<DebugMatrixSnapshot>();
            var result=GlobalMatrixAssembler.Assemble(mesh,steel,loading,LongitudinalExpansionSpec.ForHalfWavelength(a),
                new(emitElementDebugSnapshots:true),snapshots.Add).Value!;
            var r=result.ReducedSystem;
            if (!r.ReducedElasticStiffness.Values.Span.SequenceEqual(d.GetProperty("K").Deserialize<double[]>()) ||
                !r.ReducedGeometricStiffness.Values.Span.SequenceEqual(d.GetProperty(fixedLoad?"F":"G").Deserialize<double[]>()))
                throw new InvalidDataException("Historical point buffer mismatch at "+id);
            File.WriteAllText(Path.Combine(output,id+".json"),JsonSerializer.Serialize(snapshots));
        }
        return 0;
    }
}