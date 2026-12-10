using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Cufsm.Reconstruction;
using Animusphere.Experiments.G3;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class BoundaryCheck
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal)) return Program.Main(args);
        if (args[0] is "save" or "reopen") return CheckProject(args[0],args[1]);
        var steel = MaterialDefinition.CreateDefaultSteel();
        foreach (var row in File.ReadLines(args[0]).Skip(1))
        {
            var cells = row.Split(',');
            string id = string.Join("-", cells);
            int d = int.Parse(cells[1]), length = int.Parse(cells[3]);
            PresetSectionParameters preset = cells[0] != "closed"
                ? new LippedChannelSectionParameters(121,81,15.5,1,steel.Id,straightSubdivisions:d)
                : RoundedCornerSquareTubeParameters.CreateStandardSt170(40,steel.Id,d,2);
            var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(id,id,preset)).Value!;
            if (cells[0] == "restrained")
            {
                var nodes = mesh.Nodes.Select((node,i) => i == 0
                    ? new SectionNode(node.Id,node.XMm,node.ZMm,new NodeDofFlags(false,true,false,true))
                    : node).ToArray();
                mesh = new SectionMesh(id,SectionGeometrySourceKind.CustomManualMesh,SectionTopologyKind.Open,nodes,mesh.Strips);
            }
            var bc = cells[2] switch { "CC" => EndConditionKind.ClampedClamped,
                "SC" => EndConditionKind.SimplySupportedClamped, "SS" => EndConditionKind.SimplySupported,
                _ => throw new InvalidDataException(row) };
            var terms = cells[4].Select(c => c-'0').ToArray();
            var member = new MemberAnalysisSpecification(length,bc,terms);
            var x = CoordinateAxis.SectionHorizontalX;
            FsmLoadingRequest request = cells[5] switch {
                "axial" => new(FsmLoadCase.PureCompression,FsmLoadingPath.Proportional,null,0,null,null),
                "bend" => new(FsmLoadCase.PureBending,FsmLoadingPath.Proportional,x,1,null,null),
                "fixed" or "unstable" or "fixedZ" => new(FsmLoadCase.CompressionBending,FsmLoadingPath.FixedAxialForce,
                    cells[5] == "fixedZ" ? CoordinateAxis.SectionVerticalZ : x,1,
                    cells[5] == "unstable" ? 1e9 : 1000,null),
                "prop" => new(FsmLoadCase.CompressionBending,FsmLoadingPath.Proportional,x,1,1000,50000),
                "tension" => new(FsmLoadCase.TensionBending,FsmLoadingPath.Proportional,x,1,-1000,50000),
                _ => throw new InvalidDataException(row) };
            var loading = K2LoadingPreparation.Prepare(mesh,request).Value!;
            var size = MemberMatrixSize.Estimate(mesh,terms.Length,loading.FixedAxialForceN.HasValue);
            var timer = Stopwatch.StartNew();
            AssembledSystemMatrices? system = null, preload = null;
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var solved = PhysicalMemberAnalysis.Solve(mesh,steel,member,loading.VariableLoading,loading.FixedAxialForceN,
                (variable,initial,token) => {
                    system = variable;
                    preload = initial;
                    try
                    {
                        using var session = new WindowsG3Backend().Open();
                        if (args.Length == 3 && args[2] == "deadline") deadline.CancelAfter(TimeSpan.FromMilliseconds(1));
                        return K2CertifiedPoint.Solve(variable,length,new(requestedModeCount: 3),
                            new(session.Certifier,session.Budget),token,initial);
                    }
                    catch (G3DeploymentException error)
                    {
                        return OperationResult<LengthAnalysisPointResult>.Failed([Diagnostic.Create(
                            error.Code,DiagnosticSeverity.Error,AnalysisStage.EigenSolve,error.Message)]);
                    }
                },deadline.Token);
            var point = solved.Value;
            var modes = point?.Modes.Select(mode => {
                var field = ModeShapeSampler.SampleMode(new(id,mesh,mode,point.LengthKind,
                    point.LengthMm,point.EndCondition));
                if (!field.IsValid || !field.LongitudinalTerms.SequenceEqual(terms) ||
                    field.Vertices.Any(v => !double.IsFinite(v.UnscaledDisplacement.X + v.UnscaledDisplacement.Y + v.UnscaledDisplacement.Z)))
                    throw new InvalidDataException(id);
                return new {mode.LoadFactorLambda,mode.CriticalAxialForceN,mode.CriticalMomentXMxNmm,
                    mode.CriticalMomentZMzNmm,mode.ClusterId,mode.NormalizedResidual,mode.RawEigenvector,vertexCount=field.Vertices.Count,
                    stripSamples=mesh.Strips.Select((strip,index) => new {strip.Id,
                        stations=new[]{0.0,0.37,1.0}.Select(xi => ModeShapeSampler.EvaluateStripPoint(
                            mesh,mode,point.LengthKind,length,bc,index,xi,0.5).UnscaledGlobalDisplacement)}),
                    sample=ModeShapeSampler.EvaluateStripPoint(mesh,mode,point.LengthKind,length,bc,0,0.37,0).UnscaledGlobalDisplacement};
            }).ToArray();
            string status = point?.BucklingStatus.ToString() ?? solved.Status.ToString();
            File.WriteAllText(Path.Combine(args[1],id+".json"),JsonSerializer.Serialize(new {
                id,member,size,request,mesh.Nodes,mesh.Strips,loading.FixedAxialForceN,loading.VariableStress,
                elapsedMs=timer.Elapsed.TotalMilliseconds,status,modes,diagnostics=point?.Diagnostics ?? solved.Diagnostics,
                K=system?.ReducedSystem.ReducedElasticStiffness.Values,G=system?.ReducedSystem.ReducedGeometricStiffness.Values,
                F=preload?.ReducedSystem.ReducedGeometricStiffness.Values,
                storage=system?.ReducedSystem.ReducedElasticStiffness.StorageOrder.ToString() }));
        }
        return 0;
    }

    private static int CheckProject(string action,string folder)
    {
        var collection = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(collection);
        collection.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(folder,"recent") });
        using var services = collection.BuildServiceProvider();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        string file = Path.Combine(folder,"member.animusphere");
        if (action == "save")
        {
            K2R3SignatureCheck.ConfigurePreset(editor);
            editor.AnalysisMode.SelectedAnalysisType = AnalysisType.GeneralBoundaryMember;
            editor.AnalysisMode.SetMemberLengthMm(600);
            editor.AnalysisMode.MemberEndCondition = EndConditionKind.SimplySupportedClamped;
            editor.AnalysisMode.LongitudinalTermsText = "1, 2, 3";
        }
        else if (!workspace.OpenProjectAsync(file).GetAwaiter().GetResult().IsSuccess)
            throw new InvalidDataException("Fresh-process open failed.");

        var input = editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput ?? throw new InvalidDataException("Freeze failed.");
        if (input.AnalysisType != AnalysisType.GeneralBoundaryMember || input.SignatureSweep is not null ||
            input.MemberAnalysis is not { MemberLengthMm: 600, EndCondition: EndConditionKind.SimplySupportedClamped } member ||
            !member.LongitudinalTerms.SequenceEqual(new[] {1,2,3}))
            throw new InvalidDataException("Member definition mismatch.");
        var decision = service.EvaluateAdmission(input);
        File.WriteAllText(Path.Combine(folder,action+".json"),JsonSerializer.Serialize(new {input.InputHash,member,decision}));
        if (action == "save" && !workspace.SaveProjectAsync(file,false).GetAwaiter().GetResult().IsSuccess)
            throw new InvalidDataException("Project save failed.");
        return 0;
    }
}
