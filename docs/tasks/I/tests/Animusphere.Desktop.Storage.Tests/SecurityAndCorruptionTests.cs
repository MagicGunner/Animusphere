using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

public sealed class SecurityAndCorruptionTests
{
    [Fact]
    public async Task OpenAsync_CorruptEmptyAndMissingFiles_ReturnStructuredDiagnostics()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());

        // Missing file
        OperationResult<LoadedProjectPackage> missing = await port.OpenAsync(dir.File("missing.animusphere"));
        Assert.False(missing.IsSuccess);
        Assert.Contains(missing.Diagnostics, d => d.Code == StorageDiagnosticCodes.FileNotFound);

        // Empty file
        string empty = dir.File("empty.animusphere");
        await File.WriteAllBytesAsync(empty, []);
        OperationResult<LoadedProjectPackage> rEmpty = await port.OpenAsync(empty);
        Assert.False(rEmpty.IsSuccess);
        Assert.Contains(rEmpty.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageCorrupt);

        // Random garbage
        string garbage = dir.File("garbage.animusphere");
        await File.WriteAllBytesAsync(garbage, Encoding.UTF8.GetBytes("not a zip archive at all"));
        OperationResult<LoadedProjectPackage> rGarbage = await port.OpenAsync(garbage);
        Assert.False(rGarbage.IsSuccess);
        Assert.Contains(rGarbage.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageCorrupt);
    }

    [Fact]
    public async Task OpenAsync_UnknownPackageOrContractVersion_ReturnsUnknownVersionEvenWithExtraFields()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        string srcPath = dir.File("v1.animusphere");
        Assert.True((await port.SaveAsync(Fixtures.Request(srcPath, draft, frozen))).IsSuccess);
        byte[] validZip = await File.ReadAllBytesAsync(srcPath);

        // PackageSchemaVersion = 2.0.0 PLUS a future unknown field -> must still report PackageUnknownVersion.
        byte[] futurePkg = Fixtures.Forge(validZip, _ => { }, m =>
        {
            m["PackageSchemaVersion"] = "2.0.0";
            m["FutureFieldFromV2"] = "hello";
        });
        string p1 = dir.File("v2-pkg.animusphere");
        await File.WriteAllBytesAsync(p1, futurePkg);
        OperationResult<LoadedProjectPackage> o1 = await port.OpenAsync(p1);
        Assert.False(o1.IsSuccess);
        Assert.Contains(o1.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageUnknownVersion);

        // ContractSchemaVersion = 9.9.9 -> PackageUnknownVersion.
        byte[] futureContract = Fixtures.Forge(validZip, _ => { }, m =>
        {
            m["ContractSchemaVersion"] = "9.9.9";
        });
        string p2 = dir.File("v9-contract.animusphere");
        await File.WriteAllBytesAsync(p2, futureContract);
        OperationResult<LoadedProjectPackage> o2 = await port.OpenAsync(p2);
        Assert.False(o2.IsSuccess);
        Assert.Contains(o2.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageUnknownVersion);
    }

    [Fact]
    public async Task OpenAsync_UnsafeZipEntriesAndTamperedHashes_AreRejected()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor result = Fixtures.Result(frozen);
        string srcPath = dir.File("base.animusphere");
        Assert.True((await port.SaveAsync(Fixtures.Request(srcPath, draft, frozen, result))).IsSuccess);
        byte[] validZip = await File.ReadAllBytesAsync(srcPath);

        // 1. Path traversal entry in ZIP
        Dictionary<string, byte[]> traversal = Fixtures.Unzip(validZip);
        traversal["../escape.txt"] = [1, 2, 3];
        string p1 = dir.File("traversal.animusphere");
        await File.WriteAllBytesAsync(p1, Fixtures.Zip(traversal));
        Assert.Contains((await port.OpenAsync(p1)).Diagnostics, d => d.Code == StorageDiagnosticCodes.EntryNameInvalid);

        // 2. Unexpected unlisted entry
        Dictionary<string, byte[]> unexpected = Fixtures.Unzip(validZip);
        unexpected["extra.json"] = Encoding.UTF8.GetBytes("{}");
        string p2 = dir.File("unexpected.animusphere");
        await File.WriteAllBytesAsync(p2, Fixtures.Zip(unexpected));
        Assert.Contains((await port.OpenAsync(p2)).Diagnostics, d => d.Code == StorageDiagnosticCodes.EntryUnexpected);

        // 3. Missing manifest
        Dictionary<string, byte[]> noManifest = Fixtures.Unzip(validZip);
        noManifest.Remove(ProjectPackageFormat.ManifestEntry);
        string p3 = dir.File("no-manifest.animusphere");
        await File.WriteAllBytesAsync(p3, Fixtures.Zip(noManifest, manifestFirst: false));
        Assert.Contains((await port.OpenAsync(p3)).Diagnostics, d => d.Code == StorageDiagnosticCodes.EntryMissing);

        // 4. Flipped byte in eigenvector binary without re-signing manifest -> EntryHashMismatch
        Dictionary<string, byte[]> bitFlip = Fixtures.Unzip(validZip);
        string evPath = ProjectPackageFormat.EigenvectorEntryPath(0);
        bitFlip[evPath][0] ^= 0xFF;
        string p4 = dir.File("bitflip.animusphere");
        await File.WriteAllBytesAsync(p4, Fixtures.Zip(bitFlip));
        Assert.Contains((await port.OpenAsync(p4)).Diagnostics, d => d.Code == StorageDiagnosticCodes.EntryHashMismatch);

        // 5. Duplicate eigenvector descriptor in manifest -> PackageSchemaInvalid (must not throw ArgumentException!)
        byte[] dupDescriptor = Fixtures.Forge(validZip, _ => { }, m =>
        {
            JsonArray arr = m["EigenvectorEntries"]!.AsArray();
            arr.Add(arr[0]!.DeepClone());
        });
        string p5 = dir.File("dup-ev-desc.animusphere");
        await File.WriteAllBytesAsync(p5, dupDescriptor);
        OperationResult<LoadedProjectPackage> o5 = await port.OpenAsync(p5);
        Assert.False(o5.IsSuccess);
        Assert.Contains(o5.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageSchemaInvalid);

        // 6. Tampered input.json re-signed in manifest index, but canonical hash mismatches manifest.InputSnapshotSha256 -> InputHashMismatch
        byte[] tamperedInput = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.InputEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.InputEntry], o =>
            {
                o["CaseId"] = "TAMPERED-CASE";
            });
        });
        string p6 = dir.File("tampered-input.animusphere");
        await File.WriteAllBytesAsync(p6, tamperedInput);
        Assert.Contains((await port.OpenAsync(p6)).Diagnostics, d => d.Code == StorageDiagnosticCodes.InputHashMismatch);

        // 7. Unknown extra JSON property in editor-draft.json -> PackageSchemaInvalid (UnmappedMemberHandling = Disallow)
        byte[] extraProp = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.EditorDraftEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.EditorDraftEntry], o =>
            {
                o["InjectedUnlockFlag"] = true;
            });
        });
        string p7 = dir.File("extra-prop.animusphere");
        await File.WriteAllBytesAsync(p7, extraProp);
        Assert.Contains((await port.OpenAsync(p7)).Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageSchemaInvalid);

        // 8. Truncated eigenvector binary even when re-signed in manifest index -> EigenvectorMismatch
        byte[] truncatedEv = Fixtures.Forge(validZip, entries =>
        {
            entries[evPath] = new byte[16];
        });
        string p8 = dir.File("trunc-ev.animusphere");
        await File.WriteAllBytesAsync(p8, truncatedEv);
        Assert.Contains((await port.OpenAsync(p8)).Diagnostics, d => d.Code == StorageDiagnosticCodes.EigenvectorMismatch);

        // 9. All-zero eigenvector binary re-signed in both descriptor & manifest -> PackageSchemaInvalid
        byte[] zeroEvBytes = new byte[Fixtures.Unzip(validZip)[evPath].Length];
        string zeroEvHash = ProjectPackageWriter.Sha256Hex(zeroEvBytes);
        byte[] zeroEv = Fixtures.Forge(validZip, entries =>
        {
            entries[evPath] = zeroEvBytes;
        }, m =>
        {
            m["EigenvectorEntries"]![0]!["ContentSha256"] = zeroEvHash;
        });
        string p9 = dir.File("zero-ev.animusphere");
        await File.WriteAllBytesAsync(p9, zeroEv);
        Assert.Contains((await port.OpenAsync(p9)).Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageSchemaInvalid);

        // 10. Big-endian eigenvector descriptor claim -> EigenvectorMismatch
        byte[] bigEndianEv = Fixtures.Forge(validZip, _ => { }, m =>
        {
            m["EigenvectorEntries"]![0]!["IsLittleEndian"] = false;
        });
        string p10 = dir.File("bigendian-ev.animusphere");
        await File.WriteAllBytesAsync(p10, bigEndianEv);
        Assert.Contains((await port.OpenAsync(p10)).Diagnostics, d => d.Code == StorageDiagnosticCodes.EigenvectorMismatch);

        // 11. Integer enum value in JSON -> PackageSchemaInvalid (allowIntegerValues: false)
        byte[] intEnum = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.EditorDraftEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.EditorDraftEntry], o =>
            {
                o["CaseOrigin"] = 0;
            });
        });
        string p11 = dir.File("int-enum.animusphere");
        await File.WriteAllBytesAsync(p11, intEnum);
        Assert.Contains((await port.OpenAsync(p11)).Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageSchemaInvalid);
    }

    [Fact]
    public async Task OpenAsync_DecompressionLimits_RejectFileSizeEntryCountUncompressedSizeAndZipBomb()
    {
        using var dir = new TempDir();

        // 1. High compression ratio ZIP bomb (2 MB of zeros compresses to ~2 KB -> ratio ~1000 > 50).
        string bombPath = dir.File("bomb.animusphere");
        using (var fs = File.Create(bombPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            ZipArchiveEntry e = zip.CreateEntry(ProjectPackageFormat.ManifestEntry, CompressionLevel.SmallestSize);
            using Stream s = e.Open();
            byte[] zeros = new byte[2 * 1024 * 1024];
            s.Write(zeros, 0, zeros.Length);
        }

        var bombPort = new ProjectStoragePort(dir.Options(o => o with
        {
            Limits = new ProjectPackageLimits
            {
                CompressionRatioFloorBytes = 64 * 1024,
                MaxCompressionRatio = 50.0
            }
        }));
        OperationResult<LoadedProjectPackage> bombResult = await bombPort.OpenAsync(bombPath);
        Assert.False(bombResult.IsSuccess);
        Assert.Contains(bombResult.Diagnostics, d => d.Code == StorageDiagnosticCodes.CompressionRatioExceeded);

        // 2. Per-entry uncompressed size cap
        var sizePort = new ProjectStoragePort(dir.Options(o => o with
        {
            Limits = new ProjectPackageLimits
            {
                MaxEntryUncompressedBytes = 1024,
                MaxTotalUncompressedBytes = 2048
            }
        }));
        OperationResult<LoadedProjectPackage> sizeResult = await sizePort.OpenAsync(bombPath);
        Assert.False(sizeResult.IsSuccess);
        Assert.Contains(sizeResult.Diagnostics, d => d.Code == StorageDiagnosticCodes.SizeLimitExceeded);

        // 3. Entry count cap
        string manyEntriesPath = dir.File("many.animusphere");
        using (var fs = File.Create(manyEntriesPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            for (int i = 0; i < 6; i++)
            {
                ZipArchiveEntry e = zip.CreateEntry(ProjectPackageFormat.EigenvectorEntryPath(i));
                using Stream s = e.Open();
                s.Write([1, 2, 3, 4], 0, 4);
            }
        }

        var countPort = new ProjectStoragePort(dir.Options(o => o with
        {
            Limits = new ProjectPackageLimits { MaxEntryCount = 4 }
        }));
        OperationResult<LoadedProjectPackage> countResult = await countPort.OpenAsync(manyEntriesPath);
        Assert.False(countResult.IsSuccess);
        Assert.Contains(countResult.Diagnostics, d => d.Code == StorageDiagnosticCodes.EntryLimitExceeded);

        // 4. Package file size cap
        var fileCapPort = new ProjectStoragePort(dir.Options(o => o with
        {
            Limits = new ProjectPackageLimits { MaxPackageFileBytes = 10 }
        }));
        OperationResult<LoadedProjectPackage> fileCapResult = await fileCapPort.OpenAsync(manyEntriesPath);
        Assert.False(fileCapResult.IsSuccess);
        Assert.Contains(fileCapResult.Diagnostics, d => d.Code == StorageDiagnosticCodes.FileTooLarge);
    }

    [Theory]
    [InlineData("", StorageDiagnosticCodes.PathInvalid)]
    [InlineData("   ", StorageDiagnosticCodes.PathInvalid)]
    [InlineData("relative.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\dir\..\escape.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"\\server\share\proj.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"\\?\C:\temp\proj.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\proj.animusphere:ads", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\CON.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\nul.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\COM1.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\bad \proj.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\bad.\proj.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\.animusphere", StorageDiagnosticCodes.PathInvalid)]
    [InlineData(@"C:\temp\proj.zip", StorageDiagnosticCodes.PathExtensionInvalid)]
    public async Task PathGuard_RejectsUnsafeOrInvalidProjectPaths(string badPath, string expectedCode)
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());

        OperationResult<LoadedProjectPackage> open = await port.OpenAsync(badPath);
        Assert.False(open.IsSuccess);
        Assert.Contains(open.Diagnostics, d => d.Code == expectedCode);

        (EditorDraftSnapshot draft, _) = Fixtures.FrozenDefault();
        OperationResult<SavedProjectReceipt> save = await port.SaveAsync(Fixtures.Request(badPath, draft, frozen: null));
        Assert.False(save.IsSuccess);
        Assert.Contains(save.Diagnostics, d => d.Code == expectedCode);
    }
}
