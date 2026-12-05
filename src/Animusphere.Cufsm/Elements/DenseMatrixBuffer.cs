using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Elements;

/// <summary>
/// Quantitative symmetry and scale summary of a square dense matrix.
/// </summary>
public readonly record struct MatrixSymmetryMetrics(
    double MaxAbsAsymmetry,
    double RelativeFrobeniusAsymmetry,
    double FrobeniusNorm,
    double MaxAbsEntry);

/// <summary>
/// Immutable, third-party-agnostic dense 2D matrix buffer backed by a flat double-precision array.
/// Supports explicit row-major or column-major storage so matrices can be compared directly against
/// frozen MATLAB binary fixtures (column-major) and passed to <see cref="DebugMatrixSnapshot"/> or
/// <see cref="GeneralizedEigenProblem"/> without exposing third-party matrix library types.
/// </summary>
public sealed class DenseMatrixBuffer
{
    private readonly double[] _values;

    private DenseMatrixBuffer(int rowCount, int columnCount, MatrixStorageOrder storageOrder, double[] values)
    {
        RowCount = rowCount;
        ColumnCount = columnCount;
        StorageOrder = storageOrder;
        _values = values;
    }

    public int RowCount { get; }
    public int ColumnCount { get; }
    public MatrixStorageOrder StorageOrder { get; }
    public bool IsSquare => RowCount == ColumnCount;
    public int Length => _values.Length;

    /// <summary>Read-only view of the underlying contiguous buffer in <see cref="StorageOrder"/>.</summary>
    public ReadOnlyMemory<double> Values => _values;

    public double this[int row, int column]
    {
        get
        {
            ValidateIndices(row, column);
            return _values[GetFlatIndex(row, column)];
        }
    }

    /// <summary>
    /// Creates an immutable <see cref="DenseMatrixBuffer"/> by copying <paramref name="values"/> and validating
    /// dimensions, storage order, and finiteness of every entry.
    /// </summary>
    public static DenseMatrixBuffer Create(
        int rowCount,
        int columnCount,
        ReadOnlySpan<double> values,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        long expectedLength = ValidateDimensions(rowCount, columnCount, storageOrder);
        if (values.Length != expectedLength)
        {
            throw new ArgumentException(
                $"Buffer length ({values.Length}) must equal rowCount * columnCount ({expectedLength}).",
                nameof(values));
        }

        var copy = values.ToArray();
        ValidateAllFinite(copy);
        return new DenseMatrixBuffer(rowCount, columnCount, storageOrder, copy);
    }

    /// <summary>
    /// Wraps an internally allocated array without an extra copy after validating finiteness.
    /// Callers must never mutate <paramref name="ownedBuffer"/> after passing it here.
    /// </summary>
    internal static DenseMatrixBuffer WrapOwned(
        int rowCount,
        int columnCount,
        double[] ownedBuffer,
        MatrixStorageOrder storageOrder = MatrixStorageOrder.ColumnMajor)
    {
        long expectedLength = ValidateDimensions(rowCount, columnCount, storageOrder);
        if (ownedBuffer.Length != expectedLength)
        {
            throw new ArgumentException(
                $"Buffer length ({ownedBuffer.Length}) must equal rowCount * columnCount ({expectedLength}).",
                nameof(ownedBuffer));
        }

        ValidateAllFinite(ownedBuffer);
        return new DenseMatrixBuffer(rowCount, columnCount, storageOrder, ownedBuffer);
    }

    /// <summary>
    /// Computes the flat index into a buffer of shape (<paramref name="rowCount"/>, <paramref name="columnCount"/>)
    /// for the specified <paramref name="storageOrder"/>.
    /// </summary>
    public static int ComputeFlatIndex(int row, int column, int rowCount, int columnCount, MatrixStorageOrder storageOrder)
        => storageOrder == MatrixStorageOrder.ColumnMajor
            ? (column * rowCount) + row
            : (row * columnCount) + column;

    /// <summary>
    /// Validates that <paramref name="rowCount"/> * <paramref name="columnCount"/> fits safely in a single managed array.
    /// </summary>
    public static int ValidateAndComputeElementCount(int rowCount, int columnCount)
    {
        if (rowCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(rowCount), rowCount, "Matrix row count must be >= 1.");
        }

        if (columnCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(columnCount), columnCount, "Matrix column count must be >= 1.");
        }

        long count = (long)rowCount * columnCount;
        if (count > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(columnCount),
                count,
                $"Dense matrix element count ({rowCount} x {columnCount} = {count}) exceeds managed array capacity ({Array.MaxLength}).");
        }

        return (int)count;
    }

    /// <summary>
    /// Returns a buffer with the requested <paramref name="targetOrder"/> (returns <c>this</c> if already matching).
    /// </summary>
    public DenseMatrixBuffer ToStorageOrder(MatrixStorageOrder targetOrder)
    {
        if (!Enum.IsDefined(targetOrder))
        {
            throw new ArgumentOutOfRangeException(nameof(targetOrder), targetOrder, "Unknown matrix storage order.");
        }

        if (targetOrder == StorageOrder)
        {
            return this;
        }

        var converted = new double[_values.Length];
        for (int col = 0; col < ColumnCount; col++)
        {
            for (int row = 0; row < RowCount; row++)
            {
                int src = GetFlatIndex(row, col);
                int dst = ComputeFlatIndex(row, col, RowCount, ColumnCount, targetOrder);
                converted[dst] = _values[src];
            }
        }

        return new DenseMatrixBuffer(RowCount, ColumnCount, targetOrder, converted);
    }

    /// <summary>
    /// Computes symmetry deviation and norm diagnostics for a square matrix.
    /// </summary>
    public MatrixSymmetryMetrics ComputeSymmetryMetrics()
    {
        if (!IsSquare)
        {
            throw new InvalidOperationException(
                $"Symmetry metrics require a square matrix, but dimensions are {RowCount} x {ColumnCount}.");
        }

        int n = RowCount;
        double maxAbsEntry = 0.0;
        double frobSq = 0.0;
        double maxAbsAsym = 0.0;
        double asymFrobSq = 0.0;

        for (int col = 0; col < n; col++)
        {
            for (int row = 0; row < n; row++)
            {
                double val = _values[GetFlatIndex(row, col)];
                double absVal = Math.Abs(val);
                if (absVal > maxAbsEntry)
                {
                    maxAbsEntry = absVal;
                }

                frobSq += val * val;

                if (row > col)
                {
                    double transposeVal = _values[GetFlatIndex(col, row)];
                    double diff = Math.Abs(val - transposeVal);
                    if (diff > maxAbsAsym)
                    {
                        maxAbsAsym = diff;
                    }

                    // Count both (row, col) and (col, row) contributions to ||M - M^T||_F^2.
                    asymFrobSq += 2.0 * diff * diff;
                }
            }
        }

        double frobNorm = Math.Sqrt(frobSq);
        double asymFrobNorm = Math.Sqrt(asymFrobSq);
        double relFrobAsym = frobNorm > 0.0 ? asymFrobNorm / frobNorm : 0.0;

        return new MatrixSymmetryMetrics(
            MaxAbsAsymmetry: maxAbsAsym,
            RelativeFrobeniusAsymmetry: relFrobAsym,
            FrobeniusNorm: frobNorm,
            MaxAbsEntry: maxAbsEntry);
    }

    /// <summary>
    /// Returns the explicit symmetric part <c>0.5 * (M + M^T)</c> without mutating the source matrix.
    /// </summary>
    public DenseMatrixBuffer CreateSymmetrizedCopy()
    {
        if (!IsSquare)
        {
            throw new InvalidOperationException(
                $"Symmetrization requires a square matrix, but dimensions are {RowCount} x {ColumnCount}.");
        }

        int n = RowCount;
        var sym = new double[_values.Length];
        for (int col = 0; col < n; col++)
        {
            sym[GetFlatIndex(col, col)] = _values[GetFlatIndex(col, col)];
            for (int row = col + 1; row < n; row++)
            {
                int idxRC = GetFlatIndex(row, col);
                int idxCR = GetFlatIndex(col, row);
                double avg = 0.5 * (_values[idxRC] + _values[idxCR]);
                sym[idxRC] = avg;
                sym[idxCR] = avg;
            }
        }

        return new DenseMatrixBuffer(n, n, StorageOrder, sym);
    }

    /// <summary>
    /// Extracts a copy of the matrix as a 2D array for inspection and test diagnostics.
    /// </summary>
    public double[,] ToArray2D()
    {
        var result = new double[RowCount, ColumnCount];
        for (int col = 0; col < ColumnCount; col++)
        {
            for (int row = 0; row < RowCount; row++)
            {
                result[row, col] = _values[GetFlatIndex(row, col)];
            }
        }

        return result;
    }

    /// <summary>
    /// Creates an in-memory <see cref="DebugMatrixSnapshot"/> referencing this immutable buffer.
    /// </summary>
    public DebugMatrixSnapshot ToDebugSnapshot(
        string caseId,
        AnalysisStage stage,
        string matrixName,
        DofMap? dofMap,
        string scaleDescription)
    {
        if (string.IsNullOrWhiteSpace(caseId))
        {
            throw new ArgumentException("Case ID must be non-empty.", nameof(caseId));
        }

        if (string.IsNullOrWhiteSpace(matrixName))
        {
            throw new ArgumentException("Matrix name must be non-empty.", nameof(matrixName));
        }

        if (string.IsNullOrWhiteSpace(scaleDescription))
        {
            throw new ArgumentException("Scale description must be non-empty.", nameof(scaleDescription));
        }

        return new DebugMatrixSnapshot(
            CaseId: caseId,
            Stage: stage,
            MatrixName: matrixName,
            RowCount: RowCount,
            ColumnCount: ColumnCount,
            StorageOrder: StorageOrder,
            Values: Values,
            DofMap: dofMap,
            ScaleDescription: scaleDescription);
    }

    internal ReadOnlySpan<double> AsSpan() => _values;

    private int GetFlatIndex(int row, int column)
        => ComputeFlatIndex(row, column, RowCount, ColumnCount, StorageOrder);

    private void ValidateIndices(int row, int column)
    {
        if ((uint)row >= (uint)RowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(row), row, $"Row index must be in [0, {RowCount - 1}].");
        }

        if ((uint)column >= (uint)ColumnCount)
        {
            throw new ArgumentOutOfRangeException(nameof(column), column, $"Column index must be in [0, {ColumnCount - 1}].");
        }
    }

    private static long ValidateDimensions(int rowCount, int columnCount, MatrixStorageOrder storageOrder)
    {
        if (!Enum.IsDefined(storageOrder))
        {
            throw new ArgumentOutOfRangeException(nameof(storageOrder), storageOrder, "Unknown matrix storage order.");
        }

        return ValidateAndComputeElementCount(rowCount, columnCount);
    }

    private static void ValidateAllFinite(ReadOnlySpan<double> buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            if (!double.IsFinite(buffer[i]))
            {
                throw new ArgumentException(
                    $"Matrix contains non-finite value ({buffer[i]}) at flat index {i}.",
                    nameof(buffer));
            }
        }
    }
}
