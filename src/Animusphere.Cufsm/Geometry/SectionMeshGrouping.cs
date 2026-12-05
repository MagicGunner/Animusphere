using Animusphere.Cufsm.Contracts;

namespace Animusphere.Cufsm.Geometry;

/// <summary>
/// Contiguous or named group of strips sharing a region ID and region kind
/// (for example, individual flat walls vs curved corners required by fcFSM and mesh refinement checks).
/// </summary>
public sealed record SectionRegionGroup(
    string RegionId,
    SectionRegionKind RegionKind,
    IReadOnlyList<int> StripIds,
    IReadOnlyList<int> StripIndices,
    double TotalLengthMm)
{
    public bool IsCorner => RegionKind == SectionRegionKind.Corner;
}

/// <summary>
/// Deterministic straight-vs-corner region grouping view derived from an immutable <see cref="SectionMesh"/>.
/// </summary>
public sealed record SectionMeshGrouping(
    IReadOnlyList<SectionRegionGroup> Groups,
    IReadOnlyList<SectionRegionGroup> StraightGroups,
    IReadOnlyList<SectionRegionGroup> CornerGroups,
    IReadOnlyList<int> StraightStripIds,
    IReadOnlyList<int> CornerStripIds,
    double TotalMidlineLengthMm,
    double TotalStraightLengthMm,
    double TotalCornerChordLengthMm)
{
    public static SectionMeshGrouping FromMesh(SectionMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        var groupOrder = new List<(string RegionId, SectionRegionKind RegionKind)>();
        var stripIdsByGroup = new Dictionary<(string RegionId, SectionRegionKind RegionKind), List<int>>();
        var stripIndicesByGroup = new Dictionary<(string RegionId, SectionRegionKind RegionKind), List<int>>();
        var lengthByGroup = new Dictionary<(string RegionId, SectionRegionKind RegionKind), double>();

        var straightStripIds = new List<int>();
        var cornerStripIds = new List<int>();
        double totalStraightLength = 0.0;
        double totalCornerLength = 0.0;

        for (int i = 0; i < mesh.Strips.Count; i++)
        {
            SectionStrip strip = mesh.Strips[i];
            SectionNode start = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
            SectionNode end = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
            double length = double.Hypot(end.XMm - start.XMm, end.ZMm - start.ZMm);

            var key = (strip.RegionId, strip.RegionKind);
            if (!stripIdsByGroup.TryGetValue(key, out List<int>? ids))
            {
                groupOrder.Add(key);
                ids = new List<int>();
                stripIdsByGroup.Add(key, ids);
                stripIndicesByGroup.Add(key, new List<int>());
                lengthByGroup.Add(key, 0.0);
            }

            ids.Add(strip.Id);
            stripIndicesByGroup[key].Add(i);
            lengthByGroup[key] += length;

            if (strip.RegionKind == SectionRegionKind.Corner)
            {
                cornerStripIds.Add(strip.Id);
                totalCornerLength += length;
            }
            else
            {
                straightStripIds.Add(strip.Id);
                totalStraightLength += length;
            }
        }

        var groups = new List<SectionRegionGroup>(groupOrder.Count);
        var straightGroups = new List<SectionRegionGroup>();
        var cornerGroups = new List<SectionRegionGroup>();

        foreach ((string regionId, SectionRegionKind regionKind) key in groupOrder)
        {
            var group = new SectionRegionGroup(
                RegionId: key.regionId,
                RegionKind: key.regionKind,
                StripIds: Array.AsReadOnly(stripIdsByGroup[key].ToArray()),
                StripIndices: Array.AsReadOnly(stripIndicesByGroup[key].ToArray()),
                TotalLengthMm: lengthByGroup[key]);

            groups.Add(group);
            if (group.IsCorner)
            {
                cornerGroups.Add(group);
            }
            else
            {
                straightGroups.Add(group);
            }
        }

        return new SectionMeshGrouping(
            Groups: Array.AsReadOnly(groups.ToArray()),
            StraightGroups: Array.AsReadOnly(straightGroups.ToArray()),
            CornerGroups: Array.AsReadOnly(cornerGroups.ToArray()),
            StraightStripIds: Array.AsReadOnly(straightStripIds.ToArray()),
            CornerStripIds: Array.AsReadOnly(cornerStripIds.ToArray()),
            TotalMidlineLengthMm: totalStraightLength + totalCornerLength,
            TotalStraightLengthMm: totalStraightLength,
            TotalCornerChordLengthMm: totalCornerLength);
    }
}
