using System.Diagnostics;
using System.Numerics;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Blind Exact Signed-Permutation Involution Decomposition (ported from Animusphere CERT-R involution.py).
///
/// Given ANY real binary64 matrix pencil (K, G) (strictly symmetric, near-symmetric, or asymmetric),
/// searches purely algebraically for bit-exact signed-permutation involutions:
///     S^2 = I,  S^T = S,  S K S^T == K,  S G S^T == G  (exact elementwise bit equality).
///
/// A maximal pairwise-commuting independent set {S_1, ..., S_k} generates an abelian 2-group of order 2^k
/// and decomposes R^m into exact orthogonal invariant subspaces via integer basis matrices H_c with:
///     H_all^T H_all = exact positive diagonal,
///     S_b H_c == chi_c(b) H_c  (machine-verified exact integer equality),
/// mathematically proving H_c^T K H_{c'} == 0 and H_c^T G H_{c'} == 0 for all c != c' with ZERO rounding
/// error and ZERO symmetrization of (K, G).
///
/// Strictly blind: zero file I/O, zero case names, strict node/time budget caps.
/// </summary>
public static class ExactInvolutionDecomposer
{
    public sealed record ExactInvolutionDecomp(
        int Order,
        int NumGenerators,
        List<long[,]> SubspaceBases,
        List<int> SubspaceCharacters,
        long[] DiagGram,
        int SearchNodes,
        double ElapsedMs);

    private sealed class RowSignature : IEquatable<RowSignature>
    {
        private readonly double _kii;
        private readonly double _gii;
        private readonly double[] _kRow;
        private readonly double[] _kCol;
        private readonly double[] _gRow;
        private readonly double[] _gCol;
        private readonly int _hash;

        public RowSignature(double[,] k, double[,] g, int i)
        {
            int m = k.GetLength(0);
            _kii = NormalizeZero(k[i, i]);
            _gii = NormalizeZero(g[i, i]);
            _kRow = SortedNonZeroAbsRow(k, i, m);
            _kCol = SortedNonZeroAbsCol(k, i, m);
            _gRow = SortedNonZeroAbsRow(g, i, m);
            _gCol = SortedNonZeroAbsCol(g, i, m);

            var hc = new HashCode();
            hc.Add(_kii);
            hc.Add(_gii);
            foreach (double v in _kRow) hc.Add(v);
            hc.Add(_kRow.Length);
            foreach (double v in _kCol) hc.Add(v);
            hc.Add(_kCol.Length);
            foreach (double v in _gRow) hc.Add(v);
            hc.Add(_gRow.Length);
            foreach (double v in _gCol) hc.Add(v);
            hc.Add(_gCol.Length);
            _hash = hc.ToHashCode();
        }

        private static double NormalizeZero(double v) => v == 0.0 ? 0.0 : v;

        private static double[] SortedNonZeroAbsRow(double[,] a, int row, int m)
        {
            var list = new List<double>();
            for (int j = 0; j < m; j++)
            {
                double v = a[row, j];
                if (v != 0.0) list.Add(Math.Abs(v));
            }
            list.Sort();
            return list.ToArray();
        }

        private static double[] SortedNonZeroAbsCol(double[,] a, int col, int m)
        {
            var list = new List<double>();
            for (int i = 0; i < m; i++)
            {
                double v = a[i, col];
                if (v != 0.0) list.Add(Math.Abs(v));
            }
            list.Sort();
            return list.ToArray();
        }

        public bool Equals(RowSignature? other)
        {
            if (other is null) return false;
            if (_hash != other._hash) return false;
            if (_kii != other._kii || _gii != other._gii) return false;
            return _kRow.AsSpan().SequenceEqual(other._kRow)
                && _kCol.AsSpan().SequenceEqual(other._kCol)
                && _gRow.AsSpan().SequenceEqual(other._gRow)
                && _gCol.AsSpan().SequenceEqual(other._gCol);
        }

        public override bool Equals(object? obj) => obj is RowSignature rs && Equals(rs);
        public override int GetHashCode() => _hash;
    }

    public static ExactInvolutionDecomp? FindExactInvolutionDecomposition(
        double[,] k,
        double[,] g,
        int maxGenerators = 4,
        int maxFound = 32,
        int maxNodes = 50_000,
        double maxSearchMs = 500.0,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        int m = k.GetLength(0);
        if (m < 2) return null;

        var sigs = new RowSignature[m];
        var classes = new Dictionary<RowSignature, List<int>>();
        for (int i = 0; i < m; i++)
        {
            sigs[i] = new RowSignature(k, g, i);
            if (!classes.TryGetValue(sigs[i], out var list))
            {
                list = new List<int>();
                classes[sigs[i]] = list;
            }
            list.Add(i);
        }

        // On a single connected component, p == id forces s == +-I (trivial).
        bool anyClassGe2 = false;
        foreach (var kv in classes)
        {
            if (kv.Value.Count >= 2) { anyClassGe2 = true; break; }
        }
        if (!anyClassGe2) return null;

        var nbrs = new int[m][];
        for (int i = 0; i < m; i++)
        {
            var nb = new List<int>();
            for (int j = 0; j < m; j++)
            {
                if (j == i) continue;
                if (k[i, j] != 0.0 || k[j, i] != 0.0 || g[i, j] != 0.0 || g[j, i] != 0.0)
                    nb.Add(j);
            }
            nbrs[i] = nb.ToArray();
        }

        var found = new List<(int[] Perm, sbyte[] Sign, int AbsTrace)>();
        var p = new int[m];
        var s = new sbyte[m];
        Array.Fill(p, -1);

        int nodesVisited = 0;
        bool aborted = false;

        bool CheckPartial(int i)
        {
            int pi = p[i];
            int si = s[i];
            foreach (int j in nbrs[i])
            {
                int pj = p[j];
                if (pj != -1)
                {
                    int ss = si * s[j];
                    if (k[pi, pj] != ss * k[i, j]
                        || k[pj, pi] != ss * k[j, i]
                        || g[pi, pj] != ss * g[i, j]
                        || g[pj, pi] != ss * g[j, i])
                        return false;
                }
            }
            foreach (int pj in nbrs[pi])
            {
                int j = p[pj];
                if (j != -1)
                {
                    int ss = si * s[pj];
                    if (k[pi, pj] != ss * k[i, j]
                        || k[pj, pi] != ss * k[j, i]
                        || g[pi, pj] != ss * g[i, j]
                        || g[pj, pi] != ss * g[j, i])
                        return false;
                }
            }
            return true;
        }

        bool Assign(int i, int pi, sbyte si)
        {
            if (p[i] != -1) return p[i] == pi && s[i] == si;
            if (p[pi] != -1) return p[pi] == i && s[pi] == si;
            if (!sigs[i].Equals(sigs[pi])) return false;

            p[i] = pi; s[i] = si;
            p[pi] = i; s[pi] = si;
            if (!CheckPartial(i) || (pi != i && !CheckPartial(pi)))
            {
                p[i] = -1; s[i] = 0;
                p[pi] = -1; s[pi] = 0;
                return false;
            }
            return true;
        }

        void Backtrack()
        {
            if (aborted || found.Count >= maxFound) return;
            nodesVisited++;
            if (nodesVisited > maxNodes || ((nodesVisited & 255) == 0 && (ct.IsCancellationRequested || sw.Elapsed.TotalMilliseconds > maxSearchMs)))
            {
                aborted = true;
                return;
            }

            int bestI = -1;
            List<(int Pi, sbyte Si)>? bestCands = null;

            for (int i = 0; i < m; i++)
            {
                if (p[i] != -1) continue;
                var cls = classes[sigs[i]];
                var cands = new List<(int Pi, sbyte Si)>();
                var nbI = nbrs[i];

                foreach (int pi in cls)
                {
                    if (p[pi] != -1) continue;
                    for (int sIdx = 0; sIdx < 2; sIdx++)
                    {
                        sbyte si = sIdx == 0 ? (sbyte)1 : (sbyte)-1;
                        bool ok = true;
                        for (int ni = 0; ni < nbI.Length; ni++)
                        {
                            int j = nbI[ni];
                            int pj = p[j];
                            if (pj == -1) continue;
                            int ss = si * s[j];
                            if (k[pi, pj] != ss * k[i, j]
                                || k[pj, pi] != ss * k[j, i]
                                || g[pi, pj] != ss * g[i, j]
                                || g[pj, pi] != ss * g[j, i])
                            {
                                ok = false;
                                break;
                            }
                        }
                        if (ok) cands.Add((pi, si));
                    }
                }

                if (cands.Count == 0) return;
                if (bestCands is null || cands.Count < bestCands.Count)
                {
                    bestI = i;
                    bestCands = cands;
                    if (cands.Count == 1) break;
                }
            }

            if (bestI == -1)
            {
                // Skip trivial +I and -I
                bool isPlusI = true, isMinusI = true;
                int trace = 0;
                for (int i = 0; i < m; i++)
                {
                    if (p[i] != i || s[i] != 1) isPlusI = false;
                    if (p[i] != i || s[i] != -1) isMinusI = false;
                    if (p[i] == i) trace += s[i];
                }
                if (isPlusI || isMinusI) return;

                // Elementwise exact bit verification: S^T == S, S^2 == I, S K S^T == K, S G S^T == G
                if (VerifySignedPermutationInvolutionExact(k, g, p, s))
                {
                    found.Add(((int[])p.Clone(), (sbyte[])s.Clone(), Math.Abs(trace)));
                }
                return;
            }

            foreach (var (pi, si) in bestCands!)
            {
                if (Assign(bestI, pi, si))
                {
                    Backtrack();
                    p[bestI] = -1; s[bestI] = 0;
                    p[pi] = -1; s[pi] = 0;
                    if (aborted || found.Count >= maxFound) return;
                }
            }
        }

        Backtrack();
        if (found.Count == 0) return null;

        // Prefer balanced involutions (smallest |trace|) to maximize block size reduction
        found.Sort((a, b) => a.AbsTrace.CompareTo(b.AbsTrace));

        // Greedily select a maximal pairwise-commuting independent subset of involutions
        var chosen = new List<long[,]>();
        var groupMats = new List<long[,]>();
        var groupKeys = new HashSet<string>(StringComparer.Ordinal);

        var eye = new long[m, m];
        for (int i = 0; i < m; i++) eye[i, i] = 1;
        groupMats.Add(eye);
        groupKeys.Add(MatrixKey(eye));

        foreach (var (perm, sgn, _) in found)
        {
            if (chosen.Count >= maxGenerators) break;
            var sMat = BuildSignedPermMatrix(perm, sgn);
            string key = MatrixKey(sMat);
            if (groupKeys.Contains(key)) continue;

            bool commutesAll = true;
            foreach (var cMat in chosen)
            {
                if (!MatricesEqual(MulInt(sMat, cMat), MulInt(cMat, sMat)))
                {
                    commutesAll = false;
                    break;
                }
            }
            if (!commutesAll) continue;

            chosen.Add(sMat);
            var newMats = new List<long[,]>(groupMats.Count);
            foreach (var gm in groupMats)
            {
                var nm = MulInt(sMat, gm);
                groupKeys.Add(MatrixKey(nm));
                newMats.Add(nm);
            }
            groupMats.AddRange(newMats);
        }

        if (chosen.Count == 0) return null;

        int numGen = chosen.Count;
        var subspaceBases = new List<long[,]>();
        var subspaceChars = new List<int>();

        for (int c = 0; c < (1 << numGen); c++)
        {
            var pScaled = new long[m, m];
            for (int gIdx = 0; gIdx < groupMats.Count; gIdx++)
            {
                long sign = (BitOperations.PopCount((uint)(c & gIdx)) & 1) != 0 ? -1L : 1L;
                var gm = groupMats[gIdx];
                for (int i = 0; i < m; i++)
                    for (int j = 0; j < m; j++)
                        pScaled[i, j] += sign * gm[i, j];
            }

            var cols = new List<long[]>();
            var seenSupport = new HashSet<int>();
            for (int j = 0; j < m; j++)
            {
                int first = -1;
                long gVal = 0;
                for (int i = 0; i < m; i++)
                {
                    long v = pScaled[i, j];
                    if (v != 0)
                    {
                        if (first < 0) first = i;
                        gVal = Gcd(gVal, Math.Abs(v));
                    }
                }
                if (first < 0 || seenSupport.Contains(first)) continue;

                var col = new long[m];
                long flip = pScaled[first, j] < 0 ? -1L : 1L;
                for (int i = 0; i < m; i++)
                {
                    long v = pScaled[i, j];
                    if (v != 0)
                    {
                        col[i] = (v / gVal) * flip;
                        seenSupport.Add(i);
                    }
                }
                cols.Add(col);
            }

            if (cols.Count > 0)
            {
                var hc = new long[m, cols.Count];
                for (int colIdx = 0; colIdx < cols.Count; colIdx++)
                    for (int i = 0; i < m; i++)
                        hc[i, colIdx] = cols[colIdx][i];
                subspaceBases.Add(hc);
                subspaceChars.Add(c);
            }
        }

        if (subspaceBases.Count <= 1) return null;

        // Machine-verify the exact algebraic decomposition theorem elementwise!
        // 1. Total dimension conservation
        int totalDim = subspaceBases.Sum(h => h.GetLength(1));
        if (totalDim != m) return null;

        // 2. Exact orthogonality & invertibility over Q: H_all^T * H_all == diag(d_i) with all d_i > 0
        var hAll = new long[m, m];
        int offset = 0;
        foreach (var hc in subspaceBases)
        {
            int dc = hc.GetLength(1);
            for (int j = 0; j < dc; j++)
                for (int i = 0; i < m; i++)
                    hAll[i, offset + j] = hc[i, j];
            offset += dc;
        }
        var diagGram = new long[m];
        for (int i = 0; i < m; i++)
        {
            for (int j = 0; j < m; j++)
            {
                long dot = 0;
                for (int r = 0; r < m; r++) dot += hAll[r, i] * hAll[r, j];
                if (i == j)
                {
                    if (dot <= 0) return null;
                    diagGram[i] = dot;
                }
                else if (dot != 0)
                {
                    return null;
                }
            }
        }

        // 3. Exact joint-eigenspace identity: S_b * H_c == chi_c(b) * H_c for all b, c
        //    AND elementwise S_b K S_b^T == K, S_b G S_b^T == G for every chosen generator!
        //    Together these prove H_c^T K H_{c'} == 0 and H_c^T G H_{c'} == 0 over Q for all c != c'.
        for (int bIdx = 0; bIdx < chosen.Count; bIdx++)
        {
            var sb = chosen[bIdx];
            if (!VerifyIntMatrixInvolutionOnPencil(k, g, sb))
                return null;
            for (int sIdx = 0; sIdx < subspaceBases.Count; sIdx++)
            {
                int cMask = subspaceChars[sIdx];
                long expSign = ((cMask >> bIdx) & 1) != 0 ? -1L : 1L;
                var hc = subspaceBases[sIdx];
                int dc = hc.GetLength(1);
                for (int i = 0; i < m; i++)
                {
                    for (int j = 0; j < dc; j++)
                    {
                        long prod = 0;
                        for (int r = 0; r < m; r++)
                        {
                            long sbir = sb[i, r];
                            if (sbir != 0) prod += sbir * hc[r, j];
                        }
                        if (prod != expSign * hc[i, j])
                            return null;
                    }
                }
            }
        }

        return new ExactInvolutionDecomp(
            Order: m,
            NumGenerators: numGen,
            SubspaceBases: subspaceBases,
            SubspaceCharacters: subspaceChars,
            DiagGram: diagGram,
            SearchNodes: nodesVisited,
            ElapsedMs: sw.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// Forms reduced exact sub-pencil (H_c^T K H_c, H_c^T G H_c) in ExactRational (zero rounding error!),
    /// then converts to BigFloat288 while reporting whether any entry required 288-bit rounding.
    /// </summary>
    public static (BigFloat288[,] KSub, BigFloat288[,] GSub, double[,] KSubDouble, double[,] GSubDouble,
        ExactRational[,] KSubExact, ExactRational[,] GSubExact, bool AllEntriesExact288)
        ProjectSubspaceExact(double[,] kBlk, double[,] gBlk, long[,] hC)
    {
        int m = kBlk.GetLength(0);
        int dc = hC.GetLength(1);

        // Precompute sparse nonzero list per column of H_c (typically only 2 or 4 entries!)
        var colNz = new List<(int Row, long Val)>[dc];
        for (int c = 0; c < dc; c++)
        {
            var nz = new List<(int Row, long Val)>();
            for (int r = 0; r < m; r++)
                if (hC[r, c] != 0) nz.Add((r, hC[r, c]));
            colNz[c] = nz;
        }

        var kExact = new ExactRational[dc, dc];
        var gExact = new ExactRational[dc, dc];
        var kBf = new BigFloat288[dc, dc];
        var gBf = new BigFloat288[dc, dc];
        var kDbl = new double[dc, dc];
        var gDbl = new double[dc, dc];
        bool allExact = true;

        for (int i = 0; i < dc; i++)
        {
            var nzI = colNz[i];
            for (int j = 0; j < dc; j++)
            {
                var nzJ = colNz[j];
                ExactRational sumK = ExactRational.Zero;
                ExactRational sumG = ExactRational.Zero;
                for (int a = 0; a < nzI.Count; a++)
                {
                    int ri = nzI[a].Row;
                    long vi = nzI[a].Val;
                    for (int b = 0; b < nzJ.Count; b++)
                    {
                        int rj = nzJ[b].Row;
                        long vij = vi * nzJ[b].Val;
                        double kv = kBlk[ri, rj];
                        if (kv != 0.0)
                        {
                            ExactRational term = ExactRational.FromDoubleExact(kv);
                            sumK = vij == 1 ? sumK + term : (vij == -1 ? sumK - term : sumK + ExactRational.FromInt64(vij) * term);
                        }
                        double gv = gBlk[ri, rj];
                        if (gv != 0.0)
                        {
                            ExactRational term = ExactRational.FromDoubleExact(gv);
                            sumG = vij == 1 ? sumG + term : (vij == -1 ? sumG - term : sumG + ExactRational.FromInt64(vij) * term);
                        }
                    }
                }

                kExact[i, j] = sumK;
                gExact[i, j] = sumG;
                kBf[i, j] = BigFloat288.FromExactRational(sumK, out bool exK);
                gBf[i, j] = BigFloat288.FromExactRational(sumG, out bool exG);
                if (!exK || !exG) allExact = false;
                kDbl[i, j] = sumK.ToDoubleNearest();
                gDbl[i, j] = sumG.ToDoubleNearest();
            }
        }

        return (kBf, gBf, kDbl, gDbl, kExact, gExact, allExact);
    }

    private static bool VerifySignedPermutationInvolutionExact(double[,] k, double[,] g, int[] p, sbyte[] s)
    {
        int m = p.Length;
        for (int i = 0; i < m; i++)
        {
            int pi = p[i];
            if (pi < 0 || pi >= m || p[pi] != i) return false;
            if ((s[i] != 1 && s[i] != -1) || s[pi] != s[i]) return false;
        }
        // S_i,p[i] = s[i] => (S K S^T)_{i,j} = s[i] * s[j] * K_{p[i], p[j]}
        for (int i = 0; i < m; i++)
        {
            int pi = p[i];
            int si = s[i];
            for (int j = 0; j < m; j++)
            {
                int pj = p[j];
                int ss = si * s[j];
                if (ss * k[pi, pj] != k[i, j]) return false;
                if (ss * g[pi, pj] != g[i, j]) return false;
            }
        }
        return true;
    }

    private static bool VerifyIntMatrixInvolutionOnPencil(double[,] k, double[,] g, long[,] sMat)
    {
        int m = sMat.GetLength(0);
        var perm = new int[m];
        var sgn = new sbyte[m];
        Array.Fill(perm, -1);
        for (int i = 0; i < m; i++)
        {
            int nzCount = 0;
            for (int j = 0; j < m; j++)
            {
                if (sMat[i, j] != sMat[j, i]) return false;
                if (sMat[i, j] != 0)
                {
                    if (sMat[i, j] != 1 && sMat[i, j] != -1) return false;
                    perm[i] = j;
                    sgn[i] = (sbyte)sMat[i, j];
                    nzCount++;
                }
            }
            if (nzCount != 1) return false;
        }
        return VerifySignedPermutationInvolutionExact(k, g, perm, sgn);
    }

    private static long[,] BuildSignedPermMatrix(int[] p, sbyte[] s)
    {
        int m = p.Length;
        var mat = new long[m, m];
        for (int i = 0; i < m; i++) mat[i, p[i]] = s[i];
        return mat;
    }

    private static long[,] MulInt(long[,] a, long[,] b)
    {
        int m = a.GetLength(0);
        var c = new long[m, m];
        for (int i = 0; i < m; i++)
            for (int k = 0; k < m; k++)
            {
                long aik = a[i, k];
                if (aik == 0) continue;
                for (int j = 0; j < m; j++) c[i, j] += aik * b[k, j];
            }
        return c;
    }

    private static bool MatricesEqual(long[,] a, long[,] b)
    {
        int m = a.GetLength(0);
        for (int i = 0; i < m; i++)
            for (int j = 0; j < m; j++)
                if (a[i, j] != b[i, j]) return false;
        return true;
    }

    private static string MatrixKey(long[,] a)
    {
        int m = a.GetLength(0);
        var chars = new char[m * m];
        int idx = 0;
        for (int i = 0; i < m; i++)
            for (int j = 0; j < m; j++)
                chars[idx++] = a[i, j] == 0 ? '0' : (a[i, j] > 0 ? '+' : '-');
        return new string(chars);
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0) { long t = a % b; a = b; b = t; }
        return a == 0 ? 1 : a;
    }
}
