using Animusphere.Desktop.Localization;

namespace Animusphere.Desktop.Editor;

/// <summary>Localization keys owned by the input editor (prefix <c>editor.</c>).</summary>
public static class EditorKeys
{
    public const string ViewTitle = "editor.view.title";
    public const string ViewContractSchema = "editor.view.contract_schema";
    public const string ViewSectionPreviewTitle = "editor.view.section_preview_title";

    public const string CaseHeading = "editor.case.heading";
    public const string CaseId = "editor.case.case_id";
    public const string CaseOrigin = "editor.case.case_origin";
    public const string CaseInputSource = "editor.case.input_source";
    public const string CaseFreeze = "editor.case.freeze";
    public const string CaseRunSingle = "editor.case.run_single";
    public const string CaseRunBatch = "editor.case.run_batch";
    public const string CaseClearResult = "editor.case.clear_result";

    public const string NoticeSolverLock = "editor.notice.solver_lock";
    public const string NoticeA01Lock = "editor.notice.a01_lock";
    public const string NoticePresetOnly = "editor.notice.preset_only";
    public const string NoticeSt170 = "editor.notice.st170_assumption";
    public const string NoticeHalfWavelength = "editor.notice.half_wavelength_separation";
    public const string NoticePhysicalMember = "editor.notice.physical_member_separation";
    public const string NoticeMaterialModel = "editor.notice.material_model_locked";
    public const string NoticeSignConvention = "editor.notice.sign_convention";
    public const string NoticeMeshConvergence = "editor.notice.mesh_convergence";

    public const string MaterialHeading = "editor.material.heading";
    public const string MaterialResetDefault = "editor.material.reset_default";
    public const string MaterialId = "editor.material.material_id";
    public const string MaterialModulusUnit = "editor.material.modulus_unit";
    public const string MaterialName = "editor.material.material_name";
    public const string MaterialYoungsModulus = "editor.material.youngs_modulus";
    public const string MaterialPoisson = "editor.material.poisson";
    public const string MaterialExplicitGCheck = "editor.material.explicit_g_check";
    public const string MaterialExplicitG = "editor.material.explicit_g";

    public const string SectionRoundedSquareTube = "editor.section.rounded_square_tube";
    public const string SectionRectangularTube = "editor.section.rectangular_tube";
    public const string OctagonRegular = "editor.octagon.regular";
    public const string OctagonChamfered = "editor.octagon.chamfered";
    public const string OctagonAcrossFlats = "editor.octagon.acrossflats";
    public const string OctagonRadius = "editor.octagon.radius";
    public const string OctagonHorizontal = "editor.octagon.horizontal";
    public const string OctagonVertical = "editor.octagon.vertical";
    public const string OctagonLink = "editor.octagon.link";
    public const string OctagonRotation = "editor.octagon.rotation";
    public const string OctagonFlat = "editor.octagon.flat";
    public const string OctagonVertex = "editor.octagon.vertex";
    public const string OctagonGuide = "editor.octagon.guide";
    public const string OctagonAxes = "editor.octagon.axes";
    public const string OctagonArea = "editor.octagon.area";
    public const string OctagonFlatRegion = "editor.octagon.flatregion";
    public const string OctagonArcRegion = "editor.octagon.arcregion";
    public const string SectionHeading = "editor.section.heading";
    public const string SectionPresetType = "editor.section.preset_type";
    public const string SectionLengthUnit = "editor.section.length_unit";
    public const string SectionId = "editor.section.section_id";
    public const string SectionName = "editor.section.section_name";
    public const string SectionThickness = "editor.section.thickness";
    public const string SectionLipLength = "editor.section.lip_length";
    public const string SectionCornerRadius = "editor.section.corner_radius";
    public const string SectionCornerBasis = "editor.section.corner_basis";
    public const string SectionStraightSubdivisions = "editor.section.straight_subdivisions";
    public const string SectionCornerSubdivisions = "editor.section.corner_subdivisions";
    public const string SectionSt170Index = "editor.section.st170_index";
    public const string SectionSt170Apply = "editor.section.st170_apply";
    public const string SectionMeshCoarse = "editor.section.mesh_coarse";
    public const string SectionMeshStandard = "editor.section.mesh_standard";
    public const string SectionMeshFine = "editor.section.mesh_fine";

    public const string LoadingHeading = "editor.loading.heading";
    public const string LoadingInputMode = "editor.loading.input_mode";
    public const string LoadingId = "editor.loading.loading_id";
    public const string LoadingSource = "editor.loading.loading_source";
    public const string LoadingForceUnit = "editor.loading.force_unit";
    public const string LoadingMomentUnit = "editor.loading.moment_unit";
    public const string LoadingAxialForce = "editor.loading.axial_force";
    public const string LoadingMomentAxis = "editor.loading.moment_axis";
    public const string LoadingMomentAxisValue = "editor.loading.moment_axis_value";
    public const string LoadingMomentMx = "editor.loading.moment_mx";
    public const string LoadingMomentMz = "editor.loading.moment_mz";
    public const string LoadingApplyAdr06 = "editor.loading.apply_adr06";
    public const string LoadingUniformFill = "editor.loading.uniform_fill";
    public const string LoadingApplyUniform = "editor.loading.apply_uniform";
    public const string LoadingNode = "editor.loading.node";

    public const string AnalysisHeading = "editor.analysis.heading";
    public const string AnalysisEntryMode = "editor.analysis.entry_mode";
    public const string AnalysisActiveLengthKind = "editor.analysis.active_length_kind";
    public const string AnalysisSignatureHeading = "editor.analysis.signature_heading";
    public const string AnalysisMemberHeading = "editor.analysis.member_heading";
    public const string AnalysisHalfWavelengthUnit = "editor.analysis.half_wavelength_unit";
    public const string AnalysisEndCondition = "editor.analysis.end_condition";
    public const string AnalysisLongitudinalTerms = "editor.analysis.longitudinal_terms";
    public const string AnalysisHalfWavelengths = "editor.analysis.half_wavelengths";
    public const string AnalysisLogSweep = "editor.analysis.log_sweep";
    public const string AnalysisLogSweepStart = "editor.analysis.log_sweep_start";
    public const string AnalysisLogSweepEnd = "editor.analysis.log_sweep_end";
    public const string AnalysisLogSweepPoints = "editor.analysis.log_sweep_points";
    public const string AnalysisGenerateLogSweep = "editor.analysis.generate_log_sweep";
    public const string AnalysisHalfWavelengthMeaning = "editor.analysis.half_wavelength_meaning";
    public const string AnalysisUnappliedLogSweepFormat = "editor.analysis.unapplied_log_sweep_format";
    public const string AnalysisActiveSweepListFormat = "editor.analysis.active_sweep_list_format";
    public const string AnalysisActiveSweepKindLog = "editor.analysis.active_sweep_kind_log";
    public const string AnalysisActiveSweepKindExplicit = "editor.analysis.active_sweep_kind_explicit";
    public const string AnalysisMemberLengthUnit = "editor.analysis.member_length_unit";
    public const string AnalysisMemberLength = "editor.analysis.member_length";
    public const string AnalysisLongitudinalTermsM = "editor.analysis.longitudinal_terms_m";
    public const string AnalysisSortTerms = "editor.analysis.sort_terms";
    public const string AnalysisRequestedModes = "editor.analysis.requested_modes";
    public const string AnalysisClusterCompletion = "editor.analysis.cluster_completion";
    public const string AnalysisTolerances = "editor.analysis.tolerances";

    public const string DiagnosticsHeading = "editor.diagnostics.heading";

    public const string StatusInputValid = "editor.status.input_valid";
    public const string StatusInputInvalid = "editor.status.input_invalid";
    public const string StatusMatrixUnavailable = "editor.status.matrix_unavailable";
    public const string StatusMatrixEstimate = "editor.status.matrix_estimate";
    public const string StatusNoFrozenSnapshot = "editor.status.no_frozen_snapshot";
    public const string StatusFrozenSnapshot = "editor.status.frozen_snapshot";

    public const string PreviewNeedsFreeze = "editor.preview.needs_freeze";
    public const string PreviewPropsUnavailable = "editor.preview.props_unavailable";
    public const string PreviewPropsSummary = "editor.preview.props_summary";
    public const string PreviewStressUnavailable = "editor.preview.stress_unavailable";
    public const string PreviewStressSummary = "editor.preview.stress_summary";

    public const string ResultStateNone = "editor.result.state_none";
    public const string ResultStateCurrent = "editor.result.state_current";
    public const string ResultStateStale = "editor.result.state_stale";
    public const string ResultStateUnknown = "editor.result.state_unknown";
    public const string ResultSummaryNone = "editor.result.summary_none";
    public const string ResultSummaryCurrent = "editor.result.summary_current";
    public const string ResultSummaryStale = "editor.result.summary_stale";

    public const string MaterialGUnavailable = "editor.material.g_unavailable";
    public const string MaterialGDerivedTag = "editor.material.g_derived_tag";
    public const string MaterialGExplicitTag = "editor.material.g_explicit_tag";
    public const string MaterialGSummary = "editor.material.g_summary";
    public const string MaterialCanonicalInvalid = "editor.material.canonical_invalid";
    public const string MaterialCanonicalSummary = "editor.material.canonical_summary";

    public const string SectionDimOuterDepthH = "editor.section.dim_outer_depth_h";
    public const string SectionDimOuterHeightH = "editor.section.dim_outer_height_h";
    public const string SectionDimOuterSideB = "editor.section.dim_outer_side_b";
    public const string SectionDimOuterFlangeB = "editor.section.dim_outer_flange_b";
    public const string SectionDimOuterWidthB = "editor.section.dim_outer_width_b";
    public const string SectionMeshUnavailable = "editor.section.mesh_unavailable";
    public const string SectionMeshSummary = "editor.section.mesh_summary";

    public const string LoadingCanonicalInvalid = "editor.loading.canonical_invalid";
    public const string LoadingCanonicalCentroidal = "editor.loading.canonical_centroidal";
    public const string LoadingCanonicalNodal = "editor.loading.canonical_nodal";

    public const string AnalysisSigLockedEnd = "editor.analysis.sig_locked_end";
    public const string AnalysisSigLockedTerms = "editor.analysis.sig_locked_terms";
    public const string AnalysisBcNoteSs = "editor.analysis.bc_note_ss";
    public const string AnalysisBcNoteCc = "editor.analysis.bc_note_cc";
    public const string AnalysisBcNoteSc = "editor.analysis.bc_note_sc";
    public const string AnalysisBcNoteUnsupported = "editor.analysis.bc_note_unsupported";
    public const string AnalysisCanonicalInvalid = "editor.analysis.canonical_invalid";
    public const string AnalysisCanonicalSignature = "editor.analysis.canonical_signature";
    public const string AnalysisCanonicalMember = "editor.analysis.canonical_member";

    // K1-UI Section Editor & Interactive Canvas
    public const string K1ModeOpenPreset = "editor.k1.mode_open_preset";
    public const string K1ModeClosedPreset = "editor.k1.mode_closed_preset";
    public const string K1ModeCustom = "editor.k1.mode_custom";
    public const string K1CopyPresetToCustom = "editor.k1.copy_preset_to_custom";

    public const string K1ProjectBarLabel = "editor.k1.project_bar_label";
    public const string K1ProjectNew = "editor.k1.project_new";
    public const string K1ProjectOpen = "editor.k1.project_open";
    public const string K1ProjectSave = "editor.k1.project_save";
    public const string K1ProjectSaveAs = "editor.k1.project_save_as";
    public const string K1PersistencePresetNote = "editor.k1.persistence_preset_note";
    public const string K1PersistenceCustomNote = "editor.k1.persistence_custom_note";

    public const string K1TabGeometry = "editor.k1.tab_geometry";
    public const string K1TabMaterialLoad = "editor.k1.tab_material_load";
    public const string K1TabBoundaryCase = "editor.k1.tab_boundary_case";
    public const string K1TabNodes = "editor.k1.tab_nodes";
    public const string K1TabStrips = "editor.k1.tab_strips";
    public const string K1TabQualityDiag = "editor.k1.tab_quality_diag";

    public const string K1ToolSelect = "editor.k1.tool_select";
    public const string K1ToolAddNode = "editor.k1.tool_add_node";
    public const string K1ToolAddStrip = "editor.k1.tool_add_strip";
    public const string K1ToolDelete = "editor.k1.tool_delete";
    public const string K1CanvasFit = "editor.k1.canvas_fit";
    public const string K1ShowNodeIds = "editor.k1.show_node_ids";
    public const string K1ShowStripIds = "editor.k1.show_strip_ids";
    public const string K1ShowThickness = "editor.k1.show_thickness";
    public const string K1ShowGrid = "editor.k1.show_grid";
    public const string K1ShowCentroidDims = "editor.k1.show_centroid_dims";
    public const string K1ShowRestraints = "editor.k1.show_restraints";
    public const string MeshEditMode = "editor.mesh.edit_mode";
    public const string MeshUndo = "editor.mesh.undo";
    public const string MeshRedo = "editor.mesh.redo";
    public const string MeshRestore = "editor.mesh.restore";
    public const string MeshEditHint = "editor.mesh.edit_hint";
    public const string MeshBudget = "editor.mesh.budget";
    public const string MeshChoice = "editor.mesh.choice";
    public const string MeshSuggestion = "editor.mesh.suggestion";
    public const string MeshNoChoice = "editor.mesh.no_choice";
    public const string MeshCustomLimit = "editor.mesh.custom_limit";
    public const string MeshInvalidTerms = "editor.mesh.invalid_terms";
    public const string MeshMemberScope = "editor.mesh.member_scope";
    public const string MeshOverBudget = "editor.mesh.over_budget";
    public const string MeshDefaultOverBudget = "editor.mesh.default_over_budget";
    public const string MeshMinimum = "editor.mesh.minimum";
    public const string MeshMaximum = "editor.mesh.maximum";
    public const string MeshRegionSegments = "editor.mesh.region_segments";
    public const string MeshRegionChords = "editor.mesh.region_chords";
    public const string MeshCustomPlate = "editor.mesh.custom_plate";
    public const string MeshRegionFlatTop = "editor.mesh.region.flat_top";
    public const string MeshRegionFlatBottom = "editor.mesh.region.flat_bottom";
    public const string MeshRegionFlatLeft = "editor.mesh.region.flat_left";
    public const string MeshRegionFlatRight = "editor.mesh.region.flat_right";
    public const string MeshRegionCornerTopLeft = "editor.mesh.region.corner_top_left";
    public const string MeshRegionCornerTopRight = "editor.mesh.region.corner_top_right";
    public const string MeshRegionCornerBottomLeft = "editor.mesh.region.corner_bottom_left";
    public const string MeshRegionCornerBottomRight = "editor.mesh.region.corner_bottom_right";
    public const string MeshRegionWeb = "editor.mesh.region.web";
    public const string MeshRegionFlangeTop = "editor.mesh.region.flange_top";
    public const string MeshRegionFlangeBottom = "editor.mesh.region.flange_bottom";
    public const string MeshRegionLipTop = "editor.mesh.region.lip_top";
    public const string MeshRegionLipBottom = "editor.mesh.region.lip_bottom";
    public const string MeshRegionCornerTopWeb = "editor.mesh.region.corner_top_web";
    public const string MeshRegionCornerBottomWeb = "editor.mesh.region.corner_bottom_web";
    public const string MeshRegionCornerTopLip = "editor.mesh.region.corner_top_lip";
    public const string MeshRegionCornerBottomLip = "editor.mesh.region.corner_bottom_lip";

    public const string K1CanvasHintPreset = "editor.k1.canvas_hint_preset";
    public const string K1CanvasHintCustom = "editor.k1.canvas_hint_custom";

    public const string K1CustomHeading = "editor.k1.custom_heading";
    public const string K1CustomDeclaredTopology = "editor.k1.custom_declared_topology";
    public const string K1CustomSnapStep = "editor.k1.custom_snap_step";
    public const string K1CustomDefaultThickness = "editor.k1.custom_default_thickness";
    public const string K1CustomDefaultRegion = "editor.k1.custom_default_region";
    public const string K1CustomUniformThickness = "editor.k1.custom_uniform_thickness";
    public const string K1CustomApplyUniformThickness = "editor.k1.custom_apply_uniform_thickness";
    public const string K1CustomSubdivide = "editor.k1.custom_subdivide";
    public const string K1CustomCloseLoop = "editor.k1.custom_close_loop";
    public const string K1CustomClearAll = "editor.k1.custom_clear_all";
    public const string K1CustomStartersHeading = "editor.k1.custom_starters_heading";
    public const string K1StarterOpenC = "editor.k1.starter_open_c";
    public const string K1StarterClosedBox = "editor.k1.starter_closed_box";
    public const string K1StarterZ = "editor.k1.starter_z";
    public const string K1StarterHat = "editor.k1.starter_hat";
    public const string K1StarterInvalidDemo = "editor.k1.starter_invalid_demo";
    public const string CustomMeshInvalidSummary = "editor.k1.custom_mesh_invalid_summary";

    public const string K1NodesHeading = "editor.k1.nodes_heading";
    public const string K1StripsHeading = "editor.k1.strips_heading";
    public const string K1AddNode = "editor.k1.add_node";
    public const string K1RemoveNode = "editor.k1.remove_node";
    public const string K1AddStrip = "editor.k1.add_strip";
    public const string K1RemoveStrip = "editor.k1.remove_strip";
    public const string K1PresetReadonlyListNote = "editor.k1.preset_readonly_list_note";

    public const string K1CoreTopologyHeading = "editor.k1.core_topology_heading";
    public const string K1CoreLivePreviewHeading = "editor.k1.core_live_preview_heading";
    public const string K1LivePreviewFormat = "editor.k1.live_preview_format";
    public const string K1LivePreviewStressFormat = "editor.k1.live_preview_stress_format";
    public const string K1LivePreviewUnavailable = "editor.k1.live_preview_unavailable";
    public const string K1TopologyDetailFormat = "editor.k1.topology_detail_format";
    public const string K1TopologyUnavailable = "editor.k1.topology_unavailable";
    public const string K1DiagnosticNone = "editor.k1.diagnostic_none";
    public const string K1CoreContractBanner = "editor.k1.core_contract_banner";

    // K2-UI Scoped Internal FSM Verification
    public const string K2BarLabel = "editor.k2.bar_label";
    public const string K2TabRunStatus = "editor.k2.tab_run_status";
    public const string K2RunInternalBtn = "editor.k2.run_internal_btn";
    public const string K2CancelInternalBtn = "editor.k2.cancel_internal_btn";
    public const string K2LoadBaseline100Btn = "editor.k2.load_baseline_100_btn";
    public const string K2LoadBaseline125Btn = "editor.k2.load_baseline_125_btn";
    public const string K2SyncUnitStressBtn = "editor.k2.sync_unit_stress_btn";
    public const string K2OpenCurvesBtn = "editor.k2.open_curves_btn";
    public const string K2OpenMode3DBtn = "editor.k2.open_mode3d_btn";
    public const string K2ProductionLockNotice = "editor.k2.production_lock_notice";
    public const string K2AdmissionHeading = "editor.k2.admission_heading";
    public const string K2RunProgressHeading = "editor.k2.run_progress_heading";
    public const string K2RunDiagnosticsHeading = "editor.k2.run_diagnostics_heading";
    public const string K2SameRunPointsHeading = "editor.k2.same_run_points_heading";
    public const string K2SameRunPointsHint = "editor.k2.same_run_points_hint";
    public const string K2NoRunDiagnostics = "editor.k2.no_run_diagnostics";
    public const string K2NoSameRunPoints = "editor.k2.no_same_run_points";

    public const string K2StateIdle = "editor.k2.state_idle";
    public const string K2StateRunning = "editor.k2.state_running";
    public const string K2StateCancelling = "editor.k2.state_cancelling";
    public const string K2StateCompleted = "editor.k2.state_completed";
    public const string K2StateCancelled = "editor.k2.state_cancelled";
    public const string K2StateFailed = "editor.k2.state_failed";
    public const string K2StateStale = "editor.k2.state_stale";

    public const string K2ServiceUnavailable = "editor.k2.service_unavailable";
    public const string K2ReadOnlyBlocked = "editor.k2.read_only_blocked";
    public const string K2InputInvalidNotice = "editor.k2.input_invalid_notice";
    public const string ShortWaveWarning = "editor.k2.short_wave_warning";
    public const string K2ReadyShort = "editor.k2.ready_short";
    public const string K2AdmissionAllowedFormat = "editor.k2.admission_allowed_format";
    public const string K2AdmissionRejectedFormat = "editor.k2.admission_rejected_format";
    public const string K2MemberAdmissionRejectedFormat = "editor.k2.member_admission_rejected_format";
    public const string K2StageValidation = "editor.k2.stage_validation";
    public const string K2StageAssembly = "editor.k2.stage_assembly";
    public const string K2StageSolve = "editor.k2.stage_solve";
    public const string K2SourceCalculated = "editor.k2.source_calculated";
    public const string K2SourceRestored = "editor.k2.source_restored";
    public const string K2ProgressStarting = "editor.k2.progress_starting";
    public const string K2ProgressCancelling = "editor.k2.progress_cancelling";
    public const string K2ProgressRunningFormat = "editor.k2.progress_running_format";
    public const string K2StatusIdleDefault = "editor.k2.status_idle_default";
    public const string K2StatusCompletedDefault = "editor.k2.status_completed_default";
    public const string K2StatusRestoredSummaryFormat = "editor.k2.status_restored_summary_format";
    public const string K2StatusCompletedSummaryFormat = "editor.k2.status_completed_summary_format";
    public const string K2StatusPartialSummary = "editor.k2.status_partial_summary";
    public const string K2StatusCancelledDefault = "editor.k2.status_cancelled_default";
    public const string K2StatusFailedDefault = "editor.k2.status_failed_default";
    public const string K2StatusStaleDefault = "editor.k2.status_stale_default";
    public const string K2StatusStaleReasonFormat = "editor.k2.status_stale_reason_format";
    public const string K2InvalidatedDuringRunNotice = "editor.k2.invalidated_during_run_notice";
    public const string K2LateResultDiscardedNotice = "editor.k2.late_result_discarded_notice";
    public const string K2IdentityEmptyFormat = "editor.k2.identity_empty_format";
    public const string K2IdentityActiveFormat = "editor.k2.identity_active_format";

    // K2-R2 Parametric Scope & Sweep UX
    public const string K2R2ScopeHeading = "editor.k2.r2_scope_heading";
    public const string K2R2ScopeSectionLine = "editor.k2.r2_scope_section_line";
    public const string K2R2ScopeMeshLine = "editor.k2.r2_scope_mesh_line";
    public const string K2R2ScopeCaseLine = "editor.k2.r2_scope_case_line";
    public const string K2R2ScopeSweepLine = "editor.k2.r2_scope_sweep_line";
    public const string K2R2ScopeCompactHint = "editor.k2.r2_scope_compact_hint";
    public const string K2R2LiveParamsSectionFormat = "editor.k2.r2_live_params_section_format";
    public const string K2R2LiveParamsOtherSection = "editor.k2.r2_live_params_other_section";
    public const string K2R2UnitStressSyncNeededFormat = "editor.k2.r2_unit_stress_sync_needed_format";
    public const string K2ApplyLogSweepBtn = "editor.k2.apply_log_sweep_btn";

    // K2-R3 Four Load Cases, Combined Loading Paths, Sign Prompts & Reference Stress Preview
    public const string K2R3LoadModeStructured = "editor.k2.r3_load_mode_structured";
    public const string K2R3LoadModeLegacy = "editor.k2.r3_load_mode_legacy";
    public const string K2R3LoadCaseLabel = "editor.k2.r3_load_case_label";
    public const string K2R3LoadCasePureCompression = "editor.k2.r3_case_pure_compression";
    public const string K2R3LoadCasePureBending = "editor.k2.r3_case_pure_bending";
    public const string K2R3LoadCaseCompressionBending = "editor.k2.r3_case_compression_bending";
    public const string K2R3LoadCaseTensionBending = "editor.k2.r3_case_tension_bending";

    public const string K2R3LoadingPathLabel = "editor.k2.r3_loading_path_label";
    public const string K2R3PathFixedAxial = "editor.k2.r3_path_fixed_axial";
    public const string K2R3PathProportional = "editor.k2.r3_path_proportional";
    public const string K2R3PathFixedHint = "editor.k2.r3_path_fixed_hint";
    public const string K2R3PathProportionalHint = "editor.k2.r3_path_proportional_hint";

    public const string K2R3BendingAxisLabel = "editor.k2.r3_bending_axis_label";
    public const string K2R3AxisHorizontalX = "editor.k2.r3_axis_horizontal_x";
    public const string K2R3AxisVerticalZ = "editor.k2.r3_axis_vertical_z";
    public const string K2R3BendingDirectionLabel = "editor.k2.r3_bending_direction_label";
    public const string K2R3DirPositive = "editor.k2.r3_dir_positive";
    public const string K2R3DirNegative = "editor.k2.r3_dir_negative";

    public const string K2R3SignHintAxial = "editor.k2.r3_sign_hint_axial";
    public const string K2R3SignHintMxPos = "editor.k2.r3_sign_hint_mx_pos";
    public const string K2R3SignHintMxNeg = "editor.k2.r3_sign_hint_mx_neg";
    public const string K2R3SignHintMzPos = "editor.k2.r3_sign_hint_mz_pos";
    public const string K2R3SignHintMzNeg = "editor.k2.r3_sign_hint_mz_neg";
    public const string K2R3PureCompressionAutoNote = "editor.k2.r3_pure_compression_auto_note";
    public const string K2R3PureBendingAutoNote = "editor.k2.r3_pure_bending_auto_note";

    public const string K2R3FixedAxialForceLabel = "editor.k2.r3_fixed_axial_force_label";
    public const string K2R3RefAxialForceLabel = "editor.k2.r3_ref_axial_force_label";
    public const string K2R3RefMomentMagLabel = "editor.k2.r3_ref_moment_mag_label";
    public const string K2R3SignedRefMomentFormat = "editor.k2.r3_signed_ref_moment_format";
    public const string K2R3AvgStressHelperLabel = "editor.k2.r3_avg_stress_helper_label";
    public const string K2R3ApplyAvgStressBtn = "editor.k2.r3_apply_avg_stress_btn";
    public const string K2R3AvgStressReadoutFormat = "editor.k2.r3_avg_stress_readout_format";
    public const string K2R3AvgStressPreserveNote = "editor.k2.r3_avg_stress_preserve_note";

    public const string K2R3PreviewHeading = "editor.k2.r3_preview_heading";
    public const string K2R3PreviewUnavailable = "editor.k2.r3_preview_unavailable";
    public const string K2R3PreviewServiceMissing = "editor.k2.r3_preview_service_missing";
    public const string K2R3PreviewNormalizedLoadFormat = "editor.k2.r3_preview_normalized_load_format";
    public const string K2R3PreviewFixedStressFormat = "editor.k2.r3_preview_fixed_stress_format";
    public const string K2R3PreviewVariableStressFormat = "editor.k2.r3_preview_variable_stress_format";
    public const string K2R3PreviewNodeTableHint = "editor.k2.r3_preview_node_table_hint";
    public const string K2R3ShowStressPreview = "editor.k2.r3_show_stress_preview";

    public const string K2R3PointStatusCertified = "editor.k2.r3_point_status_certified";
    public const string K2R3PointStatusInitialCritical = "editor.k2.r3_point_status_initial_critical";
    public const string K2R3PointStatusInitialUnstable = "editor.k2.r3_point_status_initial_unstable";
    public const string K2R3PointStatusInitialIndeterminate = "editor.k2.r3_point_status_initial_indeterminate";
    public const string K2R3PointStatusNoPositiveRoot = "editor.k2.r3_point_status_no_positive_root";
    public const string K2R3PointStatusUncertified = "editor.k2.r3_point_status_uncertified";
    public const string K2R3StatusNoCertifiedModesFormat = "editor.k2.no_certified_modes";
    public const string K2R3StatusCompletedNoModesFormat = "editor.k2.r3_status_completed_no_modes_format";
    public const string K2R3ScopeLoadLine = "editor.k2.r3_scope_load_line";

    // K2-R3.2 Signed Scan Upper Limit, Range Boundary Prompt & Current Point Status
    public const string K2R32SignedScanLimitFormat = "editor.k2.r32_signed_scan_limit_format";
    public const string K2R32RangeBoundaryExceedsUpperFormat = "editor.k2.r32_range_boundary_exceeds_upper_format";
    public const string K2R32RangeBoundaryBelowLowerFormat = "editor.k2.r32_range_boundary_below_lower_format";
    public const string K2R32RangeBoundaryCountOrOrderFormat = "editor.k2.r32_range_boundary_count_or_order_format";
    public const string K2R32RangeBoundaryAtUpperFormat = "editor.k2.r32_range_boundary_at_upper_format";
    public const string K2R32RangeBoundaryWithinSignedFormat = "editor.k2.r32_range_boundary_within_signed_format";
    public const string K2R32CurrentPointStatusHeading = "editor.k2.r32_current_point_status_heading";
    public const string K2R32CurrentPointStatusNone = "editor.k2.r32_current_point_status_none";
    public const string K2R32CurrentPointStatusFormat = "editor.k2.r32_current_point_status_format";
    public const string K2R32LongWaveBoundaryLowerTag = "editor.k2.r32_lw_boundary_lower_tag";
    public const string K2R32LongWaveBoundaryUpperTag = "editor.k2.r32_lw_boundary_upper_tag";
    public const string K2R32LongWaveInteriorTagFormat = "editor.k2.r32_lw_interior_tag_format";
    public const string K2R32LongWaveEndpointAlertFormat = "editor.k2.r32_lw_endpoint_alert_format";
    public const string K2R32LongWaveLowerEndpointName = "editor.k2.r32_lw_lower_endpoint_name";
    public const string K2R32LongWaveUpperEndpointName = "editor.k2.r32_lw_upper_endpoint_name";
    public const string K2R32LongWaveBranchTagFormat = "editor.k2.r32_lw_branch_tag_format";
    public const string K2R32LongWaveBranchUnassigned = "editor.k2.r32_lw_branch_unassigned";
    public const string K2R32LongWaveBehaviorUndetermined = "editor.k2.r32_lw_behavior_undetermined";
    public const string K2R32LongWaveBehaviorFlexural = "editor.k2.r32_lw_behavior_flexural";
    public const string K2R32LongWaveBehaviorTorsional = "editor.k2.r32_lw_behavior_torsional";
    public const string K2R32LongWaveBehaviorFlexuralTorsional = "editor.k2.r32_lw_behavior_flexural_torsional";
    public const string K2R32LongWaveContinuityMatched = "editor.k2.r32_lw_continuity_matched";
    public const string K2R32LongWaveContinuityAmbiguous = "editor.k2.r32_lw_continuity_ambiguous";
    public const string K2R32LongWaveRegionConverged = "editor.k2.r32_lw_region_converged";
    public const string K2R32LongWaveRegionBudgetLimited = "editor.k2.r32_lw_region_budget_limited";
    public const string K2R32LongWaveRegionIncomplete = "editor.k2.r32_lw_region_incomplete";
}

/// <summary>zh-CN / English resources of the input editor. English notices reuse the engineering constants verbatim.</summary>
public static class EditorCatalog
{
    public static LocalizationCatalog Create() => LocalizationCatalog.FromEntries(
        LocalizationModules.Editor,
        (EditorKeys.ViewTitle, "CUFSM · 输入预览", "CUFSM · Input preview"),
        (EditorKeys.ViewContractSchema, "契约架构：{0}", "Contract Schema: {0}"),
        (EditorKeys.ViewSectionPreviewTitle, "截面中线 · +x 向右，+z 向上", "Section midline · +x right, +z up"),

        (EditorKeys.CaseHeading, "算例元数据与结果失效", "Case Metadata & Stale Result Invalidation"),
        (EditorKeys.CaseId, "算例编号", "Case ID"),
        (EditorKeys.CaseOrigin, "算例来源", "Case Origin"),
        (EditorKeys.CaseInputSource, "输入来源", "Input Source"),
        (EditorKeys.CaseFreeze, "校验并冻结输入快照", "Validate & Freeze Input Snapshot"),
        (EditorKeys.CaseRunSingle, "运行单次分析（已锁定）", "Run Single Analysis (Locked)"),
        (EditorKeys.CaseRunBatch, "运行批量分析（已锁定）", "Run Batch (Locked)"),
        (EditorKeys.CaseClearResult, "清除已关联结果", "Clear Attached Result"),

        (EditorKeys.NoticeSolverLock,
            "求解器执行已锁定，待独立的 FSM 验证通过后才会开放。当前仅提供输入预览。",
            EditorDiagnosticCodes.SolverLockNotice),
        (EditorKeys.NoticeA01Lock,
            "主轴弯矩（M11/M22）已锁定，待 A-01 核验完成（analysis/stresgen.m 与 helpers/stresgen.m 的 M11 符号及角度单位由任务 E/N 复核）。目前只能使用形心几何轴弯矩（Mx、Mz）。",
            EditorDiagnosticCodes.A01LockNotice),
        (EditorKeys.NoticePresetOnly,
            "首版仅提供预设截面参数编辑（槽形、卷边槽形、矩形管、圆角方管 / ST170、正八角管、非正八角管）。不提供通用的手工节点—条带编辑器。",
            EditorDiagnosticCodes.PresetOnlyEditorNotice),
        (EditorKeys.NoticeSt170,
            "ST170x170 R40 采用标准化算法假设（170x170 外包络、外圆角 R40、壁厚均匀、同心圆角、忽略焊缝）。真实工程验收仍被阻塞，待 E1 图纸。",
            EditorDiagnosticCodes.St170AssumptionNotice),
        (EditorKeys.NoticeHalfWavelength,
            "特征曲线使用半波长 a（简支-简支，m = [1]）。不要把半波长曲线直接当作实际构件长度 L 的最小屈曲荷载因子。",
            EditorDiagnosticCodes.HalfWavelengthSeparationNotice),
        (EditorKeys.NoticePhysicalMember,
            "一般边界条件分析使用实际构件长度 L、所选端部条件（S-S、C-C 或 S-C；S-C 为 y = 0 简支、y = L 固支）以及显式的正纵向项。不要用有效长度近似替代固支端。",
            EditorDiagnosticCodes.PhysicalMemberSeparationNotice),
        (EditorKeys.NoticeMaterialModel,
            "首版材料模型锁定为各向同性线弹性。正交各向异性及多材料截面需要独立验证。",
            "Material model locked to Isotropic Linear Elastic in v1. Orthotropic and multi-material sections require independent verification."),
        (EditorKeys.NoticeSignConvention,
            "正轴力 N 与正纵向应力 σ 均表示受压。正 Mx 使 +z 受压（Ixz = 0）；正 Mz 使 +x 受拉（Ixz = 0）。形心合力与节点应力严格互斥。",
            "Positive axial force N and positive longitudinal stress σ are COMPRESSION. " +
            "Positive Mx compresses +z (for Ixz = 0); positive Mz tensions +x (for Ixz = 0). " +
            "Centroidal resultants and nodal stresses are strictly mutually exclusive."),
        (EditorKeys.NoticeMeshConvergence,
            "按钮显示直段/圆角细分及预计阶数。点击将替换逐区设置。粗网可能遗漏局部变形，标准网应与加密网对比，细网耗时较长，仍须核验收敛和工况范围。",
            "Buttons show straight/corner counts and order. Applying replaces regional edits. Coarse meshes may miss local deformation. Compare standard with refined meshes. Fine meshes cost more. Check convergence and case eligibility."),

        (EditorKeys.MaterialHeading, "1. 材料（各向同性线弹性钢）", "1. Material (Isotropic Linear Elastic Steel)"),
        (EditorKeys.MaterialResetDefault, "重置为默认钢材（210000 MPa，ν=0.3）", "Reset Default Steel (210000 MPa, ν=0.3)"),
        (EditorKeys.MaterialId, "材料编号", "Material ID"),
        (EditorKeys.MaterialModulusUnit, "模量单位", "Modulus Unit"),
        (EditorKeys.MaterialName, "材料名称", "Material Name"),
        (EditorKeys.MaterialYoungsModulus, "杨氏模量 E（{0}）", "Youngs Modulus E ({0})"),
        (EditorKeys.MaterialPoisson, "泊松比 ν（-1 < ν < 0.5）", "Poisson’s ratio ν (-1 < ν < 0.5)"),
        (EditorKeys.MaterialExplicitGCheck, "校验显式剪切模量 G（检查一致性）", "Verify explicit shear modulus G (consistency checked)"),
        (EditorKeys.MaterialExplicitG, "显式 G（{0}）", "Explicit G ({0})"),

        (EditorKeys.SectionRoundedSquareTube, "圆角方管", "Rounded Square Tube"),
        (EditorKeys.SectionRectangularTube, "矩形管", "Rectangular Tube"),
        (EditorKeys.OctagonRegular, "正八角管", "Regular Octagonal Tube"),
        (EditorKeys.OctagonChamfered, "非正八角管", "Chamfered Octagonal Tube"),
        (EditorKeys.OctagonAcrossFlats, "外对边距 D", "Across flats D"),
        (EditorKeys.OctagonRadius, "外圆角 Ro（{0}）", "Outer Ro ({0})"),
        (EditorKeys.OctagonHorizontal, "水平切角 Cx", "Horizontal cut Cx"),
        (EditorKeys.OctagonVertical, "竖向切角 Cy", "Vertical cut Cy"),
        (EditorKeys.OctagonLink, "联动正八角形尺寸（以 H 为准）", "Link regular dimensions to H"),
        (EditorKeys.OctagonRotation, "转角 θ（°）", "Rotation θ (°)"),
        (EditorKeys.OctagonFlat, "平边朝上 0°", "Flat up 0°"),
        (EditorKeys.OctagonVertex, "尖角朝上 22.5°", "Vertex up 22.5°"),
        (EditorKeys.OctagonGuide, "输入旋转前外尺寸。Δx、Δz 为旋转后中线网格范围。Ro = 0 表示尖角。θ 从 +x 转向 +z，荷载轴固定。", "Use outer dimensions before rotation. Δx and Δz span the rotated midline mesh. Ro = 0 gives sharp corners. θ rotates +x toward +z with load axes fixed."),
        (EditorKeys.OctagonAxes, "正八角管的主轴方向不唯一。局部弦段细分可打破网格对称性，荷载始终按形心 x、z 轴输入。", "Regular octagons have no unique principal direction. Local chord edits can break mesh symmetry. Loads stay on centroidal x and z axes."),
        (EditorKeys.OctagonArea, "解析面积 {0:F3} mm² · 网格面积 {1:F3} mm²（{2:F4}%）。FSM 按圆弧弦段计算。", "Analytic area {0:F3} mm² · mesh area {1:F3} mm² ({2:F4}%). FSM uses arc chords."),
        (EditorKeys.OctagonFlatRegion, "直板 {0}", "Flat {0}"),
        (EditorKeys.OctagonArcRegion, "圆角 {0}", "Corner {0}"),
        (EditorKeys.SectionHeading, "2. 预设截面几何与网格离散", "2. Preset Section Geometry & Mesh Discretization"),
        (EditorKeys.SectionPresetType, "预设截面类型", "Preset Section Type"),
        (EditorKeys.SectionLengthUnit, "几何长度单位", "Geometry Length Unit"),
        (EditorKeys.SectionId, "截面编号", "Section ID"),
        (EditorKeys.SectionName, "截面名称", "Section Name"),
        (EditorKeys.SectionThickness, "壁厚 t（{0}）", "Wall Thickness t ({0})"),
        (EditorKeys.SectionLipLength, "外侧卷边长度 D（{0}）", "Outer Lip Length D ({0})"),
        (EditorKeys.SectionCornerRadius, "圆角半径 R（{0}）", "Corner Radius R ({0})"),
        (EditorKeys.SectionCornerBasis, "圆角半径基准", "Corner Radius Basis"),
        (EditorKeys.SectionStraightSubdivisions, "直板分段 Ns ≥ 1", "Flat divisions Ns ≥ 1"),
        (EditorKeys.SectionCornerSubdivisions, "圆角细分数 Nr", "Corner Subdivisions Nr"),
        (EditorKeys.SectionSt170Index, "ST170 厚度指数（20..60 => 2.0..6.0 mm）：", "ST170 Thickness Index (20..60 => 2.0..6.0 mm):"),
        (EditorKeys.SectionSt170Apply, "应用标准化 ST170", "Apply Standardized ST170"),
        (EditorKeys.SectionMeshCoarse, "粗", "Coarse"),
        (EditorKeys.SectionMeshStandard, "标准", "Standard"),
        (EditorKeys.SectionMeshFine, "细", "Fine"),

        (EditorKeys.LoadingHeading, "3. 参考荷载（形心合力 或 节点应力）", "3. Reference Loading (Centroidal Resultants OR Nodal Stresses)"),
        (EditorKeys.LoadingInputMode, "荷载输入方式", "Loading Input Mode"),
        (EditorKeys.LoadingId, "荷载编号", "Loading ID"),
        (EditorKeys.LoadingSource, "荷载来源", "Loading Source"),
        (EditorKeys.LoadingForceUnit, "力单位（N / kN）", "Force Unit (N / kN)"),
        (EditorKeys.LoadingMomentUnit, "弯矩单位（kN·m / N·mm）", "Moment Unit (kN·m / N·mm)"),
        (EditorKeys.LoadingAxialForce, "轴力 N（{0}，+受压）", "Axial Force N ({0}, +comp)"),
        (EditorKeys.LoadingMomentAxis, "弯矩轴约定", "Moment Axis Convention"),
        (EditorKeys.LoadingMomentAxisValue, "CentroidalGeometricAxes（M11/M22 已锁定 · A-01）", "CentroidalGeometricAxes (M11/M22 Locked · A-01)"),
        (EditorKeys.LoadingMomentMx, "弯矩 Mx（{0}，+使 +z 受压）", "Moment Mx ({0}, +comp +z)"),
        (EditorKeys.LoadingMomentMz, "弯矩 Mz（{0}，+使 +x 受拉）", "Moment Mz ({0}, +tens +x)"),
        (EditorKeys.LoadingApplyAdr06, "应用 ADR06 纯弯（+Mx = 1 kN·m）", "Apply ADR06 Pure Bending (+Mx = 1 kN·m)"),
        (EditorKeys.LoadingUniformFill, "填充均匀节点应力（MPa，+受压）：", "Fill uniform nodal stress (MPa, +compression):"),
        (EditorKeys.LoadingApplyUniform, "应用均匀应力", "Apply Uniform Stress"),
        (EditorKeys.LoadingNode, "节点 {0}", "Node {0}"),

        (EditorKeys.AnalysisHeading, "4. 分析入口与精度（半波长 vs 实际构件长度）", "4. Analysis Entry & Precision (Half-Wavelength vs Physical Length)"),
        (EditorKeys.AnalysisEntryMode, "分析入口模式", "Analysis Entry Mode"),
        (EditorKeys.AnalysisActiveLengthKind, "当前长度类别", "Active Length Kind"),
        (EditorKeys.AnalysisSignatureHeading, "特征曲线 — 半波长扫描（a）", "Signature Curve — Half-Wavelength Sweep (a)"),
        (EditorKeys.AnalysisMemberHeading, "一般边界条件 — 实际构件长度（L）", "General Boundary Conditions — Physical Member Length (L)"),
        (EditorKeys.AnalysisHalfWavelengthUnit, "半波长单位", "Half-Wavelength Unit"),
        (EditorKeys.AnalysisEndCondition, "端部条件", "End Condition"),
        (EditorKeys.AnalysisLongitudinalTerms, "纵向项", "Longitudinal Terms"),
        (EditorKeys.AnalysisHalfWavelengths, "半波长 a（{0}）", "Half-Wavelengths a ({0})"),
        (EditorKeys.AnalysisLogSweep, "对数扫描（a_min / a_max / N）", "Log Sweep (a_min / a_max / N)"),
        (EditorKeys.AnalysisLogSweepStart, "起点 a_min（{0}）", "Start a_min ({0})"),
        (EditorKeys.AnalysisLogSweepEnd, "终点 a_max（{0}）", "End a_max ({0})"),
        (EditorKeys.AnalysisLogSweepPoints, "点数 N", "Points N"),
        (EditorKeys.AnalysisGenerateLogSweep, "生成对数扫描", "Generate Log Sweep"),
        (EditorKeys.AnalysisHalfWavelengthMeaning,
            "半波长 a 为纵向单个半波长度（y ∈ [0, a]，S-S，m=[1]），不是实际构件长度 L。K2 内部试算支持 40–10000 mm 严格递增无重复、初始 2–60 点（对数生成含起止点，也保留合规显式序列）。",
            "Half-wavelength a is one longitudinal half-wave (y ∈ [0, a], S-S, m=[1]), NOT physical member length L. K2 internal verification supports strictly increasing unique values in 40–10000 mm, initially 2–60 points (log-spaced incl. endpoints or valid explicit list)."),
        (EditorKeys.AnalysisUnappliedLogSweepFormat,
            "扫描参数未应用（起点 {0}、终点 {1} {2}、点数 {3}）：当前列表仍为 {4} 点，请点击“生成对数扫描”更新，避免沿用旧列表。",
            "Unapplied sweep settings (start {0}, end {1} {2}, {3} pts): active list still has {4} pt(s). Click 'Generate Log Sweep' to update and avoid running the old list."),
        (EditorKeys.AnalysisActiveSweepListFormat,
            "当前运行列表：{0} 点，[{1}, {2}] mm（{3}）",
            "Active run list: {0} pt(s), [{1}, {2}] mm ({3})"),
        (EditorKeys.AnalysisActiveSweepKindLog, "已匹配对数设置", "matches log generator"),
        (EditorKeys.AnalysisActiveSweepKindExplicit, "显式序列", "explicit sequence"),
        (EditorKeys.AnalysisMemberLengthUnit, "构件长度单位", "Member Length Unit"),
        (EditorKeys.AnalysisMemberLength, "实际构件长度 L（{0}）", "Physical Member Length L ({0})"),
        (EditorKeys.AnalysisLongitudinalTermsM, "纵向项（m >= 1）", "Longitudinal Terms (m >= 1)"),
        (EditorKeys.AnalysisSortTerms, "排序（msort）", "Sort (msort)"),
        (EditorKeys.AnalysisRequestedModes, "请求模态数 k（>= 1）", "Requested Modes k (>= 1)"),
        (EditorKeys.AnalysisClusterCompletion, "跨 k 补全近重复特征值簇", "Complete near-repeated eigenvalue clusters across k"),
        (EditorKeys.AnalysisTolerances, "残差 / 对称性 / 下限", "Residual / Symmetry / Floor"),

        (EditorKeys.DiagnosticsHeading, "5. 结构化校验诊断", "5. Structured Validation Diagnostics"),

        (EditorKeys.StatusInputValid,
            "输入有效 · 规范哈希：{0}（{1} 条警告）",
            "INPUT VALID · Canonical Hash: {0} ({1} warnings)"),
        (EditorKeys.StatusInputInvalid,
            "输入无效 · {0} 个错误，{1} 条警告",
            "INPUT INVALID · {0} error(s), {1} warning(s)"),
        (EditorKeys.StatusMatrixUnavailable,
            "网格和纵向项有效后可估算未约化自由度与稠密矩阵对内存。",
            "Unreduced DOF / dense pair memory estimate unavailable until mesh and terms are valid."),
        (EditorKeys.StatusMatrixEstimate,
            "未约化自由度 n = 4 × {0} 节点 × {1} 纵向项 = {2} | 稠密 K 与 Kg 矩阵对（16 n² 字节）：{3} MiB",
            "Unreduced DOFs n = 4 × {0} nodes × {1} term(s) = {2} | Dense K & Kg pair (16 n² bytes): {3} MiB"),
        (EditorKeys.StatusNoFrozenSnapshot,
            "尚未冻结输入快照。",
            "No frozen input snapshot captured yet."),
        (EditorKeys.StatusFrozenSnapshot,
            "已冻结算例“{0}”（{1}，哈希 {2}，架构 {3}）。",
            "Frozen Case '{0}' ({1}, hash {2}, schema {3})."),

        (EditorKeys.PreviewNeedsFreeze,
            "冻结当前输入以预览截面属性与参考应力。",
            "Freeze current input to preview section properties and reference stress."),
        (EditorKeys.PreviewPropsUnavailable,
            "截面属性不可用。",
            "Section properties unavailable."),
        (EditorKeys.PreviewPropsSummary,
            "E · 网格预览（非 FSM）\nA = {0} mm²\nIxx = {1} mm⁴\nIzz = {2} mm⁴",
            "E · mesh preview (no FSM)\nA = {0} mm²\nIxx = {1} mm⁴\nIzz = {2} mm⁴"),
        (EditorKeys.PreviewStressUnavailable,
            "参考应力不可用。",
            "Reference stress unavailable."),
        (EditorKeys.PreviewStressSummary,
            "节点 σ（+ 受压）\n{0} … {1} MPa",
            "Node σ (+ compression)\n{0} … {1} MPa"),

        (EditorKeys.ResultStateNone, "结果状态：无", "Result State: None"),
        (EditorKeys.ResultStateCurrent, "结果状态：当前有效", "Result State: Current"),
        (EditorKeys.ResultStateStale, "结果状态：已过期（需要重新计算）", "Result State: STALE (Recalculation Required)"),
        (EditorKeys.ResultStateUnknown, "结果状态：未知", "Result State: Unknown"),
        (EditorKeys.ResultSummaryNone, "未附加分析结果。", "No result attached."),
        (EditorKeys.ResultSummaryCurrent,
            "结果“{0}”与当前输入哈希一致（{1}）。",
            "Result '{0}' matches current input hash ({1})."),
        (EditorKeys.ResultSummaryStale,
            "已过期：结果“{0}”已失效并需重新计算（结果哈希 {1}，当前哈希 {2}）。",
            "STALE: Result '{0}' is invalidated and requires recalculation (result hash {1} vs current {2})."),

        (EditorKeys.MaterialGUnavailable,
            "G：不可用（请修正材料输入）",
            "G: unavailable (fix material inputs)"),
        (EditorKeys.MaterialGDerivedTag, "推导 E/(2(1+ν))", "derived E/(2(1+ν))"),
        (EditorKeys.MaterialGExplicitTag, "显式（已校核一致性）", "explicit (consistency checked)"),
        (EditorKeys.MaterialGSummary,
            "G = {0} {1}（{2} MPa，{3}）",
            "G = {0} {1} ({2} MPa, {3})"),
        (EditorKeys.MaterialCanonicalInvalid, "规范材料无效。", "Canonical material invalid."),
        (EditorKeys.MaterialCanonicalSummary,
            "规范值：E = {0} MPa，ν = {1}，G = {2} MPa",
            "Canonical: E = {0} MPa, ν = {1}, G = {2} MPa"),

        (EditorKeys.SectionDimOuterDepthH, "外腹板高 H", "Outer Depth H"),
        (EditorKeys.SectionDimOuterHeightH, "外高度 H", "Outer Height H"),
        (EditorKeys.SectionDimOuterSideB, "外边长 B", "Outer Side Length B"),
        (EditorKeys.SectionDimOuterFlangeB, "外翼缘宽 B", "Outer Flange Width B"),
        (EditorKeys.SectionDimOuterWidthB, "外宽度 B", "Outer Width B"),
        (EditorKeys.SectionMeshUnavailable,
            "网格预览不可用（请修正预设几何或细分错误）。",
            "Mesh preview unavailable (fix preset geometry or discretization errors)."),
        (EditorKeys.SectionMeshSummary,
            "拓扑：{0} | 节点：{1} | 条带：{2}（圆角条带：{3}）| 中线总长：{4} mm | 条带长度：[{5}, {6}] mm | 哈希：{7}",
            "Topology: {0} | Nodes: {1} | Strips: {2} (Corner strips: {3}) | Midline length: {4} mm | Strip length: [{5}, {6}] mm | Hash: {7}"),

        (EditorKeys.LoadingCanonicalInvalid, "规范荷载无效。", "Canonical loading invalid."),
        (EditorKeys.LoadingCanonicalCentroidal,
            "规范形心合力（{0}）：N = {1} N，Mx = {2} N·mm，Mz = {3} N·mm",
            "Canonical centroidal ({0}): N = {1} N, Mx = {2} N·mm, Mz = {3} N·mm"),
        (EditorKeys.LoadingCanonicalNodal,
            "规范节点应力（{0} 节点）：min σ = {1} MPa，max σ = {2} MPa",
            "Canonical nodal stresses ({0} nodes): min σ = {1} MPa, max σ = {2} MPa"),

        (EditorKeys.AnalysisSigLockedEnd,
            "S-S（简支-简支，特征曲线锁定）",
            "S-S (Simply Supported, locked for Signature Curve)"),
        (EditorKeys.AnalysisSigLockedTerms,
            "m = [1]（单半波，特征曲线锁定）",
            "m = [1] (Single half-wave, locked for Signature Curve)"),
        (EditorKeys.AnalysisBcNoteSs,
            "S-S：y = 0 与 y = L 两端简支；纵向模态按 L/m 解耦。",
            "S-S: Simply supported at y = 0 and y = L; longitudinal modes decouple by L/m."),
        (EditorKeys.AnalysisBcNoteCc,
            "C-C：y = 0 与 y = L 两端固支；保留项间耦合（不用有效长度替代）。",
            "C-C: Clamped at y = 0 and y = L; retains inter-term coupling (no effective-length substitution)."),
        (EditorKeys.AnalysisBcNoteSc,
            "S-C：y = 0（ξ = 0）简支，y = L（ξ = 1）固支；保留项间耦合。",
            "S-C: y = 0 (xi = 0) is Simply Supported (S), y = L (xi = 1) is Clamped (C); retains inter-term coupling."),
        (EditorKeys.AnalysisBcNoteUnsupported, "不支持的端部条件。", "Unsupported end condition."),
        (EditorKeys.AnalysisCanonicalInvalid, "规范分析设置无效。", "Canonical analysis specification invalid."),
        (EditorKeys.AnalysisCanonicalSignature,
            "特征曲线（半波长 a，锁定 S-S，m=[1]）：{0} 个点，范围 [{1}, {2}] mm，k = {3}",
            "Signature curve (half-wavelength a, S–S, m=[1]): {0} points from {1} to {2} mm, k = {3}"),
        (EditorKeys.AnalysisCanonicalMember,
            "一般边界构件（实际构件长度 L = {0} mm，端部 = {1}，纵向项 = [{2}]，k = {3}）",
            "Physical member length L = {0} mm, end conditions {1}, terms [{2}], k = {3}"),

        // K1-UI Section Editor & Interactive Canvas
        (EditorKeys.K1ModeOpenPreset, "开口预设截面", "Open Preset"),
        (EditorKeys.K1ModeClosedPreset, "闭口预设截面", "Closed Preset"),
        (EditorKeys.K1ModeCustom, "自定义绘制/编辑", "Custom Draw / Edit"),
        (EditorKeys.K1CopyPresetToCustom, "复制当前预设至自定义", "Copy Preset to Custom"),

        (EditorKeys.K1ProjectBarLabel, "工程", "Project"),
        (EditorKeys.K1ProjectNew, "新建", "New"),
        (EditorKeys.K1ProjectOpen, "打开", "Open"),
        (EditorKeys.K1ProjectSave, "保存", "Save"),
        (EditorKeys.K1ProjectSaveAs, "另存为", "Save As"),
        (EditorKeys.K1PersistencePresetNote,
            "预设截面支持 .animusphere 工程新建、保存与无损重开。",
            "Preset sections support full .animusphere project New, Save, and lossless Reopen."),
        (EditorKeys.K1PersistenceCustomNote,
            "工程保存当前自定义节点、板件、材料与网格设置。",
            "The project saves the custom joints, plates, material, and mesh settings."),

        (EditorKeys.K1TabGeometry, "截面与网格", "Section"),
        (EditorKeys.K1TabMaterialLoad, "材料与荷载", "Material"),
        (EditorKeys.K1TabBoundaryCase, "边界与算例", "Boundary"),
        (EditorKeys.K1TabNodes, "节点列表", "Nodes"),
        (EditorKeys.K1TabStrips, "板件列表", "Strips"),
        (EditorKeys.K1TabQualityDiag, "拓扑与诊断", "Topology and Diagnostics"),

        (EditorKeys.K1ToolSelect, "选择/拖动", "Select / Drag"),
        (EditorKeys.K1ToolAddNode, "绘制节点", "Add Node"),
        (EditorKeys.K1ToolAddStrip, "连接板件", "Add Strip"),
        (EditorKeys.K1ToolDelete, "删除图元", "Delete"),
        (EditorKeys.K1CanvasFit, "自适应视图", "Fit View"),
        (EditorKeys.K1ShowNodeIds, "节点编号", "Node IDs"),
        (EditorKeys.K1ShowStripIds, "板件编号", "Strip IDs"),
        (EditorKeys.K1ShowThickness, "板厚", "Thickness"),
        (EditorKeys.K1ShowGrid, "网格坐标", "Grid"),
        (EditorKeys.K1ShowCentroidDims, "形心与尺寸", "Centroid & Dims"),
        (EditorKeys.K1ShowRestraints, "节点约束", "Restraints"),
        (EditorKeys.MeshEditMode, "网格分段编辑", "Edit Mesh Subdivisions"),
        (EditorKeys.MeshUndo, "撤销", "Undo"),
        (EditorKeys.MeshRedo, "重做", "Redo"),
        (EditorKeys.MeshRestore, "恢复默认", "Restore Defaults"),
        (EditorKeys.MeshEditHint, "指向板件或圆角 · 左键单击 +1 · 右键单击 −1 · 右键或中键拖动平移 · 滚轮缩放", "Point at a plate or corner · Left click +1 · Right click −1 · Right or middle drag to pan · Wheel to zoom"),
        (EditorKeys.MeshBudget, "节点 {0} · 矩阵阶数 {1}/{3} · 约化后 {2}（纵向项数 {4}）", "Nodes {0} · Order {1}/{3} · Reduced {2} ({4} longitudinal terms)"),
        (EditorKeys.MeshChoice, "{0} {1}/{2} · {3} 阶", "{0} {1}/{2} · {3} DOFs"),
        (EditorKeys.MeshSuggestion, "已超限。可选直段 {0}、圆角 {1}（{2} 阶）。当前分段保留。", "Over limit. Try {0} straight and {1} corner subdivisions ({2} DOFs). Current counts retained."),
        (EditorKeys.MeshNoChoice, "已超限。当前纵向项数最多容纳 {0} 个节点，最粗预设仍超限。请复核构件的纵向项和适用范围。", "Over limit. At most {0} nodes fit these terms, fewer than the coarsest preset. Review member terms and eligibility."),
        (EditorKeys.MeshCustomLimit, "已超限。当前纵向项数最多容纳 {0} 个节点。请复核逐板分段和纵向项。", "Over limit. These terms allow at most {0} nodes. Check plate subdivisions and longitudinal terms."),
        (EditorKeys.MeshInvalidTerms, "请先修正实长与纵向项，再核算阶数。", "Check member length and longitudinal terms before estimating order."),
        (EditorKeys.MeshMemberScope, "实长分析仅限已验证组合。若要查看特征曲线，请选择半波长扫描。", "Member analysis requires a verified combination. Select the half-wavelength scan for a signature curve."),
        (EditorKeys.MeshOverBudget, "矩阵阶数将从 {0} 增至 {1}，超过上限 {2}。", "Matrix order would increase from {0} to {1}, exceeding the limit of {2}."),
        (EditorKeys.MeshDefaultOverBudget, "恢复默认将把矩阵阶数从 {0} 增至 {1}，超过上限 {2}。请选择更低的全局网格密度。", "Restoring defaults would increase matrix order from {0} to {1}, exceeding {2}. Select a lower global mesh density."),
        (EditorKeys.MeshMinimum, "至少保留 1 段。", "At least one segment is required."),
        (EditorKeys.MeshMaximum, "每板最多 {0} 段。", "Each plate supports up to {0} segments."),
        (EditorKeys.MeshRegionSegments, "{0} · {1} 段", "{0} · {1} segments"),
        (EditorKeys.MeshRegionChords, "{0} · {1} 弦", "{0} · {1} chords"),
        (EditorKeys.MeshCustomPlate, "板件 S{0}", "Plate S{0}"),
        (EditorKeys.MeshRegionFlatTop, "顶板", "Top plate"),
        (EditorKeys.MeshRegionFlatBottom, "底板", "Bottom plate"),
        (EditorKeys.MeshRegionFlatLeft, "左腹板", "Left web"),
        (EditorKeys.MeshRegionFlatRight, "右腹板", "Right web"),
        (EditorKeys.MeshRegionCornerTopLeft, "左上圆角", "Top left corner"),
        (EditorKeys.MeshRegionCornerTopRight, "右上圆角", "Top right corner"),
        (EditorKeys.MeshRegionCornerBottomLeft, "左下圆角", "Bottom left corner"),
        (EditorKeys.MeshRegionCornerBottomRight, "右下圆角", "Bottom right corner"),
        (EditorKeys.MeshRegionWeb, "腹板", "Web"),
        (EditorKeys.MeshRegionFlangeTop, "上翼缘", "Top flange"),
        (EditorKeys.MeshRegionFlangeBottom, "下翼缘", "Bottom flange"),
        (EditorKeys.MeshRegionLipTop, "上卷边", "Top lip"),
        (EditorKeys.MeshRegionLipBottom, "下卷边", "Bottom lip"),
        (EditorKeys.MeshRegionCornerTopWeb, "上腹板圆角", "Top web corner"),
        (EditorKeys.MeshRegionCornerBottomWeb, "下腹板圆角", "Bottom web corner"),
        (EditorKeys.MeshRegionCornerTopLip, "上卷边圆角", "Top lip corner"),
        (EditorKeys.MeshRegionCornerBottomLip, "下卷边圆角", "Bottom lip corner"),
        (EditorKeys.K1CanvasHintPreset,
            "滚轮缩放 · 右键/中键平移 · 左键点选节点或板件 · 双击复位视图",
            "Wheel: zoom · Right/Middle drag: pan · Left click: select node/strip · Double-click: fit"),
        (EditorKeys.K1CanvasHintCustom,
            "自定义模式：选择工具可拖动节点，绘制节点点击放置，连接板件依次点击起止节点（右键结束连线）",
            "Custom mode: Select drags nodes · Add Node clicks canvas · Add Strip clicks start->end nodes (Right-click ends chain)"),

        (EditorKeys.K1CustomHeading, "自定义薄壁截面建模（中线节点与板件）", "Custom Thin-Walled Section Modeling (Midline Nodes & Strips)"),
        (EditorKeys.K1CustomDeclaredTopology, "声明拓扑", "Declared Topology"),
        (EditorKeys.K1CustomSnapStep, "捕捉步长 (mm)", "Grid Snap (mm)"),
        (EditorKeys.K1CustomDefaultThickness, "默认板厚 t (mm)", "Default Thickness t (mm)"),
        (EditorKeys.K1CustomDefaultRegion, "默认区域类型", "Default Region"),
        (EditorKeys.K1CustomUniformThickness, "统一板厚 (mm)", "Uniform t (mm)"),
        (EditorKeys.K1CustomApplyUniformThickness, "应用全部板件", "Apply All Strips"),
        (EditorKeys.K1CustomSubdivide, "细分所选板件", "Subdivide Strip"),
        (EditorKeys.K1CustomCloseLoop, "闭合首尾节点", "Close Loop"),
        (EditorKeys.K1CustomClearAll, "清空画布", "Clear All"),
        (EditorKeys.K1CustomStartersHeading, "快速自定义样例（直连核心 SectionMeshBuilder 校验）", "Quick Custom Starters (Validated by Core SectionMeshBuilder)"),
        (EditorKeys.K1StarterOpenC, "开口卷边槽", "Open C-Lip"),
        (EditorKeys.K1StarterClosedBox, "闭口矩形箱", "Closed Box"),
        (EditorKeys.K1StarterZ, "开口 Z 形", "Open Z"),
        (EditorKeys.K1StarterHat, "开口几字形", "Open Hat"),
        (EditorKeys.K1StarterInvalidDemo, "自相交错误样例", "Self-Intersect Demo"),
        (EditorKeys.CustomMeshInvalidSummary,
            "自定义草稿：{0} 节点，{1} 板件 | 存在 {2} 个几何/拓扑错误（详见诊断区）",
            "Custom draft: {0} nodes, {1} strips | {2} geometry/topology error(s) — see Diagnostics"),

        (EditorKeys.K1NodesHeading, "节点表（ID / X, Z mm / 自由度约束 u,v,w,r）", "Nodes (ID / X, Z mm / DOF u,v,w,r)"),
        (EditorKeys.K1StripsHeading, "板件条带表（ID / 拓扑连接 / 壁厚 t / 长度 / 区域）", "Plate Strips (ID / Connectivity / t / Length / Region)"),
        (EditorKeys.K1AddNode, "+ 添加节点", "+ Node"),
        (EditorKeys.K1RemoveNode, "- 删除所选节点", "- Del Node"),
        (EditorKeys.K1AddStrip, "+ 添加板件", "+ Strip"),
        (EditorKeys.K1RemoveStrip, "- 删除所选板件", "- Del Strip"),
        (EditorKeys.K1PresetReadonlyListNote,
            "预设模式为只读网格视图；点击顶部“复制当前预设至自定义”可编辑任意节点坐标、约束与单板厚度。",
            "Preset mode displays generated mesh read-only. Click 'Copy Preset to Custom' to edit individual nodes, DOFs, or strip thicknesses."),

        (EditorKeys.K1CoreTopologyHeading, "核心几何与拓扑诊断 [CORE · SectionGeometryValidator]", "Core Geometry & Topology [CORE · SectionGeometryValidator]"),
        (EditorKeys.K1CoreLivePreviewHeading, "实时薄壁截面属性预览 [CORE · 非 FSM 计算]", "Real-Time Section Preview [CORE · Not FSM]"),
        (EditorKeys.K1LivePreviewFormat,
            "A = {0} mm² | 形心 ({1}, {2}) mm | Ixx = {3} mm⁴ | Izz = {4} mm⁴",
            "A = {0} mm² | Centroid ({1}, {2}) mm | Ixx = {3} mm⁴ | Izz = {4} mm⁴"),
        (EditorKeys.K1LivePreviewStressFormat,
            "参考节点应力 σ（+受压）：{0} … {1} MPa",
            "Ref nodal σ (+comp): {0} … {1} MPa"),
        (EditorKeys.K1LivePreviewUnavailable,
            "实时截面属性暂不可用（请先修正几何或材料输入错误）。",
            "Live section properties unavailable (fix geometry or material errors first)."),
        (EditorKeys.K1TopologyDetailFormat,
            "拓扑：{0} | 连通分量：{1} | 环秩：{2} | 方向一致：{3} | 节点：{4} | 板件：{5} | 总长：{6} mm | 板宽：[{7}, {8}] mm | 包络：{9} × {10} mm",
            "Topology: {0} | Components: {1} | CycleRank: {2} | Oriented: {3} | Nodes: {4} | Strips: {5} | Midline: {6} mm | Strip L: [{7}, {8}] mm | Box: {9} × {10} mm"),
        (EditorKeys.K1TopologyUnavailable,
            "拓扑报告不可用。",
            "Topology report unavailable."),
        (EditorKeys.K1DiagnosticNone,
            "当前无几何或输入诊断错误。",
            "No active geometry or input diagnostics."),
        (EditorKeys.K1CoreContractBanner,
            "截面建模 · 网格、拓扑和截面属性",
            "Section modeling · Mesh, topology and section properties"),

        // K2-UI Scoped Internal FSM Verification
        (EditorKeys.K2BarLabel,
            "计算状态",
            "Analysis"),
        (EditorKeys.K2TabRunStatus,
            "计算状态",
            "Analysis status"),
        (EditorKeys.K2RunInternalBtn,
            "计算",
            "Run analysis"),
        (EditorKeys.K2CancelInternalBtn,
            "取消计算",
            "Cancel Run"),
        (EditorKeys.K2LoadBaseline100Btn,
            "R1 示例 t=1.00",
            "R1 Ex t=1.00"),
        (EditorKeys.K2LoadBaseline125Btn,
            "R1 示例 t=1.25",
            "R1 Ex t=1.25"),
        (EditorKeys.K2SyncUnitStressBtn,
            "同步 σref=1 MPa 轴力",
            "Sync σref=1 MPa Load"),
        (EditorKeys.K2OpenCurvesBtn,
            "查看曲线",
            "Curves"),
        (EditorKeys.K2OpenMode3DBtn,
            "查看三维模态",
            "3D Mode"),
        (EditorKeys.K2ProductionLockNotice,
            "按当前输入判定适用范围。计算前核对荷载、边界及预计矩阵阶数。",
            "Eligibility is based on the current input. Check the loads, end conditions and estimated matrix order before running."),
        (EditorKeys.K2AdmissionHeading,
            "计算可用性",
            "Analysis availability"),
        (EditorKeys.K2RunProgressHeading,
            "计算进度与结果来源",
            "Progress and result source"),
        (EditorKeys.K2RunDiagnosticsHeading,
            "运行诊断",
            "Run diagnostics"),
        (EditorKeys.K2SameRunPointsHeading,
            "当前结果与模态",
            "Current results and modes"),
        (EditorKeys.K2SameRunPointsHint,
            "选择有有效正根的点可查看对应模态。修改分析输入会使结果失效。",
            "Select a point with a valid positive root to view its mode. Changing analysis inputs invalidates the result."),
        (EditorKeys.K2NoRunDiagnostics,
            "当前无 K2 运行诊断。",
            "No K2 run diagnostics."),
        (EditorKeys.K2NoSameRunPoints,
            "尚无当前有效的 K2 Autonomous 计算结果。",
            "No current K2 Autonomous result attached."),

        (EditorKeys.K2StateIdle, "空闲", "Idle"),
        (EditorKeys.K2StateRunning, "计算中", "Running"),
        (EditorKeys.K2StateCancelling, "取消中", "Cancelling"),
        (EditorKeys.K2StateCompleted, "已完成", "Completed"),
        (EditorKeys.K2StateCancelled, "已取消", "Cancelled"),
        (EditorKeys.K2StateFailed, "失败/拒绝", "Failed"),
        (EditorKeys.K2StateStale, "已过期", "Stale"),

        (EditorKeys.K2ServiceUnavailable,
            "当前工作区无法使用受控计算服务（K2.Blocked）。",
            "The controlled analysis service is unavailable in this workspace (K2.Blocked)."),
        (EditorKeys.K2ReadOnlyBlocked,
            "只读参考数据集禁止运行内部计算。",
            "Read-only reference dataset cannot run internal analysis."),
        (EditorKeys.K2InputInvalidNotice,
            "当前编辑器输入无效，请先修正校验错误。",
            "Current editor input is invalid; fix validation errors first."),
        (EditorKeys.ShortWaveWarning, "最低认证值位于下边界，可能遗漏更短半波。", "Lowest certified sample at lower boundary. Shorter waves may be missing."),
        (EditorKeys.K2ReadyShort, "可计算", "Ready"),
        (EditorKeys.K2AdmissionAllowedFormat,
            "准入通过（{0}）：{1}",
            "Admitted ({0}): {1}"),
        (EditorKeys.K2AdmissionRejectedFormat,
            "准入拒绝（{0}）：{1}",
            "Rejected ({0}): {1}"),
        (EditorKeys.K2MemberAdmissionRejectedFormat,
            "当前构件实长工况未获准（{0}）。服务诊断见「计算状态」。",
            "This physical member case is outside the admitted scope ({0}). See Analysis status for the service diagnostic."),
        (EditorKeys.K2StageValidation, "校验输入", "Validating input"),
        (EditorKeys.K2StageAssembly, "组装矩阵", "Assembling matrices"),
        (EditorKeys.K2StageSolve, "求解特征值", "Solving eigenvalues"),
        (EditorKeys.K2SourceCalculated, "本机计算", "Calculated on this machine"),
        (EditorKeys.K2SourceRestored, "从工程恢复", "Restored from project"),
        (EditorKeys.K2ProgressStarting,
            "正在启动 K2 内部验证计算...",
            "Starting K2 internal verification analysis..."),
        (EditorKeys.K2ProgressCancelling,
            "正在取消计算，任何迟到结果将被拒绝...",
            "Cancelling analysis; any late result will be discarded..."),
        (EditorKeys.K2ProgressRunningFormat,
            "阶段：{0} · {1}% · {2}",
            "Stage: {0} · {1}% · {2}"),
        (EditorKeys.K2StatusIdleDefault,
            "尚未运行。",
            "No run yet."),
        (EditorKeys.K2StatusCompletedDefault,
            "K2 内部验证计算完成（Autonomous）。",
            "K2 internal verification completed (Autonomous)."),
        (EditorKeys.K2StatusRestoredSummaryFormat,
            "已恢复工程结果。共 {0} 个长度点，{1} 个可查看模态。",
            "Restored project results. {0} length points, {1} viewable modes."),
        (EditorKeys.K2StatusCompletedSummaryFormat,
            "计算完成。共 {0} 个长度点，{1} 个可查看模态。",
            "Analysis complete. {0} length points, {1} viewable modes."),
        (EditorKeys.K2StatusPartialSummary,
            "部分完成。{0}/{1} 个长度点有认证模态；无可用模态的长度（mm）：{2}。逐点原因见结果表。",
            "Partially completed. {0}/{1} stations have certified modes; unavailable lengths (mm): {2}. See the results table for each status."),
        (EditorKeys.K2StatusCancelledDefault,
            "计算已取消，未绑定任何结果，未回退参考数据。",
            "Analysis cancelled; no result was bound and no reference fallback occurred."),
        (EditorKeys.K2StatusFailedDefault,
            "计算失败或被拒绝，未绑定任何结果。",
            "Analysis failed or rejected; no result was bound."),
        (EditorKeys.K2StatusStaleDefault,
            "输入已修改，旧 K2 结果已失效，请重新计算。",
            "Inputs changed; previous K2 result is stale and requires recalculation."),
        (EditorKeys.K2StatusStaleReasonFormat,
            "已过期（{0}）：旧曲线与三维模态已清空，请重新计算。",
            "Stale ({0}): previous curve & 3D mode cleared; recalculate."),
        (EditorKeys.K2InvalidatedDuringRunNotice,
            "计算期间输入或工程状态变更，在途任务已取消并将丢弃迟到结果。",
            "Inputs or project changed during calculation; in-flight run cancelled and late results will be discarded."),
        (EditorKeys.K2LateResultDiscardedNotice,
            "已拒绝并丢弃迟到计算结果（版本/哈希或取消状态不匹配）。",
            "Rejected and discarded late calculation result (version/hash or cancellation mismatch)."),
        (EditorKeys.K2IdentityEmptyFormat,
            "未绑定 Autonomous 结果 | 丢弃迟到结果：{0}（工作区总丢弃：{1}）",
            "No bound Autonomous result | Late results discarded: {0} (workspace total: {1})"),
        (EditorKeys.K2IdentityActiveFormat,
            "{8} · {7} · 后端 {0} · 输入 {1} · 网格 {2} · 摘要 {3} · 用时 {4} · 迟到丢弃 {5}/{6}",
            "{8} · {7} · Backend {0} · Input {1} · Mesh {2} · Digest {3} · Elapsed {4} · Late results discarded {5}/{6}"),

        // K2-R2/R3 Parametric Scope & Sweep UX
        (EditorKeys.K2R2ScopeHeading,
            "早期卷边 C 型试算示例条件（K2-R2/R3）",
            "Earlier lipped-channel trial examples (K2-R2/R3)"),
        (EditorKeys.K2R2ScopeSectionLine,
            "截面：尖角等翼缘等卷边 LippedChannel（R=0），H=100–180、B=50–100、D=12–25（翼缘外表面至卷边自由端）、t=0.80–2.00 mm，B/H=0.30–0.85、D/B=0.12–0.35（含端点）；中线 Hm=H−t、Bm=B−t、Dm=D−t/2。",
            "Section: sharp equal-flange/lip LippedChannel (R=0), H=100–180, B=50–100, D=12–25 (outer flange face to lip tip), t=0.80–2.00 mm, B/H=0.30–0.85, D/B=0.12–0.35 (inclusive); midline Hm=H−t, Bm=B−t, Dm=D−t/2."),
        (EditorKeys.K2R2ScopeMeshLine,
            "cFSM 分解网格：每块直板等分 n=3–6（5 块板，共 5n 条带、5n+1 节点，全节点 U/V/W/R 自由，单纵向项 ≤124 自由度，圆角细分 0）。",
            "cFSM decomposition mesh: straight subdivisions n=3–6 per plate (5 plates, 5n strips, 5n+1 nodes, all U/V/W/R free, ≤124 DOFs for m=[1], corner subdivisions = 0)."),
        (EditorKeys.K2R2ScopeCaseLine,
            "工况：S-S、m=[1]；钢材 E=210000 MPa、ν=0.30、推导 G；形心均匀轴压 σref=1 MPa（Nref=A×1 MPa，Mx=Mz=0）；λ 无量纲，Ncr=λ·Nref。",
            "Case: S-S, m=[1]; steel E=210000 MPa, ν=0.30, derived G; uniform centroidal axial compression σref=1 MPa (Nref=A×1 MPa, Mx=Mz=0); λ dimensionless, Ncr=λ·Nref."),
        (EditorKeys.K2R2ScopeSweepLine,
            "扫描：半波长 a 为纵向一个半波（y ∈ [0, a]，mm，非构件实长 L），40–10000 mm 严格递增无重复、初始 2–60 点（对数生成含起止点，也保留合规显式序列）；默认请求 10 根并保留完整边界簇。",
            "Sweep: half-wavelength a = one longitudinal half-wave (y ∈ [0, a], mm, not member length L), strictly increasing unique in 40–10000 mm, initially 2–60 pts (log incl. endpoints or valid explicit list); default k=10 with full boundary clusters."),
        (EditorKeys.K2R2ScopeCompactHint,
            "K2-R2/R3 范围：尖角 LippedChannel（H 100–180 / B 50–100 / D 12–25 / t 0.80–2.00 mm，n=3–6，R=0）· 四工况（纯压/纯弯/压弯/拉弯，默认固定轴力 N0）· 半波长 a 40–10000 mm（初始 2–60 点）",
            "K2-R2/R3 Scope: Sharp LippedChannel (H 100–180 / B 50–100 / D 12–25 / t 0.80–2.00 mm, n=3–6, R=0) · 4 load cases (default fixed N0) · Half-wave a 40–10000 mm (initially 2–60 pts)"),
        (EditorKeys.K2R2LiveParamsSectionFormat,
            "当前几何：H/B/D/t = {0}/{1}/{2}/{3} mm · B/H = {4} · D/B = {5} · 中线 Hm/Bm/Dm = {6}/{7}/{8} mm · 网格 n={9}（{10} 条带 / {11} 节点 / {12} DOF，R={13} mm）",
            "Current geometry: H/B/D/t = {0}/{1}/{2}/{3} mm · B/H = {4} · D/B = {5} · midline Hm/Bm/Dm = {6}/{7}/{8} mm · mesh n={9} ({10} strips / {11} nodes / {12} DOFs, R={13} mm)"),
        (EditorKeys.K2R2LiveParamsOtherSection,
            "当前截面不是 LippedChannel 预设（其余工况保留 K1 编辑能力，K2-R2 准入将提示 K2.NotSupported）。",
            "Current section is not a LippedChannel preset (K1 editing remains available; K2-R2 admission will report K2.NotSupported)."),
        (EditorKeys.K2R2UnitStressSyncNeededFormat,
            "荷载提示：当前形心荷载与 σref=1 MPa（Nref = A = {0} N，Mx=Mz=0）不一致，可点击“同步 σref=1 MPa 轴力”。",
            "Load hint: current centroidal load differs from σref=1 MPa (Nref = A = {0} N, Mx=Mz=0); click 'Sync σref=1 MPa Load'."),
        (EditorKeys.K2ApplyLogSweepBtn,
            "生成对数扫描",
            "Generate Sweep"),

        // K2-R3 Four Load Cases, Combined Loading Paths, Sign Prompts & Reference Stress Preview
        (EditorKeys.K2R3LoadModeStructured,
            "K2-R3 四工况加载（推荐）",
            "K2-R3 Structured Load Cases"),
        (EditorKeys.K2R3LoadModeLegacy,
            "手工形心合力 / 节点应力（兼容 R1/R2）",
            "Manual Resultants / Nodal Stress (Legacy)"),
        (EditorKeys.K2R3LoadCaseLabel, "工况类型", "Load Case"),
        (EditorKeys.K2R3LoadCasePureCompression, "纯压", "Pure Compression"),
        (EditorKeys.K2R3LoadCasePureBending, "纯弯", "Pure Bending"),
        (EditorKeys.K2R3LoadCaseCompressionBending, "压弯", "Compression + Bending"),
        (EditorKeys.K2R3LoadCaseTensionBending, "拉弯", "Tension + Bending"),

        (EditorKeys.K2R3LoadingPathLabel, "组合加载路径", "Combined Loading Path"),
        (EditorKeys.K2R3PathFixedAxial, "固定轴力 N0（默认）", "Fixed Axial Force N0 (Default)"),
        (EditorKeys.K2R3PathProportional, "同比例加载（Nref / Mref）", "Proportional Loading (Nref / Mref)"),
        (EditorKeys.K2R3PathFixedHint,
            "固定轴力路径：N0 在全部半波长中保持恒定，仅放大归一化弯矩 Mref（max|σvar|=1 MPa），主结果为带符号 Mcr = λcr·Mref，Ncr = N0。",
            "Fixed axial path: N0 stays constant across all half-wavelengths while normalized Mref (max|σvar|=1 MPa) scales; primary result is signed Mcr = λcr·Mref with Ncr = N0."),
        (EditorKeys.K2R3PathProportionalHint,
            "同比例路径：参考 Nref 与 Mref 定义固定加载比例（弯矩符号由方向唯一确定），共同按 λcr 放大，输出 Ncr = λcr·Nref、Mcr = λcr·Mref。",
            "Proportional path: reference Nref and Mref define the load ratio (moment sign set solely by direction) and scale together by λcr, giving Ncr = λcr·Nref and Mcr = λcr·Mref."),

        (EditorKeys.K2R3BendingAxisLabel, "弯曲轴（形心几何轴）", "Bending Axis (Centroidal Geometric)"),
        (EditorKeys.K2R3AxisHorizontalX, "水平轴 x（Mx）", "Horizontal x-axis (Mx)"),
        (EditorKeys.K2R3AxisVerticalZ, "竖向轴 z（Mz）", "Vertical z-axis (Mz)"),
        (EditorKeys.K2R3BendingDirectionLabel, "弯曲方向", "Bending Direction"),
        (EditorKeys.K2R3DirPositive, "正向 (+1)", "Positive (+1)"),
        (EditorKeys.K2R3DirNegative, "负向 (−1)", "Negative (−1)"),

        (EditorKeys.K2R3SignHintAxial,
            "轴力符号：正值（+）表示受压，负值（−）表示受拉；默认输入单位 kN，内部规范单位 N。",
            "Axial sign: positive (+) = compression, negative (−) = tension; default input unit kN, canonical internal unit N."),
        (EditorKeys.K2R3SignHintMxPos,
            "弯曲提示（+Mx）：从 −y 向 +y 看（+x 向右，+z 向上），对称截面（Ixz=0）+z 侧受压、−z 侧受拉；非对称截面按完整惯性张量含 Ixz 耦合计算。",
            "Bending hint (+Mx): viewing −y→+y (+x right, +z up), for symmetric sections (Ixz=0) +z is compressed and −z is tensioned; unsymmetric sections retain full Ixz coupling."),
        (EditorKeys.K2R3SignHintMxNeg,
            "弯曲提示（−Mx）：从 −y 向 +y 看（+x 向右，+z 向上），对称截面（Ixz=0）−z 侧受压、+z 侧受拉；非对称截面按完整惯性张量含 Ixz 耦合计算。",
            "Bending hint (−Mx): viewing −y→+y (+x right, +z up), for symmetric sections (Ixz=0) −z is compressed and +z is tensioned; unsymmetric sections retain full Ixz coupling."),
        (EditorKeys.K2R3SignHintMzPos,
            "弯曲提示（+Mz）：从 −y 向 +y 看（+x 向右，+z 向上），对称截面（Ixz=0）+x 侧受拉、−x 侧受压；非对称截面按完整惯性张量含 Ixz 耦合计算。",
            "Bending hint (+Mz): viewing −y→+y (+x right, +z up), for symmetric sections (Ixz=0) +x is tensioned and −x is compressed; unsymmetric sections retain full Ixz coupling."),
        (EditorKeys.K2R3SignHintMzNeg,
            "弯曲提示（−Mz）：从 −y 向 +y 看（+x 向右，+z 向上），对称截面（Ixz=0）+x 侧受压、−x 侧受拉；非对称截面按完整惯性张量含 Ixz 耦合计算。",
            "Bending hint (−Mz): viewing −y→+y (+x right, +z up), for symmetric sections (Ixz=0) +x is compressed and −x is tensioned; unsymmetric sections retain full Ixz coupling."),
        (EditorKeys.K2R3PureCompressionAutoNote,
            "纯压由核心按当前中线面积自动生成 Nref = A × 1 MPa（M = 0，σref = +1 MPa 受压）。",
            "Pure compression auto-generates Nref = A × 1 MPa (M = 0, σref = +1 MPa compression) from the active midline mesh."),
        (EditorKeys.K2R3PureBendingAutoNote,
            "纯弯由核心按当前网格与所选轴/方向自动归一化带符号 Mref，使最大弯曲参考应力幅值 max|σvar| = 1 MPa（N = 0）。",
            "Pure bending auto-normalizes signed Mref on the active mesh and selected axis/direction so max|σvar| = 1 MPa (N = 0)."),

        (EditorKeys.K2R3FixedAxialForceLabel, "固定轴力 N0（{0}，+压/−拉）", "Fixed Axial Force N0 ({0}, +comp/−tens)"),
        (EditorKeys.K2R3RefAxialForceLabel, "参考轴力 Nref（{0}，+压/−拉）", "Ref Axial Force Nref ({0}, +comp/−tens)"),
        (EditorKeys.K2R3RefMomentMagLabel, "参考弯矩幅值 |Mref|（{0}，>0）", "Ref Moment |Mref| ({0}, >0)"),
        (EditorKeys.K2R3SignedRefMomentFormat,
            "等效带符号参考弯矩：{0} = {1}（方向与符号唯一绑定）",
            "Signed reference moment: {0} = {1} (direction sets sign uniquely)"),
        (EditorKeys.K2R3AvgStressHelperLabel, "辅助按平均轴向应力换算（MPa，+压/−拉）", "Helper: average axial stress (MPa, +comp/−tens)"),
        (EditorKeys.K2R3ApplyAvgStressBtn, "按当前 A 换算并保存 N0", "Convert via Current A → N0"),
        (EditorKeys.K2R3AvgStressReadoutFormat,
            "当前固定轴力等效平均应力：N0 / A = {0} MPa（A = {1} mm²）",
            "Current fixed axial average stress: N0 / A = {0} MPa (A = {1} mm²)"),
        (EditorKeys.K2R3AvgStressPreserveNote,
            "换算后保存 N0；后续修改截面尺寸或壁厚时保持 N0 不变，并自动重新计算 N0 / A。",
            "Saves N0 after one-time conversion; subsequent section edits keep N0 fixed and recompute N0 / A."),

        (EditorKeys.K2R3PreviewHeading,
            "实时参考应力预览 [IInternalFsmLoadingPreviewService]",
            "Live Reference Stress Preview [IInternalFsmLoadingPreviewService]"),
        (EditorKeys.K2R3PreviewUnavailable,
            "参考应力预览暂不可用（请先修正截面或荷载输入）。",
            "Reference stress preview unavailable (fix section or loading inputs first)."),
        (EditorKeys.K2R3PreviewServiceMissing,
            "K2.Blocked：当前构建未注入 IInternalFsmLoadingPreviewService，无法生成 K2-R3 归一化参考应力预览。",
            "K2.Blocked: IInternalFsmLoadingPreviewService is not injected in this build; cannot prepare K2-R3 normalized stress preview."),
        (EditorKeys.K2R3PreviewNormalizedLoadFormat,
            "规范化载荷：{0}",
            "Normalized load: {0}"),
        (EditorKeys.K2R3PreviewFixedStressFormat,
            "固定轴向应力 σ_fixed（N0 = {0}）：{1}",
            "Fixed axial stress σ_fixed (N0 = {0}): {1}"),
        (EditorKeys.K2R3PreviewVariableStressFormat,
            "可变参考应力 σ_variable：{0}",
            "Variable reference stress σ_variable: {0}"),
        (EditorKeys.K2R3PreviewNodeTableHint,
            "按当前网格真实节点 ID 对齐的参考应力（+受压，−受拉；不启动 Worker）：",
            "Reference nodal stresses aligned to active mesh node IDs (+comp, −tens; no Worker launched):"),
        (EditorKeys.K2R3ShowStressPreview, "应力预览", "Stress Preview"),

        (EditorKeys.K2R3PointStatusCertified, "已认证有效模态", "Certified modes"),
        (EditorKeys.K2R3PointStatusInitialCritical, "初始已临界", "Initial critical"),
        (EditorKeys.K2R3PointStatusInitialUnstable, "初始已失稳", "Initial unstable"),
        (EditorKeys.K2R3PointStatusInitialIndeterminate, "初态未确定", "Initial indeterminate"),
        (EditorKeys.K2R3PointStatusNoPositiveRoot, "未找到有效正根", "No positive root"),
        (EditorKeys.K2R3PointStatusUncertified, "未通过认证", "Uncertified"),
        (EditorKeys.K2R3StatusCompletedNoModesFormat,
            "全部 {0} 个半波长点均无正根。请核对轴力正负号、加载路径和应力分布。详见分点诊断。",
            "No positive roots at any of the {0} half-wavelengths. Check the axial sign, load path and stress distribution in the point diagnostics."),
        (EditorKeys.K2R3StatusNoCertifiedModesFormat,
            "没有可用的认证模态。{0}。请查看逐点诊断。",
            "No certified modes available. {0}. See individual point diagnostics."),
        (EditorKeys.K2R3ScopeLoadLine,
            "K2-R3 加载：纯压、纯弯、压弯、拉弯；组合工况默认固定轴力 N0（可选同比例 Nref/Mref）；形心几何轴 Mx/Mz（主轴 M11/M22 保持 A-01 锁定）。",
            "K2-R3 loading: Pure Compression, Pure Bending, Compression+Bending, Tension+Bending; combined cases default to Fixed N0 (optional Proportional Nref/Mref); centroidal Mx/Mz (M11/M22 remain A-01 locked)."),

        // K2-R3.2 Signed Scan Upper Limit, Range Boundary Prompt & Current Point Status
        (EditorKeys.K2R32SignedScanLimitFormat,
            "经签署扫描上限：正式内部通道支持半波长 a ∈ [40, {0}] mm（初始 2–{1} 点，全量 ≤{2} 点，自动加密 ≤{3} 轮，应用限时 3 分钟）；20,000 / 40,000 mm 等候选长波节点仅在 P3 独立验收签署后开放。",
            "Signed scan upper limit: formal internal channel supports half-wavelength a ∈ [40, {0}] mm (initial 2–{1} pts, total ≤{2} pts, ≤{3} auto-refinement passes, 3 min app limit); candidate long-wave nodes (20,000 / 40,000 mm) open only after P3 sign-off."),
        (EditorKeys.K2R32RangeBoundaryExceedsUpperFormat,
            "范围边界提示：当前列表上限 a_max = {0} mm 超出当前经签署上限 {1} mm；内部准入将拒收（保留 K1 编辑）。",
            "Range boundary notice: active a_max = {0} mm exceeds the signed upper limit {1} mm; internal admission will reject (K1 editing preserved)."),
        (EditorKeys.K2R32RangeBoundaryBelowLowerFormat,
            "范围边界提示：当前列表下限 a_min = {0} mm 低于经签署下限 40 mm；内部准入将拒收。",
            "Range boundary notice: active a_min = {0} mm is below the signed lower limit 40 mm; internal admission will reject."),
        (EditorKeys.K2R32RangeBoundaryCountOrOrderFormat,
            "范围边界提示：内部扫描需 2–{0} 个严格递增无重复半波长（当前 {1} 点）；内部准入将拒收。",
            "Range boundary notice: internal scan requires 2–{0} strictly increasing unique half-wavelengths (currently {1} pt(s)); internal admission will reject."),
        (EditorKeys.K2R32RangeBoundaryAtUpperFormat,
            "范围边界提示：当前扫描区间 [{0}, {1}] mm 已触及经签署上限 {2} mm；若最低值落于端点，将报告为扫描边界最小值而非内部谷值。",
            "Range boundary notice: active interval [{0}, {1}] mm reaches the signed upper limit {2} mm; any lowest value at an endpoint is reported as a scan boundary minimum, not an interior valley."),
        (EditorKeys.K2R32RangeBoundaryWithinSignedFormat,
            "范围边界提示：当前扫描区间 [{0}, {1}] mm 位于经签署范围 [40, {2}] mm 内；端点极小值仅记为扫描边界最小值，内部谷值须双侧有效点包围。",
            "Range boundary notice: active interval [{0}, {1}] mm is within signed bounds [40, {2}] mm; endpoint minima are reported as scan boundary minima, while interior valleys require certified bracketing."),
        (EditorKeys.K2R32CurrentPointStatusHeading,
            "当前选中点状态与长波分支证据",
            "Selected Point Status & Long-Wave Branch Evidence"),
        (EditorKeys.K2R32CurrentPointStatusNone,
            "当前未选中同次运行特征对；点击下方同次长度点或曲线有效点以查看状态并联动三维。",
            "No same-run eigenpair selected; click a same-run length point below or a valid curve sample to inspect status and sync 3D."),
        (EditorKeys.K2R32CurrentPointStatusFormat,
            "已选中：#{0}（idx {1}）· {2} = {3} mm · M{4} · 状态：{5} · 模态类别：未分类",
            "Selected: #{0} (idx {1}) · {2} = {3} mm · M{4} · Status: {5} · Mode class: Unclassified"),
        (EditorKeys.K2R32LongWaveBoundaryLowerTag,
            "扫描下边界最小值（非内部谷，无收敛状态）",
            "Lower scan boundary min (not valley; no convergence state)"),
        (EditorKeys.K2R32LongWaveBoundaryUpperTag,
            "扫描上边界最小值（非内部谷，无收敛状态）",
            "Upper scan boundary min (not valley; no convergence state)"),
        (EditorKeys.K2R32LongWaveInteriorTagFormat,
            "内部谷值（夹逼 [{0}, {1}] mm · 状态：{2}）",
            "Interior valley (bracket [{0}, {1}] mm · State: {2})"),
        (EditorKeys.K2R32LongWaveEndpointAlertFormat,
            "端点未判定：{0}（idx {1}，a = {2} mm，状态：{3}），保留点状态且禁止用邻近有效点替代。",
            "Undetermined endpoint: {0} (idx {1}, a = {2} mm, status: {3}); point status preserved, nearest valid point not substituted."),
        (EditorKeys.K2R32LongWaveLowerEndpointName, "扫描下边界端点", "Lower scan endpoint"),
        (EditorKeys.K2R32LongWaveUpperEndpointName, "扫描上边界端点", "Upper scan endpoint"),
        (EditorKeys.K2R32LongWaveBranchTagFormat,
            "分支 {0} · {1} · {2} · 依据 {3}（模态类别：未分类）",
            "Branch {0} · {1} · {2} · ref {3} (Mode class: Unclassified)"),
        (EditorKeys.K2R32LongWaveBranchUnassigned,
            "分支证据：未归属长波分支 / 未判定（模态类别保持未分类）",
            "Branch evidence: unassigned / undetermined (mode class remains Unclassified)"),
        (EditorKeys.K2R32LongWaveBehaviorUndetermined, "未判定", "Undetermined"),
        (EditorKeys.K2R32LongWaveBehaviorFlexural, "整体弯曲趋势（长波观测）", "Flexural trend (long-wave obs)"),
        (EditorKeys.K2R32LongWaveBehaviorTorsional, "整体扭转趋势（长波观测）", "Torsional trend (long-wave obs)"),
        (EditorKeys.K2R32LongWaveBehaviorFlexuralTorsional, "弯扭耦合趋势（长波观测）", "Flexural-torsional trend (long-wave obs)"),
        (EditorKeys.K2R32LongWaveContinuityMatched, "连续匹配", "Matched"),
        (EditorKeys.K2R32LongWaveContinuityAmbiguous, "换支歧义/待判定", "Ambiguous/unresolved"),
        (EditorKeys.K2R32LongWaveRegionConverged, "本轮收敛", "Converged"),
        (EditorKeys.K2R32LongWaveRegionBudgetLimited, "加密预算已用尽", "Budget limited"),
        (EditorKeys.K2R32LongWaveRegionIncomplete, "区间未完整包围", "Incomplete"));

    public static IEnumerable<string> AllKeys => typeof(EditorKeys)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!);
}
