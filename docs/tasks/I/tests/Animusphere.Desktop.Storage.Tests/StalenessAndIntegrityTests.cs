using System.Text.Json.Nodes;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

public sealed class StalenessAndIntegrityTests
{
    [Fact]
    public async Task Writer_RejectsMismatchedCanonicalHashOrOrphanCanonicalHash()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();

        // 1. CanonicalInputHash differs from frozen AnalysisInput content
        SaveProjectRequest wrongHash = Fixtures.Request(dir.File("wrong-hash.animusphere"), draft, frozen) with
        {
            CanonicalInputHash = new string('a', 64)
        };
        OperationResult<SavedProjectReceipt> r1 = await port.SaveAsync(wrongHash);
        Assert.False(r1.IsSuccess);
        Assert.Contains(r1.Diagnostics, d => d.Code == StorageDiagnosticCodes.InputHashMismatch);
        Assert.False(File.Exists(wrongHash.TargetFilePath));

        // 2. CanonicalInputHash provided without FrozenAnalysisInput
        SaveProjectRequest noInput = Fixtures.Request(dir.File("no-input.animusphere"), draft, frozen: null) with
        {
            CanonicalInputHash = frozen.CanonicalInputHash
        };
        OperationResult<SavedProjectReceipt> r2 = await port.SaveAsync(noInput);
        Assert.False(r2.IsSuccess);
        Assert.Contains(r2.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);
    }

    [Fact]
    public async Task Writer_MarksStaleOnBoundHashMismatchAndRejectsActiveSelectionOnStaleResult()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor staleResult = Fixtures.Result(frozen, boundInputHash: new string('f', 64));
        ModeSelectionKey selection = Fixtures.Selection(lengthIndex: 0, mode: 1);

        // Stale result + ActiveSelection must be rejected by writer.
        string badPath = dir.File("stale-with-selection.animusphere");
        OperationResult<SavedProjectReceipt> rejected = await port.SaveAsync(
            Fixtures.Request(badPath, draft, frozen, staleResult, selection));
        Assert.False(rejected.IsSuccess);
        Assert.Contains(rejected.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);
        Assert.False(File.Exists(badPath));

        // Stale result without ActiveSelection saves cleanly with StalenessState = StaleRequiresRecompute.
        string okPath = dir.File("stale-no-selection.animusphere");
        OperationResult<SavedProjectReceipt> saved = await port.SaveAsync(
            Fixtures.Request(okPath, draft, frozen, staleResult, selection: null));
        Assert.True(saved.IsSuccess, string.Join("; ", saved.Diagnostics.Select(d => d.Reason)));
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, saved.Value!.Manifest.StalenessState);

        OperationResult<LoadedProjectPackage> opened = await port.OpenAsync(okPath);
        Assert.True(opened.IsSuccess);
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, opened.Value!.Manifest.StalenessState);
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, opened.Value.LoadedResult!.StalenessState);
        Assert.Contains(opened.Diagnostics, d => d.Code == StorageDiagnosticCodes.StaleResultReference);
    }

    [Fact]
    public async Task Writer_RejectsInvalidSelections_SparseModeMissingLengthOrCrossSource()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor result = Fixtures.Result(frozen);

        // Point 1 has 0 modes -> selecting mode 1 at point 1 must fail.
        ModeSelectionKey emptyPointSel = Fixtures.Selection(lengthIndex: 1, mode: 1);
        OperationResult<SavedProjectReceipt> r1 = await port.SaveAsync(
            Fixtures.Request(dir.File("s1.animusphere"), draft, frozen, result, emptyPointSel));
        Assert.False(r1.IsSuccess);
        Assert.Contains(r1.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);

        // Length index out of range.
        ModeSelectionKey oobLength = Fixtures.Selection(lengthIndex: 5, mode: 1);
        OperationResult<SavedProjectReceipt> r2 = await port.SaveAsync(
            Fixtures.Request(dir.File("s2.animusphere"), draft, frozen, result, oobLength));
        Assert.False(r2.IsSuccess);
        Assert.Contains(r2.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);

        // Selection without result.
        OperationResult<SavedProjectReceipt> r3 = await port.SaveAsync(
            Fixtures.Request(dir.File("s3.animusphere"), draft, frozen, result: null, selection: Fixtures.Selection()));
        Assert.False(r3.IsSuccess);
        Assert.Contains(r3.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);

        // Cross-source selection (FrozenMatlab key against Autonomous result).
        var crossSource = new ModeSelectionKey(
            ResultSourceKind.FrozenMatlab, "dataset-x", "model-x", Fixtures.Digest,
            LengthParameterKind.PhysicalMemberLength, 0, 1, null, 7);
        OperationResult<SavedProjectReceipt> r4 = await port.SaveAsync(
            Fixtures.Request(dir.File("s4.animusphere"), draft, frozen, result, crossSource));
        Assert.False(r4.IsSuccess);
        Assert.Contains(r4.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);

        // Wrong LengthKind (HalfWavelength key against PhysicalMemberLength point).
        var wrongKind = new ModeSelectionKey(
            ResultSourceKind.Autonomous, "dataset-x", "model-x", Fixtures.Digest,
            LengthParameterKind.HalfWavelength, 0, 1, null, 7);
        OperationResult<SavedProjectReceipt> r5 = await port.SaveAsync(
            Fixtures.Request(dir.File("s5.animusphere"), draft, frozen, result, wrongKind));
        Assert.False(r5.IsSuccess);
        Assert.Contains(r5.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);

        // Sparse ModeIndex: point has modes [1, 3] (count = 2). Mode 2 must be rejected, mode 3 must be accepted!
        AnalysisResult ar = result.AnalysisResult!;
        LengthAnalysisPointResult p0 = ar.Points[0];
        LengthAnalysisPointResult sparsePoint = p0 with { Modes = [p0.Modes[0], p0.Modes[2]] };
        WorkspaceResultDescriptor sparseResult = new(
            result.ResultId, result.Provenance, result.BoundProjectVersion, result.StalenessState,
            result.SummaryClassificationStatus, result.ClassificationNotice, false,
            result.BoundInputHash, result.BoundMeshHash, result.ResultSectionMesh,
            ar with { Points = [sparsePoint] }, 1, 3);

        OperationResult<SavedProjectReceipt> rSparseMissing = await port.SaveAsync(
            Fixtures.Request(dir.File("sparse-miss.animusphere"), draft, frozen, sparseResult, Fixtures.Selection(0, mode: 2)));
        Assert.False(rSparseMissing.IsSuccess);
        Assert.Contains(rSparseMissing.Diagnostics, d => d.Code == StorageDiagnosticCodes.InvalidSaveRequest);

        OperationResult<SavedProjectReceipt> rSparseHit = await port.SaveAsync(
            Fixtures.Request(dir.File("sparse-hit.animusphere"), draft, frozen, sparseResult, Fixtures.Selection(0, mode: 3)));
        Assert.True(rSparseHit.IsSuccess, string.Join("; ", rSparseHit.Diagnostics.Select(d => d.Reason)));
    }

    [Fact]
    public async Task Reader_ForgedStaleHashes_MarksStaleAndDropsStoredSelection()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor result = Fixtures.Result(frozen);
        ModeSelectionKey selection = Fixtures.Selection(lengthIndex: 0, mode: 2);
        string srcPath = dir.File("base.animusphere");

        Assert.True((await port.SaveAsync(Fixtures.Request(srcPath, draft, frozen, result, selection))).IsSuccess);
        byte[] validZip = await File.ReadAllBytesAsync(srcPath);

        // Case 1: BoundInputHash forged to a different hash -> Stale + SelectionDropped.
        byte[] forgedBoundInput = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["BoundInputHash"] = new string('c', 64);
            });
        });
        string f1 = dir.File("forged-bound-input.animusphere");
        await File.WriteAllBytesAsync(f1, forgedBoundInput);
        OperationResult<LoadedProjectPackage> o1 = await port.OpenAsync(f1);
        Assert.True(o1.IsSuccess, string.Join("; ", o1.Diagnostics.Select(d => d.Reason)));
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, o1.Value!.Manifest.StalenessState);
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, o1.Value.LoadedResult!.StalenessState);
        Assert.Null(o1.Value.RestoredSelection);
        Assert.Contains(o1.Diagnostics, d => d.Code == StorageDiagnosticCodes.StaleResultReference);
        Assert.Contains(o1.Diagnostics, d => d.Code == StorageDiagnosticCodes.SelectionDropped);

        // Case 2: BoundInputHash stripped to null, while RunManifest.InputHash still mismatches stored input -> Stale!
        byte[] strippedBoundInput = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["BoundInputHash"] = null;
                o["AnalysisResult"]!["Manifest"]!["InputHash"] = new string('d', 64);
            });
        });
        string f2 = dir.File("stripped-bound-input.animusphere");
        await File.WriteAllBytesAsync(f2, strippedBoundInput);
        OperationResult<LoadedProjectPackage> o2 = await port.OpenAsync(f2);
        Assert.True(o2.IsSuccess, string.Join("; ", o2.Diagnostics.Select(d => d.Reason)));
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, o2.Value!.Manifest.StalenessState);
        Assert.Null(o2.Value.RestoredSelection);
        Assert.Contains(o2.Diagnostics, d => d.Code == StorageDiagnosticCodes.StaleResultReference);

        // Case 3: BoundMeshHash mismatches ResultSectionMesh.ContentHash -> Stale!
        byte[] forgedMeshHash = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["BoundMeshHash"] = new string('e', 64);
            });
        });
        string f3 = dir.File("forged-mesh-hash.animusphere");
        await File.WriteAllBytesAsync(f3, forgedMeshHash);
        OperationResult<LoadedProjectPackage> o3 = await port.OpenAsync(f3);
        Assert.True(o3.IsSuccess);
        Assert.Equal(ResultStalenessState.StaleRequiresRecompute, o3.Value!.Manifest.StalenessState);
        Assert.Null(o3.Value.RestoredSelection);
        Assert.Contains(o3.Diagnostics, d => d.Code == StorageDiagnosticCodes.StaleResultReference);
    }

    [Fact]
    public async Task Reader_ForgedApprovalDesignCodeEligibilityAndTrustFlag_RejectedOrStripped()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor result = Fixtures.Result(frozen, benchmark: VerificationStatus.Passed);
        string srcPath = dir.File("approval-base.animusphere");

        Assert.True((await port.SaveAsync(Fixtures.Request(srcPath, draft, frozen, result))).IsSuccess);
        byte[] validZip = await File.ReadAllBytesAsync(srcPath);

        // 1. Self-claimed AlgorithmBenchmarkStatus = Passed is NEVER trusted -> reset to NotRun + warning.
        OperationResult<LoadedProjectPackage> openPassed = await port.OpenAsync(srcPath);
        Assert.True(openPassed.IsSuccess);
        Assert.Equal(VerificationStatus.NotRun, openPassed.Value!.Manifest.AlgorithmBenchmarkStatus);
        Assert.Equal(VerificationStatus.NotRun, openPassed.Value.LoadedResult!.AnalysisResult!.AlgorithmBenchmarkStatus);
        Assert.Contains(openPassed.Diagnostics, d => d.Code == StorageDiagnosticCodes.ApprovalNotTrusted);

        // 2. Forged Result.IsEligibleForDesignCodeInput = true -> hard-rejected!
        byte[] forgedResultEligible = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["IsEligibleForDesignCodeInput"] = true;
            });
        });
        string f2 = dir.File("forged-design-result.animusphere");
        await File.WriteAllBytesAsync(f2, forgedResultEligible);
        OperationResult<LoadedProjectPackage> o2 = await port.OpenAsync(f2);
        Assert.False(o2.IsSuccess);
        Assert.Contains(o2.Diagnostics, d => d.Code == StorageDiagnosticCodes.ForgedApprovalRejected);

        // 3. Forged Mode.Classification.IsEligibleForDesignCodeInput = true -> hard-rejected!
        byte[] forgedModeEligible = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["AnalysisResult"]!["Points"]![0]!["Modes"]![0]!["Classification"]!["IsEligibleForDesignCodeInput"] = true;
            });
        });
        string f3 = dir.File("forged-design-mode.animusphere");
        await File.WriteAllBytesAsync(f3, forgedModeEligible);
        OperationResult<LoadedProjectPackage> o3 = await port.OpenAsync(f3);
        Assert.False(o3.IsSuccess);
        Assert.Contains(o3.Diagnostics, d => d.Code == StorageDiagnosticCodes.ForgedApprovalRejected);

        // 4. Forged RunManifest.DesignCodeStandardVersion -> hard-rejected!
        byte[] forgedCodeVersion = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["AnalysisResult"]!["Manifest"]!["DesignCodeStandardVersion"] = "AISI-S100-2016";
            });
        });
        string f4 = dir.File("forged-code-version.animusphere");
        await File.WriteAllBytesAsync(f4, forgedCodeVersion);
        OperationResult<LoadedProjectPackage> o4 = await port.OpenAsync(f4);
        Assert.False(o4.IsSuccess);
        Assert.Contains(o4.Diagnostics, d => d.Code == StorageDiagnosticCodes.ForgedApprovalRejected);

        // 5. Forged Provenance.IsVerifiedTrustedManifest = true -> stripped to false + warning!
        byte[] forgedTrust = Fixtures.Forge(validZip, entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["Provenance"]!["IsVerifiedTrustedManifest"] = true;
            });
        });
        string f5 = dir.File("forged-trust-flag.animusphere");
        await File.WriteAllBytesAsync(f5, forgedTrust);
        OperationResult<LoadedProjectPackage> o5 = await port.OpenAsync(f5);
        Assert.True(o5.IsSuccess);
        Assert.False(o5.Value!.LoadedResult!.Provenance.IsVerifiedTrustedManifest);
        Assert.Contains(o5.Diagnostics, d => d.Code == StorageDiagnosticCodes.TrustFlagStripped);

        // 6. Forged manifest.ExecutionStatus != result.ExecutionStatus -> rejected!
        byte[] forgedStatusMismatch = Fixtures.Forge(validZip, _ => { }, m =>
        {
            m["ExecutionStatus"] = ExecutionStatus.Failed.ToString();
        });
        string f6 = dir.File("forged-status-mismatch.animusphere");
        await File.WriteAllBytesAsync(f6, forgedStatusMismatch);
        OperationResult<LoadedProjectPackage> o6 = await port.OpenAsync(f6);
        Assert.False(o6.IsSuccess);
        Assert.Contains(o6.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageSchemaInvalid);
    }

    [Fact]
    public async Task Reader_SyntheticResult_ReportsSyntheticWarningAndRejectsDisguisedSynthetic()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor synth = Fixtures.Result(frozen, source: ResultSourceKind.Synthetic, synthetic: true);
        string path = dir.File("synthetic.animusphere");

        Assert.True((await port.SaveAsync(Fixtures.Request(path, draft, frozen, synth))).IsSuccess);

        OperationResult<LoadedProjectPackage> opened = await port.OpenAsync(path);
        Assert.True(opened.IsSuccess);
        Assert.Equal(ResultSourceKind.Synthetic, opened.Value!.LoadedResult!.Provenance.SourceKind);
        Assert.True(opened.Value.LoadedResult.Provenance.IsSyntheticDevelopmentOnly);
        Assert.Contains(opened.Diagnostics, d => d.Code == StorageDiagnosticCodes.SyntheticResultLoaded);

        // Disguising Synthetic with IsSyntheticDevelopmentOnly = false must fail schema validation.
        byte[] disguised = Fixtures.Forge(await File.ReadAllBytesAsync(path), entries =>
        {
            entries[ProjectPackageFormat.ResultEntry] = Fixtures.EditJson(entries[ProjectPackageFormat.ResultEntry], o =>
            {
                o["Provenance"]!["IsSyntheticDevelopmentOnly"] = false;
            });
        });
        string badPath = dir.File("disguised-synthetic.animusphere");
        await File.WriteAllBytesAsync(badPath, disguised);
        OperationResult<LoadedProjectPackage> badOpen = await port.OpenAsync(badPath);
        Assert.False(badOpen.IsSuccess);
        Assert.Contains(badOpen.Diagnostics, d => d.Code == StorageDiagnosticCodes.PackageSchemaInvalid);
    }
}
