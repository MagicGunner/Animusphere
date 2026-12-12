using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Cufsm.Section;
using Animusphere.Desktop.Workspace;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

// Compiled only into the isolated review host. Workers use the product entry point.
internal static class Actual
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is not ["--reference", string folder]) return Program.Main(args);
        var steel = MaterialDefinition.CreateDefaultSteel();
        using var session = new WindowsG3Backend().Open();
        var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
        var loading = new FsmLoadingRequest(FsmLoadCase.PureCompression, FsmLoadingPath.Proportional, null, 0, null, null);
        foreach (var line in File.ReadLines(Path.Combine(folder, "cases.csv")).Skip(1))
        {
            var fields = line.Split(',');
            string id = fields[0], name = fields[1];
            var a = double.Parse(fields[2], CultureInfo.InvariantCulture);
            PresetSectionParameters preset = name switch
            {
                "A" => new LippedChannelSectionParameters(121, 81, 15.5, 1, steel.Id, 0, 4, 0),
                "B" => new RoundedCornerSquareTubeParameters(170, 40, 4, steel.Id, straightSubdivisions: 4, cornerSubdivisions: 8),
                _ => throw new InvalidDataException(name)
            };
            var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(name, name, preset)).Value!;
            var props = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;
            var load = K2LoadingPreparation.Prepare(mesh, loading).Value!;
            using var deadline = new CancellationTokenSource(SignatureScanPlanner.AdaptiveDeadline);
            var system = GlobalMatrixAssembler.Assemble(mesh, steel, load.VariableLoading,
                LongitudinalExpansionSpec.ForHalfWavelength(a), name == "B" ? AssemblyConstraintSpec.St170SingleTerm : null,
                cancellationToken: deadline.Token).Value!;
            var result = K2CertifiedPoint.Solve(system, a, new(), solver, deadline.Token);
            var r = system.ReducedSystem;
            var c = solver.LastEnvelope!.Certification;
            File.WriteAllText(Path.Combine(folder, id + ".json"), JsonSerializer.Serialize(new
            {
                id, a, mesh.Nodes, mesh.Strips, mesh.ContentHash, props.AreaMm2, props.IxxMm4, props.IzzMm4, props.IxzMm4,
                props.CentroidXMm, props.CentroidZMm, load.VariableStress, c.RequestedCount, c.PublishedLeftVectorsColMajor,
                status = result.Value?.BucklingStatus.ToString() ?? result.Status.ToString(), result.Diagnostics,
                storage = r.ReducedElasticStiffness.StorageOrder.ToString(),
                K = r.ReducedElasticStiffness.Values, G = r.ReducedGeometricStiffness.Values,
                modes = result.Value?.Modes.Select(m => new
                {
                    m.ClusterId, m.LoadFactorLambda, m.RawEigenvector, m.CriticalAxialForceN, m.NormalizedResidual
                })
            }));
        }
        return 0;
    }
}
