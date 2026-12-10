using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Contracts;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Double;

namespace Animusphere.Cufsm.Classification;

internal static class CfsmProjection
{
    internal static readonly CfsmProjectionDefinition Definition = new(
        ContractMetadata.PinnedUpstreamCommit, "R33-pilot-v1", "ST1/norm1/uncoupled1/natural1",
        "mode_class:GDLO-coefficient-L2/sum;cluster:displacement-orthonormal-block-Frobenius", "R33-v1");

    private static readonly CfsmModalGroup[] Groups =
        [CfsmModalGroup.Global, CfsmModalGroup.Distortional, CfsmModalGroup.Local, CfsmModalGroup.Other];

    internal static Matrix<double> Frame(Matrix<double> vectors)
    {
        // Normalize each column before the rank test, independently of solver normalization.
        var normalized = vectors.Clone();
        for (int j = 0; j < vectors.ColumnCount; j++)
        {
            var v = vectors.Column(j);
            double scale = v.AbsoluteMaximum();
            if (!double.IsFinite(scale) || scale == 0)
                throw new InvalidDataException("A displacement column has no finite direction.");
            v /= scale;
            normalized.SetColumn(j, v / v.L2Norm());
        }
        var svd = normalized.Svd();
        if (svd.S.Count < vectors.ColumnCount || svd.S.Minimum() <= 1e-12 * svd.S.Maximum())
            throw new InvalidDataException("The displacement subspace is rank deficient.");
        return svd.U.SubMatrix(0, vectors.RowCount, 0, vectors.ColumnCount);
    }

    internal static (CfsmGroupContribution[] Groups, double Residual) Decompose(
        Matrix<double> basis, int[] ranks, Matrix<double> vectors)
    {
        if (ranks.Length != 4 || ranks.Any(r => r <= 0) || ranks.Sum(r => (long)r) != basis.ColumnCount ||
            basis.RowCount != basis.ColumnCount || vectors.RowCount != basis.RowCount ||
            vectors.ColumnCount < 1 || vectors.ColumnCount > vectors.RowCount ||
            basis.Enumerate().Any(v => !double.IsFinite(v)) || vectors.Enumerate().Any(v => !double.IsFinite(v)))
            throw new InvalidDataException("GDLO basis dimensions, group sizes or displacement metric inputs are invalid.");
        var solver = basis.Svd();
        if (!(solver.S.Minimum() > 1e-12 * solver.S.Maximum()))
            throw new InvalidDataException("The declared complete GDLO basis has insufficient rank.");

        var frame = Frame(vectors);
        bool single = vectors.ColumnCount == 1;
        double scale = single ? vectors.Column(0).AbsoluteMaximum() : 1;
        var target = single ? vectors / scale : frame;
        var coefficients = solver.Solve(target);
        double residual = (basis * coefficients - target).FrobeniusNorm() / target.FrobeniusNorm();
        if (!double.IsFinite(residual) || residual > 1e-10)
            throw new InvalidDataException("The relative displacement reconstruction residual exceeds tolerance.");

        int start = 0;
        var norms = new double[4];
        var components = new ReadOnlyMemory<double>?[4];
        for (int g = 0; g < ranks.Length; g++)
        {
            var block = coefficients.SubMatrix(start, ranks[g], 0, target.ColumnCount);
            norms[g] = block.FrobeniusNorm();
            if (single)
            {
                var component = (basis.SubMatrix(0, basis.RowCount, start, ranks[g]) * block.Column(0)) * scale;
                if (component.Any(x => !double.IsFinite(x)))
                    throw new InvalidDataException("A raw displacement component cannot be represented.");
                components[g] = component.ToArray();
            }
            start += ranks[g];
        }
        double total = norms.Sum();
        if (!(total > 0 && double.IsFinite(total)))
            throw new InvalidDataException("The GDLO coefficient metric has no finite positive total.");
        return (Groups.Select((group, i) => new CfsmGroupContribution(group, 100 * (norms[i] / total),
            ranks[i], components[i])).ToArray(), residual);
    }

    internal static double Angle(Matrix<double> target, Matrix<double> reference)
    {
        var q = Frame(target);
        var r = Frame(reference);
        if (q.ColumnCount != r.ColumnCount)
            throw new InvalidDataException("The trusted subspaces have different dimensions.");
        // sin(theta_max) avoids acos precision loss near zero.
        return Math.Asin(Math.Min(1, (q - r * (r.TransposeThisAndMultiply(q))).L2Norm()));
    }
}
