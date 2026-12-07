using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Animusphere.Experiments.G3;

/// <summary>
/// Isolated C ABI v1 LibraryImport declarations (docs/tasks/B2/abi.md).
/// Loaded ONLY inside isolated worker processes via strict pinned absolute-path resolver.
/// </summary>
public static partial class NativeAbiV1Imports
{
    public const string LibraryName = "animusphere_g3_abi_v1";
    public const uint ExpectedAbiVersion = 0x00010000U;

    [LibraryImport(LibraryName, EntryPoint = "as_g3_abi_v1")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint ProbeAbiVersion();

    [LibraryImport(LibraryName, EntryPoint = "as_g3_query_v1")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int QueryWorkspace(
        int op,
        int n,
        int ld,
        ulong workCapBytes,
        ulong* workBytes,
        int* info);

    [LibraryImport(LibraryName, EntryPoint = "as_g3_run_v1")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int RunSolver(
        int op,
        int n,
        int ld,
        double* k,
        ulong kCount,
        double* kg,
        ulong kgCount,
        ulong workCapBytes,
        double* output,
        ulong outCount,
        int* ilo,
        int* ihi,
        int* info);
}

public sealed record LoadedNativeLibraryInfo(
    string Rid,
    string ResolvedFullPath,
    string ActualSha256,
    long ByteLength,
    uint AbiVersion,
    NativeManifestRecord? Manifest,
    bool StrictManifestVerified,
    string LoadPolicy);

/// <summary>
/// Supply-chain and offline-safe pinned native library loader.
/// On Windows uses LoadLibraryExW with LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32
/// to strictly forbid PATH hijacking.
/// </summary>
public static partial class NativeSupplyChainLoader
{
    private const uint LoadLibrarySearchDllLoadDir = 0x00000100U;
    private const uint LoadLibrarySearchSystem32 = 0x00000800U;
    private static readonly object SyncLock = new();
    private static IntPtr _pinnedHandle = IntPtr.Zero;
    private static LoadedNativeLibraryInfo? _loadedInfo;
    private static bool _resolverRegistered;

    [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr Win32LoadLibraryEx(string lpLibFileName, IntPtr hFile, uint dwFlags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleFileNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint Win32GetModuleFileName(IntPtr hModule, char* lpFilename, uint nSize);

    public static string GetCurrentRid()
    {
        if (OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
            return "win-x64";
        if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
            return "linux-x64";
        if (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            return "osx-arm64";
        return $"{RuntimeInformation.OSDescription}-{RuntimeInformation.ProcessArchitecture}";
    }

    public static string GetExpectedLibraryFileName(string rid) => rid switch
    {
        "win-x64" => "animusphere_g3_abi_v1.dll",
        "linux-x64" => "libanimusphere_g3_abi_v1.so",
        "osx-arm64" => "libanimusphere_g3_abi_v1.dylib",
        _ => throw new PlatformNotSupportedException($"Unsupported G3 RID: {rid}")
    };

    public static LoadedNativeLibraryInfo LoadAndVerify(
        string nativeDirOrFile,
        bool requireManifest = true,
        bool allowFaultFixture = false)
    {
        lock (SyncLock)
        {
            if (_pinnedHandle != IntPtr.Zero && _loadedInfo is not null)
            {
                return _loadedInfo;
            }

            if (string.IsNullOrWhiteSpace(nativeDirOrFile))
                throw new ArgumentException("Native library path must not be empty.", nameof(nativeDirOrFile));
            if (!Path.IsPathFullyQualified(nativeDirOrFile))
                throw new InvalidOperationException($"Refusing non-absolute native path: '{nativeDirOrFile}'.");

            string rid = GetCurrentRid();
            string fullPath;
            string nativeDir;
            if (Directory.Exists(nativeDirOrFile))
            {
                nativeDir = Path.GetFullPath(nativeDirOrFile);
                fullPath = Path.Combine(nativeDir, GetExpectedLibraryFileName(rid));
            }
            else
            {
                fullPath = Path.GetFullPath(nativeDirOrFile);
                nativeDir = Path.GetDirectoryName(fullPath)
                    ?? throw new InvalidOperationException("Unable to determine parent directory.");
            }

            if (!File.Exists(fullPath))
                throw new FileNotFoundException($"Native shim binary not found: '{fullPath}'.", fullPath);

            // Prevent symlink/reparse point escape outside the dedicated native directory.
            var fi = new FileInfo(fullPath);
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.LinkTarget is not null)
                throw new InvalidOperationException($"Refusing symlink/reparse-point native binary: '{fullPath}'.");

            var di = new DirectoryInfo(nativeDir);
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0 || di.LinkTarget is not null)
                throw new InvalidOperationException($"Refusing symlink/reparse-point native directory: '{nativeDir}'.");

            byte[] fileBytes = File.ReadAllBytes(fullPath);
            string actualSha = Convert.ToHexString(SHA256.HashData(fileBytes)).ToLowerInvariant();

            NativeManifestRecord? manifest = null;
            if (requireManifest)
            {
                string manifestPath = Path.Combine(nativeDir, "native-manifest.json");
                if (!File.Exists(manifestPath))
                    throw new FileNotFoundException($"Required supply-chain manifest missing: '{manifestPath}'.", manifestPath);

                manifest = JsonSerializer.Deserialize<NativeManifestRecord>(File.ReadAllText(manifestPath))
                    ?? throw new InvalidDataException("Failed to deserialize native-manifest.json.");

                if (!string.Equals(manifest.Rid, rid, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Manifest RID '{manifest.Rid}' does not match host RID '{rid}'.");
                if (!string.Equals(manifest.LibraryFileName, Path.GetFileName(fullPath), StringComparison.Ordinal))
                    throw new InvalidOperationException($"Manifest library name '{manifest.LibraryFileName}' does not match '{Path.GetFileName(fullPath)}'.");
                if (!string.Equals(manifest.Sha256, actualSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Native binary SHA-256 mismatch! Expected '{manifest.Sha256}', actual '{actualSha}'.");
                if (manifest.ByteLength != fileBytes.LongLength)
                    throw new InvalidOperationException($"Native binary byte length mismatch! Expected {manifest.ByteLength}, actual {fileBytes.LongLength}.");
                if (!string.Equals(manifest.IntegerWidth, "LP64", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Refusing non-LP64 manifest integer width: '{manifest.IntegerWidth}'.");
                if (!string.Equals(manifest.AbiVersion, "0x00010000", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Unsupported manifest ABI version: '{manifest.AbiVersion}'.");
            }
            else if (!allowFaultFixture)
            {
                throw new InvalidOperationException("Unverified loading without manifest is forbidden outside fault-fixture tests.");
            }

            IntPtr handle;
            string policy;
            if (OperatingSystem.IsWindows())
            {
                policy = "Win32:LoadLibraryExW(LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR|LOAD_LIBRARY_SEARCH_SYSTEM32)";
                handle = Win32LoadLibraryEx(fullPath, IntPtr.Zero, LoadLibrarySearchDllLoadDir | LoadLibrarySearchSystem32);
                if (handle == IntPtr.Zero)
                {
                    int win32Err = Marshal.GetLastPInvokeError();
                    throw new DllNotFoundException($"Win32 LoadLibraryExW failed for '{fullPath}' (Win32 error {win32Err}).");
                }

                // Post-load verification: confirm loaded module identity matches canonical path.
                unsafe
                {
                    char* buf = stackalloc char[1024];
                    uint len = Win32GetModuleFileName(handle, buf, 1024);
                    if (len == 0)
                        throw new InvalidOperationException("GetModuleFileNameW failed after loading native shim.");
                    string loadedPath = Path.GetFullPath(new string(buf, 0, (int)len));
                    if (!string.Equals(loadedPath, fullPath, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"Post-load module path mismatch! Expected '{fullPath}', loaded '{loadedPath}'.");
                }
            }
            else
            {
                policy = "Unix:NativeLibrary.Load(AbsoluteCanonicalPath)";
                handle = NativeLibrary.Load(fullPath);
            }

            _pinnedHandle = handle;
            if (!_resolverRegistered)
            {
                NativeLibrary.SetDllImportResolver(typeof(NativeAbiV1Imports).Assembly, (name, _, _) =>
                    string.Equals(name, NativeAbiV1Imports.LibraryName, StringComparison.Ordinal) ? _pinnedHandle : IntPtr.Zero);
                _resolverRegistered = true;
            }

            uint abiVer = NativeAbiV1Imports.ProbeAbiVersion();
            if (abiVer != NativeAbiV1Imports.ExpectedAbiVersion)
            {
                throw new InvalidOperationException(
                    $"Native ABI probe failed for '{fullPath}': expected 0x{NativeAbiV1Imports.ExpectedAbiVersion:X8}, got 0x{abiVer:X8}.");
            }

            _loadedInfo = new LoadedNativeLibraryInfo(
                Rid: rid,
                ResolvedFullPath: fullPath,
                ActualSha256: actualSha,
                ByteLength: fileBytes.LongLength,
                AbiVersion: abiVer,
                Manifest: manifest,
                StrictManifestVerified: requireManifest,
                LoadPolicy: policy);
            return _loadedInfo;
        }
    }
}
