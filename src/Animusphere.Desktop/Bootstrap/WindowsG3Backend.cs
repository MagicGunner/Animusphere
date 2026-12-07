using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Experiments.G3;

namespace Animusphere.Desktop.Bootstrap;

internal sealed class WindowsG3Backend
{
    internal const string FrozenSource = "f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea";
    internal const string NativeSha256 = "c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50";
    private const string NativeLibraryName = "animusphere_g3_abi_v1.dll";
    internal static string NativeDirectory => Path.Combine(AppContext.BaseDirectory, "native", "win-x64");

    internal string Describe()
    {
        var (code, detail) = CheckDeployment();
        return code is null
            ? "Windows x64 G3-R candidate detected. Production admission pending."
            : $"Windows x64 G3-R candidate: {code} ({detail}).";
    }

    internal (string? Code, string Detail) CheckDeployment()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return ("G3_UNSUPPORTED_RID", "win-x64 required");

        string library = Path.Combine(NativeDirectory, NativeLibraryName);
        string manifestFile = Path.Combine(NativeDirectory, "native-manifest.json");
        try
        {
            if (!File.Exists(library) || !File.Exists(manifestFile))
                return ("G3_PACKAGE_INCOMPLETE", "native library or manifest missing");
            if (IsReparsePoint(NativeDirectory) || IsReparsePoint(Path.GetDirectoryName(NativeDirectory)!) ||
                IsReparsePoint(library) || IsReparsePoint(manifestFile))
                return ("G3_PACKAGE_PATH", "reparse point");

            var manifest = JsonSerializer.Deserialize<NativeManifestRecord>(File.ReadAllText(manifestFile));
            if (manifest is null || manifest.Rid != "win-x64" || manifest.Architecture != "x86_64")
                return ("G3_PACKAGE_RID", "x86_64 win-x64 manifest required");
            if (manifest.SchemaVersion != "1.0.0" || manifest.AbiVersion != "0x00010000" ||
                manifest.IntegerWidth != "LP64" || manifest.Threading != "SingleThreadSequential" ||
                manifest.OpenBlasVersion != "0.3.30" || manifest.LapackVersion != "3.12.0" ||
                manifest.LibraryFileName != NativeLibraryName)
                return ("G3_PACKAGE_ABI", "ABI v1 and pinned library versions required");

            using var stream = File.OpenRead(library);
            if (stream.Length != manifest.ByteLength ||
                !string.Equals(manifest.Sha256, NativeSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), NativeSha256, StringComparison.OrdinalIgnoreCase))
                return ("G3_PACKAGE_SHA256", "pinned library SHA-256 mismatch");
            return (null, string.Empty);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return ("G3_PACKAGE_UNREADABLE", error.Message);
        }
    }

    internal G3BackendSession Open()
    {
        var (code, detail) = CheckDeployment();
        if (code is not null)
            throw new G3DeploymentException(code, detail);
        var budget = new G3BudgetV1();
        var worker = new IsolatedNativeWorkerClient(NativeDirectory, budget);
        try
        {
            var native = worker.CapabilityProbe() ??
                throw new G3DeploymentException("G3_WORKER_PROBE", "worker capability was unavailable");
            if (!native.StrictManifestVerified || native.AbiVersion != NativeAbiV1Imports.ExpectedAbiVersion ||
                !string.Equals(native.ActualSha256, NativeSha256, StringComparison.OrdinalIgnoreCase))
                throw new G3DeploymentException("G3_WORKER_IDENTITY", "worker probe returned an unexpected identity");
            var capability = AbiAndCounterexampleSuite.BuildCapabilityRecord(native, worker.MemoryLimitMechanism, budget);
            return new G3BackendSession(worker, native, new G3OnlineCertifier(worker, capability), budget);
        }
        catch
        {
            worker.Dispose();
            throw;
        }
    }

    internal static int RunWorker(string path)
    {
        if (!string.Equals(path, NativeDirectory, StringComparison.OrdinalIgnoreCase) ||
            new WindowsG3Backend().CheckDeployment().Code is not null)
            return 2;
        return IsolatedNativeWorkerClient.RunWorkerMain(NativeDirectory, allowFaultFixture: false);
    }

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}

internal sealed class G3DeploymentException(string code, string detail) : Exception(detail)
{
    internal string Code { get; } = code;
}

internal sealed class G3BackendSession(
    IsolatedNativeWorkerClient worker,
    LoadedNativeLibraryInfo native,
    G3OnlineCertifier certifier,
    G3BudgetV1 budget) : IDisposable
{
    internal IsolatedNativeWorkerClient Worker { get; } = worker;
    internal LoadedNativeLibraryInfo Native { get; } = native;
    internal G3OnlineCertifier Certifier { get; } = certifier;
    internal G3BudgetV1 Budget { get; } = budget;

    public void Dispose() => Worker.Dispose();
}
