namespace Animusphere.Cufsm.Engineering;

public enum DofKind
{
    /// <summary>In-plane cross-section displacement along x.</summary>
    U = 0,

    /// <summary>Longitudinal displacement along y.</summary>
    V = 1,

    /// <summary>Out-of-plane cross-section displacement along z.</summary>
    W = 2,

    /// <summary>Local strip normal-slope rotation (Hermite slope, not blindly global +y rotation).</summary>
    R = 3
}

public readonly record struct DofEntry(
    int GlobalIndex,
    int TermSlotIndex,
    int TermNumber,
    int NodeIndex,
    int ExternalNodeId,
    DofKind Kind);

/// <summary>
/// Frozen CUFSM global DOF mapping matching upstream analysis/assemble.m and plotters/dispshp2.m.
/// For n nodes and p ordered positive longitudinal terms m_0 &lt; m_1 &lt; ... &lt; m_{p-1}:
/// total DOFs = 4 * n * p.
/// Within term slot t (offset 4*n*t):
///   [0 .. 2n-1]  : U_0, V_0, U_1, V_1, ..., U_{n-1}, V_{n-1}
///   [2n .. 4n-1] : W_0, R_0, W_1, R_1, ..., W_{n-1}, R_{n-1}
/// Sparse term numbers (e.g., [1, 3, 5]) are indexed strictly by TermSlotIndex, never by TermNumber directly.
/// </summary>
public sealed class DofMap
{
    private readonly int[] _externalNodeIds;
    private readonly int[] _longitudinalTerms;
    private readonly Dictionary<int, int> _externalNodeIdToIndex;
    private readonly Dictionary<int, int> _termNumberToSlotIndex;

    private DofMap(
        int[] externalNodeIds,
        int[] longitudinalTerms,
        Dictionary<int, int> externalNodeIdToIndex,
        Dictionary<int, int> termNumberToSlotIndex)
    {
        _externalNodeIds = externalNodeIds;
        ExternalNodeIds = Array.AsReadOnly(externalNodeIds);
        _longitudinalTerms = longitudinalTerms;
        LongitudinalTerms = Array.AsReadOnly(longitudinalTerms);
        _externalNodeIdToIndex = externalNodeIdToIndex;
        _termNumberToSlotIndex = termNumberToSlotIndex;
    }

    public int NodeCount => _externalNodeIds.Length;
    public int TermCount => _longitudinalTerms.Length;
    public int DofsPerTerm => 4 * NodeCount;
    public int TotalDofCount => 4 * NodeCount * TermCount;

    public IReadOnlyList<int> ExternalNodeIds { get; }
    public IReadOnlyList<int> LongitudinalTerms { get; }

    public static DofMap Create(IReadOnlyList<int> externalNodeIds, IReadOnlyList<int> longitudinalTerms)
    {
        ArgumentNullException.ThrowIfNull(externalNodeIds);
        ArgumentNullException.ThrowIfNull(longitudinalTerms);

        if (externalNodeIds.Count == 0)
        {
            throw new ArgumentException("At least one node is required to construct a DofMap.", nameof(externalNodeIds));
        }

        if (longitudinalTerms.Count == 0)
        {
            throw new ArgumentException("At least one positive longitudinal term is required.", nameof(longitudinalTerms));
        }

        if ((long)externalNodeIds.Count * longitudinalTerms.Count > int.MaxValue / 4)
            throw new ArgumentOutOfRangeException(nameof(longitudinalTerms), "DOF count exceeds index capacity.");

        var nodeCopy = new int[externalNodeIds.Count];
        var nodeLookup = new Dictionary<int, int>(externalNodeIds.Count);
        for (int i = 0; i < externalNodeIds.Count; i++)
        {
            int nodeId = externalNodeIds[i];
            if (!nodeLookup.TryAdd(nodeId, i))
            {
                throw new ArgumentException($"Duplicate external node ID '{nodeId}' detected.", nameof(externalNodeIds));
            }

            nodeCopy[i] = nodeId;
        }

        var termCopy = new int[longitudinalTerms.Count];
        var termLookup = new Dictionary<int, int>(longitudinalTerms.Count);
        int previousTerm = 0;
        for (int t = 0; t < longitudinalTerms.Count; t++)
        {
            int m = longitudinalTerms[t];
            if (m <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(longitudinalTerms), m, "Longitudinal term numbers must be positive integers (>= 1).");
            }

            if (t > 0 && m <= previousTerm)
            {
                throw new ArgumentException(
                    $"Longitudinal terms must be strictly ascending without duplicates (found {m} after {previousTerm}).",
                    nameof(longitudinalTerms));
            }

            termLookup.Add(m, t);
            termCopy[t] = m;
            previousTerm = m;
        }

        return new DofMap(nodeCopy, termCopy, nodeLookup, termLookup);
    }

    public int GetIndexBySlot(int termSlotIndex, int nodeIndex, DofKind kind)
    {
        if ((uint)termSlotIndex >= (uint)TermCount)
        {
            throw new ArgumentOutOfRangeException(nameof(termSlotIndex), termSlotIndex, $"Term slot index must be in [0, {TermCount - 1}].");
        }

        if ((uint)nodeIndex >= (uint)NodeCount)
        {
            throw new ArgumentOutOfRangeException(nameof(nodeIndex), nodeIndex, $"Node index must be in [0, {NodeCount - 1}].");
        }

        int termBase = termSlotIndex * DofsPerTerm;
        return kind switch
        {
            DofKind.U => termBase + (2 * nodeIndex),
            DofKind.V => termBase + (2 * nodeIndex) + 1,
            DofKind.W => termBase + (2 * NodeCount) + (2 * nodeIndex),
            DofKind.R => termBase + (2 * NodeCount) + (2 * nodeIndex) + 1,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported DOF kind.")
        };
    }

    public int GetIndexByTermNumber(int termNumber, int nodeIndex, DofKind kind)
    {
        if (!_termNumberToSlotIndex.TryGetValue(termNumber, out int slotIndex))
        {
            throw new KeyNotFoundException($"Longitudinal term m={termNumber} is not present in this DofMap.");
        }

        return GetIndexBySlot(slotIndex, nodeIndex, kind);
    }

    public int GetIndexByExternalNodeId(int termNumber, int externalNodeId, DofKind kind)
    {
        if (!_externalNodeIdToIndex.TryGetValue(externalNodeId, out int nodeIndex))
        {
            throw new KeyNotFoundException($"External node ID '{externalNodeId}' is not present in this DofMap.");
        }

        return GetIndexByTermNumber(termNumber, nodeIndex, kind);
    }

    public bool TryGetNodeIndex(int externalNodeId, out int nodeIndex)
        => _externalNodeIdToIndex.TryGetValue(externalNodeId, out nodeIndex);

    public bool TryGetTermSlotIndex(int termNumber, out int termSlotIndex)
        => _termNumberToSlotIndex.TryGetValue(termNumber, out termSlotIndex);

    public DofEntry Resolve(int globalDofIndex)
    {
        if (!TryResolve(globalDofIndex, out DofEntry entry))
        {
            throw new ArgumentOutOfRangeException(nameof(globalDofIndex), globalDofIndex, $"Global DOF index must be in [0, {TotalDofCount - 1}].");
        }

        return entry;
    }

    public bool TryResolve(int globalDofIndex, out DofEntry entry)
    {
        if ((uint)globalDofIndex >= (uint)TotalDofCount)
        {
            entry = default;
            return false;
        }

        int termSlotIndex = globalDofIndex / DofsPerTerm;
        int withinTerm = globalDofIndex % DofsPerTerm;
        int halfBlock = 2 * NodeCount;

        int nodeIndex;
        DofKind kind;
        if (withinTerm < halfBlock)
        {
            nodeIndex = withinTerm / 2;
            kind = (withinTerm % 2 == 0) ? DofKind.U : DofKind.V;
        }
        else
        {
            int bendingOffset = withinTerm - halfBlock;
            nodeIndex = bendingOffset / 2;
            kind = (bendingOffset % 2 == 0) ? DofKind.W : DofKind.R;
        }

        entry = new DofEntry(
            GlobalIndex: globalDofIndex,
            TermSlotIndex: termSlotIndex,
            TermNumber: _longitudinalTerms[termSlotIndex],
            NodeIndex: nodeIndex,
            ExternalNodeId: _externalNodeIds[nodeIndex],
            Kind: kind);
        return true;
    }
}
