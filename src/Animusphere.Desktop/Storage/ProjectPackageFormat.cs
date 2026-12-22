using System.Text.RegularExpressions;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Storage;

/// <summary>
/// Fixed names and versions of the Animusphere project package (a ZIP container).
/// Layout: manifest.json (index, hashes, statuses), editor-draft.json, input.json (optional),
/// result.json (optional) and eigenvectors/point-NNNN.bin (little-endian IEEE-754 binary64).
/// </summary>
public static partial class ProjectPackageFormat
{
    public const string FileExtension = ".animusphere";
    public const string PackageSchemaVersion = ContractMetadata.ProjectPackageSchemaVersion;
    public const string PlateDraftPackageSchemaVersion = "1.1.0";
    public const string K2LoadingPackageSchemaVersion = "1.2.0";
    public const string K2AdaptivePackageSchemaVersion = "1.3.0";
    public const string CfsmAnnotationPackageSchemaVersion = "1.4.0";
    public const string OctagonPackageSchemaVersion = "1.5.0";
    public const string CfsmAnnotationEntry = "cfsm-manual-annotations.json";
    public const string UnitsLabel = "length=mm;force=N;stress=MPa;moment=N*mm";

    public const string ManifestEntry = "manifest.json";
    public const string EditorDraftEntry = "editor-draft.json";
    public const string InputEntry = "input.json";
    public const string ResultEntry = "result.json";
    public const string EigenvectorDirectory = "eigenvectors/";

    public const string EigenvectorElementType = "IEEE754-binary64";

    public const string EigenvectorLayout =
        "mode-major; mode k occupies elements [k*TotalDofCount, (k+1)*TotalDofCount) in DofMap global order";

    [GeneratedRegex(@"^eigenvectors/point-[0-9]{4,6}\.bin$", RegexOptions.CultureInvariant)]
    private static partial Regex EigenvectorEntryPattern();

    public static string EigenvectorEntryPath(int pointIndex) =>
        $"{EigenvectorDirectory}point-{pointIndex:D4}.bin";

    public static bool IsAllowedEntryName(string name) =>
        name is ManifestEntry or EditorDraftEntry or InputEntry or ResultEntry or CfsmAnnotationEntry ||
        EigenvectorEntryPattern().IsMatch(name);

    public static bool HasProjectExtension(string path) =>
        string.Equals(Path.GetExtension(path), FileExtension, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Hard caps applied before and while reading a package so a hostile file cannot exhaust memory or disk.</summary>
public sealed record ProjectPackageLimits
{
    public long MaxPackageFileBytes { get; init; } = 256L * 1024 * 1024;
    public int MaxEntryCount { get; init; } = 4096;
    public long MaxEntryUncompressedBytes { get; init; } = 128L * 1024 * 1024;
    public long MaxTotalUncompressedBytes { get; init; } = 512L * 1024 * 1024;

    /// <summary>Applied to entries above <see cref="CompressionRatioFloorBytes"/>.</summary>
    public double MaxCompressionRatio { get; init; } = 200.0;

    public long CompressionRatioFloorBytes { get; init; } = 1024L * 1024;
    public int MaxJsonDepth { get; init; } = 64;
    public int MaxPathChars { get; init; } = 260;
    public int MaxEntryNameChars { get; init; } = 120;
    public int MaxRecentFileBytes { get; init; } = 256 * 1024;
}

/// <summary>Stable machine codes (never localized). Message keys are <c>project.error.&lt;lowercase code&gt;</c>.</summary>
public static class StorageDiagnosticCodes
{
    public const string PathInvalid = "STORAGE_PATH_INVALID";
    public const string PathExtensionInvalid = "STORAGE_PATH_EXTENSION_INVALID";
    public const string PathDirectoryMissing = "STORAGE_PATH_DIRECTORY_MISSING";
    public const string FileNotFound = "STORAGE_FILE_NOT_FOUND";
    public const string FileTooLarge = "STORAGE_FILE_TOO_LARGE";
    public const string FileReadFailed = "STORAGE_FILE_READ_FAILED";
    public const string OverwriteNotConfirmed = "STORAGE_OVERWRITE_NOT_CONFIRMED";
    public const string PackageCorrupt = "STORAGE_PACKAGE_CORRUPT";
    public const string PackageUnknownVersion = "STORAGE_PACKAGE_UNKNOWN_VERSION";
    public const string PackageSchemaInvalid = "STORAGE_PACKAGE_SCHEMA_INVALID";
    public const string EntryMissing = "STORAGE_ENTRY_MISSING";
    public const string EntryUnexpected = "STORAGE_ENTRY_UNEXPECTED";
    public const string EntryNameInvalid = "STORAGE_ENTRY_NAME_INVALID";
    public const string EntryLimitExceeded = "STORAGE_ENTRY_LIMIT_EXCEEDED";
    public const string SizeLimitExceeded = "STORAGE_SIZE_LIMIT_EXCEEDED";
    public const string CompressionRatioExceeded = "STORAGE_COMPRESSION_RATIO_EXCEEDED";
    public const string EntryHashMismatch = "STORAGE_ENTRY_HASH_MISMATCH";
    public const string InputHashMismatch = "STORAGE_INPUT_HASH_MISMATCH";
    public const string EigenvectorMismatch = "STORAGE_EIGENVECTOR_MISMATCH";
    public const string ApprovalNotTrusted = "STORAGE_APPROVAL_NOT_TRUSTED";
    public const string ForgedApprovalRejected = "STORAGE_FORGED_APPROVAL_REJECTED";
    public const string TrustFlagStripped = "STORAGE_TRUST_FLAG_STRIPPED";
    public const string StaleResultReference = "STORAGE_STALE_RESULT_REFERENCE";
    public const string SelectionDropped = "STORAGE_SELECTION_DROPPED";
    public const string SyntheticResultLoaded = "STORAGE_SYNTHETIC_RESULT_LOADED";
    public const string InvalidSaveRequest = "STORAGE_INVALID_SAVE_REQUEST";
    public const string WriteFailed = "STORAGE_WRITE_FAILED";
    public const string VerifyFailed = "STORAGE_VERIFY_FAILED";
    public const string RecentListCorrupt = "STORAGE_RECENT_LIST_CORRUPT";
    public const string RecentListWriteFailed = "STORAGE_RECENT_LIST_WRITE_FAILED";
    public const string RecentEntryMissing = "STORAGE_RECENT_ENTRY_MISSING";
    public const string Cancelled = "STORAGE_CANCELLED";

    public static IReadOnlyList<string> All { get; } =
    [
        PathInvalid, PathExtensionInvalid, PathDirectoryMissing, FileNotFound, FileTooLarge, FileReadFailed,
        OverwriteNotConfirmed, PackageCorrupt, PackageUnknownVersion, PackageSchemaInvalid, EntryMissing,
        EntryUnexpected, EntryNameInvalid, EntryLimitExceeded, SizeLimitExceeded, CompressionRatioExceeded,
        EntryHashMismatch, InputHashMismatch, EigenvectorMismatch, ApprovalNotTrusted, ForgedApprovalRejected,
        TrustFlagStripped, StaleResultReference, SelectionDropped, SyntheticResultLoaded, InvalidSaveRequest,
        WriteFailed, VerifyFailed, RecentListCorrupt, RecentListWriteFailed, RecentEntryMissing, Cancelled
    ];
}
