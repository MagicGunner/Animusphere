using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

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
    string? ErrorMessage);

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
        if (_handle == IntPtr.Zero)
            throw new ObjectDisposedException(nameof(WindowsJobObject));
        if (!AssignProcessToJobObject(_handle, process.Handle))
        {
            throw new InvalidOperationException($"AssignProcessToJobObject failed (Win32 {Marshal.GetLastPInvokeError()}).");
        }
    }

    public long QueryPeakJobMemoryUsed()
    {
        if (_handle == IntPtr.Zero)
            return 0;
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
                return (long)info.PeakJobMemoryUsed;
            }
        }
        return 0;
    }

    public void Terminate(uint exitCode = 1)
    {
        if (_handle != IntPtr.Zero)
        {
            TerminateJobObject(_handle, exitCode);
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

    private readonly string _nativeDirOrFile;
    private readonly G3BudgetV1 _budget;
    private readonly bool _requireManifest;
    private readonly bool _allowFaultFixture;
    private readonly Dictionary<string, string>? _extraEnv;

    private Process? _worker;
    private WindowsJobObject? _job;
    private BinaryWriter? _writer;
    private BinaryReader? _reader;
    private LoadedNativeLibraryInfo? _cachedProbe;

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

    private void EnsureWorkerStarted()
    {
        if (_worker is not null && !_worker.HasExited)
            return;

        TearDownWorker();

        string entryAssembly = typeof(IsolatedNativeWorkerClient).Assembly.Location;
        var psi = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath ?? "dotnet",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        if (Path.GetFileNameWithoutExtension(psi.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            psi.ArgumentList.Add(entryAssembly);
        }

        psi.ArgumentList.Add("--worker");
        psi.ArgumentList.Add("--native-path");
        psi.ArgumentList.Add(_nativeDirOrFile);
        if (!_requireManifest)
        {
            psi.ArgumentList.Add("--allow-fault-fixture");
        }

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

        if (OperatingSystem.IsWindows())
        {
            _job = new WindowsJobObject(_budget.MaxWorkerTreePeakBytes);
            try
            {
                _job.AssignProcess(proc);
            }
            catch
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                _job.Dispose();
                _job = null;
                proc.Dispose();
                throw;
            }
        }

        _worker = proc;
        _writer = new BinaryWriter(proc.StandardInput.BaseStream);
        _reader = new BinaryReader(proc.StandardOutput.BaseStream);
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
        if (_cachedProbe is not null && _worker is not null && !_worker.HasExited)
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
                TearDownWorker();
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
            return _cachedProbe;
        }
        catch
        {
            TearDownWorker();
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
        EnsureWorkerStarted();

        var sw = Stopwatch.StartNew();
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
            return new NativeQueryResponse(
                rc, info, workBytes, sw.Elapsed.TotalMilliseconds,
                Math.Max(workerWset, hostWset), peakJob);
        }
        catch (Exception)
        {
            TearDownWorker();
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

        // Pre-call explicit double-precision stage memory accounting (32 MiB cap per B2 abi.md).
        if (n >= 1 && n <= _budget.MaxOrder)
        {
            ulong nn = (ulong)n * (ulong)n;
            ulong explicitBytes = 8UL * (6UL * nn + 7UL * (ulong)n + 2UL) + workCapBytes;
            if (explicitBytes > _budget.MaxExplicitFp64StageBytes)
            {
                return new NativeRunResponse(
                    (int)NativeReturnCode.CapacityOrBudgetError, int.MinValue, 0, 0, 0, 0.0, 0, 0, true, null,
                    $"Explicit stage bytes ({explicitBytes}) exceed budget ({_budget.MaxExplicitFp64StageBytes}).");
            }
        }

        EnsureWorkerStarted();

        byte[] kBytes = DoublesToLittleEndianBytes(kColMajor);
        byte[] kgBytes = DoublesToLittleEndianBytes(kgColMajor);
        byte[] kHash = SHA256.HashData(kBytes);
        byte[] kgHash = SHA256.HashData(kgBytes);

        var sw = Stopwatch.StartNew();
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeoutMs > 0)
        {
            linkedCts.CancelAfter(timeoutMs);
        }

        // Watchdog task enforces <= CancelGraceMs kill on cancellation or hard timeout.
        int timedOutOrCancelled = 0;
        using var reg = linkedCts.Token.Register(() =>
        {
            Interlocked.Exchange(ref timedOutOrCancelled, ct.IsCancellationRequested ? 1 : 2);
            ForceTerminateWorkerWithGrace(_budget.CancelGraceMs);
        });

        try
        {
            WriteHeader(_writer!, CmdRun);
            _writer!.Write((int)op);
            _writer.Write(n);
            _writer.Write(ld);
            _writer.Write(workCapBytes);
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
            if (outByteLen > 0)
            {
                byte[] outRaw = _reader.ReadBytes(outByteLen);
                byte[] expectedHash = _reader.ReadBytes(32);
                byte[] actualHash = SHA256.HashData(outRaw);
                if (!actualHash.AsSpan().SequenceEqual(expectedHash))
                {
                    TearDownWorker();
                    return new NativeRunResponse(
                        (int)NativeReturnCode.InternalError, int.MinValue, 0, 0, workBytes,
                        sw.Elapsed.TotalMilliseconds, workerWset, 0, false, null, "IPC output SHA-256 mismatch.");
                }
                output = LittleEndianBytesToDoubles(outRaw);
            }

            if (ct.IsCancellationRequested)
                throw new OperationCanceledException(ct);
            if (timedOutOrCancelled == 2)
                throw new TimeoutException($"Native worker exceeded timeout ({timeoutMs} ms).");

            // Reject unknown return codes per B2 abi.md.
            if (rc < 0 || rc > 7)
            {
                TearDownWorker();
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
            TearDownWorker();
            throw;
        }
        catch (TimeoutException)
        {
            TearDownWorker();
            throw;
        }
        catch (Exception ex)
        {
            TearDownWorker();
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

    private void ForceTerminateWorkerWithGrace(int graceMs)
    {
        var proc = _worker;
        var job = _job;
        if (proc is null)
            return;
        try { proc.StandardInput.Close(); } catch { }
        try
        {
            if (!proc.WaitForExit(Math.Min(graceMs, 250)))
            {
                job?.Terminate(0xC000013AU);
                try { proc.Kill(entireProcessTree: true); } catch { }
                proc.WaitForExit(Math.Max(graceMs, 500));
            }
        }
        catch { }
    }

    private void TearDownWorker()
    {
        try
        {
            if (_writer is not null && _worker is not null && !_worker.HasExited)
            {
                WriteHeader(_writer, CmdShutdown);
                _writer.Flush();
                _worker.WaitForExit(300);
            }
        }
        catch { }

        try { _writer?.Dispose(); } catch { }
        try { _reader?.Dispose(); } catch { }
        _writer = null;
        _reader = null;

        if (_worker is not null)
        {
            try
            {
                if (!_worker.HasExited)
                {
                    _job?.Terminate(1);
                    _worker.Kill(entireProcessTree: true);
                    _worker.WaitForExit(1000);
                }
            }
            catch { }
            try { _worker.Dispose(); } catch { }
            _worker = null;
        }

        if (_job is not null)
        {
            try { _job.Dispose(); } catch { }
            _job = null;
        }
    }

    public void Dispose() => TearDownWorker();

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
                    ulong effectiveCap = (qrc == 0 && workBytes <= cap) ? workBytes : cap;
                    fixed (double* pk = kArr)
                    fixed (double* pkg = kgArr)
                    fixed (double* pout = outArr)
                    {
                        rc = NativeAbiV1Imports.RunSolver(
                            op, n, ld, pk, kCount, pkg, kgCount,
                            effectiveCap, pout, outCount, &ilo, &ihi, &info);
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
            }
        }
    }
}
