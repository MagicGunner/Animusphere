using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.MatrixAssembly;

/// <summary>
/// Canonical DOF reduction map for internal nodal fixities (<see cref="SectionNode.DofFlags"/>)
/// matching upstream <c>analysis/constr_BCFlag.m</c> and <c>analysis/cFSM/constr_user.m</c>
/// (<c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>).
/// <para>
/// Represents the orthonormal column-selection basis <c>R</c> of shape <c>(TotalDofCount, FreeDofCount)</c>
/// such that <c>d_full = R * d_free</c>, <c>R^T * R = I_free</c>,
/// <c>Kff = R^T * K * R</c>, and <c>Kgff = R^T * Kg * R</c>.
/// </para>
/// </summary>
public sealed class DofReductionMap
{
    private readonly int[] _freeToFull;
    private readonly int[] _fullToFree;
    private readonly int[] _fixedDofs;

    private DofReductionMap(
        DofMap dofMap,
        int[] freeToFull,
        int[] fullToFree,
        int[] fixedDofs)
    {
        DofMap = dofMap;
        _freeToFull = freeToFull;
        _fullToFree = fullToFree;
        _fixedDofs = fixedDofs;
        FreeToFullDofIndices = Array.AsReadOnly(freeToFull);
        FullToFreeDofIndices = Array.AsReadOnly(fullToFree);
        FixedDofIndices = Array.AsReadOnly(fixedDofs);
    }

    public DofMap DofMap { get; }
    public int TotalDofCount => DofMap.TotalDofCount;
    public int FreeDofCount => _freeToFull.Length;
    public int FixedDofCount => _fixedDofs.Length;

    /// <summary>True when all nodal DOFs are free (<c>BCFlag == 0</c>, <c>R == I</c>).</summary>
    public bool IsIdentity => FixedDofCount == 0;

    /// <summary>Strictly ascending full-space DOF indices retained in the reduced system.</summary>
    public IReadOnlyList<int> FreeToFullDofIndices { get; }

    /// <summary>Maps each full-space DOF index to its reduced index, or <c>-1</c> if fixed/eliminated.</summary>
    public IReadOnlyList<int> FullToFreeDofIndices { get; }

    /// <summary>Strictly ascending full-space DOF indices fixed to zero by <see cref="SectionNode.DofFlags"/>.</summary>
    public IReadOnlyList<int> FixedDofIndices { get; }

    /// <summary>
    /// Constructs a <see cref="DofReductionMap"/> from <paramref name="mesh"/> nodal DOF flags and
    /// <paramref name="dofMap"/>. Node ordering in <paramref name="dofMap"/> must match <paramref name="mesh"/>.
    /// </summary>
    public static DofReductionMap FromMeshNodalFixities(SectionMesh mesh, DofMap dofMap)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(dofMap);

        if (mesh.Nodes.Count != dofMap.NodeCount)
        {
            throw new ArgumentException(
                $"Mesh node count ({mesh.Nodes.Count}) does not match DofMap.NodeCount ({dofMap.NodeCount}).",
                nameof(dofMap));
        }

        for (int i = 0; i < mesh.Nodes.Count; i++)
        {
            if (mesh.Nodes[i].Id != dofMap.ExternalNodeIds[i])
            {
                throw new ArgumentException(
                    $"Mesh node ID '{mesh.Nodes[i].Id}' at index {i} does not match DofMap node ID '{dofMap.ExternalNodeIds[i]}'.",
                    nameof(dofMap));
            }
        }

        int total = dofMap.TotalDofCount;
        var fullToFree = new int[total];
        var freeList = new List<int>(total);
        var fixedList = new List<int>();

        for (int fullIndex = 0; fullIndex < total; fullIndex++)
        {
            DofEntry entry = dofMap.Resolve(fullIndex);
            NodeDofFlags flags = mesh.Nodes[entry.NodeIndex].DofFlags;
            bool isFree = entry.Kind switch
            {
                DofKind.U => flags.FreeU,
                DofKind.V => flags.FreeV,
                DofKind.W => flags.FreeW,
                DofKind.R => flags.FreeR,
                _ => throw new InvalidOperationException($"Unsupported DOF kind '{entry.Kind}'.")
            };

            if (isFree)
            {
                fullToFree[fullIndex] = freeList.Count;
                freeList.Add(fullIndex);
            }
            else
            {
                fullToFree[fullIndex] = -1;
                fixedList.Add(fullIndex);
            }
        }

        return new DofReductionMap(dofMap, freeList.ToArray(), fullToFree, fixedList.ToArray());
    }

    /// <summary>
    /// Builds the explicit dense constraint basis matrix <c>R</c> of shape <c>(TotalDofCount, FreeDofCount)</c>
    /// satisfying <c>R^T * R = I_free</c>.
    /// </summary>
    public DenseMatrixBuffer BuildReductionBasisMatrix(MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        if (FreeDofCount == 0)
        {
            throw new InvalidOperationException("Cannot build a reduction basis matrix when all DOFs are constrained (FreeDofCount == 0).");
        }

        int totalEntries = DenseMatrixBuffer.ValidateAndComputeElementCount(TotalDofCount, FreeDofCount);
        var buffer = new double[totalEntries];

        for (int freeCol = 0; freeCol < FreeDofCount; freeCol++)
        {
            int fullRow = _freeToFull[freeCol];
            int idx = DenseMatrixBuffer.ComputeFlatIndex(fullRow, freeCol, TotalDofCount, FreeDofCount, storageOrder);
            buffer[idx] = 1.0;
        }

        return DenseMatrixBuffer.WrapOwned(TotalDofCount, FreeDofCount, buffer, storageOrder);
    }

    /// <summary>Expands a reduced free-space vector to full space via <c>d_full = R * d_free</c>.</summary>
    public double[] ExpandReducedVector(ReadOnlySpan<double> reducedVector)
    {
        if (reducedVector.Length != FreeDofCount)
        {
            throw new ArgumentException(
                $"Reduced vector length ({reducedVector.Length}) must equal FreeDofCount ({FreeDofCount}).",
                nameof(reducedVector));
        }

        var full = new double[TotalDofCount];
        for (int i = 0; i < _freeToFull.Length; i++)
        {
            double val = reducedVector[i];
            if (!double.IsFinite(val))
            {
                throw new ArgumentException($"Reduced vector contains non-finite value at index {i}.", nameof(reducedVector));
            }

            full[_freeToFull[i]] = val;
        }

        return full;
    }

    /// <summary>Restricts a full-space vector to the free subspace via <c>d_free = R^T * d_full</c>.</summary>
    public double[] RestrictFullVector(ReadOnlySpan<double> fullVector)
    {
        if (fullVector.Length != TotalDofCount)
        {
            throw new ArgumentException(
                $"Full vector length ({fullVector.Length}) must equal TotalDofCount ({TotalDofCount}).",
                nameof(fullVector));
        }

        var reduced = new double[FreeDofCount];
        for (int i = 0; i < _freeToFull.Length; i++)
        {
            double val = fullVector[_freeToFull[i]];
            if (!double.IsFinite(val))
            {
                throw new ArgumentException($"Full vector contains non-finite value at index {_freeToFull[i]}.", nameof(fullVector));
            }

            reduced[i] = val;
        }

        return reduced;
    }

    internal ReadOnlySpan<int> FreeToFullSpan => _freeToFull;
}
