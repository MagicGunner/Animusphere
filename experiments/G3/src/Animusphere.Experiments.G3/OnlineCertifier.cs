using System.Diagnostics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Blind Online Spectrum Certification Engine for Animusphere G3-R (ADR-0007 / ADR-0009 / B2 / CERT-R).
/// Accepts ONLY raw (K, Kg, request, budget) plus isolated native ABI v1 runner.
/// Never reads case names, reference answers, or offline selection tables.
/// Integrates CERT-R's exact rational outward intervals, complete boundary cluster closure,
/// blind exact signed-permutation involution decomposition (Tier 3I), and pure-C# 288-bit
/// block-cluster certification with original-matrix right/left residual &amp; subspace verification.
/// </summary>
public sealed class G3OnlineCertifier
{
    public const string CertifierVersion = "G3-R-OnlineCert-2.0.3-ReflectedPencil";
    public const string SelectionRuleVersion = "ADR0007-CERTR-Tiered-v2";

    private readonly INativeAbiRunner _native;
    private readonly BackendCapabilityRecord _capability;

    private enum Admission { Ready, Running, Quarantined, Recovering }
    private sealed class AdmissionGate { internal int State; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<INativeAbiRunner, AdmissionGate> Gates = new();
    private readonly AdmissionGate _gate;

    public bool TryRecover(G3BudgetV1 budget)
    {
        if (Interlocked.CompareExchange(ref _gate.State, (int)Admission.Recovering, (int)Admission.Quarantined)
            != (int)Admission.Quarantined) return false;
        bool ready = false;
        try
        {
            ready = _native is IsolatedNativeWorkerClient worker && worker.TryRecoverCertification(budget);
            return ready;
        }
        finally { Volatile.Write(ref _gate.State, (int)(ready ? Admission.Ready : Admission.Quarantined)); }
    }

    public G3OnlineCertifier(INativeAbiRunner native, BackendCapabilityRecord capability)
    {
        _native = native;
        _gate = Gates.GetOrCreateValue(native);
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
        CancellationToken ct = default) =>
        Certify(
            kOriginal, kgOriginal, requestedModes, budget,
            dataSource, caseLabel, sourceCommitOrArchive,
            isDerivedSymmetrizedCopy, sourceKSha256, sourceKgSha256,
            dofReductionDigest, batchDeadlineUtc: null, ct: ct);

    public G3CertificationEnvelope Certify(
        double[,] kOriginal,
        double[,] kgOriginal,
        int requestedModes,
        G3BudgetV1 budget,
        DataSourceKind dataSource,
        string caseLabel,
        string sourceCommitOrArchive,
        bool isDerivedSymmetrizedCopy,
        string? sourceKSha256,
        string? sourceKgSha256,
        string? dofReductionDigest,
        DateTime? batchDeadlineUtc,
        CancellationToken ct = default)
    {
        var swTotal = Stopwatch.StartNew();
        string runId = $"g3r-{Guid.NewGuid():N}"[..16];

        G3CertificationEnvelope RefuseEarly(
            SpectrumCertificationStatus status,
            string reasonCode,
            int orderValue = 0,
            long peakWset = 0,
            long peakJob = 0,
            List<SolverAttemptRecord>? earlyAttempts = null)
        {
            var attList = earlyAttempts ?? [];
            CertificationTier highest = attList.Count == 0
                ? CertificationTier.Tier0GuardOrExactZero
                : attList.Max(a => a.Tier);
            var prov = new InputProvenanceRecord(
                CaseLabel: caseLabel,
                DataSource: dataSource,
                SourceCommitOrArchive: sourceCommitOrArchive,
                Order: orderValue,
                StorageOrder: "ColumnMajor(ABI) / RowMajor(Digest)",
                KSha256ColMajor: "",
                KgSha256ColMajor: "",
                KSha256RowMajor: "",
                KgSha256RowMajor: "",
                SymmetryClass: InputSymmetryClassification.Asymmetric,
                KAsymmetryRelativeFrobenius: double.NaN,
                KgAsymmetryRelativeFrobenius: double.NaN,
                IsDerivedSymmetrizedCopy: isDerivedSymmetrizedCopy,
                SourceKSha256: sourceKSha256,
                SourceKgSha256: sourceKgSha256,
                KBinaryScaleExponent: 0,
                KgBinaryScaleExponent: 0,
                DiagonalScaleDescription: "none",
                DofReductionDigest: dofReductionDigest,
                ReconstructionVersion: "G3-R-Prototype-v2");
            var perms = new ReleasePermissionRecord(
                BackendAdmissionStatus: "IsolatedPrototypeOnly-NotAdmittedForProduction",
                ModelApplicabilityStatus: "ResearchPrototypeOnly",
                ClassificationStatus: "Unclassified",
                ConvergenceStatus: "NotRun",
                EngineeringReleaseStatus: "Locked-PendingN2AndControlSignOff",
                CanPublishEngineeringResults: false,
                AdvisoryNote: "G3-R isolated prototype per ADR-0009; engineering release remains locked until N2 and B+Control production sign-off.");
            var certRec = new SpectrumCertificationRecord(
                Status: status,
                ReasonCode: reasonCode,
                HighestTier: highest,
                RouteSummary: $"Refused:{reasonCode}",
                CertifierVersion: CertifierVersion,
                Order: orderValue,
                RequestedCount: requestedModes,
                PositiveCount: 0,
                NegativeCount: 0,
                InfiniteCount: 0,
                FloorCount: 0,
                ComplexCount: 0,
                UndecidableCount: orderValue,
                PublishedCount: 0,
                MissingCount: Math.Max(0, requestedModes),
                ExactBlockOrders: [],
                IsKPositiveDefinite: false,
                MaxOriginalRightResidual: double.NaN,
                MaxOriginalLeftResidual: double.NaN,
                MaxPublishedResidual: double.NaN,
                WorstLambdaRelativeBound: double.NaN,
                MinPublishedClusterSvdRatio: double.NaN,
                MaxDavisKahanSinTheta: double.NaN,
                TotalElapsedMilliseconds: swTotal.Elapsed.TotalMilliseconds,
                WorkerPeakWorkingSetBytes: peakWset,
                WorkerPeakJobCommitBytes: peakJob,
                PublishedLambdas: null,
                PublishedVectorsColMajor: null,
                FullLambdas: null,
                Components: [],
                LdlInertiaChecks: [],
                MaxPublishedLeftResidual: double.NaN,
                PublishedClusters: []);
            return new G3CertificationEnvelope(runId, _capability, prov, attList, certRec, perms);
        }

        int previous = Interlocked.CompareExchange(ref _gate.State, (int)Admission.Running, (int)Admission.Ready);
        if (previous != (int)Admission.Ready)
            return RefuseEarly(SpectrumCertificationStatus.RefusedGuard, previous == (int)Admission.Running ? "CertificationBusy" : "CertificationQuarantined");

        // The admission lease spans all local buffers and the synchronous IPC/watchdog lifetime.
        // Recovery cannot overtake an in-flight request or make its eventual result current.
        bool isolate = true;
        var client = _native as IsolatedNativeWorkerClient;
        try
        {
            if (client?.RequiresRecovery == true)
                return RefuseEarly(SpectrumCertificationStatus.RefusedGuard, "CertificationQuarantined");
            var result = Execute();
            if (ct.IsCancellationRequested && result.Certification.Status != SpectrumCertificationStatus.Cancelled)
                return RefuseEarly(SpectrumCertificationStatus.Cancelled, "CancelledBeforePublication");
            if (result.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum &&
                (swTotal.Elapsed.TotalMilliseconds >= budget.FullPairTimeoutMs || DateTime.UtcNow >= batchDeadlineUtc))
                return RefuseEarly(SpectrumCertificationStatus.RefusedTimeout, "DeadlineBeforePublication");
            isolate = result.Certification.Status is SpectrumCertificationStatus.RefusedTimeout or SpectrumCertificationStatus.Cancelled
                || client?.RequiresRecovery == true;
            if (isolate && result.Certification.PublishedCount != 0)
                return RefuseEarly(SpectrumCertificationStatus.RefusedGuard, "CertificationQuarantined");
            return result;
        }
        finally { Volatile.Write(ref _gate.State, (int)(isolate ? Admission.Quarantined : Admission.Ready)); }

        G3CertificationEnvelope Execute()
        {
            // Stage 0A: Pre-cancellation, budget validity, and pair/batch deadlines BEFORE any allocation or matrix access!
            if (budget is null)
                return RefuseEarly(SpectrumCertificationStatus.RefusedGuard, "InvalidBudget");
            if (ct.IsCancellationRequested)
                return RefuseEarly(SpectrumCertificationStatus.Cancelled, "Cancelled");
            if (budget.FullPairTimeoutMs <= 0 || budget.BatchTimeoutMs <= 0)
                return RefuseEarly(SpectrumCertificationStatus.RefusedTimeout, "Timeout");

            DateTime nowUtc = DateTime.UtcNow;
            DateTime pairDeadlineUtc = nowUtc.AddMilliseconds(budget.FullPairTimeoutMs);
            DateTime effectiveDeadlineUtc = pairDeadlineUtc;
            if (batchDeadlineUtc.HasValue)
            {
                if (nowUtc >= batchDeadlineUtc.Value)
                    return RefuseEarly(SpectrumCertificationStatus.RefusedTimeout, "BatchTimeout");
                if (batchDeadlineUtc.Value < effectiveDeadlineUtc)
                    effectiveDeadlineUtc = batchDeadlineUtc.Value;
            }

            // Stage 0B: Strict shape, request, order & explicit pre-allocation memory budget guards!
            if (kOriginal is null || kgOriginal is null)
                return RefuseEarly(SpectrumCertificationStatus.RefusedGuard, "InvalidInput");
            int kRows = kOriginal.GetLength(0);
            int kCols = kOriginal.GetLength(1);
            int gRows = kgOriginal.GetLength(0);
            int gCols = kgOriginal.GetLength(1);
            if (kRows < 1 || kCols != kRows || gRows != kRows || gCols != kRows || requestedModes < 1)
                return RefuseEarly(SpectrumCertificationStatus.RefusedGuard, "InvalidInput", orderValue: Math.Max(0, kRows));

            int n = kRows;
            if (n > budget.MaxOrder)
                return RefuseEarly(SpectrumCertificationStatus.RefusedResourceBudget, $"BudgetExceeded(Order:{n}>{budget.MaxOrder})", orderValue: n);

            bool usesWorkerIpc = n >= 2 && _native is IsolatedNativeWorkerClient;
            ExplicitStageAccounting stageAccounting;
            try
            {
                stageAccounting = ResourceGuard.ComputeCertPreEntryStageAccounting(n, usesIpc: usesWorkerIpc);
            }
            catch (OverflowException)
            {
                return RefuseEarly(SpectrumCertificationStatus.RefusedResourceBudget, "BudgetExceeded(StageBytesOverflow)", orderValue: n);
            }

            if (stageAccounting.TotalExplicitBytes > budget.MaxExplicitFp64StageBytes)
            {
                return RefuseEarly(
                    SpectrumCertificationStatus.RefusedResourceBudget,
                    $"BudgetExceeded(StageBytes:{stageAccounting.TotalExplicitBytes}>{budget.MaxExplicitFp64StageBytes};fixed={stageAccounting.FixedPreWorkspaceBytes},minWork={stageAccounting.MinWorkspaceBytes})",
                    orderValue: n);
            }
            if (stageAccounting.TotalExplicitBytes > budget.MaxWorkerTreePeakBytes)
            {
                return RefuseEarly(
                    SpectrumCertificationStatus.RefusedResourceBudget,
                    $"BudgetExceeded(WorkerTreeBytes:{stageAccounting.TotalExplicitBytes}>{budget.MaxWorkerTreePeakBytes})",
                    orderValue: n);
            }

            // If backed by the out-of-process isolated worker (Windows Job Object hard commit cap = MaxWorkerTreePeakBytes),
            // delegate n >= 2 certification into the Job-bounded worker so BOTH native LAPACK AND managed
            // 288-bit/exact/biorthogonalization/cluster certification are strictly governed by the kernel memory cap!
            if (n >= 2 && _native is IsolatedNativeWorkerClient workerClient)
            {
                int remMs = (int)Math.Ceiling((effectiveDeadlineUtc - DateTime.UtcNow).TotalMilliseconds);
                if (remMs <= 0)
                    return RefuseEarly(SpectrumCertificationStatus.RefusedTimeout, batchDeadlineUtc.HasValue && effectiveDeadlineUtc == batchDeadlineUtc.Value ? "BatchTimeout" : "Timeout", orderValue: n);

                var workerEnv = workerClient.TryCertifyInWorker(
                    kOriginal, kgOriginal, requestedModes, budget, _capability,
                    dataSource, caseLabel, sourceCommitOrArchive,
                    isDerivedSymmetrizedCopy, sourceKSha256, sourceKgSha256, dofReductionDigest,
                    effectiveDeadlineUtc, stageAccounting.TotalExplicitBytes, ct,
                    out var failStatus, out string failReason, out long peakWset, out long peakJob,
                    out var timedOutAttempt);

                if (workerEnv is not null)
                {
                    if (ct.IsCancellationRequested)
                        return RefuseEarly(SpectrumCertificationStatus.Cancelled, "Cancelled", n);
                    if (DateTime.UtcNow >= effectiveDeadlineUtc || swTotal.ElapsedMilliseconds >= budget.FullPairTimeoutMs)
                        return RefuseEarly(SpectrumCertificationStatus.RefusedTimeout, "PublicationDeadline", n);
                    var updated = workerEnv.Certification with
                    {
                        TotalElapsedMilliseconds = swTotal.Elapsed.TotalMilliseconds
                    };
                    return workerEnv with { Certification = updated };
                }

                if (failStatus == SpectrumCertificationStatus.RefusedTimeout &&
                    batchDeadlineUtc.HasValue && DateTime.UtcNow >= batchDeadlineUtc.Value)
                {
                    failReason = "BatchTimeout";
                }
                var earlyAttempts = timedOutAttempt is not null
                    ? new List<SolverAttemptRecord> { timedOutAttempt }
                    : null;
                return RefuseEarly(failStatus, failReason, orderValue: n, peakWset: peakWset, peakJob: peakJob, earlyAttempts: earlyAttempts);
            }

            // In-process execution path (including n == 1 exact scalar): enforce process memory cap BEFORE certification!
            if (!ResourceGuard.CheckCurrentProcessTreeBudget(
                budget.MaxWorkerTreePeakBytes,
                stageAccounting.TotalExplicitBytes,
                out _,
                out string procBudgetReason))
            {
                return RefuseEarly(SpectrumCertificationStatus.RefusedResourceBudget, procBudgetReason, orderValue: n);
            }

            return CertifyInProcess(
                kOriginal, kgOriginal, requestedModes, budget,
                dataSource, caseLabel, sourceCommitOrArchive,
                isDerivedSymmetrizedCopy, sourceKSha256, sourceKgSha256, dofReductionDigest,
                effectiveDeadlineUtc, ct);
        }
    }

    internal G3CertificationEnvelope CertifyInProcess(
        double[,] kOriginal,
        double[,] kgOriginal,
        int requestedModes,
        G3BudgetV1 budget,
        DataSourceKind dataSource,
        string caseLabel,
        string sourceCommitOrArchive,
        bool isDerivedSymmetrizedCopy,
        string? sourceKSha256,
        string? sourceKgSha256,
        string? dofReductionDigest,
        DateTime deadlineUtc,
        CancellationToken ct)
    {
        var swTotal = Stopwatch.StartNew();
        string runId = $"g3r-{Guid.NewGuid():N}"[..16];
        var attempts = new List<SolverAttemptRecord>();
        int seq = 0;
        long maxWorkerWset = 0;
        long maxWorkerJob = 0;

        int n = kOriginal.GetLength(0);

        // Zero-matrix-copy streaming SHA-256 digests (avoids 4x n^2 double[] + byte[] upfront allocations!)
        string kShaCol = DenseVerificationMath.Sha256ColMajorStreaming(kOriginal);
        string kgShaCol = DenseVerificationMath.Sha256ColMajorStreaming(kgOriginal);
        string kShaRow = DenseVerificationMath.Sha256RowMajorStreaming(kOriginal);
        string kgShaRow = DenseVerificationMath.Sha256RowMajorStreaming(kgOriginal);

        var (kStrict, _, kAsymRel, kAsymMaxNorm) = DenseVerificationMath.AuditSymmetryScaleInvariant(kOriginal);
        var (gStrict, _, gAsymRel, gAsymMaxNorm) = DenseVerificationMath.AuditSymmetryScaleInvariant(kgOriginal);
        double kMax = DenseVerificationMath.MaxAbs(kOriginal);
        double gMax = DenseVerificationMath.MaxAbs(kgOriginal);

        InputSymmetryClassification symCls;
        if (kStrict && gStrict) symCls = InputSymmetryClassification.StrictSymmetric;
        else if (kAsymMaxNorm <= DenseVerificationMath.SymmetryTolerance &&
                 gAsymMaxNorm <= DenseVerificationMath.SymmetryTolerance)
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
            ReconstructionVersion: "G3-R-Prototype-v2");

        ReleasePermissionRecord MakePermissions() => new(
            BackendAdmissionStatus: "IsolatedPrototypeOnly-NotAdmittedForProduction",
            ModelApplicabilityStatus: "ResearchPrototypeOnly",
            ClassificationStatus: "Unclassified",
            ConvergenceStatus: "NotRun",
            EngineeringReleaseStatus: "Locked-PendingN2AndControlSignOff",
            CanPublishEngineeringResults: false,
            AdvisoryNote: "G3-R isolated prototype per ADR-0009; engineering release remains locked until N2 and B+Control production sign-off.");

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
                LdlInertiaChecks: [],
                MaxPublishedLeftResidual: double.NaN,
                PublishedClusters: []);
            return new G3CertificationEnvelope(runId, _capability, MakeProvenance(ek, eg), attempts, cert, MakePermissions());
        }

        // Live managed/process memory guard enforcing budget.MaxWorkerTreePeakBytes on ALL paths (including n == 1)
        bool CheckManagedMemoryBudget(ulong plannedBytes) =>
            ResourceGuard.CheckCurrentProcessTreeBudget(budget.MaxWorkerTreePeakBytes, plannedBytes, out _, out _);

        // Stage 0A: Pre-cancellation / timeout
        if (ct.IsCancellationRequested)
            return Refuse(SpectrumCertificationStatus.Cancelled, "Cancelled");
        if (DateTime.UtcNow > deadlineUtc)
            return Refuse(SpectrumCertificationStatus.RefusedTimeout, "Timeout");

        // Stage 0B: Live process & managed memory check before allocating working copies (covers scalar n == 1 too!)
        ulong initialPlannedBytes = n == 1 ? 120UL : checked(16UL * (ulong)n * (ulong)n);
        if (!CheckManagedMemoryBudget(initialPlannedBytes))
            return Refuse(SpectrumCertificationStatus.RefusedResourceBudget, $"BudgetExceeded(ManagedProcessMemory>{budget.MaxWorkerTreePeakBytes})");

        // Stage 0C: Finiteness guard
        if (!DenseVerificationMath.AllFinite(kOriginal) || !DenseVerificationMath.AllFinite(kgOriginal))
            return Refuse(SpectrumCertificationStatus.RefusedGuard, "NonFinite");

        // Stage 0D: Scale-invariant symmetry guard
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
                attempts, ref seq, ref maxWorkerWset, ref maxWorkerJob, forceTier3: false, CheckManagedMemoryBudget, ct);
            if (bc is null)
            {
                return Refuse(errStatus, $"Block{bId}Failed({errReason})",
                    kPd: symCls != InputSymmetryClassification.Asymmetric, blkOrders: blockOrders, ek: eK, eg: eG);
            }
            blockResults.Add(bc);
        }

        // Global cross-block assembly & EXACT CERT-R rational boundary cluster closure (fixes boundary.py!)
        int maxBndPasses = 2 * blockIndices.Count + 2;
        var compensatedBlocks = blockResults.Where(x => x.TightEnclosure)
            .Select(x => x.BlockId).ToHashSet();
        string bndStatus = "AmbiguousBoundary";
        int prefixCount = 0;
        List<List<DenseVerificationMath.CertifiedComponentInternal>> pubGroups = [];

        for (int pass = 0; pass < maxBndPasses; pass++)
        {
            var posComps = blockResults.SelectMany(b => b.Components).Where(c => c.Kind == "pos").ToList();
            var (st, pCount, ambigBlocks, groupsOut) = CheckExactBoundaryCertification(posComps, requestedModes);
            // A tighter interval still has to contain the approximate value
            // being published. If not, refine the block instead of assigning
            // a nearby interval to that column or silently changing its value.
            if (st == "Certified" && compensatedBlocks.Count != 0)
            {
                foreach (var component in groupsOut.SelectMany(group => group))
                {
                    int id = component.BlockId;
                    var block = blockResults[id];
                    if (!compensatedBlocks.Contains(id) || block.IsMaxRefined) continue;
                    double lo = component.ExactLambda.LoDoubleDown(), hi = component.ExactLambda.HiDoubleUp();
                    if (component.BlockCols!.All(col => block.Lambdas[col] >= lo && block.Lambdas[col] <= hi)) continue;
                    st = "AmbiguousBoundary";
                    if (ambigBlocks.Add(id))
                        attempts.Add(new(++seq, id, block.Indices.Length, block.Tier, "CompensatedGershgorin",
                            "Prefix", SelectionRuleVersion, "Escalated", "OutsideCompensatedEnclosure",
                            0, 0, 0, null, null, null));
                }
            }
            bndStatus = st;
            prefixCount = pCount;
            pubGroups = groupsOut;
            if (st != "AmbiguousBoundary") break;

            var toRefine = ambigBlocks.Where(bId => !blockResults[bId].IsMaxRefined).OrderBy(x => x).ToList();
            if (toRefine.Count == 0)
            {
                return Refuse(SpectrumCertificationStatus.RefusedMathematical, "AmbiguousClusterBoundary",
                    kPd: symCls != InputSymmetryClassification.Asymmetric, blkOrders: blockOrders, ek: eK, eg: eG);
            }

            foreach (int bId in toRefine)
            {
                int[] ix = blockIndices[bId];
                double[,] kb = DenseVerificationMath.ExtractSubmatrix(kScaled, ix);
                double[,] gb = DenseVerificationMath.ExtractSubmatrix(gScaled, ix);
                var (bKStrict, _, _) = DenseVerificationMath.AuditSymmetry(kb);
                var (bGStrict, _, _) = DenseVerificationMath.AuditSymmetry(gb);
                bool bStrict = bKStrict && bGStrict;
                bool bNear = !bStrict && symCls == InputSymmetryClassification.NearSymmetric;

                // A wide FP64 enclosure can obscure an otherwise well-separated
                // boundary. Re-enclose the SAME full basis once before changing
                // precision. Keep the verified inertia and all final audits.
                var prior = blockResults[bId];
                if (bStrict && prior.Tier == CertificationTier.Tier1SymmetricReciprocalOnline &&
                    compensatedBlocks.Add(bId) && !ct.IsCancellationRequested && DateTime.UtcNow < deadlineUtc)
                {
                    var timer = Stopwatch.StartNew();
                    var tight = DenseVerificationMath.CertifyGershgorinBlock(kb, gb, prior.Left, prior.Right,
                        true, 0, expShift, compensated: true);
                    var tagged = tight.Components.Select(c => c with { BlockId = bId }).ToList();
                    bool usable = tight.Certified && tagged.Sum(c => c.Multiplicity) == ix.Length &&
                        tagged.All(c => c.BlockCols is { } cols && cols.Length == c.Multiplicity &&
                            cols.All(col => prior.Components.Any(old => old.Kind == c.Kind &&
                                old.BlockCols != null && old.BlockCols.Contains(col))));
                    attempts.Add(new(++seq, bId, ix.Length, prior.Tier, "CompensatedGershgorin",
                        "TwoSum+FMA", SelectionRuleVersion, usable ? "Certified" : "Escalated",
                        tight.Certified && !usable ? "ChangedColumnClassification" : tight.Reason, timer.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
                    if (usable)
                    {
                        blockResults[bId] = prior with
                        {
                            Components = tagged, MaxDkSinTheta = tight.MaxDavisKahanSinTheta,
                            Method = prior.Method + "+Compensated"
                        };
                        continue;
                    }
                }

                var (bc, errStatus, errReason) = CertifySingleBlock(
                    bId, ix, kb, gb, expShift, bStrict, bNear, budget, deadlineUtc,
                    attempts, ref seq, ref maxWorkerWset, ref maxWorkerJob, forceTier3: true, CheckManagedMemoryBudget, ct);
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

        // Assemble global full spectrum & vectors, mapping each component's BlockCols -> GlobalCols!
        var fullLambdas = new double[n];
        var fullRight = new double[n, n];
        var fullLeft = new double[n, n];
        var compToGlobalCols = new Dictionary<DenseVerificationMath.CertifiedComponentInternal, int[]>(ReferenceEqualityComparer.Instance);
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
            int fallbackOffset = 0;
            foreach (var comp in bc.Components)
            {
                int[] bCols = comp.BlockCols ?? Enumerable.Range(fallbackOffset, comp.Multiplicity).ToArray();
                fallbackOffset += comp.Multiplicity;
                compToGlobalCols[comp] = bCols.Select(cIdx => col + cIdx).ToArray();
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
        double maxDk = blockResults.Max(b => b.MaxDkSinTheta);
        double worstRel = allComps.Count > 0 ? allComps.Max(c => c.RelBound) : 0.0;
        CertificationTier highestTier = blockResults.Max(b => b.Tier);
        string routeSummary = string.Join("+", blockResults.Select(b => b.Method).Distinct().OrderBy(s => s));

        // MANDATORY FINAL-COLUMN VERIFICATION ON ORIGINAL UNMODIFIED (K, Kg):
        // Recompute original-coordinate normalized homogeneous residuals for EVERY returned right & left column
        // AND verify full-block basis rank (both right & left) before committing ANY result!
        double[,] kOrigT = DenseVerificationMath.Transpose(kOriginal);
        double[,] gOrigT = DenseVerificationMath.Transpose(kgOriginal);
        double[] fullRightRes = DenseVerificationMath.HomogeneousResiduals(kOriginal, kgOriginal, fullLambdas, fullRight);
        double[] fullLeftRes = DenseVerificationMath.HomogeneousResiduals(kOrigT, gOrigT, fullLambdas, fullLeft);
        double maxRR = fullRightRes.All(double.IsFinite) ? fullRightRes.Max() : double.PositiveInfinity;
        double maxRL = fullLeftRes.All(double.IsFinite) ? fullLeftRes.Max() : double.PositiveInfinity;
        if (maxRR > DenseVerificationMath.ResidualTolerance || maxRL > DenseVerificationMath.ResidualTolerance)
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical,
                $"FullSpectrumOriginalResidualExceeded(r={maxRR:E2},l={maxRL:E2})",
                kPd: symCls != InputSymmetryClassification.Asymmetric, blkOrders: blockOrders, ek: eK, eg: eG);
        }

        foreach (var bc in blockResults)
        {
            if (!VerifyNormalizedBasisAndComponentRank(bc.Right, bc.Left, bc.Components))
            {
                return Refuse(SpectrumCertificationStatus.RefusedMathematical,
                    $"FullSpectrumBasisRankDeficient(block={bc.BlockId})",
                    kPd: symCls != InputSymmetryClassification.Asymmetric, blkOrders: blockOrders, ek: eK, eg: eG);
            }
        }

        // Persist FULL untruncated exact rational endpoints (zero truncation!)
        List<CertifiedComponentRecord> compRecords = allComps.Select(c => new CertifiedComponentRecord(
            BlockId: c.BlockId,
            Multiplicity: c.Multiplicity,
            Kind: c.Kind,
            MuLo: c.MuLo,
            MuHi: c.MuHi,
            LambdaLo: c.Kind == "inf" ? double.PositiveInfinity : c.ExactLambda.LoDoubleDown(),
            LambdaHi: c.Kind == "inf" ? double.PositiveInfinity : c.ExactLambda.HiDoubleUp(),
            LambdaMid: c.LambdaMid,
            RelativeBound: c.RelBound,
            ExactLambdaLoRational: c.Kind == "inf" ? "inf" : c.ExactLambda.Lo.ToExactString(),
            ExactLambdaHiRational: c.Kind == "inf" ? "inf" : c.ExactLambda.Hi.ToExactString())).ToList();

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
                LdlInertiaChecks: ldlAll,
                MaxPublishedLeftResidual: double.NaN,
                PublishedClusters: [],
                FullRightVectorsColMajor: DenseVerificationMath.ToColMajor(fullRight),
                FullLeftVectorsColMajor: DenseVerificationMath.ToColMajor(fullLeft));
            return new G3CertificationEnvelope(runId, _capability, MakeProvenance(eK, eG, "ExactPowerOf2"), attempts, certIns, MakePermissions());
        }

        // Extract certified positive prefix DIRECTLY from exact certified pubGroups (never float > FLOOR!)
        var pubGlobalCols = new List<int>(prefixCount);
        foreach (var grp in pubGroups)
        {
            var entries = new List<(ExactRational Lo, ExactRational Hi, double Lam, int GCol)>();
            foreach (var comp in grp)
            {
                foreach (int gc in compToGlobalCols[comp])
                {
                    entries.Add((comp.ExactLambda.Lo, comp.ExactLambda.Hi, fullLambdas[gc], gc));
                }
            }
            entries.Sort((a, b) =>
            {
                int c1 = a.Lo.CompareTo(b.Lo);
                if (c1 != 0) return c1;
                int c2 = a.Hi.CompareTo(b.Hi);
                if (c2 != 0) return c2;
                return a.Lam.CompareTo(b.Lam);
            });
            foreach (var e in entries) pubGlobalCols.Add(e.GCol);
        }

        if (pubGlobalCols.Count != prefixCount)
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical,
                $"ClassificationMismatch(compCols={pubGlobalCols.Count}!=certPrefix={prefixCount})",
                kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        }

        var pubLambdas = new double[prefixCount];
        var pubRight = new double[n, prefixCount];
        var pubLeft = new double[n, prefixCount];
        var colToPubPos = new Dictionary<int, int>(prefixCount);
        for (int j = 0; j < prefixCount; j++)
        {
            int srcCol = pubGlobalCols[j];
            colToPubPos[srcCol] = j;
            pubLambdas[j] = fullLambdas[srcCol];

            double rNormSq = 0.0, lNormSq = 0.0;
            for (int i = 0; i < n; i++)
            {
                rNormSq += fullRight[i, srcCol] * fullRight[i, srcCol];
                lNormSq += fullLeft[i, srcCol] * fullLeft[i, srcCol];
            }
            double rNorm = Math.Sqrt(rNormSq);
            double lNorm = Math.Sqrt(lNormSq);
            if (rNorm <= 0.0 || !double.IsFinite(rNorm) || lNorm <= 0.0 || !double.IsFinite(lNorm))
                return Refuse(SpectrumCertificationStatus.RefusedMathematical, "InvalidPublishedVector", kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
            for (int i = 0; i < n; i++)
            {
                pubRight[i, j] = fullRight[i, srcCol] / rNorm;
                pubLeft[i, j] = fullLeft[i, srcCol] / lNorm;
            }
        }

        // Original-coordinate homogeneous residual check on published prefix (BOTH right AND left!)
        double[] pubRightRes = DenseVerificationMath.HomogeneousResiduals(kOriginal, kgOriginal, pubLambdas, pubRight);
        double[] pubLeftRes = DenseVerificationMath.HomogeneousResiduals(kOrigT, gOrigT, pubLambdas, pubLeft);
        double maxPubRightRes = pubRightRes.All(double.IsFinite) ? pubRightRes.Max() : double.PositiveInfinity;
        double maxPubLeftRes = pubLeftRes.All(double.IsFinite) ? pubLeftRes.Max() : double.PositiveInfinity;
        if (maxPubRightRes > DenseVerificationMath.ResidualTolerance || maxPubLeftRes > DenseVerificationMath.ResidualTolerance)
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical,
                $"PublishedPrefixResidualExceeded(r={maxPubRightRes:E2},l={maxPubLeftRes:E2})",
                kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        }

        // Global exact-cluster SVD rank & subspace verification on published prefix (BOTH right AND left!)
        var (rankOk, clusterErr, minSvdRatio, clusterRecords) = AuditPublishedClustersExact(
            pubLambdas, pubRight, pubLeft, pubRightRes, pubLeftRes, pubGroups, compToGlobalCols, colToPubPos);
        if (!rankOk)
        {
            return Refuse(SpectrumCertificationStatus.RefusedMathematical, clusterErr,
                kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        }

        // Independent Verified LDL^T Inertia check at global prefix cut (StrictSymmetric only)
        if (symCls == InputSymmetryClassification.StrictSymmetric && budget.VerifyLdlInertia && prefixCount < posCount)
        {
            var remainingPos = allComps.Where(c => c.Kind == "pos" && !pubGroups.Any(g => g.Contains(c)))
                .OrderBy(c => c.ExactLambda.Lo).ToList();
            if (remainingPos.Count > 0)
            {
                ExactRational lastHi = pubGroups[^1].Max(c => c.ExactLambda.Hi);
                ExactRational nextLo = remainingPos[0].ExactLambda.Lo;
                double lamCut = (lastHi + nextLo).ScaleByPowerOfTwo(-1).ToDoubleNearest();
                double muCut = Math.ScaleB(1.0 / lamCut, expShift);
                if (double.IsFinite(muCut) && muCut > 0.0)
                {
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
            }
        }

        // Final pre-commit cancellation, timeout & process memory budget check per B2 abi.md
        if (ct.IsCancellationRequested)
            return Refuse(SpectrumCertificationStatus.Cancelled, "CancelledBeforeCommit", kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        if (DateTime.UtcNow > deadlineUtc)
            return Refuse(SpectrumCertificationStatus.RefusedTimeout, "TimeoutBeforeCommit", kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);
        if (!CheckManagedMemoryBudget(0UL))
            return Refuse(SpectrumCertificationStatus.RefusedResourceBudget, $"BudgetExceeded(ProcessMemoryBeforeCommit>{budget.MaxWorkerTreePeakBytes})", kPd: true, blkOrders: blockOrders, ek: eK, eg: eG);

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
            MaxPublishedResidual: maxPubRightRes,
            WorstLambdaRelativeBound: worstRel,
            MinPublishedClusterSvdRatio: minSvdRatio,
            MaxDavisKahanSinTheta: maxDk,
            TotalElapsedMilliseconds: swTotal.Elapsed.TotalMilliseconds,
            WorkerPeakWorkingSetBytes: maxWorkerWset,
            WorkerPeakJobCommitBytes: maxWorkerJob,
            PublishedLambdas: pubLambdas,
            PublishedVectorsColMajor: DenseVerificationMath.ToColMajor(pubRight),
            FullLambdas: fullLambdas,
            Components: compRecords,
            LdlInertiaChecks: ldlAll,
            MaxPublishedLeftResidual: maxPubLeftRes,
            PublishedClusters: clusterRecords,
            PublishedLeftVectorsColMajor: DenseVerificationMath.ToColMajor(pubLeft),
            FullRightVectorsColMajor: DenseVerificationMath.ToColMajor(fullRight),
            FullLeftVectorsColMajor: DenseVerificationMath.ToColMajor(fullLeft));

        return new G3CertificationEnvelope(runId, _capability, MakeProvenance(eK, eG, "ExactPowerOf2"), attempts, certOk, MakePermissions());
    }

    /// <summary>
    /// Exact rational boundary cluster certification across all blocks (exact port of CERT-R intervals.py).
    /// Handles arbitrary ordering, cross-block overlapping super-groups, exact 1/10^6 sides &amp; equality,
    /// chained clusters, and internal multi-root cluster width checks.
    /// </summary>
    public static (string Status, int PrefixCount, HashSet<int> AmbiguousBlocks,
        List<List<DenseVerificationMath.CertifiedComponentInternal>> PublishedGroups)
        CheckExactBoundaryCertification(List<DenseVerificationMath.CertifiedComponentInternal> posComps, int request)
    {
        int totalPos = posComps.Sum(c => c.Multiplicity);
        if (totalPos < request)
            return ("Insufficient", totalPos, [], []);

        var ordered = posComps
            .OrderBy(c => c.ExactLambda.Lo)
            .ThenBy(c => c.ExactLambda.Hi)
            .ThenBy(c => c.BlockId)
            .ToList();

        // Merge touching/overlapping exact intervals into strictly separated super-groups
        var groups = new List<List<DenseVerificationMath.CertifiedComponentInternal>>();
        var cur = new List<DenseVerificationMath.CertifiedComponentInternal> { ordered[0] };
        ExactRational curHi = ordered[0].ExactLambda.Hi;
        for (int i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].ExactLambda.Lo <= curHi)
            {
                cur.Add(ordered[i]);
                if (ordered[i].ExactLambda.Hi > curHi) curHi = ordered[i].ExactLambda.Hi;
            }
            else
            {
                groups.Add(cur);
                cur = [ordered[i]];
                curHi = ordered[i].ExactLambda.Hi;
            }
        }
        groups.Add(cur);

        static (int Mult, ExactRational LoMin, ExactRational LoMax, ExactRational HiMin, ExactRational HiMax)
            GroupBounds(List<DenseVerificationMath.CertifiedComponentInternal> grp)
        {
            int mult = 0;
            ExactRational loMin = grp[0].ExactLambda.Lo, loMax = grp[0].ExactLambda.Lo;
            ExactRational hiMin = grp[0].ExactLambda.Hi, hiMax = grp[0].ExactLambda.Hi;
            foreach (var c in grp)
            {
                mult += c.Multiplicity;
                if (c.ExactLambda.Lo < loMin) loMin = c.ExactLambda.Lo;
                if (c.ExactLambda.Lo > loMax) loMax = c.ExactLambda.Lo;
                if (c.ExactLambda.Hi < hiMin) hiMin = c.ExactLambda.Hi;
                if (c.ExactLambda.Hi > hiMax) hiMax = c.ExactLambda.Hi;
            }
            return (mult, loMin, loMax, hiMin, hiMax);
        }

        static (string Status, int PrefixCount, HashSet<int> AmbiguousBlocks,
            List<List<DenseVerificationMath.CertifiedComponentInternal>> PublishedGroups)
            VerifyPrefixInternalRelations(List<List<DenseVerificationMath.CertifiedComponentInternal>> prefixGroups, int prefixCum)
        {
            // Verify EVERY multi-root group inside the published prefix is internally clustered within 10^-6
            // AND EVERY adjacent pair inside the published prefix is proven either "same" or "separated" (NEVER "ambiguous"!)
            for (int i = 0; i < prefixGroups.Count; i++)
            {
                var (multI, loMinI, _, _, hiMaxI) = GroupBounds(prefixGroups[i]);
                if (multI > 1 && !ExactInterval.GroupInternallyClustered(loMinI, hiMaxI, ExactRational.ClusterGapThreshold))
                {
                    return ("AmbiguousBoundary", prefixCum, prefixGroups[i].Select(c => c.BlockId).ToHashSet(), []);
                }
            }
            for (int i = 0; i + 1 < prefixGroups.Count; i++)
            {
                var (_, _, curLoMax, _, curHiMax) = GroupBounds(prefixGroups[i]);
                var (_, nxtLoMin, _, nxtHiMin, _) = GroupBounds(prefixGroups[i + 1]);
                string verdict = ExactInterval.IntervalWithinClusterGap(
                    curLoMax, curHiMax, nxtLoMin, nxtHiMin, ExactRational.ClusterGapThreshold);
                if (verdict == "ambiguous")
                {
                    var involved = new HashSet<int>();
                    foreach (var m in prefixGroups[i]) involved.Add(m.BlockId);
                    foreach (var m in prefixGroups[i + 1]) involved.Add(m.BlockId);
                    return ("AmbiguousBoundary", prefixCum, involved, []);
                }
            }
            return ("Certified", prefixCum, [], prefixGroups);
        }

        int cum = 0;
        int gIdx = 0;
        while (gIdx < groups.Count)
        {
            var (multG, loMinG, _, _, hiMaxG) = GroupBounds(groups[gIdx]);
            int prevCum = cum;
            cum += multG;

            if (cum >= request)
            {
                // If request cuts STRICTLY INSIDE this multi-root group, prove all roots inside it
                // are guaranteed within 10^-6 of each other; otherwise it might contain a separation!
                if (prevCum < request && request < cum && multG > 1)
                {
                    if (!ExactInterval.GroupInternallyClustered(loMinG, hiMaxG, ExactRational.ClusterGapThreshold))
                        return ("AmbiguousBoundary", cum, groups[gIdx].Select(c => c.BlockId).ToHashSet(), []);
                }

                // Walk forward across chained clusters until a proven separation or end of spectrum
                while (gIdx + 1 < groups.Count)
                {
                    var (_, _, curLoMax, _, curHiMax) = GroupBounds(groups[gIdx]);
                    var (nxtMult, nxtLoMin, _, nxtHiMin, nxtHiMax) = GroupBounds(groups[gIdx + 1]);

                    string verdict = ExactInterval.IntervalWithinClusterGap(
                        curLoMax, curHiMax, nxtLoMin, nxtHiMin, ExactRational.ClusterGapThreshold);

                    if (verdict == "separated")
                        return VerifyPrefixInternalRelations(groups.Take(gIdx + 1).ToList(), cum);
                    if (verdict == "same")
                    {
                        if (nxtMult > 1 && !ExactInterval.GroupInternallyClustered(nxtLoMin, nxtHiMax, ExactRational.ClusterGapThreshold))
                            return ("AmbiguousBoundary", cum, groups[gIdx + 1].Select(c => c.BlockId).ToHashSet(), []);
                        gIdx++;
                        cum += nxtMult;
                        continue;
                    }

                    var involved = new HashSet<int>();
                    foreach (var m in groups[gIdx]) involved.Add(m.BlockId);
                    foreach (var m in groups[gIdx + 1]) involved.Add(m.BlockId);
                    return ("AmbiguousBoundary", cum, involved, []);
                }

                return VerifyPrefixInternalRelations(groups.Take(gIdx + 1).ToList(), cum);
            }
            gIdx++;
        }

        return VerifyPrefixInternalRelations(groups, cum);
    }

    private static (bool Ok, List<List<DenseVerificationMath.CertifiedComponentInternal>> Clusters) PartitionPublishedClustersExact(
        List<List<DenseVerificationMath.CertifiedComponentInternal>> publishedGroups)
    {
        if (publishedGroups.Count == 0) return (true, []);
        var clusters = new List<List<DenseVerificationMath.CertifiedComponentInternal>> { new(publishedGroups[0]) };
        var prevGrp = publishedGroups[0];
        for (int i = 1; i < publishedGroups.Count; i++)
        {
            var grp = publishedGroups[i];
            ExactRational curLoMax = prevGrp.Max(c => c.ExactLambda.Lo);
            ExactRational curHiMax = prevGrp.Max(c => c.ExactLambda.Hi);
            ExactRational nxtLoMin = grp.Min(c => c.ExactLambda.Lo);
            ExactRational nxtHiMin = grp.Min(c => c.ExactLambda.Hi);
            string verdict = ExactInterval.IntervalWithinClusterGap(
                curLoMax, curHiMax, nxtLoMin, nxtHiMin, ExactRational.ClusterGapThreshold);
            if (verdict == "separated")
                clusters.Add(new List<DenseVerificationMath.CertifiedComponentInternal>(grp));
            else if (verdict == "same")
                clusters[^1].AddRange(grp);
            else
                return (false, []);
            prevGrp = grp;
        }
        return (true, clusters);
    }

    private static (bool RankOk, string ErrorReason, double MinRatio, List<PublishedClusterRecord> Records) AuditPublishedClustersExact(
        double[] pubLambdas,
        double[,] pubRight,
        double[,] pubLeft,
        double[] pubRightRes,
        double[] pubLeftRes,
        List<List<DenseVerificationMath.CertifiedComponentInternal>> pubGroups,
        Dictionary<DenseVerificationMath.CertifiedComponentInternal, int[]> compToGlobalCols,
        Dictionary<int, int> colToPubPos)
    {
        int n = pubRight.GetLength(0);
        var (partOk, clusters) = PartitionPublishedClustersExact(pubGroups);
        if (!partOk)
            return (false, "AmbiguousInternalCluster", 0.0, []);

        double minRatio = 1.0;
        var records = new List<PublishedClusterRecord>(clusters.Count);

        for (int ci = 0; ci < clusters.Count; ci++)
        {
            var clComps = clusters[ci];
            var posIdxs = new List<int>();
            foreach (var c in clComps)
                foreach (int gc in compToGlobalCols[c])
                    posIdxs.Add(colToPubPos[gc]);
            posIdxs.Sort();

            int k = posIdxs.Count;
            var subR = new double[n, k];
            var subL = new double[n, k];
            for (int j = 0; j < k; j++)
            {
                int p = posIdxs[j];
                for (int i = 0; i < n; i++)
                {
                    subR[i, j] = pubRight[i, p];
                    subL[i, j] = pubLeft[i, p];
                }
            }

            double[] svR = DenseVerificationMath.SingularValues(subR);
            double[] svL = DenseVerificationMath.SingularValues(subL);
            if (svR.Length == 0 || svR[0] == 0.0 || !svR.All(double.IsFinite))
                return (false, "ClusterRightRankDeficient(0)", 0.0, records);
            if (svL.Length == 0 || svL[0] == 0.0 || !svL.All(double.IsFinite))
                return (false, "ClusterLeftRankDeficient(0)", 0.0, records);

            double ratioR = svR[^1] / svR[0];
            double ratioL = svL[^1] / svL[0];
            double ratio = Math.Min(ratioR, ratioL);
            int numRank = svR.Count(s => s > DenseVerificationMath.RankRatioTolerance * svR[0]);
            if (k > 1 && ratio < minRatio) minRatio = ratio;

            string projSha = DenseVerificationMath.OrthonormalProjectorSha256(subR);
            ExactRational loQ = clComps.Min(c => c.ExactLambda.Lo);
            ExactRational hiQ = clComps.Max(c => c.ExactLambda.Hi);
            var clIv = new ExactInterval(loQ, hiQ);

            records.Add(new PublishedClusterRecord(
                ClusterIndex: ci,
                ModeIndices1Based: posIdxs.Select(p => p + 1).ToArray(),
                Multiplicity: k,
                LambdaLoDown: clIv.LoDoubleDown(),
                LambdaHiUp: clIv.HiDoubleUp(),
                LambdaMidValues: posIdxs.Select(p => pubLambdas[p]).ToArray(),
                ExactIntervalStr: clIv.ToCompactString(),
                MaxRightResidual: posIdxs.Max(p => pubRightRes[p]),
                MaxLeftResidual: posIdxs.Max(p => pubLeftRes[p]),
                SvdSingularValues: svR,
                SvdRankRatio: ratio,
                NumericRank: numRank,
                SubspaceProjectorSha256: projSha));

            if (k > 1 && ratio <= DenseVerificationMath.RankRatioTolerance)
                return (false, $"ClusterRankDeficient({ratio:E2})", ratio, records);
        }

        return (true, "OK", minRatio, records);
    }

    private static bool VerifyNormalizedBasisAndComponentRank(
        double[,] rightMat,
        double[,] leftMat,
        List<DenseVerificationMath.CertifiedComponentInternal> comps)
    {
        int n = rightMat.GetLength(0);
        var rNorm = new double[n, n];
        var lNorm = new double[n, n];
        for (int j = 0; j < n; j++)
        {
            double rs = 0.0, ls = 0.0;
            for (int i = 0; i < n; i++)
            {
                double rv = rightMat[i, j], lv = leftMat[i, j];
                if (!double.IsFinite(rv) || !double.IsFinite(lv)) return false;
                rs += rv * rv;
                ls += lv * lv;
            }
            double rn = Math.Sqrt(rs), ln = Math.Sqrt(ls);
            if (rn <= 0.0 || !double.IsFinite(rn) || ln <= 0.0 || !double.IsFinite(ln)) return false;
            for (int i = 0; i < n; i++)
            {
                rNorm[i, j] = rightMat[i, j] / rn;
                lNorm[i, j] = leftMat[i, j] / ln;
            }
        }

        if (n > 1)
        {
            double[] svR = DenseVerificationMath.SingularValues(rNorm);
            // Tier 1 hands us the very same array for both bases. Reuse only by
            // reference identity within this check. QZ generally has distinct bases.
            double[] svL = ReferenceEquals(rightMat, leftMat) ? svR : DenseVerificationMath.SingularValues(lNorm);
            if (svR.Length < n || svR[0] <= 0.0 || !svR.All(double.IsFinite) || svR[^1] / svR[0] <= DenseVerificationMath.RankRatioTolerance)
                return false;
            if (svL.Length < n || svL[0] <= 0.0 || !svL.All(double.IsFinite) || svL[^1] / svL[0] <= DenseVerificationMath.RankRatioTolerance)
                return false;
        }

        foreach (var c in comps)
        {
            if (c.Multiplicity <= 1 || c.BlockCols is null) continue;
            int k = c.BlockCols.Length;
            var subR = new double[n, k];
            var subL = new double[n, k];
            for (int j = 0; j < k; j++)
            {
                int col = c.BlockCols[j];
                for (int i = 0; i < n; i++)
                {
                    subR[i, j] = rNorm[i, col];
                    subL[i, j] = lNorm[i, col];
                }
            }
            double[] svR = DenseVerificationMath.SingularValues(subR);
            double[] svL = DenseVerificationMath.SingularValues(subL);
            if (svR.Length < k || svR[0] <= 0.0 || svR[^1] / svR[0] <= DenseVerificationMath.RankRatioTolerance) return false;
            if (svL.Length < k || svL[0] <= 0.0 || svL[^1] / svL[0] <= DenseVerificationMath.RankRatioTolerance) return false;
        }
        return true;
    }

    private static SpectrumCertificationStatus RecordNativeFailure(List<SolverAttemptRecord> attempts, ref int sequence,
        int block, int order, CertificationTier tier, NativeOp operation, NativeRunResponse response, G3BudgetV1 budget)
    {
        bool allocFailed = response.ReturnCode == (int)NativeReturnCode.AllocFailed;
        string reason = allocFailed ? $"NativeAllocFailed({response.FailureStage},{operation})"
            : response.ErrorMessage ?? "NativeCapacityOrBudgetError";
        attempts.Add(new SolverAttemptRecord(++sequence, block, order, tier, operation == NativeOp.Dsygvd ? "DSYGVD" : "DGGEVX-N",
            response.FailureStage, SelectionRuleVersion, "Refused", reason, response.ElapsedMilliseconds, response.WorkBytes,
            response.WorkerPeakWorkingSetBytes, response.ReturnCode, response.LapackInfo, null)
        {
            NativeFailure = new(response.FailureStage, operation, order, budget.MaxExplicitFp64StageBytes,
                budget.MaxWorkCapBytes, budget.MaxWorkerTreePeakBytes, response.WorkBytes,
                allocFailed ? 0UL : null, null)
        });
        return allocFailed ? SpectrumCertificationStatus.RefusedNativeAllocation : SpectrumCertificationStatus.RefusedResourceBudget;
    }

    private static int ComputeNativeCallTimeoutMs(G3BudgetV1 budget, DateTime deadlineUtc)
    {
        if (budget.SingleFp64TimeoutMs <= 0)
            return 0;
        double pairRemMs = (deadlineUtc - DateTime.UtcNow).TotalMilliseconds;
        if (pairRemMs <= 0.0)
            return 0;
        return (int)Math.Min(budget.SingleFp64TimeoutMs, Math.Ceiling(pairRemMs));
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
        List<LdlInertiaCheckRecord> LdlChecks,
        bool IsMaxRefined, bool TightEnclosure = false);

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
        Func<ulong, bool> checkManagedMemoryBudget,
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
                new ExactInterval(ExactRational.Zero, ExactRational.Zero), double.PositiveInfinity, 0.0,
                BlockCols: Enumerable.Range(0, nb).ToArray());
            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier0GuardOrExactZero, "ExactZeroG",
                "ZeroGWithProvenPDK", SelectionRuleVersion, "Certified", "ZeroGeometricBlock", 0.0, 0, 0, null, null, null));
            return (new BlockCertInternal(blockId, indices, CertificationTier.Tier0GuardOrExactZero, "ExactZeroG",
                vals, eye, eye, [comp], 0.0, 0.0, 0.0, [], IsMaxRefined: true),
                SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
        }

        // Tier 1: Exact 1x1 block using ExactRational (exact zero-error ratio, immune to boundary.py!)
        if (nb == 1)
        {
            var sw1 = Stopwatch.StartNew();
            ExactRational kq = ExactRational.FromDoubleExact(kBlk[0, 0]);
            ExactRational gq = ExactRational.FromDoubleExact(gBlk[0, 0]);
            ExactRational lamQ = (kq / gq).ScaleByPowerOfTwo(expShift);
            ExactInterval lamIv = ExactInterval.FromPoint(lamQ);
            string kind = lamIv.ClassifyAgainstFloor();
            double lamD = lamQ.ToDoubleNearest();
            if (kind is "zero_straddle" or "floor_straddle" || !double.IsFinite(lamD) || lamD == 0.0)
                return (null, SpectrumCertificationStatus.RefusedMathematical, "Unsafe1x1Root");

            ExactRational muQ = gq / kq;
            var comp = new DenseVerificationMath.CertifiedComponentInternal(
                blockId, 1, kind, muQ.ToDoubleDown(), muQ.ToDoubleUp(),
                lamIv, lamD, 0.0, BlockCols: [0]);
            var one = new double[,] { { 1.0 } };
            attempts.Add(new(++seq, blockId, 1, CertificationTier.Tier1SymmetricReciprocalOnline, "ExactScalar1x1",
                "ExactRationalRatio", SelectionRuleVersion, "Certified", "ExactScalar", sw1.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
            return (new BlockCertInternal(blockId, indices, CertificationTier.Tier1SymmetricReciprocalOnline, "ExactScalar1x1",
                [lamD], one, one, [comp], 0.0, 0.0, 0.0, [], IsMaxRefined: true),
                SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
        }

        double[,] kBlkT = DenseVerificationMath.Transpose(kBlk);
        double[,] gBlkT = DenseVerificationMath.Transpose(gBlk);

        double[,]? seedU = null;
        double[,]? seedV = null;
        int provenNullity = 0;
        // A reflection proves only a lower bound. Selecting the nearest
        // reciprocal columns supplies candidates. Require the original
        // pencil's certified disk multiplicity and column set to match.
        int nullityBound = (nearSym || strictSym) && budget.AllowInvolutionDecomp && nb > budget.MaxExactBlockOrder
            ? ReflectedNullity.LowerBound(gBlk) : 0;

        // -------------------------------------------------------------------
        // TIER 1: Native DSYGVD (op=1) + Exact-Interval Gershgorin + Verified LDL^T
        // -------------------------------------------------------------------
        if (strictSym || nearSym)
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
                for (int i = 0; i < nb; i++)
                    for (int j = i + 1; j < nb; j++)
                    {
                        ka[j, i] = ka[i, j];
                        ga[j, i] = ga[i, j];
                    }

                NativeRunResponse res1;
                try
                {
                    int remMs = ComputeNativeCallTimeoutMs(budget, deadlineUtc);
                    if (remMs <= 0)
                    {
                        attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, "DSYGVD",
                            $"timeoutMs={budget.SingleFp64TimeoutMs}", SelectionRuleVersion, "Timeout",
                            "SingleNativeStageTimeout(<=0ms)", sw.Elapsed.TotalMilliseconds, 0, 0, null, null, "AbortedOnSingleNativeTimeout"));
                        return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier1");
                    }
                    res1 = _native.Run(NativeOp.Dsygvd, nb, nb,
                        DenseVerificationMath.ToColMajor(ka),
                        DenseVerificationMath.ToColMajor(ga),
                        budget.MaxWorkCapBytes, remMs, ct);
                }
                catch (OperationCanceledException) { return (null, SpectrumCertificationStatus.Cancelled, "CancelledInTier1"); }
                catch (TimeoutException ex)
                {
                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, "DSYGVD",
                        $"timeoutMs={budget.SingleFp64TimeoutMs}", SelectionRuleVersion, "Timeout",
                        ex.Message, sw.Elapsed.TotalMilliseconds, 0, 0, null, null, "AbortedOnSingleNativeTimeout"));
                    return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier1");
                }

                maxWorkerWset = Math.Max(maxWorkerWset, res1.WorkerPeakWorkingSetBytes);
                maxWorkerJob = Math.Max(maxWorkerJob, res1.WorkerPeakJobCommitBytes);

                if (res1.ReturnCode is (int)NativeReturnCode.CapacityOrBudgetError or (int)NativeReturnCode.AllocFailed)
                {
                    var status = RecordNativeFailure(attempts, ref seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, NativeOp.Dsygvd, res1, budget);
                    return (null, status, attempts[^1].ReasonCode);
                }

                if (res1.ReturnCode == 0 && res1.OutputBuffer is not null)
                {
                    double[] outBuf = res1.OutputBuffer;
                    var mu = new double[nb];
                    var lamScaled = new double[nb];
                    var lamCand = new double[nb];
                    var vMat = new double[nb, nb];
                    int vrOff = 7 * nb + 2 + nb * nb;
                    for (int j = 0; j < nb; j++)
                    {
                        mu[j] = outBuf[2 * nb + j];
                        lamScaled[j] = mu[j] != 0.0 ? (1.0 / mu[j]) : double.PositiveInfinity;
                        lamCand[j] = mu[j] != 0.0 ? Math.ScaleB(1.0 / mu[j], expShift) : double.PositiveInfinity;
                        for (int i = 0; i < nb; i++)
                            vMat[i, j] = scale[i] * outBuf[vrOff + i + j * nb];
                    }
                    seedU = vMat;
                    seedV = vMat;

                    if (!forceTier3)
                    {
                        if (nullityBound > 0)
                            foreach (int col in Enumerable.Range(0, nb).OrderBy(i => Math.Abs(mu[i])).Take(nullityBound))
                                lamScaled[col] = lamCand[col] = double.PositiveInfinity;
                        double[] rRight = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, lamScaled, vMat);
                        double[] rLeft = strictSym ? rRight : DenseVerificationMath.HomogeneousResidualsScaled(kBlkT, gBlkT, lamScaled, vMat);
                        double maxRR = rRight.All(double.IsFinite) ? rRight.Max() : double.PositiveInfinity;
                        double maxRL = rLeft.All(double.IsFinite) ? rLeft.Max() : double.PositiveInfinity;

                        // 1e-10 selects a refinement attempt only. The normal
                        // acceptance checks (including the original pencil) follow.
                        int corrections = 0;
                        while (strictSym && nb > 32 &&
                            maxRR > 1e-10 &&
                            corrections < 3 && budget.AllowTier3 && budget.MaxCertPrecisionBits >= 288 &&
                            !ct.IsCancellationRequested && DateTime.UtcNow < deadlineUtc &&
                            checkManagedMemoryBudget(12UL * 48 * (ulong)nb * (ulong)nb))
                        {
                            corrections++;
                            vMat = HighPrecisionCertifier.CorrectSeed(kBlk, gBlk, vMat, mu, ct);
                            for (int j = 0; j < nb; j++)
                            {
                                lamScaled[j] = 1 / mu[j];
                                lamCand[j] = Math.ScaleB(lamScaled[j], expShift);
                            }
                            foreach (int col in Enumerable.Range(0, nb).OrderBy(i => Math.Abs(mu[i])).Take(nullityBound))
                                lamScaled[col] = lamCand[col] = double.PositiveInfinity;
                            rRight = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, lamScaled, vMat);
                            maxRR = maxRL = rRight.All(double.IsFinite) ? rRight.Max() : double.PositiveInfinity;
                        }
                        if (maxRR > DenseVerificationMath.ResidualTolerance || maxRL > DenseVerificationMath.ResidualTolerance)
                        {
                            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, "DSYGVD",
                                "ITYPE=1,JOBZ=V,UPLO=L,Pow2DiagScale", SelectionRuleVersion, "Escalated",
                                $"ResidualExceeded(r={maxRR:E2},l={maxRL:E2})", sw.Elapsed.TotalMilliseconds,
                                res1.WorkBytes, res1.WorkerPeakWorkingSetBytes, res1.ReturnCode, res1.LapackInfo, "EscalateToTier2DGGEVX"));
                        }
                        else
                        {
                            bool compensated = nullityBound > 0 || corrections > 0;
                            var gRes = DenseVerificationMath.CertifyGershgorinBlock(kBlk, gBlk, vMat, vMat, strictSym,
                                nullityBound, expShift, compensated);
                            if (!gRes.Certified && strictSym && !compensated && nb > 32)
                            {
                                compensated = true;
                                gRes = DenseVerificationMath.CertifyGershgorinBlock(kBlk, gBlk, vMat, vMat, true, 0, expShift, true);
                            }
                            if (nullityBound > 0 && gRes.Certified && !ReflectedNullity.Matches(gRes, lamCand, nullityBound))
                                gRes = gRes with { Certified = false, Reason = "ReflectionColumnMismatch" };
                            bool refined = false;
                            if (!gRes.Certified && strictSym && nullityBound == 0 && nb > 32 && budget.AllowTier3 &&
                                budget.MaxCertPrecisionBits >= 288 && budget.VerifyLdlInertia &&
                                checkManagedMemoryBudget(12UL * 48 * (ulong)nb * (ulong)nb) &&
                                HighPrecisionCertifier.RefineSmallReciprocals(kBlk, gBlk, mu, vMat, expShift,
                                    deadlineUtc, ct, out var improved, out var roots) is { } proof)
                            {
                                var scaled = roots.Select(x => Math.ScaleB(x, -expShift)).ToArray();
                                var residuals = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, scaled, improved);
                                if (residuals.All(r => double.IsFinite(r) && r <= DenseVerificationMath.ResidualTolerance))
                                {
                                    refined = true;
                                    gRes = proof;
                                    vMat = improved;
                                    lamCand = roots;
                                    maxRR = maxRL = residuals.Max();
                                }
                            }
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
                                    var (v0, nn0, np0, b0, m0) = refined || nullityBound > 0
                                        ? IntervalInertia.Check(gBlk, deadlineUtc, ct, nullityBound)
                                        : DenseVerificationMath.VerifiedLdlInertia(kBlk, gBlk, 0.0);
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
                                    string mTag = nullityBound > 0 ? "DSYGVD+ExactAntiReflection+Gershgorin" : refined ? "DSYGVD+SmallReciprocals288+Gershgorin+IntervalLDL" :
                                        ldlChecks.Count > 0 ? "DSYGVD+Gershgorin+VerifiedLDL" : "DSYGVD+Gershgorin";
                                    if (corrections > 0) mTag += $"+CorrectedSeed({corrections})";
                                    if (compensated) mTag += "+Compensated";
                                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier1SymmetricReciprocalOnline, mTag,
                                        "ITYPE=1,JOBZ=V,UPLO=L,Pow2DiagScale", SelectionRuleVersion, "Certified",
                                        gRes.Reason, sw.Elapsed.TotalMilliseconds,
                                        res1.WorkBytes, res1.WorkerPeakWorkingSetBytes, res1.ReturnCode, res1.LapackInfo, null));
                                    return (new BlockCertInternal(blockId, indices, CertificationTier.Tier1SymmetricReciprocalOnline, mTag,
                                        lamCand, vMat, vMat, tagged, maxRR, maxRL, gRes.MaxDavisKahanSinTheta, ldlChecks, IsMaxRefined: false, TightEnclosure: refined || compensated),
                                        SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
                                }
                            }
                        }
                    }
                }
                else if (!forceTier3)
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
        if (!forceTier3 || seedV is null)
        {
            var sw2 = Stopwatch.StartNew();
            NativeRunResponse res2;
            try
            {
                int remMs = ComputeNativeCallTimeoutMs(budget, deadlineUtc);
                if (remMs <= 0)
                {
                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                        $"timeoutMs={budget.SingleFp64TimeoutMs}", SelectionRuleVersion, "Timeout",
                        "SingleNativeStageTimeout(<=0ms)", sw2.Elapsed.TotalMilliseconds, 0, 0, null, null, "AbortedOnSingleNativeTimeout"));
                    return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier2");
                }
                res2 = _native.Run(NativeOp.DggevxN, nb, nb,
                    DenseVerificationMath.ToColMajor(kBlk),
                    DenseVerificationMath.ToColMajor(gBlk),
                    budget.MaxWorkCapBytes, remMs, ct);
            }
            catch (OperationCanceledException) { return (null, SpectrumCertificationStatus.Cancelled, "CancelledInTier2"); }
            catch (TimeoutException ex)
            {
                attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                    $"timeoutMs={budget.SingleFp64TimeoutMs}", SelectionRuleVersion, "Timeout",
                    ex.Message, sw2.Elapsed.TotalMilliseconds, 0, 0, null, null, "AbortedOnSingleNativeTimeout"));
                return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier2");
            }

            maxWorkerWset = Math.Max(maxWorkerWset, res2.WorkerPeakWorkingSetBytes);
            maxWorkerJob = Math.Max(maxWorkerJob, res2.WorkerPeakJobCommitBytes);

            if (res2.ReturnCode is (int)NativeReturnCode.CapacityOrBudgetError or (int)NativeReturnCode.AllocFailed)
            {
                var status = RecordNativeFailure(attempts, ref seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, NativeOp.DggevxN, res2, budget);
                return (null, status, attempts[^1].ReasonCode);
            }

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

                if (!hasComplex && seedV is null)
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
                    var lamScaled = new double[nb];
                    var lamCand = new double[nb];
                    bool hasZeroOverZero = false;
                    bool hasZeroOrTinyBeta = false;
                    for (int j = 0; j < nb; j++)
                    {
                        if (ar[j] == 0.0 && be[j] == 0.0) { hasZeroOverZero = true; break; }
                        if (be[j] == 0.0)
                        {
                            lamScaled[j] = double.PositiveInfinity;
                            lamCand[j] = double.PositiveInfinity;
                            hasZeroOrTinyBeta = true;
                        }
                        else
                        {
                            double q = ar[j] / be[j];
                            lamScaled[j] = q;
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
                                        lamScaled[targetCol] = double.PositiveInfinity;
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
                            else if (nullityBound > 0)
                            {
                                foreach (int col in Enumerable.Range(0, nb)
                                    .OrderBy(j => ar[j] == 0 ? double.PositiveInfinity : Math.Abs(be[j] / ar[j]))
                                    .Take(nullityBound))
                                    lamScaled[col] = lamCand[col] = double.PositiveInfinity;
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
                            double[] rRight = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, lamScaled, vr);
                            double[] rLeft = DenseVerificationMath.HomogeneousResidualsScaled(kBlkT, gBlkT, lamScaled, vl);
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
                                    // Prefer DSYGVD seed on NearSymmetric blocks with zero nullity (better conditioned!)
                                    if (seedV is null || provenNullity > 0 || (!strictSym && !nearSym))
                                    {
                                        seedU = uBio;
                                        seedV = vBio;
                                    }

                                    // Enclose on the biorthogonal basis before the original QZ
                                    // columns may be selected for their lower residuals.
                                    var gRes = DenseVerificationMath.CertifyGershgorinBlock(kBlk, gBlk, uBio, vBio,
                                        strictSym, Math.Max(provenNullity, nullityBound), expShift,
                                        compensated: (strictSym || nearSym) && nb > 32);
                                    if (nullityBound > 0 && gRes.Certified && !ReflectedNullity.Matches(gRes, lamCand, nullityBound))
                                        gRes = gRes with { Certified = false, Reason = "ReflectionColumnMismatch" };
                                    if (gRes.Certified && (strictSym || nearSym) && nb > 32 && budget.AllowTier3 &&
                                        budget.MaxCertPrecisionBits >= 288 && provenNullity == 0)
                                    {
                                        bool changed = false;
                                        foreach (var component in gRes.Components)
                                        {
                                            if (component.Kind == "inf") continue;
                                            double lo = component.ExactLambda.LoDoubleDown();
                                            double hi = component.ExactLambda.HiDoubleUp();
                                            foreach (int j in component.BlockCols!)
                                            {
                                                if (lamCand[j] >= lo && lamCand[j] <= hi) continue;
                                                if (ct.IsCancellationRequested || DateTime.UtcNow > deadlineUtc) break;
                                                double trial = HighPrecisionCertifier.ReciprocalRayleigh(kBlk, gBlk, vr, j, strictSym ? null : vl);
                                                double candidate = Math.ScaleB(trial, expShift);
                                                if (!double.IsFinite(candidate) || candidate < lo || candidate > hi) continue;
                                                lamScaled[j] = trial;
                                                lamCand[j] = candidate;
                                                changed = true;
                                            }
                                        }
                                        if (changed)
                                        {
                                            rRight = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, lamScaled, vr);
                                            rLeft = DenseVerificationMath.HomogeneousResidualsScaled(kBlkT, gBlkT, lamScaled, vl);
                                            maxRR = rRight.All(double.IsFinite) ? rRight.Max() : double.PositiveInfinity;
                                            maxRL = rLeft.All(double.IsFinite) ? rLeft.Max() : double.PositiveInfinity;
                                        }
                                    }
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
                                        // Recompute exact residuals on the ACTUAL returned candidate columns AFTER Biorthonormalize!
                                        // Biorthonormalize (U <- U * M_all^-T) can mix left eigenvectors across distinct roots;
                                        // never reuse pre-biorthogonalization residuals!
                                        double[] rRightBio = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, lamScaled, vBio);
                                        double[] rLeftBio = DenseVerificationMath.HomogeneousResidualsScaled(kBlkT, gBlkT, lamScaled, uBio);
                                        double maxRRBio = rRightBio.All(double.IsFinite) ? rRightBio.Max() : double.PositiveInfinity;
                                        double maxRLBio = rLeftBio.All(double.IsFinite) ? rLeftBio.Max() : double.PositiveInfinity;

                                        var tagged = gRes.Components.Select(c => c with { BlockId = blockId }).ToList();
                                        double[,]? chosenU = null;
                                        double[,]? chosenV = null;
                                        double finalRR = double.PositiveInfinity;
                                        double finalRL = double.PositiveInfinity;

                                        if (maxRRBio <= DenseVerificationMath.ResidualTolerance &&
                                            maxRLBio <= DenseVerificationMath.ResidualTolerance &&
                                            VerifyNormalizedBasisAndComponentRank(vBio, uBio, tagged))
                                        {
                                            chosenU = uBio;
                                            chosenV = vBio;
                                            finalRR = maxRRBio;
                                            finalRL = maxRLBio;
                                        }
                                        else if (maxRR <= DenseVerificationMath.ResidualTolerance &&
                                                 maxRL <= DenseVerificationMath.ResidualTolerance &&
                                                 VerifyNormalizedBasisAndComponentRank(vr, vl, tagged))
                                        {
                                            // Original DGGEVX-N (vl, vr) already passed both right & left residuals and full basis/cluster rank
                                            // without cross-root mixing!
                                            chosenU = vl;
                                            chosenV = vr;
                                            finalRR = maxRR;
                                            finalRL = maxRL;
                                        }

                                        if (chosenU is not null && chosenV is not null)
                                        {
                                            string mTag = provenNullity > 0 ? "DGGEVX-N+ExactNullity+Gershgorin" : "DGGEVX-N+Gershgorin";
                                            if ((strictSym || nearSym) && nb > 32) mTag += "+Compensated";
                                            if (nullityBound > 0) mTag += "+ExactAntiReflection";
                                            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, mTag,
                                                $"BALANC=N,SENSE=B,ilo={res2.Ilo},ihi={res2.Ihi},nullity={provenNullity}",
                                                SelectionRuleVersion, "Certified", whyG, sw2.Elapsed.TotalMilliseconds,
                                                res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, null));
                                            return (new BlockCertInternal(blockId, indices, CertificationTier.Tier2HomogeneousQzOnline, mTag,
                                                lamCand, chosenU, chosenV, tagged, finalRR, finalRL, gRes.MaxDavisKahanSinTheta, [], IsMaxRefined: false, TightEnclosure: (strictSym || nearSym) && nb > 32),
                                                SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
                                        }
                                        else
                                        {
                                            attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N+Gershgorin",
                                                "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated",
                                                $"PostBiorthResidualOrRankFailed(bioR={maxRRBio:E2},bioL={maxRLBio:E2})", sw2.Elapsed.TotalMilliseconds,
                                                res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
                                        }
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
            else if (!forceTier3)
            {
                attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier2HomogeneousQzOnline, "DGGEVX-N",
                    "BALANC=N,SENSE=B", SelectionRuleVersion, "Escalated",
                    $"NativeFailure(rc={res2.ReturnCode},info={res2.LapackInfo})", sw2.Elapsed.TotalMilliseconds,
                    res2.WorkBytes, res2.WorkerPeakWorkingSetBytes, res2.ReturnCode, res2.LapackInfo, "EscalateToTier3HighPrecision"));
            }
        }

        // -------------------------------------------------------------------
        // TIER 3: Budgeted Pure-C# 288-bit High-Precision & Tier 3I Involution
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

        // Tier 3I: Blind Exact Signed-Permutation Involution Decomposition (on raw unmodified K_blk, G_blk!)
        if (budget.AllowInvolutionDecomp && nb >= 2)
        {
            var swI = Stopwatch.StartNew();
            double remSearchMs = Math.Min(budget.MaxInvolutionSearchMs, Math.Max(10.0, (deadlineUtc - DateTime.UtcNow).TotalMilliseconds));
            var decomp = ExactInvolutionDecomposer.FindExactInvolutionDecomposition(
                kBlk, gBlk, budget.MaxInvolutionGenerators, 32, budget.MaxInvolutionNodes, remSearchMs, ct);

            if (decomp is not null)
            {
                var (invCert, invStatus, invReason) = CertifyViaExactInvolution(
                    blockId, indices, kBlk, gBlk, kBlkT, gBlkT, decomp, strictSym, nearSym,
                    expShift, budget, deadlineUtc, ref maxWorkerWset, ref maxWorkerJob, checkManagedMemoryBudget, attempts, ref seq, ct);

                if (invCert is not null)
                {
                    string dimsStr = string.Join(",", decomp.SubspaceBases.Select(h => h.GetLength(1)));
                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3IExactInvolution, invCert.Method,
                        $"Generators={decomp.NumGenerators},SubDims=[{dimsStr}],Nodes={decomp.SearchNodes}",
                        SelectionRuleVersion, "Certified", $"ExactInvolutionSplit(dims=[{dimsStr}])",
                        swI.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
                    return (invCert, SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
                }

                if (invStatus == SpectrumCertificationStatus.RefusedNativeAllocation ||
                    (invStatus == SpectrumCertificationStatus.RefusedResourceBudget && attempts.LastOrDefault()?.NativeFailure != null))
                    return (null, invStatus, invReason);

                if (invStatus is SpectrumCertificationStatus.Cancelled or SpectrumCertificationStatus.RefusedTimeout or SpectrumCertificationStatus.RefusedResourceBudget)
                {
                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3IExactInvolution, "ExactInvolution",
                        $"Generators={decomp.NumGenerators}", SelectionRuleVersion, "Refused", invReason,
                        swI.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
                    return (null, invStatus, invReason);
                }

                if (invReason is "ComplexSpectrum" or "DefectiveInfiniteChain")
                {
                    attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3IExactInvolution, "ExactInvolution",
                        $"Generators={decomp.NumGenerators}", SelectionRuleVersion, "Refused", invReason,
                        swI.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
                    return (null, SpectrumCertificationStatus.RefusedMathematical, invReason);
                }

                attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3IExactInvolution, "ExactInvolution",
                    $"Generators={decomp.NumGenerators}", SelectionRuleVersion, "Escalated", invReason,
                    swI.Elapsed.TotalMilliseconds, 0, 0, null, null, "FallbackToTier3BHighPrecision"));
            }
        }

        // Tier 3B / 3A: Pure-C# 288-bit Block-Cluster High-Precision Certification
        var sw3 = Stopwatch.StartNew();
        var hp = HighPrecisionCertifier.CertifyBlockHighPrecision(
            kBlk, gBlk, seedU, seedV, strictSym, provenNullity, expShift,
            budget.MaxCertPrecisionBits, deadlineUtc, ct, checkManagedMemoryBudget);

        if (hp.Certified && hp.Lambdas is not null && hp.LeftVectors is not null && hp.RightVectors is not null)
        {
            var lamScaled3 = hp.Lambdas.Select(v => double.IsInfinity(v) ? double.PositiveInfinity : Math.ScaleB(v, -expShift)).ToArray();
            double[] rRight = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, lamScaled3, hp.RightVectors);
            double[] rLeft = DenseVerificationMath.HomogeneousResidualsScaled(kBlkT, gBlkT, lamScaled3, hp.LeftVectors);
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
                    hp.Lambdas, hp.LeftVectors, hp.RightVectors, tagged, maxRR, maxRL, 0.0, [], IsMaxRefined: true),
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
            "MemoryBudgetExceeded" => SpectrumCertificationStatus.RefusedResourceBudget,
            _ => SpectrumCertificationStatus.RefusedMathematical
        };
        attempts.Add(new(++seq, blockId, nb, CertificationTier.Tier3BHighPrecisionBall, $"Ball{budget.MaxCertPrecisionBits}",
            $"PrecBits={budget.MaxCertPrecisionBits}", SelectionRuleVersion, "Refused",
            $"{hp.StatusCode}:{hp.Reason}", sw3.Elapsed.TotalMilliseconds, 0, 0, null, null, null));
        return (null, failStatus, hp.StatusCode);
    }

    private (BlockCertInternal? Result, SpectrumCertificationStatus Status, string Reason) CertifyViaExactInvolution(
        int blockId,
        int[] indices,
        double[,] kBlk,
        double[,] gBlk,
        double[,] kBlkT,
        double[,] gBlkT,
        ExactInvolutionDecomposer.ExactInvolutionDecomp decomp,
        bool strictSym,
        bool nearSym,
        int expShift,
        G3BudgetV1 budget,
        DateTime deadlineUtc,
        ref long maxWorkerWset,
        ref long maxWorkerJob,
        Func<ulong, bool> checkManagedMemoryBudget,
        List<SolverAttemptRecord> attempts,
        ref int seq,
        CancellationToken ct)
    {
        int nb = kBlk.GetLength(0);
        var valsAll = new double[nb];
        var rightAll = new double[nb, nb];
        var leftAll = new double[nb, nb];
        var compsAll = new List<DenseVerificationMath.CertifiedComponentInternal>();
        int colOffset = 0;

        foreach (long[,] hC in decomp.SubspaceBases)
        {
            if (ct.IsCancellationRequested)
                return (null, SpectrumCertificationStatus.Cancelled, "CancelledInTier3I");
            if (DateTime.UtcNow > deadlineUtc)
                return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier3I");

            int dc = hC.GetLength(1);
            var (kSubBf, gSubBf, kSubDbl, gSubDbl, kSubEx, gSubEx, allExact288) =
                ExactInvolutionDecomposer.ProjectSubspaceExact(kBlk, gBlk, hC);

            // Check exact zero-G subspace
            bool subAllZeroG = true;
            for (int i = 0; i < dc && subAllZeroG; i++)
                for (int j = 0; j < dc; j++)
                    if (!gSubEx[i, j].IsZero) { subAllZeroG = false; break; }

            double[] subVals;
            double[,] subLeft;
            double[,] subRight;
            List<DenseVerificationMath.CertifiedComponentInternal> subComps;

            if (subAllZeroG)
            {
                subVals = Enumerable.Repeat(double.PositiveInfinity, dc).ToArray();
                subLeft = new double[dc, dc];
                subRight = new double[dc, dc];
                for (int i = 0; i < dc; i++) { subLeft[i, i] = 1.0; subRight[i, i] = 1.0; }
                subComps =
                [
                    new DenseVerificationMath.CertifiedComponentInternal(
                        blockId, dc, "inf", 0.0, 0.0, new ExactInterval(ExactRational.Zero, ExactRational.Zero),
                        double.PositiveInfinity, 0.0, BlockCols: Enumerable.Range(0, dc).ToArray())
                ];
            }
            else
            {
                int subNullity = 0;
                double[,]? subSeedU = null;
                double[,]? subSeedV = null;

                if (dc >= 3)
                {
                    // Obtain fast fp64 seed from native DSYGVD (for sym/near-sym) or DGGEVX-N (general)
                    if (strictSym || nearSym)
                    {
                        double[,] ks = strictSym ? kSubDbl : DenseVerificationMath.SymmetrizeAverage(kSubDbl);
                        double[,] gs = strictSym ? gSubDbl : DenseVerificationMath.SymmetrizeAverage(gSubDbl);
                        var sc = new double[dc];
                        bool scOk = true;
                        for (int i = 0; i < dc; i++)
                        {
                            double d = ks[i, i];
                            if (d <= 0.0 || !double.IsFinite(d)) { scOk = false; break; }
                            sc[i] = Math.ScaleB(1.0, -((Math.ILogB(d) + 1) / 2));
                        }
                        if (scOk)
                        {
                            var ka = new double[dc, dc];
                            var ga = new double[dc, dc];
                            for (int i = 0; i < dc; i++)
                                for (int j = 0; j < dc; j++)
                                {
                                    ka[i, j] = ks[i, j] * sc[i] * sc[j];
                                    ga[i, j] = gs[i, j] * sc[i] * sc[j];
                                }
                            for (int i = 0; i < dc; i++)
                                for (int j = i + 1; j < dc; j++)
                                {
                                    ka[j, i] = ka[i, j];
                                    ga[j, i] = ga[i, j];
                                }
                            try
                            {
                                int remMs = ComputeNativeCallTimeoutMs(budget, deadlineUtc);
                                if (remMs <= 0)
                                    return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier3I");
                                var r1 = _native.Run(NativeOp.Dsygvd, dc, dc,
                                    DenseVerificationMath.ToColMajor(ka),
                                    DenseVerificationMath.ToColMajor(ga),
                                    budget.MaxWorkCapBytes, remMs, ct);
                                maxWorkerWset = Math.Max(maxWorkerWset, r1.WorkerPeakWorkingSetBytes);
                                maxWorkerJob = Math.Max(maxWorkerJob, r1.WorkerPeakJobCommitBytes);
                                if (r1.ReturnCode is (int)NativeReturnCode.CapacityOrBudgetError or (int)NativeReturnCode.AllocFailed)
                                {
                                    var status = RecordNativeFailure(attempts, ref seq, blockId, dc, CertificationTier.Tier3IExactInvolution,
                                        NativeOp.Dsygvd, r1, budget);
                                    return (null, status, attempts[^1].ReasonCode);
                                }
                                if (r1.ReturnCode == 0 && r1.OutputBuffer is not null)
                                {
                                    int vrOff = 7 * dc + 2 + dc * dc;
                                    var vm = new double[dc, dc];
                                    for (int j = 0; j < dc; j++)
                                        for (int i = 0; i < dc; i++)
                                            vm[i, j] = sc[i] * r1.OutputBuffer[vrOff + i + j * dc];
                                    subSeedU = vm;
                                    subSeedV = vm;
                                }
                            }
                            catch (OperationCanceledException) { return (null, SpectrumCertificationStatus.Cancelled, "CancelledInTier3I"); }
                            catch (TimeoutException) { return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier3I"); }
                        }
                    }

                    // Check exact nullity on small subspace if needed or fallback seed via DGGEVX-N
                    if (subSeedV is null || dc <= budget.MaxExactBlockOrder)
                    {
                        if (dc <= budget.MaxExactBlockOrder)
                        {
                            // Quick exact rank check only if any singular value / diagonal suggests nullity, or check directly
                            int rkG = ExactRationalLinearAlgebra.RankExact(gSubEx, ct);
                            subNullity = dc - rkG;
                        }
                        if (subSeedV is null)
                        {
                            try
                            {
                                int remMs = ComputeNativeCallTimeoutMs(budget, deadlineUtc);
                                if (remMs <= 0)
                                    return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier3I");
                                var r2 = _native.Run(NativeOp.DggevxN, dc, dc,
                                    DenseVerificationMath.ToColMajor(kSubDbl),
                                    DenseVerificationMath.ToColMajor(gSubDbl),
                                    budget.MaxWorkCapBytes, remMs, ct);
                                maxWorkerWset = Math.Max(maxWorkerWset, r2.WorkerPeakWorkingSetBytes);
                                maxWorkerJob = Math.Max(maxWorkerJob, r2.WorkerPeakJobCommitBytes);
                                if (r2.ReturnCode is (int)NativeReturnCode.CapacityOrBudgetError or (int)NativeReturnCode.AllocFailed)
                                {
                                    var status = RecordNativeFailure(attempts, ref seq, blockId, dc, CertificationTier.Tier3IExactInvolution,
                                        NativeOp.DggevxN, r2, budget);
                                    return (null, status, attempts[^1].ReasonCode);
                                }
                                if (r2.ReturnCode == 0 && r2.OutputBuffer is not null)
                                {
                                    bool cplx = false;
                                    for (int j = 0; j < dc; j++)
                                        if (r2.OutputBuffer[dc + j] != 0.0) { cplx = true; break; }
                                    if (!cplx)
                                    {
                                        int vlOff = 7 * dc + 2;
                                        int vrOff = vlOff + dc * dc;
                                        subSeedU = DenseVerificationMath.FromColMajor(r2.OutputBuffer.AsSpan(vlOff, dc * dc), dc, dc);
                                        subSeedV = DenseVerificationMath.FromColMajor(r2.OutputBuffer.AsSpan(vrOff, dc * dc), dc, dc);
                                    }
                                }
                            }
                            catch (OperationCanceledException) { return (null, SpectrumCertificationStatus.Cancelled, "CancelledInTier3I"); }
                            catch (TimeoutException) { return (null, SpectrumCertificationStatus.RefusedTimeout, "TimeoutInTier3I"); }
                        }
                    }
                }

                var subHp = HighPrecisionCertifier.CertifyExactBlock288(
                    kSubBf, gSubBf, kSubEx, gSubEx, allExact288,
                    subSeedU, subSeedV, strictSym, subNullity, expShift,
                    budget.MaxCertPrecisionBits, deadlineUtc, ct, checkManagedMemoryBudget);

                if (!subHp.Certified || subHp.Lambdas is null || subHp.LeftVectors is null || subHp.RightVectors is null)
                {
                    SpectrumCertificationStatus st = subHp.StatusCode switch
                    {
                        "Cancelled" => SpectrumCertificationStatus.Cancelled,
                        "Timeout" => SpectrumCertificationStatus.RefusedTimeout,
                        "MemoryBudgetExceeded" => SpectrumCertificationStatus.RefusedResourceBudget,
                        _ => SpectrumCertificationStatus.RefusedMathematical
                    };
                    return (null, st, subHp.StatusCode);
                }

                subVals = subHp.Lambdas;
                subLeft = subHp.LeftVectors;
                subRight = subHp.RightVectors;
                subComps = subHp.Components;
            }

            // Lift eigenvectors back to original raw block coordinates: phi = H_c * v, psi = H_c * u
            for (int j = 0; j < dc; j++)
            {
                valsAll[colOffset + j] = subVals[j];
                double rNormSq = 0.0, lNormSq = 0.0;
                for (int i = 0; i < nb; i++)
                {
                    double rv = 0.0, lv = 0.0;
                    for (int r = 0; r < dc; r++)
                    {
                        long hij = hC[i, r];
                        if (hij == 0) continue;
                        rv += hij * subRight[r, j];
                        lv += hij * subLeft[r, j];
                    }
                    rightAll[i, colOffset + j] = rv;
                    leftAll[i, colOffset + j] = lv;
                    rNormSq += rv * rv;
                    lNormSq += lv * lv;
                }
                double rNorm = Math.Sqrt(rNormSq);
                double lNorm = Math.Sqrt(lNormSq);
                if (rNorm <= 0.0 || !double.IsFinite(rNorm) || lNorm <= 0.0 || !double.IsFinite(lNorm))
                    return (null, SpectrumCertificationStatus.RefusedMathematical, "LiftedVectorDegenerate");
                for (int i = 0; i < nb; i++)
                {
                    rightAll[i, colOffset + j] /= rNorm;
                    leftAll[i, colOffset + j] /= lNorm;
                }
            }

            foreach (var c in subComps)
            {
                int[] shiftedCols = (c.BlockCols ?? Enumerable.Range(0, c.Multiplicity).ToArray())
                    .Select(idx => colOffset + idx).ToArray();
                compsAll.Add(c with { BlockId = blockId, BlockCols = shiftedCols });
            }
            colOffset += dc;
        }

        // Verify ORIGINAL raw-matrix right & left homogeneous residuals!
        var lamScaled = valsAll.Select(v => double.IsInfinity(v) ? double.PositiveInfinity : Math.ScaleB(v, -expShift)).ToArray();
        double[] rRight = DenseVerificationMath.HomogeneousResidualsScaled(kBlk, gBlk, lamScaled, rightAll);
        double[] rLeft = DenseVerificationMath.HomogeneousResidualsScaled(kBlkT, gBlkT, lamScaled, leftAll);
        double maxRR = rRight.All(double.IsFinite) ? rRight.Max() : double.PositiveInfinity;
        double maxRL = rLeft.All(double.IsFinite) ? rLeft.Max() : double.PositiveInfinity;

        if (maxRR > DenseVerificationMath.ResidualTolerance || maxRL > DenseVerificationMath.ResidualTolerance)
        {
            return (null, SpectrumCertificationStatus.RefusedMathematical,
                $"InvolutionResidualTooHigh(r={maxRR:E2},l={maxRL:E2})");
        }

        string mTag = $"ExactInvolution+Ball{budget.MaxCertPrecisionBits}";
        return (new BlockCertInternal(blockId, indices, CertificationTier.Tier3IExactInvolution, mTag,
            valsAll, leftAll, rightAll, compsAll, maxRR, maxRL, 0.0, [], IsMaxRefined: true),
            SpectrumCertificationStatus.CertifiedFullSpectrum, "OK");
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
    public string BackendVersion => "0.2.0-g3r-abi-v1";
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
