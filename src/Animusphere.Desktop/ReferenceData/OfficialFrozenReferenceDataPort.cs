using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.ReferenceData;

/// <summary>
/// Single official frozen reference data reader and same-source eigenpair resolver implementing A1
/// <see cref="IReferenceDataPort"/> per ADR-0008.
/// Supports only verified <c>official_batchcufsm5</c> frozen directories validated against the
/// distribution-embedded <see cref="TrustedFrozenManifestCatalog"/>.
/// Never clamps indices, never interpolates, never synthesizes fallback vectors, and never unlocks FSM solvers.
/// </summary>
public sealed class OfficialFrozenReferenceDataPort : IOfficialFrozenReferenceReader
{
    private const int MaxVerifiedDatasetCacheEntries = 32;
    private const long MaxSingleReferenceFileReadBytes = 4L * 1024 * 1024;

    private readonly string? _officialBundledFixtureDirectory;
    private readonly ConcurrentDictionary<string, VerifiedFrozenReferenceDataset> _verifiedDatasets = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _insertionOrder = new();

    public OfficialFrozenReferenceDataPort(string? officialBundledFixtureDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(officialBundledFixtureDirectory))
        {
            _officialBundledFixtureDirectory = TrustedFrozenManifestCatalog.NormalizeDirectoryPath(officialBundledFixtureDirectory);
        }
        else
        {
            _officialBundledFixtureDirectory = TrustedFrozenManifestCatalog.TryLocateDefaultOfficialFixtureDirectory();
        }
    }

    public bool IsAvailable => true;
    public string ModuleId => "ALPHA-REF";
    public string UnavailableReasonKey => ReferenceDataKeys.UiStatusAvailable;
    public string? DefaultOfficialFixtureDirectory => _officialBundledFixtureDirectory;

    public bool TryGetVerifiedDataset(string resultId, out VerifiedFrozenReferenceDataset? dataset)
    {
        if (string.IsNullOrWhiteSpace(resultId))
        {
            dataset = null;
            return false;
        }

        return _verifiedDatasets.TryGetValue(resultId.Trim(), out dataset);
    }

    public Task<OperationResult<LoadedReferenceDataset>> ImportFrozenReferenceAsync(
        string directoryPath,
        CancellationToken cancellationToken = default)
        => ReadVerifiedAsync(directoryPath, false, cancellationToken);

    internal async Task<OperationResult<LoadedReferenceDataset>> RestoreVerifiedAsync(
        ResultProvenanceDescriptor stored, CancellationToken ct)
    {
        var fresh = await ReadVerifiedAsync(_officialBundledFixtureDirectory ?? string.Empty,
            stored.SourceKind == ResultSourceKind.ExternalImport, ct);
        if (!fresh.IsSuccess || fresh.Value is null) return fresh;
        var actual = fresh.Value.ResultDescriptor.Provenance;
        // Storage deliberately strips trust on read. Re-establish it only from verified bytes.
        if (actual.SourceKind != stored.SourceKind || actual.DatasetId != stored.DatasetId ||
            actual.ModelId != stored.ModelId || actual.ResultDigestSha256 != stored.ResultDigestSha256 ||
            actual.ImportChannel != stored.ImportChannel || actual.UpstreamCommit != stored.UpstreamCommit ||
            actual.UnderlyingFrozenSourceKind != stored.UnderlyingFrozenSourceKind ||
            actual.SourcePathOrManifestId != stored.SourcePathOrManifestId || actual.UnitsSummary != stored.UnitsSummary ||
            actual.IsReadOnlyReference != stored.IsReadOnlyReference || actual.IsSyntheticDevelopmentOnly != stored.IsSyntheticDevelopmentOnly)
            return FailedImport(ReferenceDataDiagnosticCodes.UnsupportedFormat, "Stored reference identity differs from the trusted fixture.");
        return fresh;
    }

    private async Task<OperationResult<LoadedReferenceDataset>> ReadVerifiedAsync(string directoryPath,
        bool restoredExternalCopy, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return CancelledImport();
        }

        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return FailedImport(
                ReferenceDataDiagnosticCodes.DirectoryNotFound,
                "Frozen reference directory path must be non-empty.");
        }

        string trimmed = directoryPath.Trim();

        // 1. Format restriction: reject direct file paths (e.g., .mat, .m, .zip, arbitrary JSON/bin) before directory checks.
        if (File.Exists(trimmed))
        {
            string ext = Path.GetExtension(trimmed);
            return FailedImport(
                ReferenceDataDiagnosticCodes.UnsupportedFormat,
                $"Only verified official_batchcufsm5 directories are supported; individual files (extension '{ext}') such as MAT files, scripts, or workspaces are rejected.",
                Path.GetFileName(trimmed));
        }

        string normalizedDir;
        try
        {
            normalizedDir = TrustedFrozenManifestCatalog.NormalizeDirectoryPath(trimmed);
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return FailedImport(
                ReferenceDataDiagnosticCodes.DirectoryNotFound,
                $"Invalid reference directory path ({ex.Message}).");
        }

        if (!Directory.Exists(normalizedDir))
        {
            string ext = Path.GetExtension(normalizedDir);
            if (!string.IsNullOrEmpty(ext) && TrustedFrozenManifestCatalog.DisallowedFileExtensions.Contains(ext))
            {
                return FailedImport(
                    ReferenceDataDiagnosticCodes.UnsupportedFormat,
                    $"Unsupported format '{ext}': Alpha 2 only accepts verified official_batchcufsm5 directories (arbitrary MAT files, scripts, or workspaces are rejected).",
                    Path.GetFileName(normalizedDir));
            }

            return FailedImport(
                ReferenceDataDiagnosticCodes.DirectoryNotFound,
                $"Official frozen reference directory was not found: '{normalizedDir}'.");
        }

        // 2. Reject directories containing disallowed script/MAT/workspace files.
        try
        {
            foreach (string filePath in Directory.EnumerateFiles(normalizedDir, "*", SearchOption.TopDirectoryOnly))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string ext = Path.GetExtension(filePath);
                if (!string.IsNullOrEmpty(ext) && TrustedFrozenManifestCatalog.DisallowedFileExtensions.Contains(ext))
                {
                    return FailedImport(
                        ReferenceDataDiagnosticCodes.UnsupportedFormat,
                        $"Directory contains disallowed file '{Path.GetFileName(filePath)}' ({ext}); arbitrary MAT files, scripts, archives, or binaries are not accepted.",
                        Path.GetFileName(filePath));
                }
            }
        }
        catch (OperationCanceledException)
        {
            return CancelledImport();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FailedImport(
                ReferenceDataDiagnosticCodes.FileIoFailed,
                $"Failed to enumerate reference directory ({ex.Message}).");
        }

        // 3. Verify all four required official_batchcufsm5 files are present.
        var missingDiagnostics = new List<Diagnostic>();
        foreach (TrustedFrozenFileExpectation expected in TrustedFrozenManifestCatalog.RequiredFiles)
        {
            string fullPath = Path.Combine(normalizedDir, expected.FileName);
            if (!File.Exists(fullPath))
            {
                missingDiagnostics.Add(Diagnostic.Create(
                    ReferenceDataDiagnosticCodes.MissingRequiredFile,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Storage,
                    $"Required official frozen reference file '{expected.FileName}' is missing from directory.",
                    caseId: TrustedFrozenManifestCatalog.OfficialDatasetId,
                    entityId: expected.FileName));
            }
        }

        if (missingDiagnostics.Count > 0)
        {
            return OperationResult<LoadedReferenceDataset>.Failed(Array.AsReadOnly(missingDiagnostics.ToArray()));
        }

        // 4. Reject any forged or mismatched accompanying manifest.json (never trust user-replaced manifests).
        IReadOnlyList<Diagnostic> manifestErrors = TrustedFrozenManifestCatalog.ValidateAccompanyingManifestsIfPresent(normalizedDir);
        if (manifestErrors.Count > 0)
        {
            return OperationResult<LoadedReferenceDataset>.Failed(manifestErrors);
        }

        // 5. Single-read byte capture: read each of the 4 files ONCE into memory and verify exact size + trusted SHA-256
        //    on the exact bytes that will be passed to the decoder (eliminates TOCTOU double-read).
        var readBytesByFile = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var trustErrors = new List<Diagnostic>();

        foreach (TrustedFrozenFileExpectation expected in TrustedFrozenManifestCatalog.RequiredFiles)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return CancelledImport();
            }

            string fullPath = Path.Combine(normalizedDir, expected.FileName);
            byte[] fileBytes;
            try
            {
                fileBytes = await ReadBoundedBytesOnceAsync(fullPath, MaxSingleReferenceFileReadBytes, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return CancelledImport();
            }
            catch (InvalidDataException ex)
            {
                trustErrors.Add(Diagnostic.Create(
                    ReferenceDataDiagnosticCodes.TrustedByteLengthMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Storage,
                    $"File '{expected.FileName}' exceeded trusted size ceiling ({ex.Message}); expected exactly {expected.ExpectedByteLength} bytes.",
                    caseId: TrustedFrozenManifestCatalog.OfficialDatasetId,
                    entityId: expected.FileName));
                continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return FailedImport(
                    ReferenceDataDiagnosticCodes.FileIoFailed,
                    $"Failed to read '{expected.FileName}' ({ex.Message}).",
                    expected.FileName);
            }

            if (fileBytes.LongLength != expected.ExpectedByteLength)
            {
                trustErrors.Add(Diagnostic.Create(
                    ReferenceDataDiagnosticCodes.TrustedByteLengthMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Storage,
                    $"Trusted byte length mismatch for '{expected.FileName}': got {fileBytes.LongLength} bytes, expected {expected.ExpectedByteLength} bytes.",
                    caseId: TrustedFrozenManifestCatalog.OfficialDatasetId,
                    entityId: expected.FileName));
            }

            string actualSha256 = TrustedFrozenManifestCatalog.ComputeSha256Hex(fileBytes);
            if (!string.Equals(actualSha256, expected.ExpectedSha256Hex, StringComparison.Ordinal))
            {
                trustErrors.Add(Diagnostic.Create(
                    ReferenceDataDiagnosticCodes.TrustedSha256Mismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Storage,
                    $"Trusted SHA-256 mismatch for '{expected.FileName}': got '{actualSha256}', expected '{expected.ExpectedSha256Hex}'.",
                    caseId: TrustedFrozenManifestCatalog.OfficialDatasetId,
                    entityId: expected.FileName));
            }

            readBytesByFile[expected.FileName] = fileBytes;
        }

        if (trustErrors.Count > 0)
        {
            return OperationResult<LoadedReferenceDataset>.Failed(Array.AsReadOnly(trustErrors.ToArray()));
        }

        var bundle = new FrozenReferenceByteBundle(
            MetadataJsonBytes: readBytesByFile[TrustedFrozenManifestCatalog.MetadataFileName],
            CurveJsonBytes: readBytesByFile[TrustedFrozenManifestCatalog.CurveFileName],
            ShapesMetaJsonBytes: readBytesByFile[TrustedFrozenManifestCatalog.ShapesMetaFileName],
            ShapesBinBytes: readBytesByFile[TrustedFrozenManifestCatalog.ShapesBinFileName]);

        // 6. Determine honest provenance: bundled official fixture vs verified external frozen directory copy.
        bool isBundledOfficial = !restoredExternalCopy && IsSameDirectoryPath(normalizedDir, _officialBundledFixtureDirectory);
        ResultSourceKind sourceKind = isBundledOfficial
            ? ResultSourceKind.FrozenMatlab
            : ResultSourceKind.ExternalImport;
        string importChannel = isBundledOfficial
            ? "BundledOfficialFixture"
            : "ExternalFrozenDirectoryImport";

        string compositeDigest = TrustedFrozenManifestCatalog.ComputeCompositeDigest(
            TrustedFrozenManifestCatalog.MetadataFile.ExpectedSha256Hex,
            TrustedFrozenManifestCatalog.CurveFile.ExpectedSha256Hex,
            TrustedFrozenManifestCatalog.ShapesMetaFile.ExpectedSha256Hex,
            TrustedFrozenManifestCatalog.ShapesBinFile.ExpectedSha256Hex);

        var provenance = new ResultProvenanceDescriptor(
            sourceKind: sourceKind,
            datasetId: TrustedFrozenManifestCatalog.OfficialDatasetId,
            modelId: TrustedFrozenManifestCatalog.OfficialModelId,
            resultDigestSha256: compositeDigest,
            unitsSummary: TrustedFrozenManifestCatalog.UnitsSummary,
            isReadOnlyReference: true,
            isSyntheticDevelopmentOnly: false,
            isVerifiedTrustedManifest: true,
            underlyingFrozenSourceKind: ResultSourceKind.FrozenMatlab,
            importChannel: importChannel,
            sourcePathOrManifestId: TrustedFrozenManifestCatalog.OfficialManifestSourceId,
            upstreamCommit: TrustedFrozenManifestCatalog.PinnedUpstreamCommit);

        string resultId = $"ref-{TrustedFrozenManifestCatalog.OfficialDatasetId}-{Guid.NewGuid():N}";
        string displayName = isBundledOfficial
            ? "official_batchcufsm5 (Frozen MATLAB Reference)"
            : "official_batchcufsm5 (External Verified Frozen Reference)";

        // 7. Decode and semantically validate the EXACT verified bytes.
        OperationResult<VerifiedFrozenReferenceDataset> decoded = OfficialFrozenReferenceParser.ValidateAndDecode(
            bundle: bundle,
            provenance: provenance,
            sourceDirectoryPath: normalizedDir,
            resultId: resultId,
            displayName: displayName,
            cancellationToken: cancellationToken);

        if (decoded.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<LoadedReferenceDataset>.Cancelled(decoded.Diagnostics);
        }

        if (!decoded.IsSuccess || decoded.Value is null)
        {
            return OperationResult<LoadedReferenceDataset>.Failed(decoded.Diagnostics);
        }

        VerifiedFrozenReferenceDataset dataset = decoded.Value;
        CacheVerifiedDataset(dataset);

        // ReferenceModelDraft is intentionally NULL so this read-only reference project never mutates
        // or attaches itself to the user's current editable model.
        var loaded = new LoadedReferenceDataset(
            DisplayName: dataset.DisplayName,
            SourceDirectoryPath: dataset.SourceDirectoryPath,
            ResultDescriptor: dataset.ResultDescriptor,
            ReferenceModelDraft: null,
            Diagnostics: []);

        return OperationResult<LoadedReferenceDataset>.Succeeded(loaded);
    }

    public OperationResult<ResolvedEigenpair> TryResolveEigenpair(
        WorkspaceResultDescriptor result,
        ModeSelectionKey key)
    {
        if (result is null)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionNoActiveResult,
                "Cannot resolve eigenpair: no active reference result descriptor was provided.");
        }

        if (key is null)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionNoActiveResult,
                "Cannot resolve eigenpair: mode selection key is null.");
        }

        if (!result.IsReadOnlyReference || !result.Provenance.IsVerifiedTrustedManifest)
        {
            return FailedResolve(
                ReferenceDataDiagnosticCodes.UnverifiedDescriptor,
                $"Result '{result.ResultId}' is not a trusted-manifest verified read-only reference; ALPHA-REF refuses to resolve unverified descriptors.");
        }

        if (result.StalenessState != ResultStalenessState.Current)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionResultStale,
                "Reference result is stale; eigenpair resolution is rejected.");
        }

        if (key.ProjectVersion != result.BoundProjectVersion)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionProjectVersionMismatch,
                $"Selection project version {key.ProjectVersion} does not match bound reference version {result.BoundProjectVersion}.");
        }

        ResultProvenanceDescriptor prov = result.Provenance;
        if (key.SourceKind != prov.SourceKind)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionCrossSourceMismatch,
                $"Selection source kind '{key.SourceKind}' does not match verified reference source '{prov.SourceKind}'.");
        }

        if (!string.Equals(key.DatasetId, prov.DatasetId, StringComparison.Ordinal))
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionDatasetMismatch,
                $"Selection dataset '{key.DatasetId}' does not match verified dataset '{prov.DatasetId}'.");
        }

        if (!string.Equals(key.ModelId, prov.ModelId, StringComparison.Ordinal))
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionModelMismatch,
                $"Selection model '{key.ModelId}' does not match verified model '{prov.ModelId}'.");
        }

        if (!string.Equals(key.ResultDigestSha256, prov.ResultDigestSha256, StringComparison.Ordinal))
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionDigestMismatch,
                "Selection result digest SHA-256 does not match verified reference digest.");
        }

        if (!_verifiedDatasets.TryGetValue(result.ResultId, out VerifiedFrozenReferenceDataset? dataset) ||
            dataset is null ||
            !Equals(dataset.Provenance, prov))
        {
            return FailedResolve(
                ReferenceDataDiagnosticCodes.UnverifiedDescriptor,
                $"Result ID '{result.ResultId}' is not registered in the verified ALPHA-REF store or its provenance does not match.");
        }

        if (key.LengthKind != LengthParameterKind.HalfWavelength)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionCrossSourceMismatch,
                $"official_batchcufsm5 stores half-wavelengths (HalfWavelength), never physical member lengths (got '{key.LengthKind}').");
        }

        // Strictly reject out-of-range indices; NEVER clamp (removes M-Preview Math.Clamp behavior).
        if (key.OriginalLengthIndex < 0 || key.OriginalLengthIndex >= dataset.LengthCount)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionIndexOutOfRange,
                $"Original length index {key.OriginalLengthIndex} is out of valid range [0, {dataset.LengthCount - 1}]; clamping is forbidden.");
        }

        if (key.OriginalModeNumber < 1 || key.OriginalModeNumber > dataset.ModeCount)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionIndexOutOfRange,
                $"Original mode number {key.OriginalModeNumber} is out of valid range [1, {dataset.ModeCount}]; clamping is forbidden.");
        }

        if (key.ClusterOrBasisId is not null)
        {
            return FailedResolve(
                ReferenceDataDiagnosticCodes.ClusterIdentityUnavailable,
                $"Cluster/basis identity '{key.ClusterOrBasisId}' cannot be resolved: frozen official_batchcufsm5 does not store cluster metadata (ClusterOrBasisId must be explicitly null).");
        }

        LengthAnalysisPointResult point = dataset.AnalysisResult.Points[key.OriginalLengthIndex];
        int modeZeroIndex = key.OriginalModeNumber - 1;
        if (modeZeroIndex < 0 || modeZeroIndex >= point.Modes.Count)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionMissingEigenvector,
                $"Mode #{key.OriginalModeNumber} is missing at length index {key.OriginalLengthIndex}; synthetic fallback is forbidden.");
        }

        BucklingMode mode = point.Modes[modeZeroIndex];
        if (mode.ModeIndex != key.OriginalModeNumber ||
            mode.RawEigenvector.IsEmpty ||
            mode.RawEigenvector.Length != dataset.DofCount)
        {
            return FailedResolve(
                WorkspaceDiagnosticCodes.SelectionMissingEigenvector,
                $"Stored eigenvector for length index {key.OriginalLengthIndex}, mode #{key.OriginalModeNumber} is missing or has unexpected DOF length.");
        }

        var resolved = new ResolvedEigenpair(
            key: key,
            provenance: dataset.Provenance,
            mesh: dataset.SectionMesh,
            lengthKind: point.LengthKind,
            lengthMm: point.LengthMm,
            endCondition: point.EndCondition,
            longitudinalTerms: point.LongitudinalTerms,
            mode: mode,
            unitsNote: dataset.Provenance.UnitsSummary,
            clusterLimitationNote: ReferenceDataDiagnosticCodes.ClusterLimitationNotice);

        return OperationResult<ResolvedEigenpair>.Succeeded(resolved);
    }

    private void CacheVerifiedDataset(VerifiedFrozenReferenceDataset dataset)
    {
        _verifiedDatasets[dataset.ResultId] = dataset;
        _insertionOrder.Enqueue(dataset.ResultId);

        while (_verifiedDatasets.Count > MaxVerifiedDatasetCacheEntries &&
               _insertionOrder.TryDequeue(out string? oldestKey))
        {
            if (!string.Equals(oldestKey, dataset.ResultId, StringComparison.Ordinal))
            {
                _verifiedDatasets.TryRemove(oldestKey, out _);
            }
        }
    }

    private static bool IsSameDirectoryPath(string candidateNormalized, string? bundledNormalized)
    {
        if (string.IsNullOrWhiteSpace(bundledNormalized))
        {
            return false;
        }

        StringComparison comparison = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        return string.Equals(candidateNormalized, bundledNormalized, comparison);
    }

    private static async Task<byte[]> ReadBoundedBytesOnceAsync(
        string filePath,
        long maxAllowedBytes,
        CancellationToken cancellationToken)
    {
        using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 65536,
            useAsync: true);

        if (stream.CanSeek && stream.Length > maxAllowedBytes)
        {
            throw new InvalidDataException($"File length {stream.Length} exceeds limit {maxAllowedBytes}.");
        }

        using var ms = new MemoryStream(stream.CanSeek ? (int)Math.Min(stream.Length, maxAllowedBytes) : 8192);
        var buffer = new byte[65536];
        long totalRead = 0;

        while (true)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
            if (totalRead > maxAllowedBytes)
            {
                throw new InvalidDataException($"Stream exceeded limit {maxAllowedBytes} bytes.");
            }

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    private static OperationResult<LoadedReferenceDataset> FailedImport(string code, string reason, string? entityId = null)
        => OperationResult<LoadedReferenceDataset>.Failed([
            Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.Storage, reason, caseId: TrustedFrozenManifestCatalog.OfficialDatasetId, entityId: entityId)
        ]);

    private static OperationResult<LoadedReferenceDataset> CancelledImport()
        => OperationResult<LoadedReferenceDataset>.Cancelled([
            Diagnostic.Create(
                ReferenceDataDiagnosticCodes.ImportCancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.Storage,
                "Frozen reference import was cancelled.",
                caseId: TrustedFrozenManifestCatalog.OfficialDatasetId)
        ]);

    private static OperationResult<ResolvedEigenpair> FailedResolve(string code, string reason)
        => OperationResult<ResolvedEigenpair>.Failed([
            Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.ModeReconstruction, reason, caseId: TrustedFrozenManifestCatalog.OfficialDatasetId)
        ]);
}
