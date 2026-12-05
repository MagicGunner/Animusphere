using Animusphere.Cufsm.Contracts;

namespace Animusphere.Cufsm.Geometry;

/// <summary>
/// Deterministic geometric and indexing transformations for <see cref="SectionMesh"/>,
/// supporting orientation-reversal invariance tests and arbitrary node/strip renumbering or permutation.
/// </summary>
public static class SectionMeshTransforms
{
    /// <summary>
    /// Reverses the directed orientation of every strip in the mesh while preserving coordinates,
    /// external IDs, thicknesses, materials, and region groupings.
    /// </summary>
    public static SectionMesh ReverseOrientation(
        SectionMesh mesh,
        bool reverseStripSequence = true,
        bool reverseNodeSequence = false)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        SectionNode[] nodes = reverseNodeSequence
            ? mesh.Nodes.Reverse().ToArray()
            : mesh.Nodes.ToArray();

        IEnumerable<SectionStrip> sourceStrips = reverseStripSequence
            ? mesh.Strips.Reverse()
            : mesh.Strips;

        SectionStrip[] strips = sourceStrips
            .Select(s => new SectionStrip(
                id: s.Id,
                startNodeId: s.EndNodeId,
                endNodeId: s.StartNodeId,
                thicknessMm: s.ThicknessMm,
                materialId: s.MaterialId,
                regionId: s.RegionId,
                regionKind: s.RegionKind))
            .ToArray();

        string hash = SectionMeshBuilder.ComputeContentHash(
            mesh.SectionId,
            mesh.SourceKind,
            mesh.TopologyKind,
            mesh.TemplateVersion,
            nodes,
            strips);

        return new SectionMesh(
            sectionId: mesh.SectionId,
            sourceKind: mesh.SourceKind,
            topologyKind: mesh.TopologyKind,
            nodes: nodes,
            strips: strips,
            templateVersion: mesh.TemplateVersion,
            contentHash: hash);
    }

    /// <summary>
    /// Reorders and/or renumbers nodes and strips using explicit permutations and bijective ID maps,
    /// keeping exact coordinates, connectivity, and region metadata invariant.
    /// </summary>
    public static SectionMesh RenumberAndReorder(
        SectionMesh mesh,
        IReadOnlyList<int>? newNodeOrderIndices = null,
        IReadOnlyDictionary<int, int>? oldToNewNodeIds = null,
        IReadOnlyList<int>? newStripOrderIndices = null,
        IReadOnlyDictionary<int, int>? oldToNewStripIds = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        int nodeCount = mesh.Nodes.Count;
        int stripCount = mesh.Strips.Count;

        int[] nodeOrder = ValidatePermutation(newNodeOrderIndices, nodeCount, nameof(newNodeOrderIndices));
        int[] stripOrder = ValidatePermutation(newStripOrderIndices, stripCount, nameof(newStripOrderIndices));

        var nodeIdMap = BuildBijectiveIdMap(mesh.Nodes.Select(n => n.Id), oldToNewNodeIds, nameof(oldToNewNodeIds));
        var stripIdMap = BuildBijectiveIdMap(mesh.Strips.Select(s => s.Id), oldToNewStripIds, nameof(oldToNewStripIds));

        var reorderedNodes = new SectionNode[nodeCount];
        for (int i = 0; i < nodeCount; i++)
        {
            SectionNode original = mesh.Nodes[nodeOrder[i]];
            reorderedNodes[i] = new SectionNode(
                id: nodeIdMap[original.Id],
                xMm: original.XMm,
                zMm: original.ZMm,
                dofFlags: original.DofFlags);
        }

        var reorderedStrips = new SectionStrip[stripCount];
        for (int i = 0; i < stripCount; i++)
        {
            SectionStrip original = mesh.Strips[stripOrder[i]];
            reorderedStrips[i] = new SectionStrip(
                id: stripIdMap[original.Id],
                startNodeId: nodeIdMap[original.StartNodeId],
                endNodeId: nodeIdMap[original.EndNodeId],
                thicknessMm: original.ThicknessMm,
                materialId: original.MaterialId,
                regionId: original.RegionId,
                regionKind: original.RegionKind);
        }

        string hash = SectionMeshBuilder.ComputeContentHash(
            mesh.SectionId,
            mesh.SourceKind,
            mesh.TopologyKind,
            mesh.TemplateVersion,
            reorderedNodes,
            reorderedStrips);

        return new SectionMesh(
            sectionId: mesh.SectionId,
            sourceKind: mesh.SourceKind,
            topologyKind: mesh.TopologyKind,
            nodes: reorderedNodes,
            strips: reorderedStrips,
            templateVersion: mesh.TemplateVersion,
            contentHash: hash);
    }

    /// <summary>
    /// Deterministically remaps external node and strip IDs with affine stride/offset while keeping order intact.
    /// </summary>
    public static SectionMesh RenumberWithStride(
        SectionMesh mesh,
        int nodeIdStart,
        int nodeIdStride,
        int stripIdStart,
        int stripIdStride)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (nodeIdStride == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nodeIdStride), "Node ID stride must be non-zero.");
        }

        if (stripIdStride == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stripIdStride), "Strip ID stride must be non-zero.");
        }

        var nodeMap = new Dictionary<int, int>(mesh.Nodes.Count);
        for (int i = 0; i < mesh.Nodes.Count; i++)
        {
            nodeMap.Add(mesh.Nodes[i].Id, checked(nodeIdStart + (i * nodeIdStride)));
        }

        var stripMap = new Dictionary<int, int>(mesh.Strips.Count);
        for (int i = 0; i < mesh.Strips.Count; i++)
        {
            stripMap.Add(mesh.Strips[i].Id, checked(stripIdStart + (i * stripIdStride)));
        }

        return RenumberAndReorder(
            mesh,
            newNodeOrderIndices: null,
            oldToNewNodeIds: nodeMap,
            newStripOrderIndices: null,
            oldToNewStripIds: stripMap);
    }

    private static int[] ValidatePermutation(IReadOnlyList<int>? permutation, int expectedLength, string paramName)
    {
        if (permutation is null)
        {
            int[] identity = new int[expectedLength];
            for (int i = 0; i < expectedLength; i++)
            {
                identity[i] = i;
            }

            return identity;
        }

        if (permutation.Count != expectedLength)
        {
            throw new ArgumentException($"Permutation length ({permutation.Count}) must equal {expectedLength}.", paramName);
        }

        var seen = new bool[expectedLength];
        var result = new int[expectedLength];
        for (int i = 0; i < expectedLength; i++)
        {
            int idx = permutation[i];
            if (idx < 0 || idx >= expectedLength)
            {
                throw new ArgumentOutOfRangeException(paramName, idx, $"Permutation index must lie in [0, {expectedLength - 1}].");
            }

            if (seen[idx])
            {
                throw new ArgumentException($"Duplicate index {idx} in permutation.", paramName);
            }

            seen[idx] = true;
            result[i] = idx;
        }

        return result;
    }

    private static Dictionary<int, int> BuildBijectiveIdMap(
        IEnumerable<int> existingIds,
        IReadOnlyDictionary<int, int>? customMap,
        string paramName)
    {
        int[] ids = existingIds.ToArray();
        var map = new Dictionary<int, int>(ids.Length);

        if (customMap is null)
        {
            foreach (int id in ids)
            {
                map.Add(id, id);
            }

            return map;
        }

        var usedNewIds = new HashSet<int>();
        foreach (int oldId in ids)
        {
            if (!customMap.TryGetValue(oldId, out int newId))
            {
                throw new ArgumentException($"ID map is missing entry for existing ID '{oldId}'.", paramName);
            }

            if (!usedNewIds.Add(newId))
            {
                throw new ArgumentException($"ID map assigns duplicate target ID '{newId}'.", paramName);
            }

            map.Add(oldId, newId);
        }

        return map;
    }
}
