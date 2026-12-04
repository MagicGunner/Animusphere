using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.B;

public sealed class DofMapTests
{
    [Fact]
    public void SingleTermDofMap_MatchesUpstreamAssembleLayout()
    {
        // 3 nodes with arbitrary external IDs, m = [1] -> 4 * 3 * 1 = 12 DOFs:
        // [0..5] : U0, V0, U1, V1, U2, V2
        // [6..11]: W0, R0, W1, R1, W2, R2
        DofMap map = DofMap.Create([101, 205, 309], [1]);

        Assert.Equal(3, map.NodeCount);
        Assert.Equal(1, map.TermCount);
        Assert.Equal(12, map.DofsPerTerm);
        Assert.Equal(12, map.TotalDofCount);

        Assert.Equal(0, map.GetIndexByExternalNodeId(1, 101, DofKind.U));
        Assert.Equal(1, map.GetIndexByExternalNodeId(1, 101, DofKind.V));
        Assert.Equal(2, map.GetIndexByExternalNodeId(1, 205, DofKind.U));
        Assert.Equal(3, map.GetIndexByExternalNodeId(1, 205, DofKind.V));
        Assert.Equal(4, map.GetIndexByExternalNodeId(1, 309, DofKind.U));
        Assert.Equal(5, map.GetIndexByExternalNodeId(1, 309, DofKind.V));

        Assert.Equal(6, map.GetIndexByExternalNodeId(1, 101, DofKind.W));
        Assert.Equal(7, map.GetIndexByExternalNodeId(1, 101, DofKind.R));
        Assert.Equal(8, map.GetIndexByExternalNodeId(1, 205, DofKind.W));
        Assert.Equal(9, map.GetIndexByExternalNodeId(1, 205, DofKind.R));
        Assert.Equal(10, map.GetIndexByExternalNodeId(1, 309, DofKind.W));
        Assert.Equal(11, map.GetIndexByExternalNodeId(1, 309, DofKind.R));
    }

    [Fact]
    public void SparseLongitudinalTerms_IndexBySlotNotByTermNumberDirectly()
    {
        // 2 nodes, sparse terms m = [1, 3, 7] -> 4 * 2 * 3 = 24 DOFs.
        DofMap map = DofMap.Create([10, 20], [1, 3, 7]);

        Assert.Equal(24, map.TotalDofCount);
        Assert.Equal(8, map.DofsPerTerm);

        // Term m = 3 is slot 1 -> base offset = 8
        Assert.Equal(8, map.GetIndexByTermNumber(3, 0, DofKind.U));
        Assert.Equal(9, map.GetIndexByTermNumber(3, 0, DofKind.V));
        Assert.Equal(12, map.GetIndexByTermNumber(3, 0, DofKind.W));
        Assert.Equal(13, map.GetIndexByTermNumber(3, 0, DofKind.R));

        // Term m = 7 is slot 2 -> base offset = 16
        Assert.Equal(18, map.GetIndexByTermNumber(7, 1, DofKind.U));
        Assert.Equal(19, map.GetIndexByTermNumber(7, 1, DofKind.V));
        Assert.Equal(22, map.GetIndexByTermNumber(7, 1, DofKind.W));
        Assert.Equal(23, map.GetIndexByTermNumber(7, 1, DofKind.R));

        // Every global index must round-trip bijectively through Resolve -> GetIndexByExternalNodeId.
        for (int g = 0; g < map.TotalDofCount; g++)
        {
            DofEntry entry = map.Resolve(g);
            Assert.Equal(g, entry.GlobalIndex);
            Assert.Equal(g, map.GetIndexByExternalNodeId(entry.TermNumber, entry.ExternalNodeId, entry.Kind));
            Assert.Equal(g, map.GetIndexBySlot(entry.TermSlotIndex, entry.NodeIndex, entry.Kind));
        }

        Assert.False(map.TryResolve(-1, out _));
        Assert.False(map.TryResolve(24, out _));
        Assert.Throws<KeyNotFoundException>(() => map.GetIndexByTermNumber(2, 0, DofKind.U));
    }

    [Fact]
    public void DofMap_RejectsInvalidNodesOrTerms()
    {
        Assert.Throws<ArgumentException>(() => DofMap.Create([], [1]));
        Assert.Throws<ArgumentException>(() => DofMap.Create([1, 2], []));
        Assert.Throws<ArgumentException>(() => DofMap.Create([1, 1], [1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => DofMap.Create([1, 2], [0, 1]));
        Assert.Throws<ArgumentException>(() => DofMap.Create([1, 2], [1, 1]));
        Assert.Throws<ArgumentException>(() => DofMap.Create([1, 2], [3, 1]));
    }
}
