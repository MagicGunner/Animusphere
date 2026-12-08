using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Cufsm.Analysis;

/// <summary>Geometry admitted for the K2-R1 internal comparison (all dimensions in mm).</summary>
public static class K2VerificationDomain
{
    public static bool MatchesEditorMesh(SectionMesh mesh, string materialId)
    {
        if (mesh.SourceKind != SectionGeometrySourceKind.PresetTemplate || mesh.TopologyKind != SectionTopologyKind.Open ||
            mesh.Nodes.Count != 16 || mesh.Strips.Count != 15 || mesh.CornerStripIds.Count != 0)
            return false;
        double t = mesh.Strips[0].ThicknessMm;
        if (t is not (1 or 1.25)) return false;
        var template = new LippedChannelSectionParameters(121, 81, 15.5, t, materialId, straightSubdivisions: 3);
        var expected = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(mesh.SectionId, "K2", template)).Value!;
        // Compare directed edges by physical coordinates. Node IDs and their indices are distinct.
        static bool SamePoint(SectionNode a, SectionNode b) =>
            a.DofFlags == NodeDofFlags.AllFree && Math.Abs(a.XMm - b.XMm) <= 1e-10 && Math.Abs(a.ZMm - b.ZMm) <= 1e-10;
        for (int j = 0; j < mesh.Strips.Count; j++)
        {
            var s = mesh.Strips[j];
            var e = expected.Strips[j];
            if (s.MaterialId != materialId || s.ThicknessMm != t || s.RegionKind != e.RegionKind ||
                !SamePoint(mesh.Nodes[mesh.ExternalNodeIdToIndex[s.StartNodeId]], expected.Nodes[expected.ExternalNodeIdToIndex[e.StartNodeId]]) ||
                !SamePoint(mesh.Nodes[mesh.ExternalNodeIdToIndex[s.EndNodeId]], expected.Nodes[expected.ExternalNodeIdToIndex[e.EndNodeId]]))
                return false;
        }
        return mesh.ContentHash == SectionMeshBuilder.ComputeContentHash(mesh.SectionId, mesh.SourceKind, mesh.TopologyKind,
            mesh.TemplateVersion, mesh.Nodes, mesh.Strips);
    }
}
