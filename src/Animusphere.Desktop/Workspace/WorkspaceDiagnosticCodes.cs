namespace Animusphere.Desktop.Workspace;

/// <summary>
/// Stable, culture-independent diagnostic codes for desktop workspace management,
/// result/selection integrity, module availability, and locked FSM analysis boundaries.
/// </summary>
public static class WorkspaceDiagnosticCodes
{
    public const string AnalysisServiceLocked = "WORKSPACE_ANALYSIS_SERVICE_LOCKED";
    public const string AnalysisSettingsUnlockRejected = "WORKSPACE_ANALYSIS_SETTINGS_UNLOCK_REJECTED";
    public const string AnalysisReferenceUnlockRejected = "WORKSPACE_ANALYSIS_REFERENCE_UNLOCK_REJECTED";
    public const string StoredAutonomousResultRequiresRecompute = "WORKSPACE_STORED_AUTONOMOUS_RESULT_REQUIRES_RECOMPUTE";
    public const string AnalysisReopenApprovalStripped = "WORKSPACE_ANALYSIS_REOPEN_APPROVAL_STRIPPED";

    public const string ModuleUnavailable = "WORKSPACE_MODULE_UNAVAILABLE";
    public const string StoragePortUnavailable = "WORKSPACE_STORAGE_PORT_UNAVAILABLE";
    public const string ReferencePortUnavailable = "WORKSPACE_REFERENCE_PORT_UNAVAILABLE";

    public const string SelectionNoActiveResult = "WORKSPACE_SELECTION_NO_ACTIVE_RESULT";
    public const string SelectionResultStale = "WORKSPACE_SELECTION_RESULT_STALE";
    public const string SelectionCrossSourceMismatch = "WORKSPACE_SELECTION_CROSS_SOURCE_MISMATCH";
    public const string SelectionDatasetMismatch = "WORKSPACE_SELECTION_DATASET_MISMATCH";
    public const string SelectionModelMismatch = "WORKSPACE_SELECTION_MODEL_MISMATCH";
    public const string SelectionDigestMismatch = "WORKSPACE_SELECTION_DIGEST_MISMATCH";
    public const string SelectionProjectVersionMismatch = "WORKSPACE_SELECTION_PROJECT_VERSION_MISMATCH";
    public const string SelectionIndexOutOfRange = "WORKSPACE_SELECTION_INDEX_OUT_OF_RANGE";
    public const string SelectionMissingEigenvector = "WORKSPACE_SELECTION_MISSING_EIGENVECTOR";
    public const string SelectionSyntheticRequiresDevMode = "WORKSPACE_SELECTION_SYNTHETIC_DEV_MODE_REQUIRED";

    public const string AsyncResultStaleDiscarded = "WORKSPACE_ASYNC_RESULT_STALE_DISCARDED";
    public const string AsyncOperationCancelled = "WORKSPACE_ASYNC_OPERATION_CANCELLED";

    public const string DirtyTransitionCancelled = "WORKSPACE_DIRTY_TRANSITION_CANCELLED";
    public const string DirtySaveFailedPreserved = "WORKSPACE_DIRTY_SAVE_FAILED_PRESERVED";
    public const string TransitionFailedPreserved = "WORKSPACE_TRANSITION_FAILED_PRESERVED";
    public const string ReadOnlyReferenceEditBlocked = "WORKSPACE_READONLY_REFERENCE_EDIT_BLOCKED";
    public const string ReferenceNotLoaded = "WORKSPACE_REFERENCE_NOT_LOADED";

    public const string SettingsTamperedUnlockIgnored = "WORKSPACE_SETTINGS_TAMPERED_UNLOCK_IGNORED";
    public const string SettingsCorruptFallback = "WORKSPACE_SETTINGS_CORRUPT_FALLBACK";
    public const string SettingsSaveFailed = "WORKSPACE_SETTINGS_SAVE_FAILED";

    public const string CommandNotRegistered = "SHELL_COMMAND_NOT_REGISTERED";
    public const string CommandDisabled = "SHELL_COMMAND_DISABLED";
}
