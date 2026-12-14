using F = Animusphere.Experiments.G3.BigFloat288;
using static Animusphere.Experiments.G3.DenseVerificationMath;

namespace Animusphere.Experiments.G3;

public static partial class HighPrecisionCertifier
{
    // Re-estimate a QZ candidate on its original vectors. No clamping
    // to the enclosure. Both sides are checked again after this step.
    internal static double ReciprocalRayleigh(double[,] k, double[,] g, double[,] v, int col, double[,]? left = null)
    {
        int n = k.GetLength(0);
        var x = new F[n];
        for (int i = 0; i < n; i++) x[i] = F.FromDouble(v[i,col]);
        var y = left is null ? x : Enumerable.Range(0, n).Select(i => F.FromDouble(left[i,col])).ToArray();
        F a = F.Zero, b = F.Zero;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                if (k[i,j] == 0 && g[i,j] == 0) continue;
                var product = F.Mul(y[i],x[j]);
                a = F.Add(a, F.Mul(product, F.FromDouble(k[i,j])));
                b = F.Add(b, F.Mul(product, F.FromDouble(g[i,j])));
            }
        return b.IsZero ? double.NaN : F.Div(a,b).ToDouble();
    }

    // Re-orthogonalize and diagonalize a projected symmetric pencil.
    // No division through clustered gaps. This only constructs a new seed,
    // never a certificate. All residuals and enclosures are recomputed.
    internal static double[,] CorrectSeed(double[,] k, double[,] g, double[,] v, double[] mu, CancellationToken ct)
    {
        int n = mu.Length;
        var vt = Transpose(v);
        var a = TripleBound(vt, k, v, true).HHat;
        var b = TripleBound(vt, g, v, true).HHat;
        // First order K-normalisation, W = I - (A-I)/2.
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                a[i,j] = (i == j ? 1.5 : 0) - 0.5 * a[i,j];
        var change = MatMul(v, a);
        b = MatMul(Transpose(a), MatMul(b, a));
        // Cyclic Jacobi uses relative local gaps rather than a tolerance
        // based on the largest root of the complete reciprocal spectrum.
        for (int pass = 0; pass < 5; pass++)
        {
            ct.ThrowIfCancellationRequested();
            bool changed = false;
            for (int j = 1; j < n; j++)
            for (int i = 0; i < j; i++)
            {
                double off = b[i,j];
                if (off == 0 || Math.Abs(off) <= 4 * UnitRoundoff *
                    Math.Sqrt(Math.Abs(b[i,i])) * Math.Sqrt(Math.Abs(b[j,j]))) continue;
                double gap = b[j,j] - b[i,i];
                double t = 2 * off / (gap + Math.CopySign(double.Hypot(gap, 2 * off), gap));
                double c = 1 / Math.Sqrt(1 + t*t);
                b[i,i] -= t * off;
                b[j,j] += t * off;
                b[i,j] = b[j,i] = 0;
                for (int r = 0; r < n; r++)
                {
                    if (r != i && r != j)
                    {
                        double x = b[r,i], y = b[r,j];
                        b[r,i] = b[i,r] = c * (x - t*y);
                        b[r,j] = b[j,r] = c * (y + t*x);
                    }
                    double u = change[r,i], w = change[r,j];
                    change[r,i] = c * (u - t*w);
                    change[r,j] = c * (w + t*u);
                }
                changed = true;
            }
            if (!changed) break;
        }
        for (int i = 0; i < n; i++) mu[i] = b[i,i];
        return change;
    }

    // A bending pencil may have a handful of extremely small, but NONZERO,
    // reciprocal eigenvalues. Refine only their span. The cutoff chooses
    // work, never the sign, multiplicity or finiteness of a root.
    internal static GershgorinResult? RefineSmallReciprocals(double[,] k, double[,] g, double[] mu,
        double[,] seed, int shift, DateTime deadline, CancellationToken ct,
        out double[,] vectors, out double[] lambdas)
    {
        vectors = seed;
        lambdas = [];
        int n = mu.Length;
        double peak = mu.Max(Math.Abs);
        if (!double.IsFinite(peak) || peak == 0) return null;
        // At long half-wavelengths the largest reciprocal can grow by
        // orders of magnitude. Isolate a gap at the small end instead of
        // accidentally including most of the spectrum in a local solve.
        var first = Enumerable.Range(0, n).OrderBy(i => Math.Abs(mu[i])).Take(9).ToArray();
        int cut = 0;
        for (int j = 1; j < first.Length; j++)
            if (Math.Abs(mu[first[j-1]]) < peak * 1e-10 &&
                Math.Abs(mu[first[j-1]]) < Math.Abs(mu[first[j]]) * 1e-3)
                cut = j;
        int[] cols = first[..cut];
        int m = cols.Length;
        if (m is < 1 or > 8 || m >= n) return null;

        var y = new F[n, m];
        for (int i = 0; i < n; i++)
            for (int c = 0; c < m; c++) y[i, c] = F.FromDouble(seed[i, cols[c]]);
        var kg = Lift(g);
        var kk = Lift(k);
        var vt = Transpose(seed);
        var ky = new F[n,m];
        var gy = new F[n,m];

        // Rayleigh-Ritz with a defect correction on the well separated
        // complement. Only the correction is approximate. No inversion
        // of G and no truncation of the final basis.
        for (int step = 0; step < 10; step++)
        {
            if (ct.IsCancellationRequested || DateTime.UtcNow > deadline) return null;
            var ky0 = MatMulBf(kk, y, deadline, ct);
            var gy0 = MatMulBf(kg, y, deadline, ct);
            if (ky0 == null || gy0 == null) return null;
            var a = MatMulTransABf(y, ky0, deadline, ct);
            var b = MatMulTransABf(y, gy0, deadline, ct);
            if (a == null || b == null || !TryCholeskyLower288(a, out var lower)) return null;
            var inv = InvertLowerTriangular288(lower);
            var t = TransposeBf(inv);
            var left = MatMulBf(inv, b, deadline, ct);
            if (left == null) return null;
            var reduced = MatMulBf(left, t, deadline, ct);
            if (reduced == null) return null;
            var transform = MatMulBf(t, CyclicJacobiSym288(reduced), deadline, ct);
            if (transform == null || MatMulBf(y, transform, deadline, ct) is not { } rotated) return null;
            y = rotated;
            if (MatMulBf(kk, y, deadline, ct) is not { } ky1 ||
                MatMulBf(kg, y, deadline, ct) is not { } gy1) return null;
            ky = ky1;
            gy = gy1;
            var projected = MatMulTransABf(y, gy, deadline, ct);
            if (projected == null) return null;
            var residual = new double[n,m];
            bool done = true;
            for (int c = 0; c < m; c++)
            {
                F value = projected[c,c];
                for (int i = 0; i < n; i++)
                {
                    double r = F.Sub(gy[i,c], F.Mul(value, ky[i,c])).ToDouble();
                    if (!double.IsFinite(r)) return null;
                    residual[i,c] = r;
                    if (Math.Abs(r) > 1e-14 * Math.Abs(value.ToDouble())) done = false;
                }
            }
            if (done || step == 9) break;
            var correction = MatMul(vt, residual);
            for (int i = 0; i < n; i++)
                for (int c = 0; c < m; c++)
                    correction[i,c] = cols.Contains(i) ? 0 : correction[i,c] / mu[i];
            var dy = MatMul(seed, correction);
            for (int i = 0; i < n; i++)
                for (int c = 0; c < m; c++)
                {
                    if (!double.IsFinite(dy[i,c])) return null;
                    y[i,c] = F.Sub(y[i,c], F.FromDouble(dy[i,c]));
                }
        }

        // The unchanged principal submatrix uses the ordinary compensated
        // product bound. Recompute every entry touching a refined column
        // at 288 bits, including its symmetric counterpart.
        var basis = Lift(seed);
        for (int i = 0; i < n; i++)
            for (int c = 0; c < m; c++) basis[i,cols[c]] = y[i,c];
        var absBasisT = Transpose(AbsToDouble(basis));
        var absY = AbsToDouble(y);
        bool Replace(F[,] mat, F[,] product, double[,] values, double[,] errors)
        {
            var high = MatMulTransABf(basis, product, deadline, ct);
            if (high == null) return false;
            var bound = MatMul(absBasisT, MatMul(AbsToDouble(mat), absY));
            // Same guard as CertifyGershgorinFrom288, plus conversion to FP64.
            double guard = Math.ScaleB(64.0 * n * n, -280);
            for (int i = 0; i < n; i++)
                for (int c = 0; c < m; c++)
                {
                    double v = high[i,c].ToDouble();
                    if (!double.IsFinite(v) || !double.IsFinite(bound[i,c])) return false;
                    int j = cols[c];
                    values[i,j] = values[j,i] = v;
                    errors[i,j] = errors[j,i] = guard * bound[i,c] + 8 * UnitRoundoff * Math.Abs(v) + 1e-300;
                }
            return true;
        }
        var (ah, ea) = TripleBound(vt, k, seed, true);
        var (bh, eb) = TripleBound(vt, g, seed, true);
        if (!Replace(kk, ky, ah, ea) || !Replace(kg, gy, bh, eb)) return null;
        var proof = CertifyProjected(ah, ea, bh, eb, true, 0, shift);
        if (!proof.Certified) return null;
        var roots = new double[n];
        foreach (var group in proof.Components)
            foreach (int j in group.BlockCols!)
            {
                double root = Math.ScaleB(1 / bh[j,j], shift);
                if (!double.IsFinite(root) || root < group.ExactLambda.LoDoubleDown() ||
                    root > group.ExactLambda.HiDoubleUp()) return null;
                roots[j] = root;
            }
        vectors = ToDoubleMatrix(basis);
        lambdas = roots;
        return proof;
    }
}
