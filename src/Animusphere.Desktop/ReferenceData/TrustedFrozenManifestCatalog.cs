using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.ReferenceData;

public sealed record TrustedFrozenFileExpectation(
    string FileName,
    string ManifestRelativePath,
    long ExpectedByteLength,
    string ExpectedSha256Hex);

/// <summary>
/// Distribution-embedded trusted manifest for Alpha 2 official frozen reference imports per ADR-0008.
/// Never trusts a user-supplied or user-replaced <c>manifest.json</c>.
/// </summary>
public static class TrustedFrozenManifestCatalog
{
    public const string ManifestSchemaVersion = "1.0.0";
    public const string ManifestKind = "Animusphere.TaskC.MatlabBenchmarks";
    public const string ToleranceVersion = "0.1.0-alpha.1";
    public const string PinnedUpstreamRepository = ContractMetadata.PinnedUpstreamRepository;
    public const string PinnedUpstreamCommit = ContractMetadata.PinnedUpstreamCommit;
    public const string PinnedUpstreamTree = "9c786d418b4cd577215898c043a4c9737062db7b";
    public const string PinnedUpstreamDescribe = ContractMetadata.PinnedUpstreamTagDescription;

    public const string OfficialDatasetId = "official_batchcufsm5";
    public const string OfficialModelId = "official_batchcufsm5_section";
    public const string OfficialManifestSourceId = "Animusphere.TaskC.MatlabBenchmarks/1.0.0/official_batchcufsm5";

    public const string MetadataFileName = "metadata.json";
    public const string CurveFileName = "curve.json";
    public const string ShapesMetaFileName = "shapes.meta.json";
    public const string ShapesBinFileName = "shapes.bin";

    /// <summary>Exact SI conversion factors documented in benchmarks/fixtures/manifest.json.</summary>
    public const double InchToMillimeter = 25.4;
    public const double KipToNewton = 4448.2216152605;
    public const double KsiToMegapascal = 6.894757293168361;
    public const double KipInchToNewtonMillimeter = KipToNewton * InchToMillimeter;

    public const int ExpectedNodeCount = 19;
    public const int ExpectedStripCount = 18;
    public const int ExpectedDofCount = 76;
    public const int ExpectedModeCount = 10;
    public const int ExpectedLengthCount = 100;
    public const long ExpectedShapesByteLength = 608_000;

    public const int ExpectedUpstreamMaterialId = 100;
    public const double ExpectedUpstreamExKsi = 29500.0;
    public const double ExpectedUpstreamEyKsi = 29500.0;
    public const double ExpectedUpstreamNuX = 0.3;
    public const double ExpectedUpstreamNuY = 0.3;
    public const double ExpectedUpstreamRoundedGKsi = 11346.15;
    public const double ExpectedUniformStressKsi = 50.0;

    public const string ExpectedDofOrderPerTerm = "U_1, V_1, ..., U_19, V_19, W_1, R_1, ..., W_19, R_19";

    public const string UnitsSummary =
        "Canonical SI (mm, N, MPa, N*mm, rad); converted from official kip/in/ksi " +
        "(1 in = 25.4 mm, 1 kip = 4448.2216152605 N, 1 ksi = 6.894757293168361 MPa); " +
        "U/V/W x25.4, slope R x1 (rad), lambda dimensionless; half-wavelength a (not physical member length L).";

    public static TrustedFrozenFileExpectation MetadataFile { get; } = new(
        MetadataFileName,
        "official_batchcufsm5/metadata.json",
        11448,
        "b4634f30a8b79e14211d91a028d405e4a3c8c8f4a8f9cc3e75610c298f4076e8");

    public static TrustedFrozenFileExpectation CurveFile { get; } = new(
        CurveFileName,
        "official_batchcufsm5/curve.json",
        29632,
        "1bf17262760294ac26b687e248148f0a1a7ed03af91518cc8874839d4bde20e7");

    public static TrustedFrozenFileExpectation ShapesMetaFile { get; } = new(
        ShapesMetaFileName,
        "official_batchcufsm5/shapes.meta.json",
        351,
        "7a364effd65f5ee8a40beb5804c79b3c51fd91cf138c4ba878fa72e41977a044");

    public static TrustedFrozenFileExpectation ShapesBinFile { get; } = new(
        ShapesBinFileName,
        "official_batchcufsm5/shapes.bin",
        608000,
        "d3a63beab03f7c21635efcb6140e1d62c50d91670383b9fc170dd09146e4ae5e");

    public static IReadOnlyList<TrustedFrozenFileExpectation> RequiredFiles { get; } = Array.AsReadOnly([
        MetadataFile,
        CurveFile,
        ShapesMetaFile,
        ShapesBinFile
    ]);

    public static IReadOnlySet<string> DisallowedFileExtensions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mat",
        ".m",
        ".mlx",
        ".slx",
        ".fig",
        ".asv",
        ".mexw64",
        ".mexa64",
        ".mexmaca64",
        ".zip",
        ".7z",
        ".tar",
        ".gz",
        ".py",
        ".ps1",
        ".exe",
        ".dll"
    };

    public static string ExpectedCompositeResultDigestSha256 { get; } = ComputeCompositeDigest(
        MetadataFile.ExpectedSha256Hex,
        CurveFile.ExpectedSha256Hex,
        ShapesMetaFile.ExpectedSha256Hex,
        ShapesBinFile.ExpectedSha256Hex);

    public static string ComputeCompositeDigest(
        string metadataSha256,
        string curveSha256,
        string shapesMetaSha256,
        string shapesBinSha256)
    {
        string payload =
            $"animusphere-frozen-ref-v1\n" +
            $"dataset={OfficialDatasetId}\n" +
            $"model={OfficialModelId}\n" +
            $"upstream={PinnedUpstreamCommit}\n" +
            $"{MetadataFileName}={metadataSha256.ToLowerInvariant()}\n" +
            $"{CurveFileName}={curveSha256.ToLowerInvariant()}\n" +
            $"{ShapesMetaFileName}={shapesMetaSha256.ToLowerInvariant()}\n" +
            $"{ShapesBinFileName}={shapesBinSha256.ToLowerInvariant()}\n";

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexStringLower(hash);
    }

    public static string ComputeSha256Hex(ReadOnlySpan<byte> bytes)
    {
        byte[] hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// Locates the repository or distribution bundled official frozen fixture directory if present.
    /// </summary>
    public static string? TryLocateDefaultOfficialFixtureDirectory()
    {
        string[] startDirs = [AppContext.BaseDirectory, Environment.CurrentDirectory];
        foreach (string start in startDirs)
        {
            if (string.IsNullOrWhiteSpace(start))
            {
                continue;
            }

            DirectoryInfo? dir;
            try
            {
                dir = new DirectoryInfo(start);
            }
            catch
            {
                continue;
            }

            while (dir is not null)
            {
                string candidate = Path.Combine(dir.FullName, "benchmarks", "fixtures", OfficialDatasetId);
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, ShapesBinFileName)))
                {
                    return NormalizeDirectoryPath(candidate);
                }

                dir = dir.Parent;
            }
        }

        return null;
    }

    public static string NormalizeDirectoryPath(string directoryPath)
    {
        string full = Path.GetFullPath(directoryPath.Trim());
        return Path.TrimEndingDirectorySeparator(full);
    }

    /// <summary>
    /// Cross-checks any accompanying <c>manifest.json</c> inside the target directory or its immediate parent
    /// (e.g., <c>benchmarks/fixtures/manifest.json</c>) against the built-in trusted manifest.
    /// Accompanying manifests are NEVER trusted to authorize data; any inconsistency is rejected as a forged/mismatched manifest.
    /// </summary>
    public static IReadOnlyList<Diagnostic> ValidateAccompanyingManifestsIfPresent(string normalizedDirectoryPath)
    {
        var diagnostics = new List<Diagnostic>();

        string localManifest = Path.Combine(normalizedDirectoryPath, "manifest.json");
        if (File.Exists(localManifest))
        {
            ValidateSingleAccompanyingManifest(localManifest, diagnostics);
        }

        string? parentDir = Path.GetDirectoryName(normalizedDirectoryPath);
        if (!string.IsNullOrWhiteSpace(parentDir))
        {
            string parentManifest = Path.Combine(parentDir, "manifest.json");
            if (File.Exists(parentManifest))
            {
                ValidateSingleAccompanyingManifest(parentManifest, diagnostics);
            }
        }

        return Array.AsReadOnly(diagnostics.ToArray());
    }

    private static void ValidateSingleAccompanyingManifest(string manifestPath, List<Diagnostic> diagnostics)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(manifestPath);
            using JsonDocument doc = JsonDocument.Parse(bytes);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                diagnostics.Add(CreateForgedManifestDiagnostic(manifestPath, "Accompanying manifest.json root must be a JSON object."));
                return;
            }

            string? schema = TryGetString(root, "schemaVersion");
            string? kind = TryGetString(root, "manifestKind");
            if (!string.Equals(schema, ManifestSchemaVersion, StringComparison.Ordinal) ||
                !string.Equals(kind, ManifestKind, StringComparison.Ordinal))
            {
                diagnostics.Add(CreateForgedManifestDiagnostic(
                    manifestPath,
                    $"Accompanying manifest.json schema/kind mismatch (got schema='{schema}', kind='{kind}'; expected '{ManifestSchemaVersion}' / '{ManifestKind}')."));
                return;
            }

            if (!root.TryGetProperty("upstream", out JsonElement upstream) || upstream.ValueKind != JsonValueKind.Object)
            {
                diagnostics.Add(CreateForgedManifestDiagnostic(manifestPath, "Accompanying manifest.json is missing required 'upstream' block."));
                return;
            }

            string? upstreamCommit = TryGetString(upstream, "commit");
            if (!string.Equals(upstreamCommit, PinnedUpstreamCommit, StringComparison.Ordinal))
            {
                diagnostics.Add(CreateForgedManifestDiagnostic(
                    manifestPath,
                    $"Accompanying manifest.json upstream commit '{upstreamCommit}' does not match pinned trusted commit '{PinnedUpstreamCommit}'."));
                return;
            }

            if (!root.TryGetProperty("files", out JsonElement filesElem) || filesElem.ValueKind != JsonValueKind.Array)
            {
                diagnostics.Add(CreateForgedManifestDiagnostic(manifestPath, "Accompanying manifest.json is missing required 'files' array."));
                return;
            }

            var byPath = new Dictionary<string, (long Bytes, string Sha256)>(StringComparer.Ordinal);
            foreach (JsonElement entry in filesElem.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string? path = TryGetString(entry, "path");
                string? sha = TryGetString(entry, "sha256");
                if (path is null || sha is null || !entry.TryGetProperty("bytes", out JsonElement bytesElem) || !bytesElem.TryGetInt64(out long len))
                {
                    continue;
                }

                byPath[path.Replace('\\', '/')] = (len, sha.Trim().ToLowerInvariant());
            }

            foreach (TrustedFrozenFileExpectation expected in RequiredFiles)
            {
                bool found = byPath.TryGetValue(expected.ManifestRelativePath, out (long Bytes, string Sha256) actual)
                    || byPath.TryGetValue(expected.FileName, out actual);

                if (!found)
                {
                    diagnostics.Add(CreateForgedManifestDiagnostic(
                        manifestPath,
                        $"Accompanying manifest.json omits trusted file '{expected.ManifestRelativePath}'."));
                    continue;
                }

                if (actual.Bytes != expected.ExpectedByteLength ||
                    !string.Equals(actual.Sha256, expected.ExpectedSha256Hex, StringComparison.Ordinal))
                {
                    diagnostics.Add(CreateForgedManifestDiagnostic(
                        manifestPath,
                        $"Accompanying manifest.json entry for '{expected.ManifestRelativePath}' contradicts the distribution trusted manifest (bytes={actual.Bytes} vs {expected.ExpectedByteLength}, sha256={actual.Sha256} vs {expected.ExpectedSha256Hex})."));
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(CreateForgedManifestDiagnostic(
                manifestPath,
                $"Accompanying manifest.json could not be parsed or read ({ex.Message}); untrusted manifest rejected."));
        }
    }

    private static string? TryGetString(JsonElement obj, string propertyName)
        => obj.TryGetProperty(propertyName, out JsonElement prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static Diagnostic CreateForgedManifestDiagnostic(string manifestPath, string reason)
        => Diagnostic.Create(
            ReferenceDataDiagnosticCodes.ForgedManifest,
            DiagnosticSeverity.Error,
            AnalysisStage.Storage,
            reason,
            caseId: OfficialDatasetId,
            entityId: Path.GetFileName(manifestPath));
}
