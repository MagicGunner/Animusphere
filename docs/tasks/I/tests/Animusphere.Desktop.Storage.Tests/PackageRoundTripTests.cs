using System.Globalization;
using System.Security.Cryptography;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

public sealed class PackageRoundTripTests
{
    [Fact]
    public async Task SaveAndOpen_FullMemberProject_PreservesBitExactVectorsInputsDraftAndSelection()
    {
        using var dir = new TempDir();
        var clock = new SteppingTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        var port = new ProjectStoragePort(dir.Options(o => o with { TimeProvider = clock }));

        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor result = Fixtures.Result(frozen);
        ModeSelectionKey selection = Fixtures.Selection(lengthIndex: 0, mode: 2);
        string path = dir.File("member-full.animusphere");

        OperationResult<SavedProjectReceipt> save = await port.SaveAsync(
            Fixtures.Request(path, draft, frozen, result, selection, overwrite: false));

        Assert.True(save.IsSuccess, string.Join("; ", save.Diagnostics.Select(d => d.Reason)));
        Assert.NotNull(save.Value);
        Assert.Equal(path, save.Value!.FilePath);
        Assert.Equal(frozen.CanonicalInputHash, save.Value.InputSnapshotSha256);
        Assert.Equal(ContractMetadata.ProjectPackageSchemaVersion, save.Value.Manifest.PackageSchemaVersion);
        Assert.Equal(ContractMetadata.ContractSchemaVersion, save.Value.Manifest.ContractSchemaVersion);
        Assert.Equal(ContractMetadata.PinnedUpstreamCommit, save.Value.Manifest.PinnedUpstreamCommit);
        Assert.Equal(ResultStalenessState.Current, save.Value.Manifest.StalenessState);
        Assert.Single(save.Value.Manifest.EigenvectorEntries);
        Assert.True(save.Value.Manifest.EigenvectorEntries[0].IsLittleEndian);
        Assert.Equal(ProjectPackageFormat.EigenvectorElementType, save.Value.Manifest.EigenvectorEntries[0].ElementType);

        OperationResult<LoadedProjectPackage> open = await port.OpenAsync(path);

        Assert.True(open.IsSuccess, string.Join("; ", open.Diagnostics.Select(d => d.Reason)));
        Assert.Empty(open.Diagnostics);
        LoadedProjectPackage loaded = open.Value!;
        Assert.Equal("Fixture Project", loaded.ProjectName);
        Assert.Equal(path, loaded.FilePath);
        Assert.Equal(ResultStalenessState.Current, loaded.Manifest.StalenessState);
        Assert.Equal(draft.CaseId, loaded.EditorDraft!.CaseId);
        Assert.Equal(draft.ThicknessText, loaded.EditorDraft.ThicknessText);
        Assert.Equal(draft.LongitudinalTermsText, loaded.EditorDraft.LongitudinalTermsText);

        Assert.NotNull(loaded.AnalysisInput);
        Assert.Equal(frozen.CanonicalInputHash, ProjectPackageWriter.ComputeCanonicalHash(loaded.AnalysisInput!));
        Assert.Equal(frozen.AnalysisInput.Mesh.Nodes.Count, loaded.AnalysisInput.Mesh.Nodes.Count);
        Assert.Equal(frozen.AnalysisInput.Mesh.Strips.Count, loaded.AnalysisInput.Mesh.Strips.Count);
        for (int i = 0; i < frozen.AnalysisInput.Mesh.Nodes.Count; i++)
        {
            AssertBitEqual(frozen.AnalysisInput.Mesh.Nodes[i].XMm, loaded.AnalysisInput.Mesh.Nodes[i].XMm);
            AssertBitEqual(frozen.AnalysisInput.Mesh.Nodes[i].ZMm, loaded.AnalysisInput.Mesh.Nodes[i].ZMm);
        }

        Assert.NotNull(loaded.LoadedResult);
        WorkspaceResultDescriptor loadedResult = loaded.LoadedResult!;
        Assert.Equal(result.ResultId, loadedResult.ResultId);
        Assert.Equal(result.Provenance.SourceKind, loadedResult.Provenance.SourceKind);
        Assert.Equal(result.Provenance.DatasetId, loadedResult.Provenance.DatasetId);
        Assert.Equal(result.Provenance.ModelId, loadedResult.Provenance.ModelId);
        Assert.Equal(result.Provenance.ResultDigestSha256, loadedResult.Provenance.ResultDigestSha256);
        Assert.False(loadedResult.IsEligibleForDesignCodeInput);
        Assert.Equal(ResultStalenessState.Current, loadedResult.StalenessState);

        AnalysisResult expectedAr = result.AnalysisResult!;
        AnalysisResult actualAr = loadedResult.AnalysisResult!;
        Assert.Equal(expectedAr.Points.Count, actualAr.Points.Count);
        Assert.Equal(3, actualAr.Points[0].Modes.Count);
        Assert.Empty(actualAr.Points[1].Modes);
        Assert.Single(actualAr.Points[1].Diagnostics);

        // Bit-exact verification of all IEEE-754 binary64 values including -0.0, subnormals, extremes.
        for (int m = 0; m < expectedAr.Points[0].Modes.Count; m++)
        {
            BucklingMode em = expectedAr.Points[0].Modes[m];
            BucklingMode am = actualAr.Points[0].Modes[m];
            Assert.Equal(em.ModeIndex, am.ModeIndex);
            AssertBitEqual(em.LoadFactorLambda, am.LoadFactorLambda);
            AssertBitEqual(em.CriticalAxialForceN, am.CriticalAxialForceN);
            AssertBitEqual(em.CriticalMomentXMxNmm, am.CriticalMomentXMxNmm);
            AssertBitEqual(em.CriticalMomentZMzNmm, am.CriticalMomentZMzNmm);
            AssertBitEqual(em.PreNormalizationScale, am.PreNormalizationScale);
            AssertBitEqual(em.NormalizedResidual, am.NormalizedResidual);
            Assert.Equal(em.Classification.Status, am.Classification.Status);
            Assert.Equal(em.Classification.UnclassifiedReason, am.Classification.UnclassifiedReason);
            Assert.Equal(em.Classification.GlobalContribution, am.Classification.GlobalContribution);
            Assert.False(am.Classification.IsEligibleForDesignCodeInput);

            ReadOnlySpan<double> ev = em.RawEigenvector.Span;
            ReadOnlySpan<double> av = am.RawEigenvector.Span;
            Assert.Equal(ev.Length, av.Length);
            for (int d = 0; d < ev.Length; d++)
            {
                AssertBitEqual(ev[d], av[d]);
            }
        }

        Assert.NotNull(loaded.RestoredSelection);
        Assert.Equal(selection.SourceKind, loaded.RestoredSelection!.SourceKind);
        Assert.Equal(selection.OriginalLengthIndex, loaded.RestoredSelection.OriginalLengthIndex);
        Assert.Equal(selection.OriginalModeNumber, loaded.RestoredSelection.OriginalModeNumber);
        Assert.Equal(0, loaded.RestoredSelection.ProjectVersion);
    }

    [Fact]
    public async Task SaveAndOpen_SignatureCurveWithNodalStressesAndReferenceStress_RoundTripsExactly()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());

        var editor = new DesktopEditorViewModel(
            new MaterialEditorViewModel(),
            new PresetSectionEditorViewModel(),
            new LoadingEditorViewModel(),
            new AnalysisModeEditorViewModel(),
            new EditorResultStateTracker());
        editor.AnalysisMode.SelectedAnalysisType = AnalysisType.SignatureCurve;
        editor.AnalysisMode.HalfWavelengthsText = "50, 125.5, 500";
        editor.Loading.SelectedLoadingKind = LoadingInputKind.NodalLongitudinalStress;
        editor.Loading.ApplyUniformCompressionCommand.Execute(null);
        editor.Material.UseExplicitShearModulus = true;
        editor.Material.ExplicitShearModulusText = "80769.23076923077";

        EditorValidationSummary summary = editor.ValidateAndFreeze();
        Assert.True(summary.IsValid, string.Join("; ", summary.Diagnostics.Select(d => d.Reason)));
        FrozenEditorInputSnapshot frozen = summary.FrozenSnapshot!;
        EditorDraftSnapshot draft = EditorDraftSnapshot.Capture(editor);

        AnalysisInput input = frozen.AnalysisInput;
        IReadOnlyList<int> nodeIds = input.Mesh.Nodes.Select(n => n.Id).ToArray();
        DofMap map = DofMap.Create(nodeIds, [1]);
        var mode = new BucklingMode(
            1, 2.5, 100.0, 200.0, -50.0, Fixtures.AwkwardVector(map.TotalDofCount, 4), map,
            ModeNormalizationRule.L2UnitNorm, 1.25, 1e-11, 0,
            ModeClassificationResult.CreateClassified(
                ModeClassificationStatus.Mixed, ModeClassificationMethod.ForceBasedFcFsm, "fcfsm-v1",
                45.5, 35.2, 18.1, 1.2, "Signed energy deviation 100-(G+D+L).", "Force-based basis."));

        var point = new LengthAnalysisPointResult(
            LengthParameterKind.HalfWavelength, 125.5, EndConditionKind.SimplySupported, [1],
            [mode], 1, 1, 0, []);

        var refStress = new ReferenceStressResult(
            input.Loading.Id, input.Mesh.ContentHash, input.Loading.NodalStresses!,
            1000.0, 2500.0, -125.0, 999.999999, 2500.000001, -125.0,
            1e-6, -1e-6, 0.0, []);

        var manifest = new RunManifest(
            ContractMetadata.ContractSchemaVersion, frozen.CanonicalInputHash, input.Mesh.ContentHash!,
            "0.2.0", "commit-1", ContractMetadata.PinnedUpstreamCommit, "sig-v1", "tol-v1",
            "win-x64", "X64", "TestBackend", "1.0", 2, "ev-1", "Test signature sweep.");

        var analysis = new AnalysisResult(
            input.CaseId, input.CaseOrigin, AnalysisType.SignatureCurve,
            ExecutionStatus.Completed, ConvergenceStatus.Converged,
            VerificationStatus.NotRun, VerificationStatus.NotRun,
            manifest, refStress, [point], []);

        var provenance = new ResultProvenanceDescriptor(
            ResultSourceKind.ExternalImport, "official_batchcufsm5", "c-lip-1", Fixtures.Digest,
            ProjectPackageFormat.UnitsLabel, isReadOnlyReference: true,
            isSyntheticDevelopmentOnly: false, isVerifiedTrustedManifest: true,
            underlyingFrozenSourceKind: ResultSourceKind.FrozenMatlab,
            importChannel: "ExternalDirectory", sourcePathOrManifestId: "manifest-v1",
            upstreamCommit: ContractMetadata.PinnedUpstreamCommit);

        var descriptor = new WorkspaceResultDescriptor(
            "ref-1", provenance, 1, ResultStalenessState.Current,
            ModeClassificationStatus.Mixed, "Mixed mode.", false,
            frozen.CanonicalInputHash, input.Mesh.ContentHash, input.Mesh, analysis, 1, 1);

        var selection = new ModeSelectionKey(
            ResultSourceKind.ExternalImport, "official_batchcufsm5", "c-lip-1", Fixtures.Digest,
            LengthParameterKind.HalfWavelength, 0, 1, "cluster-A", 1);

        string path = dir.File("signature-ref.animusphere");
        OperationResult<SavedProjectReceipt> save = await port.SaveAsync(
            Fixtures.Request(path, draft, frozen, descriptor, selection));
        Assert.True(save.IsSuccess, string.Join("; ", save.Diagnostics.Select(d => d.Reason)));

        OperationResult<LoadedProjectPackage> open = await port.OpenAsync(path);
        Assert.True(open.IsSuccess, string.Join("; ", open.Diagnostics.Select(d => d.Reason)));
        LoadedProjectPackage loaded = open.Value!;

        Assert.Equal(AnalysisType.SignatureCurve, loaded.AnalysisInput!.AnalysisType);
        Assert.Equal(LoadingInputKind.NodalLongitudinalStress, loaded.AnalysisInput.Loading.InputKind);
        Assert.False(loaded.AnalysisInput.Material.IsShearModulusDerived);
        AssertBitEqual(input.Material.ShearModulusMpa, loaded.AnalysisInput.Material.ShearModulusMpa);

        // Reference trust flag is NEVER carried through a saved package; frozen identity & import channel ARE preserved.
        ResultProvenanceDescriptor lp = loaded.LoadedResult!.Provenance;
        Assert.False(lp.IsVerifiedTrustedManifest);
        Assert.True(lp.IsReadOnlyReference);
        Assert.Equal(ResultSourceKind.ExternalImport, lp.SourceKind);
        Assert.Equal(ResultSourceKind.FrozenMatlab, lp.UnderlyingFrozenSourceKind);
        Assert.Equal("ExternalDirectory", lp.ImportChannel);
        Assert.Equal("manifest-v1", lp.SourcePathOrManifestId);
        Assert.Equal(ContractMetadata.PinnedUpstreamCommit, lp.UpstreamCommit);

        ReferenceStressResult actualStress = loaded.LoadedResult.AnalysisResult!.ReferenceStress!;
        Assert.Equal(refStress.LoadingId, actualStress.LoadingId);
        Assert.Equal(refStress.NodalStresses.Count, actualStress.NodalStresses.Count);
        AssertBitEqual(refStress.BackCalculatedAxialForceN, actualStress.BackCalculatedAxialForceN);
        Assert.Equal("cluster-A", loaded.RestoredSelection!.ClusterOrBasisId);
    }

    [Fact]
    public async Task SaveAndOpen_InvalidDraftWithoutFrozenInput_RoundTripsDraftOnlyWithDraftHash()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());

        (EditorDraftSnapshot defaultDraft, _) = Fixtures.FrozenDefault();
        EditorDraftSnapshot invalidDraft = defaultDraft with { ThicknessText = "not-a-number", MemberLengthText = "-5" };
        string path = dir.File("draft-only.animusphere");

        OperationResult<SavedProjectReceipt> save = await port.SaveAsync(
            Fixtures.Request(path, invalidDraft, frozen: null));
        Assert.True(save.IsSuccess, string.Join("; ", save.Diagnostics.Select(d => d.Reason)));
        Assert.Equal(ExecutionStatus.NotRun, save.Value!.Manifest.ExecutionStatus);
        Assert.Equal(ConvergenceStatus.NotEvaluated, save.Value.Manifest.ConvergenceStatus);

        OperationResult<LoadedProjectPackage> open = await port.OpenAsync(path);
        Assert.True(open.IsSuccess, string.Join("; ", open.Diagnostics.Select(d => d.Reason)));
        Assert.Null(open.Value!.AnalysisInput);
        Assert.Null(open.Value.LoadedResult);
        Assert.Null(open.Value.RestoredSelection);
        Assert.Equal("not-a-number", open.Value.EditorDraft!.ThicknessText);
        Assert.Equal("-5", open.Value.EditorDraft.MemberLengthText);

        // InputSnapshotSha256 matches editor-draft.json bytes when input.json is absent.
        Dictionary<string, byte[]> entries = Fixtures.Unzip(await File.ReadAllBytesAsync(path));
        Assert.False(entries.ContainsKey(ProjectPackageFormat.InputEntry));
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(entries[ProjectPackageFormat.EditorDraftEntry])),
            open.Value.Manifest.InputSnapshotSha256);
    }

    [Fact]
    public async Task SaveAndOpen_UnderCommaDecimalCulture_RemainsCultureIndependent()
    {
        using var dir = new TempDir();
        var port = new ProjectStoragePort(dir.Options());
        (EditorDraftSnapshot draft, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor result = Fixtures.Result(frozen);
        string path = dir.File("culture-check.animusphere");

        CultureInfo origCulture = CultureInfo.CurrentCulture;
        CultureInfo origUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");

            OperationResult<SavedProjectReceipt> save = await port.SaveAsync(Fixtures.Request(path, draft, frozen, result));
            Assert.True(save.IsSuccess, string.Join("; ", save.Diagnostics.Select(d => d.Reason)));

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");

            OperationResult<LoadedProjectPackage> open = await port.OpenAsync(path);
            Assert.True(open.IsSuccess, string.Join("; ", open.Diagnostics.Select(d => d.Reason)));
            Assert.Equal(frozen.CanonicalInputHash, open.Value!.Manifest.InputSnapshotSha256);
            AssertBitEqual(
                result.AnalysisResult!.Points[0].Modes[0].LoadFactorLambda,
                open.Value.LoadedResult!.AnalysisResult!.Points[0].Modes[0].LoadFactorLambda);
        }
        finally
        {
            CultureInfo.CurrentCulture = origCulture;
            CultureInfo.CurrentUICulture = origUi;
        }
    }

    private static void AssertBitEqual(double expected, double actual)
    {
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual));
    }
}

internal sealed class SteppingTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public SteppingTimeProvider(DateTimeOffset start)
    {
        _now = start;
    }

    public void Advance(TimeSpan delta) => _now += delta;

    public override DateTimeOffset GetUtcNow() => _now;
}
