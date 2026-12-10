using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Elements;
using Animusphere.Experiments.G3;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Bootstrap;

// Compiled only into the verification host. The child follows the ordinary desktop worker entry.
internal static class R3Check
{
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--worker") return Program.Main(args);
        string output = args.Single();
        Directory.CreateDirectory(output);
        var service = new InternalFsmAnalysisService(new WindowsG3Backend());
        var material = MaterialDefinition.CreateDefaultSteel();
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel","C",
            new LippedChannelSectionParameters(100,60,12,0.8,material.Id,straightSubdivisions:3))).Value!;
        var sweep = new SignatureSweepSpecification([40,375]);
        var x = CoordinateAxis.SectionHorizontalX;
        var z = CoordinateAxis.SectionVerticalZ;
        var prop = FsmLoadingPath.Proportional;
        var fixedPath = FsmLoadingPath.FixedAxialForce;
        var compression = FsmLoadCase.CompressionBending;
        var tension = FsmLoadCase.TensionBending;
        var bend = FsmLoadCase.PureBending;
        var tests = new (string name, FsmLoadingRequest load)[] {
            ("axial", new(FsmLoadCase.PureCompression,prop,null,0,null,null)),
            ("mx",new(bend,prop,x,1,null,null)), ("mxMinus",new(bend,prop,x,-1,null,null)),
            ("mz",new(bend,prop,z,1,null,null)), ("mzMinus",new(bend,prop,z,-1,null,null)),
            ("fixedCompression",new(compression,fixedPath,x,1,500,null)),
            ("fixedTension",new(tension,fixedPath,z,-1,-500,null)),
            ("fixedZero",new(bend,prop,x,1,null,null)),
            ("mixedLength",new(compression,fixedPath,x,1,25000,null)),
            ("nearCritical",new(compression,fixedPath,x,1,20842.9069893592,null)),
            ("unstable",new(compression,fixedPath,x,1,1e5,null)),
            ("proportional",new(compression,prop,z,1,500,20000)),
            ("scaled",new(compression,prop,z,1,1500,60000)),
            ("proportionalTension",new(tension,prop,x,-1,-500,100000)),
            ("allTension",new(tension,prop,z,1,-500,1))
        };
        foreach (var (name, request) in tests)
        {
            var preview = service.PrepareLoading(mesh,request).Value!;
            var n0 = name == "fixedZero" ? 0 : preview.FixedAxialForceN;
            var p = new SolverPrecisionOptions();
            string hash = EditorInputFingerprint.Compute(name, CaseOriginKind.Derived, material, mesh, preview.VariableLoading,
                AnalysisType.SignatureCurve,sweep,null,p,"R3",n0);
            var input = AnalysisInput.CreateSignatureSweep(name,CaseOriginKind.Derived,material,mesh,preview.VariableLoading,
                sweep,p,"R3",hash,n0);
            var response = service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            AssembledSystemMatrices Assemble(LoadingDefinition l, double a) => GlobalMatrixAssembler.Assemble(mesh,material,l,
                LongitudinalExpansionSpec.ForHalfWavelength(a)).Value!;
            var rows = sweep.HalfWavelengthsMm.Select((a,i) => {
                var r = Assemble(input.Loading,a).ReducedSystem;
                var f = n0 is double force ? Assemble(K2LoadingPreparation.Axial(force),a).ReducedSystem : null;
                var point = response.Result?.Points[i];
                return new { a, K=r.ReducedElasticStiffness.Values, G=r.ReducedGeometricStiffness.Values,
                    F=f?.ReducedGeometricStiffness.Values, storage=r.ReducedElasticStiffness.StorageOrder.ToString(),
                    status=point?.BucklingStatus.ToString(), point?.Diagnostics,
                    modes=point?.Modes.Select(m=>new {m.ClusterId,lambda=m.LoadFactorLambda,n=m.CriticalAxialForceN,
                        mx=m.CriticalMomentXMxNmm,mz=m.CriticalMomentZMzNmm,vector=m.RawEigenvector,m.NormalizedResidual}) };
            });
            File.WriteAllText(Path.Combine(output,name+".json"),JsonSerializer.Serialize(new {name,request,input.InputHash,
                mesh.Nodes,mesh.Strips,material,n0,response.Result?.Manifest,response.Result?.FixedStress,response.Result?.ReferenceStress,
                response.Diagnostics,response.ExecutionStatus,rows}));
            if (name == "fixedCompression" && response.Result is { } result)
            {
                using var session = new WindowsG3Backend().Open();
                var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
                double mx = preview.VariableStress.ReferenceMomentXMxNmm;
                var scaled = LoadingDefinition.FromCentroidalResultants("scaled", new(0, 3 * mx, 0), "verification");
                foreach (var point in result.Points)
                {
                    double a = point.LengthMm;
                    var preload = Assemble(K2LoadingPreparation.Axial(n0!.Value), a);
                    var check = K2CertifiedPoint.Solve(Assemble(scaled, a), a, p, solver, default, preload).Value!;
                    if (check.Modes.Count != point.Modes.Count || !check.Modes.Zip(point.Modes).All(pair =>
                        Math.Abs(pair.First.CriticalMomentXMxNmm / pair.Second.CriticalMomentXMxNmm - 1) <= 1e-6 &&
                        pair.First.CriticalAxialForceN == pair.Second.CriticalAxialForceN))
                        throw new InvalidDataException("Fixed preload moment scaling.");
                }
                var system = Assemble(input.Loading, 40);
                int order = system.ReducedSystem.ReducedElasticStiffness.RowCount;
                var diag = new double[order*order];
                for (int k=0; k<order; k++) diag[k*order+k]=1+k;
                var identityPencil = DenseMatrixBuffer.Create(order,order,diag);
                var fixture = system with { ReducedSystem = system.ReducedSystem with {
                    ReducedElasticStiffness=identityPencil, ReducedGeometricStiffness=identityPencil }};
                var critical = K2CertifiedPoint.Solve(fixture,40,p,solver,default,fixture).Value;
                if (critical?.BucklingStatus != FsmBucklingPointStatus.InitialCritical || critical.Modes.Count != 0)
                    throw new InvalidDataException("Analytical exactly critical preload.");
                Array.Fill(diag,0);
                for (int k=0; k<order; k++) diag[k*order+k]=k==0 ? 1 : -1;
                var oneRoot = fixture with { ReducedSystem = fixture.ReducedSystem with {
                    ReducedGeometricStiffness=DenseMatrixBuffer.Create(order,order,diag) }};
                var insufficient = K2CertifiedPoint.Solve(oneRoot,40,p,solver,default).Value;
                if (insufficient?.BucklingStatus != FsmBucklingPointStatus.Uncertified || insufficient.ValidPositiveRootCount != 1)
                    throw new InvalidDataException("Insufficient positive roots.");
                File.WriteAllText(Path.Combine(output,"additional.json"),JsonSerializer.Serialize(new {
                    fixedScaling=true, exactCritical=critical.Diagnostics, insufficient=insufficient.Diagnostics }));
            }
            if (response.Result is null) throw new InvalidDataException(name+" "+string.Join(" | ",response.Diagnostics));
        }
        return 0;
    }
}
