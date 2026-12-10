using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class MeshAdmissionCheck
{
    internal static int Run(string output)
    {
        var services = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var trial = provider.GetRequiredService<IInternalFsmAnalysisService>();
        var production = provider.GetRequiredService<IFsmAnalysisService>();
        var rows = new List<object>();
        var baseline = Freeze(Mesh(40));
        var refined = Freeze(Mesh(40, "flat-top"));
        Require(baseline.InputHash != refined.InputHash && baseline.Mesh.ContentHash != refined.Mesh.ContentHash,
            "Editing the top must change both identities.");

        foreach (var input in new[] { baseline, refined, Freeze(Mesh(20, "flat-top")), Freeze(Mesh(60, "flat-top")) })
        {
            var ordinary = production.EvaluateAdmission(AnalysisInvocationOrigin.DirectServiceCall, input);
            Require(!ordinary.IsAllowed && ordinary.Code == WorkspaceDiagnosticCodes.AnalysisServiceLocked, ordinary.Reason);
            var admission = trial.EvaluateAdmission(input);
            Require(admission.IsAllowed, admission.Reason);
            var run = trial.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            var result = run.Result ?? throw new InvalidDataException(string.Join(" ", run.Diagnostics));
            int order = input.Mesh.Nodes.Count * 4;
            Require(run.IsSuccess && run.SourceKind == ResultSourceKind.Autonomous &&
                result.Manifest.InputHash == input.InputHash && result.Manifest.MeshHash == input.Mesh.ContentHash &&
                result.Points.Select(p => p.LengthMm).SequenceEqual(input.SignatureSweep!.HalfWavelengthsMm) &&
                result.Points.All(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes && p.Modes.Count == 10 &&
                    p.Modes.All(m => m.RawEigenvector.Length == order && m.LoadFactorLambda > 0)),
                "Expected a fresh, hash-bound certified solution.");
            rows.Add(new { t = input.Mesh.Strips[0].ThicknessMm, order, result.Manifest, production = ordinary.Code,
                points = result.Points.Select(p => new { p.LengthMm, modes = p.Modes.Count, first = p.Modes[0].LoadFactorLambda }) });
        }

        void Denied(string name, AnalysisInput input, string reason)
        {
            var admission = trial.EvaluateAdmission(input);
            var run = trial.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            Require(!admission.IsAllowed && admission.Code == "K2.NotSupported" &&
                admission.Reason.Contains(reason, StringComparison.OrdinalIgnoreCase) &&
                run.Result is null && run.Diagnostics.Any(d => d.Code == admission.Code && d.Reason == admission.Reason),
                $"{name}: {admission.Reason}");
            rows.Add(new { name, admission.Code, admission.Reason });
        }

        var bottom = Mesh(40, "flat-bottom");
        Denied("bottom, same order", Freeze(bottom), "flat-top");
        Denied("corner, same order", Freeze(Mesh(40, "corner-bottom-left", 3)), "flat-top");
        Denied("copied mesh hash", Freeze(new SectionMesh(bottom.SectionId, bottom.SourceKind, bottom.TopologyKind,
            bottom.Nodes, bottom.Strips, bottom.TemplateVersion, refined.Mesh.ContentHash)), "flat-top");
        Denied("old input hash", Freeze(refined.Mesh, hash: baseline.InputHash), "identity");
        Denied("off-grid length", Freeze(refined.Mesh, lengths: [40, 41]), "sample");
        Denied("unqualified thickness", Freeze(Mesh(41, "flat-top")), "2/4/6");
        Denied("negative Mx", Freeze(refined.Mesh, sign: -1), "+Mx");
        Denied("fixed axial load", Freeze(refined.Mesh, preload: 1), "+Mx");
        Denied("scaled moment", Freeze(refined.Mesh, scale: 2), "normalization");
        Denied("precision", Freeze(refined.Mesh, precision: new(requestedModeCount: 9)), "precision");
        Denied("material", Freeze(refined.Mesh, material: MaterialDefinition.CreateIsotropic("steel-default", "steel",
            200000, 0.3, "check")), "material");
        Denied("244-order mesh", Freeze(Mesh(40, "flat-top", 6, straight: 5, corner: 10)), "244 exceeds");
        File.WriteAllText(Path.Combine(output, "admission.json"), JsonSerializer.Serialize(rows,
            new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static SectionMesh Mesh(int thicknessTenths, string? region = null, int count = 2, int straight = 1, int corner = 2)
    {
        var preset = RoundedCornerSquareTubeParameters.CreateStandardSt170(thicknessTenths, "steel-default", straight, corner);
        if (region is not null)
            preset = preset with { RegionSubdivisions = new Dictionary<string, int> { [region] = count } };
        return SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("editor-section", "ST170", preset)).Value!;
    }

    private static AnalysisInput Freeze(SectionMesh mesh, double[]? lengths = null, string? hash = null,
        int sign = 1, double scale = 1, double? preload = null, SolverPrecisionOptions? precision = null,
        MaterialDefinition? material = null)
    {
        var load = K2LoadingPreparation.Prepare(mesh, new(FsmLoadCase.PureBending, FsmLoadingPath.Proportional,
            CoordinateAxis.SectionHorizontalX, sign, null, null)).Value!.VariableLoading;
        if (scale != 1)
            load = LoadingDefinition.FromCentroidalResultants("scaled", new(0, load.CentroidalLoading!.MomentXMxNmm * scale, 0), "check");
        var sweep = new SignatureSweepSpecification(lengths ?? [40, 10000]);
        material ??= MaterialDefinition.CreateDefaultSteel();
        precision ??= new();
        hash ??= EditorInputFingerprint.Compute("case", CaseOriginKind.Derived, material, mesh, load,
            AnalysisType.SignatureCurve, sweep, null, precision, "check", preload);
        return AnalysisInput.CreateSignatureSweep("case", CaseOriginKind.Derived, material, mesh, load,
            sweep, precision, "check", hash, preload);
    }

    private static void Require(bool passed, string reason)
    {
        if (!passed) throw new InvalidDataException(reason);
    }
}
