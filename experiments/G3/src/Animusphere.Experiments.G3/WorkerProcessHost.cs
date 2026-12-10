using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Animusphere.Experiments.G3;

public sealed record NativeQueryResponse(
    int ReturnCode,
    int LapackInfo,
    ulong WorkBytes,
    double ElapsedMilliseconds,
    long WorkerPeakWorkingSetBytes,
    long WorkerPeakJobCommitBytes);

public sealed record NativeRunResponse(
    int ReturnCode,
    int LapackInfo,
    int Ilo,
    int Ihi,
    ulong WorkBytes,
    double ElapsedMilliseconds,
    long WorkerPeakWorkingSetBytes,
    long WorkerPeakJobCommitBytes,
    bool InputsVerifiedUnchanged,
    double[]? OutputBuffer,
    string? ErrorMessage)
{
    public string FailureStage { get; init; } = "Solve";
}

public interface INativeAbiRunner : IDisposable
{
    LoadedNativeLibraryInfo? CapabilityProbe(CancellationToken ct = default);

    NativeQueryResponse Query(
        NativeOp op,
        int n,
        int ld,
        ulong workCapBytes,
        CancellationToken ct = default);

    NativeRunResponse Run(
        NativeOp op,
        int n,
        int ld,
        ReadOnlySpan<double> kColMajor,
        ReadOnlySpan<double> kgColMajor,
        ulong workCapBytes,
        int timeoutMs,
        CancellationToken ct = default);
}

/// <summary>
/// Windows Job Object wrapper enforcing hard commit memory limit (JOB_OBJECT_LIMIT_JOB_MEMORY)
/// and reading kernel-tracked PeakJobMemoryUsed (docs/tasks/B2/abi.md).
/// </summary>
internal sealed partial class WindowsJobObject : IDisposable
{
    private const uint JobObjectLimitKillOnJobClose = 0x00002000U;
    private const uint JobObjectLimitJobMemory = 0x00000200U;
    private const int JobObjectExtendedLimitInformationClass = 9;

    private IntPtr _handle;

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    private static partial IntPtr CreateJobObjectW(IntPtr lpJobAttributes, IntPtr lpName);

    [LibraryImport("kernel32.dll", EntryPoint = "SetInformationJobObject", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetInformationJobObject(
        IntPtr hJob, int jobObjectInfoClass, void* lpJobObjectInfo, uint cbJobObjectInfoLength);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryInformationJobObject", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryInformationJobObject(
        IntPtr hJob, int jobObjectInfoClass, void* lpJobObjectInfo, uint cbJobObjectInfoLength, uint* lpReturnLength);

    [LibraryImport("kernel32.dll", EntryPoint = "AssignProcessToJobObject", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [LibraryImport("kernel32.dll", EntryPoint = "TerminateJobObject", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateJobObject(IntPtr hJob, uint uExitCode);

    [LibraryImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr hObject);

    public WindowsJobObject(ulong jobMemoryLimitBytes)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("WindowsJobObject is Windows-only.");

        _handle = CreateJobObjectW(IntPtr.Zero, IntPtr.Zero);
        if (_handle == IntPtr.Zero)
            throw new InvalidOperationException($"CreateJobObjectW failed (Win32 {Marshal.GetLastPInvokeError()}).");

        unsafe
        {
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose | JobObjectLimitJobMemory;
            info.JobMemoryLimit = (nuint)jobMemoryLimitBytes;
            if (!SetInformationJobObject(
                _handle,
                JobObjectExtendedLimitInformationClass,
                &info,
                (uint)sizeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)))
            {
                int err = Marshal.GetLastPInvokeError();
                CloseHandle(_handle);
                _handle = IntPtr.Zero;
                throw new InvalidOperationException($"SetInformationJobObject failed (Win32 {err}).");
            }
        }
    }

    public void AssignProcess(Process process)
    {
        AssignProcessHandle(process.Handle);
    }

    public void AssignProcessHandle(IntPtr processHandle)
    {
        if (_handle == IntPtr.Zero)
            throw new ObjectDisposedException(nameof(WindowsJobObject));
        if (!AssignProcessToJobObject(_handle, processHandle))
        {
            throw new InvalidOperationException($"AssignProcessToJobObject failed (Win32 {Marshal.GetLastPInvokeError()}).");
        }
    }

    public (uint LimitFlags, ulong JobMemoryLimit, ulong PeakProcessMemoryUsed, ulong PeakJobMemoryUsed) QueryExtendedLimits()
    {
        if (_handle == IntPtr.Zero)
            return (0U, 0UL, 0UL, 0UL);
        unsafe
        {
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            uint retLen = 0;
            if (QueryInformationJobObject(
                _handle,
                JobObjectExtendedLimitInformationClass,
                &info,
                (uint)sizeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION),
                &retLen))
            {
                return (
                    info.BasicLimitInformation.LimitFlags,
                    info.JobMemoryLimit,
                    info.PeakProcessMemoryUsed,
                    info.PeakJobMemoryUsed);
            }
        }
        return (0U, 0UL, 0UL, 0UL);
    }

    public long QueryPeakJobMemoryUsed()
    {
        return (long)QueryExtendedLimits().PeakJobMemoryUsed;
    }

    public void Terminate(uint exitCode = 1)
    {
        if (_handle != IntPtr.Zero)
        {
            if (!TerminateJobObject(_handle, exitCode))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
    }
}

internal sealed class PreLaunchWorkerBudgetException : Exception
{
    public PreLaunchWorkerBudgetException(string message) : base(message) { }
}

/// <summary>
/// Launches a Windows child worker in CREATE_SUSPENDED state with redirected anonymous pipes,
/// binds the Win32 Job Object BEFORE ResumeThread, verifies kernel-readback JobMemoryLimit
/// and PeakJobMemoryUsed, and only then resumes the main thread.
/// </summary>
internal static class WindowsSuspendedProcessLauncher
{
    private const uint HandleFlagInherit = 0x00000001U;
    private const uint StartfUseStdHandles = 0x00000100U;
    private const uint CreateSuspended = 0x00000004U;
    private const uint CreateUnicodeEnvironment = 0x00000400U;
    private const uint CreateNoWindow = 0x08000000U;
    private const uint GenericWrite = 0x40000000U;
    private const uint FileShareRead = 0x00000001U;
    private const uint FileShareWrite = 0x00000002U;
    private const uint OpenExisting = 3U;
    private const uint FileAttributeNormal = 0x00000080U;
    private const uint JobLimitRequiredMask = 0x00002200U; // KILL_ON_JOB_CLOSE | JOB_MEMORY
    private static readonly IntPtr InvalidHandleValue = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bInheritHandle;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public uint dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct STARTUPINFOEX
    {
        public STARTUPINFOW StartupInfo;
        public IntPtr AttributeList;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref nuint bytes);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, nuint attribute,
        IntPtr value, nuint size, IntPtr previousValue, IntPtr returnSize);
    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(IntPtr list);

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreatePipe(
        out IntPtr hReadPipe,
        out IntPtr hWritePipe,
        ref SECURITY_ATTRIBUTES lpPipeAttributes,
        uint nSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetHandleInformation(IntPtr hObject, uint dwMask, uint dwFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        ref SECURITY_ATTRIBUTES lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(
        string? lpApplicationName,
        StringBuilder lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandles,
        uint dwCreationFlags,
        byte[] lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFOEX lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr hThread);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    internal readonly record struct LaunchResult(
        Process Process,
        WindowsJobObject Job,
        Stream StdinStream,
        Stream StdoutStream,
        WorkerLaunchTimeline Timeline);

    public static LaunchResult LaunchBoundWorker(
        string exePath,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string>? extraEnv,
        ulong jobMemoryLimitBytes,
        ulong startupEstimateBytes,
        ulong imageEstimateBytes,
        ulong observedIdleProbeCommitBytes,
        ulong plannedStageBytes)
    {
        var sw = Stopwatch.StartNew();
        double t0 = sw.Elapsed.TotalMilliseconds;

        IntPtr stdinRead = IntPtr.Zero, stdinWrite = IntPtr.Zero;
        IntPtr stdoutRead = IntPtr.Zero, stdoutWrite = IntPtr.Zero;
        IntPtr nulStdErr = IntPtr.Zero;
        IntPtr attributeList = IntPtr.Zero, handleArray = IntPtr.Zero;
        bool initialized = false;
        PROCESS_INFORMATION pi = default;
        WindowsJobObject? job = null;
        bool processCreated = false;

        try
        {
            var saInherit = new SECURITY_ATTRIBUTES
            {
                nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(),
                lpSecurityDescriptor = IntPtr.Zero,
                bInheritHandle = true
            };

            if (!CreatePipe(out stdinRead, out stdinWrite, ref saInherit, 0))
                throw new InvalidOperationException($"CreatePipe(stdin) failed (Win32 {Marshal.GetLastWin32Error()}).");
            if (!SetHandleInformation(stdinWrite, HandleFlagInherit, 0))
                throw new InvalidOperationException($"SetHandleInformation(stdinWrite) failed (Win32 {Marshal.GetLastWin32Error()}).");

            if (!CreatePipe(out stdoutRead, out stdoutWrite, ref saInherit, 0))
                throw new InvalidOperationException($"CreatePipe(stdout) failed (Win32 {Marshal.GetLastWin32Error()}).");
            if (!SetHandleInformation(stdoutRead, HandleFlagInherit, 0))
                throw new InvalidOperationException($"SetHandleInformation(stdoutRead) failed (Win32 {Marshal.GetLastWin32Error()}).");

            nulStdErr = CreateFileW(
                "NUL",
                GenericWrite,
                FileShareRead | FileShareWrite,
                ref saInherit,
                OpenExisting,
                FileAttributeNormal,
                IntPtr.Zero);
            if (nulStdErr == InvalidHandleValue)
                nulStdErr = IntPtr.Zero;

            var cmdBuilder = new StringBuilder();
            cmdBuilder.Append(QuoteWindowsArg(exePath));
            foreach (string arg in arguments)
            {
                cmdBuilder.Append(' ');
                cmdBuilder.Append(QuoteWindowsArg(arg));
            }

            byte[] envBlock = BuildUnicodeEnvironmentBlock(extraEnv);
            string? appName = File.Exists(exePath) ? exePath : null;

            var si = new STARTUPINFOW
            {
                cb = Marshal.SizeOf<STARTUPINFOEX>(),
                dwFlags = StartfUseStdHandles,
                hStdInput = stdinRead,
                hStdOutput = stdoutWrite,
                hStdError = nulStdErr != IntPtr.Zero ? nulStdErr : stdoutWrite
            };

            nuint bytes = 0;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref bytes);
            if (bytes == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            attributeList = Marshal.AllocHGlobal(checked((nint)bytes));
            initialized = InitializeProcThreadAttributeList(attributeList, 1, 0, ref bytes);
            if (!initialized) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            IntPtr[] handles = nulStdErr == IntPtr.Zero ? [stdinRead, stdoutWrite] : [stdinRead, stdoutWrite, nulStdErr];
            int handleBytes = handles.Length * IntPtr.Size;
            handleArray = Marshal.AllocHGlobal(handleBytes);
            Marshal.Copy(handles, 0, handleArray, handles.Length);
            const uint ExtendedStartupInfoPresent = 0x00080000;
            const nuint ProcThreadAttributeHandleList = 0x00020002;
            if (!UpdateProcThreadAttribute(attributeList, 0, ProcThreadAttributeHandleList, handleArray,
                (nuint)handleBytes, IntPtr.Zero, IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            var startup = new STARTUPINFOEX { StartupInfo = si, AttributeList = attributeList };
            uint flags = ExtendedStartupInfoPresent | CreateSuspended | CreateNoWindow | CreateUnicodeEnvironment;
            if (!CreateProcessW(
                appName,
                cmdBuilder,
                IntPtr.Zero,
                IntPtr.Zero,
                bInheritHandles: true,
                flags,
                envBlock,
                lpCurrentDirectory: null,
                ref startup,
                out pi))
            {
                throw new InvalidOperationException($"CreateProcessW(CREATE_SUSPENDED) failed (Win32 {Marshal.GetLastWin32Error()}).");
            }
            processCreated = true;
            double t1 = sw.Elapsed.TotalMilliseconds;

            // Close child-side inherited pipe ends in parent immediately.
            SafeClose(ref stdinRead);
            SafeClose(ref stdoutWrite);
            SafeClose(ref nulStdErr);

            // Bind Win32 Job Object BEFORE resuming the worker thread!
            job = new WindowsJobObject(jobMemoryLimitBytes);
            job.AssignProcessHandle(pi.hProcess);
            double t2 = sw.Elapsed.TotalMilliseconds;

            var (limitFlags, readbackLimit, _, preResumePeakJob) = job.QueryExtendedLimits();
            if ((limitFlags & JobLimitRequiredMask) != JobLimitRequiredMask || readbackLimit != jobMemoryLimitBytes)
            {
                throw new InvalidOperationException(
                    $"Win32 Job readback mismatch: flags=0x{limitFlags:X}, limit={readbackLimit} != {jobMemoryLimitBytes}.");
            }

            if (preResumePeakJob > jobMemoryLimitBytes)
            {
                throw new PreLaunchWorkerBudgetException(
                    $"SuspendedWorkerPeakExceededJobLimit(preResumePeak={preResumePeakJob},cap={jobMemoryLimitBytes})");
            }

            uint prevSuspend = ResumeThread(pi.hThread);
            if (prevSuspend == uint.MaxValue)
            {
                throw new InvalidOperationException($"ResumeThread failed (Win32 {Marshal.GetLastWin32Error()}).");
            }
            double t3 = sw.Elapsed.TotalMilliseconds;

            SafeClose(ref pi.hThread);
            Process proc = Process.GetProcessById((int)pi.dwProcessId);
            _ = proc.SafeHandle; // Retain the kernel process object even after exit.
            SafeClose(ref pi.hProcess);

            var stdinStream = new FileStream(new SafeFileHandle(stdinWrite, ownsHandle: true), FileAccess.Write, bufferSize: 4096, isAsync: false);
            stdinWrite = IntPtr.Zero;
            var stdoutStream = new FileStream(new SafeFileHandle(stdoutRead, ownsHandle: true), FileAccess.Read, bufferSize: 4096, isAsync: false);
            stdoutRead = IntPtr.Zero;

            var timeline = new WorkerLaunchTimeline(
                ProcessCreated: true,
                RefusedPreLaunch: false,
                AssignedBeforeResume: true,
                RequestedJobLimitBytes: jobMemoryLimitBytes,
                PreLaunchEstimateBytes: startupEstimateBytes,
                ImageSizeEstimateBytes: imageEstimateBytes,
                ObservedIdleProbeCommitBytes: observedIdleProbeCommitBytes,
                PlannedStageBytes: plannedStageBytes,
                KernelReadbackJobLimitBytes: readbackLimit,
                KernelReadbackLimitFlags: limitFlags,
                PreResumePeakJobCommitBytes: preResumePeakJob,
                T0CheckStartMs: t0,
                T1CreateSuspendedMs: t1,
                T2JobAssignedMs: t2,
                T3ThreadResumedMs: t3,
                Detail: $"BoundBeforeResume(pid={proc.Id},limit={readbackLimit}B,flags=0x{limitFlags:X},preResumePeak={preResumePeakJob}B)");

            return new LaunchResult(proc, job, stdinStream, stdoutStream, timeline);
        }
        catch
        {
            if (processCreated && pi.hProcess != IntPtr.Zero)
            {
                try { job?.Terminate(1); } catch { }
                try { TerminateProcess(pi.hProcess, 1); } catch { }
            }
            try { job?.Dispose(); } catch { }
            SafeClose(ref pi.hThread);
            SafeClose(ref pi.hProcess);
            SafeClose(ref stdinRead);
            SafeClose(ref stdinWrite);
            SafeClose(ref stdoutRead);
            SafeClose(ref stdoutWrite);
            SafeClose(ref nulStdErr);
            throw;
        }
        finally
        {
            if (initialized) DeleteProcThreadAttributeList(attributeList);
            Marshal.FreeHGlobal(attributeList);
            Marshal.FreeHGlobal(handleArray);
        }
    }

    private static void SafeClose(ref IntPtr handle)
    {
        if (handle != IntPtr.Zero && handle != InvalidHandleValue)
        {
            CloseHandle(handle);
            handle = IntPtr.Zero;
        }
    }

    private static string QuoteWindowsArg(string arg)
    {
        if (string.IsNullOrEmpty(arg))
            return "\"\"";
        bool needsQuote = false;
        foreach (char c in arg)
        {
            if (char.IsWhiteSpace(c) || c == '"')
            {
                needsQuote = true;
                break;
            }
        }
        if (!needsQuote)
            return arg;

        var sb = new StringBuilder(arg.Length + 2);
        sb.Append('"');
        int backslashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
            }
            else if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }
                sb.Append(c);
            }
        }
        if (backslashes > 0)
            sb.Append('\\', backslashes * 2);
        sb.Append('"');
        return sb.ToString();
    }

    private static byte[] BuildUnicodeEnvironmentBlock(IReadOnlyDictionary<string, string>? extraEnv)
    {
        var env = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string k && !string.IsNullOrEmpty(k) && entry.Value is string v)
            {
                env[k] = v;
            }
        }

        env["OPENBLAS_NUM_THREADS"] = "1";
        env["OMP_NUM_THREADS"] = "1";
        env["DOTNET_PROCESSOR_COUNT"] = "1";

        if (extraEnv is not null)
        {
            foreach (var kv in extraEnv)
            {
                if (string.IsNullOrEmpty(kv.Value))
                    env.Remove(kv.Key);
                else
                    env[kv.Key] = kv.Value;
            }
        }

        var sb = new StringBuilder(4096);
        foreach (var kv in env)
        {
            sb.Append(kv.Key);
            sb.Append('=');
            sb.Append(kv.Value);
            sb.Append('\0');
        }
        sb.Append('\0');
        return Encoding.Unicode.GetBytes(sb.ToString());
    }
}

/// <summary>
/// Out-of-process isolated worker host communicating over versioned binary stdin/stdout IPC.
/// Enforces B2 Budget v1 explicit stage memory cap (32 MiB), worker tree memory limit (512 MiB via Win32 Job),
/// single-threaded sequential execution, crash recovery, and &lt;= 1 s cancellation tree kill.
/// </summary>
public sealed class IsolatedNativeWorkerClient : INativeAbiRunner
{
    private const uint Magic = 0x33475341U; // "ASG3"
    private const uint ProtocolVersion = 1U;
    private const uint EndianMarker = 0x01020304U;

    private const int CmdProbe = 1;
    private const int CmdQuery = 2;
    private const int CmdRun = 3;
    private const int CmdShutdown = 4;
    private const int CmdCertify = 5;

    private const int CertFrameResultOk = 0;
    private const int CertFrameError = 1;
    private const int CertFrameOom = 2;
    private const int CertFrameTimeout = 3;
    private const int CertFrameNativeStageBegin = 10;
    private const int CertFrameNativeStageEnd = 11;

    private static readonly JsonSerializerOptions IpcJsonOpts = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    private readonly string _nativeDirOrFile;
    private readonly G3BudgetV1 _budget;
    private readonly bool _requireManifest;
    private readonly bool _allowFaultFixture;
    private readonly Dictionary<string, string>? _extraEnv;
    private readonly object _terminateLock = new();

    private Process? _worker;
    private WindowsJobObject? _job;
    private ulong _activeJobLimitBytes;
    private ulong _observedIdleProbeCommitBytes;
    private Stream? _stdinStream;
    private Stream? _stdoutStream;
    private BinaryWriter? _writer;
    private BinaryReader? _reader;
    private LoadedNativeLibraryInfo? _cachedProbe;

    public WorkerLaunchTimeline? LastLaunchTimeline { get; private set; }
    public NativeCallSupervisionTimeline? LastCallTimeline { get; private set; }
    public ulong ObservedIdleProbeCommitBytes => _observedIdleProbeCommitBytes;

    public IsolatedNativeWorkerClient(
        string nativeDirOrFile,
        G3BudgetV1? budget = null,
        bool requireManifest = true,
        bool allowFaultFixture = false,
        Dictionary<string, string>? extraEnv = null)
    {
        _nativeDirOrFile = Path.GetFullPath(nativeDirOrFile);
        _budget = budget ?? new G3BudgetV1();
        _requireManifest = requireManifest;
        _allowFaultFixture = allowFaultFixture;
        _extraEnv = extraEnv;
    }

    public string MemoryLimitMechanism => OperatingSystem.IsWindows()
        ? $"Win32JobObject(JOB_OBJECT_LIMIT_JOB_MEMORY={_budget.MaxWorkerTreePeakBytes}B,PeakJobMemoryUsed+PeakWorkingSet64)"
        : OperatingSystem.IsLinux()
            ? "Linux(cgroup-v2/VmHWM-not-verified-on-win-host)"
            : "macOS(rusage-RSS-not-verified-on-win-host)";

    internal Func<Process, bool> ConfirmExit { private get; set; } = process => process.WaitForExit(0);
    internal int? ActiveWorkerPid => _worker?.Id;
    internal bool LastExitConfirmed { get; private set; }
    internal int? LastExitedPid { get; private set; }
    private bool _quarantined;
    private bool _disposed;
    private Process? _unconfirmedExit;

    internal bool RequiresRecovery => _disposed || _quarantined || _worker is { HasExited: true };

    internal bool TryRecoverCertification(G3BudgetV1 budget)
    {
        if (_disposed) return false;
        TearDownWorker();
        if (_unconfirmedExit is { } pending)
        {
            if (!pending.WaitForExit(0) || !ConfirmExit(pending)) return false;
            LastExitedPid = pending.Id;
            LastExitConfirmed = true;
            pending.Dispose();
            _unconfirmedExit = null;
        }
        if (_worker != null || _job != null || _reader != null || _writer != null ||
            _stdinStream != null || _stdoutStream != null || _activeJobLimitBytes != 0 ||
            !ResourceGuard.CheckCurrentProcessTreeBudget(Math.Min(budget.MaxWorkerTreePeakBytes, _budget.MaxWorkerTreePeakBytes), 0, out _, out _))
            return false;
        _cachedProbe = null;
        LastCallTimeline = null;
        LastLaunchTimeline = null;
        _quarantined = false;
        return true;
    }

    private void EnsureWorkerStarted(ulong? overrideJobLimitBytes = null, ulong plannedStageBytes = 0UL)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(IsolatedNativeWorkerClient));
        if (_worker is { HasExited: true }) _quarantined = true;
        if (_quarantined) throw new InvalidOperationException("WorkerRecoveryRequired");
        ulong desiredLimit = overrideJobLimitBytes.HasValue
            ? Math.Min(_budget.MaxWorkerTreePeakBytes, overrideJobLimitBytes.Value)
            : _budget.MaxWorkerTreePeakBytes;

        ulong estimate = ResourceGuard.EstimateWorkerStartupBytes(
            _nativeDirOrFile,
            _observedIdleProbeCommitBytes,
            plannedStageBytes,
            out ulong imageEstimate);

        // Never reuse or inherit a cached worker whose active Job limit differs from desiredLimit,
        // and refuse BEFORE creating any child process if desiredLimit cannot cover the startup estimate.
        if (desiredLimit == 0 || desiredLimit < estimate)
        {
            TearDownWorker();
            LastLaunchTimeline = new WorkerLaunchTimeline(
                ProcessCreated: false,
                RefusedPreLaunch: true,
                AssignedBeforeResume: false,
                RequestedJobLimitBytes: desiredLimit,
                PreLaunchEstimateBytes: estimate,
                ImageSizeEstimateBytes: imageEstimate,
                ObservedIdleProbeCommitBytes: _observedIdleProbeCommitBytes,
                PlannedStageBytes: plannedStageBytes,
                KernelReadbackJobLimitBytes: 0UL,
                KernelReadbackLimitFlags: 0U,
                PreResumePeakJobCommitBytes: 0UL,
                T0CheckStartMs: 0.0,
                T1CreateSuspendedMs: 0.0,
                T2JobAssignedMs: 0.0,
                T3ThreadResumedMs: 0.0,
                Detail: $"StartupEstimateExceedsBudget(estimate={estimate},cap={desiredLimit})");
            throw new PreLaunchWorkerBudgetException(
                $"StartupEstimateExceedsBudget(estimate={estimate},cap={desiredLimit})");
        }

        if (_worker is not null && !_worker.HasExited && _activeJobLimitBytes == desiredLimit)
            return;

        TearDownWorker();
        if (_quarantined) throw new InvalidOperationException("WorkerExitUnconfirmed");
        LastExitConfirmed = false;
        LastExitedPid = null;

        string entryAssembly = typeof(IsolatedNativeWorkerClient).Assembly.Location;
        string exePath = Environment.ProcessPath ?? "dotnet";
        var args = new List<string>(6);
        if (Path.GetFileNameWithoutExtension(exePath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            args.Add(entryAssembly);
        }
        args.Add("--worker");
        args.Add("--native-path");
        args.Add(_nativeDirOrFile);
        if (!_requireManifest)
        {
            args.Add("--allow-fault-fixture");
        }

        if (OperatingSystem.IsWindows())
        {
            var launched = WindowsSuspendedProcessLauncher.LaunchBoundWorker(
                exePath,
                args,
                _extraEnv,
                desiredLimit,
                estimate,
                imageEstimate,
                _observedIdleProbeCommitBytes,
                plannedStageBytes);
            _worker = launched.Process;
            _job = launched.Job;
            _activeJobLimitBytes = desiredLimit;
            _stdinStream = launched.StdinStream;
            _stdoutStream = launched.StdoutStream;
            _writer = new BinaryWriter(_stdinStream, Encoding.UTF8, leaveOpen: true);
            _reader = new BinaryReader(_stdoutStream, Encoding.UTF8, leaveOpen: true);
            LastLaunchTimeline = launched.Timeline;
            return;
        }

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string arg in args)
            psi.ArgumentList.Add(arg);

        // Enforce single-thread environment hygiene inside worker process.
        psi.Environment["OPENBLAS_NUM_THREADS"] = "1";
        psi.Environment["OMP_NUM_THREADS"] = "1";
        psi.Environment["DOTNET_PROCESSOR_COUNT"] = "1";
        if (_extraEnv is not null)
        {
            foreach (var kv in _extraEnv)
            {
                psi.Environment[kv.Key] = kv.Value;
            }
        }

        var proc = new Process { StartInfo = psi };
        if (!proc.Start())
            throw new InvalidOperationException("Failed to start isolated G3 native worker process.");

        _activeJobLimitBytes = desiredLimit;
        _worker = proc;
        _stdinStream = proc.StandardInput.BaseStream;
        _stdoutStream = proc.StandardOutput.BaseStream;
        _writer = new BinaryWriter(_stdinStream, Encoding.UTF8, leaveOpen: true);
        _reader = new BinaryReader(_stdoutStream, Encoding.UTF8, leaveOpen: true);
        LastLaunchTimeline = new WorkerLaunchTimeline(
            ProcessCreated: true,
            RefusedPreLaunch: false,
            AssignedBeforeResume: false,
            RequestedJobLimitBytes: desiredLimit,
            PreLaunchEstimateBytes: estimate,
            ImageSizeEstimateBytes: imageEstimate,
            ObservedIdleProbeCommitBytes: _observedIdleProbeCommitBytes,
            PlannedStageBytes: plannedStageBytes,
            KernelReadbackJobLimitBytes: 0UL,
            KernelReadbackLimitFlags: 0U,
            PreResumePeakJobCommitBytes: 0UL,
            T0CheckStartMs: 0.0,
            T1CreateSuspendedMs: 0.0,
            T2JobAssignedMs: 0.0,
            T3ThreadResumedMs: 0.0,
            Detail: "NonWindowsProcessStart");
    }

    private (long PeakWset, long PeakJob) ReadWorkerMemoryPeaks()
    {
        long wset = 0;
        long job = 0;
        try
        {
            if (_worker is not null && !_worker.HasExited)
            {
                _worker.Refresh();
                wset = _worker.PeakWorkingSet64;
            }
        }
        catch { }
        try
        {
            if (_job is not null)
            {
                job = _job.QueryPeakJobMemoryUsed();
            }
        }
        catch { }
        return (wset, job);
    }

    public LoadedNativeLibraryInfo? CapabilityProbe(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!RequiresRecovery && _cachedProbe is not null && _worker is not null)
            return _cachedProbe;

        EnsureWorkerStarted();
        try
        {
            WriteHeader(_writer!, CmdProbe);
            _writer!.Flush();

            int status = _reader!.ReadInt32();
            if (status != 0)
            {
                string err = _reader.ReadString();
                InvalidateWorker();
                throw new InvalidOperationException($"Worker capability probe failed: {err}");
            }

            string rid = _reader.ReadString();
            string resolvedPath = _reader.ReadString();
            string sha = _reader.ReadString();
            long byteLen = _reader.ReadInt64();
            uint abiVer = _reader.ReadUInt32();
            bool verified = _reader.ReadBoolean();
            string policy = _reader.ReadString();
            string manifestJson = _reader.ReadString();
            NativeManifestRecord? manifest = string.IsNullOrEmpty(manifestJson)
                ? null
                : System.Text.Json.JsonSerializer.Deserialize<NativeManifestRecord>(manifestJson);

            _cachedProbe = new LoadedNativeLibraryInfo(rid, resolvedPath, sha, byteLen, abiVer, manifest, verified, policy);
            var (_, idlePeakJob) = ReadWorkerMemoryPeaks();
            if (idlePeakJob > 0)
            {
                _observedIdleProbeCommitBytes = Math.Max(_observedIdleProbeCommitBytes, (ulong)idlePeakJob);
            }
            return _cachedProbe;
        }
        catch
        {
            InvalidateWorker();
            throw;
        }
    }

    public NativeQueryResponse Query(
        NativeOp op,
        int n,
        int ld,
        ulong workCapBytes,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var sw = Stopwatch.StartNew();
        if (_budget.SingleFp64TimeoutMs <= 0) throw new TimeoutException("WorkspaceQueryDeadline");
        if (!Enum.IsDefined(op) || n is < 1 or > 240 || ld != n)
            return new NativeQueryResponse((int)NativeReturnCode.ParamError, int.MinValue, 0, 0, 0, 0);
        ulong queryBytes = ResourceGuard.ComputeNativeQueryBytes(op, n);
        if (n > _budget.MaxOrder || queryBytes > _budget.MaxExplicitFp64StageBytes)
            return new NativeQueryResponse((int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, 0, 0);
        EnsureWorkerStarted(plannedStageBytes: queryBytes);
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(ct);
        guard.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(0, _budget.SingleFp64TimeoutMs - sw.Elapsed.TotalMilliseconds)));
        using var registration = guard.Token.Register(() => ForceTerminateWorkerWithGrace(_budget.CancelGraceMs, true));
        try
        {
            WriteHeader(_writer!, CmdQuery);
            _writer!.Write((int)op);
            _writer.Write(n);
            _writer.Write(ld);
            _writer.Write(workCapBytes);
            _writer.Flush();

            int rc = _reader!.ReadInt32();
            int info = _reader.ReadInt32();
            ulong workBytes = _reader.ReadUInt64();
            long workerWset = _reader.ReadInt64();
            var (hostWset, peakJob) = ReadWorkerMemoryPeaks();
            ct.ThrowIfCancellationRequested();
            if (guard.IsCancellationRequested || sw.Elapsed.TotalMilliseconds >= _budget.SingleFp64TimeoutMs)
                throw new TimeoutException("WorkspaceQueryDeadline");
            return new NativeQueryResponse(
                rc, info, workBytes, sw.Elapsed.TotalMilliseconds,
                Math.Max(workerWset, hostWset), peakJob);
        }
        catch (Exception)
        {
            InvalidateWorker();
            ct.ThrowIfCancellationRequested();
            if (guard.IsCancellationRequested || sw.Elapsed.TotalMilliseconds >= _budget.SingleFp64TimeoutMs)
                throw new TimeoutException("WorkspaceQueryDeadline");
            return new NativeQueryResponse(
                (int)NativeReturnCode.InternalError, int.MinValue, 0, sw.Elapsed.TotalMilliseconds, 0, 0);
        }
    }

    public NativeRunResponse Run(
        NativeOp op,
        int n,
        int ld,
        ReadOnlySpan<double> kColMajor,
        ReadOnlySpan<double> kgColMajor,
        ulong workCapBytes,
        int timeoutMs,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
            throw new OperationCanceledException(ct);
        if (timeoutMs <= 0)
            throw new TimeoutException($"Native worker timeout <= 0 ({timeoutMs} ms).");

        int validation = ValidateRun(op, n, ld, (ulong)kColMajor.Length, (ulong)kgColMajor.Length, _budget.MaxOrder);
        if (validation != 0)
            return new NativeRunResponse(validation, int.MinValue, 0, 0, 0, 0, 0, 0, true, null, "InvalidRunDimensionsOrCapacity");

        var sw = Stopwatch.StartNew();
        // Pre-call itemized explicit fp64 stage accounting BEFORE launching worker or entering LAPACK.
        ulong effectiveWorkCap = workCapBytes;
        ulong plannedStageBytes = 0UL;
        ExplicitStageAccounting acct;
        try
        {
            acct = ResourceGuard.ComputeNativeStageAccounting(
                op, n, queriedWorkBytes: null, usesIpc: true, includeCallerOriginalAndTransform: false,
                actualInputBytes: checked(8UL * ((ulong)kColMajor.Length + (ulong)kgColMajor.Length)));
        }
        catch (OverflowException)
        {
            return new NativeRunResponse(
                (int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, 0, 0.0, 0, 0, true, null,
                "Explicit stage accounting overflow.");
        }

        if (acct.FixedPreWorkspaceBytes > _budget.MaxExplicitFp64StageBytes ||
            acct.TotalExplicitBytes > _budget.MaxExplicitFp64StageBytes)
        {
            return new NativeRunResponse(
                (int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, 0, 0.0, 0, 0, true, null,
                $"Explicit stage bytes ({acct.TotalExplicitBytes}, fixed={acct.FixedPreWorkspaceBytes}, minWork={acct.MinWorkspaceBytes}) exceed budget ({_budget.MaxExplicitFp64StageBytes}).");
        }

        ulong remStageForWork = _budget.MaxExplicitFp64StageBytes - acct.FixedPreWorkspaceBytes;
        if (effectiveWorkCap > remStageForWork)
            effectiveWorkCap = remStageForWork;
        plannedStageBytes = acct.TotalExplicitBytes;

        try
        {
            EnsureWorkerStarted(plannedStageBytes: plannedStageBytes);
        }
        catch (PreLaunchWorkerBudgetException ex)
        {
            return new NativeRunResponse(
                (int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, 0, 0.0, 0, 0, true, null,
                ex.Message);
        }

        byte[] kBytes = DoublesToLittleEndianBytes(kColMajor);
        byte[] kgBytes = DoublesToLittleEndianBytes(kgColMajor);
        byte[] kHash = SHA256.HashData(kBytes);
        byte[] kgHash = SHA256.HashData(kgBytes);

        ct.ThrowIfCancellationRequested();
        if (sw.Elapsed.TotalMilliseconds >= timeoutMs) throw new TimeoutException("NativeRunDeadline");
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linkedCts.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(0, timeoutMs - sw.Elapsed.TotalMilliseconds)));

        // Watchdog task enforces <= CancelGraceMs kill on cancellation or hard timeout.
        int timedOutOrCancelled = 0;
        using var reg = linkedCts.Token.Register(() =>
        {
            if (Interlocked.CompareExchange(ref timedOutOrCancelled, ct.IsCancellationRequested ? 1 : 2, 0) == 0)
            {
                ForceTerminateWorkerWithGrace(_budget.CancelGraceMs, immediateKill: true);
            }
        });

        try
        {
            WriteHeader(_writer!, CmdRun);
            _writer!.Write((int)op);
            _writer.Write(n);
            _writer.Write(ld);
            _writer.Write(effectiveWorkCap);
            _writer.Write((ulong)kColMajor.Length);
            _writer.Write((ulong)kgColMajor.Length);
            _writer.Write(kHash);
            _writer.Write(kgHash);
            _writer.Write(kBytes);
            _writer.Write(kgBytes);
            _writer.Flush();

            int rc = _reader!.ReadInt32();
            int info = _reader.ReadInt32();
            int ilo = _reader.ReadInt32();
            int ihi = _reader.ReadInt32();
            ulong workBytes = _reader.ReadUInt64();
            bool inputsUnchanged = _reader.ReadBoolean();
            long workerWset = _reader.ReadInt64();
            int outByteLen = _reader.ReadInt32();

            double[]? output = null;
            int requiredOutput = rc == 0 ? checked(8 * (2 * n * n + 7 * n + 2)) : 0;
            if (outByteLen != requiredOutput) throw new InvalidDataException("Invalid native output length.");
            if (outByteLen > 0)
            {
                byte[] outRaw = _reader.ReadBytes(outByteLen);
                byte[] expectedHash = _reader.ReadBytes(32);
                byte[] actualHash = SHA256.HashData(outRaw);
                if (!actualHash.AsSpan().SequenceEqual(expectedHash))
                {
                    InvalidateWorker();
                    return new NativeRunResponse(
                        (int)NativeReturnCode.InternalError, int.MinValue, 0, 0, workBytes,
                        sw.Elapsed.TotalMilliseconds, workerWset, 0, false, null, "IPC output SHA-256 mismatch.");
                }
                output = LittleEndianBytesToDoubles(outRaw);
            }

            if (ct.IsCancellationRequested)
                throw new OperationCanceledException(ct);
            if (Volatile.Read(ref timedOutOrCancelled) == 2 || sw.Elapsed.TotalMilliseconds > timeoutMs)
                throw new TimeoutException($"Native worker exceeded timeout ({timeoutMs} ms).");

            // Reject unknown return codes per B2 abi.md.
            if (rc < 0 || rc > 7)
            {
                InvalidateWorker();
                return new NativeRunResponse(
                    (int)NativeReturnCode.InternalError, info, 0, 0, workBytes,
                    sw.Elapsed.TotalMilliseconds, workerWset, 0, inputsUnchanged, null,
                    $"Unknown ABI return code: {rc}.");
            }

            var (hostWset, peakJob) = ReadWorkerMemoryPeaks();
            long peakWset = Math.Max(workerWset, hostWset);

            // Enforce hard worker peak memory budget check before committing result.
            if (peakJob > (long)_budget.MaxWorkerTreePeakBytes || peakWset > (long)_budget.MaxWorkerTreePeakBytes)
            {
                return new NativeRunResponse(
                    (int)NativeReturnCode.CapacityOrBudgetError, info, 0, 0, workBytes,
                    sw.Elapsed.TotalMilliseconds, peakWset, peakJob, inputsUnchanged, null,
                    $"Worker peak memory exceeded budget ({Math.Max(peakJob, peakWset)} > {_budget.MaxWorkerTreePeakBytes}).");
            }

            return new NativeRunResponse(
                rc, info, ilo, ihi, workBytes, sw.Elapsed.TotalMilliseconds,
                peakWset, peakJob, inputsUnchanged, rc == 0 ? output : null, null);
        }
        catch (OperationCanceledException)
        {
            InvalidateWorker();
            throw;
        }
        catch (TimeoutException)
        {
            InvalidateWorker();
            throw;
        }
        catch (Exception ex)
        {
            InvalidateWorker();
            if (ct.IsCancellationRequested || timedOutOrCancelled == 1)
                throw new OperationCanceledException("Native worker cancelled during execution.", ex, ct);
            if (timedOutOrCancelled == 2)
                throw new TimeoutException($"Native worker timed out after {timeoutMs} ms.", ex);

            return new NativeRunResponse(
                (int)NativeReturnCode.InternalError, int.MinValue, 0, 0, 0,
                sw.Elapsed.TotalMilliseconds, 0, 0, false, null,
                $"Worker crash or IPC failure: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// Executes full online certification (native LAPACK + managed 288-bit/exact/cluster certification)
    /// inside the isolated worker process governed by the Win32 Job Object hard commit limit
    /// (JOB_OBJECT_LIMIT_JOB_MEMORY = budget.MaxWorkerTreePeakBytes) and parent-side watchdog timeout/cancel,
    /// including per-native-stage timeout supervision via framed IPC.
    /// </summary>
    internal G3CertificationEnvelope? TryCertifyInWorker(
        double[,] kOriginal,
        double[,] kgOriginal,
        int requestedModes,
        G3BudgetV1 budget,
        BackendCapabilityRecord capability,
        DataSourceKind dataSource,
        string caseLabel,
        string sourceCommitOrArchive,
        bool isDerivedSymmetrizedCopy,
        string? sourceKSha256,
        string? sourceKgSha256,
        string? dofReductionDigest,
        DateTime deadlineUtc,
        ulong plannedStageBytes,
        CancellationToken ct,
        out SpectrumCertificationStatus failureStatus,
        out string failureReason,
        out long outPeakWset,
        out long outPeakJob,
        out SolverAttemptRecord? timedOutAttempt)
    {
        failureStatus = SpectrumCertificationStatus.RefusedGuard;
        failureReason = "UnknownWorkerFailure";
        outPeakWset = 0;
        outPeakJob = 0;
        timedOutAttempt = null;
        LastCallTimeline = null;

        var callSw = Stopwatch.StartNew();
        int nativeInvocationCount = 0;
        int? firstOpCode = null;
        int? firstOrder = null;
        int? firstStageTimeoutMs = null;
        int activeOpCode = 0;
        int activeOrder = 0;
        int activeStageTimeoutMs = 0;
        double activeStageStartMs = 0.0;
        double? t1FirstStageBeginMs = null;
        double? t2DeadlineTriggeredMs = null;
        double? t3WorkerTerminatedMs = null;

        if (ct.IsCancellationRequested)
        {
            failureStatus = SpectrumCertificationStatus.Cancelled;
            failureReason = "Cancelled";
            return null;
        }
        if (DateTime.UtcNow >= deadlineUtc)
        {
            failureStatus = SpectrumCertificationStatus.RefusedTimeout;
            failureReason = "Timeout";
            return null;
        }

        int n = kOriginal.GetLength(0);
        try
        {
            EnsureWorkerStarted(budget.MaxWorkerTreePeakBytes, plannedStageBytes);
        }
        catch (PreLaunchWorkerBudgetException ex)
        {
            outPeakWset = 0;
            outPeakJob = 0;
            failureStatus = SpectrumCertificationStatus.RefusedResourceBudget;
            failureReason = ex.Message;
            return null;
        }
        catch (Exception ex)
        {
            _quarantined = true;
            outPeakWset = 0;
            outPeakJob = 0;
            failureStatus = SpectrumCertificationStatus.RefusedResourceBudget;
            failureReason = $"WorkerStartFailed({ex.GetType().Name})";
            return null;
        }

        if (ct.IsCancellationRequested || DateTime.UtcNow >= deadlineUtc)
        {
            TearDownWorker();
            failureStatus = ct.IsCancellationRequested ? SpectrumCertificationStatus.Cancelled : SpectrumCertificationStatus.RefusedTimeout;
            failureReason = ct.IsCancellationRequested ? "CancelledDuringStartup" : "DeadlineDuringStartup";
            return null;
        }

        double[] kCol = DenseVerificationMath.ToColMajor(kOriginal);
        double[] kgCol = DenseVerificationMath.ToColMajor(kgOriginal);
        byte[] kBytes = DoublesToLittleEndianBytes(kCol);
        byte[] kgBytes = DoublesToLittleEndianBytes(kgCol);
        byte[] kHash = SHA256.HashData(kBytes);
        byte[] kgHash = SHA256.HashData(kgBytes);

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linkedCts.CancelAfter(TimeSpan.FromTicks(Math.Max(0, (deadlineUtc - DateTime.UtcNow).Ticks)));

        // 0 = none, 1 = cancelled, 2 = pair/batch timeout, 3 = single native stage timeout
        int timedOutOrCancelled = 0;
        using var reg = linkedCts.Token.Register(() =>
        {
            int code = ct.IsCancellationRequested ? 1 : 2;
            if (Interlocked.CompareExchange(ref timedOutOrCancelled, code, 0) == 0)
            {
                t2DeadlineTriggeredMs = callSw.Elapsed.TotalMilliseconds;
                ForceTerminateWorkerWithGrace(budget.CancelGraceMs, immediateKill: true);
                t3WorkerTerminatedMs = callSw.Elapsed.TotalMilliseconds;
            }
        });

        CancellationTokenSource? stageCts = null;
        CancellationTokenRegistration stageReg = default;

        void DisarmStageTimer()
        {
            try { stageReg.Dispose(); } catch { }
            stageReg = default;
            try { stageCts?.Dispose(); } catch { }
            stageCts = null;
        }

        SolverAttemptRecord MakeTimedOutAttempt(double elapsedStageMs, string detail, long peakWsetBytes)
        {
            var op = (NativeOp)activeOpCode;
            var tier = op == NativeOp.Dsygvd
                ? CertificationTier.Tier1SymmetricReciprocalOnline
                : CertificationTier.Tier2HomogeneousQzOnline;
            string method = op switch
            {
                NativeOp.Dsygvd => "DSYGVD",
                NativeOp.DggevxN => "DGGEVX-N",
                NativeOp.Dggev => "DGGEV",
                _ => $"NativeOp({activeOpCode})"
            };
            return new SolverAttemptRecord(
                Math.Max(1, nativeInvocationCount),
                0,
                activeOrder > 0 ? activeOrder : n,
                tier,
                method,
                $"timeoutMs={activeStageTimeoutMs}",
                G3OnlineCertifier.SelectionRuleVersion,
                "Timeout",
                detail,
                Math.Max(0.0, elapsedStageMs),
                0,
                peakWsetBytes,
                null,
                null,
                "AbortedOnSingleNativeTimeout");
        }

        try
        {
            WriteHeader(_writer!, CmdCertify);
            _writer!.Write(n);
            _writer.Write(requestedModes);
            _writer.Write(deadlineUtc.Ticks);
            _writer.Write((int)dataSource);
            _writer.Write(caseLabel);
            _writer.Write(sourceCommitOrArchive);
            _writer.Write(isDerivedSymmetrizedCopy);
            _writer.Write(sourceKSha256 ?? "");
            _writer.Write(sourceKgSha256 ?? "");
            _writer.Write(dofReductionDigest ?? "");
            _writer.Write(JsonSerializer.Serialize(budget, IpcJsonOpts));
            _writer.Write(JsonSerializer.Serialize(capability, IpcJsonOpts));
            _writer.Write(kHash);
            _writer.Write(kgHash);
            _writer.Write(kBytes.Length);
            _writer.Write(kBytes);
            _writer.Write(kgBytes.Length);
            _writer.Write(kgBytes);
            _writer.Flush();

            while (true)
            {
                int frame = _reader!.ReadInt32();
                if (frame == CertFrameNativeStageBegin)
                {
                    int stTimeoutMs = _reader.ReadInt32();
                    int stOp = _reader.ReadInt32();
                    int stOrder = _reader.ReadInt32();

                    nativeInvocationCount++;
                    double nowMs = callSw.Elapsed.TotalMilliseconds;
                    if (!t1FirstStageBeginMs.HasValue)
                    {
                        t1FirstStageBeginMs = nowMs;
                        firstOpCode = stOp;
                        firstOrder = stOrder;
                        firstStageTimeoutMs = stTimeoutMs;
                    }
                    activeOpCode = stOp;
                    activeOrder = stOrder;
                    activeStageTimeoutMs = stTimeoutMs;
                    activeStageStartMs = nowMs;

                    DisarmStageTimer();
                    stageCts = new CancellationTokenSource();
                    stageCts.CancelAfter(Math.Max(1, stTimeoutMs));
                    stageReg = stageCts.Token.Register(() =>
                    {
                        if (Interlocked.CompareExchange(ref timedOutOrCancelled, 3, 0) == 0)
                        {
                            t2DeadlineTriggeredMs = callSw.Elapsed.TotalMilliseconds;
                            ForceTerminateWorkerWithGrace(budget.CancelGraceMs, immediateKill: true);
                            t3WorkerTerminatedMs = callSw.Elapsed.TotalMilliseconds;
                        }
                    });
                    continue;
                }

                if (frame == CertFrameNativeStageEnd)
                {
                    _ = _reader.ReadInt32();
                    _ = _reader.ReadDouble();
                    DisarmStageTimer();
                    if (Volatile.Read(ref timedOutOrCancelled) == 3)
                    {
                        throw new TimeoutException($"SingleNativeStageTimeout(op={(NativeOp)activeOpCode},n={activeOrder},timeoutMs={activeStageTimeoutMs},calls={nativeInvocationCount})");
                    }
                    continue;
                }

                DisarmStageTimer();

                if (frame == CertFrameTimeout)
                {
                    string err = _reader.ReadString();
                    var (hw, pj) = ReadWorkerMemoryPeaks();
                    outPeakWset = hw;
                    outPeakJob = pj;
                    TearDownWorker();
                    double reapedMs = callSw.Elapsed.TotalMilliseconds;
                    failureStatus = SpectrumCertificationStatus.RefusedTimeout;
                    failureReason = err;
                    if (nativeInvocationCount > 0)
                        timedOutAttempt = MakeTimedOutAttempt(reapedMs - activeStageStartMs, err, hw);
                    LastCallTimeline = new NativeCallSupervisionTimeline(
                        NativeInvocationCount: nativeInvocationCount,
                        FirstOpCode: firstOpCode,
                        FirstOrder: firstOrder,
                        StageTimeoutMs: firstStageTimeoutMs,
                        TimedOut: true,
                        SingleStageTimedOut: true,
                        Cancelled: false,
                        WorkerTerminated: LastExitConfirmed,
                        WorkerReaped: LastExitConfirmed,
                        T0CallStartMs: 0.0,
                        T1FirstNativeStageBeginMs: t1FirstStageBeginMs,
                        T2DeadlineTriggeredMs: t2DeadlineTriggeredMs ?? reapedMs,
                        T3WorkerTerminatedMs: LastExitConfirmed ? t3WorkerTerminatedMs ?? reapedMs : null,
                        T4WorkerReapedMs: LastExitConfirmed ? reapedMs : null,
                        Detail: err);
                    return null;
                }

                if (frame != CertFrameResultOk)
                {
                    string err = _reader.ReadString();
                    var (hw, pj) = ReadWorkerMemoryPeaks();
                    outPeakWset = hw;
                    outPeakJob = pj;
                    TearDownWorker();
                    failureStatus = frame == CertFrameOom
                        ? SpectrumCertificationStatus.RefusedResourceBudget
                        : SpectrumCertificationStatus.RefusedMathematical;
                    failureReason = err;
                    return null;
                }

                long workerWset = _reader.ReadInt64();
                string envJson = _reader.ReadString();
                double[]? pubLeft = ReadOptionalDoubleArray(_reader, n);
                double[]? fullRight = ReadOptionalDoubleArray(_reader, n);
                double[]? fullLeft = ReadOptionalDoubleArray(_reader, n);

                var (hostWset, peakJob) = ReadWorkerMemoryPeaks();
                long peakWset = Math.Max(workerWset, hostWset);
                outPeakWset = peakWset;
                outPeakJob = peakJob;

                int signal = Volatile.Read(ref timedOutOrCancelled);
                if (ct.IsCancellationRequested || signal == 1)
                {
                    TearDownWorker();
                    double reapedMs = callSw.Elapsed.TotalMilliseconds;
                    failureStatus = SpectrumCertificationStatus.Cancelled;
                    failureReason = "Cancelled";
                    LastCallTimeline = new NativeCallSupervisionTimeline(
                        nativeInvocationCount, firstOpCode, firstOrder, firstStageTimeoutMs,
                        TimedOut: false, SingleStageTimedOut: false, Cancelled: true,
                        WorkerTerminated: LastExitConfirmed, WorkerReaped: LastExitConfirmed,
                        0.0, t1FirstStageBeginMs, t2DeadlineTriggeredMs, LastExitConfirmed ? t3WorkerTerminatedMs : null, LastExitConfirmed ? reapedMs : null, "Cancelled");
                    return null;
                }
                if (signal == 2 || signal == 3)
                {
                    TearDownWorker();
                    double reapedMs = callSw.Elapsed.TotalMilliseconds;
                    failureStatus = SpectrumCertificationStatus.RefusedTimeout;
                    failureReason = signal == 3
                        ? $"SingleNativeStageTimeout(op={(NativeOp)activeOpCode},n={activeOrder},timeoutMs={activeStageTimeoutMs},calls={nativeInvocationCount})"
                        : "Timeout";
                    if (signal == 3)
                        timedOutAttempt = MakeTimedOutAttempt((t2DeadlineTriggeredMs ?? reapedMs) - activeStageStartMs, failureReason, peakWset);
                    LastCallTimeline = new NativeCallSupervisionTimeline(
                        nativeInvocationCount, firstOpCode, firstOrder, firstStageTimeoutMs,
                        TimedOut: true, SingleStageTimedOut: signal == 3, Cancelled: false,
                        WorkerTerminated: LastExitConfirmed, WorkerReaped: LastExitConfirmed,
                        0.0, t1FirstStageBeginMs, t2DeadlineTriggeredMs, LastExitConfirmed ? t3WorkerTerminatedMs : null, LastExitConfirmed ? reapedMs : null, failureReason);
                    return null;
                }

                if (peakJob > (long)budget.MaxWorkerTreePeakBytes || peakWset > (long)budget.MaxWorkerTreePeakBytes)
                {
                    TearDownWorker();
                    failureStatus = SpectrumCertificationStatus.RefusedResourceBudget;
                    failureReason = $"WorkerCertMemoryExceeded(peak={Math.Max(peakJob, peakWset)}>{budget.MaxWorkerTreePeakBytes})";
                    return null;
                }

                var env = JsonSerializer.Deserialize<G3CertificationEnvelope>(envJson, IpcJsonOpts);
                if (env is null)
                {
                    TearDownWorker();
                    failureStatus = SpectrumCertificationStatus.RefusedGuard;
                    failureReason = "WorkerInvalidEnvelope";
                    return null;
                }

                bool envTimedOut = env.Certification.Status == SpectrumCertificationStatus.RefusedTimeout;
                if (envTimedOut || env.Certification.Status == SpectrumCertificationStatus.Cancelled) TearDownWorker();
                LastCallTimeline = new NativeCallSupervisionTimeline(
                    NativeInvocationCount: nativeInvocationCount,
                    FirstOpCode: firstOpCode,
                    FirstOrder: firstOrder,
                    StageTimeoutMs: firstStageTimeoutMs,
                    TimedOut: envTimedOut,
                    SingleStageTimedOut: envTimedOut && env.Certification.ReasonCode.Contains("Timeout", StringComparison.OrdinalIgnoreCase),
                    Cancelled: env.Certification.Status == SpectrumCertificationStatus.Cancelled,
                    WorkerTerminated: LastExitConfirmed,
                    WorkerReaped: LastExitConfirmed,
                    T0CallStartMs: 0.0,
                    T1FirstNativeStageBeginMs: t1FirstStageBeginMs,
                    T2DeadlineTriggeredMs: envTimedOut ? callSw.Elapsed.TotalMilliseconds : null,
                    T3WorkerTerminatedMs: null,
                    T4WorkerReapedMs: LastExitConfirmed ? callSw.Elapsed.TotalMilliseconds : null,
                    Detail: $"{env.Certification.Status}:{env.Certification.ReasonCode}");

                var updatedCert = env.Certification with
                {
                    WorkerPeakWorkingSetBytes = Math.Max(env.Certification.WorkerPeakWorkingSetBytes, peakWset),
                    WorkerPeakJobCommitBytes = Math.Max(env.Certification.WorkerPeakJobCommitBytes, peakJob),
                    PublishedLeftVectorsColMajor = pubLeft,
                    FullRightVectorsColMajor = fullRight,
                    FullLeftVectorsColMajor = fullLeft
                };
                return env with { Certification = updatedCert };
            }
        }
        catch (Exception ex)
        {
            DisarmStageTimer();
            reg.Dispose(); // Join a running cancellation callback before disposing its process handle.
            var (hw, pj) = ReadWorkerMemoryPeaks();
            outPeakWset = hw;
            outPeakJob = pj;
            InvalidateWorker();
            double reapedMs = callSw.Elapsed.TotalMilliseconds;

            int signal = Volatile.Read(ref timedOutOrCancelled);
            if (ct.IsCancellationRequested || signal == 1)
            {
                failureStatus = SpectrumCertificationStatus.Cancelled;
                failureReason = "Cancelled";
                LastCallTimeline = new NativeCallSupervisionTimeline(
                    nativeInvocationCount, firstOpCode, firstOrder, firstStageTimeoutMs,
                    TimedOut: false, SingleStageTimedOut: false, Cancelled: true,
                    WorkerTerminated: LastExitConfirmed, WorkerReaped: LastExitConfirmed,
                    0.0, t1FirstStageBeginMs, t2DeadlineTriggeredMs, LastExitConfirmed ? t3WorkerTerminatedMs : null, LastExitConfirmed ? reapedMs : null, "Cancelled");
                return null;
            }
            if (signal == 3 || ex is TimeoutException)
            {
                failureStatus = SpectrumCertificationStatus.RefusedTimeout;
                failureReason = $"SingleNativeStageTimeout(op={(NativeOp)activeOpCode},n={activeOrder},timeoutMs={activeStageTimeoutMs},calls={nativeInvocationCount})";
                timedOutAttempt = MakeTimedOutAttempt((t2DeadlineTriggeredMs ?? reapedMs) - activeStageStartMs, failureReason, hw);
                LastCallTimeline = new NativeCallSupervisionTimeline(
                    nativeInvocationCount, firstOpCode, firstOrder, firstStageTimeoutMs,
                    TimedOut: true, SingleStageTimedOut: true, Cancelled: false,
                    WorkerTerminated: LastExitConfirmed, WorkerReaped: LastExitConfirmed,
                    0.0, t1FirstStageBeginMs, t2DeadlineTriggeredMs, LastExitConfirmed ? t3WorkerTerminatedMs : null, LastExitConfirmed ? reapedMs : null, failureReason);
                return null;
            }
            if (signal == 2)
            {
                failureStatus = SpectrumCertificationStatus.RefusedTimeout;
                failureReason = "Timeout";
                LastCallTimeline = new NativeCallSupervisionTimeline(
                    nativeInvocationCount, firstOpCode, firstOrder, firstStageTimeoutMs,
                    TimedOut: true, SingleStageTimedOut: false, Cancelled: false,
                    WorkerTerminated: LastExitConfirmed, WorkerReaped: LastExitConfirmed,
                    0.0, t1FirstStageBeginMs, t2DeadlineTriggeredMs, LastExitConfirmed ? t3WorkerTerminatedMs : null, LastExitConfirmed ? reapedMs : null, "Timeout");
                return null;
            }

            bool likelyMemoryLimit =
                pj >= (long)(budget.MaxWorkerTreePeakBytes * 85UL / 100UL) ||
                hw >= (long)(budget.MaxWorkerTreePeakBytes * 85UL / 100UL) ||
                ex is OutOfMemoryException;
            failureStatus = SpectrumCertificationStatus.RefusedResourceBudget;
            failureReason = likelyMemoryLimit
                ? $"WorkerJobMemoryLimitExceeded(peakJob={pj},cap={budget.MaxWorkerTreePeakBytes})"
                : $"WorkerCertProcessFailed({ex.GetType().Name})";
            return null;
        }
    }

    private static void WriteOptionalDoubleArray(BinaryWriter w, double[]? arr)
    {
        if (arr is null)
        {
            w.Write(-1);
            return;
        }
        byte[] raw = DoublesToLittleEndianBytes(arr);
        w.Write(raw.Length);
        if (raw.Length > 0) w.Write(raw);
    }

    private static double[]? ReadOptionalDoubleArray(BinaryReader r, int order)
    {
        int byteLen = r.ReadInt32();
        if (byteLen == -1) return null;
        if (byteLen < 0 || byteLen % sizeof(double) != 0 || byteLen > checked(8 * order * order))
            throw new InvalidDataException("Invalid certification vector length.");
        if (byteLen == 0) return [];
        byte[] raw = r.ReadBytes(byteLen);
        if (raw.Length != byteLen) throw new EndOfStreamException("Truncated IPC double array.");
        return LittleEndianBytesToDoubles(raw);
    }

    private void ForceTerminateWorkerWithGrace(int graceMs, bool immediateKill = false)
    {
        Process? proc;
        WindowsJobObject? job;
        Stream? stdin;
        lock (_terminateLock)
        {
            proc = _worker;
            job = _job;
            stdin = _stdinStream;
        }
        if (proc is null)
            return;

        if (immediateKill)
        {
            try { job?.Terminate(0xC000013AU); } catch { }
            try { proc.Kill(entireProcessTree: true); } catch { }
            try { stdin?.Close(); } catch { }
            try { proc.WaitForExit(Math.Max(graceMs, 500)); } catch { }
            return;
        }

        try { stdin?.Close(); } catch { }
        try
        {
            if (!proc.WaitForExit(Math.Min(graceMs, 50)))
            {
                try { job?.Terminate(0xC000013AU); } catch { }
                try { proc.Kill(entireProcessTree: true); } catch { }
                proc.WaitForExit(Math.Max(graceMs, 500));
            }
        }
        catch { }
    }

    private void InvalidateWorker()
    {
        _quarantined = true;
        TearDownWorker();
    }

    private void TearDownWorker()
    {
        Process? proc;
        WindowsJobObject? job;
        BinaryWriter? writer;
        BinaryReader? reader;
        Stream? stdin;
        Stream? stdout;
        lock (_terminateLock)
        {
            proc = _worker;
            job = _job;
            writer = _writer;
            reader = _reader;
            stdin = _stdinStream;
            stdout = _stdoutStream;
            _worker = null;
            _job = null;
            _writer = null;
            _reader = null;
            _stdinStream = null;
            _stdoutStream = null;
            _activeJobLimitBytes = 0;
        }

        try
        {
            if (writer is not null && proc is not null && !proc.HasExited)
            {
                WriteHeader(writer, CmdShutdown);
                writer.Flush();
                proc.WaitForExit(300);
            }
        }
        catch { }

        try { writer?.Dispose(); } catch { }
        try { reader?.Dispose(); } catch { }
        try { stdin?.Dispose(); } catch { }
        try { stdout?.Dispose(); } catch { }

        // Closing the kill-on-close Job also covers descendants if a terminate call failed.
        if (proc is not null)
        {
            try { if (!proc.HasExited) job?.Terminate(1); } catch (System.ComponentModel.Win32Exception) { }
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        job?.Dispose();
        if (proc is not null)
        {
            try
            {
                LastExitConfirmed = proc.WaitForExit(1000) && ConfirmExit(proc);
                if (LastExitConfirmed) LastExitedPid = proc.Id;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                LastExitConfirmed = false;
            }
            _quarantined |= !LastExitConfirmed;
            if (LastExitConfirmed) proc.Dispose();
            else _unconfirmedExit = proc;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        TearDownWorker();
        _unconfirmedExit?.Dispose();
        _unconfirmedExit = null;
    }

    private static int ValidateRun(NativeOp op, int n, int ld, ulong kCount, ulong kgCount, int maxOrder)
    {
        if (!Enum.IsDefined(op) || n is < 1 or > 240 || ld != n)
            return (int)NativeReturnCode.ParamError;
        ulong required = (ulong)n * (ulong)n;
        return n <= maxOrder && kCount == required && kgCount == required
            ? 0 : (int)NativeReturnCode.CapacityOrBudgetError;
    }

    private static void WriteHeader(BinaryWriter w, int cmd)
    {
        w.Write(Magic);
        w.Write(ProtocolVersion);
        w.Write(EndianMarker);
        w.Write(cmd);
    }

    internal static byte[] DoublesToLittleEndianBytes(ReadOnlySpan<double> values)
    {
        byte[] bytes = new byte[values.Length * sizeof(double)];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(i * sizeof(double), sizeof(double)), values[i]);
        }
        return bytes;
    }

    internal static double[] LittleEndianBytesToDoubles(ReadOnlySpan<byte> bytes)
    {
        int count = bytes.Length / sizeof(double);
        double[] values = new double[count];
        for (int i = 0; i < count; i++)
        {
            values[i] = BinaryPrimitives.ReadDoubleLittleEndian(bytes.Slice(i * sizeof(double), sizeof(double)));
        }
        return values;
    }

    /// <summary>
    /// Isolated worker process main loop (`--worker`).
    /// </summary>
    public static int RunWorkerMain(string nativePath, bool allowFaultFixture)
    {
        using var stdin = Console.OpenStandardInput();
        using var stdout = Console.OpenStandardOutput();
        using var reader = new BinaryReader(stdin);
        using var writer = new BinaryWriter(stdout);

        LoadedNativeLibraryInfo? loaded = null;
        string? loadError = null;
        try
        {
            loaded = NativeSupplyChainLoader.LoadAndVerify(
                nativePath,
                requireManifest: !allowFaultFixture,
                allowFaultFixture: allowFaultFixture);
        }
        catch (Exception ex)
        {
            loadError = $"{ex.GetType().Name}: {ex.Message}";
        }

        while (true)
        {
            uint magic;
            try
            {
                magic = reader.ReadUInt32();
            }
            catch (EndOfStreamException)
            {
                return 0;
            }

            uint ver = reader.ReadUInt32();
            uint endian = reader.ReadUInt32();
            int cmd = reader.ReadInt32();
            if (magic != Magic || ver != ProtocolVersion || endian != EndianMarker)
            {
                return 3;
            }

            if (cmd == CmdShutdown)
            {
                return 0;
            }

            if (cmd == CmdProbe)
            {
                if (loaded is null)
                {
                    writer.Write(1);
                    writer.Write(loadError ?? "Native library failed to load.");
                    writer.Flush();
                    return 4;
                }
                writer.Write(0);
                writer.Write(loaded.Rid);
                writer.Write(loaded.ResolvedFullPath);
                writer.Write(loaded.ActualSha256);
                writer.Write(loaded.ByteLength);
                writer.Write(loaded.AbiVersion);
                writer.Write(loaded.StrictManifestVerified);
                writer.Write(loaded.LoadPolicy);
                writer.Write(loaded.Manifest is null ? "" : System.Text.Json.JsonSerializer.Serialize(loaded.Manifest));
                writer.Flush();
                continue;
            }

            if (loaded is null)
            {
                return 4;
            }

            if (cmd == CmdQuery)
            {
                int op = reader.ReadInt32();
                int n = reader.ReadInt32();
                int ld = reader.ReadInt32();
                ulong cap = reader.ReadUInt64();
                ulong workBytes = 0;
                int info = int.MinValue;
                int rc;
                unsafe
                {
                    rc = NativeAbiV1Imports.QueryWorkspace(op, n, ld, cap, &workBytes, &info);
                }
                long wset = Process.GetCurrentProcess().PeakWorkingSet64;
                writer.Write(rc);
                writer.Write(info);
                writer.Write(workBytes);
                writer.Write(wset);
                writer.Flush();
                continue;
            }

            if (cmd == CmdRun)
            {
                int op = reader.ReadInt32();
                int n = reader.ReadInt32();
                int ld = reader.ReadInt32();
                ulong cap = reader.ReadUInt64();
                ulong kCount = reader.ReadUInt64();
                ulong kgCount = reader.ReadUInt64();
                if (ValidateRun((NativeOp)op, n, ld, kCount, kgCount, 240) != 0) return 5;
                byte[] expectedKHash = reader.ReadBytes(32);
                byte[] expectedKgHash = reader.ReadBytes(32);
                byte[] kRaw = reader.ReadBytes(checked((int)(kCount * sizeof(double))));
                byte[] kgRaw = reader.ReadBytes(checked((int)(kgCount * sizeof(double))));

                if (!SHA256.HashData(kRaw).AsSpan().SequenceEqual(expectedKHash) ||
                    !SHA256.HashData(kgRaw).AsSpan().SequenceEqual(expectedKgHash))
                {
                    return 5;
                }

                double[] kArr = LittleEndianBytesToDoubles(kRaw);
                double[] kgArr = LittleEndianBytesToDoubles(kgRaw);

                ulong outCount = (n >= 1 && n <= 240)
                    ? checked(2UL * (ulong)n * (ulong)n + 7UL * (ulong)n + 2UL)
                    : 1UL;
                double[] outArr = new double[outCount];

                ulong workBytes = 0;
                int qInfo = int.MinValue;
                int ilo = 0, ihi = 0, info = int.MinValue;
                int rc;
                unsafe
                {
                    int qrc = NativeAbiV1Imports.QueryWorkspace(op, n, ld, cap, &workBytes, &qInfo);
                    if (qrc != 0 || workBytes > cap)
                    {
                        rc = qrc != 0 ? qrc : (int)NativeReturnCode.CapacityOrBudgetError;
                        info = qInfo;
                    }
                    else
                    {
                        fixed (double* pk = kArr)
                        fixed (double* pkg = kgArr)
                        fixed (double* pout = outArr)
                        {
                            rc = NativeAbiV1Imports.RunSolver(
                                op, n, ld, pk, kCount, pkg, kgCount,
                                workBytes, pout, outCount, &ilo, &ihi, &info);
                        }
                    }
                }

                // Verify native code did NOT mutate caller input buffers.
                bool inputsUnchanged =
                    SHA256.HashData(DoublesToLittleEndianBytes(kArr)).AsSpan().SequenceEqual(expectedKHash) &&
                    SHA256.HashData(DoublesToLittleEndianBytes(kgArr)).AsSpan().SequenceEqual(expectedKgHash);

                long wset = Process.GetCurrentProcess().PeakWorkingSet64;
                writer.Write(rc);
                writer.Write(info);
                writer.Write(ilo);
                writer.Write(ihi);
                writer.Write(workBytes);
                writer.Write(inputsUnchanged);
                writer.Write(wset);

                if (rc == 0)
                {
                    byte[] outRaw = DoublesToLittleEndianBytes(outArr);
                    byte[] outHash = SHA256.HashData(outRaw);
                    writer.Write(outRaw.Length);
                    writer.Write(outRaw);
                    writer.Write(outHash);
                }
                else
                {
                    writer.Write(0);
                }
                writer.Flush();
                continue;
            }

            if (cmd == CmdCertify)
            {
                int n = reader.ReadInt32();
                int req = reader.ReadInt32();
                var workerDeadline = new DateTime(reader.ReadInt64(), DateTimeKind.Utc);
                var dataSource = (DataSourceKind)reader.ReadInt32();
                string caseLabel = reader.ReadString();
                string sourceCommit = reader.ReadString();
                bool isDerivedSym = reader.ReadBoolean();
                string srcKSha = reader.ReadString();
                string srcKgSha = reader.ReadString();
                string dofDigest = reader.ReadString();
                string budgetJson = reader.ReadString();
                string capJson = reader.ReadString();
                byte[] expectedKHash = reader.ReadBytes(32);
                byte[] expectedKgHash = reader.ReadBytes(32);
                if (n is < 1 or > 240) return 5;
                int expectedBytes = checked(n * n * sizeof(double));
                int kByteLen = reader.ReadInt32();
                if (kByteLen != expectedBytes) return 5;
                byte[] kRaw = reader.ReadBytes(kByteLen);
                int kgByteLen = reader.ReadInt32();
                if (kgByteLen != expectedBytes) return 5;
                byte[] kgRaw = reader.ReadBytes(kgByteLen);

                if (!SHA256.HashData(kRaw).AsSpan().SequenceEqual(expectedKHash) ||
                    !SHA256.HashData(kgRaw).AsSpan().SequenceEqual(expectedKgHash))
                {
                    return 5;
                }

                try
                {
                    var bud = JsonSerializer.Deserialize<G3BudgetV1>(budgetJson, IpcJsonOpts) ?? new G3BudgetV1();
                    var capRec = JsonSerializer.Deserialize<BackendCapabilityRecord>(capJson, IpcJsonOpts)!;
                    double[] kArr = LittleEndianBytesToDoubles(kRaw);
                    double[] kgArr = LittleEndianBytesToDoubles(kgRaw);
                    double[,] kOrig = DenseVerificationMath.FromColMajor(kArr, n, n);
                    double[,] kgOrig = DenseVerificationMath.FromColMajor(kgArr, n, n);

                    using var directRunner = new DirectInWorkerNativeAbiRunner(loaded, bud, n, writer);
                    var workerCert = new G3OnlineCertifier(directRunner, capRec);
                    var env = workerCert.CertifyInProcess(
                        kOrig, kgOrig, req, bud, dataSource, caseLabel, sourceCommit,
                        isDerivedSym,
                        string.IsNullOrEmpty(srcKSha) ? null : srcKSha,
                        string.IsNullOrEmpty(srcKgSha) ? null : srcKgSha,
                        string.IsNullOrEmpty(dofDigest) ? null : dofDigest,
                        workerDeadline,
                        CancellationToken.None);

                    using var curProc = Process.GetCurrentProcess();
                    curProc.Refresh();
                    long wset = curProc.PeakWorkingSet64;
                    string envJson = JsonSerializer.Serialize(env, IpcJsonOpts);

                    writer.Write(CertFrameResultOk);
                    writer.Write(wset);
                    writer.Write(envJson);
                    WriteOptionalDoubleArray(writer, env.Certification.PublishedLeftVectorsColMajor);
                    WriteOptionalDoubleArray(writer, env.Certification.FullRightVectorsColMajor);
                    WriteOptionalDoubleArray(writer, env.Certification.FullLeftVectorsColMajor);
                    writer.Flush();
                }
                catch (TimeoutException ex)
                {
                    writer.Write(CertFrameTimeout);
                    writer.Write(ex.Message);
                    writer.Flush();
                }
                catch (OutOfMemoryException)
                {
                    writer.Write(CertFrameOom);
                    writer.Write("ManagedCertificationOutOfMemory");
                    writer.Flush();
                    return 6;
                }
                catch (Exception ex)
                {
                    writer.Write(CertFrameError);
                    writer.Write($"WorkerCertifyException({ex.GetType().Name})");
                    writer.Flush();
                }
                continue;
            }
        }
    }

    /// <summary>
    /// Direct in-worker INativeAbiRunner used when CmdCertify runs inside the isolated Job-bounded worker process.
    /// Enforces itemized pre-allocation explicit fp64 stage accounting before LAPACK workspace allocation,
    /// emits framed supervision markers so the parent can terminate a hung native call on SingleFp64TimeoutMs,
    /// enforces wall-clock single-stage timeout, and verifies input immutability.
    /// </summary>
    private sealed class DirectInWorkerNativeAbiRunner : INativeAbiRunner
    {
        private readonly LoadedNativeLibraryInfo _loaded;
        private readonly G3BudgetV1 _budget;
        private readonly int _enclosingOrder;
        private readonly BinaryWriter? _supervisionWriter;

        public DirectInWorkerNativeAbiRunner(
            LoadedNativeLibraryInfo loaded,
            G3BudgetV1 budget,
            int enclosingOrder,
            BinaryWriter? supervisionWriter = null)
        {
            _loaded = loaded;
            _budget = budget;
            _enclosingOrder = enclosingOrder;
            _supervisionWriter = supervisionWriter;
        }

        public LoadedNativeLibraryInfo? CapabilityProbe(CancellationToken ct = default) => _loaded;

        public NativeQueryResponse Query(NativeOp op, int n, int ld, ulong workCapBytes, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            ulong workBytes = 0;
            int info = int.MinValue;
            int rc;
            unsafe
            {
                rc = NativeAbiV1Imports.QueryWorkspace((int)op, n, ld, workCapBytes, &workBytes, &info);
            }
            using var p = Process.GetCurrentProcess();
            p.Refresh();
            return new NativeQueryResponse(rc, info, workBytes, sw.Elapsed.TotalMilliseconds, p.PeakWorkingSet64, 0);
        }

        public NativeRunResponse Run(
            NativeOp op, int n, int ld, ReadOnlySpan<double> kColMajor, ReadOnlySpan<double> kgColMajor,
            ulong workCapBytes, int timeoutMs, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested)
                throw new OperationCanceledException(ct);
            if (timeoutMs <= 0)
                throw new TimeoutException($"SingleNativeStageTimeout(op={op},n={n},timeoutMs={timeoutMs})");

            var sw = Stopwatch.StartNew();
            ExplicitStageAccounting? preAcct = null;
            if (n >= 1 && n <= _budget.MaxOrder)
            {
                try
                {
                    preAcct = ResourceGuard.ComputeNativeStageAccounting(
                        op, n, queriedWorkBytes: null, usesIpc: true, includeCallerOriginalAndTransform: true, enclosingOrder: _enclosingOrder);
                }
                catch (OverflowException)
                {
                    return new NativeRunResponse(
                        (int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, 0, 0.0, 0, 0, true, null,
                        "Explicit stage accounting overflow.");
                }

                if (preAcct.FixedPreWorkspaceBytes > _budget.MaxExplicitFp64StageBytes ||
                    preAcct.TotalExplicitBytes > _budget.MaxExplicitFp64StageBytes)
                {
                    return new NativeRunResponse(
                        (int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, 0, 0.0, 0, 0, true, null,
                        $"Explicit stage bytes ({preAcct.TotalExplicitBytes}, fixed={preAcct.FixedPreWorkspaceBytes}, minWork={preAcct.MinWorkspaceBytes}) exceed budget ({_budget.MaxExplicitFp64StageBytes}).");
                }
                ulong remStageForWork = _budget.MaxExplicitFp64StageBytes - preAcct.FixedPreWorkspaceBytes;
                if (workCapBytes > remStageForWork)
                    workCapBytes = remStageForWork;
            }

            if (_supervisionWriter is not null)
            {
                _supervisionWriter.Write(CertFrameNativeStageBegin);
                _supervisionWriter.Write(timeoutMs);
                _supervisionWriter.Write((int)op);
                _supervisionWriter.Write(n);
                _supervisionWriter.Flush();
            }

            var swCall = Stopwatch.StartNew();
            int stageRc = (int)NativeReturnCode.InternalError;
            try
            {
                // Query LAPACK workspace BEFORE allocating outArr or entering RunSolver!
                ulong workBytes = 0;
                int qInfo = int.MinValue;
                unsafe
                {
                    int qrc = NativeAbiV1Imports.QueryWorkspace((int)op, n, ld, workCapBytes, &workBytes, &qInfo);
                    stageRc = qrc;
                    if (swCall.Elapsed.TotalMilliseconds >= timeoutMs) throw new TimeoutException("WorkspaceQueryDeadline");
                    if (qrc != 0)
                    {
                        return new NativeRunResponse(qrc, qInfo, 0, 0, workBytes, sw.Elapsed.TotalMilliseconds, 0, 0, true, null, $"WorkspaceQueryFailed({(NativeReturnCode)qrc})") { FailureStage = "Query" };
                    }
                }

                if (preAcct is not null)
                {
                    var postQueryAcct = ResourceGuard.ComputeNativeStageAccounting(
                        op, n, queriedWorkBytes: workBytes, usesIpc: true, includeCallerOriginalAndTransform: true, enclosingOrder: _enclosingOrder);
                    if (workBytes > workCapBytes || postQueryAcct.TotalExplicitBytes > _budget.MaxExplicitFp64StageBytes)
                    {
                        return new NativeRunResponse(
                            (int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, workBytes,
                            sw.Elapsed.TotalMilliseconds, 0, 0, true, null,
                            $"Queried stage bytes ({postQueryAcct.TotalExplicitBytes}, fixed={postQueryAcct.FixedPreWorkspaceBytes}, work={workBytes}) exceed budget ({_budget.MaxExplicitFp64StageBytes}).");
                    }
                }

                double[] kArr = kColMajor.ToArray();
                double[] kgArr = kgColMajor.ToArray();
                byte[] kHash = SHA256.HashData(DoublesToLittleEndianBytes(kArr));
                byte[] kgHash = SHA256.HashData(DoublesToLittleEndianBytes(kgArr));

                ct.ThrowIfCancellationRequested();
                if (swCall.Elapsed.TotalMilliseconds >= timeoutMs)
                    throw new TimeoutException("WorkspaceQueryDeadline");

                ulong outCount = (n >= 1 && n <= 240)
                    ? checked(2UL * (ulong)n * (ulong)n + 7UL * (ulong)n + 2UL)
                    : 1UL;
                double[] outArr = new double[outCount];

                int ilo = 0, ihi = 0, info = int.MinValue;

                unsafe
                {
                    ulong effectiveCap = workBytes <= workCapBytes ? workBytes : workCapBytes;
                    fixed (double* pk = kArr)
                    fixed (double* pkg = kgArr)
                    fixed (double* pout = outArr)
                    {
                        stageRc = NativeAbiV1Imports.RunSolver(
                            (int)op, n, ld, pk, (ulong)kArr.Length, pkg, (ulong)kgArr.Length,
                            effectiveCap, pout, outCount, &ilo, &ihi, &info);
                    }
                }
                double callElapsedMs = swCall.Elapsed.TotalMilliseconds;

                // Enforce single-native-stage timeout even if the native call returned slightly past deadline!
                if (callElapsedMs > timeoutMs)
                {
                    throw new TimeoutException($"SingleNativeStageTimeout(op={op},n={n},elapsedMs={callElapsedMs:F2},timeoutMs={timeoutMs})");
                }

                bool inputsUnchanged =
                    SHA256.HashData(DoublesToLittleEndianBytes(kArr)).AsSpan().SequenceEqual(kHash) &&
                    SHA256.HashData(DoublesToLittleEndianBytes(kgArr)).AsSpan().SequenceEqual(kgHash);

                using var proc = Process.GetCurrentProcess();
                proc.Refresh();
                long wset = proc.PeakWorkingSet64;
                if (wset > (long)_budget.MaxWorkerTreePeakBytes)
                {
                    return new NativeRunResponse(
                        (int)NativeReturnCode.CapacityOrBudgetError, info, 0, 0, workBytes,
                        sw.Elapsed.TotalMilliseconds, wset, 0, inputsUnchanged, null, "WorkerPeakMemoryExceeded");
                }

                return new NativeRunResponse(
                    stageRc, info, ilo, ihi, workBytes, sw.Elapsed.TotalMilliseconds,
                    wset, 0, inputsUnchanged, stageRc == 0 ? outArr : null, null);
            }
            finally
            {
                if (_supervisionWriter is not null)
                {
                    _supervisionWriter.Write(CertFrameNativeStageEnd);
                    _supervisionWriter.Write(stageRc);
                    _supervisionWriter.Write(swCall.Elapsed.TotalMilliseconds);
                    _supervisionWriter.Flush();
                }
            }
        }

        public void Dispose() { }
    }
}
