using System.IO.Compression;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Storage;

internal sealed record ReadPackage(
    string ProjectName,
    Guid ProjectId,
    DateTimeOffset SavedUtc,
    ProjectPackageManifest Manifest,
    EditorDraftSnapshot Draft,
    AnalysisInput? Input,
    WorkspaceResultDescriptor? Result,
    ModeSelectionKey? Selection,
    IReadOnlyList<Diagnostic> Diagnostics,
    IReadOnlyList<CfsmBoundManualAnnotation> CfsmManualAnnotations);

/// <summary>
/// Validates and decodes a package. Every failure is a <see cref="StoragePackageException"/>; nothing is partially
/// returned. Integrity (hashes) is checked, authenticity is not: a hand-crafted package with consistent hashes is
/// accepted as data, but can never carry approval (see <see cref="ProjectPackageMapper"/>).
/// </summary>
internal static class ProjectPackageReader
{
    public static ReadPackage Read(byte[] bytes, ProjectStorageOptions options)
    {
        ProjectPackageLimits limits = options.Limits;
        if (bytes.LongLength > limits.MaxPackageFileBytes)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.FileTooLarge,
                $"The package is {bytes.LongLength} bytes; the limit is {limits.MaxPackageFileBytes}.");
        }

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);
            return ReadArchive(zip, limits);
        }
        catch (InvalidDataException ex)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageCorrupt, "The file is not a valid project package.", ex);
        }
        catch (JsonException ex)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, $"Invalid JSON content: {ex.Message}", ex);
        }
        catch (NotSupportedException ex)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageCorrupt, "The package uses an unsupported ZIP feature.", ex);
        }
        catch (IOException ex) when (ex is not FileNotFoundException)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageCorrupt, "The package could not be decoded.", ex);
        }
    }

    private static ReadPackage ReadArchive(ZipArchive zip, ProjectPackageLimits limits)
    {
        IReadOnlyList<ZipArchiveEntry> zipEntries = zip.Entries;
        if (zipEntries.Count > limits.MaxEntryCount)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.EntryLimitExceeded,
                $"The package has {zipEntries.Count} entries; the limit is {limits.MaxEntryCount}.");
        }

        var byName = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        long declaredTotal = 0;
        foreach (ZipArchiveEntry entry in zipEntries)
        {
            string name = entry.FullName;
            if (name.Length > limits.MaxEntryNameChars || name.Contains("..", StringComparison.Ordinal) ||
                name.Contains('\\') || name.Contains(':') || name.StartsWith('/') || name.EndsWith('/') ||
                name.Any(char.IsControl))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.EntryNameInvalid, "A package entry has an unsafe name.");
            }

            if (!ProjectPackageFormat.IsAllowedEntryName(name))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.EntryUnexpected, $"Unexpected package entry '{name}'.");
            }

            if (!byName.TryAdd(name, entry))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.EntryNameInvalid, $"Duplicate package entry '{name}'.");
            }

            if (entry.Length < 0)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.PackageCorrupt,
                    $"Entry '{name}' declares a negative size.");
            }

            if (entry.Length > limits.MaxEntryUncompressedBytes)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.SizeLimitExceeded,
                    $"Entry '{name}' declares {entry.Length} bytes; the per-entry limit is {limits.MaxEntryUncompressedBytes}.");
            }

            if (entry.Length > limits.CompressionRatioFloorBytes &&
                (entry.CompressedLength <= 0 || (double)entry.Length / entry.CompressedLength > limits.MaxCompressionRatio))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.CompressionRatioExceeded,
                    $"Entry '{name}' exceeds the allowed compression ratio of {limits.MaxCompressionRatio}.");
            }

            declaredTotal += entry.Length;
            if (declaredTotal > limits.MaxTotalUncompressedBytes)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.SizeLimitExceeded,
                    $"The package expands beyond the total limit of {limits.MaxTotalUncompressedBytes} bytes.");
            }
        }

        if (!byName.TryGetValue(ProjectPackageFormat.ManifestEntry, out ZipArchiveEntry? manifestEntry))
        {
            throw new StoragePackageException(StorageDiagnosticCodes.EntryMissing, "The package has no manifest.");
        }

        long budget = limits.MaxTotalUncompressedBytes;
        byte[] manifestBytes = ReadBounded(manifestEntry, limits.MaxEntryUncompressedBytes, ref budget);
        JsonSerializerOptions json = PackageJson.CreateOptions(limits.MaxJsonDepth);
        CheckVersionFirst(manifestBytes, limits.MaxJsonDepth);
        PackageManifestDto manifest = JsonSerializer.Deserialize<PackageManifestDto>(manifestBytes, json)
            ?? throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The manifest is empty.");

        // The manifest index must describe exactly the other entries.
        var indexed = new Dictionary<string, PackageEntryDto>(StringComparer.Ordinal);
        foreach (PackageEntryDto e in manifest.Entries)
        {
            if (e.Length < 0 || !indexed.TryAdd(e.Path, e) || e.Path == ProjectPackageFormat.ManifestEntry)
            {
                throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, $"Invalid manifest index entry '{e.Path}'.");
            }
        }

        foreach (string name in byName.Keys)
        {
            if (name != ProjectPackageFormat.ManifestEntry && !indexed.ContainsKey(name))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.EntryUnexpected, $"Entry '{name}' is not listed in the manifest.");
            }
        }

        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (PackageEntryDto e in manifest.Entries)
        {
            if (!byName.TryGetValue(e.Path, out ZipArchiveEntry? ze))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.EntryMissing, $"Entry '{e.Path}' listed in the manifest is missing.");
            }

            byte[] data = ReadBounded(ze, limits.MaxEntryUncompressedBytes, ref budget);
            if (data.LongLength != e.Length ||
                !string.Equals(ProjectPackageWriter.Sha256Hex(data), e.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.EntryHashMismatch, $"Entry '{e.Path}' failed its integrity check.");
            }

            contents[e.Path] = data;
        }

        if (manifest.Units != ProjectPackageFormat.UnitsLabel)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The package unit label is not the canonical one.");
        }

        if (manifest.ProjectId == Guid.Empty || string.IsNullOrWhiteSpace(manifest.ProjectName) || manifest.ProjectName.Any(char.IsControl))
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The package lacks a valid project id or name.");
        }

        if (!contents.TryGetValue(ProjectPackageFormat.EditorDraftEntry, out byte[]? draftBytes))
        {
            throw new StoragePackageException(StorageDiagnosticCodes.EntryMissing, "The package has no editor draft.");
        }

        EditorDraftSnapshot draft = JsonSerializer.Deserialize<EditorDraftSnapshot>(draftBytes, json)
            ?? throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The editor draft is empty.");
        ValidateEditorDraft(draft);

        var diagnostics = new List<Diagnostic>();
        AnalysisInput? input = null;
        string? canonical = null;
        string? inputMeshHash = null;
        if (contents.TryGetValue(ProjectPackageFormat.InputEntry, out byte[]? inputBytes))
        {
            InputDto inputDto = JsonSerializer.Deserialize<InputDto>(inputBytes, json)
                ?? throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The input is empty.");
            input = ProjectPackageMapper.FromDto(inputDto);
            canonical = ProjectPackageWriter.ComputeCanonicalHash(input);
            inputMeshHash = input.Mesh.ContentHash;
            if (!string.Equals(canonical, manifest.InputSnapshotSha256, StringComparison.Ordinal) ||
                (input.InputHash is not null && !string.Equals(input.InputHash, canonical, StringComparison.Ordinal)))
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.InputHashMismatch,
                    "The input snapshot hash does not match the stored analysis input.");
            }
        }
        else if (!string.Equals(ProjectPackageWriter.Sha256Hex(draftBytes), manifest.InputSnapshotSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.InputHashMismatch,
                "The input snapshot hash does not match the stored editor draft.");
        }

        bool hasPlateDraft = draft.CustomPlates is not null;
        bool plateSchema = manifest.PackageSchemaVersion == ProjectPackageFormat.PlateDraftPackageSchemaVersion;
        bool octagonSchema = manifest.PackageSchemaVersion == ProjectPackageFormat.OctagonPackageSchemaVersion;
        if (!draft.HasConsistentOctagonDraft() || octagonSchema != (draft.Octagon is not null))
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid,
                "Octagonal preset, draft fields and package version must agree.");

        bool cFsmSchema = manifest.PackageSchemaVersion == ProjectPackageFormat.CfsmAnnotationPackageSchemaVersion;
        bool adaptiveSchema = octagonSchema || cFsmSchema || manifest.PackageSchemaVersion == ProjectPackageFormat.K2AdaptivePackageSchemaVersion;
        bool r3Schema = adaptiveSchema || manifest.PackageSchemaVersion == ProjectPackageFormat.K2LoadingPackageSchemaVersion;
        if ((!r3Schema && (hasPlateDraft != plateSchema || draft.K2Loading is not null ||
                input?.FixedAxialForceN is not null)) ||
            (input is not null && (input.Mesh.SourceKind == SectionGeometrySourceKind.CustomPlateLayout) !=
                (draft.CustomPlates?.IsSelected == true)))
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid,
                "The package version, active section draft and frozen input are inconsistent.");
        }

        WorkspaceResultDescriptor? result = null;
        ResultStalenessState staleness = manifest.StalenessState;
        if (contents.TryGetValue(ProjectPackageFormat.ResultEntry, out byte[]? resultBytes))
        {
            ResultDto dto = JsonSerializer.Deserialize<ResultDto>(resultBytes, json)
                ?? throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The result is empty.");
            if (!r3Schema && dto.AnalysisResult is { } storedAnalysis &&
                (storedAnalysis.FixedStress is not null || storedAnalysis.Points.Any(p => p.BucklingStatus is not null)))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid,
                    "The stored result requires the K2 loading package version.");
            }

            if (!adaptiveSchema && dto.AnalysisResult?.SignatureScan is not null)
                throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "Scan history requires package version 1.3.0.");

            bool staleByHash = ProjectPackageStaleness.IsStale(
                dto.ResultId,
                dto.Provenance.IsReadOnlyReference,
                dto.BoundInputHash,
                dto.BoundMeshHash,
                dto.ResultSectionMesh?.ContentHash,
                dto.AnalysisResult?.ReferenceStress?.MeshContentHash,
                dto.AnalysisResult?.Manifest.InputHash,
                dto.AnalysisResult?.Manifest.MeshHash,
                canonical,
                inputMeshHash,
                diagnostics);

            if (staleByHash || dto.StalenessState != ResultStalenessState.Current ||
                manifest.StalenessState != ResultStalenessState.Current)
            {
                dto = dto with { StalenessState = ResultStalenessState.StaleRequiresRecompute };
                staleness = ResultStalenessState.StaleRequiresRecompute;
            }

            var descriptors = new Dictionary<string, EigenvectorBinaryDescriptor>(StringComparer.Ordinal);
            foreach (EigenvectorBinaryDescriptor descriptor in manifest.EigenvectorEntries)
            {
                if (string.IsNullOrWhiteSpace(descriptor.EntryPath) || !descriptors.TryAdd(descriptor.EntryPath, descriptor))
                {
                    throw new StoragePackageException(
                        StorageDiagnosticCodes.PackageSchemaInvalid,
                        $"Duplicate or invalid eigenvector descriptor '{descriptor.EntryPath}'.");
                }
            }

            foreach (string path in descriptors.Keys)
            {
                if (!contents.ContainsKey(path))
                {
                    throw new StoragePackageException(StorageDiagnosticCodes.EntryMissing, $"Eigenvector entry '{path}' is missing.");
                }
            }

            foreach (string path in contents.Keys.Where(p => p.StartsWith(ProjectPackageFormat.EigenvectorDirectory, StringComparison.Ordinal)))
            {
                if (!descriptors.ContainsKey(path))
                {
                    throw new StoragePackageException(StorageDiagnosticCodes.EigenvectorMismatch, $"Eigenvector entry '{path}' has no descriptor.");
                }
            }

            result = ProjectPackageMapper.FromDto(dto, contents, descriptors, diagnostics);
        }
        else if (manifest.EigenvectorEntries.Count > 0 ||
                 contents.Keys.Any(p => p.StartsWith(ProjectPackageFormat.EigenvectorDirectory, StringComparison.Ordinal)))
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "Eigenvector data exists without a result.");
        }

        // Manifest execution/convergence statuses must match the stored analysis result (or NotRun/NotEvaluated when absent).
        ExecutionStatus expectedExecution = result?.AnalysisResult?.ExecutionStatus ?? ExecutionStatus.NotRun;
        ConvergenceStatus expectedConvergence = result?.AnalysisResult?.ConvergenceStatus ?? ConvergenceStatus.NotEvaluated;
        if (manifest.ExecutionStatus != expectedExecution || manifest.ConvergenceStatus != expectedConvergence)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.PackageSchemaInvalid,
                "Manifest execution or convergence status does not match the stored result.");
        }

        // Manifest statuses obey the same no-self-approval rule as the result statuses.
        VerificationStatus benchmark = ProjectPackageMapper.Distrust(
            manifest.AlgorithmBenchmarkStatus, "AlgorithmBenchmarkStatus", manifest.ProjectName, diagnostics);
        VerificationStatus acceptance = ProjectPackageMapper.Distrust(
            manifest.EngineeringAcceptanceStatus, "EngineeringAcceptanceStatus", manifest.ProjectName, diagnostics);

        ModeSelectionKey? selection = null;
        if (manifest.ActiveSelection is { } sel)
        {
            string? problem = null;
            ModeSelectionKey? candidate = null;
            try
            {
                candidate = ProjectPackageMapper.FromDto(sel, projectVersion: 0);
            }
            catch (StoragePackageException ex)
            {
                problem = ex.Message;
            }

            if (problem is null && candidate is not null)
            {
                problem = result is null
                    ? "The package has no result for the stored selection."
                    : ProjectPackageSelection.Validate(candidate, result, staleness);
            }

            if (problem is null)
            {
                selection = candidate;
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(
                    StorageDiagnosticCodes.SelectionDropped, DiagnosticSeverity.Warning, AnalysisStage.Storage,
                    $"The stored mode selection was not restored: {problem}"));
            }
        }

        var core = new ProjectPackageManifest(
            manifest.PackageSchemaVersion, manifest.ContractSchemaVersion, manifest.CreatedByVersion,
            manifest.PinnedUpstreamCommit, manifest.CreatedUtc, manifest.InputSnapshotSha256, staleness,
            manifest.ExecutionStatus, manifest.ConvergenceStatus, benchmark, acceptance,
            manifest.EigenvectorEntries, manifest.Notes);

        bool hasAnnotationEntry = contents.TryGetValue(ProjectPackageFormat.CfsmAnnotationEntry, out var annotationBytes);
        if (!octagonSchema && hasAnnotationEntry != cFsmSchema)
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid,
                "The manual cFSM annotation entry and package version disagree.");

        var annotations = new Dictionary<ModeSelectionKey, CfsmBoundManualAnnotation>();
        if (annotationBytes is not null)
        {
            var stored = JsonSerializer.Deserialize<CfsmBoundManualAnnotation[]>(annotationBytes, json)
                ?? throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "Empty cFSM annotation entry.");
            var dropped = new HashSet<ModeSelectionKey>();
            foreach (var item in stored)
            {
                if (item is null || item.Validate(result, staleness) is not null)
                {
                    diagnostics.Add(Diagnostic.Create("STORAGE_CFSM_ANNOTATION_DROPPED", DiagnosticSeverity.Warning,
                        AnalysisStage.Storage, "A manual cFSM annotation did not match the current result."));
                    continue;
                }
                if (!dropped.Contains(item.Selection) && !annotations.TryAdd(item.Selection, item))
                {
                    dropped.Add(item.Selection);
                    annotations.Remove(item.Selection);
                    diagnostics.Add(Diagnostic.Create("STORAGE_CFSM_ANNOTATION_DROPPED", DiagnosticSeverity.Warning,
                        AnalysisStage.Storage, "Ambiguous duplicate manual cFSM annotations were not restored."));
                }
            }
        }
        return new ReadPackage(manifest.ProjectName, manifest.ProjectId, manifest.SavedUtc, core, draft, input, result,
            selection, diagnostics, annotations.Values.ToArray());
    }

    private static void ValidateEditorDraft(EditorDraftSnapshot draft)
    {
        if (draft.NodalStressDrafts is null)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The editor draft lacks nodal stress entries.");
        }

        if (draft.CustomPlates is { } plates &&
            (plates.JointRowsText is null || plates.PlateRowsText is null || !Enum.IsDefined(plates.DeclaredTopology)))
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid,
                "The custom plate editor draft has missing rows or an unsupported topology.");
        }

        var seenNodes = new HashSet<int>();
        foreach (NodalStressDraftEntry entry in draft.NodalStressDrafts)
        {
            if (entry is null || !seenNodes.Add(entry.NodeId))
            {
                throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The editor draft contains a null or duplicate nodal stress entry.");
            }
        }
    }

    private static void CheckVersionFirst(byte[] manifestBytes, int maxDepth)
    {
        using JsonDocument doc = JsonDocument.Parse(manifestBytes, new JsonDocumentOptions { MaxDepth = maxDepth });
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty(nameof(PackageManifestDto.PackageSchemaVersion), out JsonElement version) ||
            version.ValueKind != JsonValueKind.String)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageSchemaInvalid, "The manifest has no package schema version.");
        }

        string? value = version.GetString();
        if (value is not (ProjectPackageFormat.PackageSchemaVersion or ProjectPackageFormat.PlateDraftPackageSchemaVersion
                or ProjectPackageFormat.K2LoadingPackageSchemaVersion or ProjectPackageFormat.K2AdaptivePackageSchemaVersion
                or ProjectPackageFormat.CfsmAnnotationPackageSchemaVersion or ProjectPackageFormat.OctagonPackageSchemaVersion))
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.PackageUnknownVersion,
                $"Package schema version '{value}' is not supported (this build reads '{ProjectPackageFormat.PackageSchemaVersion}' or '{ProjectPackageFormat.PlateDraftPackageSchemaVersion}' '{ProjectPackageFormat.K2LoadingPackageSchemaVersion}' or '{ProjectPackageFormat.K2AdaptivePackageSchemaVersion}' or '{ProjectPackageFormat.CfsmAnnotationPackageSchemaVersion}' or '{ProjectPackageFormat.OctagonPackageSchemaVersion}').");
        }

        if (doc.RootElement.TryGetProperty(nameof(PackageManifestDto.ContractSchemaVersion), out JsonElement contract) &&
            contract.ValueKind == JsonValueKind.String &&
            !string.Equals(contract.GetString(), ContractMetadata.ContractSchemaVersion, StringComparison.Ordinal))
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.PackageUnknownVersion,
                $"Contract schema version '{contract.GetString()}' is not supported (this build reads '{ContractMetadata.ContractSchemaVersion}').");
        }
    }

    /// <summary>Reads at most the declared size (+1 to detect a lying header) and also honours the remaining total budget.</summary>
    private static byte[] ReadBounded(ZipArchiveEntry entry, long perEntryLimit, ref long budget)
    {
        long declared = entry.Length;
        if (declared < 0)
        {
            throw new StoragePackageException(StorageDiagnosticCodes.PackageCorrupt, $"Entry '{entry.FullName}' declares a negative size.");
        }

        long cap = Math.Min(declared, perEntryLimit);
        int initialCapacity = (int)Math.Min(cap, 65536L);
        using Stream s = entry.Open();
        using var ms = new MemoryStream(initialCapacity);
        var buffer = new byte[81920];
        long total = 0;
        int n;
        while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += n;
            if (total > cap || total > budget)
            {
                throw new StoragePackageException(
                    StorageDiagnosticCodes.SizeLimitExceeded,
                    $"Entry '{entry.FullName}' expands beyond its declared size or the package budget.");
            }

            ms.Write(buffer, 0, n);
        }

        if (total != declared)
        {
            throw new StoragePackageException(
                StorageDiagnosticCodes.PackageCorrupt,
                $"Entry '{entry.FullName}' size differs from its header.");
        }

        budget -= total;
        return ms.ToArray();
    }
}
