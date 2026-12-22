using System.Diagnostics;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Desktop.Editor;

namespace Animusphere.Desktop.Bootstrap;

// Separate review entry point, never compiled into the shipped desktop app.
// Nominal dimensions in mm, rotation in degrees, axial preload in N, reference moments in N mm.
internal static class OctagonalCheck
{
    private sealed record Case(string Name, double D = 160, double T = 2, double R = 6, double Angle = 0,
        int Ns = 4, int Nr = 2, int Axis = 0, int Force = 0, bool Fixed = false, int Offset = 0,
        double B = 0, double H = 0, double Cx = 0, double Cy = 0);

    private static readonly Case[] Cases =
    [
        new("A", R:0), new("A_Mx", R:0, Axis:1), new("B"), new("B_Mx", Axis:1),
        new("B_fixed", Axis:1, Force:10000, Fixed:true), new("B_prop", Axis:1, Force:10000),
        new("B_tension_fixed", Axis:1, Force:-7500, Fixed:true), new("B_tension_prop", Axis:1, Force:-7500),
        new("C", Angle:22.5), new("C_Mx", Angle:22.5, Axis:1),
        new("D", 200, 1.5, 4), new("E", 170, 4, 12),
        new("F", 0, 2.5, 8, B:170,H:150,Cx:35,Cy:30),
        new("F_Mx", 0, 2.5, 8, Axis:1,B:170,H:150,Cx:35,Cy:30),
        new("F90_Mz", 0, 2.5, 8, Angle:90, Axis:2,B:170,H:150,Cx:35,Cy:30),
        new("F90_Mx", 0, 2.5, 8, Angle:90, Axis:1,B:170,H:150,Cx:35,Cy:30),
        new("F17", 0, 2.5, 8, Angle:17, Axis:1,Force:-5000,B:170,H:150,Cx:35,Cy:30),
        new("B_minusMx", Axis:-1), new("B_Mz", Axis:2), new("B_minusMz", Axis:-2),
        new("B_cyclic", Offset:5),
        new("A3", R:0,Ns:3), new("A6", R:0,Ns:6), new("B32", Ns:3), new("B43", Nr:3), new("B52", Ns:5),
        new("D_fixed",200,1.5,4,Axis:1,Force:5000,Fixed:true),
        new("E_fixed",170,4,12,Axis:-2,Force:-5000,Fixed:true),
        new("F_prop",0,2.5,8,Axis:1,Force:-5000,B:170,H:150,Cx:35,Cy:30),
        new("F107",0,2.5,8,Angle:107,Axis:2,Force:-5000,B:170,H:150,Cx:35,Cy:30),
        new("B_long"), new("B_Mx_long", Axis:1)
    ];

    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--worker") return Program.Main(args);
        var output = Directory.CreateDirectory(args[0]).FullName;
        var service = new InternalFsmAnalysisService(new WindowsG3Backend());
        var material = MaterialDefinition.CreateDefaultSteel();
        int failures = 0;
        foreach (var c in Cases.Where(c => args.Length == 1 || args.Skip(1).Contains(c.Name)))
        {
            string file = Path.Combine(output, c.Name + ".json");
            if (File.Exists(file)) throw new IOException("Evidence exists: " + file);
            File.AppendAllText(Path.Combine(output,"progress.txt"), c.Name + " ");
            try
            {
                OctagonalTubeSectionParameters preset = c.D > 0
                    ? new RegularOctagonalTubeSectionParameters(c.D,c.T,material.Id,c.R,c.Angle,c.Ns,c.Nr)
                    : new ChamferedOctagonalTubeSectionParameters(c.B,c.H,c.Cx,c.Cy,c.T,material.Id,c.R,c.Angle,c.Ns,c.Nr);
                var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(c.Name,c.Name,preset)).Value!;
                if (c.Offset != 0)
                {
                    int n = mesh.Nodes.Count;
                    var nodes = Enumerable.Range(0,n).Select(i => mesh.Nodes[(i+c.Offset)%n])
                        .Select((p,i) => new SectionNode(i+1,p.XMm,p.ZMm)).ToArray();
                    var strips = Enumerable.Range(0,n).Select(i => new SectionStrip(i+1,i+1,(i+1)%n+1,c.T,material.Id,"plate")).ToArray();
                    mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromCustomMesh(c.Name,c.Name,
                        new(nodes,strips,SectionTopologyKind.ClosedSingleLoop))).Value!;
                }
                var kind = c.Force > 0 ? FsmLoadCase.CompressionBending : c.Force < 0 ? FsmLoadCase.TensionBending :
                    c.Axis == 0 ? FsmLoadCase.PureCompression : FsmLoadCase.PureBending;
                var preview = service.PrepareLoading(mesh, new(kind,
                    c.Fixed ? FsmLoadingPath.FixedAxialForce : FsmLoadingPath.Proportional,
                    c.Axis == 0 ? null : Math.Abs(c.Axis) == 1 ? CoordinateAxis.SectionHorizontalX : CoordinateAxis.SectionVerticalZ,
                    Math.Sign(c.Axis), c.Force == 0 ? null : c.Force, c.Force != 0 && !c.Fixed ? 1e6 : null)).Value!;
                double[] lengths = c.Name.EndsWith("_long",StringComparison.Ordinal) ? [6000,10000] :
                    c.Name is "A" or "B" or "A3" or "A6" or "B32" or "B43" or "B52"
                    ? [40,60,80,120,600,6000] : [40,80,600,6000];
                var sweep = new SignatureSweepSpecification(lengths);
                var precision = new SolverPrecisionOptions();
                var hash = EditorInputFingerprint.Compute(c.Name,CaseOriginKind.Derived,material,mesh,preview.VariableLoading,
                    AnalysisType.SignatureCurve,sweep,null,precision,"Octagonal",preview.FixedAxialForceN);
                var input = AnalysisInput.CreateSignatureSweep(c.Name,CaseOriginKind.Derived,material,mesh,
                    preview.VariableLoading,sweep,precision,"Octagonal",hash,preview.FixedAxialForceN);
                var watch = Stopwatch.StartNew();
                var result = service.Run(input,null,default);
                watch.Stop();
                var points = result.Result?.Points;
                var passed = points is not null && lengths.All(a => points.Any(p => p.LengthMm == a)) &&
                    points.All(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes &&
                        p.Modes.Count >= precision.RequestedModeCount && p.Modes.All(m => m.NormalizedResidual <= 1e-8));
                File.WriteAllText(file, JsonSerializer.Serialize(new
                {
                    model = c, passed, seconds = watch.Elapsed.TotalSeconds, lengths, precision.RequestedModeCount,
                    mesh.Nodes, mesh.Strips, preview.VariableStress.NodalStresses, hash, result.Diagnostics,
                    points = points?.Select(p => new { p.LengthMm, p.Diagnostics, modes = p.Modes.Select(m => new
                    {
                        m.LoadFactorLambda, m.NormalizedResidual, m.ClusterId, m.CriticalAxialForceN,
                        m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm, m.RawEigenvector
                    }) })
                }));
                if (!passed) failures++;
                File.AppendAllText(Path.Combine(output,"progress.txt"), $"{passed} {watch.Elapsed.TotalSeconds:F3} s\n");
            }
            catch (Exception ex)
            {
                File.AppendAllText(Path.Combine(output,"progress.txt"), ex + "\n");
                failures++;
            }
        }
        return failures;
    }
}
