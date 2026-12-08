using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;
using Animusphere.Experiments.G3;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

/// <summary>Windows host verification for the three signed K2 fixtures.</summary>
internal static partial class K2CoreCheck
{
    private static readonly int[] Lengths = [60, 100, 300, 600, 1200, 3000, 6000];
    internal static int Run(string output, bool parameterized = false)
    {
        Directory.CreateDirectory(output);
        try { return parameterized ? CheckParameterized(output) : Check(output); }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), e.ToString());
            return 2;
        }
    }

    private static int Check(string output)
    {
        using var services = DesktopCompositionRoot.BuildServiceProvider();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        var backend = services.GetRequiredService<WindowsG3Backend>();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var production = services.GetRequiredService<IFsmAnalysisService>();
        var coordinator = services.GetRequiredService<K2InternalAnalysisViewModel>();
        Require(service is InternalFsmAnalysisService && coordinator.IsServiceRegistered &&
            ReferenceEquals(service, services.GetRequiredService<IInternalFsmAnalysisService>()) &&
            production is LockedFsmAnalysisService, "Real singleton K2 service and separate production lock");
        Write("desktop-services", new { internalService = service.GetType().FullName,
            editorCoordinator = coordinator.GetType().FullName, productionService = production.GetType().FullName });
        var steel = MaterialDefinition.CreateDefaultSteel();
        bool passed = true;
        // CUFSM modelData.m node order and directed edges; nonsequential external IDs exercise DofMap.
        double[] x = [80,80,60,40,20,0,0,0,0,0,0,0,20,40,60,80,80];
        double[] z = [15,0,0,0,0,0,20,40,60,80,100,120,120,120,120,120,105];
        var nodes = x.Select((v,i) => new SectionNode(101 + 7*i, v, z[i])).ToArray();
        var strips = Enumerable.Range(0,16).Select(i => new SectionStrip(51+i, nodes[i].Id, nodes[i+1].Id, 1, steel.Id,"plate")).ToArray();
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromCustomMesh("upstream", "CUFSM original",
            new(nodes, strips, SectionTopologyKind.Open))).Value!;
        var loading = LoadingDefinition.FromCentroidalResultants("axial", CentroidalLoadingInput.FromGeometricAxes(310,0,0),"K2 fixture");
        var original = AnalysisInput.CreateSignatureSweep("upstream", CaseOriginKind.Official, steel, mesh, loading,
            new(Lengths.Select(a => (double)a).ToArray()));
        Require(service.EvaluateAdmission(original).Code == "K2.NotSupported", "Custom mesh admission");
        foreach (int a in Lengths)
        {
            var system = Assemble(original, a);
            using var session = backend.Open();
            var point = K2CertifiedPoint.Solve(system, a, original.Precision, new(session.Certifier, session.Budget), default);
            Record(output, "upstream", original, a, system, point.Value, point.Diagnostics);
            passed &= point.IsSuccess;
        }

        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        CheckBoundaryCluster(Assemble(original, 60), backend, output);
        editor.SwitchToOpenPresetCommand.Execute(null);
        editor.Section.SelectedPreset = PresetSectionKind.LippedChannel;
        editor.Section.PrimaryHeightOrSideText = "121";
        editor.Section.SecondaryWidthText = "81";
        editor.Section.LipLengthText = "15.5";
        editor.Section.CornerRadiusText = "0";
        editor.Section.StraightSubdivisionsText = "3";
        editor.AnalysisMode.SelectedAnalysisType = AnalysisType.SignatureCurve;
        editor.Loading.ForceUnit = ForceDisplayUnit.Newton;
        editor.Loading.MomentXText = editor.Loading.MomentZText = "0";
        foreach (double t in new[] { 1.0, 1.25 })
        {
            string name = t == 1 ? "editor100" : "editor125";
            editor.Section.ThicknessText = t.ToString(CultureInfo.InvariantCulture);
            editor.Loading.AxialForceText = (t * (121-t+2*(81-t)+2*(15.5-t/2))).ToString("R",CultureInfo.InvariantCulture);
            editor.AnalysisMode.HalfWavelengthsText = string.Join(", ", Lengths);
            var input = Freeze(editor);
            var admission = service.EvaluateAdmission(input);
            Require(admission.IsAllowed, $"{admission.Code} {admission.Reason}");
            Require(!production.EvaluateAdmission(AnalysisInvocationOrigin.DirectServiceCall, input).IsAllowed, "Public lock");
            using var cancel = new CancellationTokenSource();
            var cancellation = service.RunSingleAnalysisAsync(input, new CallbackProgress(_ => cancel.Cancel()), cancel.Token).GetAwaiter().GetResult();
            Require(cancellation.ExecutionStatus == ExecutionStatus.Cancelled && cancellation.Result is null, "Cancellation");
            editor.AnalysisMode.NormalizedResidualToleranceText = "1e-30";
            var strict = service.RunSingleAnalysisAsync(Freeze(editor)).GetAwaiter().GetResult();
            Require(strict.ExecutionStatus == ExecutionStatus.Failed && strict.Result is null &&
                strict.Diagnostics.Any(d => d.Reason.Contains("residual", StringComparison.OrdinalIgnoreCase)),
                "Unmet input residual tolerance must fail without a result");
            editor.AnalysisMode.NormalizedResidualToleranceText = "1e-8";
            var operation = workspace.BeginAsyncOperation("K2 verification");
            var progress = new List<AnalysisProgressReport>();
            var response = service.RunSingleAnalysisAsync(input, new CallbackProgress(progress.Add)).GetAwaiter().GetResult();
            Write(name + "-scan", new { input.InputHash, input.Mesh.ContentHash, status=response.ExecutionStatus.ToString(),
                provenance=response.SourceKind.ToString(), response.Diagnostics, strictToleranceFailure=strict.Diagnostics, cancellation=cancellation.ExecutionStatus.ToString(), progress });
            if (response.IsSuccess)
            {
                var published = workspace.TryPublishInternalResult(operation, input, response);
                Require(published.Value is not null, "Workspace publication: " + string.Join(" | ", published.Diagnostics));
                var descriptor = published.Value!;
                var mode = response.Result!.Points[1].Modes[1];
                var provenance = descriptor.Provenance;
                var key = new ModeSelectionKey(provenance.SourceKind, provenance.DatasetId, provenance.ModelId,
                    provenance.ResultDigestSha256, LengthParameterKind.HalfWavelength, 1, 2,
                    mode.ClusterId.ToString(CultureInfo.InvariantCulture), workspace.EditVersion);
                Require(workspace.TrySelectMode(key).IsSuccess &&
                    ReferenceEquals(workspace.TryResolveSelectedEigenpair().Value?.Mode, mode), "Resolved original eigenpair");
                Require(!workspace.TryPublishInternalResult(operation, input, response).IsSuccess, "Obsolete operation");
                var stale = workspace.BeginAsyncOperation("old thickness");
                editor.Section.ThicknessText = t == 1 ? "1.25" : "1";
                Require(!workspace.TryPublishInternalResult(stale, input, response).IsSuccess && !workspace.HasCurrentUsableResult,
                    "Late result after thickness edit");
                editor.Section.ThicknessText = t.ToString(CultureInfo.InvariantCulture);
                var changed = workspace.BeginAsyncOperation("wrong hash");
                var wrongHash = response with {Result=response.Result with {Manifest=response.Result.Manifest with {MeshHash="invalid"}}};
                Require(!workspace.TryPublishInternalResult(changed, input, wrongHash).IsSuccess, "Mesh identity guard");
                Write(name + "-workspace", new { published=true, selectedLengthIndex=1, selectedMode=2,
                    sameModeObject=true, staleOperationRejected=true, staleEditRejected=true, wrongHashRejected=true });
            }
            passed &= response.IsSuccess;
            for (int i = 0; i < Lengths.Length; i++)
            {
                int a = Lengths[i];
                var point = response.Result?.Points[i];
                IReadOnlyList<Diagnostic> diagnostics = response.Diagnostics;
                if (!response.IsSuccess)
                {
                    // A rejected sweep publishes nothing. Collect independent single-point outcomes for the failure record.
                    using var session = backend.Open();
                    var single = K2CertifiedPoint.Solve(Assemble(input, a), a, input.Precision,
                        new(session.Certifier, session.Budget), default);
                    point = single.Value;
                    diagnostics = single.Diagnostics;
                }
                Record(output, name, input, a, Assemble(input,a), point, diagnostics);
            }
        }
        return passed ? 0 : 1;

        void Write(string file, object data) => File.WriteAllText(Path.Combine(output, file + ".json"), JsonSerializer.Serialize(data));
    }

    private static void Record(string output, string name, AnalysisInput input, int length, AssembledSystemMatrices system,
        LengthAnalysisPointResult? point, IReadOnlyList<Diagnostic> diagnostics)
    {
        var k = system.ReducedSystem.ReducedElasticStiffness;
        var g = system.ReducedSystem.ReducedGeometricStiffness;
        var observation = new { length, input.Mesh.Nodes, input.Mesh.Strips, input.Material,
            input.Loading.CentroidalLoading, system.ReferenceStress, storage=k.StorageOrder.ToString(),
            K=k.Values, Kg=g.Values, status=point is null ? "Failed" : "Passed",
            diagnostics=point?.Diagnostics ?? diagnostics,
            modes=point?.Modes.Select(m => new { m.ModeIndex, m.ClusterId, m.LoadFactorLambda, m.CriticalAxialForceN,
                m.NormalizedResidual, vector=m.RawEigenvector }) };
        File.WriteAllText(Path.Combine(output, $"{name}-{length}.json"), JsonSerializer.Serialize(observation));
    }

    private static void CheckBoundaryCluster(AssembledSystemMatrices fixture, WindowsG3Backend backend, string output)
    {
        // Analytical diagonal pencil, separate from the three physical validation cases.
        var reduced = fixture.ReducedSystem;
        int n = reduced.ReductionMap.FreeDofCount;
        var k = new double[n*n];
        var g = new double[n*n];
        for (int i = 0; i < n; i++)
        {
            k[i*n+i] = i == 2 ? 2 : i+1;
            g[i*n+i] = 1;
        }
        var pencil = fixture with {ReducedSystem = reduced with {
            ReducedElasticStiffness = Animusphere.Cufsm.Elements.DenseMatrixBuffer.Create(n,n,k),
            ReducedGeometricStiffness = Animusphere.Cufsm.Elements.DenseMatrixBuffer.Create(n,n,g)}};
        using var session = backend.Open();
        var point = K2CertifiedPoint.Solve(pencil, 60, new SolverPrecisionOptions(requestedModeCount: 2),
            new(session.Certifier,session.Budget),default);
        var modes = point.Value?.Modes ?? throw new InvalidDataException(string.Join(" | ",point.Diagnostics));
        Require(modes.Count==3 && modes[0].ClusterId != modes[1].ClusterId && modes[1].ClusterId==modes[2].ClusterId,
            "Request cuts the multiplicity-two eigenvalue; all three modes are required.");
        File.WriteAllText(Path.Combine(output,"boundary-cluster.json"),JsonSerializer.Serialize(new {
            requested=2, indices=modes.Select(m => m.ModeIndex), clusters=modes.Select(m => m.ClusterId),
            roots=modes.Select(m => m.LoadFactorLambda), vectors=modes.Select(m => m.RawEigenvector) }));
    }

    private static AssembledSystemMatrices Assemble(AnalysisInput input, double a) =>
        GlobalMatrixAssembler.Assemble(input.Mesh, input.Material, input.Loading, LongitudinalExpansionSpec.ForHalfWavelength(a)).Value
        ?? throw new InvalidDataException("Fixture assembly failed.");

    private static AnalysisInput Freeze(DesktopEditorViewModel editor)
    {
        var summary = editor.ValidateAndFreeze();
        return summary.FrozenSnapshot?.AnalysisInput ?? throw new InvalidDataException(string.Join(" | ", summary.Diagnostics.Select(d => d.Reason)));
    }

    private static void Require(bool value, string detail)
    {
        if (!value) throw new InvalidDataException(detail);
    }

    private sealed class CallbackProgress(Action<AnalysisProgressReport> callback) : IProgress<AnalysisProgressReport>
    {
        public void Report(AnalysisProgressReport value) => callback(value);
    }
}
