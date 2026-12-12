using Animusphere.Desktop.Localization;

namespace Animusphere.Desktop.Modes.Localization;

/// <summary>
/// Typed localization keys owned exclusively by the ALPHA-M 3D buckling mode module (<c>modes.*</c>).
/// Every key obeys the <c>module.group.name</c> grammar enforced by <see cref="LocalizationKeys"/>.
/// </summary>
public static class ModesKeys
{
    public static class Header
    {
        public const string Title = "modes.header.title";
        public const string Subtitle = "modes.header.subtitle";
        public const string ResetView = "modes.header.reset_view";
        public const string PresetIsometric = "modes.header.preset_isometric";
        public const string PresetFront = "modes.header.preset_front";
        public const string PresetSide = "modes.header.preset_side";
        public const string PresetTop = "modes.header.preset_top";
        public const string PresetCloseEnd = "modes.header.preset_close_end";
    }

    public static class Section
    {
        public const string Provenance = "modes.section.provenance";
        public const string Display = "modes.section.display";
        public const string Colormap = "modes.section.colormap";
        public const string Animation = "modes.section.animation";
        public const string Export = "modes.section.export";
    }

    public static class Label
    {
        public const string SourceFormat = "modes.label.source_format";
        public const string DatasetModelFormat = "modes.label.dataset_model_format";
        public const string DigestFormat = "modes.label.digest_format";
        public const string SelectionFormat = "modes.label.selection_format";
        public const string LengthHalfWaveFormat = "modes.label.length_half_wave_format";
        public const string LengthPhysicalFormat = "modes.label.length_physical_format";
        public const string LoadFactorFormat = "modes.label.load_factor_format";
        public const string CriticalLoadFormat = "modes.label.critical_load_format";
        public const string CriticalLoadsSignedFormat = "modes.label.critical_loads_signed_format";
        public const string LoadPathFixedFormat = "modes.label.load_path_fixed_format";
        public const string LoadPathProportionalFormat = "modes.label.load_path_proportional_format";
        public const string StressFixedFormat = "modes.label.stress_fixed_format";
        public const string StressFixedNone = "modes.label.stress_fixed_none";
        public const string StressVariableFormat = "modes.label.stress_variable_format";
        public const string StressTotalCriticalFormat = "modes.label.stress_total_critical_format";
        public const string RunBindingFormat = "modes.label.run_binding_format";
        public const string EndConditionFormat = "modes.label.end_condition_format";
        public const string TermsFormat = "modes.label.terms_format";
        public const string UnitsFormat = "modes.label.units_format";
        public const string ClusterUnknown = "modes.label.cluster_unknown";
        public const string ClusterKnownFormat = "modes.label.cluster_known_format";
        public const string ClassificationFormat = "modes.label.classification_format";
        public const string DesignLockNotice = "modes.label.design_lock_notice";
        public const string MeshSummaryFormat = "modes.label.mesh_summary_format";

        public const string SamplingDensity = "modes.label.sampling_density";
        public const string ReverseEndDisplay = "modes.label.reverse_end_display";
        public const string DisplayMode = "modes.label.display_mode";
        public const string ShowNodes = "modes.label.show_nodes";
        public const string ShowUndeformed = "modes.label.show_undeformed";
        public const string DeformationScale = "modes.label.deformation_scale";
        public const string ModeSignPos = "modes.label.mode_sign_pos";
        public const string ModeSignNeg = "modes.label.mode_sign_neg";
        public const string ToggleSignToNeg = "modes.label.toggle_sign_to_neg";
        public const string ToggleSignToPos = "modes.label.toggle_sign_to_pos";

        public const string Colormap = "modes.label.colormap";
        public const string Component = "modes.label.component";
        public const string Projection = "modes.label.projection";
        public const string ShowTriad = "modes.label.show_triad";
        public const string ShowAxes = "modes.label.show_axes";
        public const string ShowSlice = "modes.label.show_slice";
        public const string SlicePosition = "modes.label.slice_position";
        public const string SliceRatioFormat = "modes.label.slice_ratio_format";

        public const string AnimPlay = "modes.label.anim_play";
        public const string AnimPause = "modes.label.anim_pause";
        public const string AnimSpeed = "modes.label.anim_speed";
        public const string AnimStatic = "modes.label.anim_static";
        public const string AnimPhaseFormat = "modes.label.anim_phase_format";

        public const string ExportViewportPng = "modes.label.export_viewport_png";
        public const string ExportPanelPng = "modes.label.export_panel_png";
        public const string ExportReady = "modes.label.export_ready";
        public const string ExportViewportSuccessFormat = "modes.label.export_viewport_success_format";
        public const string ExportPanelSuccessFormat = "modes.label.export_panel_success_format";
        public const string InteractionHint = "modes.label.interaction_hint";
    }

    public static class Legend
    {
        public const string Magnitude = "modes.legend.magnitude";
        public const string Ux = "modes.legend.ux";
        public const string Uy = "modes.legend.uy";
        public const string Uz = "modes.legend.uz";
        public const string RelativeNote = "modes.legend.relative_note";
    }

    public static class Option
    {
        public const string DensityStandard = "modes.option.density_standard";
        public const string DensityFine = "modes.option.density_fine";
        public const string DensityHigh = "modes.option.density_high";

        public const string SurfaceStrip = "modes.option.surface_strip";
        public const string SurfaceFine = "modes.option.surface_fine";
        public const string SurfaceSolid = "modes.option.surface_solid";
        public const string SurfaceWireframe = "modes.option.surface_wireframe";

        public const string ColormapTurbo = "modes.option.colormap_turbo";
        public const string ColormapViridis = "modes.option.colormap_viridis";
        public const string ColormapCoolwarm = "modes.option.colormap_coolwarm";

        public const string ComponentMagnitude = "modes.option.component_magnitude";
        public const string ComponentUx = "modes.option.component_ux";
        public const string ComponentUy = "modes.option.component_uy";
        public const string ComponentUz = "modes.option.component_uz";

        public const string ProjectionPerspective = "modes.option.projection_perspective";
        public const string ProjectionOrthographic = "modes.option.projection_orthographic";
    }

    public static class Source
    {
        public const string None = "modes.source.none";
        public const string FrozenMatlab = "modes.source.frozen_matlab";
        public const string ExternalImport = "modes.source.external_import";
        public const string ExternalFrozenFormat = "modes.source.external_frozen_format";
        public const string SyntheticDev = "modes.source.synthetic_dev";
        public const string Autonomous = "modes.source.autonomous";
        public const string InternalMatlab = "modes.source.internal_matlab";
    }

    public static class EndCondition
    {
        public const string SimplySupported = "modes.end_condition.ss";
        public const string ClampedClamped = "modes.end_condition.cc";
        public const string SimplySupportedClamped = "modes.end_condition.sc";
        public const string SimplySupportedClampedReversed = "modes.end_condition.cs_reversed";
    }

    public static class Classification
    {
        public const string NotRun = "modes.classification.not_run";
        public const string Unclassified = "modes.classification.unclassified";
        public const string Classified = "modes.classification.classified";
        public const string Mixed = "modes.classification.mixed";
        public const string NotApplicable = "modes.classification.not_applicable";
        public const string Failed = "modes.classification.failed";
        public const string BannerBadgeFormat = "modes.classification.banner_badge_format";
    }

    public static class Status
    {
        public const string ClearedTitle = "modes.status.cleared_title";
        public const string ClearedNoFallbackNote = "modes.status.cleared_no_fallback_note";
        public const string CodeLineFormat = "modes.status.code_line_format";
        public const string DetailLineFormat = "modes.status.detail_line_format";
        public const string TelemetryIdle = "modes.status.telemetry_idle";
        public const string TelemetryFormat = "modes.status.telemetry_format";
        public const string PickIdle = "modes.status.pick_idle";
        public const string PickFormat = "modes.status.pick_format";
        public const string OverlayTitleFormat = "modes.status.overlay_title_format";
        public const string OverlayMetricsFormat = "modes.status.overlay_metrics_format";
        public const string PngBannerLine1Format = "modes.status.png_banner_line1_format";
        public const string PngBannerLine2Format = "modes.status.png_banner_line2_format";
        public const string StaleDiscardedFormat = "modes.status.stale_discarded_format";
    }

    public static class Cfsm
    {
        public const string SectionComputed = "modes.cfsm.section_computed";
        public const string SectionManual = "modes.cfsm.section_manual";
        public const string SolverBoundaryNotice = "modes.cfsm.solver_boundary_notice";
        public const string ComputedDisclaimer = "modes.cfsm.computed_disclaimer";
        public const string NoSelectionNotice = "modes.cfsm.no_selection_notice";
        public const string SelectionKeyFormat = "modes.cfsm.selection_key_format";
        public const string StatusServiceUnavailable = "modes.cfsm.status_service_unavailable";
        public const string ServiceUnavailableDetail = "modes.cfsm.service_unavailable_detail";
        public const string StatusLoading = "modes.cfsm.status_loading";
        public const string StatusAvailable = "modes.cfsm.status_available";
        public const string StatusUnclassified = "modes.cfsm.status_unclassified";
        public const string StatusNotSupported = "modes.cfsm.status_not_supported";
        public const string Rounded = "modes.cfsm.rounded";
        public const string StatusRejected = "modes.cfsm.status_rejected";
        public const string StatusFailed = "modes.cfsm.status_failed";
        public const string ClusterScopeFormat = "modes.cfsm.cluster_scope_format";
        public const string SimpleRootScopeFormat = "modes.cfsm.simple_root_scope_format";
        public const string ClusterNoComponentNotice = "modes.cfsm.cluster_no_component_notice";
        public const string ClusterMembersHeading = "modes.cfsm.cluster_members_heading";
        public const string ShapeSourceLabel = "modes.cfsm.shape_source_label";
        public const string ShapeSourceFullMode = "modes.cfsm.shape_source_full_mode";
        public const string ShapeSourceComponentFormat = "modes.cfsm.shape_source_component_format";
        public const string ShapeSourceAbsentNote = "modes.cfsm.shape_source_absent_note";
        public const string OverlayComponentFormat = "modes.cfsm.overlay_component_format";
        public const string ComponentAvailableShort = "modes.cfsm.component_available_short";
        public const string ComponentAbsentShort = "modes.cfsm.component_absent_short";
        public const string ClusterComponentForbiddenShort = "modes.cfsm.cluster_component_forbidden_short";
        public const string GroupLocal = "modes.cfsm.group_local";
        public const string GroupDistortional = "modes.cfsm.group_distortional";
        public const string GroupGlobal = "modes.cfsm.group_global";
        public const string GroupOther = "modes.cfsm.group_other";
        public const string OtherSubspaceNote = "modes.cfsm.other_subspace_note";
        public const string BasisRankFormat = "modes.cfsm.basis_rank_format";
        public const string ContributionsHeading = "modes.cfsm.contributions_heading";
        public const string ProjectionHeading = "modes.cfsm.projection_heading";
        public const string ProjectionMetricFormat = "modes.cfsm.projection_metric_format";
        public const string ProjectionReferenceFormat = "modes.cfsm.projection_reference_format";
        public const string ResidualFormat = "modes.cfsm.residual_format";
        public const string SubspaceAngleFormat = "modes.cfsm.subspace_angle_format";
        public const string SubspaceAngleAbsent = "modes.cfsm.subspace_angle_absent";
        public const string ReliabilityReasonFormat = "modes.cfsm.reliability_reason_format";
        public const string DiagnosticsHeading = "modes.cfsm.diagnostics_heading";
        public const string ReadFailedFormat = "modes.cfsm.read_failed_format";
        public const string RejectedKeyMismatchFormat = "modes.cfsm.rejected_key_mismatch_format";
        public const string RejectedLengthMismatchFormat = "modes.cfsm.rejected_length_mismatch_format";
        public const string RejectedModeMismatchFormat = "modes.cfsm.rejected_mode_mismatch_format";
        public const string RejectedMissingContributions = "modes.cfsm.rejected_missing_contributions";
        public const string RejectedUnexpectedContributions = "modes.cfsm.rejected_unexpected_contributions";
        public const string RejectedClusterMismatchFormat = "modes.cfsm.rejected_cluster_mismatch_format";
        public const string RejectedInvalidNumbers = "modes.cfsm.rejected_invalid_numbers";
        public const string ManualDisclaimer = "modes.cfsm.manual_disclaimer";
        public const string ManualDefaultUnclassified = "modes.cfsm.manual_default_unclassified";
        public const string ManualSavedJudgmentFormat = "modes.cfsm.manual_saved_judgment_format";
        public const string ManualSavedReasonFormat = "modes.cfsm.manual_saved_reason_format";
        public const string ManualSavedTimestampFormat = "modes.cfsm.manual_saved_timestamp_format";
        public const string ManualJudgmentLabel = "modes.cfsm.manual_judgment_label";
        public const string ManualReasonLabel = "modes.cfsm.manual_reason_label";
        public const string ManualReasonWatermark = "modes.cfsm.manual_reason_watermark";
        public const string ManualReasonRequiredHint = "modes.cfsm.manual_reason_required_hint";
        public const string ManualSaveButton = "modes.cfsm.manual_save_button";
        public const string ManualSaveSucceededFormat = "modes.cfsm.manual_save_succeeded_format";
        public const string ManualSaveFailedFormat = "modes.cfsm.manual_save_failed_format";
        public const string ManualSaveStaleRejected = "modes.cfsm.manual_save_stale_rejected";
        public const string ManualJudgmentUnclassified = "modes.cfsm.manual_judgment_unclassified";
        public const string ManualJudgmentLocal = "modes.cfsm.manual_judgment_local";
        public const string ManualJudgmentDistortional = "modes.cfsm.manual_judgment_distortional";
        public const string ManualJudgmentGlobal = "modes.cfsm.manual_judgment_global";
        public const string ManualJudgmentMixed = "modes.cfsm.manual_judgment_mixed";
        public const string ManualJudgmentOther = "modes.cfsm.manual_judgment_other";
    }

    public static string ErrorKeyFor(string code) => LocalizationKeys.ForErrorCode(LocalizationModules.Modes, code);
}
