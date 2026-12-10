using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Cufsm.Section;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Animusphere.Experiments.G3;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class MeshInteractionCheck
{
    private static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    [STAThread]
    public static int Main(string[] args)
    {
        if (args[0] == "--worker") return Program.Main(args);
        var output = Directory.CreateDirectory(args[0]).FullName;
        if (args.Length == 3 && args[1] == "--ui") return MeshEditorCheck.Run(output, args[2]).GetAwaiter().GetResult();
        if (args.Length == 2 && args[1] == "--admission") return MeshAdmissionCheck.Run(output);
        if (args.Length == 2 && args[1] == "--gestures") return MeshGestureCheck.Run(output);
        if (args.Length == 2)
        {
            var services = new ServiceCollection();
            DesktopCompositionRoot.ConfigureServices(services);
            services.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
            using var provider = services.BuildServiceProvider();
            var editor = provider.GetRequiredService<DesktopEditorViewModel>();
            var workspace = provider.GetRequiredService<IActiveProjectWorkspace>();
            if (!workspace.OpenProjectAsync(args[1]).GetAwaiter().GetResult().IsSuccess || !workspace.HasCurrentUsableResult)
                throw new InvalidDataException("Legacy project reopen failed.");
            var input = editor.ValidateAndFreeze().FrozenSnapshot!.AnalysisInput!;
            File.WriteAllText(Path.Combine(output, "legacy.json"), JsonSerializer.Serialize(new { input.InputHash, input.Mesh.ContentHash }));
            if (input.InputHash != "f5bc3c3e5bd730fd6a4b65d4157a4e87f622b61eb5a5dfda90856da0b846e5e9" ||
                input.Mesh.ContentHash != "eba5eba5c4a9ae7dc6e9db7b609903624f079a8e0e04ba989b6bbb222c95ec11")
                throw new InvalidDataException("Legacy project identity changed.");
            return 0;
        }
        var steel = MaterialDefinition.CreateDefaultSteel();
        var limit = new G3BudgetV1().MaxOrder;
        var boundary = RoundedCornerSquareTubeParameters.CreateStandardSt170(40, steel.Id, 5, 10);
        var before = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170", "ST170", boundary)).Value!;
        var after = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170", "ST170", boundary with
        {
            RegionSubdivisions = new Dictionary<string, int> { ["flat-top"] = 6 }
        })).Value!;
        var original = SectionMeshBuilder.CountDegreesOfFreedom(before, [1]);
        var candidate = SectionMeshBuilder.CountDegreesOfFreedom(after, [1]);
        if (original.ReducedOrder != limit || candidate.ReducedOrder != limit + 4)
            throw new InvalidDataException("Frozen order boundary mismatch.");
        File.WriteAllText(Path.Combine(output, "budget.json"), JsonSerializer.Serialize(new
        {
            oldOrder = original.ReducedOrder, candidateOrder = candidate.ReducedOrder, limit
        }));
        foreach (int t in new[] { 2, 4, 6 })
        {
            var preset = RoundedCornerSquareTubeParameters.CreateStandardSt170(t * 10, steel.Id, 1, 2) with
            {
                RegionSubdivisions = new Dictionary<string, int> { ["flat-top"] = 2 }
            };
            var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170", "ST170", preset)).Value!;
            var properties = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;
            var load = K2LoadingPreparation.Prepare(mesh, new(FsmLoadCase.PureBending, FsmLoadingPath.Proportional,
                CoordinateAxis.SectionHorizontalX, 1, null, null)).Value!;
            using var session = new WindowsG3Backend().Open();
            var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
            using var deadline = new CancellationTokenSource(SignatureScanPlanner.AdaptiveDeadline);
            var scan = Stopwatch.StartNew();
            for (int i = 0; i <= 16; i++)
            {
                double a = 40 * Math.Pow(250, i / 16.0);
                var timer = Stopwatch.StartNew();
                var system = GlobalMatrixAssembler.Assemble(mesh, steel, load.VariableLoading,
                    LongitudinalExpansionSpec.ForHalfWavelength(a), AssemblyConstraintSpec.St170SingleTerm,
                    cancellationToken: deadline.Token).Value!;
                var point = K2CertifiedPoint.Solve(system, a, new(), solver, deadline.Token);
                var r = system.ReducedSystem;
                var env = solver.LastEnvelope!;
                File.WriteAllText(Path.Combine(output, $"mx-t{t}-s1-i{i}.json"), JsonSerializer.Serialize(new
                {
                    t, i, a, name = "mx", mesh.ContentHash, mesh.Nodes, mesh.Strips, properties.AreaMm2,
                    steel, load.FixedAxialForceN, load.FixedStress, load.VariableStress, session.Budget,
                    elapsedMs = timer.Elapsed.TotalMilliseconds, scanElapsedMs = scan.Elapsed.TotalMilliseconds,
                    order = r.ReducedElasticStiffness.RowCount, storage = r.ReducedElasticStiffness.StorageOrder.ToString(),
                    K = r.ReducedElasticStiffness.Values, G = r.ReducedGeometricStiffness.Values, F = (double[]?)null,
                    status = point.Value?.BucklingStatus.ToString() ?? point.Status.ToString(), point.Diagnostics,
                    modes = point.Value?.Modes.Select(m => new { m.ClusterId, m.LoadFactorLambda, m.RawEigenvector,
                        m.CriticalAxialForceN, m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm, m.NormalizedResidual }),
                    publishedLeft = env.Certification.PublishedLeftVectorsColMajor, env
                }, Json));
            }
        }
        return 0;
    }
}
