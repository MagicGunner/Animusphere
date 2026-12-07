namespace Animusphere.Desktop.Modes;

/// <summary>
/// Stable, culture-independent diagnostic codes for the ALPHA-M 3D buckling mode module.
/// Machine codes are never localized; UI messages resolve via <c>LocalizationKeys.ForErrorCode("modes", code)</c>.
/// </summary>
public static class ModesDiagnosticCodes
{
    public const string NoActiveResult = "MODES_NO_ACTIVE_RESULT";
    public const string NoSelection = "MODES_NO_SELECTION";
    public const string ResultStale = "MODES_RESULT_STALE";
    public const string SyntheticDevModeRequired = "MODES_SYNTHETIC_DEV_MODE_REQUIRED";
    public const string CrossSourceMismatch = "MODES_CROSS_SOURCE_MISMATCH";
    public const string SelectionIndexOutOfRange = "MODES_SELECTION_INDEX_OUT_OF_RANGE";
    public const string MissingEigenvector = "MODES_MISSING_EIGENVECTOR";
    public const string InvalidEigenvector = "MODES_INVALID_EIGENVECTOR";
    public const string ReferencePortUnavailable = "MODES_REFERENCE_PORT_UNAVAILABLE";
    public const string SamplingFailed = "MODES_SAMPLING_FAILED";
    public const string ExportNoScene = "MODES_EXPORT_NO_SCENE";
    public const string ExportFailed = "MODES_EXPORT_FAILED";

    public static IReadOnlyList<string> AllCodes { get; } =
    [
        NoActiveResult,
        NoSelection,
        ResultStale,
        SyntheticDevModeRequired,
        CrossSourceMismatch,
        SelectionIndexOutOfRange,
        MissingEigenvector,
        InvalidEigenvector,
        ReferencePortUnavailable,
        SamplingFailed,
        ExportNoScene,
        ExportFailed
    ];
}
