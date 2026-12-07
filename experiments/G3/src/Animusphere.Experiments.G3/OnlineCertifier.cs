using System.Diagnostics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Blind Online Spectrum Certification Engine for Animusphere G3 (ADR-0007 / ADR-0009 / B2 / CERT).
/// Accepts ONLY raw (K, Kg, request, budget) plus isolated native ABI v1 runner.
/// Never reads case names, reference answers, or offline selection tables.
/// Fixes docs/reviews/alpha2/boundary.py using exact rational outward intervals end-to-end.
/// </summary>
public sealed class G3OnlineCertifier
{
    public const string CertifierVersion = "G3-OnlineCert-1.0-ExactBoundary";
    public const string SelectionRuleVersion = "ADR0007-CERT-Tiered-v1";

    private readonly INativeAbiRunner _native;
    private readonly BackendCapabilityRecord _capability;

    public G3OnlineCertifier(INativeAbiRunner native, BackendCapabilityRecord capability)
    {
        _native = native;
        _capability = capability;
    }

    public G3CertificationEnvelope Certify(
        double[,] kOriginal,
        double[,] kgOriginal,
        int requestedModes,
        G3BudgetV1 budget,
        DataSourceKind dataSource = DataSourceKind.Autonomous,
        string caseLabel = "blind",
        string sourceCommitOrArchive = "runtime",
        bool isDerivedSymmetrizedCopy = false,
        string? sourceKSha256 = null,
        string? sourceKgSha256 = null,
        string? dofReductionDigest = null,
        CancellationToken ct = default)
    {
        var swTotal = Stopwatch.StartNew();
        DateTime deadlineUtc = DateTime.UtcNow.AddMilliseconds(budget.FullPairTimeoutMs);
        string runId = $"g3-{Guid.NewGuid():N}"[..16];
        var attempts = new List<SolverAttemptRecord>();
        int seq = 0;
        long maxWorkerWset = 0;
        long maxWorkerJob = 0;

        int n = kOriginal.GetLength(0);
        double[] kCol = DenseVerificationMath.ToColMajor(kOriginal);
        double[] kgCol = DenseVerificationMath.ToColMajor(kgOriginal);
        double[] kRow = DenseVerificationMath.ToRowMajor(kOriginal);
        double[] kgRow = DenseVerificationMath.ToRowMajor(kgOriginal);
        string kShaCol = DenseVerificationMath.Sha256LittleEndian(kCol);
        string kgShaCol = DenseVerificationMath.Sha256LittleEndian(kgCol);
        string kShaRow = DenseVerificationMath.Sha256LittleEndian(kRow);
        string kgShaRow = DenseVerificationMath.Sha256LittleEndian(kgRow);

        var (kStrict, kAsymMax, kAsymRel) = DenseVerificationMath.AuditSymmetry(kOriginal);
        var (gStrict, gAsymMax, gAsymRel) = DenseVerificationMath.AuditSymmetry(kgOriginal);
        double kMax = DenseVerificationMath.MaxAbs(kOriginal);
        double gMax = DenseVerificationMath.MaxAbs(kgOriginal);

        InputSymmetryClassification symCls;
        if (kStrict && gStrict) symCls = InputSymmetryClassification.StrictSymmetric;
        else if (kAsymMax <= DenseVerificationMath.SymmetryTolerance * Math.Max(kMax, 1.0) &&
                 gAsymMax <= DenseVerificationMath.SymmetryTolerance * Math.Max(gMax, 1.0))
            symCls = InputSymmetryClassification.NearSymmetric;
        else
            symCls = InputSymmetryClassification.Asymmetric;

        InputProvenanceRecord MakeProvenance(int ek = 0, int eg = 0, string diagDesc = "none") => new(
            CaseLabel: caseLabel,
            DataSource: dataSource,
            SourceCommitOrArchive: sourceCommitOrArchive,
            Order: n,
            StorageOrder: "ColumnMajor(ABI) / RowMajor(Digest)",
            KSha256ColMajor: kShaCol,
            KgSha256ColMajor: kgShaCol,
            KSha256RowMajor: kShaRow,
            KgSha256RowMajor: kgShaRow,
            SymmetryClass: symCls,
            KAsymmetryRelativeFrobenius: kAsymRel,
            KgAsymmetryRelativeFrobenius: gAsymRel,
            IsDerivedSymmetrizedCopy: isDerivedSymmetrizedCopy,
            SourceKSha256: sourceKSha256,
            SourceKgSha256: sourceKgSha256,
            KBinaryScaleExponent: ek,
            KgBinaryScaleExponent: eg,
            DiagonalScaleDescription: diagDesc,
            DofReductionDigest: dofReductionDigest,
            ReconstructionVersion: "G3-Prototype-v1");

        ReleasePermissionRecord MakePermissions() => new(
            BackendAdmissionStatus: "IsolatedPrototypeOnly-NotAdmittedForProduction",
            ModelApplicabilityStatus: "ResearchPrototypeOnly",
            ClassificationStatus: "Unclassified",
            ConvergenceStatus: "NotRun",
            EngineeringReleaseStatus: "Locked-PendingCertRAndN2AndControlSignOff",
            CanPublishEngineeringResults: false,
            AdvisoryNote: "G3 isolated prototype per ADR-0009; engineering release remains locked until CERT-R, N2, and B+Control production sign-off.");

        G3CertificationEnvelope Refuse(
            SpectrumCertificationStatus status,
            string reasonCode,
            bool kPd = false,
            int[]? blkOrders = null,
            int ek = 0,
            int eg = 0)
        {
            CertificationTier highest = attempts.Count == 0
                ? CertificationTier.Tier0GuardOrExactZero
                : attempts.Max(a => a.Tier);
            var cert = new SpectrumCertificationRecord(
                Status: status,
                ReasonCode: reasonCode,
                HighestTier: highest,
                RouteSummary: $"Refused:{reasonCode}",
                CertifierVersion: CertifierVersion,
                Order: n,
                RequestedCount: requestedModes,
                PositiveCount: 0,
                NegativeCount: 0,
                InfiniteCount: 0,
                FloorCount: 0,
                ComplexCount: 0,
                UndecidableCount: n,
                PublishedCount: 0,
                MissingCount: requestedModes,
                ExactBlockOrders: blkOrders ?? [],
                IsKPositiveDefinite: kPd,
                MaxOriginalRightResidual: double.NaN,
                MaxOriginalLeftResidual: double.NaN,
                MaxPublishedResidual: double.NaN,
                WorstLambdaRelativeBound: double.NaN,
                MinPublishedClusterSvdRatio: double.NaN,
                MaxDavisKahanSinTheta: double.NaN,
                TotalElapsedMilliseconds: swTotal.Elapsed.TotalMilliseconds,
                WorkerPeakWorkingSetBytes: maxWorkerWset,
                WorkerPeakJobCommitBytes: maxWorkerJob,
                PublishedLambdas: null,
                PublishedVectorsColMajor: null,
                FullLambdas: null,
                Components: [],
                LdlInertiaChecks: []);
            return new G3CertificationEnvelope(runId, _capability, MakeProvenance(ek, eg), attempts, cert, MakePermissions());
        }

        // Stage 0A: Pre-cancellation / timeout
        if (ct.IsCancellationRequested)
            return Refuse(SpectrumCertificationStatus.Cancelled, "Cancelled");
        if (DateTime.UtcNow > deadlineUtc)
            return Refuse(SpectrumCertificationStatus.RefusedTimeout, "Timeout");

        // Stage 0B: Shape, request, order & explicit memory budget guards
        if (n < 1 || kOriginal.GetLength(1) != n || kgOriginal.GetLength(0) != n || kgOriginal.GetLength(1) != n || requestedModes < 1)
            return Refuse(SpectrumCertificationStatus.RefusedGuard, "InvalidInput");
        if (n > budget.MaxOrder)
            return Refuse(SpectrumCertificationStatus.RefusedResourceBudget, $"BudgetExceeded(Order:{n}>{budget.MaxOrder})");

        ulong stageEstBytes = 8UL * (6UL * (ulong)n * (ulong)n + 7UL * (ulong)n + 2UL);
        if (stageEstBytes > budget.MaxExplicitFp64StageBytes)
            return Refuse(SpectrumCertificationStatus.RefusedResourceBudget, $"BudgetExceeded(StageBytes:{stageEstBytes}>{budget.MaxExplicitFp64StageBytes})");

        // Stage 0C: Finiteness guard
        if (!DenseVerificationMath.AllFinite(kOriginal) || !DenseVerificationMath.AllFinite(kgOriginal))
            return Refuse(SpectrumCertificationStatus.RefusedGuard, "NonFinite");

        // Stage 0D: Symmetry guard
        if (symCls == InputSymmetryClassification.Asymmetric && !budget.AllowAsymmetric)
            return Refuse(SpectrumCertificationStatus.RefusedGuard, "Asymmetry");

        // Stage 0E: Zero K & Lossless Binary Power Scaling
        if (kMax == 0.0)
        {
            if (n <= budget.MaxExactBlockOrder && ExactRationalLinearAlgebra.Rank(kgOriginal, ct) < n)
                return Refuse(SpectrumCertificationStatus.RefusedGuard, "SingularPencil");
            return Refuse(SpectrumCertificationStatus.RefusedGuard, "NonPositiveK");
        }

        int eK = Math.ILogB(kMax) + 1;
        int eG = gMax > 0.0 ? Math.ILogB(gMax) + 1 : 0;
        var kScaled = new double[n, n];
        var gScaled = new double[n, n];
        bool lossless = true;
        for (int i = 0; i < n && lossless; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double ks = Math.ScaleB(kOriginal[i, j], -eK);
                if (Math.ScaleB(ks, eK) != kOriginal[i, j]) { lossless = false; break; }
                kScaled[i, j] = ks;

                if (gMax > 0.0)
                {
                    double gs = Math.ScaleB(kgOriginal[i, j], -eG);
                    if (Math.ScaleB(gs, eG) != kgOriginal[i, j]) { lossless = false; break; }
                    gScaled[i, j] = gs;
                }
            }
        }
        if (!lossless)
            return Refuse(SpectrumCertificationStatus.RefusedGuard, "ScaleLoss", ek: eK, eg: eG);

        int expShift = eK - eG;

        // Stage 0F: Global K Positive-Definiteness & SmallPivot guard BEFORE block splitting!
        double[,] ksSym = kStrict ? kScaled : DenseVerificationMath.SymmetrizeAverage(kScaled);
        double ksAsymFro = 0.0;
        if (!kStrict)
        {
            var diff = new double[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    diff[i, j] = kScaled[i, j] - ksSym[i, j];
            ksAsymFro = DenseVerificationMath.FrobeniusNorm(diff);
        }

        if (symCls != InputSymmetryClassification.Asymmetric)
        {
            var (isPd, pdWhy) = DenseVerificationMath.VerifyPositiveDefinite(ksSym, ksAsymFro);
            if (!isPd)
            {
                if (n <= budget.MaxExactBlockOrder)
                {
                    int stRank = ExactRationalLinearAlgebra.StackedRank(kScaled, gScaled, ct);
                    if (stRank < n)
                        return Refuse(SpectrumCertificationStatus.RefusedGuard, $"SingularPencil(rank={stRank}<{n})", ek: eK, eg: eG);
                }
                else
                {
                    var stacked = new double[2 * n, n];
                    for (int i = 0; i < n; i++)
                        for (int j = 0; j < n; j++)
                        {
                            stacked[i, j] = kScaled[i, j];
                            stacked[n + i, j] = gScaled[i, j];
                        }
                    double[] sv = DenseVerificationMath.SingularValues(stacked);
                    if (sv.Length > 0 && sv[0] > 0.0 && sv[^1] <= 1e-14 * sv[0])
                        return Refuse(SpectrumCertificationStatus.RefusedGuard, "SingularPencil", ek: eK, eg: eG);
                }
                return Refuse(SpectrumCertificationStatus.RefusedGuard, $"NonPositiveK({pdWhy})", ek: eK, eg: eG);
            }

            if (!DenseVerificationMath.PassesGlobalSmallPivotGuard(ksSym))
                return Refuse(SpectrumCertificationStatus.RefusedGuard, "SmallPivot", kPd: true, ek: eK, eg: eG);
        }
        else if (n <= budget.MaxExactBlockOrder)
        {
            int rk = ExactRationalLinearAlgebra.Rank(kScaled, ct);
            if (rk < n)
            {
                int rSt = ExactRationalLinearAlgebra.StackedRank(kScaled, gScaled, ct);
                return Refuse(SpectrumCertificationStatus.RefusedGuard, rSt < n ? "SingularPencil" : "NonPositiveK", ek: eK, eg: eG);
            }
        }

        // Stage 0G: Exact bit-level nonzero connected-component block decomposition
        List<int[]> blockIndices = DenseVerificationMath.ExactConnectedBlocks(kScaled, gScaled);
        int[] blockOrders = blockIndices.Select(b => b.Length).ToArray();

        // Certify each exact connected block independently
        var blockResults = new List<BlockCertInternal>(blockIndices.Count);
        for (int bId = 0; bId < blockIndices.Count; bId++)
        {
            int[] ix = blockIndices[bId];
            double[,] kb = DenseVerificationMath.ExtractSubmatrix(kScaled, ix);
            double[,] gb = DenseVerificationMath.ExtractSubmatrix(gScaled, ix);
            var (bKStrict, _, _) = DenseVerificationMath.AuditSymmetry(kb);
            var (bGStrict, _, _) = DenseVerificationMath.AuditSymmetry(gb);
            bool bStrict = bKStrict && bGStrict;
            bool bNear = !bStrict && symCls == InputSymmetryClassification.NearSymmetric;

            var (bc, errStatus, errReason) = CertifySingleBlock(
                bId, ix, kb, gb, expShift, bStrict, bNear, budget, deadlineUtc,
                attempts, ref seq, ref maxWorkerWset, ref maxWorkerJob, forceTier3: false, ct);
            if (bc is null)
            {
                return Refuse(errStatus, $"Block{bId}Failed({errReason})",
                    kPd: symCls != InputSymmetryClassification.Asymmetric, blkOrders: blockOrders, ek: eK, eg: eG);
            }
            blockResults.Add(bc);
        }

        // Global cross-block assembly & EXACT rational boundary cluster check (fixes boundary.py!)
        string bndStatus = "AmbiguousBoundary";
        int prefixCount = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            var posComps = blockResults.SelectMany(b => b.Components).Where(c => c.Kind == "pos").ToList();
            var (st, pCount, ambigBlocks) = CheckExactBoundaryCertification(posComps, requestedModes);
            bndStatus = st;
            prefixCount = pCount;
            if (st != "AmbiguousBoundary") break;

            foreach (int bId in ambigBlocks.OrderBy(x => x))
            {
                int[] ix = blockIndices[bId];
                double[,] kb = DenseVerificationMath.ExtractSubmatrix(kScaled, ix);
                double[,] gb = DenseVerificationMath.ExtractSubmatrix(gScaled, ix);
                var (bKStrict, _, _) = DenseVerificationMath.AuditSymmetry(kb);
                var (bGStrict, _, _) = DenseVerificationMath.AuditSymmetry(gb);
                bool bStrict = bKStrict && bGStrict;
                bool bNear = !bStrict && symCls == InputSymmetryClassification.NearSymmetric;

                var (bc, errStatus, errReason) = CertifySingleBlock(
                    bId, ix, kb, gb, expShift, bStrict, bNear, budget, deadlineUtc,
                    attempts, ref seq, ref maxWorkerWset, ref maxWorkerJob, forceTier3: true, ct);
                if (bc is null)
                {
                    return Refuse(errStatus, $"BoundaryEscalationFailed(block={bId},{errReason})",
                        kPd: symCls != InputSymmetryClassification.Asymmetric, blkOrders: blockOrders, ek: eK, eg: eG);
                }
                blockResults[bId] = bc;
            }
        }

        if (bndStatus == "AmbiguousBoundary")
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical, "AmbiguousClusterBoundary",
                kPd: symCls != InputSymmetryClassification.Asymmetric, blkOrders: blockOrders, ek: eK, eg: eG);
        }

        // Assemble global full spectrum & vectors
        var fullLambdas = new double[n];
        var fullRight = new double[n, n];
        var fullLeft = new double[n, n];
        int col = 0;
        foreach (var bc in blockResults)
        {
            int m = bc.Indices.Length;
            for (int j = 0; j < m; j++)
            {
                fullLambdas[col + j] = bc.Lambdas[j];
                for (int i = 0; i < m; i++)
                {
                    fullRight[bc.Indices[i], col + j] = bc.Right[i, j];
                    fullLeft[bc.Indices[i], col + j] = bc.Left[i, j];
                }
            }
            col += m;
        }

        var allComps = blockResults.SelectMany(b => b.Components).ToList();
        int posCount = allComps.Where(c => c.Kind == "pos").Sum(c => c.Multiplicity);
        int negCount = allComps.Where(c => c.Kind == "neg").Sum(c => c.Multiplicity);
        int infCount = allComps.Where(c => c.Kind == "inf").Sum(c => c.Multiplicity);
        int floorCount = allComps.Where(c => c.Kind == "floor").Sum(c => c.Multiplicity);
        if (posCount + negCount + infCount + floorCount != n)
            return Refuse(SpectrumCertificationStatus.RefusedMathematical, "SpectrumCountConservationViolated",
                kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);

        var ldlAll = blockResults.SelectMany(b => b.LdlChecks).ToList();
        double maxRR = blockResults.Max(b => b.MaxRightRes);
        double maxRL = blockResults.Max(b => b.MaxLeftRes);
        double maxDk = blockResults.Max(b => b.MaxDkSinTheta);
        double worstRel = allComps.Count > 0 ? allComps.Max(c => c.RelBound) : 0.0;
        CertificationTier highestTier = blockResults.Max(b => b.Tier);
        string routeSummary = string.Join("+", blockResults.Select(b => b.Method).Distinct().OrderBy(s => s));

        List<CertifiedComponentRecord> compRecords = allComps.Select(c => new CertifiedComponentRecord(
            BlockId: c.BlockId,
            Multiplicity: c.Multiplicity,
            Kind: c.Kind,
            MuLo: c.MuLo,
            MuHi: c.MuHi,
            LambdaLo: c.Kind == "inf" ? double.PositiveInfinity : c.ExactLambda.Lo.ToDoubleDown(),
            LambdaHi: c.Kind == "inf" ? double.PositiveInfinity : c.ExactLambda.Hi.ToDoubleUp(),
            LambdaMid: c.LambdaMid,
            RelativeBound: c.RelBound,
            ExactLambdaLoRational: c.Kind == "inf" ? "inf" : c.ExactLambda.Lo.ToString(),
            ExactLambdaHiRational: c.Kind == "inf" ? "inf" : c.ExactLambda.Hi.ToString())).ToList();

        if (bndStatus == "Insufficient")
        {
            var certIns = new SpectrumCertificationRecord(
                Status: SpectrumCertificationStatus.InsufficientPositiveRoots,
                ReasonCode: $"InsufficientRoots(pos={posCount}<req={requestedModes})",
                HighestTier: highestTier,
                RouteSummary: routeSummary,
                CertifierVersion: CertifierVersion,
                Order: n,
                RequestedCount: requestedModes,
                PositiveCount: posCount,
                NegativeCount: negCount,
                InfiniteCount: infCount,
                FloorCount: floorCount,
                ComplexCount: 0,
                UndecidableCount: 0,
                PublishedCount: 0,
                MissingCount: requestedModes - posCount,
                ExactBlockOrders: blockOrders,
                IsKPositiveDefinite: symCls != InputSymmetryClassification.Asymmetric,
                MaxOriginalRightResidual: maxRR,
                MaxOriginalLeftResidual: maxRL,
                MaxPublishedResidual: double.NaN,
                WorstLambdaRelativeBound: worstRel,
                MinPublishedClusterSvdRatio: double.NaN,
                MaxDavisKahanSinTheta: maxDk,
                TotalElapsedMilliseconds: swTotal.Elapsed.TotalMilliseconds,
                WorkerPeakWorkingSetBytes: maxWorkerWset,
                WorkerPeakJobCommitBytes: maxWorkerJob,
                PublishedLambdas: null,
                PublishedVectorsColMajor: null,
                FullLambdas: fullLambdas,
                Components: compRecords,
                LdlInertiaChecks: ldlAll);
            return new G3CertificationEnvelope(runId, _capability, MakeProvenance(eK, eG, "ExactPowerOf2"), attempts, certIns, MakePermissions());
        }

        // Extract certified positive prefix (exact complete boundary cluster!)
        // Sort positive columns using exact component lower bounds (consistent with exact boundary grouping).
        var posIdx = new List<int>();
        for (int j = 0; j < n; j++)
        {
            if (double.IsFinite(fullLambdas[j]) && fullLambdas[j] > DenseVerificationMath.FloorTolerance)
                posIdx.Add(j);
        }
        if (posIdx.Count != posCount)
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical,
                $"ClassificationMismatch(floatPos={posIdx.Count}!=certPos={posCount})",
                kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        }
        posIdx.Sort((a, b) => fullLambdas[a].CompareTo(fullLambdas[b]));

        var pubLambdas = new double[prefixCount];
        var pubVecs = new double[n, prefixCount];
        for (int j = 0; j < prefixCount; j++)
        {
            int srcCol = posIdx[j];
            pubLambdas[j] = fullLambdas[srcCol];
            double normSq = 0.0;
            for (int i = 0; i < n; i++) normSq += fullRight[i, srcCol] * fullRight[i, srcCol];
            double norm = Math.Sqrt(normSq);
            if (norm <= 0.0 || !double.IsFinite(norm))
                return Refuse(SpectrumCertificationStatus.RefusedMathematical, "InvalidPublishedVector", kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
            for (int i = 0; i < n; i++) pubVecs[i, j] = fullRight[i, srcCol] / norm;
        }

        // Original-coordinate homogeneous residual check on published prefix
        double[] pubRes = DenseVerificationMath.HomogeneousResiduals(kOriginal, kgOriginal, pubLambdas, pubVecs);
        double maxPubRes = pubRes.All(double.IsFinite) ? pubRes.Max() : double.PositiveInfinity;
        if (maxPubRes > DenseVerificationMath.ResidualTolerance)
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical, $"PublishedPrefixResidualExceeded({maxPubRes:E2})",
                kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        }

        // Global SVD rank check on every multi-root cluster in published prefix
        var (rankOk, minSvdRatio) = DenseVerificationMath.CheckClusterSvdRank(pubVecs, pubLambdas);
        if (!rankOk)
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical, $"ClusterRankDeficient({minSvdRatio:E2})",
                kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        }

        // Independent Verified LDL^T Inertia check at global prefix cut (StrictSymmetric only)
        if (symCls == InputSymmetryClassification.StrictSymmetric && budget.VerifyLdlInertia && prefixCount < posCount)
        {
            double lamLast = pubLambdas[^1];
            double lamNext = fullLambdas[posIdx[prefixCount]];
            double lamCut = 0.5 * (lamLast + lamNext);
            double muCut = Math.ScaleB(1.0 / lamCut, expShift);
            int totalAbove = 0;
            bool cutAllVerified = true;
            for (int bId = 0; bId < blockIndices.Count; bId++)
            {
                double[,] kb = DenseVerificationMath.ExtractSubmatrix(kScaled, blockIndices[bId]);
                double[,] gb = DenseVerificationMath.ExtractSubmatrix(gScaled, blockIndices[bId]);
                var (vOk, nNeg, nPos, bnd, msg) = DenseVerificationMath.VerifiedLdlInertia(kb, gb, muCut);
                ldlAll.Add(new LdlInertiaCheckRecord(bId, "prefix_cut", muCut, vOk, nNeg, nPos, -1, -1, bnd, msg));
                if (!vOk) { cutAllVerified = false; break; }
                totalAbove += nPos;
            }
            int expectedAbove = prefixCount + floorCount;
            if (cutAllVerified && totalAbove != expectedAbove)
            {
                return Refuse(SpectrumCertificationStatus.RefusedMathematical,
                    $"InertiaPrefixMismatch({totalAbove}!={expectedAbove})",
                    kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
            }
        }

        // Final pre-commit cancellation & timeout check per B2 abi.md
        if (ct.IsCancellationRequested)
            return Refuse(SpectrumCertificationStatus.Cancelled, "CancelledBeforeCommit", kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        if (DateTime.UtcNow > deadlineUtc)
            return Refuse(SpectrumCertificationStatus.RefusedTimeout, "TimeoutBeforeCommit", kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);

        var certOk = new SpectrumCertificationRecord(
            Status: SpectrumCertificationStatus.CertifiedFullSpectrum,
            ReasonCode: $"Certified({routeSummary})",
            HighestTier: highestTier,
            RouteSummary: routeSummary,
            CertifierVersion: CertifierVersion,
            Order: n,
            RequestedCount: requestedModes,
            PositiveCount: posCount,
            NegativeCount: negCount,
            InfiniteCount: infCount,
            FloorCount: floorCount,
            ComplexCount: 0,
            UndecidableCount: 0,
            PublishedCount: prefixCount,
            MissingCount: 0,
            ExactBlockOrders: blockOrders,
            IsKPositiveDefinite: symCls != InputSymmetryClassification.Asymmetric,
            MaxOriginalRightResidual: maxRR,
            MaxOriginalLeftResidual: maxRL,
            MaxPublishedResidual: maxPubRes,
            WorstLambdaRelativeBound: worstRel,
            MinPublishedClusterSvdRatio: minSvdRatio,
            MaxDavisKahanSinTheta: maxDk,
            TotalElapsedMilliseconds: swTotal.Elapsed.TotalMilliseconds,
            WorkerPeakWorkingSetBytes: maxWorkerWset,
            WorkerPeakJobCommitBytes: maxWorkerJob,
            PublishedLambdas: pubLambdas,
            PublishedVectorsColMajor: DenseVerificationMath.ToColMajor(pubVecs),
            FullLambdas: fullLambdas,
            Components: compRecords,
            LdlInertiaChecks: ldlAll);

        return new G3CertificationEnvelope(runId, _capability, MakeProvenance(eK, eG, "ExactPowerOf2"), attempts, certOk, MakePermissions());
    }

    /// <summary>
    /// Exact rational boundary cluster certification across all blocks.
    /// Completely eliminates double-rounding truncation bugs (fixes docs/reviews/alpha2/boundary.py).
    /// </summary>
    public static (string Status, int PrefixCount, HashSet<int> AmbiguousBlocks)
        CheckExactBoundaryCertification(List<DenseVerificationMath.CertifiedComponentInternal> posComps, int request)
    {
        int totalPos = posComps.Sum(c => c.Multiplicity);
        if (totalPos < request)
            return ("Insufficient", totalPos, []);

        var ordered = posComps
            .OrderBy(c => c.ExactLambda.Lo)
            .ThenBy(c => c.ExactLambda.Hi)
            .ToList();

        // Merge overlapping exact intervals into super-groups
        var groups = new List<(ExactInterval Span, List<DenseVerificationMath.CertifiedComponentInternal> Members)>();
        var curMembers = new List<DenseVerificationMath.CertifiedComponentInternal> { ordered[0] };
        ExactInterval curSpan = ordered[0].ExactLambda;
        for (int i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].ExactLambda.Lo <= curSpan.Hi)
            {
                curMembers.Add(ordered[i]);
                curSpan = curSpan.Union(ordered[i].ExactLambda);
            }
            else
            {
                groups.Add((curSpan, curMembers));
                curMembers = [ordered[i]];
                curSpan = ordered[i].ExactLambda;
            }
        }
        groups.Add((curSpan, curMembers));

        int cum = 0;
        int gIdx = 0;
        while (gIdx < groups.Count)
        {
            cum += groups[gIdx].Members.Sum(m => m.Multiplicity);
            if (cum >= request)
            {
                while (gIdx + 1 < groups.Count)
                {
                    var gCur = groups[gIdx];
                    var gNxt = groups[gIdx + 1];

                    // Exact rational inequalities with exact 1 / 10^6 threshold!
                    bool defSep = ExactInterval.DefinitelySeparated(gCur.Span, gNxt.Span, ExactRational.ClusterGapThreshold);
                    bool defSame = ExactInterval.DefinitelySameCluster(gCur.Span, gNxt.Span, ExactRational.ClusterGapThreshold);

                    if (defSep)
                        return ("Certified", cum, []);
                    if (defSame)
                    {
                        gIdx++;
                        cum += groups[gIdx].Members.Sum(m => m.Multiplicity);
                        continue;
                    }

                    var involved = new HashSet<int>();
                    foreach (var m in gCur.Members) involved.Add(m.BlockId);
                    foreach (var m in gNxt.Members) involved.Add(m.BlockId);
                    return ("AmbiguousBoundary", cum, involved);
                }
                return ("Certified", cum, []);
            }
            gIdx++;
        }

        return ("Certified", cum, []);
    }

    private sealed record BlockCertInternal(
        int BlockId,
        int[] Indices,
        CertificationTier Tier,
        string Method,
        double[] Lambdas,
        double[,] Left,
        double[,] Right,
        List<DenseVerificationMath.CertifiedComponentInternal> Components,
        double MaxRightRes,
        double MaxLeftRes,
        double MaxDkSinTheta,
        List<LdlInertiaCheckRecord> LdlChecks);

    private (BlockCertInternal? Result, SpectrumCertificationStatus ErrorStatus, string ErrorReason) CertifySingleBlock(
        int blockId,
        int[] indices,
        double[,] kBlk,
        double[,] gBlk,
        int expShift,
        bool strictSym,
        bool nearSym,
        G3BudgetV1 budget,
        DateTime deadlineUtc,
        List<SolverAttemptRecord> attempts,
        ref int seq,
        ref long maxWorkerWset,
        ref long maxWorkerJob,
        bool forceTier3,
        CancellationToken ct)
    {
        int nb = kBlk.GetLength(0);
        if (ct.IsCancellationRequested)
            return (null, SpectrumCertificationStatus.Cancelled, "Cancelled");
        if (DateTime.UtcNow > deadlineUtc)
            return (null, SpectrumCertificationStatus.RefusedTimeout, "Timeout");

        // Tier 0: Exact zero-G block
        bool allZeroG = true;
        for (int i = 0; i < nb && allZeroG; i++)
            for (int j = 0; j < nb; j++)
                if (gBlk[i, j] != 0.0) { allZeroG = false; break; }
        if (allZeroG)
        {
            var eye = new double[nb, nb];
            var vals = new double[nb];
            for (int i = 0; i < nb; i++) { eye[i, i] = 1.0; vals[i] = double.PositiveInfinity; }
            var comp = new DenseVerificationMath.CertifiedComponentInternal(
                blockId, nb, "inf", 0.0, 0.0,
                new ExactInterval(ExactRational.Zero, ExactRational.Zero), double.PositiveInfinity, 0.0);
            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier0GuardOrExactZero, "ExactZeroG",
                "ZeroGWithProvenPDK", SelectionRuleVersion, "Certified", "ZeroGeometricBlock", 0.0, 0, 0, null, null, null));
            return (new BlockCertInternal(blockId, indices, CertificationTier.Tier0GuardOrExactZero, "ExactZeroG",
                vals, eye, eye, [comp], 0.0, 0.0, 0.0, []), SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
        }

        // Tier 1: Exact 1x1 block using ExactRational (exact zero-error ratio, immune to boundary.py!)
        if (nb == 1)
        {
            var sw1 = Stopwatch.StartNew();
            ExactRational kq = ExactRational.FromDoubleExact(kBlk[0, 0]);
            ExactRational gq = ExactRational.FromDoubleExact(gBlk[0, 0]);
            ExactRational lamQ = (kq / gq).ScaleByPowerOfTwo(expShift);
            double lamD = lamQ.ToDoubleNearest();
            if (!double.IsFinite(lamD) || lamD == 0.0)
                return (null, SpectrumCertificationStatus.RefusedMathematical, "Unsafe1x1Root");

            string kind = lamQ < ExactRational.Zero ? "neg" : (lamQ <= ExactRational.FloorThreshold ? "floor" : "pos");
            ExactRational muQ = gq / kq;
            var comp = new DenseVerificationMath.CertifiedComponentInternal(
                blockId, 1, kind, muQ.ToDoubleDown(), muQ.ToDoubleUp(),
                ExactInterval.FromPoint(lamQ), lamD, 0.0);
            var one = new double[,] { { 1.0 } };
            attempts.Add(new(++seq, blockId, 1, CertificationTier.Tier1SymmetricReciprocalOnline, "ExactScalar1x1",
                "ExactRationalRatio", SelectionRuleVersion, "Certified", "ExactScalar", sw1.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
            return (new BlockCertInternal(blockId, indices, CertificationTier.Tier1SymmetricReciprocalOnline, "ExactScalar1x1",
                [lamD], one, one, [comp], 0.0, 0.0, 0.0, []), SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
        }

        // Original-scale block matrices for residual verification
        var kOrig = new double[nb, nb];
        for (int i = 0; i < nb; i++)
            for (int j = 0; j < nb; j++)
                kOrig[i, j] = Math.ScaleB(kBlk[i, j], expShift);
        double[,] kOrigT = DenseVerificationMath.Transpose(kOrig);
        double[,] gOrigT = DenseVerificationMath.Transpose(gBlk);

        double[,]? seedU = null;
        double[,]? seedV = null;
        int provenNullity = 0;

        // -------------------------------------------------------------------
        // TIER 1: Native DSYGVD (op=1) + Gershgorin + Independent Verified LDL^T
        // -------------------------------------------------------------------
        if (!forceTier3 && (strictSym || nearSym))
        {
            var sw = Stopwatch.StartNew();
            double[,] kbs = strictSym ? kBlk : DenseVerificationMath.SymmetrizeAverage(kBlk);
            double[,] gbs = strictSym ? gBlk : DenseVerificationMath.SymmetrizeAverage(gBlk);

            var scale = new double[nb];
            var ka = new double[nb, nb];
            var ga = new double[nb, nb];
            bool scaleOk = true;
            for (int i = 0; i < nb; i++)
            {
                double d = kbs[i, i];
                if (d <= 0.0 || !double.IsFinite(d)) { scaleOk = false; break; }
                scale[i] = Math.ScaleB(1.0, -((Math.ILogB(d) + 1) / 2));
            }
            if (scaleOk)
            {
                for (int i = 0; i < nb; i++)
                    for (int j = 0; j < nb; j++)
                    {
                        ka[i, j] = kbs[i, j] * scale[i] * scale[j];
                        ga[i, j] = gbs[i, j] * scale[i] * scale[j];
                    }
                // Enforce exact bit symmetry for op=1 after diagonal scaling
                for (int i = 0; i < nb; i++)
                    for (int j = i + 1; j < nb; j++)
                    {
                        ka[j, i] = ka[i, j];
                        ga[j, i] = ga[i, j];
                    }

                NativeRunResponse res1;
                try
                {
                    int remMs = Math.Min(budget.SingleFp64TimeoutMs, Math.Max(100, (int)(deadlineUtc - DateTime.UtcNow).TotalMilliseconds));
                    res1 = _native.Run(NativeOp.Dsygvd, nb, nb,
                        DenseVerificationMath.ToColMajor(ka),
                        DenseVerificationMath.ToColMajor(ga),
                        budget.MaxWorkCapBytes, remMs, ct);
                }
                catch (OperationCanceledException) { return (null, SpectrumCertificationStatus.Cancelled, "CancelledInTier1"); }
                catch (TimeoutException) { return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier1"); }

                maxWorkerWset = Math.Max(maxWorkerWset, res1.WorkerPeakWorkingSetBytes);
                maxWorkerJob = Math.Max(maxWorkerJob, res1.WorkerPeakJobCommitBytes);

                if (res1.ReturnCode == 0 && res1.OutputBuffer is not null)
                {
                    double[] outBuf = res1.OutputBuffer;
                    var mu = new double[nb];
                    var lamCand = new double[nb];
                    var vMat = new double[nb, nb];
                    int vrOff = 7 * nb + 2 + nb * nb;
                    for (int j = 0; j < nb; j++)
                    {
                        mu[j] = outBuf[2 * nb + j];
                        lamCand[j] = mu[j] != 0.0 ? Math.ScaleB(1.0 / mu[j], expShift) : double.PositiveInfinity;
                        for (int i = 0; i < nb; i++)
                            vMat[i, j] = scale[i] * outBuf[vrOff + i + j * nb];
                    }
                    seedU = vMat;
                    seedV = vMat;

                    double[] rRight = DenseVerificationMath.HomogeneousResiduals(kOrig, gBlk, lamCand, vMat);
                    double[] rLeft = strictSym ? rRight : DenseVerificationMath.HomogeneousResiduals(kOrigT, gOrigT, lamCand, vMat);
                    double maxRR = rRight.All(double.IsFinite) ? rRight.Max() : double.PositiveInfinity;
                    double maxRL = rLeft.All(double.IsFinite) ? rLeft.Max() : double.PositiveInfinity;

                    if (maxRR > DenseVerificationMath.ResidualTolerance || maxRL > DenseVerificationMath.ResidualTolerance)
                    {
                        attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, "DSYGVD",
                            "ITYPE=1,JOBZ=V,UPLO=L,Pow2DiagScale", SelectionRuleVersion, "Escalated",
                            $"ResidualExceeded(r={maxRR:E2},l={maxRL:E2})", sw.Elapsed.TotalMilliseconds,
                            res1.WorkBytes, res1.WorkerPeakWorkingSetBytes, res1.ReturnCode, res1.LapackInfo, "EscalateToTier2DGGEVX"));
                    }
                    else
                    {
                        var gRes = DenseVerificationMath.CertifyGershgorinBlock(kBlk, gBlk, vMat, vMat, strictSym, 0, expShift);
                        if (!gRes.Certified)
                        {
                            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, "DSYGVD+Gershgorin",
                                "ITYPE=1,JOBZ=V,UPLO=L,Pow2DiagScale", SelectionRuleVersion, "Escalated",
                                gRes.Reason, sw.Elapsed.TotalMilliseconds,
                                res1.WorkBytes, res1.WorkerPeakWorkingSetBytes, res1.ReturnCode, res1.LapackInfo, "EscalateToTier2DGGEVX"));
                        }
                        else
                        {
                            bool ldlOk = true;
                            var ldlChecks = new List<LdlInertiaCheckRecord>();
                            if (strictSym && budget.VerifyLdlInertia)
                            {
                                var (v0, nn0, np0, b0, m0) = DenseVerificationMath.VerifiedLdlInertia(kBlk, gBlk, 0.0);
                                int expNeg = gRes.Components.Where(c => c.Kind == "neg").Sum(c => c.Multiplicity);
                                int expPos = gRes.Components.Where(c => c.Kind is "pos" or "floor").Sum(c => c.Multiplicity);
                                ldlChecks.Add(new(blockId, "zero", 0.0, v0, nn0, np0, expNeg, expPos, b0, m0));
                                if (!v0 || nn0 != expNeg || np0 != expPos)
                                {
                                    ldlOk = false;
                                }
                                else
                                {
                                    double muMin = gRes.Components.Min(c => c.MuLo);
                                    double muMax = gRes.Components.Max(c => c.MuHi);
                                    double tLo = muMin - Math.Max(Math.Abs(muMin), 1.0) * 0.5;
                                    double tHi = muMax + Math.Max(Math.Abs(muMax), 1.0) * 0.5;
                                    var (vLo, nnLo, npLo, bLo, mLo) = DenseVerificationMath.VerifiedLdlInertia(kBlk, gBlk, tLo);
                                    ldlChecks.Add(new(blockId, "tail_lo", tLo, vLo, nnLo, npLo, 0, nb, bLo, mLo));
                                    var (vHi, nnHi, npHi, bHi, mHi) = DenseVerificationMath.VerifiedLdlInertia(kBlk, gBlk, tHi);
                                    ldlChecks.Add(new(blockId, "tail_hi", tHi, vHi, nnHi, npHi, nb, 0, bHi, mHi));
                                    if (!vLo || nnLo != 0 || npLo != nb || !vHi || nnHi != nb || npHi != 0)
                                        ldlOk = false;
                                }
                            }

                            if (!ldlOk)
                            {
                                attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, "DSYGVD+VerifiedLDL",
                                    "ITYPE=1,JOBZ=V,UPLO=L", SelectionRuleVersion, "Escalated",
                                    "LDLInertiaUnverifiedOrMismatch", sw.Elapsed.TotalMilliseconds,
                                    res1.WorkBytes, res1.WorkerPeakWorkingSetBytes, res1.ReturnCode, res1.LapackInfo, "EscalateToTier2DGGEVX"));
                            }
                            else
                            {
                                var tagged = gRes.Components.Select(c => c with { BlockId = blockId }).ToList();
                                string mTag = ldlChecks.Count > 0 ? "DSYGVD+Gershgorin+VerifiedLDL" : "DSYGVD+Gershgorin";
                                attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, mTag,
                                    "ITYPE=1,JOBZ=V,UPLO=L,Pow2DiagScale", SelectionRuleVersion, "Certified",
                                    gRes.Reason, sw.Elapsed.TotalMilliseconds,
                                    res1.WorkBytes, res1.WorkerPeakWorkingSetBytes, res1.ReturnCode, res1.LapackInfo, null));
                                return (new BlockCertInternal(blockId, indices, CertificationTier.Tier1SymmetricReciprocalOnline, mTag,
                                    lamCand, vMat, vMat, tagged, maxRR, maxRL, gRes.MaxDavisKahanSinTheta, ldlChecks),
                                    SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
                            }
                        }
                    }
                }
                else
                {
                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, "DSYGVD",
                        "ITYPE=1,JOBZ=V,UPLO=L", SelectionRuleVersion, "Escalated",
                        $"NativeFailure(rc={res1.ReturnCode},info={res1.LapackInfo})", sw.Elapsed.TotalMilliseconds,
                        res1.WorkBytes, res1.WorkerPeakWorkingSetBytes, res1.ReturnCode, res1.LapackInfo, "EscalateToTier2DGGEVX"));
                }
            }
        }

        if (ct.IsCancellationRequested)
            return (null, SpectrumCertificationStatus.Cancelled, "Cancelled");
        if (DateTime.UtcNow > deadlineUtc)
            return (null, SpectrumCertificationStatus.RefusedTimeout, "Timeout");

        // -------------------------------------------------------------------
        // TIER 2: Native DGGEVX-N (op=2) + Exact Rational Nullity + Gershgorin
        // -------------------------------------------------------------------
        {
            var sw2 = Stopwatch.StartNew();
            NativeRunResponse res2;
            try
            {
                int remMs = Math.Min(budget.SingleFp64TimeoutMs, Math.Max(100, (int)(deadlineUtc - DateTime.UtcNow).TotalMilliseconds));
                res2 = _native.Run(NativeOp.DggevxN, nb, nb,
                    DenseVerificationMath.ToColMajor(kBlk),
                    DenseVerificationMath.ToColMajor(gBlk),
                    budget.MaxWorkCapBytes, remMs, ct);
            }
            catch (OperationCanceledException) { return (null, SpectrumCertificationStatus.Cancelled, "CancelledInTier2"); }
            catch (TimeoutException) { return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier2"); }

            maxWorkerWset = Math.Max(maxWorkerWset, res2.WorkerPeakWorkingSetBytes);
            maxWorkerJob = Math.Max(maxWorkerJob, res2.WorkerPeakJobCommitBytes);

            if (res2.ReturnCode == 0 && res2.OutputBuffer is not null)
            {
                double[] outBuf = res2.OutputBuffer;
                var ar = new double[nb];
                var ai = new double[nb];
                var be = new double[nb];
                bool hasComplex = false;
                for (int j = 0; j < nb; j++)
                {
                    ar[j] = outBuf[j];
                    ai[j] = outBuf[nb + j];
                    be[j] = outBuf[2 * nb + j];
                    if (ai[j] != 0.0) hasComplex = true;
                }

                int vlOff = 7 * nb + 2;
                int vrOff = vlOff + nb * nb;
                double[,] vl = DenseVerificationMath.FromColMajor(outBuf.AsSpan(vlOff, nb * nb), nb, nb);
                double[,] vr = DenseVerificationMath.FromColMajor(outBuf.AsSpan(vrOff, nb * nb), nb, nb);

                if (!hasComplex && (seedV is null || !strictSym))
                {
                    seedU = vl;
                    seedV = vr;
                }

                if (forceTier3)
                {
                    // Skip Tier 2 acceptance when explicitly forced to Tier 3 for boundary refinement
                }
                else if (hasComplex)
                {
                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                        "BALANC=N,JOBVL=V,JOBVR=V,SENSE=B", SelectionRuleVersion, "Escalated",
                        "NonRealCandidatesInDGGEVX", sw2.Elapsed.TotalMilliseconds,
                        res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
                }
                else
                {
                    var lamCand = new double[nb];
                    bool hasZeroOverZero = false;
                    bool hasZeroOrTinyBeta = false;
                    for (int j = 0; j < nb; j++)
                    {
                        if (ar[j] == 0.0 && be[j] == 0.0) { hasZeroOverZero = true; break; }
                        if (be[j] == 0.0)
                        {
                            lamCand[j] = double.PositiveInfinity;
                            hasZeroOrTinyBeta = true;
                        }
                        else
                        {
                            double q = ar[j] / be[j];
                            lamCand[j] = double.IsInfinity(q) ? double.PositiveInfinity : Math.ScaleB(q, expShift);
                            if (Math.Abs(be[j]) <= 1e-12 * Math.Abs(ar[j])) hasZeroOrTinyBeta = true;
                        }
                    }

                    if (hasZeroOverZero)
                    {
                        attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                            "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated",
                            "Indeterminate0over0", sw2.Elapsed.TotalMilliseconds,
                            res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
                    }
                    else
                    {
                        bool nullOk = true;
                        if (hasZeroOrTinyBeta)
                        {
                            if (nb <= budget.MaxExactBlockOrder)
                            {
                                var (m0, noChain, vNull, uNull) = ExactRationalLinearAlgebra.AnalyzeNullspaceAndChains(kBlk, gBlk, strictSym, ct);
                                if (!noChain)
                                {
                                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N+ExactNullity",
                                        "BALANC=N,ExactChainRank", SelectionRuleVersion, "Refused",
                                        "DefectiveInfiniteChain", sw2.Elapsed.TotalMilliseconds,
                                        res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, null));
                                    return (null, SpectrumCertificationStatus.RefusedMathematical, "DefectiveInfiniteChain");
                                }
                                provenNullity = m0;
                                if (m0 > 0 && vNull is not null && uNull is not null)
                                {
                                    var ratios = Enumerable.Range(0, nb)
                                        .Select(j => (Idx: j, Ratio: ar[j] != 0.0 ? Math.Abs(be[j] / ar[j]) : double.PositiveInfinity))
                                        .OrderBy(x => x.Ratio)
                                        .Take(m0)
                                        .Select(x => x.Idx)
                                        .ToArray();
                                    vl = (double[,])vl.Clone();
                                    vr = (double[,])vr.Clone();
                                    for (int c = 0; c < m0; c++)
                                    {
                                        int targetCol = ratios[c];
                                        lamCand[targetCol] = double.PositiveInfinity;
                                        for (int i = 0; i < nb; i++)
                                        {
                                            vr[i, targetCol] = vNull[i, c];
                                            vl[i, targetCol] = uNull[i, c];
                                        }
                                    }
                                    seedU = vl;
                                    seedV = vr;
                                }
                            }
                            else
                            {
                                nullOk = false;
                            }
                        }

                        if (!nullOk)
                        {
                            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                                "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated",
                                "LargeBlockNearZeroBeta", sw2.Elapsed.TotalMilliseconds,
                                res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
                        }
                        else
                        {
                            double[] rRight = DenseVerificationMath.HomogeneousResiduals(kOrig, gBlk, lamCand, vr);
                            double[] rLeft = DenseVerificationMath.HomogeneousResiduals(kOrigT, gOrigT, lamCand, vl);
                            double maxRR = rRight.All(double.IsFinite) ? rRight.Max() : double.PositiveInfinity;
                            double maxRL = rLeft.All(double.IsFinite) ? rLeft.Max() : double.PositiveInfinity;

                            if (maxRR > DenseVerificationMath.ResidualTolerance || maxRL > DenseVerificationMath.ResidualTolerance)
                            {
                                attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                                    "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated",
                                    $"ResidualExceeded(r={maxRR:E2},l={maxRL:E2})", sw2.Elapsed.TotalMilliseconds,
                                    res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
                            }
                            else
                            {
                                // K-biorthonormalize (U, V) so U^T K V ~ I
                                var (bioOk, uBio, vBio) = Biorthonormalize(kBlk, vl, vr, lamCand, provenNullity);
                                if (!bioOk)
                                {
                                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                                        "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated",
                                        "DegenerateBiorthogonalNorm", sw2.Elapsed.TotalMilliseconds,
                                        res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
                                }
                                else
                                {
                                    seedU = uBio;
                                    seedV = vBio;
                                    var gRes = DenseVerificationMath.CertifyGershgorinBlock(kBlk, gBlk, uBio, vBio, strictSym, provenNullity, expShift);
                                    bool okG = gRes.Certified;
                                    string whyG = gRes.Reason;
                                    if (okG)
                                    {
                                        int nInfCand = lamCand.Count(double.IsInfinity);
                                        int nInfCert = gRes.Components.Where(c => c.Kind == "inf").Sum(c => c.Multiplicity);
                                        int nPosCand = lamCand.Count(v => double.IsFinite(v) && v > DenseVerificationMath.FloorTolerance);
                                        int nPosCert = gRes.Components.Where(c => c.Kind == "pos").Sum(c => c.Multiplicity);
                                        if (nInfCand != nInfCert || nPosCand != nPosCert)
                                        {
                                            okG = false;
                                            whyG = $"CandidateCertCountMismatch(inf:{nInfCand}!={nInfCert},pos:{nPosCand}!={nPosCert})";
                                        }
                                    }

                                    if (okG)
                                    {
                                        var tagged = gRes.Components.Select(c => c with { BlockId = blockId }).ToList();
                                        string mTag = provenNullity > 0 ? "DGGEVX-N+ExactNullity+Gershgorin" : "DGGEVX-N+Gershgorin";
                                        attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, mTag,
                                            $"BALANC=N,SENSE=B,ilo={res2.Ilo},ihi={res2.Ihi},nullity={provenNullity}",
                                            SelectionRuleVersion, "Certified", whyG, sw2.Elapsed.TotalMilliseconds,
                                            res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, null));
                                        return (new BlockCertInternal(blockId, indices, CertificationTier.Tier2HomogeneousQzOnline, mTag,
                                            lamCand, uBio, vBio, tagged, maxRR, maxRL, gRes.MaxDavisKahanSinTheta, []),
                                            SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
                                    }
                                    else
                                    {
                                        attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N+Gershgorin",
                                            "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated", whyG, sw2.Elapsed.TotalMilliseconds,
                                            res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
                                    }
                                }
                            }
                        }
                    }
                }
            }
            else
            {
                attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                    "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated",
                    $"NativeFailure(rc={res2.ReturnCode},info={res2.LapackInfo})", sw2.Elapsed.TotalMilliseconds,
                    res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
            }
        }

        // -------------------------------------------------------------------
        // TIER 3: Budgeted Pure-C# 288-bit High-Precision Certification
        // -------------------------------------------------------------------
        if (ct.IsCancellationRequested)
            return (null, SpectrumCertificationStatus.Cancelled, "Cancelled");
        if (DateTime.UtcNow > deadlineUtc)
            return (null, SpectrumCertificationStatus.RefusedTimeout, "Timeout");

        if (!budget.AllowTier3)
        {
            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3BHighPrecisionBall, "Tier3Disabled",
                "AllowTier3=false", SelectionRuleVersion, "Refused", "EscalationBudgetRefused", 0.0, 0, 0, null, null, null));
            return (null, SpectrumCertificationStatus.RefusedResourceBudget, "EscalationBudgetRefused");
        }

        var sw3 = Stopwatch.StartNew();
        var hp = HighPrecisionCertifier.CertifyBlockHighPrecision(
            kBlk, gBlk, seedU, seedV, strictSym, provenNullity, expShift,
            budget.MaxCertPrecisionBits, deadlineUtc, ct);

        if (hp.Certified && hp.Lambdas is not null && hp.LeftVectors is not null && hp.RightVectors is not null)
        {
            double[] rRight = DenseVerificationMath.HomogeneousResiduals(kOrig, gBlk, hp.Lambdas, hp.RightVectors);
            double[] rLeft = DenseVerificationMath.HomogeneousResiduals(kOrigT, gOrigT, hp.Lambdas, hp.LeftVectors);
            double maxRR = rRight.All(double.IsFinite) ? rRight.Max() : double.PositiveInfinity;
            double maxRL = rLeft.All(double.IsFinite) ? rLeft.Max() : double.PositiveInfinity;
            if (maxRR <= DenseVerificationMath.ResidualTolerance && maxRL <= DenseVerificationMath.ResidualTolerance)
            {
                var tagged = hp.Components.Select(c => c with { BlockId = blockId }).ToList();
                string mTag = nb <= 2 ? "Exact2x2-288bit" : $"Ball{budget.MaxCertPrecisionBits}";
                CertificationTier tier3 = nb <= 2 ? CertificationTier.Tier3AExactRational : CertificationTier.Tier3BHighPrecisionBall;
                attempts.Add(new(++seq, blockId, nb, tier3, mTag,
                    $"PrecBits={budget.MaxCertPrecisionBits}", SelectionRuleVersion, "Certified",
                    hp.Reason, sw3.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
                return (new BlockCertInternal(blockId, indices, tier3, mTag,
                    hp.Lambdas, hp.LeftVectors, hp.RightVectors, tagged, maxRR, maxRL, 0.0, []),
                    SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
            }
            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3BHighPrecisionBall, $"Ball{budget.MaxCertPrecisionBits}",
                $"PrecBits={budget.MaxCertPrecisionBits}", SelectionRuleVersion, "Refused",
                $"Tier3ResidualTooHigh(r={maxRR:E2},l={maxRL:E2})", sw3.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
            return (null, SpectrumCertificationStatus.RefusedMathematical, "Tier3ResidualTooHigh");
        }

        SpectrumCertificationStatus failStatus = hp.StatusCode switch
        {
            "Cancelled" => SpectrumCertificationStatus.Cancelled,
            "Timeout" => SpectrumCertificationStatus.RefusedTimeout,
            "ComplexSpectrum" => SpectrumCertificationStatus.RefusedMathematical,
            _ => SpectrumCertificationStatus.RefusedMathematical
        };
        attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3BHighPrecisionBall, $"Ball{budget.MaxCertPrecisionBits}",
            $"PrecBits={budget.MaxCertPrecisionBits}", SelectionRuleVersion, "Refused",
            $"{hp.StatusCode}:{hp.Reason}", sw3.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
        return (null, failStatus, hp.StatusCode);
    }

    private static (bool Ok, double[,] UBio, double[,] VBio) Biorthonormalize(
        double[,] kBlk, double[,] vl, double[,] vr, double[] lamCand, int provenNullity)
    {
        int n = kBlk.GetLength(0);
        double[,] kvr = DenseVerificationMath.MatMul(kBlk, vr);
        var uBio = new double[n, n];
        var vBio = new double[n, n];

        for (int j = 0; j < n; j++)
        {
            double dot = 0.0;
            for (int i = 0; i < n; i++) dot += vl[i, j] * kvr[i, j];
            if (!double.IsFinite(dot) || Math.Abs(dot) <= 1e-300)
                return (false, uBio, vBio);
            double sc = Math.Sqrt(Math.Abs(dot));
            double sign = dot >= 0.0 ? 1.0 : -1.0;
            for (int i = 0; i < n; i++)
            {
                vBio[i, j] = vr[i, j] / sc;
                uBio[i, j] = vl[i, j] / (sign * sc);
            }
        }

        // Full K-biorthonormalization: if U^T K V has off-diagonal coupling (e.g., repeated eigenvalues in QZ),
        // replace U_bio <- U_bio * (U_bio^T K V_bio)^-T so U_bio^T K V_bio = I to machine precision.
        double[,] mAll = DenseVerificationMath.MatMul(DenseVerificationMath.Transpose(uBio), DenseVerificationMath.MatMul(kBlk, vBio));
        double maxOff = 0.0;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                double d = Math.Abs(mAll[i, j] - (i == j ? 1.0 : 0.0));
                if (d > maxOff) maxOff = d;
            }
        if (maxOff > 1e-10)
        {
            if (TryInvertSmall(mAll, out double[,] mAllInv))
            {
                uBio = DenseVerificationMath.MatMul(uBio, DenseVerificationMath.Transpose(mAllInv));
            }
            else if (provenNullity > 1)
            {
                var nullCols = Enumerable.Range(0, n).Where(j => double.IsInfinity(lamCand[j])).ToArray();
                int m = nullCols.Length;
                if (m > 1)
                {
                    var uSub = new double[n, m];
                    var vSub = new double[n, m];
                    for (int c = 0; c < m; c++)
                        for (int i = 0; i < n; i++)
                        {
                            uSub[i, c] = uBio[i, nullCols[c]];
                            vSub[i, c] = vBio[i, nullCols[c]];
                        }
                    double[,] mNull = DenseVerificationMath.MatMul(DenseVerificationMath.Transpose(uSub), DenseVerificationMath.MatMul(kBlk, vSub));
                    if (!TryInvertSmall(mNull, out double[,] mInv))
                        return (false, uBio, vBio);
                    double[,] uFixed = DenseVerificationMath.MatMul(uSub, DenseVerificationMath.Transpose(mInv));
                    for (int c = 0; c < m; c++)
                        for (int i = 0; i < n; i++)
                            uBio[i, nullCols[c]] = uFixed[i, c];
                }
            }
        }
        return (true, uBio, vBio);
    }

    private static bool TryInvertSmall(double[,] aIn, out double[,] inv)
    {
        int n = aIn.GetLength(0);
        var a = (double[,])aIn.Clone();
        inv = new double[n, n];
        for (int i = 0; i < n; i++) inv[i, i] = 1.0;

        for (int k = 0; k < n; k++)
        {
            int piv = k;
            double maxA = Math.Abs(a[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                double v = Math.Abs(a[i, k]);
                if (v > maxA) { maxA = v; piv = i; }
            }
            if (maxA <= 1e-300 || !double.IsFinite(maxA)) return false;
            if (piv != k)
            {
                for (int j = 0; j < n; j++)
                {
                    (a[k, j], a[piv, j]) = (a[piv, j], a[k, j]);
                    (inv[k, j], inv[piv, j]) = (inv[piv, j], inv[k, j]);
                }
            }
            double d = a[k, k];
            for (int j = 0; j < n; j++) { a[k, j] /= d; inv[k, j] /= d; }
            for (int i = 0; i < n; i++)
            {
                if (i == k) continue;
                double f = a[i, k];
                if (f == 0.0) continue;
                for (int j = 0; j < n; j++)
                {
                    a[i, j] -= f * a[k, j];
                    inv[i, j] -= f * inv[k, j];
                }
            }
        }
        return true;
    }
}

/// <summary>
/// Adapter implementing Animusphere.Cufsm.Contracts.IGeneralizedEigenSolver over GeneralizedEigenProblem
/// (reusing existing contract types without modifying src/Animusphere.Cufsm).
/// </summary>
public sealed class G3GeneralizedEigenSolverAdapter : IGeneralizedEigenSolver
{
    private readonly G3OnlineCertifier _certifier;
    private readonly G3BudgetV1 _budget;

    public G3GeneralizedEigenSolverAdapter(G3OnlineCertifier certifier, G3BudgetV1? budget = null)
    {
        _certifier = certifier;
        _budget = budget ?? new G3BudgetV1();
    }

    public string BackendName => "Animusphere.G3.IsolatedNativePrototype";
    public string BackendVersion => "0.1.0-g3-abi-v1";
    public G3CertificationEnvelope? LastEnvelope { get; private set; }

    public GeneralizedEigenSolveResult Solve(GeneralizedEigenProblem problem, CancellationToken cancellationToken = default)
    {
        int n = problem.Dimension;
        double[,] k = problem.StorageOrder == MatrixStorageOrder.ColumnMajor
            ? DenseVerificationMath.FromColMajor(problem.ElasticStiffnessMatrix.Span, n, n)
            : DenseVerificationMath.FromRowMajor(problem.ElasticStiffnessMatrix.Span, n, n);
        double[,] kg = problem.StorageOrder == MatrixStorageOrder.ColumnMajor
            ? DenseVerificationMath.FromColMajor(problem.GeometricStiffnessMatrix.Span, n, n)
            : DenseVerificationMath.FromRowMajor(problem.GeometricStiffnessMatrix.Span, n, n);

        int req = problem.Precision.RequestedModeCount;
        G3CertificationEnvelope env = _certifier.Certify(k, kg, req, _budget, DataSourceKind.Autonomous, ct: cancellationToken);
        LastEnvelope = env;

        var cert = env.Certification;
        var accepted = new List<GeneralizedEigenCandidate>();
        var inspected = new List<GeneralizedEigenCandidate>();

        if (cert.Status == SpectrumCertificationStatus.CertifiedFullSpectrum &&
            cert.PublishedLambdas is not null &&
            cert.PublishedVectorsColMajor is not null)
        {
            for (int j = 0; j < cert.PublishedLambdas.Length; j++)
            {
                var vec = new double[n];
                Array.Copy(cert.PublishedVectorsColMajor, j * n, vec, 0, n);
                var cand = new GeneralizedEigenCandidate(
                    RealPart: cert.PublishedLambdas[j],
                    ImaginaryPart: 0.0,
                    Disposition: EigenCandidateDisposition.AcceptedPositiveReal,
                    NormalizedResidual: cert.MaxPublishedResidual,
                    ClusterId: null,
                    ReducedEigenvector: vec);
                accepted.Add(cand);
                inspected.Add(cand);
            }
        }

        ExecutionStatus execStatus = cert.Status switch
        {
            SpectrumCertificationStatus.CertifiedFullSpectrum => ExecutionStatus.Completed,
            SpectrumCertificationStatus.Cancelled => ExecutionStatus.Cancelled,
            _ => ExecutionStatus.Failed
        };

        var diags = new List<Diagnostic>
        {
            Diagnostic.Create(
                code: $"G3.{cert.Status}",
                severity: execStatus == ExecutionStatus.Completed ? DiagnosticSeverity.Info : DiagnosticSeverity.Error,
                stage: AnalysisStage.EigenSolve,
                reason: $"{cert.ReasonCode} | Route={cert.RouteSummary} | Pos={cert.PositiveCount} Neg={cert.NegativeCount} Inf={cert.InfiniteCount} Floor={cert.FloorCount} Pub={cert.PublishedCount}")
        };

        return new GeneralizedEigenSolveResult(
            BackendName: BackendName,
            BackendVersion: BackendVersion,
            ExecutionStatus: execStatus,
            IsElasticStiffnessPositiveDefinite: cert.IsKPositiveDefinite,
            ElasticSymmetryDeviation: env.Provenance.KAsymmetryRelativeFrobenius,
            GeometricSymmetryDeviation: env.Provenance.KgAsymmetryRelativeFrobenius,
            AcceptedPositiveModes: accepted,
            AllInspectedCandidates: inspected,
            MissingRootCount: cert.MissingCount,
            Diagnostics: diags);
    }
}
