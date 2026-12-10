using MathNet.Numerics.LinearAlgebra;

namespace Animusphere.Cufsm.Analysis;

/// <summary>Column space of one complete group of physical displacement fields on the same weighted sample grid.</summary>
public sealed class DisplacementSubspace
{
    private readonly Matrix<double> _basis;

    private DisplacementSubspace(Matrix<double> basis) => _basis = basis;

    /// <summary>Returns null on rank loss. Columns must use one coordinate system and identical quadrature weights.</summary>
    public static DisplacementSubspace? FromColumns(IEnumerable<double[]> columns)
    {
        var field = Matrix<double>.Build.DenseOfColumnArrays(columns);
        if (field.ColumnCount == 0 || field.RowCount < field.ColumnCount) return null;
        if (field.ColumnCount == 1)
        {
            double norm = field.Column(0).L2Norm();
            return norm > 0 && double.IsFinite(norm) ? new(field / norm) : null;
        }
        var svd = field.Svd(true);
        return svd.S[^1] > 1e-10 * svd.S[0] ? new(svd.U.SubMatrix(0, field.RowCount, 0, field.ColumnCount)) : null;
    }

    /// <summary>Squared minimum canonical correlation. A single column gives ordinary MAC.</summary>
    public double Similarity(DisplacementSubspace other)
    {
        if (!SameSize(other)) return 0;
        if (_basis.ColumnCount == 1)
            return Math.Min(1, Math.Pow(_basis.Column(0).DotProduct(other._basis.Column(0)), 2));
        return Math.Pow(Math.Cos(MaximumPrincipalAngle(other)), 2);
    }

    /// <summary>Largest principal angle in radians, computed from the orthogonal residual for accuracy at small angles.</summary>
    public double MaximumPrincipalAngle(DisplacementSubspace other)
    {
        if (!SameSize(other)) throw new ArgumentException("Field dimensions and subspace ranks must agree.", nameof(other));
        var b = other._basis;
        return Math.Asin(Math.Min(1, (b - _basis * _basis.TransposeThisAndMultiply(b)).L2Norm()));
    }

    private bool SameSize(DisplacementSubspace other) =>
        _basis.RowCount == other._basis.RowCount && _basis.ColumnCount == other._basis.ColumnCount;
}
