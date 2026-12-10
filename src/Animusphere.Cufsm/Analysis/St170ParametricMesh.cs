using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Cufsm.Analysis;

/// <summary>Reconstruct the standard outer R40 midline for qualification before allocating a pencil.</summary>
public static class St170ParametricMesh
{
    public static bool Matches(SectionMesh mesh, string materialId, int maximumOrder)
    {
        if (mesh.SourceKind != SectionGeometrySourceKind.PresetTemplate ||
            mesh.TopologyKind != SectionTopologyKind.ClosedSingleLoop ||
            mesh.Strips.Count < 8 || mesh.Nodes.Count != mesh.Strips.Count ||
            4L * mesh.Nodes.Count > maximumOrder)
            return false;

        double thickness = mesh.Strips[0].ThicknessMm;
        if (!double.IsFinite(thickness) || thickness is < 2 or > 6)
            return false;

        var regions = mesh.Strips.GroupBy(strip => strip.RegionId)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        if (regions.Count != 8)
            return false;

        var preset = new RoundedCornerSquareTubeParameters(170, 40, thickness, materialId)
        {
            RegionSubdivisions = regions
        };
        var section = SectionDefinition.FromPreset(mesh.SectionId, "ST170", preset);
        var rebuilt = SectionMeshBuilder.BuildMesh(section).Value;
        return rebuilt is not null && mesh.TemplateVersion == rebuilt.TemplateVersion &&
            mesh.ContentHash == rebuilt.ContentHash && mesh.Nodes.SequenceEqual(rebuilt.Nodes) &&
            mesh.Strips.SequenceEqual(rebuilt.Strips);
    }
}
