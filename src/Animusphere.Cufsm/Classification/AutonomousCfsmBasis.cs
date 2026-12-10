using System.Globalization;
using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Section;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Double;

namespace Animusphere.Cufsm.Classification;

internal sealed record AutonomousBasisResult(Matrix<double> Basis, int[] Ranks, double ConditionNumber,
    double ConstraintResidual, string Audit);

/// <summary>
/// Natural, uncoupled cFSM basis on the verified five-flat-wall lipped C. CUFSM MIT,
/// ab449cef8d05bb489df591d2e5b4e74571a793f5, analysis/cFSM/{base_column,yDOFs,
/// constr_xz_y,constr_planar_xz,klocal_transv,base_vectors,base_update}. See reference/licenses/CUFSM-MIT.txt.
/// Column order is G,D,L,O. Rows are the original m=1 order [u1,v1,...,un,vn,w1,theta1,...,wn,thetan].
/// </summary>
internal static class AutonomousCfsmBasis
{
    private const double RelativeRankCutoff = 1e-12;
    private const double MaximumCondition = 1e8;
    private const double MaximumEquilibratedCondition = 1e10;
    private const double ConstraintTolerance = 1e-8;

    internal static AutonomousBasisResult Build(SectionMesh mesh, MaterialDefinition material,
        double halfWavelengthMm, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!K2VerificationDomain.MatchesEditorMesh(mesh, material.Id) ||
            material.Model != MaterialModel.IsotropicLinearElastic ||
            !double.IsFinite(halfWavelengthMm) || halfWavelengthMm <= 0)
            throw new InvalidDataException("Requires a verified open sharp equal-flange lipped C and positive half-wavelength.");

        int n = mesh.Nodes.Count;
        int[] path = DirectedPath(mesh);
        var nodes = path.Select(i => mesh.Nodes[i]).ToArray();
        // MatchesEditorMesh verifies each actual edge against the five oriented flats and their subdivisions.
        int[] main = Enumerable.Range(0, 6).Select(i => i * ((n - 1) / 5)).ToArray();
        int[] corners = main[1..^1];
        int[] sub = Enumerable.Range(0, n).Except(main).ToArray();
        double thickness = mesh.Strips[0].ThicknessMm;
        var mass = WallMass(nodes, main, thickness);
        var fields = WarpingFields(mesh, nodes, main, mass, token);

        var basis = DenseMatrix.Create(4 * n, 4 * n, 0);
        var cornerValues = DenseMatrix.Create(2 * corners.Length, 6, 0);
        double inverseWaveNumber = halfWavelengthMm / Math.PI;
        double shearResidual = 0;
        for (int wall = 0; wall < 5; wall++)
        {
            int start = main[wall], end = main[wall + 1];
            var (width, _, _) = Edge(nodes[start], nodes[end]);
            for (int i = start; i <= end; i++)
            {
                double f = double.Hypot(nodes[i].XMm - nodes[start].XMm, nodes[i].ZMm - nodes[start].ZMm) / width;
                for (int j = 0; j < 6; j++)
                    basis[2 * path[i] + 1, j] = (1 - f) * fields[wall, j] + f * fields[wall + 1, j];
            }
        }
        for (int k = 0; k < corners.Length; k++)
        {
            var (width1, c1, s1) = Edge(nodes[main[k]], nodes[main[k + 1]]);
            var (width2, c2, s2) = Edge(nodes[main[k + 1]], nodes[main[k + 2]]);
            double determinant = c1 * s2 - s1 * c2;
            if (Math.Abs(determinant) < 1e-10) throw new InvalidDataException("Degenerate wall junction.");
            for (int j = 0; j < 6; j++)
            {
                double q1 = (fields[k, j] - fields[k + 1, j]) / width1;
                double q2 = (fields[k + 1, j] - fields[k + 2, j]) / width2;
                double u = (q1 * s2 - q2 * s1) / determinant;
                double w = (c1 * q2 - c2 * q1) / determinant;
                cornerValues[2 * k, j] = u;
                cornerValues[2 * k + 1, j] = w;
                double norm = Math.Max(Math.Abs(q1) + Math.Abs(q2), double.Epsilon);
                shearResidual = Math.Max(shearResidual,
                    (Math.Abs(c1 * u + s1 * w - q1) + Math.Abs(c2 * u + s2 * w - q2)) / norm);
            }
        }

        var planar = CompletePlanar(nodes, thickness, material, corners, cornerValues, token);
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < 6; j++)
            {
                basis[2 * path[i], j] = planar.Values[3 * i, j] * inverseWaveNumber;
                basis[2 * n + 2 * path[i], j] = planar.Values[3 * i + 1, j] * inverseWaveNumber;
                basis[2 * n + 2 * path[i] + 1, j] = planar.Values[3 * i + 2, j] * inverseWaveNumber;
            }
        }

        // L: every nodal rotation plus normal translations at free tips and intermediate nodes.
        int col = 6;
        foreach (int i in main.Concat(sub))
            basis[2 * n + 2 * path[i] + 1, col++] = 1;
        foreach (int i in new[] { 0, n - 1 }.Concat(sub))
        {
            int e = Math.Max(0, i - 1);
            var (_, c, s) = Edge(nodes[e], nodes[e + 1]);
            basis[2 * path[i], col] = -s;
            basis[2 * n + 2 * path[i], col++] = c;
        }

        // ST: longitudinal differences, followed by CUFSM's signed transverse differences.
        int other = col;
        for (int i = 0; i < n - 1; i++)
        {
            var (_, c, s) = Edge(nodes[i], nodes[i + 1]);
            int a = 2 * path[i], b = 2 * path[i + 1];
            basis[a + 1, other + i] = 0.5;
            basis[b + 1, other + i] = -0.5;
            int t = other + n - 1 + i;
            basis[a, t] = -0.5 * c;
            basis[b, t] = 0.5 * c;
            basis[2 * n + a, t] = 0.5 * s;
            basis[2 * n + b, t] = -0.5 * s;
        }
        int[] ranks = [4, 2, 2 * n - 4, 2 * n - 2];
        for (int j = 0; j < basis.ColumnCount; j++)
        {
            var vector = basis.Column(j);
            double norm = vector.L2Norm();
            if (!(norm > 0 && double.IsFinite(norm))) throw new InvalidDataException("Invalid natural-basis column.");
            basis.SetColumn(j, vector / norm);
        }
        double residual = Math.Max(planar.Residual, shearResidual);
        if (!(residual <= ConstraintTolerance))
            throw new InvalidDataException("Transverse equilibrium or corner shear compatibility exceeds 1e-8.");
        int offset = 0;
        var groupConditions = new List<string>();
        foreach (int dim in ranks)
        {
            token.ThrowIfCancellationRequested();
            double groupCondition = CheckRank(basis.SubMatrix(0, 4 * n, offset, dim), dim);
            groupConditions.Add(groupCondition.ToString("G8", CultureInfo.InvariantCulture));
            offset += dim;
        }
        token.ThrowIfCancellationRequested();
        double condition = CheckRank(basis, 4 * n);
        string NodeIds(IEnumerable<int> indexes) => string.Join(",", indexes.Select(i => nodes[i].Id));
        string audit = FormattableString.Invariant($"Natural ST/norm1/uncoupled/natural, Euclidean raw DOFs. End IDs [{NodeIds([0,n-1])}], corner IDs [{NodeIds(corners)}], sub IDs [{NodeIds(sub)}]. Path-to-raw node indices (zero based) [{string.Join(",", path)}], row indices (u,v,w,theta)=(2i,2i+1,2n+2i,2n+2i+1). All {4*n} DOFs free. GDLO dimensions/ranks [{string.Join(",", ranks)}], joint rank {4*n}, kappa2(G,D,L,O) [{string.Join(",", groupConditions)}], joint kappa2 {condition:G8}, equilibrated Kpp kappa2 {planar.Condition:G8}, constraint residual {residual:G8}.");
        return new(basis, ranks, condition, residual, audit);
    }

    private static int[] DirectedPath(SectionMesh mesh)
    {
        var next = mesh.Strips.ToDictionary(s => s.StartNodeId, s => s.EndNodeId);
        int id = next.Keys.Except(next.Values).Single();
        var path = new int[mesh.Nodes.Count];
        for (int i = 0; i < path.Length; i++)
        {
            path[i] = mesh.ExternalNodeIdToIndex[id];
            if (i + 1 < path.Length) id = next[id];
        }
        return path;
    }

    private static (double Width, double C, double S) Edge(SectionNode a, SectionNode b)
    {
        double dx = b.XMm - a.XMm, dz = b.ZMm - a.ZMm;
        double width = double.Hypot(dx, dz);
        return (width, dx / width, dz / width);
    }

    // Six times the area-weighted L2 inner product for linear wall fields. Condensing the
    // consistent strip mass by linear interpolation gives exactly this five-wall matrix.
    private static Matrix<double> WallMass(SectionNode[] nodes, int[] main, double thickness)
    {
        var mass = DenseMatrix.Create(6, 6, 0);
        for (int i = 0; i < 5; i++)
        {
            double area = thickness * Edge(nodes[main[i]], nodes[main[i + 1]]).Width;
            mass[i,i] += 2 * area;
            mass[i+1,i+1] += 2 * area;
            mass[i,i+1] = mass[i+1,i] = area;
        }
        return mass;
    }

    private static Matrix<double> WarpingFields(SectionMesh mesh, SectionNode[] nodes, int[] main,
        Matrix<double> mass, CancellationToken token)
    {
        var result = SectionPropertiesCalculator.ComputeProperties(mesh, token);
        token.ThrowIfCancellationRequested();
        if (result.Value is not { } p || p.ShearCenterXMm.Value is not double xs || p.ShearCenterZMm.Value is not double zs ||
            !p.TryGetPrincipalAxisAngle(out var angle))
            throw new InvalidDataException("Shear center or principal axes unavailable.");
        double c = Math.Cos(angle.Value), s = Math.Sin(angle.Value);
        var fields = DenseMatrix.Create(6, 6, 0);
        double sectorial = 0;
        for (int j = 0; j < 6; j++)
        {
            var a = nodes[main[j]];
            if (j > 0)
            {
                var b = nodes[main[j - 1]];
                sectorial += (b.XMm - xs) * (a.ZMm - zs) - (a.XMm - xs) * (b.ZMm - zs);
            }
            double x = a.XMm - p.CentroidXMm, z = a.ZMm - p.CentroidZMm;
            fields[j, 0] = 1;
            fields[j, 1] = -s*x + c*z;
            fields[j, 2] = c*x + s*z;
            fields[j, 3] = -sectorial;
        }
        var ones = fields.Column(0);
        var warp = fields.Column(3);
        fields.SetColumn(3, warp - ones * (ones.DotProduct(mass * warp) / ones.DotProduct(mass * ones)));

        // For an unbranched open chain Rud = I. Thus D = ker(G' Ryd).
        // Use Euclidean-orthonormal null directions and diagonalize their Ryd restriction,
        // as in yDOFs. The eigenvectors specify natural coefficient units before full-DOF normalization.
        var weighted = mass * fields.SubMatrix(0, 6, 0, 4);
        for (int j = 0; j < 4; j++)
        {
            var v = weighted.Column(j);
            weighted.SetColumn(j, v / v.L2Norm());
        }
        CheckRank(weighted, 4);
        var kernel = weighted.Svd().U.SubMatrix(0, 6, 4, 2);
        var reduced = kernel.TransposeThisAndMultiply(mass * kernel);
        var eigen = reduced.Evd(Symmetricity.Symmetric);
        double[] values = eigen.EigenValues.Select(z => z.Real).ToArray();
        if (!(values.Min() > 0 && Math.Abs(values[0] - values[1]) > 1e-10 * values.Max()))
            throw new InvalidDataException("The two natural distortional coefficient directions are unresolved.");
        fields.SetSubMatrix(0, 4, kernel * eigen.EigenVectors);
        return fields;
    }

    private static (Matrix<double> Values, double Residual, double Condition) CompletePlanar(
        SectionNode[] nodes, double thickness, MaterialDefinition material, int[] corners, Matrix<double> fixedValues,
        CancellationToken token)
    {
        // Retain I1 only in klocal_transv: an in-plane extensional bar with 1e8 stiffness
        // multiplier and a cubic Hermite beam in the normal direction. The common E*I1/(1-nu^2)
        // factor cancels from the condensation. Coordinates here are (u,w,theta) per path node.
        double planeModulus = material.ExMpa / (1 - material.NuX * material.NuY);
        if (!(planeModulus > 0 && double.IsFinite(planeModulus)))
            throw new InvalidDataException("Transverse elastic modulus must be finite and positive.");
        int size = 3 * nodes.Length;
        var stiff = DenseMatrix.Create(size, size, 0);
        for (int i = 0; i < nodes.Length - 1; i++)
        {
            var (b, c, s) = Edge(nodes[i], nodes[i + 1]);
            var extension = DenseVector.OfArray([-c, -s, 0, c, s, 0]);
            var local = extension.OuterProduct(extension) * (1e8 * thickness / b);
            double[,] beam = { {12, 6*b, -12, 6*b}, {6*b, 4*b*b, -6*b, 2*b*b},
                {-12, -6*b, 12, -6*b}, {6*b, 2*b*b, -6*b, 4*b*b} };
            var map = DenseMatrix.OfArray(new double[,] {
                {-s,c,0,0,0,0}, {0,0,1,0,0,0}, {0,0,0,-s,c,0}, {0,0,0,0,0,1} });
            local += map.TransposeThisAndMultiply(DenseMatrix.OfArray(beam) * map) * (Math.Pow(thickness / b, 3) / 12);
            for (int row = 0; row < 6; row++)
                for (int col = 0; col < 6; col++)
                    stiff[3*i+row,3*i+col] += local[row,col];
        }
        int[] fixedRows = corners.SelectMany(i => new[] {3*i, 3*i+1}).ToArray();
        int[] freeRows = Enumerable.Range(0, size).Except(fixedRows).ToArray();
        var pp = DenseMatrix.Create(freeRows.Length, freeRows.Length, (i,j) => stiff[freeRows[i],freeRows[j]]);
        var pc = DenseMatrix.Create(freeRows.Length, fixedRows.Length, (i,j) => stiff[freeRows[i],fixedRows[j]]);
        var diag = pp.Diagonal().Map(x => 1 / Math.Sqrt(x));
        if (diag.Any(x => !double.IsFinite(x))) throw new InvalidDataException("Nonpositive transverse diagonal.");
        var eq = DenseMatrix.Create(pp.RowCount, pp.ColumnCount, (i,j) => pp[i,j] * diag[i] * diag[j]);
        token.ThrowIfCancellationRequested();
        var spectrum = eq.Svd(false).S;
        double condition = spectrum.Maximum() / spectrum.Minimum();
        if (!(condition <= MaximumEquilibratedCondition)) throw new InvalidDataException("Ill-conditioned transverse constraints.");
        var rhs = -(pc * fixedValues);
        var scaledRhs = DenseMatrix.Create(rhs.RowCount, rhs.ColumnCount, (i,j) => diag[i] * rhs[i,j]);
        MathNet.Numerics.LinearAlgebra.Factorization.Cholesky<double> factor;
        try
        {
            factor = eq.Cholesky();
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("Positive definiteness of the equilibrated transverse metric could not be established.", error);
        }
        var equilibrated = factor.Solve(scaledRhs);
        var residual = eq * equilibrated - scaledRhs;
        double backward = 0;
        double matrixNorm = eq.FrobeniusNorm();
        for (int j = 0; j < 6; j++)
        {
            double divisor = matrixNorm * equilibrated.Column(j).L2Norm() + scaledRhs.Column(j).L2Norm();
            double error = residual.Column(j).L2Norm();
            backward = Math.Max(backward, divisor == 0 && error == 0 ? 0 : error / divisor);
        }
        var values = DenseMatrix.Create(size, 6, 0);
        for (int i = 0; i < fixedRows.Length; i++) values.SetRow(fixedRows[i], fixedValues.Row(i));
        for (int i = 0; i < freeRows.Length; i++) values.SetRow(freeRows[i], equilibrated.Row(i) * diag[i]);
        return (values, backward, condition);
    }

    private static double CheckRank(Matrix<double> matrix, int dimension)
    {
        var sv = matrix.Svd(false).S;
        double maximum = sv.Maximum(), minimum = sv.Minimum();
        int rank = sv.Count(x => double.IsFinite(x) && x > RelativeRankCutoff * maximum);
        if (rank != dimension || !(maximum / minimum <= MaximumCondition))
            throw new InvalidDataException($"Natural basis rank {rank}/{dimension} or condition exceeds the signed limit.");
        return maximum / minimum;
    }
}
