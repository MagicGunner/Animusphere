using System.Numerics;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Pure-C# 288-bit High-Precision Certification Engine (Tier 3) backed by zero-allocation BigFloat288.
/// Enforces B2's 288-bit precision ceiling, cooperative cancellation, and hard deadline checks.
/// Features:
///   - Exact 2x2 rational square-root detection (zero-width ExactIntervals for rational-root boundary pairs)
///   - Exact 288-bit rational nullspace injection for singular G blocks (n &lt;= 32)
///   - Separated Block-Cluster Newton-Sylvester (inter-cluster) + Intra-Cluster 2x2 / Cyclic Jacobi (3..24)
///   - Exact-input sub-pencil support for Tier 3I signed-permutation involution subspaces
///   - Rigorous 288-bit 4-similarity Gershgorin enclosure with outward-rounded ExactIntervals
/// Strictly blind: zero file I/O, zero case names, zero third-party dependencies.
/// </summary>
public static partial class HighPrecisionCertifier
{
    public sealed record HighPrecisionBlockOutcome(
        bool Certified,
        string StatusCode,
        string Reason,
        double[]? Lambdas,
        double[,]? LeftVectors,
        double[,]? RightVectors,
        List<DenseVerificationMath.CertifiedComponentInternal> Components);

    public static bool VerifyPositiveDefinite288(double[,] h, double asymBound, int precBits = 200)
    {
        int n = h.GetLength(0);
        var a = new BigFloat288[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                a[i, j] = BigFloat288.FromDouble(h[i, j]);

        BigFloat288 shift = BigFloat288.FromDouble(asymBound * 2.0 + Math.ScaleB(1.0, -(Math.Clamp(precBits, 160, 288) - 24)));
        for (int i = 0; i < n; i++)
            a[i, i] = BigFloat288.Sub(a[i, i], shift);

        var l = new BigFloat288[n, n];
        for (int j = 0; j < n; j++)
        {
            BigFloat288 sum = a[j, j];
            for (int k = 0; k < j; k++)
                sum = BigFloat288.Sub(sum, BigFloat288.Mul(l[j, k], l[j, k]));
            if (sum.Sign <= 0)
                return false;
            BigFloat288 diag = BigFloat288.Sqrt(sum);
            l[j, j] = diag;
            BigFloat288 invDiag = BigFloat288.Div(BigFloat288.One, diag);
            for (int i = j + 1; i < n; i++)
            {
                BigFloat288 s = a[i, j];
                for (int k = 0; k < j; k++)
                    s = BigFloat288.Sub(s, BigFloat288.Mul(l[i, k], l[j, k]));
                l[i, j] = BigFloat288.Mul(s, invDiag);
            }
        }
        return true;
    }

    public static HighPrecisionBlockOutcome CertifyBlockHighPrecision(
        double[,] kBlk,
        double[,] gBlk,
        double[,]? uSeed,
        double[,]? vSeed,
        bool strictSym,
        int provenNullity,
        int expShift,
        int precBits,
        DateTime deadlineUtc,
        CancellationToken ct,
        Func<ulong, bool>? checkMemoryBudget = null)
    {
        int n = kBlk.GetLength(0);
        precBits = Math.Clamp(precBits, 160, 288);

        if (ct.IsCancellationRequested)
            return new(false, "Cancelled", "CancelledBeforeTier3", null, null, null, []);
        if (DateTime.UtcNow > deadlineUtc)
            return new(false, "Timeout", "TimeoutBeforeTier3", null, null, null, []);

        // Pre-allocation memory check for 288-bit workspace (~12 dense BigFloat288[n,n] matrices, 48B each)
        ulong estTier3Bytes = checked(12UL * 48UL * (ulong)n * (ulong)n);
        if (checkMemoryBudget is not null && !checkMemoryBudget(estTier3Bytes))
            return new(false, "MemoryBudgetExceeded", "ManagedMemoryBudgetExceededBeforeTier3", null, null, null, []);

        if (n == 2)
        {
            return Certify2x2Exact288(
                ExactRationalLinearAlgebra.ToRationalMatrix(kBlk),
                ExactRationalLinearAlgebra.ToRationalMatrix(gBlk),
                strictSym, provenNullity, expShift, precBits);
        }

        if (uSeed is null || vSeed is null)
            return new(false, "UncertifiedSpectrum", "MissingSeedVectorsForTier3", null, null, null, []);

        var kf = Lift(kBlk);
        var gf = Lift(gBlk);
        ExactRational[,]? kRat = null;
        ExactRational[,]? gRat = null;
        if (provenNullity > 0 && n <= 32)
        {
            kRat = ExactRationalLinearAlgebra.ToRationalMatrix(kBlk);
            gRat = ExactRationalLinearAlgebra.ToRationalMatrix(gBlk);
        }

        return CertifyExactBlock288(
            kf, gf, kRat, gRat, inputsBitExact: true,
            uSeed, vSeed, strictSym, provenNullity, expShift, precBits, deadlineUtc, ct, checkMemoryBudget);
    }

    /// <summary>
    /// High-precision 288-bit certification for an exact (BigFloat288 + optional ExactRational) block,
    /// used both for raw blocks and for exact reduced subspaces from Tier 3I signed-permutation involutions.
    /// </summary>
    public static HighPrecisionBlockOutcome CertifyExactBlock288(
        BigFloat288[,] kf,
        BigFloat288[,] gf,
        ExactRational[,]? kRat,
        ExactRational[,]? gRat,
        bool inputsBitExact,
        double[,]? uSeed,
        double[,]? vSeed,
        bool strictSym,
        int provenNullity,
        int expShift,
        int precBits,
        DateTime deadlineUtc,
        CancellationToken ct,
        Func<ulong, bool>? checkMemoryBudget = null)
    {
        int n = kf.GetLength(0);
        precBits = Math.Clamp(precBits, 160, 288);

        if (ct.IsCancellationRequested)
            return new(false, "Cancelled", "CancelledBeforeTier3", null, null, null, []);
        if (DateTime.UtcNow > deadlineUtc)
            return new(false, "Timeout", "TimeoutBeforeTier3", null, null, null, []);

        ulong estTier3Bytes = checked(12UL * 48UL * (ulong)n * (ulong)n);
        if (checkMemoryBudget is not null && !checkMemoryBudget(estTier3Bytes))
            return new(false, "MemoryBudgetExceeded", "ManagedMemoryBudgetExceededInTier3", null, null, null, []);

        if (n == 1 && kRat is not null && gRat is not null)
        {
            return Certify1x1Exact(kRat[0, 0], gRat[0, 0], expShift);
        }

        if (n == 2 && kRat is not null && gRat is not null)
        {
            return Certify2x2Exact288(kRat, gRat, strictSym, provenNullity, expShift, precBits);
        }

        if (uSeed is null || vSeed is null)
            return new(false, "UncertifiedSpectrum", "MissingSeedVectorsForTier3", null, null, null, []);

        var uf = Lift(uSeed);
        var vf = Lift(vSeed);
        var isExactNull = new bool[n];
        BigFloat288[,]? vNullBf = null;
        BigFloat288[,]? uNullBio = null;
        BigFloat288[,]? kVNull = null;
        BigFloat288[,]? ktUNull = null;
        double[,]? vNullRefDbl = null;
        double[,]? uNullRefDbl = null;

        // If block has proven nullity and exact rational representation (n <= 32):
        // 1) Construct exact 288-bit orthonormal bases for ker(G) and ker(G^T)
        // 2) Biorthonormalize ONLY within the nullspace: U_null_bio^T * K * V_null == I_m0
        //    (keeps U_null_bio strictly inside ker(G^T) to 288 bits!)
        // 3) Project all finite columns onto the exact K-orthogonal complement:
        //    U_null_bio^T * K * V_fin == 0 and U_fin^T * K * V_null == 0
        //    (completely removes ker(G)/ker(G^T) contamination from weak far finite modes!)
        if (provenNullity > 0 && kRat is not null && gRat is not null && n <= 32)
        {
            var (m0, noChain, vNullEx, uNullEx) = ExactRationalLinearAlgebra.AnalyzeNullspaceAndChainsExact(kRat, gRat, strictSym, ct);
            if (!noChain)
                return new(false, "DefectiveInfiniteChain", "DefectiveInfiniteChainInTier3", null, null, null, []);
            provenNullity = m0;
            if (m0 > 0 && vNullEx is not null && uNullEx is not null)
            {
                vNullBf = OrthonormalizeExactTo288(vNullEx);
                var uNullRaw = strictSym ? vNullBf : OrthonormalizeExactTo288(uNullEx);
                vNullRefDbl = ToDoubleMatrix(vNullBf);
                uNullRefDbl = ToDoubleMatrix(uNullRaw);

                kVNull = MatMulBf(kf, vNullBf, deadlineUtc, ct);
                if (kVNull is null) return AbortOutcome(ct);
                var aNN = MatMulTransABf(uNullRaw, kVNull, deadlineUtc, ct);
                if (aNN is null) return AbortOutcome(ct);

                // Solve aNN * W = uNullRaw^T -> uNullBio = W^T (strictly in span(uNullRaw) == ker(G^T)!)
                var uNullRawT = TransposeBf(uNullRaw);
                var wNull = SolveMatrixBf(aNN, uNullRawT, deadlineUtc, ct);
                if (wNull is null)
                    return new(false, "DefectiveInfiniteChain", "SingularNullspaceKBlockInTier3", null, null, null, []);
                uNullBio = TransposeBf(wNull);

                // Precompute ktUNull = K^T * uNullBio for exact right finite-subspace projection
                var kfT = TransposeBf(kf);
                ktUNull = MatMulBf(kfT, uNullBio, deadlineUtc, ct);
                if (ktUNull is null) return AbortOutcome(ct);

                // Select the m0 columns of vf with smallest ||G * v_j||_2 / ||v_j||_2 as nullspace slots
                var gvInit = MatMulBf(gf, vf, deadlineUtc, ct);
                if (gvInit is null) return AbortOutcome(ct);
                var colRatios = new (int Col, double Mag)[n];
                for (int j = 0; j < n; j++)
                {
                    double gSq = 0.0, vSq = 0.0;
                    for (int i = 0; i < n; i++)
                    {
                        double gi = gvInit[i, j].ToDouble();
                        double vi = vf[i, j].ToDouble();
                        gSq += gi * gi;
                        vSq += vi * vi;
                    }
                    double ratio = vSq > 0.0 ? Math.Sqrt(gSq / vSq) : 0.0;
                    colRatios[j] = (j, ratio);
                }
                Array.Sort(colRatios, (a, b) => a.Mag.CompareTo(b.Mag));

                for (int c = 0; c < m0; c++)
                {
                    int target = colRatios[c].Col;
                    isExactNull[target] = true;
                    for (int i = 0; i < n; i++)
                    {
                        vf[i, target] = vNullBf[i, c];
                        uf[i, target] = uNullBio[i, c];
                    }
                }

                // Strip 100% of ker(G) from V_fin and ker(G^T) from U_fin (2 passes for full 288-bit orthogonality)
                ProjectFiniteOutOfNullspace(vf, uf, isExactNull, vNullBf, uNullBio, kVNull, ktUNull, passes: 2);
                RescaleColumnsPowerOfTwo(vf, skipMask: isExactNull);
                RescaleColumnsPowerOfTwo(uf, skipMask: isExactNull);
            }
        }

        // Initial block-diagonal K-biorthonormalization (never mixes U_fin into U_null!)
        if (!BiorthonormalizeBlockDiagonalInPlace(ref uf, vf, kf, isExactNull, uNullBio, kVNull, deadlineUtc, ct))
        {
            if (provenNullity > 0 && vNullBf is not null && uNullBio is not null && kVNull is not null && ktUNull is not null)
            {
                // Seed finite columns collapsed after nullspace projection: repair finite basis in K-orthogonal complement!
                if (!RepairFiniteBasisInComplement(vf, uf, isExactNull, vNullBf, uNullBio, kVNull, ktUNull, kf, gf, strictSym, deadlineUtc, ct) ||
                    !BiorthonormalizeBlockDiagonalInPlace(ref uf, vf, kf, isExactNull, uNullBio, kVNull, deadlineUtc, ct))
                {
                    return new(false, "UncertifiedSpectrum", "InitialNonInvertibleAInTier3", null, null, null, []);
                }
            }
            else
            {
                return new(false, "UncertifiedSpectrum", "InitialNonInvertibleAInTier3", null, null, null, []);
            }
        }

        var kv = MatMulBf(kf, vf, deadlineUtc, ct);
        if (kv is null) return AbortOutcome(ct);
        var gv = MatMulBf(gf, vf, deadlineUtc, ct);
        if (gv is null) return AbortOutcome(ct);
        var mMat = MatMulTransABf(uf, gv, deadlineUtc, ct);
        if (mMat is null) return AbortOutcome(ct);

        const int maxSweeps = 16;
        for (int iter = 0; iter < maxSweeps; iter++)
        {
            if (ct.IsCancellationRequested)
                return new(false, "Cancelled", "CancelledDuringTier3", null, null, null, []);
            if (DateTime.UtcNow > deadlineUtc)
                return new(false, "Timeout", "TimeoutDuringTier3", null, null, null, []);
            if (checkMemoryBudget is not null && !checkMemoryBudget(0))
                return new(false, "MemoryBudgetExceeded", "ManagedMemoryBudgetExceededDuringTier3", null, null, null, []);

            // Check convergence on current fresh M
            var diagD = new double[n];
            double maxDiagAbs = 0.0;
            for (int i = 0; i < n; i++)
            {
                diagD[i] = isExactNull[i] ? 0.0 : mMat[i, i].ToDouble();
                double ad = Math.Abs(diagD[i]);
                if (ad > maxDiagAbs) maxDiagAbs = ad;
            }

            double maxOffVsDiag = 0.0;
            double maxOffVsGap = 0.0;
            for (int i = 0; i < n; i++)
            {
                if (isExactNull[i]) continue;
                double di = Math.Max(Math.Abs(diagD[i]), 1e-300);
                for (int j = 0; j < n; j++)
                {
                    if (i == j || isExactNull[j]) continue;
                    double mij = Math.Abs(mMat[i, j].ToDouble());
                    double rDiag = mij / di;
                    if (rDiag > maxOffVsDiag) maxOffVsDiag = rDiag;
                    double gap = Math.Abs(BigFloat288.Sub(mMat[j, j], mMat[i, i]).ToDouble());
                    if (gap > 0.0)
                    {
                        double rGap = mij / gap;
                        if (rGap > maxOffVsGap) maxOffVsGap = rGap;
                    }
                    else if (mij > 0.0)
                    {
                        maxOffVsGap = double.PositiveInfinity;
                    }
                }
            }

            if (iter >= 1 && maxOffVsDiag < 1e-62 && maxOffVsGap < 1e-35)
                break;

            // Step 1: Detect clusters via Union-Find (strictly separating exact-null columns)
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { int ra = Find(a), rb = Find(b); if (ra != rb) parent[rb] = ra; }

            int firstNull = -1;
            for (int i = 0; i < n; i++)
            {
                if (isExactNull[i])
                {
                    if (firstNull < 0) firstNull = i;
                    else Union(firstNull, i);
                }
            }

            // Use 288-bit-appropriate tinyFloor (1e-65 instead of fp64 1e-18) so weak finite modes
            // (e.g. mu ~ 1e-21) with well-separated values are cleanly decoupled by Newton-Sylvester!
            double tinyFloor = maxDiagAbs > 0.0 ? maxDiagAbs * 1e-65 : 1e-300;
            for (int i = 0; i < n; i++)
            {
                if (isExactNull[i]) continue;
                for (int j = i + 1; j < n; j++)
                {
                    if (isExactNull[j]) continue;
                    double gap = Math.Abs(BigFloat288.Sub(mMat[i, i], mMat[j, j]).ToDouble());
                    double sc = Math.Max(Math.Max(Math.Abs(diagD[i]), Math.Abs(diagD[j])), tinyFloor);
                    double couple = Math.Abs(mMat[i, j].ToDouble()) + Math.Abs(mMat[j, i].ToDouble());
                    if (gap <= 1e-4 * sc || couple >= 0.05 * gap)
                    {
                        Union(i, j);
                    }
                }
            }

            var clusterMap = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                if (!clusterMap.TryGetValue(r, out var list))
                {
                    list = new List<int>();
                    clusterMap[r] = list;
                }
                list.Add(i);
            }

            // Step 2: Inter-Cluster Block Newton-Sylvester Step (ONLY for i, j in DIFFERENT finite clusters!)
            var sMat = new BigFloat288[n, n];
            bool anySylvester = false;
            for (int i = 0; i < n; i++)
            {
                sMat[i, i] = BigFloat288.One;
                if (isExactNull[i]) continue;
                int ri = Find(i);
                for (int j = 0; j < n; j++)
                {
                    if (i == j || isExactNull[j] || Find(j) == ri) continue;
                    BigFloat288 mij = mMat[i, j];
                    if (mij.IsZero) continue;
                    BigFloat288 denom = BigFloat288.Sub(mMat[j, j], mMat[i, i]);
                    if (denom.IsZero) continue;
                    double mijAbs = Math.Abs(mij.ToDouble());
                    double denAbs = Math.Abs(denom.ToDouble());
                    if (denAbs > 0.0 && mijAbs < 0.45 * denAbs)
                    {
                        sMat[i, j] = BigFloat288.Div(mij, denom);
                        anySylvester = true;
                    }
                }
            }

            if (anySylvester)
            {
                vf = MatMulBf(vf, sMat, deadlineUtc, ct)!;
                if (vf is null) return AbortOutcome(ct);
                if (vNullBf is not null && uNullBio is not null && kVNull is not null && ktUNull is not null)
                    ProjectFiniteOutOfNullspace(vf, null, isExactNull, vNullBf, uNullBio, kVNull, ktUNull, passes: 1);
                RescaleColumnsPowerOfTwo(vf, skipMask: isExactNull);

                // Re-biorthonormalize U (block-diagonally!) and recompute FRESH M BEFORE intra-cluster diagonalization!
                if (!BiorthonormalizeBlockDiagonalInPlace(ref uf, vf, kf, isExactNull, uNullBio, kVNull, deadlineUtc, ct))
                    return new(false, "UncertifiedSpectrum", "SingularABasisAfterSylvester", null, null, null, []);

                kv = MatMulBf(kf, vf, deadlineUtc, ct);
                if (kv is null) return AbortOutcome(ct);
                gv = MatMulBf(gf, vf, deadlineUtc, ct);
                if (gv is null) return AbortOutcome(ct);
                mMat = MatMulTransABf(uf, gv, deadlineUtc, ct);
                if (mMat is null) return AbortOutcome(ct);

                // Refresh diagD from FRESH M
                for (int i = 0; i < n; i++) diagD[i] = isExactNull[i] ? 0.0 : mMat[i, i].ToDouble();
            }

            // Step 3: Intra-Cluster Diagonalization on FRESH M (never mixes with stale S!)
            bool anyClusterRot = false;
            foreach (var members in clusterMap.Values)
            {
                int mc = members.Count;
                if (mc < 2 || isExactNull[members[0]]) continue;

                if (mc == 2)
                {
                    int p = members[0], q = members[1];
                    BigFloat288 mpp = mMat[p, p], mpq = mMat[p, q], mqp = mMat[q, p], mqq = mMat[q, q];
                    BigFloat288 diff = BigFloat288.Sub(mpp, mqq);
                    BigFloat288 disc = BigFloat288.Add(
                        BigFloat288.Mul(diff, diff),
                        BigFloat288.Mul(mpq, mqp).Scale2(2));

                    // Rigorous Schur coupling bound on 2x2 discriminant from FRESH M
                    double offNorm = 0.0;
                    for (int r = 0; r < n; r++)
                    {
                        if (r == p || r == q) continue;
                        double dPr = Math.Abs(diagD[p] - diagD[r]);
                        if (dPr <= 0.0) { offNorm = double.PositiveInfinity; break; }
                        double c1 = (Math.Abs(mMat[p, r].ToDouble()) + Math.Abs(mMat[q, r].ToDouble()))
                                  * (Math.Abs(mMat[r, p].ToDouble()) + Math.Abs(mMat[r, q].ToDouble())) / dPr;
                        offNorm += c1;
                    }
                    double blockScale = Math.Max(Math.Abs(diagD[p]), 1e-300);
                    double discErr = 8.0 * blockScale * offNorm + 16.0 * offNorm * offNorm;
                    double discVal = disc.ToDouble();

                    if (disc.Sign < 0 && Math.Abs(discVal) > 4.0 * discErr && iter >= 1)
                    {
                        return new(false, "ComplexSpectrum",
                            $"ProvenNegative2x2DiscriminantInTier3(disc={discVal:E3},err={discErr:E3})",
                            null, null, null, []);
                    }

                    if (disc.Sign > 0)
                    {
                        BigFloat288 sd = BigFloat288.Sqrt(disc);
                        BigFloat288 tr = BigFloat288.Add(mpp, mqq);
                        BigFloat288 lam1, lam2;
                        if (tr.Sign >= 0)
                            lam1 = BigFloat288.Add(tr, sd).Scale2(-1);
                        else
                            lam1 = BigFloat288.Sub(tr, sd).Scale2(-1);
                        BigFloat288 det2 = BigFloat288.Sub(BigFloat288.Mul(mpp, mqq), BigFloat288.Mul(mpq, mqp));
                        lam2 = (!lam1.IsZero && !det2.IsZero)
                            ? BigFloat288.Div(det2, lam1)
                            : BigFloat288.Sub(tr, lam1);

                        (BigFloat288 r11, BigFloat288 r21) = EigVec2x2(mpp, mpq, mqp, mqq, lam1);
                        (BigFloat288 r12, BigFloat288 r22) = EigVec2x2(mpp, mpq, mqp, mqq, lam2);
                        BigFloat288 detR = BigFloat288.Sub(BigFloat288.Mul(r11, r22), BigFloat288.Mul(r12, r21));
                        if (!detR.IsZero)
                        {
                            BigFloat288 invDetR = BigFloat288.Div(BigFloat288.One, detR);
                            BigFloat288 inv11 = BigFloat288.Mul(r22, invDetR);
                            BigFloat288 inv12 = BigFloat288.Mul(r12.Negate(), invDetR);
                            BigFloat288 inv21 = BigFloat288.Mul(r21.Negate(), invDetR);
                            BigFloat288 inv22 = BigFloat288.Mul(r11, invDetR);
                            for (int i = 0; i < n; i++)
                            {
                                BigFloat288 vp = vf[i, p], vq = vf[i, q];
                                vf[i, p] = BigFloat288.Add(BigFloat288.Mul(vp, r11), BigFloat288.Mul(vq, r21));
                                vf[i, q] = BigFloat288.Add(BigFloat288.Mul(vp, r12), BigFloat288.Mul(vq, r22));
                                BigFloat288 up = uf[i, p], uq = uf[i, q];
                                uf[i, p] = BigFloat288.Add(BigFloat288.Mul(up, inv11), BigFloat288.Mul(uq, inv12));
                                uf[i, q] = BigFloat288.Add(BigFloat288.Mul(up, inv21), BigFloat288.Mul(uq, inv22));
                            }
                            anyClusterRot = true;
                        }
                    }
                }
                else if (mc <= 24)
                {
                    if (strictSym)
                    {
                        // Exact symmetric generalized subproblem on cluster C:
                        // K_sub = V_C^T (K V_C) > 0, G_sub = V_C^T (G V_C) -> Cholesky K_sub = L L^T
                        // -> Cyclic Jacobi on L^-1 G_sub L^-T -> V_C <- V_C * L^-T * Q, U_C <- V_C!
                        var kSub = new BigFloat288[mc, mc];
                        var gSub = new BigFloat288[mc, mc];
                        for (int a = 0; a < mc; a++)
                        {
                            int ca = members[a];
                            for (int b = a; b < mc; b++)
                            {
                                int cb = members[b];
                                BigFloat288 sk = BigFloat288.Zero, sg = BigFloat288.Zero;
                                for (int i = 0; i < n; i++)
                                {
                                    BigFloat288 via = vf[i, ca];
                                    if (via.IsZero) continue;
                                    sk = BigFloat288.Add(sk, BigFloat288.Mul(via, kv[i, cb]));
                                    sg = BigFloat288.Add(sg, BigFloat288.Mul(via, gv[i, cb]));
                                }
                                kSub[a, b] = sk; kSub[b, a] = sk;
                                gSub[a, b] = sg; gSub[b, a] = sg;
                            }
                        }

                        if (TryCholeskyLower288(kSub, out BigFloat288[,] lSub))
                        {
                            // Invert lower triangular L -> L^-1
                            var lInv = InvertLowerTriangular288(lSub);
                            // Form C_sym = L^-1 * G_sub * (L^-1)^T
                            var tmpG = MatMulBf(lInv, gSub, deadlineUtc, ct);
                            if (tmpG is null) return AbortOutcome(ct);
                            var cSym = new BigFloat288[mc, mc];
                            for (int a = 0; a < mc; a++)
                            {
                                for (int b = a; b < mc; b++)
                                {
                                    BigFloat288 s = BigFloat288.Zero;
                                    for (int k = 0; k < mc; k++)
                                        s = BigFloat288.Add(s, BigFloat288.Mul(tmpG[a, k], lInv[b, k]));
                                    cSym[a, b] = s; cSym[b, a] = s;
                                }
                            }
                            BigFloat288[,] qSub = CyclicJacobiSym288(cSym);
                            // T = (L^-1)^T * Q
                            var tMat = MatMulTransABf(lInv, qSub, deadlineUtc, ct);
                            if (tMat is null) return AbortOutcome(ct);

                            var vTmp = new BigFloat288[mc];
                            for (int i = 0; i < n; i++)
                            {
                                for (int b = 0; b < mc; b++)
                                {
                                    BigFloat288 sv = BigFloat288.Zero;
                                    for (int a = 0; a < mc; a++)
                                    {
                                        BigFloat288 tab = tMat[a, b];
                                        if (!tab.IsZero) sv = BigFloat288.Add(sv, BigFloat288.Mul(vf[i, members[a]], tab));
                                    }
                                    vTmp[b] = sv;
                                }
                                for (int b = 0; b < mc; b++)
                                {
                                    vf[i, members[b]] = vTmp[b];
                                    uf[i, members[b]] = vTmp[b];
                                }
                            }
                            anyClusterRot = true;
                        }
                    }
                    else
                    {
                        // Non-strictSym cluster (3..24): balance U/V column norms by exact power of 2 first
                        // so M_sub = U_C^T G V_C is nearly symmetric before Jacobi!
                        for (int a = 0; a < mc; a++)
                        {
                            int col = members[a];
                            double maxU = 0.0, maxV = 0.0;
                            for (int i = 0; i < n; i++)
                            {
                                double au = Math.Abs(uf[i, col].ToDouble());
                                double av = Math.Abs(vf[i, col].ToDouble());
                                if (au > maxU) maxU = au;
                                if (av > maxV) maxV = av;
                            }
                            if (maxU > 0.0 && maxV > 0.0)
                            {
                                int sh = (Math.ILogB(maxV) - Math.ILogB(maxU)) / 2;
                                if (sh != 0)
                                {
                                    for (int i = 0; i < n; i++)
                                    {
                                        uf[i, col] = uf[i, col].Scale2(sh);
                                        vf[i, col] = vf[i, col].Scale2(-sh);
                                    }
                                }
                            }
                        }
                        var mSym = new BigFloat288[mc, mc];
                        for (int a = 0; a < mc; a++)
                        {
                            mSym[a, a] = mMat[members[a], members[a]];
                            for (int b = a + 1; b < mc; b++)
                            {
                                BigFloat288 avg = BigFloat288.Add(mMat[members[a], members[b]], mMat[members[b], members[a]]).Scale2(-1);
                                mSym[a, b] = avg;
                                mSym[b, a] = avg;
                            }
                        }
                        BigFloat288[,] qSub = CyclicJacobiSym288(mSym);
                        var vTmp = new BigFloat288[mc];
                        var uTmp = new BigFloat288[mc];
                        for (int i = 0; i < n; i++)
                        {
                            for (int b = 0; b < mc; b++)
                            {
                                BigFloat288 sv = BigFloat288.Zero, su = BigFloat288.Zero;
                                for (int a = 0; a < mc; a++)
                                {
                                    BigFloat288 qab = qSub[a, b];
                                    if (qab.IsZero) continue;
                                    sv = BigFloat288.Add(sv, BigFloat288.Mul(vf[i, members[a]], qab));
                                    su = BigFloat288.Add(su, BigFloat288.Mul(uf[i, members[a]], qab));
                                }
                                vTmp[b] = sv;
                                uTmp[b] = su;
                            }
                            for (int b = 0; b < mc; b++)
                            {
                                vf[i, members[b]] = vTmp[b];
                                uf[i, members[b]] = uTmp[b];
                            }
                        }
                        anyClusterRot = true;
                    }
                }
            }

            if (anyClusterRot)
            {
                if (vNullBf is not null && uNullBio is not null && kVNull is not null && ktUNull is not null)
                    ProjectFiniteOutOfNullspace(vf, uf, isExactNull, vNullBf, uNullBio, kVNull, ktUNull, passes: 1);
                RescaleColumnsPowerOfTwo(vf, skipMask: isExactNull);
                // Re-biorthonormalize U (block-diagonally!) and recompute FRESH M after intra-cluster rotations
                if (!BiorthonormalizeBlockDiagonalInPlace(ref uf, vf, kf, isExactNull, uNullBio, kVNull, deadlineUtc, ct))
                    return new(false, "UncertifiedSpectrum", "SingularABasisAfterClusterRot", null, null, null, []);
                kv = MatMulBf(kf, vf, deadlineUtc, ct);
                if (kv is null) return AbortOutcome(ct);
                gv = MatMulBf(gf, vf, deadlineUtc, ct);
                if (gv is null) return AbortOutcome(ct);
                mMat = MatMulTransABf(uf, gv, deadlineUtc, ct);
                if (mMat is null) return AbortOutcome(ct);
            }
            else if (!anySylvester)
            {
                break;
            }
        }

        // Balance finite (u_j, v_j) column norms by exact power of 2 so ||u_j|| ~ ||v_j|| (preserves U^T K V and U^T G V!)
        for (int j = 0; j < n; j++)
        {
            if (isExactNull[j]) continue;
            double maxU = 0.0, maxV = 0.0;
            for (int i = 0; i < n; i++)
            {
                double au = Math.Abs(uf[i, j].ToDouble());
                double av = Math.Abs(vf[i, j].ToDouble());
                if (au > maxU) maxU = au;
                if (av > maxV) maxV = av;
            }
            if (maxU > 0.0 && maxV > 0.0 && double.IsFinite(maxU) && double.IsFinite(maxV))
            {
                int sh = (Math.ILogB(maxV) - Math.ILogB(maxU)) / 2;
                if (sh != 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        uf[i, j] = uf[i, j].Scale2(sh);
                        vf[i, j] = vf[i, j].Scale2(-sh);
                    }
                }
            }
        }

        if (vNullBf is not null && uNullBio is not null && kVNull is not null && ktUNull is not null)
            ProjectFiniteOutOfNullspace(vf, uf, isExactNull, vNullBf, uNullBio, kVNull, ktUNull, passes: 2);

        // Final exact block-diagonal K-biorthonormalization so U^T K V == I to full 288 bits without contaminating U_null!
        if (!BiorthonormalizeBlockDiagonalInPlace(ref uf, vf, kf, isExactNull, uNullBio, kVNull, deadlineUtc, ct))
            return new(false, "UncertifiedSpectrum", "FinalNonInvertibleAInTier3", null, null, null, []);

        kv = MatMulBf(kf, vf, deadlineUtc, ct);
        if (kv is null) return AbortOutcome(ct);
        gv = MatMulBf(gf, vf, deadlineUtc, ct);
        if (gv is null) return AbortOutcome(ct);
        var aMatFinal = MatMulTransABf(uf, kv, deadlineUtc, ct);
        var bMat = MatMulTransABf(uf, gv, deadlineUtc, ct);
        if (aMatFinal is null || bMat is null) return AbortOutcome(ct);

        return CertifyGershgorinFrom288(
            aMatFinal, bMat, uf, vf, kf, gf, inputsBitExact, strictSym, provenNullity, expShift, precBits,
            vNullRefDbl, uNullRefDbl);
    }

    private static HighPrecisionBlockOutcome Certify1x1Exact(ExactRational k00, ExactRational g00, int expShift)
    {
        if (k00.IsZero)
            return new(false, "NonPositiveK", "Singular1x1K", null, null, null, []);
        var one = new double[,] { { 1.0 } };
        if (g00.IsZero)
        {
            var cInf = new DenseVerificationMath.CertifiedComponentInternal(
                -1, 1, "inf", 0.0, 0.0, new ExactInterval(ExactRational.Zero, ExactRational.Zero),
                double.PositiveInfinity, 0.0, BlockCols: [0]);
            return new(true, "Certified", "Exact1x1Zero", [double.PositiveInfinity], one, one, [cInf]);
        }
        ExactRational muQ = g00 / k00;
        ExactRational lamQ = (k00 / g00).ScaleByPowerOfTwo(expShift);
        ExactInterval lamIv = ExactInterval.FromPoint(lamQ);
        string kind = lamIv.ClassifyAgainstFloor();
        if (kind is "zero_straddle" or "floor_straddle")
            return new(false, "UncertifiedSpectrum", "Unsafe1x1Root", null, null, null, []);
        double lamD = lamQ.ToDoubleNearest();
        if (!double.IsFinite(lamD) || lamD == 0.0)
            return new(false, "UncertifiedSpectrum", "Overflow1x1Root", null, null, null, []);
        var comp = new DenseVerificationMath.CertifiedComponentInternal(
            -1, 1, kind, muQ.ToDoubleDown(), muQ.ToDoubleUp(), lamIv, lamD, 0.0, BlockCols: [0]);
        return new(true, "Certified", "Exact1x1Rational", [lamD], one, one, [comp]);
    }

    private static HighPrecisionBlockOutcome Certify2x2Exact288(
        ExactRational[,] kRat, ExactRational[,] gRat, bool strictSym, int provenNullity, int expShift, int precBits)
    {
        ExactRational rk00 = kRat[0, 0], rk01 = kRat[0, 1], rk10 = kRat[1, 0], rk11 = kRat[1, 1];
        ExactRational rg00 = gRat[0, 0], rg01 = gRat[0, 1], rg10 = gRat[1, 0], rg11 = gRat[1, 1];
        ExactRational rDetK = rk00 * rk11 - rk01 * rk10;
        if (rDetK.IsZero)
            return new(false, "NonPositiveK", "Singular2x2K", null, null, null, []);

        ExactRational rm00 = (rk11 * rg00 - rk01 * rg10) / rDetK;
        ExactRational rm01 = (rk11 * rg01 - rk01 * rg11) / rDetK;
        ExactRational rm10 = (rk00 * rg10 - rk10 * rg00) / rDetK;
        ExactRational rm11 = (rk00 * rg11 - rk10 * rg01) / rDetK;

        ExactRational rTr = rm00 + rm11;
        ExactRational rDetM = rm00 * rm11 - rm01 * rm10;
        ExactRational rDisc = rTr * rTr - ExactRational.FromInt64(4) * rDetM;

        if (rDisc.Sign < 0)
            return new(false, "ComplexSpectrum", "ExactRationalNegativeDiscriminant2x2", null, null, null, []);

        // Handle exact double root (rDisc == 0)
        if (rDisc.IsZero)
        {
            if (!strictSym && (!rm01.IsZero || !rm10.IsZero || rm00 != rm11))
                return new(false, "UncertifiedSpectrum", "DefectiveDoubleRoot2x2", null, null, null, []);
            ExactRational muExact = rTr.ScaleByPowerOfTwo(-1);
            var eye = new double[,] { { 1, 0 }, { 0, 1 } };
            if (muExact.IsZero)
            {
                var c = new DenseVerificationMath.CertifiedComponentInternal(
                    -1, 2, "inf", 0, 0, new ExactInterval(ExactRational.Zero, ExactRational.Zero),
                    double.PositiveInfinity, 0, BlockCols: [0, 1]);
                return new(true, "Certified", "Exact2x2DoubleZero", [double.PositiveInfinity, double.PositiveInfinity], eye, eye, [c]);
            }
            ExactRational lamExact = muExact.Reciprocal().ScaleByPowerOfTwo(expShift);
            ExactInterval lamIv = ExactInterval.FromPoint(lamExact);
            string kind = lamIv.ClassifyAgainstFloor();
            double lamD = lamExact.ToDoubleNearest();
            var comp = new DenseVerificationMath.CertifiedComponentInternal(
                -1, 2, kind, muExact.ToDoubleDown(), muExact.ToDoubleUp(), lamIv, lamD, 0.0, BlockCols: [0, 1]);
            return new(true, "Certified", "Exact2x2DoubleRoot", [lamD, lamD], eye, eye, [comp]);
        }

        // Exact rational square root check: yields ZERO-WIDTH ExactIntervals for all coupled 2x2 rational roots!
        if (ExactRational.TryExactSqrt(rDisc, out ExactRational rSqrt))
        {
            ExactRational[] exactMus = [(rTr + rSqrt).ScaleByPowerOfTwo(-1), (rTr - rSqrt).ScaleByPowerOfTwo(-1)];
            var lams = new double[2];
            var vOut = new double[2, 2];
            var uOut = new double[2, 2];
            var comps = new List<DenseVerificationMath.CertifiedComponentInternal>(2);

            for (int idx = 0; idx < 2; idx++)
            {
                ExactRational muQ = exactMus[idx];
                // Right eigenvector of G - mu*K: (g00 - mu*k00) v0 + (g01 - mu*k01) v1 = 0
                (double vr0, double vr1) = ExactNullVec2x2(
                    rg00 - muQ * rk00, rg01 - muQ * rk01,
                    rg10 - muQ * rk10, rg11 - muQ * rk11);
                (double vl0, double vl1) = strictSym
                    ? (vr0, vr1)
                    : ExactNullVec2x2(
                        rg00 - muQ * rk00, rg10 - muQ * rk10,
                        rg01 - muQ * rk01, rg11 - muQ * rk11);
                vOut[0, idx] = vr0; vOut[1, idx] = vr1;
                uOut[0, idx] = vl0; uOut[1, idx] = vl1;

                if (muQ.IsZero)
                {
                    lams[idx] = double.PositiveInfinity;
                    comps.Add(new(-1, 1, "inf", 0.0, 0.0,
                        new ExactInterval(ExactRational.Zero, ExactRational.Zero),
                        double.PositiveInfinity, 0.0, BlockCols: [idx]));
                }
                else
                {
                    ExactRational lamQ = muQ.Reciprocal().ScaleByPowerOfTwo(expShift);
                    ExactInterval lamIv = ExactInterval.FromPoint(lamQ);
                    string kind = lamIv.ClassifyAgainstFloor();
                    double lamD = lamQ.ToDoubleNearest();
                    if (!double.IsFinite(lamD) || lamD == 0.0)
                        return new(false, "UncertifiedSpectrum", "Overflow2x2ExactRoot", null, null, null, []);
                    lams[idx] = lamD;
                    comps.Add(new(-1, 1, kind, muQ.ToDoubleDown(), muQ.ToDoubleUp(), lamIv, lamD, 0.0, BlockCols: [idx]));
                }
            }
            return new(true, "Certified", "Exact2x2RationalRoots", lams, uOut, vOut, comps);
        }

        // Distinct irrational real roots: solve in BigFloat288 + rigorous 288-bit Gershgorin!
        bool allExact = true;
        var kf = new BigFloat288[2, 2];
        var gf = new BigFloat288[2, 2];
        for (int i = 0; i < 2; i++)
            for (int j = 0; j < 2; j++)
            {
                kf[i, j] = BigFloat288.FromExactRational(kRat[i, j], out bool ek);
                gf[i, j] = BigFloat288.FromExactRational(gRat[i, j], out bool eg);
                if (!ek || !eg) allExact = false;
            }

        BigFloat288 m00 = BigFloat288.FromExactRational(rm00);
        BigFloat288 m01 = BigFloat288.FromExactRational(rm01);
        BigFloat288 m10 = BigFloat288.FromExactRational(rm10);
        BigFloat288 m11 = BigFloat288.FromExactRational(rm11);
        BigFloat288 tr = BigFloat288.FromExactRational(rTr);
        BigFloat288 sd = BigFloat288.Sqrt(BigFloat288.FromExactRational(rDisc));
        BigFloat288 mu1 = tr.Sign >= 0 ? BigFloat288.Add(tr, sd).Scale2(-1) : BigFloat288.Sub(tr, sd).Scale2(-1);
        BigFloat288 detM = BigFloat288.FromExactRational(rDetM);
        BigFloat288 mu2 = (!mu1.IsZero && !detM.IsZero) ? BigFloat288.Div(detM, mu1) : BigFloat288.Sub(tr, mu1);

        (BigFloat288 v11, BigFloat288 v21) = EigVec2x2(m00, m01, m10, m11, mu1);
        (BigFloat288 v12, BigFloat288 v22) = EigVec2x2(m00, m01, m10, m11, mu2);
        var vf = new BigFloat288[,] { { v11, v12 }, { v21, v22 } };
        var kv = MatMulBf(kf, vf, DateTime.MaxValue, CancellationToken.None)!;
        BigFloat288 detKv = BigFloat288.Sub(BigFloat288.Mul(kv[0, 0], kv[1, 1]), BigFloat288.Mul(kv[0, 1], kv[1, 0]));
        if (detKv.IsZero)
            return new(false, "UncertifiedSpectrum", "Degenerate2x2Eigenvectors", null, null, null, []);
        BigFloat288 invDetKv = BigFloat288.Div(BigFloat288.One, detKv);
        // U = ((K V)^-1)^T so U^T K V == I
        var uf = new BigFloat288[,]
        {
            { BigFloat288.Mul(kv[1, 1], invDetKv), BigFloat288.Mul(kv[1, 0].Negate(), invDetKv) },
            { BigFloat288.Mul(kv[0, 1].Negate(), invDetKv), BigFloat288.Mul(kv[0, 0], invDetKv) }
        };
        var aMat = MatMulTransABf(uf, kv, DateTime.MaxValue, CancellationToken.None)!;
        var gv = MatMulBf(gf, vf, DateTime.MaxValue, CancellationToken.None)!;
        var bMat = MatMulTransABf(uf, gv, DateTime.MaxValue, CancellationToken.None)!;
        return CertifyGershgorinFrom288(aMat, bMat, uf, vf, kf, gf, allExact, strictSym, provenNullity, expShift, precBits);
    }

    private static (double V0, double V1) ExactNullVec2x2(ExactRational a, ExactRational b, ExactRational c, ExactRational d)
    {
        ExactRational n1 = a.Abs() + b.Abs();
        ExactRational n2 = c.Abs() + d.Abs();
        ExactRational v0, v1;
        if (n1 >= n2)
        {
            if (n1.IsZero) return (1.0, 0.0);
            v0 = -b; v1 = a;
        }
        else
        {
            v0 = -d; v1 = c;
        }
        double d0 = v0.ToDoubleNearest();
        double d1 = v1.ToDoubleNearest();
        double norm = Math.Sqrt(d0 * d0 + d1 * d1);
        if (norm <= 0.0 || !double.IsFinite(norm))
        {
            // Rescale in ExactRational before double conversion
            ExactRational scale = v0.Abs() >= v1.Abs() ? v0.Abs() : v1.Abs();
            d0 = (v0 / scale).ToDoubleNearest();
            d1 = (v1 / scale).ToDoubleNearest();
            norm = Math.Sqrt(d0 * d0 + d1 * d1);
        }
        return norm > 0.0 ? (d0 / norm, d1 / norm) : (1.0, 0.0);
    }

    private static (BigFloat288 V1, BigFloat288 V2) EigVec2x2(
        BigFloat288 m00, BigFloat288 m01, BigFloat288 m10, BigFloat288 m11, BigFloat288 lam)
    {
        BigFloat288 a = BigFloat288.Sub(m00, lam);
        BigFloat288 b = m01;
        BigFloat288 c = m10;
        BigFloat288 d = BigFloat288.Sub(m11, lam);

        BigFloat288 n1 = BigFloat288.Add(a.Abs(), b.Abs());
        BigFloat288 n2 = BigFloat288.Add(c.Abs(), d.Abs());
        BigFloat288 v1, v2;
        if (n1.CompareTo(n2) >= 0)
        {
            if (n1.IsZero) return (BigFloat288.One, BigFloat288.Zero);
            v1 = b.Negate();
            v2 = a;
        }
        else
        {
            v1 = d.Negate();
            v2 = c;
        }
        BigFloat288 norm = BigFloat288.Sqrt(BigFloat288.Add(BigFloat288.Mul(v1, v1), BigFloat288.Mul(v2, v2)));
        if (norm.IsZero) return (BigFloat288.One, BigFloat288.Zero);
        BigFloat288 invN = BigFloat288.Div(BigFloat288.One, norm);
        return (BigFloat288.Mul(v1, invN), BigFloat288.Mul(v2, invN));
    }

    private static bool TryCholeskyLower288(BigFloat288[,] a, out BigFloat288[,] l)
    {
        int n = a.GetLength(0);
        l = new BigFloat288[n, n];
        for (int j = 0; j < n; j++)
        {
            BigFloat288 sum = a[j, j];
            for (int k = 0; k < j; k++)
                sum = BigFloat288.Sub(sum, BigFloat288.Mul(l[j, k], l[j, k]));
            if (sum.Sign <= 0) return false;
            BigFloat288 diag = BigFloat288.Sqrt(sum);
            l[j, j] = diag;
            BigFloat288 invD = BigFloat288.Div(BigFloat288.One, diag);
            for (int i = j + 1; i < n; i++)
            {
                BigFloat288 s = a[i, j];
                for (int k = 0; k < j; k++)
                    s = BigFloat288.Sub(s, BigFloat288.Mul(l[i, k], l[j, k]));
                l[i, j] = BigFloat288.Mul(s, invD);
            }
        }
        return true;
    }

    private static BigFloat288[,] InvertLowerTriangular288(BigFloat288[,] l)
    {
        int n = l.GetLength(0);
        var inv = new BigFloat288[n, n];
        for (int j = 0; j < n; j++)
        {
            inv[j, j] = BigFloat288.Div(BigFloat288.One, l[j, j]);
            for (int i = j + 1; i < n; i++)
            {
                BigFloat288 s = BigFloat288.Zero;
                for (int k = j; k < i; k++)
                    if (!l[i, k].IsZero && !inv[k, j].IsZero)
                        s = BigFloat288.Add(s, BigFloat288.Mul(l[i, k], inv[k, j]));
                inv[i, j] = BigFloat288.Div(s.Negate(), l[i, i]);
            }
        }
        return inv;
    }

    /// <summary>
    /// 288-bit Cyclic Jacobi eigensolver for small symmetric clusters (m &lt;= 24).
    /// Returns orthogonal Q (Q^T Q = I to 288 bits) that diagonalizes aSym.
    /// </summary>
    private static BigFloat288[,] CyclicJacobiSym288(BigFloat288[,] aIn)
    {
        int m = aIn.GetLength(0);
        var a = (BigFloat288[,])aIn.Clone();
        var q = new BigFloat288[m, m];
        for (int i = 0; i < m; i++) q[i, i] = BigFloat288.One;

        for (int sweep = 0; sweep < 18; sweep++)
        {
            bool converged = true;
            for (int p = 0; p < m - 1; p++)
            {
                for (int r = p + 1; r < m; r++)
                {
                    BigFloat288 apr = a[p, r];
                    if (apr.IsZero) continue;

                    BigFloat288 app = a[p, p];
                    BigFloat288 arr = a[r, r];
                    double scale = Math.Max(Math.Max(Math.Abs(app.ToDouble()), Math.Abs(arr.ToDouble())), 1e-300);
                    if (Math.Abs(apr.ToDouble()) <= scale * Math.ScaleB(1.0, -270))
                        continue;

                    converged = false;
                    // tau = (arr - app) / (2 * apr)
                    BigFloat288 tau = BigFloat288.Div(BigFloat288.Sub(arr, app), apr.Scale2(1));
                    BigFloat288 absTau = tau.Abs();
                    BigFloat288 root = BigFloat288.Sqrt(BigFloat288.Add(BigFloat288.One, BigFloat288.Mul(tau, tau)));
                    BigFloat288 denom = BigFloat288.Add(absTau, root);
                    BigFloat288 t = BigFloat288.Div(BigFloat288.One, denom);
                    if (tau.Sign < 0) t = t.Negate();

                    BigFloat288 c = BigFloat288.Div(BigFloat288.One, BigFloat288.Sqrt(BigFloat288.Add(BigFloat288.One, BigFloat288.Mul(t, t))));
                    BigFloat288 s = BigFloat288.Mul(t, c);

                    // Update A <- G^T A G
                    BigFloat288 tApr = BigFloat288.Mul(t, apr);
                    a[p, p] = BigFloat288.Sub(app, tApr);
                    a[r, r] = BigFloat288.Add(arr, tApr);
                    a[p, r] = BigFloat288.Zero;
                    a[r, p] = BigFloat288.Zero;

                    for (int k = 0; k < m; k++)
                    {
                        if (k == p || k == r) continue;
                        BigFloat288 akp = a[k, p], akr = a[k, r];
                        BigFloat288 nkp = BigFloat288.Sub(BigFloat288.Mul(c, akp), BigFloat288.Mul(s, akr));
                        BigFloat288 nkr = BigFloat288.Add(BigFloat288.Mul(s, akp), BigFloat288.Mul(c, akr));
                        a[k, p] = nkp; a[p, k] = nkp;
                        a[k, r] = nkr; a[r, k] = nkr;
                    }

                    // Accumulate Q <- Q * G
                    for (int k = 0; k < m; k++)
                    {
                        BigFloat288 qkp = q[k, p], qkr = q[k, r];
                        q[k, p] = BigFloat288.Sub(BigFloat288.Mul(c, qkp), BigFloat288.Mul(s, qkr));
                        q[k, r] = BigFloat288.Add(BigFloat288.Mul(s, qkp), BigFloat288.Mul(c, qkr));
                    }
                }
            }
            if (converged) break;
        }
        return q;
    }

    private static HighPrecisionBlockOutcome CertifyGershgorinFrom288(
        BigFloat288[,] aMat,
        BigFloat288[,] bMat,
        BigFloat288[,] uf,
        BigFloat288[,] vf,
        BigFloat288[,] kf,
        BigFloat288[,] gf,
        bool inputsBitExact,
        bool strictSym,
        int provenNullity,
        int expShift,
        int precBits,
        double[,]? vNullRefDbl = null,
        double[,]? uNullRefDbl = null)
    {
        int n = aMat.GetLength(0);
        // Rigorous roundoff factor for precBits (<=288) triple product + optional rational->288 conversion error:
        double uGuard = Math.ScaleB(32.0 * n * n, -(precBits - 8));
        if (!inputsBitExact)
            uGuard += Math.ScaleB(8.0 * n, -(precBits - 4));
        double fp64Pad = 1.0 + 32.0 * n * DenseVerificationMath.UnitRoundoff;

        var uAbs = AbsToDouble(uf);
        var vAbs = AbsToDouble(vf);
        var kAbs = AbsToDouble(kf);
        var gAbs = AbsToDouble(gf);
        double[,] pK = DenseVerificationMath.MatMul(DenseVerificationMath.Transpose(uAbs), DenseVerificationMath.MatMul(kAbs, vAbs));
        double[,] pG = DenseVerificationMath.MatMul(DenseVerificationMath.Transpose(uAbs), DenseVerificationMath.MatMul(gAbs, vAbs));

        double thetaASq = 0.0;
        var rowNormA = new double[n];
        for (int i = 0; i < n; i++)
        {
            double rSq = 0.0;
            for (int j = 0; j < n; j++)
            {
                BigFloat288 diff = i == j ? BigFloat288.Sub(aMat[i, j], BigFloat288.One) : aMat[i, j];
                double d = diff.MagnitudeUpperDouble() + uGuard * fp64Pad * pK[i, j];
                if (!double.IsFinite(d))
                    return new(false, "UncertifiedSpectrum", "NonFiniteTier3ABound", null, null, null, []);
                thetaASq += d * d;
                rSq += d * d;
            }
            rowNormA[i] = Math.Sqrt(rSq) * fp64Pad;
        }
        double thetaA = Math.Sqrt(thetaASq) * fp64Pad;
        if (!(thetaA < 0.25))
            return new(false, "UncertifiedSpectrum", $"Tier3ThetaATooLarge({thetaA:E2})", null, null, null, []);

        var bColNorm = new double[n];
        for (int j = 0; j < n; j++)
        {
            double s = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ub = bMat[i, j].MagnitudeUpperDouble() + uGuard * fp64Pad * pG[i, j];
                s += ub * ub;
            }
            bColNorm[j] = Math.Sqrt(s) * fp64Pad;
        }

        var diagBf = new BigFloat288[n];
        for (int i = 0; i < n; i++) diagBf[i] = bMat[i, i];

        var offBounds = new double[n, n];
        var diagErr = new double[n];
        for (int i = 0; i < n; i++)
        {
            double rFactor = rowNormA[i] / (1.0 - thetaA);
            for (int j = 0; j < n; j++)
            {
                double eM = (uGuard * fp64Pad * pG[i, j] + rFactor * bColNorm[j]) * (1.0 + 16.0 * DenseVerificationMath.UnitRoundoff);
                if (i == j) diagErr[i] = eM;
                else offBounds[i, j] = (bMat[i, j].MagnitudeUpperDouble() + eM) * (1.0 + 4.0 * DenseVerificationMath.UnitRoundoff);
            }
        }

        string[] modeNames = ["ScaledRow", "ScaledCol", "Row", "Col"];
        for (int modeIdx = 0; modeIdx < 4; modeIdx++)
        {
            bool scaled = modeIdx < 2;
            bool byCol = (modeIdx == 1 || modeIdx == 3);
            double maxMag = 0.0;
            for (int i = 0; i < n; i++)
            {
                double m = Math.Abs(diagBf[i].ToDouble());
                if (m > maxMag) maxMag = m;
            }
            double scaleFloor = Math.Max(maxMag * 1e-40, 1e-300);
            var dSc = new double[n];
            for (int i = 0; i < n; i++)
            {
                double mag = Math.Abs(diagBf[i].ToDouble());
                dSc[i] = scaled ? Math.Max(mag, scaleFloor) : 1.0;
            }

            var exactMuIvs = new (ExactInterval MuIv, int Idx)[n];
            bool okRad = true;
            for (int i = 0; i < n; i++)
            {
                double rad = diagErr[i];
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    double off = byCol ? offBounds[j, i] : offBounds[i, j];
                    rad += off * (dSc[i] / dSc[j]);
                }
                rad = rad * (1.0 + 16.0 * n * DenseVerificationMath.UnitRoundoff) + (4.0 * n + 4.0) * DenseVerificationMath.EtaSubnormal;
                if (!double.IsFinite(rad)) { okRad = false; break; }
                ExactRational center = diagBf[i].ToExactRational();
                ExactRational rRat = ExactRational.FromDoubleExact(Math.BitIncrement(rad));
                exactMuIvs[i] = (new ExactInterval(center - rRat, center + rRat), i);
            }
            if (!okRad) continue;

            Array.Sort(exactMuIvs, (x, y) =>
            {
                int c1 = x.MuIv.Lo.CompareTo(y.MuIv.Lo);
                if (c1 != 0) return c1;
                int c2 = x.MuIv.Hi.CompareTo(y.MuIv.Hi);
                return c2 != 0 ? c2 : x.Idx.CompareTo(y.Idx);
            });

            var merged = new List<(ExactInterval MuIv, List<int> Members)>();
            int idx = 0;
            while (idx < n)
            {
                ExactInterval cIv = exactMuIvs[idx].MuIv;
                var mem = new List<int> { exactMuIvs[idx].Idx };
                int k = idx + 1;
                while (k < n && exactMuIvs[k].MuIv.Lo <= cIv.Hi)
                {
                    cIv = cIv.Union(exactMuIvs[k].MuIv);
                    mem.Add(exactMuIvs[k].Idx);
                    k++;
                }
                mem.Sort();
                merged.Add((cIv, mem));
                idx = k;
            }

            var comps = new List<DenseVerificationMath.CertifiedComponentInternal>();
            var lambdas = new double[n];
            bool modeOk = true;
            int zeroCount = 0;

            foreach (var (muIv, mem) in merged)
            {
                if (muIv.ContainsZero)
                {
                    zeroCount += mem.Count;
                    if (provenNullity == 0 || mem.Count != provenNullity)
                    {
                        modeOk = false;
                        break;
                    }
                    foreach (int mIdx in mem) lambdas[mIdx] = double.PositiveInfinity;
                    comps.Add(new(-1, mem.Count, "inf", 0.0, 0.0,
                        new ExactInterval(ExactRational.Zero, ExactRational.Zero),
                        double.PositiveInfinity, 0.0, BlockCols: mem.ToArray()));
                    continue;
                }

                if (!strictSym && mem.Count > 1)
                {
                    modeOk = false;
                    break;
                }

                var lamIv = ExactInterval.ReciprocalScaled(muIv, expShift);
                string kind = lamIv.ClassifyAgainstFloor();
                if (kind is "zero_straddle" or "floor_straddle")
                {
                    modeOk = false;
                    break;
                }
                if (!lamIv.RelHalfWidthLe(ExactRational.RelativeBoundThreshold))
                {
                    modeOk = false;
                    break;
                }

                double lamLo = lamIv.LoDoubleDown();
                double lamHi = lamIv.HiDoubleUp();
                double lamMid = lamIv.MidpointDouble();
                if (!double.IsFinite(lamLo) || !double.IsFinite(lamHi) || !double.IsFinite(lamMid) || lamMid == 0.0)
                {
                    modeOk = false;
                    break;
                }

                double rel = lamIv.RelHalfWidthDoubleUp();
                foreach (int mIdx in mem)
                {
                    ExactRational muCenter = diagBf[mIdx].ToExactRational();
                    lambdas[mIdx] = muCenter.IsZero ? lamMid : muCenter.Reciprocal().ScaleByPowerOfTwo(expShift).ToDoubleNearest();
                }

                comps.Add(new(-1, mem.Count, kind, muIv.LoDoubleDown(), muIv.HiDoubleUp(),
                    lamIv, lamMid, rel, BlockCols: mem.ToArray()));
            }

            if (modeOk && zeroCount == provenNullity)
            {
                double[,] vOut = ToDoubleMatrix(vf);
                double[,] uOut = ToDoubleMatrix(uf);
                if (!VerifyAllEigenvectorsAndKernels288(
                        vOut, uOut, gf, diagBf, diagErr, offBounds, thetaA,
                        comps, provenNullity, vNullRefDbl, uNullRefDbl))
                {
                    continue;
                }
                return new(true, "Certified", $"CertifiedTier3Ball{precBits}({modeNames[modeIdx]})",
                    lambdas, uOut, vOut, comps);
            }
        }

        return new(false, "UncertifiedSpectrum", "Tier3GershgorinOrEigenvectorNotCertified", null, null, null, []);
    }

    /// <summary>
    /// Rigorous a posteriori certification of ALL returned right/left eigenvectors, 1e-6 cluster subspaces,
    /// and exact right/left kernels ker(G) / ker(G^T) from the verified 288-bit similarity matrix M = A^-1 B.
    /// Prevents Gershgorin eigenvalue-only certification from releasing an unconverged far eigenvector or
    /// rotated left/right nullspace!
    /// </summary>
    private static bool VerifyAllEigenvectorsAndKernels288(
        double[,] vOut,
        double[,] uOut,
        BigFloat288[,] gf,
        BigFloat288[] diagBf,
        double[] diagErr,
        double[,] offBounds,
        double thetaA,
        List<DenseVerificationMath.CertifiedComponentInternal> comps,
        int provenNullity,
        double[,]? vNullRefDbl,
        double[,]? uNullRefDbl)
    {
        int n = vOut.GetLength(0);
        var vNorm = new double[n];
        var uNorm = new double[n];
        double uNormSum = 0.0;
        for (int j = 0; j < n; j++)
        {
            double vs = 0.0, us = 0.0;
            for (int i = 0; i < n; i++)
            {
                double vi = vOut[i, j], ui = uOut[i, j];
                if (!double.IsFinite(vi) || !double.IsFinite(ui)) return false;
                vs += vi * vi;
                us += ui * ui;
            }
            vNorm[j] = Math.Sqrt(vs);
            uNorm[j] = Math.Sqrt(us);
            if (vNorm[j] <= 0.0 || !double.IsFinite(vNorm[j]) || uNorm[j] <= 0.0 || !double.IsFinite(uNorm[j]))
                return false;
            uNormSum += uNorm[j];
        }

        // 1. Exact nullspace (ker(G) and ker(G^T)) residual, rank, and angle verification
        if (provenNullity > 0)
        {
            var infComp = comps.FirstOrDefault(c => c.Kind == "inf");
            if (infComp is null || infComp.BlockCols is null || infComp.BlockCols.Length != provenNullity)
                return false;

            int[] nullCols = infComp.BlockCols;
            double[,] gDbl = ToDoubleMatrix(gf);
            double gFro = DenseVerificationMath.FrobeniusNorm(gDbl);
            var vNullMat = new double[n, provenNullity];
            var uNullMat = new double[n, provenNullity];
            for (int c = 0; c < provenNullity; c++)
            {
                int col = nullCols[c];
                for (int i = 0; i < n; i++)
                {
                    vNullMat[i, c] = vOut[i, col] / vNorm[col];
                    uNullMat[i, c] = uOut[i, col] / uNorm[col];
                }
            }

            if (gFro > 0.0)
            {
                double[,] gvNull = DenseVerificationMath.MatMul(gDbl, vNullMat);
                double[,] gtuNull = DenseVerificationMath.MatMul(DenseVerificationMath.Transpose(gDbl), uNullMat);
                for (int c = 0; c < provenNullity; c++)
                {
                    double rn = 0.0, ln = 0.0;
                    for (int i = 0; i < n; i++)
                    {
                        rn += gvNull[i, c] * gvNull[i, c];
                        ln += gtuNull[i, c] * gtuNull[i, c];
                    }
                    if (Math.Sqrt(rn) / gFro > 1e-13 || Math.Sqrt(ln) / gFro > 1e-13)
                        return false;
                }
            }

            if (provenNullity > 1)
            {
                double[] svR = DenseVerificationMath.SingularValues(vNullMat);
                double[] svL = DenseVerificationMath.SingularValues(uNullMat);
                if (svR.Length < provenNullity || svR[0] <= 0.0 || svR[^1] / svR[0] <= DenseVerificationMath.RankRatioTolerance)
                    return false;
                if (svL.Length < provenNullity || svL[0] <= 0.0 || svL[^1] / svL[0] <= DenseVerificationMath.RankRatioTolerance)
                    return false;
            }

            if (vNullRefDbl is not null && uNullRefDbl is not null)
            {
                double angR = DenseVerificationMath.MaxPrincipalAngleRadians(vNullRefDbl, vNullMat);
                double angL = DenseVerificationMath.MaxPrincipalAngleRadians(uNullRefDbl, uNullMat);
                if (!double.IsFinite(angR) || angR > 1e-10 || !double.IsFinite(angL) || angL > 1e-10)
                    return false;
            }
        }

        // 2. Group components by exact 1e-6 spectral cluster gap for subspace perturbation bounds
        var evalGroups = new List<(List<int> Cols, double MuLo, double MuHi, bool IsInf)>();
        var infC = comps.FirstOrDefault(c => c.Kind == "inf");
        if (infC is not null && infC.BlockCols is not null)
            evalGroups.Add((infC.BlockCols.ToList(), 0.0, 0.0, true));

        foreach (bool isPosSide in new[] { true, false })
        {
            var side = comps
                .Where(c => c.Kind != "inf" && (isPosSide ? c.ExactLambda.Lo > ExactRational.Zero : c.ExactLambda.Hi < ExactRational.Zero))
                .OrderBy(c => c.ExactLambda.Lo)
                .ToList();
            if (side.Count == 0) continue;

            var curCols = new List<int>(side[0].BlockCols!);
            double curMuLo = side[0].MuLo, curMuHi = side[0].MuHi;
            ExactInterval curLam = side[0].ExactLambda;
            for (int s = 1; s < side.Count; s++)
            {
                var nxt = side[s];
                bool separated;
                if (isPosSide)
                {
                    separated = nxt.ExactLambda.Lo > curLam.Hi &&
                        ExactInterval.IntervalWithinClusterGap(curLam.Lo, curLam.Hi, nxt.ExactLambda.Lo, nxt.ExactLambda.Hi, ExactRational.ClusterGapThreshold) == "separated";
                }
                else
                {
                    // Negative side: compare absolute values
                    ExactRational aLo = -nxt.ExactLambda.Hi, aHi = -nxt.ExactLambda.Lo;
                    ExactRational bLo = -curLam.Hi, bHi = -curLam.Lo;
                    separated = bLo > aHi &&
                        ExactInterval.IntervalWithinClusterGap(aLo, aHi, bLo, bHi, ExactRational.ClusterGapThreshold) == "separated";
                }

                if (separated)
                {
                    evalGroups.Add((curCols, curMuLo, curMuHi, false));
                    curCols = new List<int>(nxt.BlockCols!);
                    curMuLo = nxt.MuLo; curMuHi = nxt.MuHi;
                    curLam = nxt.ExactLambda;
                }
                else
                {
                    curCols.AddRange(nxt.BlockCols!);
                    if (nxt.MuLo < curMuLo) curMuLo = nxt.MuLo;
                    if (nxt.MuHi > curMuHi) curMuHi = nxt.MuHi;
                    curLam = curLam.Union(nxt.ExactLambda);
                }
            }
            evalGroups.Add((curCols, curMuLo, curMuHi, false));
        }

        // 3. Rigorous Neumann/M-matrix sin(theta) bound for EVERY group (isolated modes AND clusters, right AND left!)
        const double maxAllowedSinTheta = 1e-6;
        var diagDouble = new double[n];
        for (int i = 0; i < n; i++) diagDouble[i] = diagBf[i].ToDouble();

        foreach (var (cols, muLo, muHi, isInf) in evalGroups)
        {
            int k = cols.Count;
            var inGrp = new bool[n];
            double minUNormInGrp = double.PositiveInfinity;
            foreach (int c in cols)
            {
                inGrp[c] = true;
                if (uNorm[c] < minUNormInGrp) minUNormInGrp = uNorm[c];
            }

            double sMinV = 1.0, sMinU = 1.0;
            if (k > 1)
            {
                var subV = new double[n, k];
                var subU = new double[n, k];
                for (int c = 0; c < k; c++)
                {
                    int col = cols[c];
                    for (int i = 0; i < n; i++)
                    {
                        subV[i, c] = vOut[i, col] / vNorm[col];
                        subU[i, c] = uOut[i, col] / uNorm[col];
                    }
                }
                double[] svV = DenseVerificationMath.SingularValues(subV);
                double[] svU = DenseVerificationMath.SingularValues(subU);
                if (svV.Length < k || svV[0] <= 0.0 || svV[^1] / svV[0] <= DenseVerificationMath.RankRatioTolerance) return false;
                if (svU.Length < k || svU[0] <= 0.0 || svU[^1] / svU[0] <= DenseVerificationMath.RankRatioTolerance) return false;
                sMinV = svV[^1];
                sMinU = svU[^1];
            }

            if (k == n) continue;

            // Right subspace bound on M_hat = diag(vNorm) * M * diag(1/vNorm)
            double yMaxR = 0.0;
            var rhsR = new double[n];
            var rowOffR = new double[n];
            var distArr = new double[n];

            // Left subspace bound on M_left_hat = diag(uNorm) * M^T * diag(1/uNorm)
            double yMaxL = 0.0;
            var rhsL = new double[n];
            var rowOffL = new double[n];

            for (int i = 0; i < n; i++)
            {
                if (inGrp[i]) continue;
                double d_i = diagDouble[i];
                double dist;
                if (d_i < muLo) dist = muLo - d_i;
                else if (d_i > muHi) dist = d_i - muHi;
                else dist = 0.0;
                dist = (dist - diagErr[i]) * (1.0 - 4.0 * DenseVerificationMath.UnitRoundoff);
                if (!(dist > 0.0) || !double.IsFinite(dist)) return false;
                distArr[i] = dist;

                double rR = 0.0, oR = 0.0, rL = 0.0, oL = 0.0;
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    double mHatR = offBounds[i, j] * (vNorm[i] / vNorm[j]);
                    double mHatL = offBounds[j, i] * (uNorm[i] / uNorm[j]);
                    if (inGrp[j])
                    {
                        rR += mHatR;
                        rL += mHatL;
                    }
                    else
                    {
                        oR += mHatR;
                        oL += mHatL;
                    }
                }
                rhsR[i] = rR; rowOffR[i] = oR;
                rhsL[i] = rL; rowOffL[i] = oL;

                double marginR = dist - oR;
                double marginL = dist - oL;
                if (!(marginR > 0.0) || !(marginL > 0.0)) return false;

                double yiR = rR / marginR;
                double yiL = rL / marginL;
                if (yiR > yMaxR) yMaxR = yiR;
                if (yiL > yMaxL) yMaxL = yiL;
            }

            double sumR = 0.0, sumL = 0.0;
            for (int i = 0; i < n; i++)
            {
                if (inGrp[i]) continue;
                sumR += (rhsR[i] + rowOffR[i] * yMaxR) / distArr[i];
                sumL += (rhsL[i] + rowOffL[i] * yMaxL) / distArr[i];
            }

            double sinThetaR = sumR / sMinV;
            double aPerturbL = (thetaA / (1.0 - thetaA)) * (uNormSum / minUNormInGrp);
            double sinThetaL = (sumL + aPerturbL) / sMinU;

            if (!double.IsFinite(sinThetaR) || sinThetaR > maxAllowedSinTheta)
                return false;
            if (!double.IsFinite(sinThetaL) || sinThetaL > maxAllowedSinTheta)
                return false;
        }

        return true;
    }

    private static HighPrecisionBlockOutcome AbortOutcome(CancellationToken ct) =>
        ct.IsCancellationRequested
            ? new(false, "Cancelled", "CancelledInTier3", null, null, null, [])
            : new(false, "Timeout", "TimeoutInTier3", null, null, null, []);

    private static BigFloat288[,] Lift(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new BigFloat288[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = BigFloat288.FromDouble(m[i, j]);
        return res;
    }

    private static double[,] ToDoubleMatrix(BigFloat288[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new double[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = m[i, j].ToDouble();
        return res;
    }

    private static double[,] AbsToDouble(BigFloat288[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new double[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = m[i, j].MagnitudeUpperDouble();
        return res;
    }

    private static BigFloat288[,] OrthonormalizeExactTo288(ExactRational[,] exactCols)
    {
        int n = exactCols.GetLength(0), m0 = exactCols.GetLength(1);
        var q = new BigFloat288[n, m0];
        for (int j = 0; j < m0; j++)
        {
            for (int i = 0; i < n; i++)
                q[i, j] = BigFloat288.FromExactRational(exactCols[i, j]);

            // Two-pass Modified Gram-Schmidt in 288-bit precision
            for (int pass = 0; pass < 2; pass++)
            {
                for (int prev = 0; prev < j; prev++)
                {
                    BigFloat288 dot = BigFloat288.Zero;
                    for (int i = 0; i < n; i++)
                        dot = BigFloat288.Add(dot, BigFloat288.Mul(q[i, prev], q[i, j]));
                    for (int i = 0; i < n; i++)
                        q[i, j] = BigFloat288.Sub(q[i, j], BigFloat288.Mul(dot, q[i, prev]));
                }
            }
            BigFloat288 n2 = BigFloat288.Zero;
            for (int i = 0; i < n; i++)
                n2 = BigFloat288.Add(n2, BigFloat288.Mul(q[i, j], q[i, j]));
            if (!n2.IsZero)
            {
                BigFloat288 invN = BigFloat288.Div(BigFloat288.One, BigFloat288.Sqrt(n2));
                for (int i = 0; i < n; i++) q[i, j] = BigFloat288.Mul(q[i, j], invN);
            }
        }
        return q;
    }

    private static void RescaleColumnsPowerOfTwo(BigFloat288[,] v, bool[]? skipMask = null)
    {
        int n = v.GetLength(0), cols = v.GetLength(1);
        for (int j = 0; j < cols; j++)
        {
            if (skipMask is not null && skipMask[j]) continue;
            double maxC = 0.0;
            for (int i = 0; i < n; i++)
            {
                double val = Math.Abs(v[i, j].ToDouble());
                if (val > maxC) maxC = val;
            }
            if (maxC > 0.0 && double.IsFinite(maxC))
            {
                int sh = -Math.ILogB(maxC);
                if (sh != 0)
                {
                    for (int i = 0; i < n; i++) v[i, j] = v[i, j].Scale2(sh);
                }
            }
        }
    }

    private static BigFloat288[,] TransposeBf(BigFloat288[,] a)
    {
        int r = a.GetLength(0), c = a.GetLength(1);
        var t = new BigFloat288[c, r];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                t[j, i] = a[i, j];
        return t;
    }

    /// <summary>
    /// Projects finite columns of vf onto (U_null_bio^T * K)^perp and finite columns of uf onto (V_null^T * K^T)^perp
    /// using the biorthonormalized exact nullspace bases (U_null_bio^T * K * V_null == I_m0).
    /// Completely removes ker(G) / ker(G^T) contamination from weak far finite modes while keeping
    /// nullspace columns untouched.
    /// </summary>
    private static void ProjectFiniteOutOfNullspace(
        BigFloat288[,]? vf,
        BigFloat288[,]? uf,
        bool[] isExactNull,
        BigFloat288[,] vNullBf,
        BigFloat288[,] uNullBio,
        BigFloat288[,] kVNull,
        BigFloat288[,] ktUNull,
        int passes)
    {
        int n = isExactNull.Length;
        int m0 = vNullBf.GetLength(1);
        for (int pass = 0; pass < passes; pass++)
        {
            for (int j = 0; j < n; j++)
            {
                if (isExactNull[j]) continue;

                if (vf is not null)
                {
                    for (int c = 0; c < m0; c++)
                    {
                        BigFloat288 dot = BigFloat288.Zero;
                        for (int i = 0; i < n; i++)
                            if (!ktUNull[i, c].IsZero && !vf[i, j].IsZero)
                                dot = BigFloat288.Add(dot, BigFloat288.Mul(ktUNull[i, c], vf[i, j]));
                        if (!dot.IsZero)
                        {
                            for (int i = 0; i < n; i++)
                                if (!vNullBf[i, c].IsZero)
                                    vf[i, j] = BigFloat288.Sub(vf[i, j], BigFloat288.Mul(dot, vNullBf[i, c]));
                        }
                    }
                }

                if (uf is not null)
                {
                    for (int c = 0; c < m0; c++)
                    {
                        BigFloat288 dot = BigFloat288.Zero;
                        for (int i = 0; i < n; i++)
                            if (!kVNull[i, c].IsZero && !uf[i, j].IsZero)
                                dot = BigFloat288.Add(dot, BigFloat288.Mul(kVNull[i, c], uf[i, j]));
                        if (!dot.IsZero)
                        {
                            for (int i = 0; i < n; i++)
                                if (!uNullBio[i, c].IsZero)
                                    uf[i, j] = BigFloat288.Sub(uf[i, j], BigFloat288.Mul(dot, uNullBio[i, c]));
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Block-diagonal K-biorthonormalization:
    /// - When no nullspace columns are active, solves full U &lt;- U * (U^T K V)^-T.
    /// - When exact nullspace columns are active, ONLY biorthonormalizes the finite block
    ///   U_fin &lt;- U_fin * (U_fin^T K V_fin)^-T and re-projects U_fin onto (V_null^T K^T)^perp,
    ///   strictly preserving U_null inside exact ker(G^T)!
    /// </summary>
    private static bool BiorthonormalizeBlockDiagonalInPlace(
        ref BigFloat288[,] uf,
        BigFloat288[,] vf,
        BigFloat288[,] kf,
        bool[] isExactNull,
        BigFloat288[,]? uNullBio,
        BigFloat288[,]? kVNull,
        DateTime deadlineUtc,
        CancellationToken ct)
    {
        int n = kf.GetLength(0);
        int nullCount = 0;
        for (int j = 0; j < n; j++) if (isExactNull[j]) nullCount++;

        if (nullCount == 0 || uNullBio is null || kVNull is null)
        {
            var kvAll = MatMulBf(kf, vf, deadlineUtc, ct);
            if (kvAll is null) return false;
            var aAll = MatMulTransABf(uf, kvAll, deadlineUtc, ct);
            if (aAll is null) return false;
            return BiorthonormalizeUInPlace(ref uf, aAll, deadlineUtc, ct);
        }

        int nf = n - nullCount;
        if (nf == 0) return true;

        var finIdx = new int[nf];
        int p = 0;
        for (int j = 0; j < n; j++) if (!isExactNull[j]) finIdx[p++] = j;

        var vFin = new BigFloat288[n, nf];
        var uFin = new BigFloat288[n, nf];
        for (int c = 0; c < nf; c++)
        {
            int col = finIdx[c];
            for (int i = 0; i < n; i++)
            {
                vFin[i, c] = vf[i, col];
                uFin[i, c] = uf[i, col];
            }
        }

        var kvFin = MatMulBf(kf, vFin, deadlineUtc, ct);
        if (kvFin is null) return false;
        var aFF = MatMulTransABf(uFin, kvFin, deadlineUtc, ct);
        if (aFF is null) return false;

        var uFinT = TransposeBf(uFin);
        var wFin = SolveMatrixBf(aFF, uFinT, deadlineUtc, ct);
        if (wFin is null) return false;

        for (int c = 0; c < nf; c++)
        {
            int col = finIdx[c];
            for (int i = 0; i < n; i++)
                uf[i, col] = wFin[c, i];
        }

        // Re-project U_fin against kVNull so U_fin^T * K * V_null == 0 to 288 bits (zero drift)
        int m0 = uNullBio.GetLength(1);
        for (int c = 0; c < nf; c++)
        {
            int col = finIdx[c];
            for (int nc = 0; nc < m0; nc++)
            {
                BigFloat288 dot = BigFloat288.Zero;
                for (int i = 0; i < n; i++)
                    if (!kVNull[i, nc].IsZero && !uf[i, col].IsZero)
                        dot = BigFloat288.Add(dot, BigFloat288.Mul(kVNull[i, nc], uf[i, col]));
                if (!dot.IsZero)
                {
                    for (int i = 0; i < n; i++)
                        if (!uNullBio[i, nc].IsZero)
                            uf[i, col] = BigFloat288.Sub(uf[i, col], BigFloat288.Mul(dot, uNullBio[i, nc]));
                }
            }
        }
        return true;
    }

    /// <summary>
    /// Repairs a rank-deficient finite seed basis after nullspace projection by completing an orthonormal basis
    /// inside (U_null^T K)^perp (and (V_null^T K^T)^perp) in 288-bit arithmetic.
    /// </summary>
    private static bool RepairFiniteBasisInComplement(
        BigFloat288[,] vf,
        BigFloat288[,] uf,
        bool[] isExactNull,
        BigFloat288[,] vNullBf,
        BigFloat288[,] uNullBio,
        BigFloat288[,] kVNull,
        BigFloat288[,] ktUNull,
        BigFloat288[,] kf,
        BigFloat288[,] gf,
        bool strictSym,
        DateTime deadlineUtc,
        CancellationToken ct)
    {
        int n = isExactNull.Length;
        var finIdx = Enumerable.Range(0, n).Where(j => !isExactNull[j]).ToArray();
        int nf = finIdx.Length;
        int m0 = vNullBf.GetLength(1);

        var qV = new BigFloat288[n, nf];
        var qU = new BigFloat288[n, nf];
        int filled = 0;

        // First keep well-conditioned projected seed columns, then complete from standard basis vectors e_0..e_{n-1}
        for (int cand = 0; cand < nf + n && filled < nf; cand++)
        {
            var vecV = new BigFloat288[n];
            var vecU = new BigFloat288[n];
            if (cand < nf)
            {
                int col = finIdx[cand];
                for (int i = 0; i < n; i++) { vecV[i] = vf[i, col]; vecU[i] = uf[i, col]; }
            }
            else
            {
                int eIdx = cand - nf;
                vecV[eIdx] = BigFloat288.One;
                vecU[eIdx] = BigFloat288.One;
            }

            // Project out nullspace (2 passes)
            for (int pass = 0; pass < 2; pass++)
            {
                for (int c = 0; c < m0; c++)
                {
                    BigFloat288 dv = BigFloat288.Zero, du = BigFloat288.Zero;
                    for (int i = 0; i < n; i++)
                    {
                        dv = BigFloat288.Add(dv, BigFloat288.Mul(ktUNull[i, c], vecV[i]));
                        du = BigFloat288.Add(du, BigFloat288.Mul(kVNull[i, c], vecU[i]));
                    }
                    for (int i = 0; i < n; i++)
                    {
                        vecV[i] = BigFloat288.Sub(vecV[i], BigFloat288.Mul(dv, vNullBf[i, c]));
                        vecU[i] = BigFloat288.Sub(vecU[i], BigFloat288.Mul(du, uNullBio[i, c]));
                    }
                }
            }

            // Orthogonalize against previously accepted qV columns (2 passes)
            for (int pass = 0; pass < 2; pass++)
            {
                for (int prev = 0; prev < filled; prev++)
                {
                    BigFloat288 dotV = BigFloat288.Zero;
                    for (int i = 0; i < n; i++) dotV = BigFloat288.Add(dotV, BigFloat288.Mul(qV[i, prev], vecV[i]));
                    for (int i = 0; i < n; i++) vecV[i] = BigFloat288.Sub(vecV[i], BigFloat288.Mul(dotV, qV[i, prev]));
                }
            }

            BigFloat288 n2V = BigFloat288.Zero;
            for (int i = 0; i < n; i++) n2V = BigFloat288.Add(n2V, BigFloat288.Mul(vecV[i], vecV[i]));
            if (Math.Sqrt(Math.Max(0.0, n2V.ToDouble())) > 1e-12)
            {
                BigFloat288 invV = BigFloat288.Div(BigFloat288.One, BigFloat288.Sqrt(n2V));
                for (int i = 0; i < n; i++)
                {
                    qV[i, filled] = BigFloat288.Mul(vecV[i], invV);
                    qU[i, filled] = qV[i, filled];
                }
                filled++;
            }
        }

        if (filled < nf) return false;

        // Project qU onto (V_null^T K^T)^perp
        for (int c = 0; c < nf; c++)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                for (int nc = 0; nc < m0; nc++)
                {
                    BigFloat288 du = BigFloat288.Zero;
                    for (int i = 0; i < n; i++) du = BigFloat288.Add(du, BigFloat288.Mul(kVNull[i, nc], qU[i, c]));
                    for (int i = 0; i < n; i++) qU[i, c] = BigFloat288.Sub(qU[i, c], BigFloat288.Mul(du, uNullBio[i, nc]));
                }
            }
            int col = finIdx[c];
            for (int i = 0; i < n; i++)
            {
                vf[i, col] = qV[i, c];
                uf[i, col] = qU[i, c];
            }
        }

        // If strictSym (or near-sym with PD K_ff), diagonalize (K_ff, G_ff) in 288-bit via Cholesky + Cyclic Jacobi!
        if (nf <= 32)
        {
            var kvF = MatMulBf(kf, qV, deadlineUtc, ct);
            var gvF = MatMulBf(gf, qV, deadlineUtc, ct);
            if (kvF is not null && gvF is not null)
            {
                var kSub = MatMulTransABf(qV, kvF, deadlineUtc, ct);
                var gSub = MatMulTransABf(qV, gvF, deadlineUtc, ct);
                if (kSub is not null && gSub is not null)
                {
                    for (int a = 0; a < nf; a++)
                        for (int b = a + 1; b < nf; b++)
                        {
                            var ak = BigFloat288.Add(kSub[a, b], kSub[b, a]).Scale2(-1);
                            var ag = BigFloat288.Add(gSub[a, b], gSub[b, a]).Scale2(-1);
                            kSub[a, b] = ak; kSub[b, a] = ak;
                            gSub[a, b] = ag; gSub[b, a] = ag;
                        }
                    if (TryCholeskyLower288(kSub, out var lSub))
                    {
                        var lInv = InvertLowerTriangular288(lSub);
                        var tmpG = MatMulBf(lInv, gSub, deadlineUtc, ct);
                        if (tmpG is not null)
                        {
                            var cSym = new BigFloat288[nf, nf];
                            for (int a = 0; a < nf; a++)
                                for (int b = a; b < nf; b++)
                                {
                                    BigFloat288 s = BigFloat288.Zero;
                                    for (int k = 0; k < nf; k++) s = BigFloat288.Add(s, BigFloat288.Mul(tmpG[a, k], lInv[b, k]));
                                    cSym[a, b] = s; cSym[b, a] = s;
                                }
                            var qSub = CyclicJacobiSym288(cSym);
                            var tMat = MatMulTransABf(lInv, qSub, deadlineUtc, ct);
                            if (tMat is not null)
                            {
                                var vNew = MatMulBf(qV, tMat, deadlineUtc, ct);
                                if (vNew is not null)
                                {
                                    for (int c = 0; c < nf; c++)
                                    {
                                        int col = finIdx[c];
                                        for (int i = 0; i < n; i++)
                                        {
                                            vf[i, col] = vNew[i, c];
                                            uf[i, col] = vNew[i, c];
                                        }
                                    }
                                    ProjectFiniteOutOfNullspace(vf, uf, isExactNull, vNullBf, uNullBio, kVNull, ktUNull, passes: 2);
                                }
                            }
                        }
                    }
                }
            }
        }
        return true;
    }

    /// <summary>
    /// Updates U &lt;- U * A^-T by solving A * X^T = U^T via a single LU factorization of A!
    /// (Replaces full matrix inversion + matrix multiply with 1 LU + triangular solves.)
    /// </summary>
    private static bool BiorthonormalizeUInPlace(
        ref BigFloat288[,] uf, BigFloat288[,] aIn, DateTime deadlineUtc, CancellationToken ct)
    {
        int n = aIn.GetLength(0);
        // Solve A * W = U^T  =>  W = A^-1 * U^T  =>  W^T = U * A^-T!
        var uT = new BigFloat288[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                uT[j, i] = uf[i, j];

        var w = SolveMatrixBf(aIn, uT, deadlineUtc, ct);
        if (w is null) return false;

        var newU = new BigFloat288[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                newU[i, j] = w[j, i];
        uf = newU;
        return true;
    }

    private static BigFloat288[,]? MatMulBf(BigFloat288[,] a, BigFloat288[,] b, DateTime deadlineUtc, CancellationToken ct)
    {
        int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(1);
        var c = new BigFloat288[m, n];
        for (int i = 0; i < m; i++)
        {
            if ((i & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            for (int p = 0; p < k; p++)
            {
                BigFloat288 aip = a[i, p];
                if (aip.IsZero) continue;
                for (int j = 0; j < n; j++)
                {
                    BigFloat288 bpj = b[p, j];
                    if (bpj.IsZero) continue;
                    c[i, j] = BigFloat288.Add(c[i, j], BigFloat288.Mul(aip, bpj));
                }
            }
        }
        return c;
    }

    private static BigFloat288[,]? MatMulTransABf(BigFloat288[,] a, BigFloat288[,] b, DateTime deadlineUtc, CancellationToken ct)
    {
        int k = a.GetLength(0), m = a.GetLength(1), n = b.GetLength(1);
        var c = new BigFloat288[m, n];
        for (int p = 0; p < k; p++)
        {
            if ((p & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            for (int i = 0; i < m; i++)
            {
                BigFloat288 api = a[p, i];
                if (api.IsZero) continue;
                for (int j = 0; j < n; j++)
                {
                    BigFloat288 bpj = b[p, j];
                    if (bpj.IsZero) continue;
                    c[i, j] = BigFloat288.Add(c[i, j], BigFloat288.Mul(api, bpj));
                }
            }
        }
        return c;
    }

    private static BigFloat288[,]? SolveMatrixBf(BigFloat288[,] aIn, BigFloat288[,] bIn, DateTime deadlineUtc, CancellationToken ct)
    {
        int n = aIn.GetLength(0), nrhs = bIn.GetLength(1);
        var a = (BigFloat288[,])aIn.Clone();
        var b = (BigFloat288[,])bIn.Clone();

        for (int k = 0; k < n; k++)
        {
            if ((k & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            int piv = k;
            BigFloat288 maxA = a[k, k].Abs();
            for (int i = k + 1; i < n; i++)
            {
                BigFloat288 v = a[i, k].Abs();
                if (v.CompareTo(maxA) > 0) { maxA = v; piv = i; }
            }
            if (maxA.IsZero) return null;
            if (piv != k)
            {
                for (int j = k; j < n; j++) (a[k, j], a[piv, j]) = (a[piv, j], a[k, j]);
                for (int j = 0; j < nrhs; j++) (b[k, j], b[piv, j]) = (b[piv, j], b[k, j]);
            }
            BigFloat288 invAkk = BigFloat288.Div(BigFloat288.One, a[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                if (a[i, k].IsZero) continue;
                BigFloat288 fac = BigFloat288.Mul(a[i, k], invAkk);
                a[i, k] = BigFloat288.Zero;
                for (int j = k + 1; j < n; j++)
                    if (!a[k, j].IsZero) a[i, j] = BigFloat288.Sub(a[i, j], BigFloat288.Mul(fac, a[k, j]));
                for (int j = 0; j < nrhs; j++)
                    if (!b[k, j].IsZero) b[i, j] = BigFloat288.Sub(b[i, j], BigFloat288.Mul(fac, b[k, j]));
            }
        }

        var x = new BigFloat288[n, nrhs];
        for (int i = n - 1; i >= 0; i--)
        {
            if ((i & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            BigFloat288 invAii = BigFloat288.Div(BigFloat288.One, a[i, i]);
            for (int j = 0; j < nrhs; j++)
            {
                BigFloat288 s = b[i, j];
                for (int k = i + 1; k < n; k++)
                    if (!a[i, k].IsZero && !x[k, j].IsZero)
                        s = BigFloat288.Sub(s, BigFloat288.Mul(a[i, k], x[k, j]));
                x[i, j] = BigFloat288.Mul(s, invAii);
            }
        }
        return x;
    }
}
