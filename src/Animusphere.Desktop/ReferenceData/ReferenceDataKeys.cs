using Animusphere.Desktop.Localization;

namespace Animusphere.Desktop.ReferenceData;

/// <summary>
/// Stable localization key constants owned by ALPHA-REF under the <c>ref</c> module prefix.
/// </summary>
public static class ReferenceDataKeys
{
    public const string UiTitle = "ref.ui.title";
    public const string UiSubtitle = "ref.ui.subtitle";
    public const string UiStatusAvailable = "ref.ui.status_available";
    public const string UiTrustedManifestHeader = "ref.ui.trusted_manifest_header";
    public const string UiFormatNotice = "ref.ui.format_notice";
    public const string UiDirectoryLabel = "ref.ui.directory_label";
    public const string UiDirectoryPlaceholder = "ref.ui.directory_placeholder";
    public const string UiButtonImport = "ref.ui.button_import";
    public const string UiButtonLoadBundled = "ref.ui.button_load_bundled";
    public const string UiButtonReload = "ref.ui.button_reload";
    public const string UiButtonCopyEditable = "ref.ui.button_copy_editable";
    public const string UiProvenanceHeader = "ref.ui.provenance_header";
    public const string UiNoReferenceLoaded = "ref.ui.no_reference_loaded";
    public const string UiModelUnitsHeader = "ref.ui.model_units_header";
    public const string UiDigestsHeader = "ref.ui.digests_header";
    public const string UiEigenpairHeader = "ref.ui.eigenpair_header";
    public const string UiQuickStationsLabel = "ref.ui.quick_stations_label";
    public const string UiModeLabel = "ref.ui.mode_label";
    public const string UiSelectPairButton = "ref.ui.select_pair_button";
    public const string UiNoSelection = "ref.ui.no_selection";
    public const string UiDiagnosticsHeader = "ref.ui.diagnostics_header";
    public const string UiNoDiagnostics = "ref.ui.no_diagnostics";

    public const string UiTrustedDatasetFormat = "ref.ui.trusted_dataset_format";
    public const string UiTrustedUpstreamFormat = "ref.ui.trusted_upstream_format";
    public const string UiTrustedCompositeDigestFormat = "ref.ui.trusted_composite_digest_format";
    public const string UiProvenanceSourceFormat = "ref.ui.provenance_source_format";
    public const string UiProvenanceChannelFormat = "ref.ui.provenance_channel_format";
    public const string UiProvenanceClassificationFormat = "ref.ui.provenance_classification_format";
    public const string UiProvenanceIsolationNotice = "ref.ui.provenance_isolation_notice";
    public const string UiModelGeometryFormat = "ref.ui.model_geometry_format";
    public const string UiModelMaterialFormat = "ref.ui.model_material_format";
    public const string UiModelStressFormat = "ref.ui.model_stress_format";
    public const string UiModelTensorFormat = "ref.ui.model_tensor_format";
    public const string UiModelHalfWaveDisclaimer = "ref.ui.model_half_wave_disclaimer";
    public const string UiSelectedPairFormat = "ref.ui.selected_pair_format";
    public const string UiSelectedVectorStatsFormat = "ref.ui.selected_vector_stats_format";
    public const string UiClusterLimitationNote = "ref.ui.cluster_limitation_note";
    public const string UiImportSucceededFormat = "ref.ui.import_succeeded_format";
    public const string UiImportRejectedFormat = "ref.ui.import_rejected_format";

    public static string ForErrorCode(string errorCode)
        => LocalizationKeys.ForErrorCode(LocalizationModules.Reference, errorCode);
}
