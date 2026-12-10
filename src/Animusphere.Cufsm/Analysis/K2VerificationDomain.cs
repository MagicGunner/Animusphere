using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Cufsm.Analysis;

/// <summary>Bounded K2 internal domain. Coordinates, dimensions and half-wavelengths are in mm.</summary>
public static class K2VerificationDomain
{
    public static bool MatchesSweep(IReadOnlyList<double> lengths)
    {
        if (lengths.Count is < 2 or > 16) return false;
        double previous = 0;
        foreach (double a in lengths)
        {
            if (!double.IsFinite(a) || a is < 40 or > 6000 || a <= previous) return false;
            previous = a;
        }
        return true;
    }

    public static bool MatchesEditorMesh(SectionMesh mesh, string materialId)
    {
        int count = mesh.Strips.Count;
        if (mesh.SourceKind != SectionGeometrySourceKind.PresetTemplate || mesh.TopologyKind != SectionTopologyKind.Open ||
            count is < 15 or > 30 || count % 5 != 0 || mesh.Nodes.Count != count + 1 || mesh.CornerStripIds.Count != 0)
            return false;

        double t = mesh.Strips[0].ThicknessMm;
        if (t is < 0.8 or > 2 || mesh.Nodes.Any(node => node.DofFlags != NodeDofFlags.AllFree)) return false;
        var outgoing = new Dictionary<int, SectionStrip>();
        var ends = new HashSet<int>();
        foreach (var strip in mesh.Strips)
        {
            if (strip.ThicknessMm != t || strip.MaterialId != materialId ||
                !outgoing.TryAdd(strip.StartNodeId, strip) || !ends.Add(strip.EndNodeId)) return false;
        }

        // The preset starts at the bottom lip tip. Array order and external IDs are independent.
        var tips = outgoing.Keys.Where(id => !ends.Contains(id)).ToArray();
        if (tips.Length != 1) return false;
        int current = tips[0];
        SectionNode Node(int id) => mesh.Nodes[mesh.ExternalNodeIdToIndex[id]];
        double bottom = mesh.Nodes.Min(node => node.ZMm);
        double h = mesh.Nodes.Max(node => node.ZMm) - bottom + t;
        double b = Node(current).XMm + t;
        double d = Node(current).ZMm - bottom + 0.5 * t;
        // Only compensate for round-off when recovering signed dimensions from midline coordinates.
        static bool Within(double value, double min, double max) => value >= min - 1e-12 && value <= max + 1e-12;
        if (!Within(h, 100, 180) || !Within(b, 50, 100) || !Within(d, 12, 25) ||
            !Within(b, 0.30 * h, 0.85 * h) || !Within(d, 0.12 * b, 0.35 * b)) return false;

        var template = new LippedChannelSectionParameters(h, b, d, t, materialId, straightSubdivisions: count / 5);
        var expected = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(mesh.SectionId, "K2", template)).Value;
        if (expected is null || mesh.TemplateVersion != expected.TemplateVersion) return false;
        static bool SamePoint(SectionNode a, SectionNode b) =>
            Math.Abs(a.XMm - b.XMm) <= 1e-10 && Math.Abs(a.ZMm - b.ZMm) <= 1e-10;
        foreach (var edge in expected.Strips)
        {
            if (!outgoing.Remove(current, out var strip) ||
                strip.RegionId != edge.RegionId || strip.RegionKind != edge.RegionKind ||
                !SamePoint(Node(current), expected.Nodes[expected.ExternalNodeIdToIndex[edge.StartNodeId]]) ||
                !SamePoint(Node(strip.EndNodeId), expected.Nodes[expected.ExternalNodeIdToIndex[edge.EndNodeId]])) return false;
            current = strip.EndNodeId;
        }
        return mesh.ContentHash == SectionMeshBuilder.ComputeContentHash(mesh.SectionId, mesh.SourceKind, mesh.TopologyKind,
            mesh.TemplateVersion, mesh.Nodes, mesh.Strips);
    }
}
