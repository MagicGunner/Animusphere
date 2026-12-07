using System.Diagnostics;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Itemized explicit double-precision stage memory breakdown (bytes) computed with checked arithmetic
/// before allocation or native LAPACK workspace entry.
/// </summary>
public sealed record ExplicitStageAccounting(
    int Order,
    string PathKind,
    ulong HeldOriginalInputsBytes,
    ulong ScaledTransformBytes,
    ulong PinnedAbiInputsBytes,
    ulong NativeShimInputCopiesBytes,
    ulong CallerOutputBufferBytes,
    ulong NativeShimTempOutputBytes,
    ulong NativeShimAuxBytes,
    ulong IpcTransferBytes,
    ulong MinWorkspaceBytes,
    ulong AccountedWorkspaceBytes)
{
    public ulong FixedPreWorkspaceBytes => checked(
        HeldOriginalInputsBytes +
        ScaledTransformBytes +
        PinnedAbiInputsBytes +
        NativeShimInputCopiesBytes +
        CallerOutputBufferBytes +
        NativeShimTempOutputBytes +
        NativeShimAuxBytes +
        IpcTransferBytes);

    public ulong TotalExplicitBytes => checked(FixedPreWorkspaceBytes + AccountedWorkspaceBytes);
}

/// <summary>
/// Point-in-time process and managed memory snapshot distinguishing managed GC heap,
/// current working set, private commit, and peak working set (all in bytes).
/// </summary>
public sealed record ProcessMemorySnapshot(
    long WorkingSetBytes,
    long PrivateMemoryBytes,
    long PeakWorkingSetBytes,
    long ManagedHeapBytes)
{
    public ulong ObservedMaxBytes => (ulong)Math.Max(
        0L,
        Math.Max(
            Math.Max(WorkingSetBytes, PrivateMemoryBytes),
            Math.Max(PeakWorkingSetBytes, ManagedHeapBytes)));
}

/// <summary>
/// Structured timeline and kernel verification record for worker process startup and Job binding.
/// </summary>
public sealed record WorkerLaunchTimeline(
    bool ProcessCreated,
    bool RefusedPreLaunch,
    bool AssignedBeforeResume,
    ulong RequestedJobLimitBytes,
    ulong PreLaunchCommitFloorBytes,
    ulong NativeImageFloorBytes,
    ulong ObservedIdleProbeCommitBytes,
    ulong PlannedStageBytes,
    ulong KernelReadbackJobLimitBytes,
    uint KernelReadbackLimitFlags,
    ulong PreResumePeakJobCommitBytes,
    double T0CheckStartMs,
    double T1CreateSuspendedMs,
    double T2JobAssignedMs,
    double T3ThreadResumedMs,
    string Detail);

/// <summary>
/// Structured timeline and invocation counter for single-native-stage timeout and cancellation supervision.
/// </summary>
public sealed record NativeCallSupervisionTimeline(
    int NativeInvocationCount,
    int? FirstOpCode,
    int? FirstOrder,
    int? StageTimeoutMs,
    bool TimedOut,
    bool SingleStageTimedOut,
    bool Cancelled,
    bool WorkerTerminated,
    bool WorkerReaped,
    double T0CallStartMs,
    double? T1FirstNativeStageBeginMs,
    double? T2DeadlineTriggeredMs,
    double? T3WorkerTerminatedMs,
    double? T4WorkerReapedMs,
    string Detail);

/// <summary>
/// Centralized pre-allocation explicit fp64 stage accounting, process memory guard,
/// and pre-launch worker commit floor enforcement for Animusphere G3-R (R1-R4).
/// </summary>
public static class ResourceGuard
{
    private const ulong AlignmentBytes = 64UL;
    // Conservative minimum OS/CLR runtime stack + PEB/TEB/loader commit floor when cold (before any probe).
    private const ulong ColdProcessMinimalOsFloorBytes = 256UL * 1024UL;

    public static ulong Align64(ulong bytes) => checked((bytes + (AlignmentBytes - 1UL)) & ~(AlignmentBytes - 1UL));

    /// <summary>
    /// Itemized explicit fp64 live stage footprint for the 1x1 exact scalar in-process path:
    /// original inputs (2*8=16 B) + scaled copies (2*8=16 B) + block/output buffers (11*8=88 B) = 120 B.
    /// </summary>
    public static ExplicitStageAccounting ComputeScalarInProcessStageAccounting() => new(
        Order: 1,
        PathKind: "ScalarInProcess",
        HeldOriginalInputsBytes: 16UL,
        ScaledTransformBytes: 16UL,
        PinnedAbiInputsBytes: 0UL,
        NativeShimInputCopiesBytes: 0UL,
        CallerOutputBufferBytes: 88UL,
        NativeShimTempOutputBytes: 0UL,
        NativeShimAuxBytes: 0UL,
        IpcTransferBytes: 0UL,
        MinWorkspaceBytes: 0UL,
        AccountedWorkspaceBytes: 0UL);

    /// <summary>
    /// Minimum aligned LAPACK workspace bytes required by the C ABI v1 shim (docs/tasks/B2/abi.md).
    /// </summary>
    public static ulong ComputeMinNativeWorkspaceBytes(NativeOp op, int n)
    {
        if (n < 1) return 0UL;
        ulong un = (ulong)n;
        ulong nn = checked(un * un);
        return op switch
        {
            NativeOp.Dsygvd => checked(
                Align64(checked(8UL * checked(1UL + checked(6UL * un) + checked(2UL * nn)))) +
                Align64(checked(4UL * checked(3UL + checked(5UL * un))))),
            NativeOp.DggevxN => checked(
                Align64(checked(8UL * Math.Max(checked(8UL * un), checked(checked(2UL * nn) + checked(8UL * un) + 16UL)))) +
                Align64(checked(4UL * checked(un + 6UL))) +
                Align64(checked(4UL * un))),
            NativeOp.Dggev => Align64(checked(8UL * checked(8UL * un))),
            _ => 0UL
        };
    }

    /// <summary>
    /// Itemized live explicit fp64 stage accounting for a native ABI v1 solver call (including simultaneous
    /// caller original matrices, transformed/scaled copies, pinned ABI inputs, native C shim private copies
    /// a_copy/b_copy, caller outArr, native C shim out_tmp, DSYGVD w_mu, optional IPC transfer payload,
    /// and LAPACK workspace).
    /// </summary>
    public static ExplicitStageAccounting ComputeNativeStageAccounting(
        NativeOp op,
        int n,
        ulong? queriedWorkBytes,
        bool usesIpc,
        bool includeCallerOriginalAndTransform = true)
    {
        ulong un = checked((ulong)n);
        ulong nn = checked(un * un);
        ulong matPairBytes = checked(16UL * nn); // 2 * n^2 * 8 B
        ulong outElemCount = checked(checked(2UL * nn) + checked(7UL * un) + 2UL);
        ulong outBufBytes = checked(8UL * outElemCount);

        ulong heldOriginal = includeCallerOriginalAndTransform ? matPairBytes : 0UL;
        ulong scaledTransform = includeCallerOriginalAndTransform ? matPairBytes : 0UL;
        ulong pinnedAbi = matPairBytes;
        ulong shimCopies = matPairBytes; // as_g3_abi_v1.c: a_copy + b_copy
        ulong callerOut = outBufBytes;   // outArr
        ulong shimOutTmp = outBufBytes;  // as_g3_abi_v1.c: out_tmp
        ulong shimAux = op == NativeOp.Dsygvd ? checked(8UL * un) : 0UL; // as_g3_abi_v1.c: w_mu
        ulong ipcBytes = usesIpc ? matPairBytes : 0UL; // kBytes + kgBytes over pipe
        ulong minWork = ComputeMinNativeWorkspaceBytes(op, n);
        ulong workBytes = queriedWorkBytes.HasValue
            ? Math.Max(queriedWorkBytes.Value, minWork)
            : minWork;

        return new ExplicitStageAccounting(
            Order: n,
            PathKind: $"NativeAbiV1({op})",
            HeldOriginalInputsBytes: heldOriginal,
            ScaledTransformBytes: scaledTransform,
            PinnedAbiInputsBytes: pinnedAbi,
            NativeShimInputCopiesBytes: shimCopies,
            CallerOutputBufferBytes: callerOut,
            NativeShimTempOutputBytes: shimOutTmp,
            NativeShimAuxBytes: shimAux,
            IpcTransferBytes: ipcBytes,
            MinWorkspaceBytes: minWork,
            AccountedWorkspaceBytes: workBytes);
    }

    /// <summary>
    /// Pre-entry explicit fp64 stage accounting for general certification of an n x n pair (n >= 2)
    /// before matrix copies, IPC transfer, or LAPACK workspace query/allocation.
    /// Uses the smaller minimum workspace across Tier 1 (DSYGVD) and Tier 2 (DGGEVX-N) as a sound lower bound.
    /// </summary>
    public static ExplicitStageAccounting ComputeCertPreEntryStageAccounting(int n, bool usesIpc)
    {
        if (n <= 1)
            return ComputeScalarInProcessStageAccounting();

        var dsy = ComputeNativeStageAccounting(NativeOp.Dsygvd, n, queriedWorkBytes: null, usesIpc: usesIpc, includeCallerOriginalAndTransform: true);
        var dgg = ComputeNativeStageAccounting(NativeOp.DggevxN, n, queriedWorkBytes: null, usesIpc: usesIpc, includeCallerOriginalAndTransform: true);
        return dsy.TotalExplicitBytes <= dgg.TotalExplicitBytes ? dsy : dgg;
    }

    /// <summary>
    /// Captures live process memory and managed heap usage for the executing process.
    /// </summary>
    public static ProcessMemorySnapshot CaptureCurrentProcessMemory()
    {
        long managed = GC.GetTotalMemory(forceFullCollection: false);
        try
        {
            using var proc = Process.GetCurrentProcess();
            proc.Refresh();
            return new ProcessMemorySnapshot(
                WorkingSetBytes: proc.WorkingSet64,
                PrivateMemoryBytes: proc.PrivateMemorySize64,
                PeakWorkingSetBytes: proc.PeakWorkingSet64,
                ManagedHeapBytes: managed);
        }
        catch
        {
            return new ProcessMemorySnapshot(managed, managed, managed, managed);
        }
    }

    /// <summary>
    /// Checks whether the executing process plus planned stage allocation stays within MaxWorkerTreePeakBytes.
    /// Applies to ALL in-process execution paths (including n == 1 scalar).
    /// </summary>
    public static bool CheckCurrentProcessTreeBudget(
        ulong maxWorkerTreePeakBytes,
        ulong plannedStageBytes,
        out ProcessMemorySnapshot snapshot,
        out string refusalReason)
    {
        snapshot = CaptureCurrentProcessMemory();
        if (plannedStageBytes > maxWorkerTreePeakBytes)
        {
            refusalReason = $"BudgetExceeded(ProcessTreeStage:{plannedStageBytes}>{maxWorkerTreePeakBytes})";
            return false;
        }

        ulong observed = snapshot.ObservedMaxBytes;
        if (observed > maxWorkerTreePeakBytes - plannedStageBytes)
        {
            refusalReason =
                $"BudgetExceeded(ProcessMemory:observed={observed}B,planned={plannedStageBytes}B,ws={snapshot.WorkingSetBytes}B,priv={snapshot.PrivateMemoryBytes}B,peakWs={snapshot.PeakWorkingSetBytes}B,managed={snapshot.ManagedHeapBytes}B,cap={maxWorkerTreePeakBytes}B)";
            return false;
        }

        refusalReason = "OK";
        return true;
    }

    /// <summary>
    /// Resolves deterministic native binary + host executable image size on disk as a physical
    /// lower bound on process startup commit before launching a child worker.
    /// </summary>
    public static ulong ComputeStaticBinaryImageFloorBytes(string nativeDirOrFile)
    {
        ulong nativeBytes = 0UL;
        try
        {
            if (File.Exists(nativeDirOrFile))
            {
                nativeBytes = (ulong)Math.Max(0L, new FileInfo(nativeDirOrFile).Length);
            }
            else if (Directory.Exists(nativeDirOrFile))
            {
                string dllPath = Path.Combine(
                    nativeDirOrFile,
                    NativeSupplyChainLoader.GetExpectedLibraryFileName(NativeSupplyChainLoader.GetCurrentRid()));
                if (File.Exists(dllPath))
                    nativeBytes = (ulong)Math.Max(0L, new FileInfo(dllPath).Length);
            }
        }
        catch { }

        ulong hostExeBytes = 0UL;
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                hostExeBytes = (ulong)Math.Max(0L, new FileInfo(exe).Length);
        }
        catch { }

        return checked(nativeBytes + hostExeBytes + ColdProcessMinimalOsFloorBytes);
    }

    /// <summary>
    /// Computes the minimum kernel commit floor (bytes) required before creating an isolated worker process.
    /// Combines the static binary image floor, any previously measured idle worker probe Job commit peak,
    /// and the planned explicit fp64 stage payload.
    /// </summary>
    public static ulong ComputePreLaunchWorkerCommitFloorBytes(
        string nativeDirOrFile,
        ulong observedIdleProbeCommitBytes,
        ulong plannedStageBytes,
        out ulong nativeImageFloorBytes)
    {
        nativeImageFloorBytes = ComputeStaticBinaryImageFloorBytes(nativeDirOrFile);
        ulong runtimeFloor = Math.Max(nativeImageFloorBytes, observedIdleProbeCommitBytes);
        return checked(runtimeFloor + plannedStageBytes);
    }
}
