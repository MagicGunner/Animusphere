using System.Numerics;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Pure-C# 288-bit High-Precision Certification Engine (Tier 3) backed by BigFloat.
/// Enforces B2's 288-bit precision ceiling, cooperative cancellation, and hard deadline checks.
/// Zero third-party libraries (no FLINT/Python), 100% offline across all three RIDs.
/// </summary>
public static class HighPrecisionCertifier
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
        var a = new BigFloat[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                a[i, j] = BigFloat.FromDouble(h[i, j]);

        BigFloat shift = BigFloat.FromDouble(asymBound * 2.0 + Math.ScaleB(1.0, -(precBits - 24)));
        for (int i = 0; i < n; i++)
            a[i, i] = BigFloat.Sub(a[i, i], shift, precBits);

        // Cholesky in high precision
        var l = new BigFloat[n, n];
        for (int j = 0; j < n; j++)
        {
            BigFloat sum = a[j, j];
            for (int k = 0; k < j; k++)
                sum = BigFloat.Sub(sum, BigFloat.Mul(l[j, k], l[j, k], precBits), precBits);
            if (sum.Sign <= 0)
                return false;
            BigFloat diag = BigFloat.Sqrt(sum, precBits);
            l[j, j] = diag;
            for (int i = j + 1; i < n; i++)
            {
                BigFloat s = a[i, j];
                for (int k = 0; k < j; k++)
                    s = BigFloat.Sub(s, BigFloat.Mul(l[i, k], l[j, k], precBits), precBits);
                l[i, j] = BigFloat.Div(s, diag, precBits);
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
        CancellationToken ct)
    {
        int n = kBlk.GetLength(0);
        precBits = Math.Clamp(precBits, 160, 288);

        if (ct.IsCancellationRequested)
            return new(false, "Cancelled", "CancelledBeforeTier3", null, null, null, []);
        if (DateTime.UtcNow > deadlineUtc)
            return new(false, "Timeout", "TimeoutBeforeTier3", null, null, null, []);

        // Exact 2x2 closed-form 288-bit path (handles d-52s*, FP_TinySkewComplexPair, FP_TinySkewRankLift, FP_NearSymDoubleRoot_1e16Skew instantly!)
        if (n == 2)
        {
            return Certify2x2Exact288(kBlk, gBlk, strictSym, provenNullity, expShift, precBits);
        }

        if (uSeed is null || vSeed is null)
            return new(false, "UncertifiedSpectrum", "MissingSeedVectorsForTier3", null, null, null, []);

        // Lift K, G, U, V into precBits BigFloat
        var kf = Lift(kBlk);
        var gf = Lift(gBlk);
        var uf = Lift(uSeed);
        var vf = Lift(vSeed);

        // Up to 4 Newton-Sylvester + 2x2 cluster-diagonalization refinement iterations
        BigFloat[,] aMat = null!;
        BigFloat[,] bMat = null!;
        BigFloat[,] mMat = null!;

        for (int iter = 0; iter < 5; iter++)
        {
            if (ct.IsCancellationRequested)
                return new(false, "Cancelled", "CancelledDuringTier3", null, null, null, []);
            if (DateTime.UtcNow > deadlineUtc)
                return new(false, "Timeout", "TimeoutDuringTier3", null, null, null, []);

            // Normalize columns of V and biorthonormalize U against K*V so A = U^T K V ~ I
            var kv = MatMulBf(kf, vf, precBits, deadlineUtc, ct);
            if (kv is null) return AbortOutcome(ct);
            var gv = MatMulBf(gf, vf, precBits, deadlineUtc, ct);
            if (gv is null) return AbortOutcome(ct);

            aMat = MatMulTransABf(uf, kv, precBits, deadlineUtc, ct)!;
            if (aMat is null) return AbortOutcome(ct);
            bMat = MatMulTransABf(uf, gv, precBits, deadlineUtc, ct)!;
            if (bMat is null) return AbortOutcome(ct);

            // Solve A * M = B in precBits
            mMat = SolveMatrixBf(aMat, bMat, precBits, deadlineUtc, ct)!;
            if (mMat is null)
                return new(false, "UncertifiedSpectrum", "SingularABasisInTier3", null, null, null, []);

            // Re-biorthonormalize U <- U * (A^-1)^T so next A = I to full precision!
            var aInv = InvertMatrixBf(aMat, precBits, deadlineUtc, ct);
            if (aInv is null)
                return new(false, "UncertifiedSpectrum", "NonInvertibleAInTier3", null, null, null, []);
            uf = MatMulTransBBf(uf, aInv, precBits, deadlineUtc, ct)!;
            if (uf is null) return AbortOutcome(ct);

            // Check convergence & 2x2 near-double blocks
            double maxOffRel = 0.0;
            for (int i = 0; i < n; i++)
            {
                double di = Math.Max(Math.Abs(mMat[i, i].ToDouble()), 1e-30);
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    double r = Math.Abs(mMat[i, j].ToDouble()) / di;
                    if (r > maxOffRel) maxOffRel = r;
                }
            }

            if (iter > 0 && maxOffRel < 1e-65)
            {
                break;
            }

            // Detect 2x2 near-degenerate clusters (e.g. R40_*_P_2 near-double roots or complex splitting)
            var handled = new bool[n];
            var diagD = new double[n];
            for (int i = 0; i < n; i++) diagD[i] = mMat[i, i].ToDouble();

            for (int p = 0; p < n; p++)
            {
                if (handled[p]) continue;
                int bestQ = -1;
                double bestGap = double.PositiveInfinity;
                for (int q = p + 1; q < n; q++)
                {
                    if (handled[q]) continue;
                    double scale = Math.Max(Math.Max(Math.Abs(diagD[p]), Math.Abs(diagD[q])), 1e-30);
                    double gap = Math.Abs(diagD[p] - diagD[q]) / scale;
                    if (gap < 1e-5 && gap < bestGap)
                    {
                        bestGap = gap;
                        bestQ = q;
                    }
                }

                if (bestQ >= 0)
                {
                    int q = bestQ;
                    // Check if a 3rd root is also in the same cluster (if so, skip 2x2 step)
                    bool tripleCluster = false;
                    for (int r = 0; r < n; r++)
                    {
                        if (r == p || r == q) continue;
                        double sc = Math.Max(Math.Max(Math.Abs(diagD[p]), Math.Abs(diagD[r])), 1e-30);
                        if (Math.Abs(diagD[p] - diagD[r]) / sc < 1e-5) { tripleCluster = true; break; }
                    }
                    if (!tripleCluster)
                    {
                        handled[p] = true;
                        handled[q] = true;
                        BigFloat mpp = mMat[p, p], mpq = mMat[p, q], mqp = mMat[q, p], mqq = mMat[q, q];
                        BigFloat diff = BigFloat.Sub(mpp, mqq, precBits);
                        BigFloat disc = BigFloat.Add(
                            BigFloat.Mul(diff, diff, precBits),
                            BigFloat.Mul(BigFloat.FromDouble(4.0), BigFloat.Mul(mpq, mqp, precBits), precBits),
                            precBits);

                        // Estimate off-block perturbation to discriminant via Schur coupling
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
                        double blockScale = Math.Max(Math.Abs(diagD[p]), 1e-30);
                        double discErr = 8.0 * blockScale * offNorm + 16.0 * offNorm * offNorm;
                        double discVal = disc.ToDouble();

                        if (disc.Sign < 0 && Math.Abs(discVal) > 4.0 * discErr && iter >= 1)
                        {
                            // Provably complex conjugate pair!
                            return new(false, "ComplexSpectrum", $"ProvenNegative2x2DiscriminantInTier3(disc={discVal:E3},err={discErr:E3})", null, null, null, []);
                        }

                        if (disc.Sign > 0)
                        {
                            // Diagonalize 2x2 block in precBits!
                            BigFloat sd = BigFloat.Sqrt(disc, precBits);
                            BigFloat tr = BigFloat.Add(mpp, mqq, precBits);
                            BigFloat lam1 = BigFloat.Add(tr, sd, precBits).Scale2(-1);
                            BigFloat lam2 = BigFloat.Sub(tr, sd, precBits).Scale2(-1);
                            // Right eigenvectors [v11, v21]^T and [v12, v22]^T
                            (BigFloat r11, BigFloat r21) = EigVec2x2(mpp, mpq, mqp, mqq, lam1, precBits);
                            (BigFloat r12, BigFloat r22) = EigVec2x2(mpp, mpq, mqp, mqq, lam2, precBits);
                            BigFloat detR = BigFloat.Sub(BigFloat.Mul(r11, r22, precBits), BigFloat.Mul(r12, r21, precBits), precBits);
                            if (!detR.IsZero)
                            {
                                // Apply V[:, {p,q}] <- V[:, {p,q}] * R and U[:, {p,q}] <- U[:, {p,q}] * R^-T
                                BigFloat inv11 = BigFloat.Div(r22, detR, precBits);
                                BigFloat inv12 = BigFloat.Div(r12.Negate(), detR, precBits);
                                BigFloat inv21 = BigFloat.Div(r21.Negate(), detR, precBits);
                                BigFloat inv22 = BigFloat.Div(r11, detR, precBits);
                                for (int i = 0; i < n; i++)
                                {
                                    BigFloat vp = vf[i, p], vq = vf[i, q];
                                    vf[i, p] = BigFloat.Add(BigFloat.Mul(vp, r11, precBits), BigFloat.Mul(vq, r21, precBits), precBits);
                                    vf[i, q] = BigFloat.Add(BigFloat.Mul(vp, r12, precBits), BigFloat.Mul(vq, r22, precBits), precBits);
                                    BigFloat up = uf[i, p], uq = uf[i, q];
                                    uf[i, p] = BigFloat.Add(BigFloat.Mul(up, inv11, precBits), BigFloat.Mul(uq, inv12, precBits), precBits);
                                    uf[i, q] = BigFloat.Add(BigFloat.Mul(up, inv21, precBits), BigFloat.Mul(uq, inv22, precBits), precBits);
                                }
                            }
                        }
                    }
                }
            }

            // Newton-Sylvester off-diagonal elimination step S_ij = M_ij / (M_jj - M_ii)
            var sMat = new BigFloat[n, n];
            bool anyUpdate = false;
            for (int i = 0; i < n; i++)
            {
                sMat[i, i] = BigFloat.One;
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    if (handled[i] && handled[j])
                    {
                        double gap = Math.Abs(diagD[i] - diagD[j]);
                        double sc = Math.Max(Math.Max(Math.Abs(diagD[i]), Math.Abs(diagD[j])), 1e-30);
                        if (gap / sc < 1e-5) { sMat[i, j] = BigFloat.Zero; continue; }
                    }
                    BigFloat denom = BigFloat.Sub(mMat[j, j], mMat[i, i], precBits);
                    double denomAbs = Math.Abs(denom.ToDouble());
                    double mijAbs = Math.Abs(mMat[i, j].ToDouble());
                    if (denomAbs > 0.0 && mijAbs > 0.0 && mijAbs < 0.25 * denomAbs)
                    {
                        sMat[i, j] = BigFloat.Div(mMat[i, j], denom, precBits);
                        anyUpdate = true;
                    }
                    else
                    {
                        sMat[i, j] = BigFloat.Zero;
                    }
                }
            }

            if (anyUpdate)
            {
                vf = MatMulBf(vf, sMat, precBits, deadlineUtc, ct)!;
                if (vf is null) return AbortOutcome(ct);
                // Renormalize columns of V in double scale to keep exponents balanced
                for (int j = 0; j < n; j++)
                {
                    double maxC = 0.0;
                    for (int i = 0; i < n; i++)
                    {
                        double v = Math.Abs(vf[i, j].ToDouble());
                        if (v > maxC) maxC = v;
                    }
                    if (maxC > 0.0 && double.IsFinite(maxC))
                    {
                        int sh = -(Math.ILogB(maxC));
                        if (sh != 0)
                        {
                            for (int i = 0; i < n; i++) vf[i, j] = vf[i, j].Scale2(sh);
                        }
                    }
                }
            }
        }

        // Final exact K-biorthonormalization so U^T K V = I to full precBits before Gershgorin check!
        {
            var kvF = MatMulBf(kf, vf, precBits, deadlineUtc, ct);
            if (kvF is null) return AbortOutcome(ct);
            var aTmp = MatMulTransABf(uf, kvF, precBits, deadlineUtc, ct);
            if (aTmp is null) return AbortOutcome(ct);
            var aInvF = InvertMatrixBf(aTmp, precBits, deadlineUtc, ct);
            if (aInvF is null)
                return new(false, "UncertifiedSpectrum", "FinalNonInvertibleAInTier3", null, null, null, []);
            uf = MatMulTransBBf(uf, aInvF, precBits, deadlineUtc, ct)!;
            if (uf is null) return AbortOutcome(ct);

            var gvF = MatMulBf(gf, vf, precBits, deadlineUtc, ct);
            if (gvF is null) return AbortOutcome(ct);
            aMat = MatMulTransABf(uf, kvF, precBits, deadlineUtc, ct)!;
            bMat = MatMulTransABf(uf, gvF, precBits, deadlineUtc, ct)!;
            if (aMat is null || bMat is null) return AbortOutcome(ct);
        }

        // Rigorous 288-bit Gershgorin certification on final (A, B)
        return CertifyGershgorinFrom288(aMat, bMat, uf, vf, kf, gf, strictSym, provenNullity, expShift, precBits);
    }

    private static HighPrecisionBlockOutcome Certify2x2Exact288(
        double[,] kBlk, double[,] gBlk, bool strictSym, int provenNullity, int expShift, int precBits)
    {
        // Exact 2x2 K^-1 * G in precBits
        BigFloat k00 = BigFloat.FromDouble(kBlk[0, 0]), k01 = BigFloat.FromDouble(kBlk[0, 1]);
        BigFloat k10 = BigFloat.FromDouble(kBlk[1, 0]), k11 = BigFloat.FromDouble(kBlk[1, 1]);
        BigFloat g00 = BigFloat.FromDouble(gBlk[0, 0]), g01 = BigFloat.FromDouble(gBlk[0, 1]);
        BigFloat g10 = BigFloat.FromDouble(gBlk[1, 0]), g11 = BigFloat.FromDouble(gBlk[1, 1]);

        BigFloat detK = BigFloat.Sub(BigFloat.Mul(k00, k11, precBits), BigFloat.Mul(k01, k10, precBits), precBits);
        if (detK.IsZero)
            return new(false, "NonPositiveK", "Singular2x2K", null, null, null, []);

        BigFloat m00 = BigFloat.Div(BigFloat.Sub(BigFloat.Mul(k11, g00, precBits), BigFloat.Mul(k01, g10, precBits), precBits), detK, precBits);
        BigFloat m01 = BigFloat.Div(BigFloat.Sub(BigFloat.Mul(k11, g01, precBits), BigFloat.Mul(k01, g11, precBits), precBits), detK, precBits);
        BigFloat m10 = BigFloat.Div(BigFloat.Sub(BigFloat.Mul(k00, g10, precBits), BigFloat.Mul(k10, g00, precBits), precBits), detK, precBits);
        BigFloat m11 = BigFloat.Div(BigFloat.Sub(BigFloat.Mul(k00, g11, precBits), BigFloat.Mul(k10, g01, precBits), precBits), detK, precBits);

        // Exact rational discriminant check!
        ExactRational rk00 = ExactRational.FromDoubleExact(kBlk[0, 0]), rk01 = ExactRational.FromDoubleExact(kBlk[0, 1]);
        ExactRational rk10 = ExactRational.FromDoubleExact(kBlk[1, 0]), rk11 = ExactRational.FromDoubleExact(kBlk[1, 1]);
        ExactRational rg00 = ExactRational.FromDoubleExact(gBlk[0, 0]), rg01 = ExactRational.FromDoubleExact(gBlk[0, 1]);
        ExactRational rg10 = ExactRational.FromDoubleExact(gBlk[1, 0]), rg11 = ExactRational.FromDoubleExact(gBlk[1, 1]);
        ExactRational rDetK = rk00 * rk11 - rk01 * rk10;
        ExactRational rm00 = (rk11 * rg00 - rk01 * rg10) / rDetK;
        ExactRational rm01 = (rk11 * rg01 - rk01 * rg11) / rDetK;
        ExactRational rm10 = (rk00 * rg10 - rk10 * rg00) / rDetK;
        ExactRational rm11 = (rk00 * rg11 - rk10 * rg01) / rDetK;

        ExactRational rTr = rm00 + rm11;
        ExactRational rDetM = rm00 * rm11 - rm01 * rm10;
        ExactRational rDisc = rTr * rTr - ExactRational.FromInt64(4) * rDetM;

        if (rDisc.Sign < 0)
            return new(false, "ComplexSpectrum", "ExactRationalNegativeDiscriminant2x2", null, null, null, []);

        BigFloat tr = BigFloat.Add(m00, m11, precBits);
        BigFloat disc = BigFloat.Sub(
            BigFloat.Mul(tr, tr, precBits),
            BigFloat.Mul(BigFloat.FromDouble(4.0), BigFloat.Sub(BigFloat.Mul(m00, m11, precBits), BigFloat.Mul(m01, m10, precBits), precBits), precBits),
            precBits);
        BigFloat sd = disc.Sign > 0 ? BigFloat.Sqrt(disc, precBits) : BigFloat.Zero;
        BigFloat mu1 = BigFloat.Add(tr, sd, precBits).Scale2(-1);
        BigFloat mu2 = BigFloat.Sub(tr, sd, precBits).Scale2(-1);

        // Avoid cancellation when computing smaller root: mu_small = det(M) / mu_large
        BigFloat detM = BigFloat.Sub(BigFloat.Mul(m00, m11, precBits), BigFloat.Mul(m01, m10, precBits), precBits);
        if (!detM.IsZero)
        {
            if (mu1.Abs().CompareTo(mu2.Abs()) >= 0 && !mu1.IsZero)
                mu2 = BigFloat.Div(detM, mu1, precBits);
            else if (!mu2.IsZero)
                mu1 = BigFloat.Div(detM, mu2, precBits);
        }

        // Handle double root (rDisc == 0)
        if (rDisc.IsZero)
        {
            if (!strictSym && (!rm01.IsZero || !rm10.IsZero || rm00 != rm11))
                return new(false, "UncertifiedSpectrum", "DefectiveDoubleRoot2x2", null, null, null, []);
            ExactRational muExact = rTr / ExactRational.FromInt64(2);
            if (muExact.IsZero)
            {
                var eye = new double[,] { { 1, 0 }, { 0, 1 } };
                var c = new DenseVerificationMath.CertifiedComponentInternal(
                    -1, 2, "inf", 0, 0, new ExactInterval(ExactRational.Zero, ExactRational.Zero), double.PositiveInfinity, 0);
                return new(true, "Certified", "Exact2x2DoubleZero", [double.PositiveInfinity, double.PositiveInfinity], eye, eye, [c]);
            }
            ExactRational lamExact = muExact.Reciprocal().ScaleByPowerOfTwo(expShift);
            string kind = lamExact < ExactRational.Zero ? "neg" : (lamExact <= ExactRational.FloorThreshold ? "floor" : "pos");
            double lamD = lamExact.ToDoubleNearest();
            var eye2 = new double[,] { { 1, 0 }, { 0, 1 } };
            var comp = new DenseVerificationMath.CertifiedComponentInternal(
                -1, 2, kind, muExact.ToDoubleDown(), muExact.ToDoubleUp(), ExactInterval.FromPoint(lamExact), lamD, 0.0);
            return new(true, "Certified", "Exact2x2DoubleRoot", [lamD, lamD], eye2, eye2, [comp]);
        }

        // Distinct real roots! Compute exact 288-bit eigenvectors & certify via 288-bit Gershgorin!
        (BigFloat v11, BigFloat v21) = EigVec2x2(m00, m01, m10, m11, mu1, precBits);
        (BigFloat v12, BigFloat v22) = EigVec2x2(m00, m01, m10, m11, mu2, precBits);
        var vf = new BigFloat[,] { { v11, v12 }, { v21, v22 } };
        var kf = Lift(kBlk);
        var gf = Lift(gBlk);
        var kv = MatMulBf(kf, vf, precBits, DateTime.MaxValue, CancellationToken.None)!;
        var kvInv = InvertMatrixBf(kv, precBits, DateTime.MaxValue, CancellationToken.None);
        if (kvInv is null)
            return new(false, "UncertifiedSpectrum", "Degenerate2x2Eigenvectors", null, null, null, []);
        // U^T = (K V)^-1 => U = ((K V)^-1)^T so U^T K V = I exactly!
        var uf = new BigFloat[,] { { kvInv[0, 0], kvInv[1, 0] }, { kvInv[0, 1], kvInv[1, 1] } };
        var aMat = MatMulTransABf(uf, kv, precBits, DateTime.MaxValue, CancellationToken.None)!;
        var gv = MatMulBf(gf, vf, precBits, DateTime.MaxValue, CancellationToken.None)!;
        var bMat = MatMulTransABf(uf, gv, precBits, DateTime.MaxValue, CancellationToken.None)!;
        return CertifyGershgorinFrom288(aMat, bMat, uf, vf, kf, gf, strictSym, provenNullity, expShift, precBits);
    }

    private static (BigFloat V1, BigFloat V2) EigVec2x2(
        BigFloat m00, BigFloat m01, BigFloat m10, BigFloat m11, BigFloat lam, int precBits)
    {
        BigFloat a = BigFloat.Sub(m00, lam, precBits);
        BigFloat b = m01;
        BigFloat c = m10;
        BigFloat d = BigFloat.Sub(m11, lam, precBits);

        BigFloat n1 = BigFloat.Add(a.Abs(), b.Abs(), precBits);
        BigFloat n2 = BigFloat.Add(c.Abs(), d.Abs(), precBits);
        BigFloat v1, v2;
        if (n1.CompareTo(n2) >= 0)
        {
            if (n1.IsZero) return (BigFloat.One, BigFloat.Zero);
            v1 = b.Negate();
            v2 = a;
        }
        else
        {
            v1 = d.Negate();
            v2 = c;
        }
        BigFloat norm = BigFloat.Sqrt(BigFloat.Add(BigFloat.Mul(v1, v1, precBits), BigFloat.Mul(v2, v2, precBits), precBits), precBits);
        if (norm.IsZero) return (BigFloat.One, BigFloat.Zero);
        return (BigFloat.Div(v1, norm, precBits), BigFloat.Div(v2, norm, precBits));
    }

    private static HighPrecisionBlockOutcome CertifyGershgorinFrom288(
        BigFloat[,] aMat,
        BigFloat[,] bMat,
        BigFloat[,] uf,
        BigFloat[,] vf,
        BigFloat[,] kf,
        BigFloat[,] gf,
        bool strictSym,
        int provenNullity,
        int expShift,
        int precBits)
    {
        int n = aMat.GetLength(0);
        // Conservative roundoff factor for precBits BigFloat triple product: 16 * n^2 * 2^-(precBits - 8)
        double uGuard = Math.ScaleB(16.0 * n * n, -(precBits - 8));

        // Estimate |||U^T| |K| |V||| and |||U^T| |G| |V||| in double upper bounds for rigorous error radius
        var uAbs = AbsToDouble(uf);
        var vAbs = AbsToDouble(vf);
        var kAbs = AbsToDouble(kf);
        var gAbs = AbsToDouble(gf);
        double[,] pK = DenseVerificationMath.MatMul(uAbs, DenseVerificationMath.MatMul(kAbs, vAbs));
        double[,] pG = DenseVerificationMath.MatMul(uAbs, DenseVerificationMath.MatMul(gAbs, vAbs));

        double thetaASq = 0.0;
        var rowNormA = new double[n];
        for (int i = 0; i < n; i++)
        {
            double rSq = 0.0;
            for (int j = 0; j < n; j++)
            {
                BigFloat diff = i == j ? BigFloat.Sub(aMat[i, j], BigFloat.One, precBits) : aMat[i, j];
                double d = diff.MagnitudeUpperDouble() + uGuard * pK[i, j];
                if (!double.IsFinite(d))
                    return new(false, "UncertifiedSpectrum", "NonFiniteTier3ABound", null, null, null, []);
                thetaASq += d * d;
                rSq += d * d;
            }
            rowNormA[i] = Math.Sqrt(rSq);
        }
        double thetaA = Math.Sqrt(thetaASq);
        if (!(thetaA < 0.25))
            return new(false, "UncertifiedSpectrum", $"Tier3ThetaATooLarge({thetaA:E2})", null, null, null, []);

        var bColNorm = new double[n];
        for (int j = 0; j < n; j++)
        {
            double s = 0.0;
            for (int i = 0; i < n; i++)
            {
                double ub = bMat[i, j].MagnitudeUpperDouble() + uGuard * pG[i, j];
                s += ub * ub;
            }
            bColNorm[j] = Math.Sqrt(s);
        }

        // Compute rigorous 288-bit Gershgorin radii (with ScaledRow and Row similarities)
        var diagBf = new BigFloat[n];
        for (int i = 0; i < n; i++) diagBf[i] = bMat[i, i];

        // Use BigFloat outward bounds so tiny mu (~10^-25) and tiny separations (~10^-15) keep full 288-bit resolution!
        var offBounds = new double[n, n];
        var diagErr = new double[n];
        for (int i = 0; i < n; i++)
        {
            double rFactor = rowNormA[i] / (1.0 - thetaA);
            for (int j = 0; j < n; j++)
            {
                double eM = uGuard * pG[i, j] + rFactor * bColNorm[j];
                if (i == j) diagErr[i] = eM;
                else offBounds[i, j] = bMat[i, j].MagnitudeUpperDouble() + eM;
            }
        }

        // Try all 4 valid global similarities:
        //   0: ScaledRow D*M*D^-1 (entry M_ij * d_i / d_j, shrinks tiny-mu row radii!)
        //   1: ScaledCol D^-1*M*D col sum (entry M_ji * d_i / d_j)
        //   2: UnscaledRow
        //   3: UnscaledCol
        string[] modeNames = ["ScaledRow", "ScaledCol", "Row", "Col"];
        for (int modeIdx = 0; modeIdx < 4; modeIdx++)
        {
            bool scaled = modeIdx < 2;
            bool byCol = (modeIdx == 1 || modeIdx == 3);
            var dSc = new double[n];
            for (int i = 0; i < n; i++)
            {
                double mag = Math.Abs(diagBf[i].ToDouble());
                dSc[i] = (scaled && mag > 1e-300) ? mag : 1.0;
            }

            var exactMuIvs = new (ExactRational Lo, ExactRational Hi, int Idx)[n];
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
                rad = rad * (1.0 + 16.0 * n * DenseVerificationMath.UnitRoundoff) + Math.ScaleB(1.0, -250);
                if (!double.IsFinite(rad)) { okRad = false; break; }
                ExactRational center = diagBf[i].ToExactRational();
                ExactRational rRat = ExactRational.FromDoubleExact(Math.BitIncrement(rad));
                exactMuIvs[i] = (center - rRat, center + rRat, i);
            }
            if (!okRad) continue;

            Array.Sort(exactMuIvs, (x, y) => x.Lo.CompareTo(y.Lo));
            var merged = new List<(ExactRational Lo, ExactRational Hi, List<int> Members)>();
            int idx = 0;
            while (idx < n)
            {
                ExactRational lo = exactMuIvs[idx].Lo, hi = exactMuIvs[idx].Hi;
                var mem = new List<int> { exactMuIvs[idx].Idx };
                int k = idx + 1;
                while (k < n && exactMuIvs[k].Lo <= hi)
                {
                    if (exactMuIvs[k].Hi > hi) hi = exactMuIvs[k].Hi;
                    mem.Add(exactMuIvs[k].Idx);
                    k++;
                }
                merged.Add((lo, hi, mem));
                idx = k;
            }

            var comps = new List<DenseVerificationMath.CertifiedComponentInternal>();
            var lambdas = new double[n];
            bool modeOk = true;
            int zeroCount = 0;

            foreach (var (cLo, cHi, mem) in merged)
            {
                bool hasZero = cLo <= ExactRational.Zero && cHi >= ExactRational.Zero;
                if (hasZero)
                {
                    zeroCount += mem.Count;
                    if (provenNullity == 0 || mem.Count != provenNullity)
                    {
                        modeOk = false;
                        break;
                    }
                    foreach (int mIdx in mem) lambdas[mIdx] = double.PositiveInfinity;
                    comps.Add(new(-1, mem.Count, "inf", 0.0, 0.0,
                        new ExactInterval(ExactRational.Zero, ExactRational.Zero), double.PositiveInfinity, 0.0));
                    continue;
                }

                if (!strictSym && mem.Count > 1)
                {
                    modeOk = false;
                    break;
                }

                var muIv = new ExactInterval(cLo, cHi);
                var lamIv = ExactInterval.ReciprocalScaled(muIv, expShift);
                double lamLo = lamIv.Lo.ToDoubleDown();
                double lamHi = lamIv.Hi.ToDoubleUp();
                if (!double.IsFinite(lamLo) || !double.IsFinite(lamHi) || lamLo == 0.0 || lamHi == 0.0)
                {
                    modeOk = false;
                    break;
                }

                string kind;
                if (lamIv.Hi < ExactRational.Zero) kind = "neg";
                else if (lamIv.Lo > ExactRational.FloorThreshold) kind = "pos";
                else if (lamIv.Lo >= ExactRational.Zero && lamIv.Hi <= ExactRational.FloorThreshold) kind = "floor";
                else { modeOk = false; break; }

                double lamMid = 0.5 * (lamLo + lamHi);
                double minAbs = Math.Min(Math.Abs(lamLo), Math.Abs(lamHi));
                double rel = minAbs > 0.0 ? 0.5 * Math.Abs(lamHi - lamLo) / minAbs : double.PositiveInfinity;
                if (rel > DenseVerificationMath.RelativeBoundTolerance)
                {
                    modeOk = false;
                    break;
                }

                foreach (int mIdx in mem)
                {
                    ExactRational muCenter = diagBf[mIdx].ToExactRational();
                    lambdas[mIdx] = muCenter.IsZero ? lamMid : muCenter.Reciprocal().ScaleByPowerOfTwo(expShift).ToDoubleNearest();
                }

                comps.Add(new(-1, mem.Count, kind, cLo.ToDoubleDown(), cHi.ToDoubleUp(), lamIv, lamMid, rel));
            }

            if (modeOk && zeroCount == provenNullity)
            {
                double[,] vOut = ToDoubleMatrix(vf);
                double[,] uOut = ToDoubleMatrix(uf);
                return new(true, "Certified", $"CertifiedTier3Ball{precBits}({modeNames[modeIdx]})",
                    lambdas, uOut, vOut, comps);
            }
        }

        return new(false, "UncertifiedSpectrum", "Tier3GershgorinNotSeparated", null, null, null, []);
    }

    private static HighPrecisionBlockOutcome AbortOutcome(CancellationToken ct) =>
        ct.IsCancellationRequested
            ? new(false, "Cancelled", "CancelledInTier3", null, null, null, [])
            : new(false, "Timeout", "TimeoutInTier3", null, null, null, []);

    private static BigFloat[,] Lift(double[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new BigFloat[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = BigFloat.FromDouble(m[i, j]);
        return res;
    }

    private static double[,] ToDoubleMatrix(BigFloat[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new double[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = m[i, j].ToDouble();
        return res;
    }

    private static double[,] AbsToDouble(BigFloat[,] m)
    {
        int r = m.GetLength(0), c = m.GetLength(1);
        var res = new double[r, c];
        for (int i = 0; i < r; i++)
            for (int j = 0; j < c; j++)
                res[i, j] = m[i, j].MagnitudeUpperDouble();
        return res;
    }

    private static BigFloat[,]? MatMulBf(BigFloat[,] a, BigFloat[,] b, int precBits, DateTime deadlineUtc, CancellationToken ct)
    {
        int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(1);
        var c = new BigFloat[m, n];
        for (int i = 0; i < m; i++)
        {
            if ((i & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            for (int p = 0; p < k; p++)
            {
                BigFloat aip = a[i, p];
                if (aip.IsZero) continue;
                for (int j = 0; j < n; j++)
                {
                    BigFloat bpj = b[p, j];
                    if (bpj.IsZero) continue;
                    c[i, j] = BigFloat.Add(c[i, j], BigFloat.Mul(aip, bpj, precBits), precBits);
                }
            }
        }
        return c;
    }

    private static BigFloat[,]? MatMulTransABf(BigFloat[,] a, BigFloat[,] b, int precBits, DateTime deadlineUtc, CancellationToken ct)
    {
        int k = a.GetLength(0), m = a.GetLength(1), n = b.GetLength(1);
        var c = new BigFloat[m, n];
        for (int p = 0; p < k; p++)
        {
            if ((p & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            for (int i = 0; i < m; i++)
            {
                BigFloat api = a[p, i];
                if (api.IsZero) continue;
                for (int j = 0; j < n; j++)
                {
                    BigFloat bpj = b[p, j];
                    if (bpj.IsZero) continue;
                    c[i, j] = BigFloat.Add(c[i, j], BigFloat.Mul(api, bpj, precBits), precBits);
                }
            }
        }
        return c;
    }

    private static BigFloat[,]? MatMulTransBBf(BigFloat[,] a, BigFloat[,] b, int precBits, DateTime deadlineUtc, CancellationToken ct)
    {
        int m = a.GetLength(0), k = a.GetLength(1), n = b.GetLength(0);
        var c = new BigFloat[m, n];
        for (int i = 0; i < m; i++)
        {
            if ((i & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            for (int j = 0; j < n; j++)
            {
                BigFloat s = BigFloat.Zero;
                for (int p = 0; p < k; p++)
                {
                    BigFloat aip = a[i, p], bjp = b[j, p];
                    if (aip.IsZero || bjp.IsZero) continue;
                    s = BigFloat.Add(s, BigFloat.Mul(aip, bjp, precBits), precBits);
                }
                c[i, j] = s;
            }
        }
        return c;
    }

    private static BigFloat[,]? SolveMatrixBf(BigFloat[,] aIn, BigFloat[,] bIn, int precBits, DateTime deadlineUtc, CancellationToken ct)
    {
        int n = aIn.GetLength(0), nrhs = bIn.GetLength(1);
        var a = (BigFloat[,])aIn.Clone();
        var b = (BigFloat[,])bIn.Clone();

        for (int k = 0; k < n; k++)
        {
            if ((k & 7) == 0 && (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc)) return null;
            int piv = k;
            BigFloat maxA = a[k, k].Abs();
            for (int i = k + 1; i < n; i++)
            {
                BigFloat v = a[i, k].Abs();
                if (v.CompareTo(maxA) > 0) { maxA = v; piv = i; }
            }
            if (maxA.IsZero) return null;
            if (piv != k)
            {
                for (int j = k; j < n; j++) (a[k, j], a[piv, j]) = (a[piv, j], a[k, j]);
                for (int j = 0; j < nrhs; j++) (b[k, j], b[piv, j]) = (b[piv, j], b[k, j]);
            }
            BigFloat akk = a[k, k];
            for (int i = k + 1; i < n; i++)
            {
                if (a[i, k].IsZero) continue;
                BigFloat fac = BigFloat.Div(a[i, k], akk, precBits);
                a[i, k] = BigFloat.Zero;
                for (int j = k + 1; j < n; j++)
                    if (!a[k, j].IsZero) a[i, j] = BigFloat.Sub(a[i, j], BigFloat.Mul(fac, a[k, j], precBits), precBits);
                for (int j = 0; j < nrhs; j++)
                    if (!b[k, j].IsZero) b[i, j] = BigFloat.Sub(b[i, j], BigFloat.Mul(fac, b[k, j], precBits), precBits);
            }
        }

        var x = new BigFloat[n, nrhs];
        for (int i = n - 1; i >= 0; i--)
        {
            BigFloat aii = a[i, i];
            for (int j = 0; j < nrhs; j++)
            {
                BigFloat s = b[i, j];
                for (int k = i + 1; k < n; k++)
                    if (!a[i, k].IsZero && !x[k, j].IsZero)
                        s = BigFloat.Sub(s, BigFloat.Mul(a[i, k], x[k, j], precBits), precBits);
                x[i, j] = BigFloat.Div(s, aii, precBits);
            }
        }
        return x;
    }

    private static BigFloat[,]? InvertMatrixBf(BigFloat[,] aIn, int precBits, DateTime deadlineUtc, CancellationToken ct)
    {
        int n = aIn.GetLength(0);
        var eye = new BigFloat[n, n];
        for (int i = 0; i < n; i++) eye[i, i] = BigFloat.One;
        return SolveMatrixBf(aIn, eye, precBits, deadlineUtc, ct);
    }
}
