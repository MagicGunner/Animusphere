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
    public const string AnalysisGenerateLogSweep = "editor.analysis.generate_log_sweep";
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
            "首版仅提供预设截面参数编辑（槽形、卷边槽形、矩形管、圆角方管 / ST170）。不提供通用的手工节点—条带编辑器。",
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
            "直段与圆角的细分数可独立加密。推荐网格密度待 P2 收敛研究后冻结。",
            "Straight and corner subdivisions can be refined independently. Recommended mesh densities will be frozen after P2 convergence studies."),

        (EditorKeys.MaterialHeading, "1. 材料（各向同性线弹性钢）", "1. Material (Isotropic Linear Elastic Steel)"),
        (EditorKeys.MaterialResetDefault, "重置为默认钢材（210000 MPa，ν=0.3）", "Reset Default Steel (210000 MPa, ν=0.3)"),
        (EditorKeys.MaterialId, "材料编号", "Material ID"),
        (EditorKeys.MaterialModulusUnit, "模量单位", "Modulus Unit"),
        (EditorKeys.MaterialName, "材料名称", "Material Name"),
        (EditorKeys.MaterialYoungsModulus, "杨氏模量 E（{0}）", "Youngs Modulus E ({0})"),
        (EditorKeys.MaterialPoisson, "泊松比 ν（-1 < ν < 0.5）", "Poisson’s ratio ν (-1 < ν < 0.5)"),
        (EditorKeys.MaterialExplicitGCheck, "校验显式剪切模量 G（检查一致性）", "Verify explicit shear modulus G (consistency checked)"),
        (EditorKeys.MaterialExplicitG, "显式 G（{0}）", "Explicit G ({0})"),

        (EditorKeys.SectionHeading, "2. 预设截面几何与网格离散", "2. Preset Section Geometry & Mesh Discretization"),
        (EditorKeys.SectionPresetType, "预设截面类型", "Preset Section Type"),
        (EditorKeys.SectionLengthUnit, "几何长度单位", "Geometry Length Unit"),
        (EditorKeys.SectionId, "截面编号", "Section ID"),
        (EditorKeys.SectionName, "截面名称", "Section Name"),
        (EditorKeys.SectionThickness, "壁厚 t（{0}）", "Wall Thickness t ({0})"),
        (EditorKeys.SectionLipLength, "外侧卷边长度 D（{0}）", "Outer Lip Length D ({0})"),
        (EditorKeys.SectionCornerRadius, "圆角半径 R（{0}）", "Corner Radius R ({0})"),
        (EditorKeys.SectionCornerBasis, "圆角半径基准", "Corner Radius Basis"),
        (EditorKeys.SectionStraightSubdivisions, "直段细分数（>= 1）", "Straight Subdivisions (>= 1)"),
        (EditorKeys.SectionCornerSubdivisions, "圆角细分数", "Corner Subdivisions"),
        (EditorKeys.SectionSt170Index, "ST170 厚度指数（20..60 => 2.0..6.0 mm）：", "ST170 Thickness Index (20..60 => 2.0..6.0 mm):"),
        (EditorKeys.SectionSt170Apply, "应用标准化 ST170", "Apply Standardized ST170"),
        (EditorKeys.SectionMeshCoarse, "网格：粗（4/4）", "Mesh: Coarse (4/4)"),
        (EditorKeys.SectionMeshStandard, "网格：标准（8/8）", "Mesh: Standard (8/8)"),
        (EditorKeys.SectionMeshFine, "网格：细（16/16）", "Mesh: Fine (16/16)"),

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
        (EditorKeys.AnalysisGenerateLogSweep, "生成对数扫描", "Generate Log Sweep"),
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
            "Signature Curve (HalfWavelength a, locked S-S, m=[1]): {0} points, range [{1}, {2}] mm, k = {3}"),
        (EditorKeys.AnalysisCanonicalMember,
            "一般边界构件（实际构件长度 L = {0} mm，端部 = {1}，纵向项 = [{2}]，k = {3}）",
            "General Boundary Member (PhysicalMemberLength L = {0} mm, BC = {1}, terms = [{2}], k = {3})"));

    public static IEnumerable<string> AllKeys => typeof(EditorKeys)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!);
}
