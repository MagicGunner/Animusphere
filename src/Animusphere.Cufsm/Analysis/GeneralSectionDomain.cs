using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;

namespace Animusphere.Cufsm.Analysis;

/// <summary>Pre-assembly eligibility for a controlled S-S single-term calculation.
/// The caller must still bind the frozen input and certify every solved point.</summary>
public static class GeneralSectionDomain
{
    public static IReadOnlyList<Diagnostic> CheckMesh(SectionMesh mesh, MaterialDefinition material, int maximumOrder)
    {
        long order = 4L * mesh.Nodes.Count;
        if (order > Math.Min(240, maximumOrder))
            return Reject("Order", $"Single-term order {order} exceeds the solver budget.");
        if (mesh.Strips.Count > mesh.Nodes.Count)
            return Reject("Topology", "A path or a single loop cannot have more strips than nodes.");

        if (material.Model != MaterialModel.IsotropicLinearElastic ||
            material.UnitSystem != UnitSystemId.CanonicalMillimeterNewtonMpa ||
            material.ExMpa != 210000 || material.EyMpa != 210000 ||
            material.NuX != 0.3 || material.NuY != 0.3 ||
            Math.Abs(material.ShearModulusMpa - 210000 / 2.6) > 1e-10 ||
            mesh.Strips.Any(s => s.MaterialId != material.Id))
            return Reject("Material", "The verified steel requires E=210000 MPa, nu=0.3 and consistent G.");
        if (mesh.Nodes.Any(n => n.DofFlags != NodeDofFlags.AllFree))
            return Reject("Fixities", "The verified path requires free cross-section nodal DOFs.");

        var report = SectionGeometryValidator.Analyze(mesh);
        if (report.HasErrors) return report.Diagnostics;
        if (report.DetectedTopology is not (SectionTopologyKind.Open or SectionTopologyKind.ClosedSingleLoop) ||
            report.DetectedTopology != mesh.TopologyKind || !double.IsFinite(report.TotalMidlineLengthMm))
            return Reject("Topology", "Expected one simple open path or one closed loop of finite length.");
        if (report.DetectedTopology == SectionTopologyKind.ClosedSingleLoop &&
            !(report.SignedLoopAreaMm2 is double area && double.IsFinite(area) && area != 0))
            return Reject("Area", "The enclosed area must be finite and nonzero.");
        return [];
    }

    public static bool HasBoundMesh(SectionMesh mesh) =>
        mesh.ContentHash == SectionMeshBuilder.ComputeContentHash(mesh.SectionId, mesh.SourceKind,
            mesh.TopologyKind, mesh.TemplateVersion, mesh.Nodes, mesh.Strips);

    public static IReadOnlyList<Diagnostic> Check(AnalysisInput input, int maximumOrder)
    {
        var diagnostics = CheckMesh(input.Mesh, input.Material, maximumOrder);
        if (diagnostics.Count != 0) return diagnostics;
        if (!HasBoundMesh(input.Mesh)) return Reject("Identity", "The frozen mesh digest differs from its content.");
        if (input.AnalysisType != AnalysisType.SignatureCurve || input.SignatureSweep is not { } sweep ||
            sweep.HalfWavelengthsMm.Count is < 2 or > 60 || input.Precision != new SolverPrecisionOptions())
            return Reject("Sweep", "Supply a single-term signature sweep with default certification and 2 to 60 initial points.");
        double previous = 0;
        foreach (double a in sweep.HalfWavelengthsMm)
        {
            if (!double.IsFinite(a) || a is < 40 or > 10000 || a <= previous)
                return Reject("Lengths", "Supply strictly increasing half-wavelengths within 40 to 10000 mm.");
            previous = a;
        }
        if (!SupportsDirection(input) ||
            !K2LoadingPreparation.IsNormalized(input.Mesh, input.Loading, input.FixedAxialForceN))
            return Reject("Loading", "Expected a supported centroidal loading and preload path.");
        return [];
    }

    // Routing only. CheckMesh, frozen mesh identity and load normalization
    // are still required before assembly, including after project restore.
    public static bool IsOctagonalPreset(SectionMesh mesh)
    {
        if (mesh is not { SourceKind: SectionGeometrySourceKind.PresetTemplate,
            TopologyKind: SectionTopologyKind.ClosedSingleLoop,
            TemplateVersion: OctagonalTubeSectionParameters.Version } ||
            mesh.Nodes.Count != mesh.Strips.Count || mesh.Nodes.Count < 8)
            return false;

        var regions = mesh.Strips.Select(s => (s.RegionKind, s.RegionId)).ToHashSet();
        bool rounded = mesh.CornerStripIds.Count != 0;
        return regions.Count == (rounded ? 16 : 8) && Enumerable.Range(1, 8).All(i =>
            regions.Contains((SectionRegionKind.Flat, $"flat-{i}")) &&
            (!rounded || regions.Contains((SectionRegionKind.Corner, $"corner-{i}"))));
    }

    public static bool SupportsDirection(AnalysisInput input) =>
        input.Loading.CentroidalLoading is { } c &&
        (c is { MomentZMzNmm: 0, MomentXMxNmm: >= 0 } ||
         ((c.MomentXMxNmm == 0) != (c.MomentZMzNmm == 0)) &&
         (IsOctagonalPreset(input.Mesh) ||
          c.AxialForceN >= 0 && input.FixedAxialForceN is null or >= 0 &&
          St170ParametricMesh.Matches(input.Mesh, input.Material.Id, 240)));

    private static Diagnostic[] Reject(string code, string reason) =>
        [Diagnostic.Create("K2.General." + code, DiagnosticSeverity.Error, AnalysisStage.InputValidation, reason)];
}
