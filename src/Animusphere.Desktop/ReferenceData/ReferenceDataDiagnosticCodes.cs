namespace Animusphere.Desktop.ReferenceData;

/// <summary>
/// Stable, culture-independent diagnostic and error codes emitted by ALPHA-REF.
/// Every error code maps deterministically to a bilingual key in <see cref="ReferenceDataCatalog"/>
/// via <c>LocalizationKeys.ForErrorCode(LocalizationModules.Reference, code)</c>.
/// </summary>
public static class ReferenceDataDiagnosticCodes
{
    public const string DirectoryNotFound = "REF_DIRECTORY_NOT_FOUND";
    public const string UnsupportedFormat = "REF_UNSUPPORTED_FORMAT";
    public const string MissingRequiredFile = "REF_MISSING_REQUIRED_FILE";
    public const string FileIoFailed = "REF_FILE_IO_FAILED";
    public const string TrustedByteLengthMismatch = "REF_TRUSTED_BYTE_LENGTH_MISMATCH";
    public const string TrustedSha256Mismatch = "REF_TRUSTED_SHA256_MISMATCH";
    public const string ForgedManifest = "REF_FORGED_MANIFEST";
    public const string InvalidJson = "REF_INVALID_JSON";
    public const string InvalidModelMetadata = "REF_INVALID_MODEL_METADATA";
    public const string InvalidUnits = "REF_INVALID_UNITS";
    public const string InvalidMaterial = "REF_INVALID_MATERIAL";
    public const string InvalidDimensions = "REF_INVALID_DIMENSIONS";
    public const string InvalidDofLayout = "REF_INVALID_DOF_LAYOUT";
    public const string NonFiniteValue = "REF_NON_FINITE_VALUE";
    public const string ZeroOrInvalidEigenvector = "REF_ZERO_OR_INVALID_EIGENVECTOR";
    public const string UnverifiedDescriptor = "REF_UNVERIFIED_DESCRIPTOR";
    public const string ClusterIdentityUnavailable = "REF_CLUSTER_IDENTITY_UNAVAILABLE";
    public const string ImportCancelled = "REF_IMPORT_CANCELLED";

    public static IReadOnlyList<string> AllErrorCodes { get; } = Array.AsReadOnly([
        DirectoryNotFound,
        UnsupportedFormat,
        MissingRequiredFile,
        FileIoFailed,
        TrustedByteLengthMismatch,
        TrustedSha256Mismatch,
        ForgedManifest,
        InvalidJson,
        InvalidModelMetadata,
        InvalidUnits,
        InvalidMaterial,
        InvalidDimensions,
        InvalidDofLayout,
        NonFiniteValue,
        ZeroOrInvalidEigenvector,
        UnverifiedDescriptor,
        ClusterIdentityUnavailable,
        ImportCancelled
    ]);

    public const string UnclassifiedReferenceNotice =
        "Unclassified (read-only official_batchcufsm5 frozen MATLAB reference; not an autonomous Animusphere solve and not eligible for design-code input).";

    public const string ClusterLimitationNotice =
        "Original frozen official_batchcufsm5 archive does not store cluster/basis metadata (ClusterOrBasisId is explicitly null); only stored eigenvector columns are shown, and adjacent length indices do not imply the same physical branch.";
}
