using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Pure-C# dense verification primitives for G3 online certification:
/// - IEEE-754 rigorous MatMul &amp; TripleBound error bounds
/// - Rump-Shifted Cholesky positive-definiteness proof (Higham Thm 10.5) &amp; global SmallPivot guard
/// - Independent Bunch-Kaufman LDL^T verified congruence inertia
/// - 4-similarity Gershgorin disk enclosure with outward-rounded ExactIntervals &amp; Davis-Kahan sin(theta)
/// - Exact bit-nonzero connected components, original-coordinate homogeneous residuals, and Jacobi SVD
/// </summary>
public static class DenseVerificationMath
{
    public const double FloorTolerance = 1e-12;
    public const double ClusterGapTolerance = 1e-6;
    public const double RelativeBoundTolerance = 1e-3;
    public const double ResidualTolerance = 1e-8;
    public const double RankRatioTolerance = 1e-12;
    public const double SymmetryTolerance = 1e-12;
    public const double SmallPivotTolerance = 1e-12;

    // IEEE-754 binary64 unit roundoff u = 2^-53 and smallest subnormal eta = 2^-1074
    public static readonly double UnitRoundoff = Math.ScaleB(1.0, -53);
    public static readonly double EtaSubnormal = BitConverter.Int64BitsToDouble(1L);

    public static string Sha256LittleEndian(ReadOnlySpan<double> values)
    {
        byte[] bytes = new byte[values.Length * sizeof(double)];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(i * sizeof(double), sizeof(double)), values[i]);
        }
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    /// <summary>Zero-matrix-copy streaming SHA-256 of a 2D double matrix in column-major IEEE-754 little-endian order.</summary>
    public static string Sha256ColMajorStreaming(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buf = stackalloc byte[4096];
        int used = 0;
        for (int j = 0; j < c; j++)
        {
            for (int i = 0; i < r; i++)
            {
                BinaryPrimitives.WriteDoubleLittleEndian(buf[used..], m[i, j]);
                used += sizeof(double);
                if (used == buf.Length)
                {
                    hasher.AppendData(buf);
                    used = 0;
                }
            }
        }
        hasher.AppendData(buf[..used]);
        Span<byte> hash = stackalloc byte[32];
        hasher.GetHashAndReset(hash);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Zero-matrix-copy streaming SHA-256 of a 2D double matrix in row-major IEEE-754 little-endian order.</summary>
    public static string Sha256RowMajorStreaming(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buf = stackalloc byte[4096];
        int used = 0;
        for (int i = 0; i < r; i++)
        {
            for (int j = 0; j < c; j++)
            {
                BinaryPrimitives.WriteDoubleLittleEndian(buf[used..], m[i, j]);
                used += sizeof(double);
                if (used == buf.Length)
                {
                    hasher.AppendData(buf);
                    used = 0;
                }
            }
        }
        hasher.AppendData(buf[..used]);
        Span<byte> hash = stackalloc byte[32];
        hasher.GetHashAndReset(hash);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static double[] ToColMajor(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var arr = new double[r * c];
        for (int j = 0; j < c; j++)
            for (int i = 0; i < r; i++)
                arr[i + j * r] = m[i, j];
        return arr;
    }

    public static double[] ToRowMajor(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var arr = new double[r * c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                arr[i * c + j] = m[i, j];
        return arr;
    }

    public static double[,] FromColMajor(ReadOnlySpan<double> data, int rows, int cols)
    {
        var m = new double[rows, cols];
        for (int j = 0; j < cols; j++)
            for (int i = 0; i < rows; i++)
                m[i, j] = data[i + j * rows];
        return m;
    }

    public static double[,] FromRowMajor(ReadOnlySpan<double> data, int rows, int cols)
    {
        var m = new double[rows, cols];
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
                m[i, j] = data[i * cols + j];
        return m;
    }

    public static double[,] Transpose(double[,] a)
    {
        int r = a.GetLength(0), c = a.GetLength(1);
        var t = new double[c, r];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                t[j, i] = a[i, j];
        return t;
    }

    public static double MaxAbs(double[,] a)
    {
        int r = a.GetLength(0), c = a.GetLength(1);
        double max = 0.0;
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
            {
                double v = Math.Abs(a[i, j]);
                if (v > max) max = v;
            }
        return max;
    }

    public static bool AllFinite(double[,] a)
    {
        int r = a.GetLength(0), c = a.GetLength(1);
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                if (!double.IsFinite(a[i, j])) return false;
        return true;
    }

    public static double FrobeniusNorm(double[,] a)
    {
        int r = a.GetLength(0), c = a.GetLength(1);
        double max = MaxAbs(a);
        if (max == 0.0) return 0.0;
        if (!double.IsFinite(max)) return double.PositiveInfinity;
        double sum = 0.0;
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
            {
                double s = a[i, j] / max;
                sum += s * s;
            }
        return max * Math.Sqrt(sum);
    }

    public static double InfinityNorm(double[,] a)
    {
        int r = a.GetLength(0), c = a.GetLength(1);
        double max = 0.0;
        for (int i = 0; i < r; i++)
        {
            double rowSum = 0.0;
            for (int j = 0; j < c; j++) rowSum += Math.Abs(a[i, j]);
            if (rowSum > max) max = rowSum;
        }
        return max;
    }

    public static double[,] SymmetrizeAverage(double[,] a)
    {
        int n = a.GetLength(0);
        var s = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            s[i, i] = a[i, i];
            for (int j = i + 1; j < n; j++)
            {
                double v = 0.5 * (a[i, j] + a[j, i]);
                s[i, j] = v;
                s[j, i] = v;
            }
        }
        return s;
    }

    public static (bool StrictSym, double MaxAsymAbs, double RelFroAsym, double MaxAsymNorm) AuditSymmetryScaleInvariant(double[,] a)
    {
        int n = a.GetLength(0);
        bool strict = true;
        double maxAsym = 0.0;
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                if (a[i, j] != a[j, i])
                {
                    strict = false;
                    double d = Math.Abs(a[i, j] - a[j, i]);
                    if (d > maxAsym) maxAsym = d;
                }
            }
        }
        if (strict) return (true, 0.0, 0.0, 0.0);

        double maxA = MaxAbs(a);
        if (maxA == 0.0) return (false, maxAsym, 0.0, 0.0);
        int exp = Math.ILogB(maxA) + 1;
        double diffSq = 0.0, normSq = 0.0, maxDiffScaled = 0.0, maxValScaled = 0.0;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double v = Math.ScaleB(a[i, j], -exp);
                double vt = Math.ScaleB(a[j, i], -exp);
                double av = Math.Abs(v);
                if (av > maxValScaled) maxValScaled = av;
                normSq += v * v;
                double d = Math.Abs(v - vt);
                if (d > maxDiffScaled) maxDiffScaled = d;
                diffSq += d * d;
            }
        }
        double relFro = normSq > 0.0 ? Math.Sqrt(diffSq / normSq) : 0.0;
        double maxNorm = maxValScaled > 0.0 ? maxDiffScaled / maxValScaled : 0.0;
        return (false, maxAsym, relFro, maxNorm);
    }

    public static (bool StrictSym, double MaxAsymAbs, double RelFroAsym) AuditSymmetry(double[,] a)
    {
        var (s, m, rf, _) = AuditSymmetryScaleInvariant(a);
        return (s, m, rf);
    }

    /// <summary>
    /// Fast row-major C# matrix multiply C = A * B.
    /// </summary>
    public static double[,] MatMul(double[,] a, double[,] b) => Multiply(a, b, false);

    public static double[,] MatMulAbs(double[,] a, double[,] b) => Multiply(a, b, true);

    private static double[,] Multiply(double[,] a, double[,] b, bool absolute)
    {
        int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(1);
        if (k != b.GetLength(0)) throw new ArgumentException("Incompatible matrix dimensions.");
        var c = new double[m, n];
        if (n == 0) return c;

        // Vector lanes are independent columns. Keep the original summation order in p
        // and separate multiply/add rounding for the error bounds in TripleBound.
        int width = Vector<double>.Count;
        for (int i = 0; i < m; i++)
        {
            var dst = MemoryMarshal.CreateSpan(ref c[i, 0], n);
            for (int p = 0; p < k; p++)
            {
                double scalar = absolute ? Math.Abs(a[i, p]) : a[i, p];
                if (scalar == 0.0) continue;
                var row = MemoryMarshal.CreateReadOnlySpan(ref b[p, 0], n);
                int j = 0;
                if (Vector.IsHardwareAccelerated)
                {
                    var scale = new Vector<double>(scalar);
                    for (; j <= n - width; j += width)
                    {
                        var x = new Vector<double>(row[j..]);
                        var value = new Vector<double>(dst[j..]) + scale * (absolute ? Vector.Abs(x) : x);
                        value.CopyTo(dst[j..]);
                    }
                }
                for (; j < n; j++)
                    dst[j] += scalar * (absolute ? Math.Abs(row[j]) : row[j]);
            }
        }
        return c;
    }

    // Dot products with error-free TwoSum and an FMA product remainder.
    // The two lost terms per step are accumulated in a second sum. Their
    // absolute sum bounds its rounding error (including summation of the
    // majorant itself). Any non-finite intermediate fails the enclosure.
    private static (double[,], double[,]) CompensatedProduct(double[,] a, double[,] b)
    {
        int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(1);
        var c = new double[m, n];
        var error = new double[m, n];
        double gamma = Gamma(2 * k + 2);
        double factor = 2 * gamma / (1 - gamma);
        double tiny = (16 * k + 16) * EtaSubnormal;
        for (int i = 0; i < m; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double sum = 0, correction = 0, magnitude = 0;
                for (int p = 0; p < k; p++)
                {
                    double x = a[i, p], y = b[p, j];
                    if (x == 0 || y == 0) continue;
                    double product = x * y;
                    double low = Math.FusedMultiplyAdd(x, y, -product);
                    double next = sum + product;
                    double z = next - sum;
                    double lost = (sum - (next - z)) + (product - z);
                    correction = (correction + low) + lost;
                    magnitude = (magnitude + Math.Abs(low)) + Math.Abs(lost);
                    sum = next;
                }
                double value = sum + correction;
                c[i, j] = value;
                error[i, j] = factor * magnitude + 2 * UnitRoundoff * Math.Abs(value) + tiny;
            }
        }
        return (c, error);
    }

    private static double Gamma(int n)
    {
        double nu = n * UnitRoundoff;
        return nu / (1.0 - nu);
    }

    /// <summary>
    /// Rigorous entrywise error bound E >= |A*B - fl(A*B)| under IEEE-754 binary64 round-to-nearest.
    /// </summary>
    public static (double[,] CHat, double[,] ErrorBound) MatMulBound(double[,] a, double[,] b)
    {
        int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(1);
        double g = Gamma(k);
        double factor = (1.0 + 16.0 * UnitRoundoff) * (g / (1.0 - g));
        double etaTerm = (2.0 * k + 2.0) * EtaSubnormal;

        double[,] cHat = MatMul(a, b);
        double[,] pAbs = MatMulAbs(a, b);
        var e = new double[m, n];
        for (int i = 0; i < m; i++)
            for (int j = 0; j < n; j++)
                e[i, j] = factor * pAbs[i, j] + etaTerm;
        return (cHat, e);
    }

    /// <summary>
    /// Rigorous entrywise error bound E >= |Ut * M * V - H_hat|.
    /// </summary>
    public static (double[,] HHat, double[,] ErrorBound) TripleBound(double[,] ut, double[,] m, double[,] v, bool compensated = false)
    {
        int n = m.GetLength(0);
        int r = ut.GetLength(0), c = v.GetLength(1);
        double g = Gamma(n);
        double scaleH2 = (1.0 + 16.0 * UnitRoundoff) / (1.0 - g);
        double etaH2 = (2.0 * n + 2.0) * EtaSubnormal;

        var (pHat, eP) = compensated ? CompensatedProduct(m, v) : MatMulBound(m, v);
        var (hHat, eH1) = compensated ? CompensatedProduct(ut, pHat) : MatMulBound(ut, pHat);
        double[,] absUtEp = MatMulAbs(ut, eP);

        var e = new double[r, c];
        double f = 1.0 + 16.0 * UnitRoundoff;
        for (int i = 0; i < r; i++)
        {
            for (int j = 0; j < c; j++)
            {
                double eH2 = scaleH2 * absUtEp[i, j] + etaH2;
                e[i, j] = f * (eH1[i, j] + eH2) + 4.0 * UnitRoundoff * Math.Abs(hHat[i, j]);
            }
        }
        return (hHat, e);
    }

    public static bool TryCholeskyLower(double[,] a, out double[,] l, double minPivot = 0.0)
    {
        int n = a.GetLength(0);
        l = new double[n, n];
        for (int j = 0; j < n; j++)
        {
            double sum = a[j, j];
            for (int k = 0; k < j; k++)
            {
                double ljk = l[j, k];
                sum -= ljk * ljk;
            }
            if (!double.IsFinite(sum) || sum <= minPivot)
                return false;
            double diag = Math.Sqrt(sum);
            l[j, j] = diag;
            double invDiag = 1.0 / diag;
            for (int i = j + 1; i < n; i++)
            {
                double s = a[i, j];
                for (int k = 0; k < j; k++) s -= l[i, k] * l[j, k];
                l[i, j] = s * invDiag;
            }
        }
        return true;
    }

    /// <summary>
    /// Rump/Higham Theorem 10.5 rigorous shifted Cholesky positive-definiteness proof on exact power-of-2 equilibrated H = D K_sym D.
    /// </summary>
    public static (bool IsPositiveDefinite, string Reason) VerifyPositiveDefinite(double[,] kSym, double asymFro = 0.0)
    {
        int n = kSym.GetLength(0);
        var scale = new double[n];
        double maxScaleSq = 0.0;
        for (int i = 0; i < n; i++)
        {
            double d = kSym[i, i];
            if (!double.IsFinite(d) || d <= 0.0)
                return (false, "NonPositiveDiag");
            int e = Math.ILogB(d) + 1;
            int sh = -(e / 2);
            double sc = Math.ScaleB(1.0, sh);
            scale[i] = sc;
            if (sc * sc > maxScaleSq) maxScaleSq = sc * sc;
        }

        var h = new double[n, n];
        double tr = 0.0, maxDiag = 0.0;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double v = kSym[i, j] * scale[i] * scale[j];
                if (!double.IsFinite(v)) return (false, "EquilibrationOverflow");
                h[i, j] = v;
            }
            tr += h[i, i];
            if (h[i, i] > maxDiag) maxDiag = h[i, i];
        }

        double denom = 1.0 - 4.0 * (n + 1) * UnitRoundoff;
        if (denom <= 0.5) return (false, "OrderTooLargeForHighamBound");

        double alpha = (2.0 * (n + 1) * UnitRoundoff / denom) * tr
                     + 4.0 * UnitRoundoff * maxDiag
                     + 2.0 * asymFro * maxScaleSq;

        var shifted = (double[,])h.Clone();
        for (int i = 0; i < n; i++) shifted[i, i] -= alpha;

        if (TryCholeskyLower(shifted, out _, minPivot: 1e-150))
            return (true, "RumpShiftedCholesky");

        // Fallback: 288-bit congruence strict diagonal dominance check if borderline.
        if (HighPrecisionCertifier.VerifyPositiveDefinite288(h, asymFro * maxScaleSq))
            return (true, "HighPrecision288Congruence");

        return (false, "ShiftedCholeskyFailed");
    }

    /// <summary>
    /// Global SmallPivot / near-mechanism safety guard on full matrix BEFORE block splitting:
    /// lambda_min(K_sym) > 1e-12 * ||K_sym||_inf.
    /// </summary>
    public static bool PassesGlobalSmallPivotGuard(double[,] kSym)
    {
        int n = kSym.GetLength(0);
        double kInf = InfinityNorm(kSym);
        if (!double.IsFinite(kInf) || kInf <= 0.0) return false;
        double shift = SmallPivotTolerance * kInf;
        var shifted = (double[,])kSym.Clone();
        for (int i = 0; i < n; i++) shifted[i, i] -= shift;
        return TryCholeskyLower(shifted, out _);
    }

    /// <summary>
    /// Exact bit-level nonzero connected-component decomposition (zero threshold dropping).
    /// </summary>
    public static List<int[]> ExactConnectedBlocks(double[,] k, double[,] g)
    {
        int n = k.GetLength(0);
        var visited = new bool[n];
        var blocks = new List<int[]>();
        var queue = new Queue<int>();

        for (int start = 0; start < n; start++)
        {
            if (visited[start]) continue;
            var comp = new List<int>();
            visited[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int u = queue.Dequeue();
                comp.Add(u);
                for (int v = 0; v < n; v++)
                {
                    if (visited[v]) continue;
                    if (k[u, v] != 0.0 || k[v, u] != 0.0 || g[u, v] != 0.0 || g[v, u] != 0.0)
                    {
                        visited[v] = true;
                        queue.Enqueue(v);
                    }
                }
            }
            comp.Sort();
            blocks.Add(comp.ToArray());
        }
        return blocks;
    }

    public static double[,] ExtractSubmatrix(double[,] m, int[] indices)
    {
        int nb = indices.Length;
        var sub = new double[nb, nb];
        for (int i = 0; i < nb; i++)
            for (int j = 0; j < nb; j++)
                sub[i, j] = m[indices[i], indices[j]];
        return sub;
    }

    /// <summary>
    /// Overflow-free original-coordinate normalized homogeneous residual using normalized
    /// Ks = 2^{-ek} K, Gs = 2^{-eg} G, and lamScaled = lambda * 2^{eg - ek} (= 1 / mu).
    /// Mathematically identical to ||b*K*v - a*G*v||_2 / ((|b|*||K||_F + |a|*||G||_F)*||v||_2)
    /// without overflowing when |ek - eg| > 900.
    /// </summary>
    public static double[] HomogeneousResidualsScaled(double[,] ks, double[,] gs, double[] lamScaled, double[,] vectors)
    {
        int n = ks.GetLength(0);
        int m = lamScaled.Length;
        double kn = FrobeniusNorm(ks);
        double gn = FrobeniusNorm(gs);
        double[,] kv = MatMul(ks, vectors);
        double[,] gv = MatMul(gs, vectors);

        var res = new double[m];
        for (int j = 0; j < m; j++)
        {
            double q = lamScaled[j];
            double wk = double.IsInfinity(q) ? 0.0 : 1.0 / (1.0 + Math.Abs(q));
            double wg = double.IsInfinity(q) ? 1.0 : q / (1.0 + Math.Abs(q));
            double vNormSq = 0.0, numSq = 0.0;
            for (int i = 0; i < n; i++)
            {
                double vi = vectors[i, j];
                vNormSq += vi * vi;
                double diff = kv[i, j] * wk - gv[i, j] * wg;
                numSq += diff * diff;
            }
            double den = (kn * Math.Abs(wk) + gn * Math.Abs(wg)) * Math.Sqrt(vNormSq);
            res[j] = (den > 0.0 && double.IsFinite(numSq)) ? Math.Sqrt(numSq) / den : double.NaN;
        }
        return res;
    }

    /// <summary>
    /// Original-coordinate normalized homogeneous residual:
    /// ||b * K * v - a * G * v||_2 / ((|b| * ||K||_F + |a| * ||G||_F) * ||v||_2).
    /// Uses exact power-of-2 scaling so extreme common or unequal scales never overflow/underflow.
    /// </summary>
    public static double[] HomogeneousResiduals(double[,] k, double[,] g, double[] lambdas, double[,] vectors)
    {
        int n = k.GetLength(0);
        int m = lambdas.Length;
        double kMax = MaxAbs(k);
        double gMax = MaxAbs(g);
        int ek = kMax > 0.0 ? Math.ILogB(kMax) + 1 : 0;
        int eg = gMax > 0.0 ? Math.ILogB(gMax) + 1 : 0;

        var ks = new double[n, n];
        var gs = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                ks[i, j] = kMax > 0.0 ? Math.ScaleB(k[i, j], -ek) : k[i, j];
                gs[i, j] = gMax > 0.0 ? Math.ScaleB(g[i, j], -eg) : g[i, j];
            }
        double kn = FrobeniusNorm(ks);
        double gn = FrobeniusNorm(gs);
        double[,] kv = MatMul(ks, vectors);
        double[,] gv = MatMul(gs, vectors);

        var res = new double[m];
        for (int j = 0; j < m; j++)
        {
            double q = lambdas[j];
            double b, a;
            if (double.IsInfinity(q))
            {
                b = 0.0;
                a = 1.0;
            }
            else if (q == 0.0 || kMax == 0.0 || gMax == 0.0)
            {
                b = 1.0 / Math.Max(1.0, Math.Abs(q));
                a = q * b;
            }
            else
            {
                // Exact separate-exponent normalization matching independent reference (zero overflow/underflow):
                // a/b = q * 2^(eg - ek) with max(|a|, |b|) in [0.5, 1.0].
                int eq = Math.ILogB(Math.Abs(q)) + 1;
                double mant = Math.ScaleB(q, -eq);
                int e = eq + eg - ek;
                a = Math.ScaleB(mant, Math.Min(0, e));
                b = Math.ScaleB(1.0, -Math.Max(0, e));
            }

            double vNormSq = 0.0, numSq = 0.0;
            bool allFin = true;
            for (int i = 0; i < n; i++)
            {
                double vi = vectors[i, j];
                if (!double.IsFinite(vi)) { allFin = false; break; }
                vNormSq += vi * vi;
                double diff = kv[i, j] * b - gv[i, j] * a;
                numSq += diff * diff;
            }
            if (!allFin || vNormSq <= 0.0 || !double.IsFinite(vNormSq))
            {
                res[j] = double.NaN;
                continue;
            }
            double den = (kn * Math.Abs(b) + Math.Abs(a) * gn) * Math.Sqrt(vNormSq);
            if (den > 0.0 && double.IsFinite(numSq))
            {
                res[j] = Math.Sqrt(numSq) / den;
            }
            else if (gMax == 0.0 && double.IsInfinity(q) && numSq == 0.0)
            {
                // Exact zero geometric stiffness (unloaded): G*v = 0 kernel identity holds exactly; 0/0 normalized residual is undefined (0 error).
                res[j] = 0.0;
            }
            else
            {
                res[j] = double.NaN;
            }
        }
        return res;
    }

    /// <summary>
    /// Independent verified Bunch-Kaufman LDL^T congruence inertia check on strict-symmetric pencil G - shift*K.
    /// Proves ||W (G - t K) W^T - J||_2 &lt;= min(||.||_F, ||.||_inf) &lt; 1 using TripleBound.
    /// </summary>
    public static (bool Verified, int NegCount, int PosCount, double Bound, string Message)
        VerifiedLdlInertia(double[,] kSym, double[,] gSym, double shift)
    {
        int n = kSym.GetLength(0);
        var m = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double val = gSym[i, j] - shift * kSym[i, j];
                if (!double.IsFinite(val)) return (false, 0, 0, double.PositiveInfinity, "NonFiniteShiftedMatrix");
                m[i, j] = val;
            }
        }
        // Symmetrize exact rounding artifact in g - shift*k so m[i,j] == m[j,i].
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                m[j, i] = m[i, j];

        // Bunch-Kaufman partial pivoting LDL^T factorization: P * M * P^T = L * D * L^T.
        var a = (double[,])m.Clone();
        var perm = new int[n];
        for (int i = 0; i < n; i++) perm[i] = i;

        var l = new double[n, n];
        for (int i = 0; i < n; i++) l[i, i] = 1.0;

        var d1 = new double[n];
        var d2Sub = new double[n]; // off-diagonal for 2x2 block starting at k
        var is2x2 = new bool[n];

        double alphaBk = (1.0 + Math.Sqrt(17.0)) / 8.0;
        int k = 0;
        while (k < n)
        {
            double absAkk = Math.Abs(a[k, k]);
            int r = k;
            double omega1 = 0.0;
            for (int i = k + 1; i < n; i++)
            {
                double v = Math.Abs(a[i, k]);
                if (v > omega1) { omega1 = v; r = i; }
            }

            if (absAkk == 0.0 && omega1 == 0.0)
                return (false, 0, 0, double.PositiveInfinity, "ZeroPivotInBK");

            int step = 1;
            if (absAkk >= alphaBk * omega1)
            {
                step = 1;
            }
            else
            {
                double omegaR = 0.0;
                for (int i = k; i < n; i++)
                {
                    if (i == r) continue;
                    double v = Math.Abs(i > r ? a[i, r] : a[r, i]);
                    if (v > omegaR) omegaR = v;
                }
                if (absAkk * omegaR >= alphaBk * omega1 * omega1)
                {
                    step = 1;
                }
                else if (Math.Abs(a[r, r]) >= alphaBk * omegaR)
                {
                    SwapSymRowsCols(a, l, perm, k, r, k);
                    step = 1;
                }
                else
                {
                    SwapSymRowsCols(a, l, perm, k + 1, r, k);
                    step = 2;
                }
            }

            if (step == 1)
            {
                double piv = a[k, k];
                if (!double.IsFinite(piv) || piv == 0.0)
                    return (false, 0, 0, double.PositiveInfinity, "Singular1x1Pivot");
                d1[k] = piv;
                double invP = 1.0 / piv;
                for (int i = k + 1; i < n; i++)
                {
                    double lik = a[i, k] * invP;
                    l[i, k] = lik;
                    for (int j = k + 1; j <= i; j++)
                    {
                        a[i, j] -= lik * a[j, k];
                        a[j, i] = a[i, j];
                    }
                }
                k += 1;
            }
            else
            {
                double a11 = a[k, k], a21 = a[k + 1, k], a22 = a[k + 1, k + 1];
                double det = a11 * a22 - a21 * a21;
                if (!double.IsFinite(det) || det == 0.0)
                    return (false, 0, 0, double.PositiveInfinity, "Singular2x2Pivot");
                d1[k] = a11;
                d1[k + 1] = a22;
                d2Sub[k] = a21;
                is2x2[k] = true;

                double invDet = 1.0 / det;
                for (int i = k + 2; i < n; i++)
                {
                    double b1 = a[i, k], b2 = a[i, k + 1];
                    double li1 = (a22 * b1 - a21 * b2) * invDet;
                    double li2 = (-a21 * b1 + a11 * b2) * invDet;
                    l[i, k] = li1;
                    l[i, k + 1] = li2;
                }
                for (int i = k + 2; i < n; i++)
                {
                    double li1 = l[i, k], li2 = l[i, k + 1];
                    for (int j = k + 2; j <= i; j++)
                    {
                        a[i, j] -= li1 * a[j, k] + li2 * a[j, k + 1];
                        a[j, i] = a[i, j];
                    }
                }
                k += 2;
            }
        }

        // Invert lower unit triangular L via forward substitution -> L^-1, then form W = |D|^{-1/2} Q^T L^{-1} P.
        var lInv = new double[n, n];
        for (int col = 0; col < n; col++)
        {
            lInv[col, col] = 1.0;
            for (int i = col + 1; i < n; i++)
            {
                double s = 0.0;
                for (int j = col; j < i; j++) s -= l[i, j] * lInv[j, col];
                lInv[i, col] = s;
            }
        }

        // Apply P to columns of L^-1 -> T = L^-1 * P  (row i, col perm[c] gets lInv[i, c])
        var tMat = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int c = 0; c < n; c++)
                tMat[i, perm[c]] = lInv[i, c];

        // Construct W = |D|^{-1/2} * Q^T * T and diagonal signature J = diag(+-1).
        var w = new double[n, n];
        var jSign = new double[n];
        int nNeg = 0, nPos = 0;
        k = 0;
        while (k < n)
        {
            if (!is2x2[k])
            {
                double ev = d1[k];
                if (!double.IsFinite(ev) || ev == 0.0)
                    return (false, 0, 0, double.PositiveInfinity, "Zero1x1Diag");
                double sc = 1.0 / Math.Sqrt(Math.Abs(ev));
                jSign[k] = ev > 0.0 ? 1.0 : -1.0;
                if (ev > 0.0) nPos++; else nNeg++;
                for (int c = 0; c < n; c++) w[k, c] = sc * tMat[k, c];
                k += 1;
            }
            else
            {
                double a11 = d1[k], a21 = d2Sub[k], a22 = d1[k + 1];
                // Exact 2x2 symmetric eigendecomposition
                double tr = a11 + a22;
                double diff = a11 - a22;
                double disc = Math.Sqrt(diff * diff + 4.0 * a21 * a21);
                double lam1 = 0.5 * (tr + disc);
                double lam2 = 0.5 * (tr - disc);
                if (!double.IsFinite(lam1) || !double.IsFinite(lam2) || lam1 == 0.0 || lam2 == 0.0)
                    return (false, 0, 0, double.PositiveInfinity, "Singular2x2Eigen");

                // Orthonormal eigenvectors q1, q2
                double q11, q21;
                if (Math.Abs(a21) == 0.0)
                {
                    if (a11 >= a22) { q11 = 1.0; q21 = 0.0; }
                    else { q11 = 0.0; q21 = 1.0; }
                }
                else
                {
                    double vx = lam1 - a22;
                    double vy = a21;
                    double vn = Math.Sqrt(vx * vx + vy * vy);
                    q11 = vx / vn;
                    q21 = vy / vn;
                }
                double q12 = -q21, q22 = q11;

                double sc1 = 1.0 / Math.Sqrt(Math.Abs(lam1));
                double sc2 = 1.0 / Math.Sqrt(Math.Abs(lam2));
                jSign[k] = lam1 > 0.0 ? 1.0 : -1.0;
                jSign[k + 1] = lam2 > 0.0 ? 1.0 : -1.0;
                if (lam1 > 0.0) nPos++; else nNeg++;
                if (lam2 > 0.0) nPos++; else nNeg++;

                for (int c = 0; c < n; c++)
                {
                    double t1 = tMat[k, c], t2 = tMat[k + 1, c];
                    w[k, c] = sc1 * (q11 * t1 + q21 * t2);
                    w[k + 1, c] = sc2 * (q12 * t1 + q22 * t2);
                }
                k += 2;
            }
        }

        if (!AllFinite(w)) return (false, 0, 0, double.PositiveInfinity, "NonFiniteCongruenceFactor");

        // Rigorous TripleBound on W * M * W^T vs J!
        double[,] wt = Transpose(w);
        var (hHat, errH) = TripleBound(w, m, wt);
        double froSq = 0.0;
        double maxRowSum = 0.0;
        for (int i = 0; i < n; i++)
        {
            double rSum = 0.0;
            for (int j = 0; j < n; j++)
            {
                double target = (i == j) ? jSign[i] : 0.0;
                double d = Math.Abs(hHat[i, j] - target) + errH[i, j];
                if (!double.IsFinite(d)) return (false, 0, 0, double.PositiveInfinity, "NonFiniteBound");
                froSq += d * d;
                rSum += d;
            }
            if (rSum > maxRowSum) maxRowSum = rSum;
        }
        double bound = Math.Min(Math.Sqrt(froSq), maxRowSum);
        bool ok = double.IsFinite(bound) && bound < 1.0;
        return (ok, nNeg, nPos, bound, ok ? "VerifiedBKCongruence" : $"BoundNotLessThanOne({bound:E2})");
    }

    private static void SwapSymRowsCols(double[,] a, double[,] l, int[] perm, int p, int q, int k)
    {
        if (p == q) return;
        int n = a.GetLength(0);
        (perm[p], perm[q]) = (perm[q], perm[p]);
        for (int j = 0; j < n; j++) (a[p, j], a[q, j]) = (a[q, j], a[p, j]);
        for (int i = 0; i < n; i++) (a[i, p], a[i, q]) = (a[i, q], a[i, p]);
        for (int j = 0; j < k; j++) (l[p, j], l[q, j]) = (l[q, j], l[p, j]);
    }

    public sealed record GershgorinResult(
        bool Certified,
        string Reason,
        List<CertifiedComponentInternal> Components,
        double ThetaA,
        double MaxDavisKahanSinTheta,
        string BestSimilarity);

    public sealed record CertifiedComponentInternal(
        int BlockId,
        int Multiplicity,
        string Kind,
        double MuLo,
        double MuHi,
        ExactInterval ExactLambda,
        double LambdaMid,
        double RelBound,
        int[]? BlockCols = null,
        int[]? GlobalCols = null);

    /// <summary>
    /// Rigorous 4-similarity Gershgorin disk certification on M = (U^T K V)^-1 (U^T G V).
    /// Produces outward-rounded ExactIntervals so downstream boundary cluster checks have zero rounding error.
    /// </summary>
    public static GershgorinResult CertifyGershgorinBlock(
        double[,] kBlk,
        double[,] gBlk,
        double[,] uMat,
        double[,] vMat,
        bool strictSym,
        int provenNullity,
        int expShift, bool compensated = false)
    {
        int n = kBlk.GetLength(0);
        double[,] ut = Transpose(uMat);
        var (aHat, eA) = TripleBound(ut, kBlk, vMat, compensated);
        var (bHat, eB) = TripleBound(ut, gBlk, vMat, compensated);
        return CertifyProjected(aHat, eA, bHat, eB, strictSym, provenNullity, expShift);
    }

    internal static GershgorinResult CertifyProjected(double[,] aHat, double[,] eA, double[,] bHat,
        double[,] eB, bool strictSym, int provenNullity, int expShift)
    {
        int n = aHat.GetLength(0);

        double thetaASq = 0.0;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double diff = Math.Abs(aHat[i, j] - (i == j ? 1.0 : 0.0)) + eA[i, j];
                if (!double.IsFinite(diff))
                    return new(false, "NonFiniteABound", [], double.PositiveInfinity, double.NaN, "none");
                thetaASq += diff * diff;
            }
        }
        double thetaA = Math.Sqrt(thetaASq);
        if (!(thetaA < 0.5))
            return new(false, $"ThetaATooLarge({thetaA:E2})", [], thetaA, double.NaN, "none");

        // Bound M = A^-1 B = B + (A^-1 - I) B; ||A^-1 - I||_F <= thetaA / (1 - thetaA).
        // Entrywise: |(A^-1 - I)_ij| <= thetaA / (1 - thetaA), or tighter per-column norm bound!
        double invFactor = thetaA / (1.0 - thetaA);
        var bColNorm = new double[n];
        var mDiag = new double[n];
        for (int j = 0; j < n; j++)
        {
            mDiag[j] = bHat[j, j];
            double s = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ub = Math.Abs(bHat[i, j]) + eB[i, j];
                s += ub * ub;
            }
            bColNorm[j] = Math.Sqrt(s);
        }

        // Entrywise upper bound on off-diagonal |M_ij| and diagonal perturbation |M_ii - bHat_ii|
        // |M_ij - bHat_ij| <= eB_ij + invFactor * ||B(:,j)||_2  (Cauchy-Schwarz on row i of (A^-1 - I))
        // Even tighter: row-wise bound rA_i = sqrt(sum_k (|(A-I)_ik| + eA_ik)^2) => ||e_i^T (A^-1 - I)||_2 <= rA_i / (1 - thetaA)!
        var rowNormA = new double[n];
        for (int i = 0; i < n; i++)
        {
            double s = 0.0;
            for (int j = 0; j < n; j++)
            {
                double d = Math.Abs(aHat[i, j] - (i == j ? 1.0 : 0.0)) + eA[i, j];
                s += d * d;
            }
            rowNormA[i] = Math.Sqrt(s) / (1.0 - thetaA);
        }

        var offAbs = new double[n, n];
        var diagErr = new double[n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double eM = eB[i, j] + Math.Min(invFactor, rowNormA[i]) * bColNorm[j];
                if (i == j)
                    diagErr[i] = eM;
                else
                    offAbs[i, j] = Math.Abs(bHat[i, j]) + eM;
            }
        }

        // Try 4 valid global similarities: Row, Col, ScaledRow (by |mDiag|), ScaledCol (by |mDiag|).
        string[] modeNames = ["Row", "Col", "ScaledRow", "ScaledCol"];
        string lastReason = "NoValidSimilarity";
        double maxSinTheta = 0.0;

        foreach (string mode in modeNames)
        {
            var radii = new double[n];
            var dScale = new double[n];
            for (int i = 0; i < n; i++)
            {
                double mag = Math.Abs(mDiag[i]);
                dScale[i] = (mode.StartsWith("Scaled") && mag > 1e-300) ? mag : 1.0;
            }

            bool finiteR = true;
            for (int i = 0; i < n; i++)
            {
                double rSum = diagErr[i];
                if (mode is "Row" or "ScaledRow")
                {
                    for (int j = 0; j < n; j++)
                    {
                        if (i == j) continue;
                        rSum += offAbs[i, j] * (dScale[i] / dScale[j]);
                    }
                }
                else
                {
                    for (int j = 0; j < n; j++)
                    {
                        if (i == j) continue;
                        rSum += offAbs[j, i] * (dScale[i] / dScale[j]);
                    }
                }
                // Outward-round radius for IEEE-754 safety
                rSum = rSum * (1.0 + 8.0 * n * UnitRoundoff) + 4.0 * n * EtaSubnormal;
                if (!double.IsFinite(rSum)) { finiteR = false; break; }
                radii[i] = rSum;
            }
            if (!finiteR) { lastReason = $"NonFiniteRadius({mode})"; continue; }

            // Build exact rational intervals [mu_hat - rad_safe, mu_hat + rad_safe] directly (no fp64 subtraction rounding!)
            var disks = new (ExactInterval MuIv, int Idx)[n];
            for (int i = 0; i < n; i++)
            {
                double radSafe = radii[i] * (1.0 + 4.0 * UnitRoundoff) + (2.0 * n + 4.0) * EtaSubnormal;
                if (!double.IsFinite(radSafe)) { finiteR = false; break; }
                disks[i] = (ExactInterval.FromFloatDisk(mDiag[i], radSafe), i);
            }
            if (!finiteR) { lastReason = $"NonFiniteRadiusSafe({mode})"; continue; }

            Array.Sort(disks, (x, y) =>
            {
                int c1 = x.MuIv.Lo.CompareTo(y.MuIv.Lo);
                if (c1 != 0) return c1;
                int c2 = x.MuIv.Hi.CompareTo(y.MuIv.Hi);
                return c2 != 0 ? c2 : x.Idx.CompareTo(y.Idx);
            });

            var merged = new List<(ExactInterval MuIv, int Mult, List<int> Members)>();
            int idx = 0;
            while (idx < n)
            {
                ExactInterval cIv = disks[idx].MuIv;
                var mem = new List<int> { disks[idx].Idx };
                int k = idx + 1;
                while (k < n && disks[k].MuIv.Lo <= cIv.Hi)
                {
                    cIv = cIv.Union(disks[k].MuIv);
                    mem.Add(disks[k].Idx);
                    k++;
                }
                mem.Sort();
                merged.Add((cIv, mem.Count, mem));
                idx = k;
            }

            // Validate every connected disk component.
            var comps = new List<CertifiedComponentInternal>();
            bool modeOk = true;
            int zeroCompCount = 0;
            double worstDk = 0.0;

            for (int ci = 0; ci < merged.Count; ci++)
            {
                var (muIv, mult, mem) = merged[ci];
                if (muIv.ContainsZero)
                {
                    zeroCompCount += mult;
                    if (provenNullity == 0)
                    {
                        lastReason = "DiskContainsZeroWithoutNullityProof";
                        modeOk = false;
                        break;
                    }
                    if (mult != provenNullity)
                    {
                        lastReason = $"ZeroDiskCardinalityMismatch({mult}!={provenNullity})";
                        modeOk = false;
                        break;
                    }
                    comps.Add(new CertifiedComponentInternal(
                        BlockId: -1,
                        Multiplicity: mult,
                        Kind: "inf",
                        MuLo: 0.0,
                        MuHi: 0.0,
                        ExactLambda: new ExactInterval(ExactRational.Zero, ExactRational.Zero),
                        LambdaMid: double.PositiveInfinity,
                        RelBound: 0.0,
                        BlockCols: mem.ToArray()));
                    continue;
                }

                // HARD RULE: NearSymmetric/Asymmetric blocks MUST NOT assume overlapping disks (mult >= 2) are real!
                if (!strictSym && mult > 1)
                {
                    lastReason = $"NearOrAsymOverlappingDisks(mult={mult})";
                    modeOk = false;
                    break;
                }

                // Exact rational interval for lambda = 2^expShift / mu
                ExactInterval lamIv = ExactInterval.ReciprocalScaled(muIv, expShift);
                string kind = lamIv.ClassifyAgainstFloor();
                if (kind is "zero_straddle" or "floor_straddle")
                {
                    lastReason = kind == "zero_straddle" ? "ZeroStraddle" : "IntervalStraddlesFloor1e-12";
                    modeOk = false;
                    break;
                }

                if (!lamIv.RelHalfWidthLe(ExactRational.RelativeBoundThreshold))
                {
                    lastReason = $"RelativeBoundExceeded({lamIv.RelHalfWidthDoubleUp():E2})";
                    modeOk = false;
                    break;
                }

                double lamLo = lamIv.LoDoubleDown();
                double lamHi = lamIv.HiDoubleUp();
                double lamMid = lamIv.MidpointDouble();
                if (!double.IsFinite(lamLo) || !double.IsFinite(lamHi) || !double.IsFinite(lamMid) || lamMid == 0.0)
                {
                    lastReason = "NonFiniteOrZeroLambdaInterval";
                    modeOk = false;
                    break;
                }

                double rel = lamIv.RelHalfWidthDoubleUp();
                double muLoD = muIv.LoDoubleDown();
                double muHiD = muIv.HiDoubleUp();

                // Davis-Kahan sin(theta) bound for strictly symmetric clusters
                if (strictSym && merged.Count > 1)
                {
                    double gap = double.PositiveInfinity;
                    if (ci > 0)
                    {
                        ExactRational gq = muIv.Lo - merged[ci - 1].MuIv.Hi;
                        if (gq > ExactRational.Zero) gap = Math.Min(gap, gq.ToDoubleDown());
                    }
                    if (ci + 1 < merged.Count)
                    {
                        ExactRational gq = merged[ci + 1].MuIv.Lo - muIv.Hi;
                        if (gq > ExactRational.Zero) gap = Math.Min(gap, gq.ToDoubleDown());
                    }
                    if (gap > 0.0)
                    {
                        double radMax = 0.5 * (muHiD - muLoD);
                        double sinT = Math.Min(1.0, radMax / gap);
                        if (sinT > worstDk) worstDk = sinT;
                    }
                }

                comps.Add(new CertifiedComponentInternal(
                    BlockId: -1,
                    Multiplicity: mult,
                    Kind: kind,
                    MuLo: muLoD,
                    MuHi: muHiD,
                    ExactLambda: lamIv,
                    LambdaMid: lamMid,
                    RelBound: rel,
                    BlockCols: mem.ToArray()));
            }

            if (modeOk && zeroCompCount != provenNullity)
            {
                lastReason = $"TotalZeroDiskMismatch({zeroCompCount}!={provenNullity})";
                modeOk = false;
            }

            if (modeOk)
            {
                maxSinTheta = worstDk;
                return new GershgorinResult(true, $"CertifiedGershgorin({mode})", comps, thetaA, maxSinTheta, mode);
            }
        }

        return new GershgorinResult(false, lastReason, [], thetaA, double.NaN, "none");
    }

    /// <summary>
    /// Computes singular values of an m x k matrix (k &lt;= m) via one-sided Jacobi SVD on A^T A.
    /// Used for cluster column-rank checks (sigma_min/sigma_max &gt; 1e-12) and large common-nullspace probes.
    /// </summary>
    public static double[] SingularValues(double[,] a)
    {
        int m = a.GetLength(0), k = a.GetLength(1);
        if (k == 0) return [];
        if (k == 1)
        {
            double s = 0.0;
            for (int i = 0; i < m; i++) s += a[i, 0] * a[i, 0];
            return [Math.Sqrt(s)];
        }

        // One-sided Jacobi orthogonalization on columns of A (accurate even for tiny singular values!).
        // Jacobi repeatedly walks pairs of columns. Pack each column contiguously once.
        var w = ToColMajor(a);
        const int maxSweeps = 40;
        for (int sweep = 0; sweep < maxSweeps; sweep++)
        {
            bool converged = true;
            for (int p = 0; p < k - 1; p++)
            {
                for (int q = p + 1; q < k; q++)
                {
                    int ip = p * m, iq = q * m;
                    double app = 0.0, aqq = 0.0, apq = 0.0;
                    for (int i = 0; i < m; i++)
                    {
                        double wp = w[ip + i], wq = w[iq + i];
                        app += wp * wp;
                        aqq += wq * wq;
                        apq += wp * wq;
                    }
                    if (Math.Abs(apq) <= 1e-15 * Math.Sqrt(app * aqq))
                        continue;
                    converged = false;
                    double tau = (aqq - app) / (2.0 * apq);
                    double t = (tau >= 0.0 ? 1.0 : -1.0) / (Math.Abs(tau) + Math.Sqrt(1.0 + tau * tau));
                    double c = 1.0 / Math.Sqrt(1.0 + t * t);
                    double s = t * c;
                    for (int i = 0; i < m; i++)
                    {
                        double wp = w[ip + i], wq = w[iq + i];
                        w[ip + i] = c * wp - s * wq;
                        w[iq + i] = s * wp + c * wq;
                    }
                }
            }
            if (converged) break;
        }

        var sv = new double[k];
        for (int j = 0; j < k; j++)
        {
            double s = 0.0;
            for (int i = 0; i < m; i++) s += w[j * m + i] * w[j * m + i];
            sv[j] = Math.Sqrt(s);
        }
        Array.Sort(sv, (x, y) => y.CompareTo(x));
        return sv;
    }

    public static (bool RankOk, double MinRatio) CheckClusterSvdRank(double[,] vPub, double[] posVals)
    {
        int n = vPub.GetLength(0);
        int count = posVals.Length;
        if (count <= 1) return (true, 1.0);

        double minRatio = 1.0;
        int start = 0;
        while (start < count)
        {
            int end = start + 1;
            while (end < count)
            {
                double a = posVals[end - 1], b = posVals[end];
                if (a != b && Math.Abs(b - a) > ClusterGapTolerance * Math.Max(Math.Abs(a), Math.Abs(b)))
                    break;
                end++;
            }
            int len = end - start;
            if (len > 1)
            {
                var sub = new double[n, len];
                for (int j = 0; j < len; j++)
                {
                    double normSq = 0.0;
                    for (int i = 0; i < n; i++) normSq += vPub[i, start + j] * vPub[i, start + j];
                    double norm = Math.Sqrt(normSq);
                    if (norm <= 0.0 || !double.IsFinite(norm)) return (false, 0.0);
                    for (int i = 0; i < n; i++) sub[i, j] = vPub[i, start + j] / norm;
                }
                double[] sv = SingularValues(sub);
                if (sv.Length == 0 || sv[0] == 0.0 || !double.IsFinite(sv[^1])) return (false, 0.0);
                double ratio = sv[^1] / sv[0];
                if (ratio < minRatio) minRatio = ratio;
                if (ratio <= RankRatioTolerance) return (false, ratio);
            }
            start = end;
        }
        return (true, minRatio);
    }

    /// <summary>
    /// Computes maximum principal angle (radians) between two column subspaces A and B via SVD of Q_A^T Q_B.
    /// </summary>
    public static double MaxPrincipalAngleRadians(double[,] a, double[,] b)
    {
        double[,] qa = OrthonormalizeColumns(a);
        double[,] qb = OrthonormalizeColumns(b);
        int k = qa.GetLength(1);
        int m = qa.GetLength(0);
        // Compute R = QB - QA * (QA^T * QB) -> asin(||R||_2) (accurate for tiny angles!)
        double[,] qatQb = MatMul(Transpose(qa), qb);
        double[,] proj = MatMul(qa, qatQb);
        var diff = new double[m, k];
        for (int i = 0; i < m; i++)
            for (int j = 0; j < k; j++)
                diff[i, j] = qb[i, j] - proj[i, j];
        double[] sv = SingularValues(diff);
        double s = sv.Length > 0 ? Math.Clamp(sv[0], 0.0, 1.0) : 0.0;
        return Math.Asin(s);
    }

    public static double[,] OrthonormalizeColumns(double[,] a)
    {
        int m = a.GetLength(0), k = a.GetLength(1);
        var q = (double[,])a.Clone();
        for (int j = 0; j < k; j++)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                for (int prev = 0; prev < j; prev++)
                {
                    double dot = 0.0;
                    for (int i = 0; i < m; i++) dot += q[i, prev] * q[i, j];
                    for (int i = 0; i < m; i++) q[i, j] -= dot * q[i, prev];
                }
            }
            double n2 = 0.0;
            for (int i = 0; i < m; i++) n2 += q[i, j] * q[i, j];
            double norm = Math.Sqrt(n2);
            if (norm > 0.0)
                for (int i = 0; i < m; i++) q[i, j] /= norm;
        }
        return q;
    }

    public static string OrthonormalProjectorSha256(double[,] cols)
    {
        double[,] q = OrthonormalizeColumns(cols);
        double[,] proj = MatMul(q, Transpose(q));
        return Sha256LittleEndian(ToRowMajor(proj));
    }

    public static double ComputeMac(double[] v1, double[] v2)
    {
        double d12 = 0.0, d11 = 0.0, d22 = 0.0;
        for (int i = 0; i < v1.Length; i++)
        {
            d12 += v1[i] * v2[i];
            d11 += v1[i] * v1[i];
            d22 += v2[i] * v2[i];
        }
        double den = d11 * d22;
        return den > 0.0 ? (d12 * d12) / den : 0.0;
    }
}
