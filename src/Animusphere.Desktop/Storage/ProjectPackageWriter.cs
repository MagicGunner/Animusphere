using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Storage;

internal sealed record BuiltPackage(byte[] Bytes, ProjectPackageManifest Manifest, string InputSnapshotSha256);

/// <summary>Builds the package bytes in memory. Nothing touches the disk here.</summary>
internal static class ProjectPackageWriter
{
    private static readonly DateTimeOffset FixedEntryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static string Sha256Hex(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));

    public static string ComputeCanonicalHash(AnalysisInput i) => EditorInputFingerprint.Compute(
        i.CaseId, i.CaseOrigin, i.Material, i.Mesh, i.Loading, i.AnalysisType,
        i.SignatureSweep, i.MemberAnalysis, i.Precision, i.Source, i.FixedAxialForceN);

    public static BuiltPackage Build(SaveProjectRequest request, ProjectStorageOptions options, DateTimeOffset createdUtc)
    {
        Validate(request);
        JsonSerializerOptions json = PackageJson.CreateOptions(options.Limits.MaxJsonDepth);
        var entries = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);

        entries[ProjectPackageFormat.EditorDraftEntry] = JsonSerializer.SerializeToUtf8Bytes(request.EditorDraft, json);

        string? canonicalHash = null;
        string? inputMeshHash = null;
        if (request.FrozenAnalysisInput is { } input)
        {
            canonicalHash = ComputeCanonicalHash(input);
            inputMeshHash = input.Mesh.ContentHash;
            if (request.CanonicalInputHash is not null &&
                !string.Equals(request.CanonicalInputHash, canonicalHash, StringComparison.Ordinal))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.InputHashMismatch,
                    "The supplied canonical input hash does not match the frozen analysis input; the project was not saved.");
            }

            if (input.InputHash is not null && !string.Equals(input.InputHash, canonicalHash, StringComparison.Ordinal))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.InputHashMismatch,
                    "The analysis input carries a hash that differs from its canonical content hash.");
            }

            entries[ProjectPackageFormat.InputEntry] =
                JsonSerializer.SerializeToUtf8Bytes(ProjectPackageMapper.ToDto(input), json);
        }
        else if (request.CanonicalInputHash is not null)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.InvalidSaveRequest,
                "A canonical input hash was supplied without a frozen analysis input.");
        }

        var blobs = new List<EigenvectorBlob>();
        ResultStalenessState staleness = ResultStalenessState.Current;
        SelectionKeyDto? selection = null;
        if (request.AttachedResult is { } result)
        {
            staleness = result.StalenessState;
            if (ProjectPackageStaleness.IsStale(
                    result.ResultId,
                    result.Provenance.IsReadOnlyReference,
                    result.BoundInputHash,
                    result.BoundMeshHash,
                    result.ResultSectionMesh?.ContentHash,
                    result.AnalysisResult?.ReferenceStress?.MeshContentHash,
                    result.AnalysisResult?.Manifest.InputHash,
                    result.AnalysisResult?.Manifest.MeshHash,
                    canonicalHash,
                    inputMeshHash,
                    diagnostics: null))
            {
                staleness = ResultStalenessState.StaleRequiresRecompute;
            }

            ResultDto dto = ProjectPackageMapper.ToDto(result, staleness, blobs);
            entries[ProjectPackageFormat.ResultEntry] = JsonSerializer.SerializeToUtf8Bytes(dto, json);

            if (request.ActiveSelection is { } key)
            {
                string? problem = ProjectPackageSelection.Validate(key, result, staleness);
                if (problem is not null)
                {
                    throw new StoragePackageException(StorageDiagnosticCodes.InvalidSaveRequest, problem);
                }

                selection = ProjectPackageMapper.ToDto(key);
            }
        }
        else if (request.ActiveSelection is not null)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.InvalidSaveRequest,
                "A mode selection cannot be saved without the result it refers to.");
        }

        if (request.CfsmManualAnnotations.Count > 0)
        {
            var distinct = new HashSet<ModeSelectionKey>();
            foreach (var item in request.CfsmManualAnnotations)
            {
                string? problem = item.Validate(request.AttachedResult, staleness);
                if (problem is not null || !distinct.Add(item.Selection))
                    throw new StoragePackageException(StorageDiagnosticCodes.InvalidSaveRequest,
                        problem ?? "Duplicate manual cFSM annotation.");
            }
            entries[ProjectPackageFormat.CfsmAnnotationEntry] =
                JsonSerializer.SerializeToUtf8Bytes(request.CfsmManualAnnotations, json);
        }

        var descriptors = new List<EigenvectorBinaryDescriptor>(blobs.Count);
        foreach (EigenvectorBlob blob in blobs)
        {
            entries[blob.EntryPath] = blob.Bytes;
            descriptors.Add(new EigenvectorBinaryDescriptor(
                blob.EntryPath, blob.TotalDofCount, blob.ModeCount, true,
                ProjectPackageFormat.EigenvectorElementType, ProjectPackageFormat.EigenvectorLayout,
                Sha256Hex(blob.Bytes)));
        }

        string inputSnapshot = canonicalHash ?? Sha256Hex(entries[ProjectPackageFormat.EditorDraftEntry]);

        AnalysisResult? analysis = request.AttachedResult?.AnalysisResult;
        bool hasR3Metadata = request.EditorDraft.K2Loading is not null ||
            request.FrozenAnalysisInput?.FixedAxialForceN is not null ||
            (analysis is not null && InternalFsmPublication.HasPointwiseMetadata(analysis));
        string version = request.EditorDraft.Octagon is not null ? ProjectPackageFormat.OctagonPackageSchemaVersion
            : request.CfsmManualAnnotations.Count > 0 ? ProjectPackageFormat.CfsmAnnotationPackageSchemaVersion
            : analysis?.SignatureScan is not null ? ProjectPackageFormat.K2AdaptivePackageSchemaVersion
            : hasR3Metadata ? ProjectPackageFormat.K2LoadingPackageSchemaVersion
            : request.EditorDraft.CustomPlates is not null ? ProjectPackageFormat.PlateDraftPackageSchemaVersion
            : ProjectPackageFormat.PackageSchemaVersion;
        var core = new ProjectPackageManifest(
            version,
            ContractMetadata.ContractSchemaVersion,
            options.CreatedByVersion,
            ContractMetadata.PinnedUpstreamCommit,
            createdUtc,
            inputSnapshot,
            staleness,
            analysis?.ExecutionStatus ?? ExecutionStatus.NotRun,
            analysis?.ConvergenceStatus ?? ConvergenceStatus.NotEvaluated,
            analysis?.AlgorithmBenchmarkStatus ?? VerificationStatus.NotRun,
            analysis?.EngineeringAcceptanceStatus ?? VerificationStatus.NotRun,
            descriptors);

        var manifestDto = new PackageManifestDto(
            core.PackageSchemaVersion, core.ContractSchemaVersion, core.CreatedByVersion, core.PinnedUpstreamCommit,
            core.CreatedUtc, createdUtc, ProjectPackageFormat.UnitsLabel,
            request.ProjectId, request.ProjectName, inputSnapshot, staleness,
            core.ExecutionStatus, core.ConvergenceStatus, core.AlgorithmBenchmarkStatus, core.EngineeringAcceptanceStatus,
            descriptors,
            entries.Select(e => new PackageEntryDto(e.Key, e.Value.LongLength, Sha256Hex(e.Value))).ToArray(),
            selection,
            core.Notes);

        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifestDto, json);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, ProjectPackageFormat.ManifestEntry, manifestBytes);
            foreach (KeyValuePair<string, byte[]> e in entries)
            {
                WriteEntry(zip, e.Key, e.Value);
            }
        }

        return new BuiltPackage(ms.ToArray(), core, inputSnapshot);
    }

    private static void WriteEntry(ZipArchive zip, string name, byte[] data)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = FixedEntryTime;
        using Stream s = entry.Open();
        s.Write(data, 0, data.Length);
    }

    private static void Validate(SaveProjectRequest r)
    {
        if (r.ProjectId == Guid.Empty)
        {
            throw Invalid("The project id must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(r.ProjectName) || r.ProjectName.Any(char.IsControl))
        {
            throw Invalid("The project name must be non-empty and must not contain control characters.");
        }

        if (r.EditorDraft is null)
        {
            throw Invalid("The editor draft snapshot is required.");
        }

        if (!r.EditorDraft.HasConsistentOctagonDraft())
            throw Invalid("Octagonal preset and editor fields are inconsistent.");

        if (r.EditorDraft.NodalStressDrafts is null)
        {
            throw Invalid("The editor draft nodal stress list must not be null.");
        }
    }

    private static StoragePackageException Invalid(string message) =>
        new(StorageDiagnosticCodes.InvalidSaveRequest, message);
}

internal static class ProjectPackageSelection
{
    /// <summary>Returns a problem description when the selection cannot belong to the result, otherwise null.</summary>
    public static string? Validate(ModeSelectionKey key, WorkspaceResultDescriptor result, ResultStalenessState effectiveStaleness)
    {
        if (effectiveStaleness != ResultStalenessState.Current)
        {
            return "A selection can only be stored for a current (non-stale) result.";
        }

        ResultProvenanceDescriptor p = result.Provenance;
        if (key.SourceKind != p.SourceKind ||
            !string.Equals(key.DatasetId, p.DatasetId, StringComparison.Ordinal) ||
            !string.Equals(key.ModelId, p.ModelId, StringComparison.Ordinal) ||
            !string.Equals(key.ResultDigestSha256, p.ResultDigestSha256, StringComparison.Ordinal))
        {
            return "The selection does not refer to the stored result (source, dataset, model or digest differs).";
        }

        if (result.LengthCount is int declaredCount && key.OriginalLengthIndex >= declaredCount)
        {
            return $"Selection length index {key.OriginalLengthIndex} is outside the {declaredCount} declared length points.";
        }

        if (result.AnalysisResult is { } analysis)
        {
            if (key.OriginalLengthIndex >= analysis.Points.Count)
            {
                return $"Selection length index {key.OriginalLengthIndex} is outside the {analysis.Points.Count} stored length points.";
            }

            LengthAnalysisPointResult point = analysis.Points[key.OriginalLengthIndex];
            if (key.LengthKind != point.LengthKind)
            {
                return "The selection length kind differs from the stored length point.";
            }

            BucklingMode? exactMode = point.Modes.FirstOrDefault(m => m.ModeIndex == key.OriginalModeNumber);
            if (exactMode is null || exactMode.RawEigenvector.IsEmpty)
            {
                return $"Selection mode #{key.OriginalModeNumber} does not exist with an eigenvector at length index {key.OriginalLengthIndex}.";
            }
        }
        else if (result.ModeCountPerLength is int modes && key.OriginalModeNumber > modes)
        {
            return $"Selection mode {key.OriginalModeNumber} is outside the {modes} stored modes.";
        }

        return null;
    }
}

internal static class ProjectPackageStaleness
{
    /// <summary>
    /// Shared staleness evaluation used by both writer and reader so saved and reopened staleness states always agree.
    /// </summary>
    public static bool IsStale(
        string resultId,
        bool isReadOnlyReference,
        string? boundInputHash,
        string? boundMeshHash,
        string? resultMeshHash,
        string? referenceStressMeshHash,
        string? manifestInputHash,
        string? manifestMeshHash,
        string? canonicalInputHash,
        string? inputMeshHash,
        List<Diagnostic>? diagnostics)
    {
        bool stale = false;

        if (boundInputHash is not null &&
            !string.Equals(boundInputHash, canonicalInputHash, StringComparison.Ordinal))
        {
            stale = true;
            diagnostics?.Add(Diagnostic.Create(
                StorageDiagnosticCodes.StaleResultReference, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                canonicalInputHash is null
                    ? "The result is bound to an analysis input that is not stored in the package; it is marked stale."
                    : "The result is bound to a different input hash than the stored input; it is marked stale.",
                entityId: resultId));
        }

        if (boundMeshHash is not null && resultMeshHash is not null &&
            !string.Equals(boundMeshHash, resultMeshHash, StringComparison.Ordinal))
        {
            stale = true;
            diagnostics?.Add(Diagnostic.Create(
                StorageDiagnosticCodes.StaleResultReference, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                "The result mesh hash does not match the bound mesh hash; it is marked stale.", entityId: resultId));
        }

        if (boundMeshHash is not null && inputMeshHash is not null &&
            !string.Equals(boundMeshHash, inputMeshHash, StringComparison.Ordinal))
        {
            stale = true;
            diagnostics?.Add(Diagnostic.Create(
                StorageDiagnosticCodes.StaleResultReference, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                "The stored input mesh hash does not match the result's bound mesh hash; it is marked stale.", entityId: resultId));
        }

        if (referenceStressMeshHash is not null)
        {
            string? expectedMeshHash = resultMeshHash ?? boundMeshHash;
            if (expectedMeshHash is not null &&
                !string.Equals(referenceStressMeshHash, expectedMeshHash, StringComparison.Ordinal))
            {
                stale = true;
                diagnostics?.Add(Diagnostic.Create(
                    StorageDiagnosticCodes.StaleResultReference, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                    "The reference stress was computed for a different mesh; the result is marked stale.", entityId: resultId));
            }
        }

        if (!isReadOnlyReference)
        {
            if (canonicalInputHash is not null && manifestInputHash is not null &&
                !string.Equals(manifestInputHash, canonicalInputHash, StringComparison.Ordinal))
            {
                stale = true;
                diagnostics?.Add(Diagnostic.Create(
                    StorageDiagnosticCodes.StaleResultReference, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                    "The analysis run manifest input hash does not match the stored input; the result is marked stale.", entityId: resultId));
            }

            if (inputMeshHash is not null && manifestMeshHash is not null &&
                !string.Equals(manifestMeshHash, inputMeshHash, StringComparison.Ordinal))
            {
                stale = true;
                diagnostics?.Add(Diagnostic.Create(
                    StorageDiagnosticCodes.StaleResultReference, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                    "The analysis run manifest mesh hash does not match the stored input mesh; the result is marked stale.", entityId: resultId));
            }
        }

        return stale;
    }
}
