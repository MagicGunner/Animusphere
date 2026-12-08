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
    public const string K2PointDiagnosticsHeading = "curves.k2.point_diagnostics_heading";
    public const string K2LoadPathFixedFormat = "curves.k2.load_path_fixed_format";
    public const string K2LoadPathProportionalFormat = "curves.k2.load_path_proportional_format";
    public const string K2StressFixedFormat = "curves.k2.stress_fixed_format";
    public const string K2StressFixedNone = "curves.k2.stress_fixed_none";
    public const string K2StressVariableFormat = "curves.k2.stress_variable_format";
    public const string K2StressTotalCriticalFormat = "curves.k2.stress_total_critical_format";
    public const string TooltipCriticalMoment = "curves.tooltip.critical_moment";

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
        (CurveKeys.K2PointDiagnosticsHeading, "逐半波长状态与诊断（无有效点留空且不可选）", "Per-Half-Wavelength Status & Diagnostics (Blank Points Unselectable)"),
        (CurveKeys.K2LoadPathFixedFormat, "加载路径：固定轴力（N0 = {0}；可变参考 {1}）", "Loading path: Fixed axial force (N0 = {0}; variable ref {1})"),
        (CurveKeys.K2LoadPathProportionalFormat, "加载路径：同比例加载（参考 {0}）", "Loading path: Proportional (reference {0})"),
        (CurveKeys.K2StressFixedFormat, "固定应力 σ_fixed：{0}", "Fixed stress σ_fixed: {0}"),
        (CurveKeys.K2StressFixedNone, "固定应力 σ_fixed：0 MPa（同比例路径无固定预载）", "Fixed stress σ_fixed: 0 MPa (no fixed preload)"),
        (CurveKeys.K2StressVariableFormat, "可变参考应力 σ_variable：{0}", "Variable ref stress σ_variable: {0}"),
        (CurveKeys.K2StressTotalCriticalFormat, "临界总应力 σ_total = σ_fixed + λcr·σ_variable：{0}", "Critical total stress σ_total = σ_fixed + λcr·σ_variable: {0}"),
        (CurveKeys.TooltipCriticalMoment, "临界弯矩 |Mcr| = {0} kN·m（{1}）", "Critical moment |Mcr| = {0} kN·m ({1})"),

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
        (CurveKeys.ExportPngTitle, "导出曲线图 (PNG)", "Export curve image (PNG)"));

    public static IEnumerable<string> AllKeys =>
        typeof(CurveKeys).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);
}
