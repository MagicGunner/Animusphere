using Animusphere.Desktop.Localization;

namespace Animusphere.Desktop.Curves;

/// <summary>Localization keys owned by the curves module (prefix <c>curves.</c>).</summary>
public static class CurveKeys
{
    public const string ViewTitle = "curves.view.title";
    public const string ViewHint = "curves.view.hint";
    public const string PlotNoDataset = "curves.plot.no_dataset";

    public const string AxisHalfWavelength = "curves.axis.half_wavelength";
    public const string AxisMemberLength = "curves.axis.member_length";
    public const string AxisLoadFactor = "curves.axis.load_factor";
    public const string AxisCriticalMomentMag = "curves.axis.critical_moment_mag";
    public const string AxisLog = "curves.axis.log";
    public const string AxisLinear = "curves.axis.linear";

    public const string LegendHeading = "curves.legend.heading";
    public const string LegendMode = "curves.legend.mode";
    public const string LegendLocalMinimum = "curves.legend.local_minimum";
    public const string LegendLocalMinimumHint = "curves.legend.local_minimum_hint";
    public const string LegendDisclaimer = "curves.legend.disclaimer";

    public const string StatusValid = "curves.status.valid";
    public const string StatusFailed = "curves.status.failed";
    public const string StatusNotConverged = "curves.status.not_converged";
    public const string StatusMissing = "curves.status.missing";
    public const string StatusInitialCritical = "curves.status.initial_critical";
    public const string StatusInitialUnstable = "curves.status.initial_unstable";
    public const string StatusInitialIndeterminate = "curves.status.initial_indeterminate";
    public const string StatusNoPositiveRoot = "curves.status.no_positive_root";
    public const string StatusUncertified = "curves.status.uncertified";

    public const string TooltipPoint = "curves.tooltip.point";
    public const string TooltipLengthHalf = "curves.tooltip.length_half";
    public const string TooltipLengthMember = "curves.tooltip.length_member";
    public const string TooltipLoadFactor = "curves.tooltip.load_factor";
    public const string TooltipLoadFactorUntrusted = "curves.tooltip.load_factor_untrusted";
    public const string TooltipLoadFactorNa = "curves.tooltip.load_factor_na";
    public const string TooltipStatus = "curves.tooltip.status";
    public const string TooltipCluster = "curves.tooltip.cluster";
    public const string TooltipClusterUnknown = "curves.tooltip.cluster_unknown";
    public const string TooltipSynthetic = "curves.tooltip.synthetic";

    public const string ToolbarResetView = "curves.toolbar.reset_view";
    public const string ToolbarClearSelection = "curves.toolbar.clear_selection";
    public const string ToolbarLogX = "curves.toolbar.log_x";
    public const string ToolbarLogY = "curves.toolbar.log_y";
    public const string ToolbarShowMarkers = "curves.toolbar.show_markers";
    public const string ToolbarShowMinima = "curves.toolbar.show_minima";
    public const string SignatureOnly = "curves.toolbar.signature_only";
    public const string SignatureFull = "curves.signature.full";
    public const string SignatureLocal = "curves.signature.local";
    public const string SignatureRefine = "curves.signature.refine";
    public const string SignaturePassSummary = "curves.signature.pass_summary";
    public const string SignatureRegionSummary = "curves.signature.region_summary";
    public const string SignatureConverged = "curves.signature.converged";
    public const string SignatureBudgetLimited = "curves.signature.budget_limited";
    public const string SignatureIncomplete = "curves.signature.incomplete";
    public const string SignatureSweepSummary = "curves.signature.sweep_summary";
    public const string AxisCriticalStress = "curves.axis.critical_compressive_stress";
    public const string ToolbarPlotMoment = "curves.toolbar.plot_moment";
    public const string ToolbarExportCsv = "curves.toolbar.export_csv";
    public const string ToolbarExportJson = "curves.toolbar.export_json";
    public const string ToolbarExportPng = "curves.toolbar.export_png";

    public const string ProvenanceHeading = "curves.provenance.heading";
    public const string ProvenanceSource = "curves.provenance.source";
    public const string ProvenanceUnderlyingFrozen = "curves.provenance.underlying_frozen";
    public const string ProvenanceImportChannel = "curves.provenance.import_channel";
    public const string ProvenanceManifestVerified = "curves.provenance.manifest_verified";
    public const string ProvenanceVerifiedYes = "curves.provenance.verified_yes";
    public const string ProvenanceVerifiedNo = "curves.provenance.verified_no";
    public const string ProvenanceDataset = "curves.provenance.dataset";
    public const string ProvenanceModel = "curves.provenance.model";
    public const string ProvenanceDigest = "curves.provenance.digest";
    public const string ProvenanceUnits = "curves.provenance.units";
    public const string ProvenanceLengthKind = "curves.provenance.length_kind";
    public const string ProvenanceReadOnly = "curves.provenance.read_only";
    public const string ProvenanceEditable = "curves.provenance.editable";
    public const string ProvenanceVersion = "curves.provenance.version";
    public const string UnitsFixed = "curves.provenance.units_fixed";

    public const string SourceFrozenMatlab = "curves.source.frozen_matlab";
    public const string SourceExternalImport = "curves.source.external_import";
    public const string SourceSynthetic = "curves.source.synthetic";
    public const string SourceAutonomous = "curves.source.autonomous";
    public const string SourceInternalMatlab = "curves.source.internal_matlab";
    public const string SourceNone = "curves.source.none";

    public const string LengthKindHalfWavelength = "curves.length_kind.half_wavelength";
    public const string LengthKindMemberLength = "curves.length_kind.member_length";

    public const string BannerSynthetic = "curves.banner.synthetic";
    public const string BannerAutonomous = "curves.banner.autonomous";
    public const string ShortWaveWarning = "curves.longwave.short_wave_warning";
    public const string NodalStress = "curves.k2.nodal_stress";
    public const string BannerUnclassified = "curves.banner.unclassified";
    public const string BannerSolverLocked = "curves.banner.solver_locked";
    public const string BannerSolverLockedCode = "curves.banner.solver_locked_code";
    public const string BannerResultNotesHeading = "curves.banner.result_notes";
    public const string PlotHeaderUnclassified = "curves.plot.header_unclassified";

    public const string K2OpenMode3D = "curves.k2.open_mode3d";
    public const string K2CancelRun = "curves.k2.cancel_run";
    public const string K2SelectedModesHeading = "curves.k2.selected_modes_heading";
    public const string K2LengthPointsHeading = "curves.k2.length_points_heading";
    public const string K2EigenpairDetailFormat = "curves.k2.eigenpair_detail_format";
    public const string SelectedBucklingSummaryHeading = "curves.buckling.summary_heading";
    public const string SelectedBucklingContextFormat = "curves.buckling.context_format";
    public const string SelectedBucklingConvergenceFormat = "curves.buckling.convergence_format";
    public const string SelectedBucklingConvergenceNotEvaluated = "curves.buckling.convergence_not_evaluated";
    public const string SelectedBucklingFamilyUnidentifiedFormat = "curves.buckling.family_unidentified_format";
    public const string SelectedBucklingGlobalNeedsMemberLengthFormat = "curves.buckling.global_needs_member_length_format";
    public const string SelectedBucklingFamilyCriticalBasis = "curves.buckling.family_critical_basis";
    public const string K2PointDiagnosticsHeading = "curves.k2.point_diagnostics_heading";
    public const string K2LoadPathFixedFormat = "curves.k2.load_path_fixed_format";
    public const string K2LoadPathProportionalFormat = "curves.k2.load_path_proportional_format";
    public const string K2StressFixedFormat = "curves.k2.stress_fixed_format";
    public const string K2StressFixedNone = "curves.k2.stress_fixed_none";
    public const string K2StressVariableFormat = "curves.k2.stress_variable_format";
    public const string K2StressTotalCriticalFormat = "curves.k2.stress_total_critical_format";
    public const string TooltipCriticalMoment = "curves.tooltip.critical_moment";

    // K2-R3.2 Long-Wavelength Boundary Minima, Interior Valleys & Branch Evidence
    public const string LongWaveMinimaHeading = "curves.longwave.minima_heading";
    public const string LongWaveBoundaryMinimaHeading = "curves.longwave.boundary_minima_heading";
    public const string LongWaveInteriorValleysHeading = "curves.longwave.interior_valleys_heading";
    public const string LongWaveNoInteriorValley = "curves.longwave.no_interior_valley";
    public const string LongWaveBoundaryLowerStatus = "curves.longwave.boundary_lower_status";
    public const string LongWaveBoundaryUpperStatus = "curves.longwave.boundary_upper_status";
    public const string LongWaveBoundaryEndpointInvalid = "curves.longwave.boundary_endpoint_invalid";
    public const string LongWaveInteriorBracketInvalid = "curves.longwave.interior_bracket_invalid";
    public const string LongWaveEndpointUndeterminedFormat = "curves.longwave.endpoint_undetermined_format";
    public const string LongWaveLowerEndpointName = "curves.longwave.lower_endpoint_name";
    public const string LongWaveUpperEndpointName = "curves.longwave.upper_endpoint_name";
    public const string LongWaveInteriorDetailFormat = "curves.longwave.interior_detail_format";
    public const string LongWaveBoundaryDetailFormat = "curves.longwave.boundary_detail_format";
    public const string LongWaveBranchesHeading = "curves.longwave.branches_heading";
    public const string LongWaveClassificationDisclaimer = "curves.longwave.classification_disclaimer";
    public const string LongWaveBehaviorUndetermined = "curves.longwave.behavior_undetermined";
    public const string LongWaveBehaviorFlexural = "curves.longwave.behavior_flexural";
    public const string LongWaveBehaviorTorsional = "curves.longwave.behavior_torsional";
    public const string LongWaveBehaviorFlexuralTorsional = "curves.longwave.behavior_flexural_torsional";
    public const string LongWaveContinuityMatched = "curves.longwave.continuity_matched";
    public const string LongWaveContinuityAmbiguous = "curves.longwave.continuity_ambiguous";
    public const string LongWaveEvidenceRefFormat = "curves.longwave.evidence_ref_format";
    public const string LongWaveEvidenceRefMissing = "curves.longwave.evidence_ref_missing";
    public const string LongWaveClusterTagFormat = "curves.longwave.cluster_tag_format";
    public const string LongWaveSimpleRootTag = "curves.longwave.simple_root_tag";
    public const string LongWaveMetricInitial = "curves.longwave.metric_initial";
    public const string LongWaveMetricMacFormat = "curves.longwave.metric_mac_format";
    public const string LongWaveMetricSubspaceFormat = "curves.longwave.metric_subspace_format";
    public const string LongWaveMetricUnavailable = "curves.longwave.metric_unavailable";
    public const string LongWaveTrackSummaryFormat = "curves.longwave.track_summary_format";
    public const string LongWaveTrackOrderWarning = "curves.longwave.track_order_warning";
    public const string LongWaveSelectedMinimumFormat = "curves.longwave.selected_minimum_format";
    public const string LongWaveSelectedPointOrdinary = "curves.longwave.selected_point_ordinary";
    public const string LongWaveSelectedBranchFormat = "curves.longwave.selected_branch_format";
    public const string LongWaveSelectedBranchUnassigned = "curves.longwave.selected_branch_unassigned";
    public const string LegendBoundaryMinimum = "curves.legend.boundary_minimum";
    public const string LegendBoundaryMinimumHint = "curves.legend.boundary_minimum_hint";
    public const string TooltipBoundaryMinimum = "curves.tooltip.boundary_minimum";
    public const string TooltipInteriorValley = "curves.tooltip.interior_valley";
    public const string TooltipBranchEvidence = "curves.tooltip.branch_evidence";

    public const string StateNoResult = "curves.state.no_result";
    public const string StateStale = "curves.state.stale";
    public const string StateSyntheticBlocked = "curves.state.synthetic_blocked";
    public const string StateNoPoints = "curves.state.no_points";
    public const string StateMixedKinds = "curves.state.mixed_kinds";
    public const string StateNoPlottable = "curves.state.no_plottable";

    public const string SelectionNone = "curves.selection.none";
    public const string SelectionSelected = "curves.selection.selected";
    public const string SelectionRejected = "curves.selection.rejected";
    public const string SelectionNotSelectable = "curves.selection.not_selectable";
    public const string SelectionHint = "curves.selection.hint";

    public const string ExportDone = "curves.export.done";
    public const string ExportFailed = "curves.export.failed";
    public const string ExportUnavailable = "curves.export.unavailable";
    public const string ExportCsvTitle = "curves.export.csv_title";
    public const string ExportJsonTitle = "curves.export.json_title";
    public const string ExportPngTitle = "curves.export.png_title";

    // K2-R3.3 cFSM Decomposition Evidence & Separate Manual Annotation
    public const string CfsmComputedHeading = "curves.cfsm.computed_heading";
    public const string CfsmSolverBoundaryNotice = "curves.cfsm.solver_boundary_notice";
    public const string CfsmComputedDisclaimer = "curves.cfsm.computed_disclaimer";
    public const string CfsmNoSelectionNotice = "curves.cfsm.no_selection_notice";
    public const string CfsmSelectionKeyFormat = "curves.cfsm.selection_key_format";
    public const string CfsmStatusServiceUnavailable = "curves.cfsm.status_service_unavailable";
    public const string CfsmServiceUnavailableDetail = "curves.cfsm.service_unavailable_detail";
    public const string CfsmStatusLoading = "curves.cfsm.status_loading";
    public const string CfsmStatusAvailable = "curves.cfsm.status_available";
    public const string CfsmStatusUnclassified = "curves.cfsm.status_unclassified";
    public const string CfsmStatusNotSupported = "curves.cfsm.status_not_supported";
    public const string CfsmRounded = "curves.cfsm.rounded";
    public const string CfsmStatusRejected = "curves.cfsm.status_rejected";
    public const string CfsmStatusFailed = "curves.cfsm.status_failed";
    public const string CfsmClusterScopeFormat = "curves.cfsm.cluster_scope_format";
    public const string CfsmSimpleRootScopeFormat = "curves.cfsm.simple_root_scope_format";
    public const string CfsmClusterNoComponentNotice = "curves.cfsm.cluster_no_component_notice";
    public const string CfsmClusterMembersHeading = "curves.cfsm.cluster_members_heading";
    public const string CfsmComponentAvailableShort = "curves.cfsm.component_available_short";
    public const string CfsmComponentAbsentShort = "curves.cfsm.component_absent_short";
    public const string CfsmClusterComponentForbiddenShort = "curves.cfsm.cluster_component_forbidden_short";
    public const string CfsmGroupLocal = "curves.cfsm.group_local";
    public const string CfsmGroupDistortional = "curves.cfsm.group_distortional";
    public const string CfsmGroupGlobal = "curves.cfsm.group_global";
    public const string CfsmGroupOther = "curves.cfsm.group_other";
    public const string CfsmOtherSubspaceNote = "curves.cfsm.other_subspace_note";
    public const string CfsmBasisRankFormat = "curves.cfsm.basis_rank_format";
    public const string CfsmContributionsHeading = "curves.cfsm.contributions_heading";
    public const string CfsmProjectionHeading = "curves.cfsm.projection_heading";
    public const string CfsmProjectionMetricFormat = "curves.cfsm.projection_metric_format";
    public const string CfsmProjectionReferenceFormat = "curves.cfsm.projection_reference_format";
    public const string CfsmResidualFormat = "curves.cfsm.residual_format";
    public const string CfsmSubspaceAngleFormat = "curves.cfsm.subspace_angle_format";
    public const string CfsmSubspaceAngleAbsent = "curves.cfsm.subspace_angle_absent";
    public const string CfsmReliabilityReasonFormat = "curves.cfsm.reliability_reason_format";
    public const string CfsmDiagnosticsHeading = "curves.cfsm.diagnostics_heading";
    public const string CfsmReadFailedFormat = "curves.cfsm.read_failed_format";
    public const string CfsmRejectedKeyMismatchFormat = "curves.cfsm.rejected_key_mismatch_format";
    public const string CfsmRejectedLengthMismatchFormat = "curves.cfsm.rejected_length_mismatch_format";
    public const string CfsmRejectedModeMismatchFormat = "curves.cfsm.rejected_mode_mismatch_format";
    public const string CfsmRejectedMissingContributions = "curves.cfsm.rejected_missing_contributions";
    public const string CfsmRejectedUnexpectedContributions = "curves.cfsm.rejected_unexpected_contributions";
    public const string CfsmRejectedClusterMismatchFormat = "curves.cfsm.rejected_cluster_mismatch_format";
    public const string CfsmRejectedInvalidNumbers = "curves.cfsm.rejected_invalid_numbers";
    public const string CfsmManualHeading = "curves.cfsm.manual_heading";
    public const string CfsmManualDisclaimer = "curves.cfsm.manual_disclaimer";
    public const string CfsmManualDefaultUnclassified = "curves.cfsm.manual_default_unclassified";
    public const string CfsmManualSavedJudgmentFormat = "curves.cfsm.manual_saved_judgment_format";
    public const string CfsmManualSavedReasonFormat = "curves.cfsm.manual_saved_reason_format";
    public const string CfsmManualSavedTimestampFormat = "curves.cfsm.manual_saved_timestamp_format";
    public const string CfsmManualJudgmentLabel = "curves.cfsm.manual_judgment_label";
    public const string CfsmManualReasonLabel = "curves.cfsm.manual_reason_label";
    public const string CfsmManualReasonWatermark = "curves.cfsm.manual_reason_watermark";
    public const string CfsmManualReasonRequiredHint = "curves.cfsm.manual_reason_required_hint";
    public const string CfsmManualSaveButton = "curves.cfsm.manual_save_button";
    public const string CfsmManualSaveSucceededFormat = "curves.cfsm.manual_save_succeeded_format";
    public const string CfsmManualSaveFailedFormat = "curves.cfsm.manual_save_failed_format";
    public const string CfsmManualSaveStaleRejected = "curves.cfsm.manual_save_stale_rejected";
    public const string CfsmManualJudgmentUnclassified = "curves.cfsm.manual_judgment_unclassified";
    public const string CfsmManualJudgmentLocal = "curves.cfsm.manual_judgment_local";
    public const string CfsmManualJudgmentDistortional = "curves.cfsm.manual_judgment_distortional";
    public const string CfsmManualJudgmentGlobal = "curves.cfsm.manual_judgment_global";
    public const string CfsmManualJudgmentMixed = "curves.cfsm.manual_judgment_mixed";
    public const string CfsmManualJudgmentOther = "curves.cfsm.manual_judgment_other";
}

/// <summary>Bilingual (zh-CN / en) resources of the curves module.</summary>
public static class CurveCatalog
{
    public static LocalizationCatalog Create() => LocalizationCatalog.FromEntries(
        LocalizationModules.Curves,
        (CurveKeys.ViewTitle, "屈曲曲线", "Buckling curve"),
        (CurveKeys.ViewHint, "滚轮缩放（Shift 仅 Y，Ctrl 仅 X）· 拖动平移 · 双击重置 · 点击有效点选择", "Wheel zoom (Shift = Y only, Ctrl = X only) · drag to pan · double-click to reset · click a valid point to select"),
        (CurveKeys.PlotNoDataset, "没有可绘制的曲线", "Nothing to plot"),

        (CurveKeys.AxisHalfWavelength, "屈曲半波长 a (mm)", "Buckling Half-wavelength (mm)"),
        (CurveKeys.AxisMemberLength, "构件长度 L (mm)", "Member length L (mm)"),
        (CurveKeys.AxisLoadFactor, "荷载因子 λ（无量纲）", "Load factor λ (dimensionless)"),
        (CurveKeys.AxisCriticalMomentMag, "临界弯矩幅值 |Mcr| (kN·m)", "Critical moment |Mcr| (kN·m)"),
        (CurveKeys.AxisLog, "[对数]", "[log]"),
        (CurveKeys.AxisLinear, "[线性]", "[linear]"),

        (CurveKeys.LegendHeading, "图例（点击隐藏/显示）", "Legend (click to hide/show)"),
        (CurveKeys.LegendMode, "模态 {0}", "Mode {0}"),
        (CurveKeys.LegendLocalMinimum, "局部极小点", "Local minimum"),
        (CurveKeys.LegendLocalMinimumHint, "（仅指曲线形状）", "(curve shape only)"),
        (CurveKeys.LegendDisclaimer, "局部极小点不是屈曲\n模态标签。仅凭曲线\n形状不能判定局部、\n畸变或整体屈曲。", "Local minima are not a\nbuckling-mode label.\nCurve shape alone does\nnot identify local,\ndistortional or global\nbuckling."),

        (CurveKeys.StatusValid, "有效", "Valid"),
        (CurveKeys.StatusFailed, "失败", "Failed"),
        (CurveKeys.StatusNotConverged, "未收敛", "Not converged"),
        (CurveKeys.StatusMissing, "缺失", "Missing"),
        (CurveKeys.StatusInitialCritical, "初始已临界", "Initial critical"),
        (CurveKeys.StatusInitialUnstable, "初始已失稳", "Initial unstable"),
        (CurveKeys.StatusInitialIndeterminate, "初态未确定", "Initial indeterminate"),
        (CurveKeys.StatusNoPositiveRoot, "未找到有效正根", "No positive root"),
        (CurveKeys.StatusUncertified, "未通过认证", "Uncertified"),

        (CurveKeys.TooltipPoint, "模态 {0} · 长度序号 #{1}（原始索引 {2}）", "Mode {0} · length #{1} (index {2})"),
        (CurveKeys.TooltipLengthHalf, "半波长 a = {0} mm", "Half-wavelength a = {0} mm"),
        (CurveKeys.TooltipLengthMember, "构件长度 L = {0} mm", "Member length L = {0} mm"),
        (CurveKeys.TooltipLoadFactor, "荷载因子 λ = {0}", "Load factor λ = {0}"),
        (CurveKeys.TooltipLoadFactorUntrusted, "报告值 {0}（不可信）", "Reported value {0} (untrusted)"),
        (CurveKeys.TooltipLoadFactorNa, "荷载因子 = 无", "Load factor = n/a"),
        (CurveKeys.TooltipStatus, "状态：{0}", "Status: {0}"),
        (CurveKeys.TooltipCluster, "簇/基底：{0}", "Cluster/basis: {0}"),
        (CurveKeys.TooltipClusterUnknown, "簇/基底：未声明", "Cluster/basis: not declared"),
        (CurveKeys.TooltipSynthetic, "[合成数据]", "[Synthetic data]"),

        (CurveKeys.ToolbarResetView, "重置视图", "Reset view"),
        (CurveKeys.ToolbarClearSelection, "清除选点", "Clear selection"),
        (CurveKeys.ToolbarLogX, "X 轴对数", "Log X"),
        (CurveKeys.ToolbarLogY, "Y 轴对数", "Log Y"),
        (CurveKeys.ToolbarShowMarkers, "显示数据点", "Show markers"),
        (CurveKeys.ToolbarShowMinima, "显示局部极小点", "Show local minima"),
        (CurveKeys.SignatureOnly, "最低有效正根", "Lowest valid root"),
        (CurveKeys.SignatureFull, "恢复完整曲线", "Full curve"),
        (CurveKeys.SignatureLocal, "放大谷值", "Zoom to valley"),
        (CurveKeys.SignatureRefine, "加密选中谷值", "Refine selected valley"),
        (CurveKeys.SignaturePassSummary, "初始 {0} 点 · 加密 {1} 点 / {2} 轮", "Initial {0} points · {1} added in {2} passes"),
        (CurveKeys.SignatureRegionSummary, "谷值 {0} mm · [{1}, {2}] mm · {3}", "Valley {0} mm · [{1}, {2}] mm · {3}"),
        (CurveKeys.SignatureConverged, "本轮收敛", "Converged"),
        (CurveKeys.SignatureBudgetLimited, "加密预算已用尽", "Refinement budget reached"),
        (CurveKeys.SignatureIncomplete, "区间含无效点或极值未被夹住", "Unresolved bracket"),
        (CurveKeys.SignatureSweepSummary, "半波长 {0}–{1} mm · {2} 个实算长度点 · {3}", "Half-wavelength {0}–{1} mm · {2} solved lengths · {3}"),
        (CurveKeys.AxisCriticalStress, "临界压应力 (MPa)", "Buckling Stress (MPa)"),
        (CurveKeys.ToolbarPlotMoment, "纵轴 |Mcr| (kN·m)", "Y-Axis |Mcr| (kN·m)"),
        (CurveKeys.ToolbarExportCsv, "导出 CSV", "Export CSV"),
        (CurveKeys.ToolbarExportJson, "导出 JSON", "Export JSON"),
        (CurveKeys.ToolbarExportPng, "导出 PNG", "Export PNG"),

        (CurveKeys.ProvenanceHeading, "结果来源与单位", "Result source and units"),
        (CurveKeys.ProvenanceSource, "来源类型", "Source kind"),
        (CurveKeys.ProvenanceUnderlyingFrozen, "底层冻结身份", "Underlying frozen identity"),
        (CurveKeys.ProvenanceImportChannel, "导入渠道", "Import channel"),
        (CurveKeys.ProvenanceManifestVerified, "可信清单校验", "Trusted manifest"),
        (CurveKeys.ProvenanceVerifiedYes, "已通过发行版可信清单核验", "Verified against trusted release manifest"),
        (CurveKeys.ProvenanceVerifiedNo, "未通过/未声明可信清单核验", "Not verified against trusted manifest"),
        (CurveKeys.ProvenanceDataset, "数据集", "Dataset"),
        (CurveKeys.ProvenanceModel, "模型", "Model"),
        (CurveKeys.ProvenanceDigest, "结果摘要 (SHA-256)", "Result digest (SHA-256)"),
        (CurveKeys.ProvenanceUnits, "结果单位", "Result units"),
        (CurveKeys.ProvenanceLengthKind, "横轴含义", "Horizontal axis"),
        (CurveKeys.ProvenanceReadOnly, "只读参考结果", "Read-only reference result"),
        (CurveKeys.ProvenanceEditable, "当前项目结果", "Current project result"),
        (CurveKeys.ProvenanceVersion, "绑定的项目版本", "Bound project version"),
        (CurveKeys.UnitsFixed, "长度：mm；荷载因子：无量纲", "Length: mm; load factor: dimensionless"),

        (CurveKeys.SourceFrozenMatlab, "冻结 MATLAB 参考", "Frozen MATLAB reference"),
        (CurveKeys.SourceExternalImport, "外部导入", "External import"),
        (CurveKeys.SourceSynthetic, "合成（仅开发）", "Synthetic (development only)"),
        (CurveKeys.SourceAutonomous, "自主求解", "Autonomous solver"),
        (CurveKeys.SourceInternalMatlab, "内部 MATLAB 实验", "Internal MATLAB experiment"),
        (CurveKeys.SourceNone, "无", "None"),

        (CurveKeys.LengthKindHalfWavelength, "半波长（特征曲线）", "Half-wavelength (signature curve)"),
        (CurveKeys.LengthKindMemberLength, "构件实长", "Physical member length"),

        (CurveKeys.BannerSynthetic, "合成数据 — 仅用于开发演示，不是工程结果", "SYNTHETIC — development demonstration data, not an engineering result"),
        (CurveKeys.BannerAutonomous, "K2 自主求解结果（内部试算 · 未分类 · 生产主入口保持锁定）", "K2 Autonomous Result (Internal Verification · Unclassified · Public Production Entry Locked)"),
        (CurveKeys.ShortWaveWarning, "已认证采样点的最低值位于扫描下边界，短波区间可能未覆盖完整。该端点不是内部谷值。", "Lowest certified sample at the lower scan boundary. Shorter waves may be missing. This endpoint is not an interior valley."),
        (CurveKeys.NodalStress, "节点临界应力 (MPa) · 压为正", "Critical nodal stress (MPa) · compression positive"),
        (CurveKeys.BannerUnclassified, "未分类：本视图不对任何点作局部/畸变/整体归类，也不为极小点贴模态标签。", "Unclassified: this view assigns no local / distortional / global class to any point and puts no mode label on minima."),
        (CurveKeys.BannerSolverLocked, "求解器已锁定：Alpha-2 不运行分析，仅显示已附加且可追溯的结果。", "Solver locked: Alpha-2 runs no analysis and only shows an attached, traceable result."),
        (CurveKeys.BannerSolverLockedCode, "锁定码：{0}", "Lock code: {0}"),
        (CurveKeys.BannerResultNotesHeading, "结果自带说明", "Notice carried by the result"),
        (CurveKeys.PlotHeaderUnclassified, "未分类", "Unclassified"),
        (CurveKeys.K2OpenMode3D, "在三维模态视图中查看所选点", "Inspect Selected in 3D Mode"),
        (CurveKeys.K2CancelRun, "取消 K2 计算", "Cancel K2 Run"),
        (CurveKeys.K2SelectedModesHeading, "当前长度点的全部模态（含簇内特征对）", "Modes at Selected Length (Incl. Cluster)"),
        (CurveKeys.K2LengthPointsHeading, "同一次运行各长度点（最小正根）", "Same-Run Length Points (Min Positive Root)"),
        (CurveKeys.K2EigenpairDetailFormat, "{0} = {1} mm · 模态 #{2} · λ = {3} · Ncr = {4} N{5} · 残差 = {6} · 簇 = {7}", "{0} = {1} mm · Mode #{2} · λ = {3} · Ncr = {4} N{5} · res = {6} · cluster = {7}"),
        (CurveKeys.SelectedBucklingSummaryHeading, "所选普通 FSM 临界值与屈曲类型", "Selected ordinary FSM critical values and buckling families"),
        (CurveKeys.SelectedBucklingContextFormat, "{0} · 端部 {1} · 纵向项 {2}", "{0} · Ends {1} · Longitudinal terms {2}"),
        (CurveKeys.SelectedBucklingConvergenceFormat, "分析收敛状态 · {0}", "Analysis convergence · {0}"),
        (CurveKeys.SelectedBucklingConvergenceNotEvaluated, "未评估", "Not evaluated"),
        (CurveKeys.SelectedBucklingFamilyUnidentifiedFormat, "{0} · 未识别", "{0} · Unidentified"),
        (CurveKeys.SelectedBucklingGlobalNeedsMemberLengthFormat, "{0} · 未识别（需要构件实长与端部条件）", "{0} · Unidentified (requires physical member length and end conditions)"),
        (CurveKeys.SelectedBucklingFamilyCriticalBasis, "各类型的临界值需要独立验证。cFSM 参与度与人工标注见下方各自的面板。", "Family-specific critical values require independent verification. See the cFSM participation and manual annotation panels below when available."),
        (CurveKeys.K2PointDiagnosticsHeading, "逐半波长状态与诊断（无有效点留空且不可选）", "Per-Half-Wavelength Status & Diagnostics (Blank Points Unselectable)"),
        (CurveKeys.K2LoadPathFixedFormat, "加载路径：固定轴力（N0 = {0}；可变参考 {1}）", "Loading path: Fixed axial force (N0 = {0}; variable ref {1})"),
        (CurveKeys.K2LoadPathProportionalFormat, "加载路径：同比例加载（参考 {0}）", "Loading path: Proportional (reference {0})"),
        (CurveKeys.K2StressFixedFormat, "固定应力 σ_fixed：{0}", "Fixed stress σ_fixed: {0}"),
        (CurveKeys.K2StressFixedNone, "固定应力 σ_fixed：0 MPa（同比例路径无固定预载）", "Fixed stress σ_fixed: 0 MPa (no fixed preload)"),
        (CurveKeys.K2StressVariableFormat, "可变参考应力 σ_variable：{0}", "Variable ref stress σ_variable: {0}"),
        (CurveKeys.K2StressTotalCriticalFormat, "临界总应力 σ_total = σ_fixed + λcr·σ_variable：{0}", "Critical total stress σ_total = σ_fixed + λcr·σ_variable: {0}"),
        (CurveKeys.TooltipCriticalMoment, "临界弯矩 |Mcr| = {0} kN·m（{1}）", "Critical moment |Mcr| = {0} kN·m ({1})"),

        // K2-R3.2 Long-Wavelength Boundary Minima, Interior Valleys & Branch Evidence
        (CurveKeys.LongWaveMinimaHeading, "长波扫描极小值与边界状态", "Long-Wavelength Minima & Boundary Status"),
        (CurveKeys.LongWaveBoundaryMinimaHeading, "扫描边界最小值（非内部谷）", "Scan Boundary Minima (Not Interior Valleys)"),
        (CurveKeys.LongWaveInteriorValleysHeading, "内部谷值（两侧已认证点包围）", "Interior Valleys (Certified Bracket)"),
        (CurveKeys.LongWaveNoInteriorValley, "本次扫描未发布内部谷值（如最低值位于扫描边界、并列极小、断支或采样不足）；已保留全部实际点与诊断。", "No interior valley published in this scan (e.g. boundary minimum, tie, broken branch, or insufficient sampling); actual points and diagnostics preserved."),
        (CurveKeys.LongWaveBoundaryLowerStatus, "最低值位于扫描下边界（非内部谷，无收敛状态）", "Lowest value at lower scan boundary (not interior valley; no convergence state)"),
        (CurveKeys.LongWaveBoundaryUpperStatus, "最低值位于扫描上边界（非内部谷，无收敛状态）", "Lowest value at upper scan boundary (not interior valley; no convergence state)"),
        (CurveKeys.LongWaveBoundaryEndpointInvalid, "边界极小记录与请求端点或认证状态不匹配（未判定，禁止替代端点）", "Boundary minimum mismatches requested endpoint or certification (undetermined; endpoint not substituted)"),
        (CurveKeys.LongWaveInteriorBracketInvalid, "内部谷值缺少有效双侧已认证包围（未判定）", "Interior valley lacks valid certified bracket on both sides (undetermined)"),
        (CurveKeys.LongWaveEndpointUndeterminedFormat, "{0}（idx {1}，a = {2} mm）未能判定：{3}；保留实际点状态，禁止用邻近有效点冒充端点。", "{0} (idx {1}, a = {2} mm) undetermined: {3}; point status preserved, nearest valid point not substituted."),
        (CurveKeys.LongWaveLowerEndpointName, "扫描下边界端点", "Lower scan endpoint"),
        (CurveKeys.LongWaveUpperEndpointName, "扫描上边界端点", "Upper scan endpoint"),
        (CurveKeys.LongWaveInteriorDetailFormat, "夹逼 [{0}, {1}] mm（idx {2}..{3}）· 谷值状态：{4}", "Bracket [{0}, {1}] mm (idx {2}..{3}) · Valley state: {4}"),
        (CurveKeys.LongWaveBoundaryDetailFormat, "请求端点 idx {0} · λ = {1} · 不沿用内部谷收敛状态", "Requested endpoint idx {0} · λ = {1} · No interior valley convergence state"),
        (CurveKeys.LongWaveBranchesHeading, "长波分支跟踪与证据（不改变未分类状态）", "Long-Wavelength Branch Tracking & Evidence (Unclassified)"),
        (CurveKeys.LongWaveClassificationDisclaimer, "整体弯曲/扭转/弯扭判读属于 K2-R3.2 长波形状观测依据，产品模态类别沿用未分类（Unclassified）。", "Flexural / torsional / flexural-torsional observations are K2-R3.2 long-wave shape evidence only; product mode classification remains Unclassified."),
        (CurveKeys.LongWaveBehaviorUndetermined, "未判定（保留证据）", "Undetermined (evidence preserved)"),
        (CurveKeys.LongWaveBehaviorFlexural, "整体弯曲趋势（长波观测）", "Flexural trend (long-wave observation)"),
        (CurveKeys.LongWaveBehaviorTorsional, "整体扭转趋势（长波观测）", "Torsional trend (long-wave observation)"),
        (CurveKeys.LongWaveBehaviorFlexuralTorsional, "弯扭耦合趋势（长波观测）", "Flexural-torsional trend (long-wave observation)"),
        (CurveKeys.LongWaveContinuityMatched, "连续匹配", "Matched"),
        (CurveKeys.LongWaveContinuityAmbiguous, "换支歧义 / 待判定", "Ambiguous / unresolved"),
        (CurveKeys.LongWaveEvidenceRefFormat, "计算依据：{0}", "Evidence ref: {0}"),
        (CurveKeys.LongWaveEvidenceRefMissing, "计算依据：未声明（未判定）", "Evidence ref: not declared (undetermined)"),
        (CurveKeys.LongWaveClusterTagFormat, "完整根簇（{0} 个原模态，点击任一模态联动三维）", "Whole cluster ({0} original modes; click any mode for 3D)"),
        (CurveKeys.LongWaveSimpleRootTag, "孤立根（点击联动三维）", "Simple root (click for 3D)"),
        (CurveKeys.LongWaveMetricInitial, "首点无邻点指标（null）", "First point: no adjacent metric (null)"),
        (CurveKeys.LongWaveMetricMacFormat, "邻点 MAC = {0}", "Adj. MAC = {0}"),
        (CurveKeys.LongWaveMetricSubspaceFormat, "最大子空间主角 = {0} rad", "Max subspace angle = {0} rad"),
        (CurveKeys.LongWaveMetricUnavailable, "邻点指标：—", "Adjacent metric: —"),
        (CurveKeys.LongWaveTrackSummaryFormat, "{0} 个观测点 · {1} · 歧义 {2} · 根簇 {3}", "{0} obs · {1} · ambiguous {2} · clusters {3}"),
        (CurveKeys.LongWaveTrackOrderWarning, "分支轨道标识重复或原长度索引未递增（请核查证据）", "Duplicate track ID or non-ascending length indices (inspect evidence)"),
        (CurveKeys.LongWaveSelectedMinimumFormat, "当前点极值状态：{0}", "Selected point extremum: {0}"),
        (CurveKeys.LongWaveSelectedPointOrdinary, "当前点极值状态：已认证采样点（非已发布边界极小或内部谷）", "Selected point extremum: certified sample (not a published boundary min or interior valley)"),
        (CurveKeys.LongWaveSelectedBranchFormat, "当前点分支证据：{0} · {1} · {2} · 依据 {3}（模态类别：未分类）", "Selected point branch evidence: {0} · {1} · {2} · ref {3} (Mode class: Unclassified)"),
        (CurveKeys.LongWaveSelectedBranchUnassigned, "当前点分支证据：未归属长波分支 / 未判定（模态类别：未分类）", "Selected point branch evidence: unassigned / undetermined (Mode class: Unclassified)"),
        (CurveKeys.LegendBoundaryMinimum, "扫描边界最小值", "Scan boundary minimum"),
        (CurveKeys.LegendBoundaryMinimumHint, "（端点最低，非内部谷）", "(endpoint min, not valley)"),
        (CurveKeys.TooltipBoundaryMinimum, "扫描边界最小值：{0}", "Scan boundary min: {0}"),
        (CurveKeys.TooltipInteriorValley, "内部谷值：{0}", "Interior valley: {0}"),
        (CurveKeys.TooltipBranchEvidence, "分支：{0} · {1} · {2} · 依据 {3}", "Branch: {0} · {1} · {2} · ref {3}"),

        (CurveKeys.StateNoResult, "当前没有结果可绘制。未运行分析，也未附加参考结果。", "No result to plot. No analysis was run and no reference result is attached."),
        (CurveKeys.StateStale, "输入在结果生成后已修改，该结果已失效，不再绘制，选点已清除。", "Inputs changed after the result was produced. The stale result is no longer plotted and the selection was cleared."),
        (CurveKeys.StateSyntheticBlocked, "合成结果仅在显式开发模式下显示，当前不绘制。", "Synthetic results are shown only in explicit development mode and are not plotted."),
        (CurveKeys.StateNoPoints, "附加的结果不含逐长度分析点，无法绘制曲线。", "The attached result carries no per-length analysis points, so no curve can be drawn."),
        (CurveKeys.StateMixedKinds, "结果混合了半波长与构件实长，拒绝绘制到同一坐标轴。", "The result mixes half-wavelength and member length; it is refused rather than plotted on one axis."),
        (CurveKeys.StateNoPlottable, "结果中没有可绘制的有效点（仅有失败、未收敛或缺失点）。", "The result has no valid point to plot (only failed, not-converged or missing points)."),

        (CurveKeys.SelectionNone, "未选择模态点", "No mode point selected"),
        (CurveKeys.SelectionSelected, "已选择：长度序号 {0}（原始索引 {1}），模态 {2}", "Selected: length #{0} (original index {1}), mode {2}"),
        (CurveKeys.SelectionRejected, "工作区拒绝了该选点：{0}", "The workspace rejected the selection: {0}"),
        (CurveKeys.SelectionNotSelectable, "该点状态为“{0}”，不可选择。", "This point is “{0}” and cannot be selected."),
        (CurveKeys.SelectionHint, "选点使用原始长度索引与原始模态号，不按 λ 数值查找。", "Selection uses the original length index and original mode number, never a lookup by λ value."),

        (CurveKeys.ExportDone, "已导出：{0}", "Exported: {0}"),
        (CurveKeys.ExportFailed, "导出失败：{0}", "Export failed: {0}"),
        (CurveKeys.ExportUnavailable, "没有可导出的有效结果。", "There is no valid result to export."),
        (CurveKeys.ExportCsvTitle, "导出曲线数据 (CSV)", "Export curve data (CSV)"),
        (CurveKeys.ExportJsonTitle, "导出曲线数据 (JSON)", "Export curve data (JSON)"),
        (CurveKeys.ExportPngTitle, "导出曲线图 (PNG)", "Export curve image (PNG)"),

        // K2-R3.3 cFSM Decomposition Evidence & Separate Manual Annotation
        (CurveKeys.CfsmComputedHeading, "计算证据 · cFSM 模态分解", "Computed Evidence · cFSM Mode Decomposition"),
        (CurveKeys.CfsmSolverBoundaryNotice, "普通 FSM 特征值与振型独立保留，模态保持未分类。可在下方另作人工标注。", "Ordinary FSM eigenvalues and mode shapes remain available and unclassified. Record a separate manual annotation below."),
        (CurveKeys.CfsmComputedDisclaimer, "cFSM 参与度描述所选模态或根簇的投影。当前未独立求解 L/D/G 约束子空间，无法据此给出各类临界值。", "cFSM participation describes the selected mode or cluster. Independent L/D/G constrained solves have not been run. Family critical values are unavailable."),
        (CurveKeys.CfsmNoSelectionNotice, "请选择已认证屈曲模态点以查看 cFSM 分解证据。", "Select a certified buckling mode point to inspect cFSM decomposition evidence."),
        (CurveKeys.CfsmSelectionKeyFormat, "选点键：长度 #{0}（原索引 {1}）· M{2} · 簇 {3} · {4} · {5}/{6} · SHA {7} · v{8}", "Key: Length #{0} (idx {1}) · M{2} · cluster {3} · {4} · {5}/{6} · SHA {7} · v{8}"),
        (CurveKeys.CfsmStatusServiceUnavailable, "未接线（等待集成）", "Not wired (pending integration)"),
        (CurveKeys.CfsmServiceUnavailableDetail, "cFSM 证据工作区服务尚未注册；曲线与三维保持常规未分类查看。", "cFSM evidence workspace service is not registered; curves and 3D remain in ordinary unclassified view."),
        (CurveKeys.CfsmStatusLoading, "正在读取 cFSM 分解证据…", "Loading cFSM decomposition evidence…"),
        (CurveKeys.CfsmStatusAvailable, "分解证据可用（Available）", "Decomposition Available"),
        (CurveKeys.CfsmStatusUnclassified, "未分类（Unclassified）", "Unclassified"),
        (CurveKeys.CfsmStatusNotSupported, "超出支持范围（NotSupported）", "Not Supported"),
        (CurveKeys.CfsmRounded, "当前 cFSM 基底仅验证了尖角等翼缘卷边 C 型，未覆盖圆角截面。", "The cFSM basis is verified only for sharp equal-flange lipped C sections. Rounded corners are outside its scope."),
        (CurveKeys.CfsmStatusRejected, "已拒收过期或不匹配结果", "Stale or Mismatched Result Rejected"),
        (CurveKeys.CfsmStatusFailed, "读取失败", "Read Failed"),
        (CurveKeys.CfsmClusterScopeFormat, "重根/近根簇子空间（Cluster #{0} · 全部成员：{1}）— 基旋转不变簇贡献", "Repeated/near-root cluster subspace (Cluster #{0} · all members: {1}) — basis-rotation-invariant cluster participation"),
        (CurveKeys.CfsmSimpleRootScopeFormat, "孤立单根（M{0}）· {1}", "Isolated simple root (M{0}) · {1}"),
        (CurveKeys.CfsmClusterNoComponentNotice, "重根/近根簇不显示任意基向量的组分振型；点击下方簇成员可在三维查看该有序模态的真实振型。", "Cluster results do not display arbitrary basis component shapes; click any member below to inspect its real ordered 3D mode shape."),
        (CurveKeys.CfsmClusterMembersHeading, "簇内全部原始模态（点击切换真实三维）", "All cluster original modes (click for real 3D shape)"),
        (CurveKeys.CfsmComponentAvailableShort, "单根组分向量可用（三维端可视化缩放）", "Component vectors available (3D visual scaling)"),
        (CurveKeys.CfsmComponentAbsentShort, "未提供单根组分向量（保持缺省）", "Component vectors absent (omitted)"),
        (CurveKeys.CfsmClusterComponentForbiddenShort, "簇结果禁显组分向量", "Component vector disabled for cluster"),
        (CurveKeys.CfsmGroupLocal, "局部屈曲 (L)", "Local (L)"),
        (CurveKeys.CfsmGroupDistortional, "畸变屈曲 (D)", "Distortional (D)"),
        (CurveKeys.CfsmGroupGlobal, "整体屈曲 (G)", "Global (G)"),
        (CurveKeys.CfsmGroupOther, "其他子空间 (O)", "Other subspace (O)"),
        (CurveKeys.CfsmOtherSubspaceNote, "仅对应冻结 CUFSM 同义 Other 子空间，与重构残差分开列示。", "Corresponds strictly to the frozen CUFSM cognate Other subspace; separate from reconstruction residual."),
        (CurveKeys.CfsmBasisRankFormat, "基秩 rank = {0}", "Basis rank = {0}"),
        (CurveKeys.CfsmContributionsHeading, "子空间贡献（所签度量百分数）", "Subspace participation (signed metric %)"),
        (CurveKeys.CfsmProjectionHeading, "投影度量、重构残差与可信依据", "Projection metric, reconstruction residual & reliability"),
        (CurveKeys.CfsmProjectionMetricFormat, "度量：{0} · 基配置：{1} · 阈值版本：{2}", "Metric: {0} · Basis: {1} · Tolerance: {2}"),
        (CurveKeys.CfsmProjectionReferenceFormat, "方法版本：{0} · 参考提交：{1}", "Method: {0} · Reference commit: {1}"),
        (CurveKeys.CfsmResidualFormat, "相对重构残差（独立于贡献与特征残差）：{0}", "Relative reconstruction residual (separate from participation & eigen residual): {0}"),
        (CurveKeys.CfsmSubspaceAngleFormat, "可信子空间最大主角：{0} rad", "Maximum trusted subspace angle: {0} rad"),
        (CurveKeys.CfsmSubspaceAngleAbsent, "可信子空间最大主角：—（未提供，禁止以 0 代替缺测）", "Maximum trusted subspace angle: — (absent; never reported as 0)"),
        (CurveKeys.CfsmReliabilityReasonFormat, "可信依据：{0}", "Reliability reason: {0}"),
        (CurveKeys.CfsmDiagnosticsHeading, "分解与校验诊断", "Decomposition & validation diagnostics"),
        (CurveKeys.CfsmReadFailedFormat, "读取 cFSM 证据失败：{0}", "Failed to read cFSM evidence: {0}"),
        (CurveKeys.CfsmRejectedKeyMismatchFormat, "拒收过期/跨选点响应：返回键 {0} 与当前选点键 {1} 不一致。", "Rejected stale/mismatched response: returned key {0} does not match active key {1}."),
        (CurveKeys.CfsmRejectedLengthMismatchFormat, "拒收结果：分解原长度索引 {0} 与选点原长度索引 {1} 不一致。", "Rejected result: decomposition length index {0} does not match selection length index {1}."),
        (CurveKeys.CfsmRejectedModeMismatchFormat, "拒收结果：分解原始模态列表未包含当前选点模态 M{0}。", "Rejected result: decomposition mode list does not include selected mode M{0}."),
        (CurveKeys.CfsmRejectedMissingContributions, "拒收结果：Available 状态缺少子空间贡献数据。", "Rejected result: Available status has no subspace contributions."),
        (CurveKeys.CfsmRejectedUnexpectedContributions, "拒收结果：未分类或不支持状态不得携带子空间贡献数值。", "Rejected result: Unclassified or NotSupported status must not carry participation contributions."),
        (CurveKeys.CfsmRejectedClusterMismatchFormat, "拒收结果：分解簇 ID ({0}) 与选点键簇标识 ({1}) 不一致。", "Rejected result: decomposition cluster ID ({0}) does not match selection key cluster ({1})."),
        (CurveKeys.CfsmRejectedInvalidNumbers, "拒收结果：分解包含非有限或非法数值。", "Rejected result: decomposition contains non-finite or invalid numerical values."),
        (CurveKeys.CfsmManualHeading, "人工标注 · 操作者判断（与计算证据分开）", "Manual Annotation · Operator Judgment (Separate from Computed Evidence)"),
        (CurveKeys.CfsmManualDisclaimer, "人工判断需显式选择并填写依据；证据不足时请保留“未分类”。人工标注单独持久与导出，不改变普通 FSM 分类与规范准入。", "Manual judgment requires explicit selection and rationale; keep Unclassified when evidence is insufficient. Stored/exported separately without altering FSM solver class or design admission."),
        (CurveKeys.CfsmManualDefaultUnclassified, "已保存人工标注：无（默认保留：未分类 Unclassified）", "Saved manual annotation: None (defaults to Unclassified)"),
        (CurveKeys.CfsmManualSavedJudgmentFormat, "已保存人工标注：{0}", "Saved manual annotation: {0}"),
        (CurveKeys.CfsmManualSavedReasonFormat, "人工判断依据：{0}", "Manual rationale: {0}"),
        (CurveKeys.CfsmManualSavedTimestampFormat, "记录时间：{0}", "Recorded: {0}"),
        (CurveKeys.CfsmManualJudgmentLabel, "人工判断类别", "Manual judgment"),
        (CurveKeys.CfsmManualReasonLabel, "判断依据（必填）", "Rationale (required)"),
        (CurveKeys.CfsmManualReasonWatermark, "输入判断依据，例如子空间贡献、三维形状观测或证据不足原因…", "Enter rationale, e.g. subspace participation, 3D mode inspection, or why evidence is insufficient…"),
        (CurveKeys.CfsmManualReasonRequiredHint, "请填写非空判断依据后再记录人工判断（允许选择“未分类”并说明证据不足）。", "Enter a non-empty rationale before saving (selecting Unclassified with a reason is permitted)."),
        (CurveKeys.CfsmManualSaveButton, "记录人工判断", "Save Manual Judgment"),
        (CurveKeys.CfsmManualSaveSucceededFormat, "已记录人工标注：{0}（计算证据与普通求解分类保持不变）", "Saved manual annotation: {0} (computed evidence and solver class unchanged)"),
        (CurveKeys.CfsmManualSaveFailedFormat, "保存人工标注失败：{0}", "Failed to save manual annotation: {0}"),
        (CurveKeys.CfsmManualSaveStaleRejected, "当前选点或工程版本已变更，已拒收过期人工标注提交。", "Selection or project version changed; stale manual annotation submission rejected."),
        (CurveKeys.CfsmManualJudgmentUnclassified, "未分类 (Unclassified · 默认)", "Unclassified (default)"),
        (CurveKeys.CfsmManualJudgmentLocal, "局部屈曲 (Local)", "Local"),
        (CurveKeys.CfsmManualJudgmentDistortional, "畸变屈曲 (Distortional)", "Distortional"),
        (CurveKeys.CfsmManualJudgmentGlobal, "整体屈曲 (Global)", "Global"),
        (CurveKeys.CfsmManualJudgmentMixed, "混合屈曲 (Mixed)", "Mixed"),
        (CurveKeys.CfsmManualJudgmentOther, "其他 (Other)", "Other"));

    public static IEnumerable<string> AllKeys =>
        typeof(CurveKeys).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);
}
