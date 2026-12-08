using Animusphere.Desktop.Localization;

namespace Animusphere.Desktop.Modes.Localization;

/// <summary>
/// Bilingual (<c>zh-CN</c> / <c>en</c>) localization catalog for the ALPHA-M 3D buckling mode module.
/// Registered in DI via <c>services.AddLocalizationCatalog(ModesCatalog.Create())</c>.
/// </summary>
public static class ModesCatalog
{
    public static LocalizationCatalog Create() => LocalizationCatalog.FromEntries(
        LocalizationModules.Modes,
        // Header & camera presets
        (ModesKeys.Header.Title, "三维屈曲模态视图", "3D Buckling Mode View"),
        (ModesKeys.Header.Subtitle, "仅消费同一选点键解析的特征对 · 复用 Task F 重构与软件光栅化", "Single-source eigenpair consumer · Task F reconstruction & CPU rasterizer"),
        (ModesKeys.Header.ResetView, "重置视角 (R)", "Reset View (R)"),
        (ModesKeys.Header.PresetIsometric, "等轴测", "Isometric"),
        (ModesKeys.Header.PresetFront, "截面 (-y→+y)", "Section (-y→+y)"),
        (ModesKeys.Header.PresetSide, "侧视 (+x)", "Side (+x)"),
        (ModesKeys.Header.PresetTop, "俯视 (+z)", "Top (+z)"),
        (ModesKeys.Header.PresetCloseEnd, "端部特写", "End Close-Up"),

        // Section headers
        (ModesKeys.Section.Provenance, "1. 同源特征对与分类状态", "1. Single-Source Eigenpair & Classification"),
        (ModesKeys.Section.Display, "2. 重构采样、网格与变形倍率", "2. Sampling, Mesh & Deformation Scale"),
        (ModesKeys.Section.Colormap, "3. 颜色映射、坐标轴与切片", "3. Colormap, Axes & Slice"),
        (ModesKeys.Section.Animation, "4. 谐波模态动画", "4. Harmonic Mode Animation"),
        (ModesKeys.Section.Export, "5. 带来源 PNG 导出与交互", "5. Provenance PNG Export & Controls"),

        // Labels
        (ModesKeys.Label.SourceFormat, "数据来源：{0}", "Source: {0}"),
        (ModesKeys.Label.DatasetModelFormat, "数据集 / 模型：{0} / {1}", "Dataset / Model: {0} / {1}"),
        (ModesKeys.Label.DigestFormat, "结果摘要：{0}", "Result Digest: {0}"),
        (ModesKeys.Label.SelectionFormat, "选点键：长度 #{0}（原索引 {1}） · 模态 #{2} · 工程 v{3}", "Selection Key: Length #{0} (idx {1}) · Mode #{2} · Project v{3}"),
        (ModesKeys.Label.LengthHalfWaveFormat, "半波长 a = {0} mm（非构件实长）", "Half-wavelength a = {0} mm (not physical member length)"),
        (ModesKeys.Label.LengthPhysicalFormat, "构件实长 L = {0} mm", "Physical length L = {0} mm"),
        (ModesKeys.Label.LoadFactorFormat, "荷载因子 λ = {0}（无量纲）", "Load factor λ = {0} (dimensionless)"),
        (ModesKeys.Label.CriticalLoadFormat, "临界轴力 Ncr = {0} N · 残差 = {1}", "Critical force Ncr = {0} N · Residual = {1}"),
        (ModesKeys.Label.CriticalLoadsSignedFormat, "临界内力：{0} · 残差 = {1}", "Critical loads: {0} · Residual = {1}"),
        (ModesKeys.Label.LoadPathFixedFormat, "加载路径：固定轴力 N0 = {0}", "Loading path: Fixed axial N0 = {0}"),
        (ModesKeys.Label.LoadPathProportionalFormat, "加载路径：同比例加载（{0}）", "Loading path: Proportional ({0})"),
        (ModesKeys.Label.StressFixedFormat, "固定应力 σ_fixed：{0}", "Fixed stress σ_fixed: {0}"),
        (ModesKeys.Label.StressFixedNone, "固定应力 σ_fixed：0 MPa（无固定预载）", "Fixed stress σ_fixed: 0 MPa (none)"),
        (ModesKeys.Label.StressVariableFormat, "可变参考 σ_variable：{0}", "Variable ref σ_variable: {0}"),
        (ModesKeys.Label.StressTotalCriticalFormat, "临界总应力 σ_total：{0}", "Critical total σ_total: {0}"),
        (ModesKeys.Label.RunBindingFormat, "同次运行绑定：输入 {0} · 网格 {1}", "Same-run binding: Input {0} · Mesh {1}"),
        (ModesKeys.Label.EndConditionFormat, "端部边界：{0}", "End condition: {0}"),
        (ModesKeys.Label.TermsFormat, "纵向项集：[{0}]", "Longitudinal terms: [{0}]"),
        (ModesKeys.Label.UnitsFormat, "单位说明：{0}", "Units: {0}"),
        (ModesKeys.Label.ClusterUnknown, "簇/基标识：未知（null）；相邻点同序号不代表同一物理分支", "Cluster/Basis ID: unknown (null); adjacent indices do not imply the same physical branch"),
        (ModesKeys.Label.ClusterKnownFormat, "簇/基标识：{0}（单向量仅代表子空间一组基）", "Cluster/Basis ID: {0} (single vector represents one subspace basis)"),
        (ModesKeys.Label.ClassificationFormat, "分类状态：{0} — {1}", "Classification: {0} — {1}"),
        (ModesKeys.Label.DesignLockNotice, "未完成工程与分类认证：禁止作为规范承载力设计输入", "Unverified for engineering design: forbidden as design-code input"),
        (ModesKeys.Label.MeshSummaryFormat, "网格：{0} 节点 / {1} 条带 / {2} 三角形", "Mesh: {0} nodes / {1} strips / {2} triangles"),

        (ModesKeys.Label.SamplingDensity, "Task F 显示采样密度", "Task F sampling density"),
        (ModesKeys.Label.ReverseEndDisplay, "S-C 反向端部显示映射 (y→L-y, dY→-dY)", "Reverse S-C end display mapping (y→L-y, dY→-dY)"),
        (ModesKeys.Label.DisplayMode, "曲面与网格显示模式", "Surface & mesh display mode"),
        (ModesKeys.Label.ShowNodes, "显示节点", "Show nodes"),
        (ModesKeys.Label.ShowUndeformed, "叠加未变形线框", "Undeformed overlay"),
        (ModesKeys.Label.DeformationScale, "变形放大倍率", "Deformation scale"),
        (ModesKeys.Label.ModeSignPos, "+1（正向模态）", "+1 (Positive mode)"),
        (ModesKeys.Label.ModeSignNeg, "-1（反向模态）", "-1 (Negative mode)"),
        (ModesKeys.Label.ToggleSignToNeg, "切换为负向模态 (-1)", "Flip to Negative Mode (-1)"),
        (ModesKeys.Label.ToggleSignToPos, "切换为正向模态 (+1)", "Flip to Positive Mode (+1)"),

        (ModesKeys.Label.Colormap, "色带", "Colormap"),
        (ModesKeys.Label.Component, "位移分量", "Component"),
        (ModesKeys.Label.Projection, "相机投影", "Projection"),
        (ModesKeys.Label.ShowTriad, "角落坐标 Triad", "Corner triad"),
        (ModesKeys.Label.ShowAxes, "构件原点坐标轴", "World axes"),
        (ModesKeys.Label.ShowSlice, "启用纵向切片 (y/L)", "Longitudinal slice (y/L)"),
        (ModesKeys.Label.SlicePosition, "切片位置", "Slice position"),
        (ModesKeys.Label.SliceRatioFormat, "y/L = {0} ({1} mm)", "y/L = {0} ({1} mm)"),

        (ModesKeys.Label.AnimPlay, "播放模态动画", "Play Animation"),
        (ModesKeys.Label.AnimPause, "暂停模态动画", "Pause Animation"),
        (ModesKeys.Label.AnimSpeed, "动画频率", "Animation speed"),
        (ModesKeys.Label.AnimStatic, "静态 (×1.00)", "Static (×1.00)"),
        (ModesKeys.Label.AnimPhaseFormat, "sin(ωt) = {0}", "sin(ωt) = {0}"),

        (ModesKeys.Label.ExportViewportPng, "导出 1080p 视口 PNG", "Export 1080p Viewport PNG"),
        (ModesKeys.Label.ExportPanelPng, "导出完整视图 PNG", "Export Full View PNG"),
        (ModesKeys.Label.ExportReady, "导出 PNG 自动嵌入来源、单位与未分类标识；同秒连续导出自动编号防覆盖", "Exported PNG embeds provenance, units & unclassified status; same-second exports auto-number without overwrite"),
        (ModesKeys.Label.ExportViewportSuccessFormat, "已导出带来源 1080p 视口 PNG：{0}", "Exported provenance-stamped 1080p viewport PNG: {0}"),
        (ModesKeys.Label.ExportPanelSuccessFormat, "已导出完整视图 PNG：{0}", "Exported full view PNG: {0}"),
        (ModesKeys.Label.InteractionHint, "交互：左键拖动=旋转；右键/中键/Shift+左键=平移；滚轮=缩放；双击或按 R=重置视角；悬停=条带拾取。", "Controls: Left-drag = orbit; Right/Middle/Shift+Left = pan; Wheel = zoom; Double-click or R = reset view; Hover = strip pick."),

        // Legend
        (ModesKeys.Legend.Magnitude, "位移幅值 |u| (相对)", "Magnitude |u| (rel.)"),
        (ModesKeys.Legend.Ux, "横向位移 Ux (相对)", "Lateral Ux (rel.)"),
        (ModesKeys.Legend.Uy, "纵向位移 Uy (相对)", "Longitudinal Uy (rel.)"),
        (ModesKeys.Legend.Uz, "竖向位移 Uz (相对)", "Vertical Uz (rel.)"),
        (ModesKeys.Legend.RelativeNote, "无量纲相对振型", "Dimensionless relative shape"),

        // Options
        (ModesKeys.Option.DensityStandard, "标准采样（12 段/半波 × 2 横向段）", "Standard (12 long × 2 trans)"),
        (ModesKeys.Option.DensityFine, "精细采样（20 段/半波 × 4 横向段）", "Fine (20 long × 4 trans)"),
        (ModesKeys.Option.DensityHigh, "高密采样（36 段/半波 × 5 横向段）", "High (36 long × 5 trans)"),

        (ModesKeys.Option.SurfaceStrip, "曲面 + 条带网格", "Solid + Strip Mesh"),
        (ModesKeys.Option.SurfaceFine, "曲面 + 细分网格", "Solid + Fine Mesh"),
        (ModesKeys.Option.SurfaceSolid, "仅曲面", "Solid Only"),
        (ModesKeys.Option.SurfaceWireframe, "仅线框", "Wireframe Only"),

        (ModesKeys.Option.ColormapTurbo, "Turbo（工程云图）", "Turbo (Engineering)"),
        (ModesKeys.Option.ColormapViridis, "Viridis（色盲友好）", "Viridis (Perceptual)"),
        (ModesKeys.Option.ColormapCoolwarm, "Coolwarm（正负对称）", "Coolwarm (Diverging)"),

        (ModesKeys.Option.ComponentMagnitude, "总幅值 |u|", "Magnitude |u|"),
        (ModesKeys.Option.ComponentUx, "水平 Ux", "Lateral Ux"),
        (ModesKeys.Option.ComponentUy, "纵向 Uy", "Longitudinal Uy"),
        (ModesKeys.Option.ComponentUz, "竖向 Uz", "Vertical Uz"),

        (ModesKeys.Option.ProjectionPerspective, "透视投影", "Perspective"),
        (ModesKeys.Option.ProjectionOrthographic, "正交投影", "Orthographic"),

        // Source kinds
        (ModesKeys.Source.None, "无结果", "No Result"),
        (ModesKeys.Source.FrozenMatlab, "冻结 MATLAB 官方参考 (只读)", "Frozen MATLAB Official Reference (Read-Only)"),
        (ModesKeys.Source.ExternalImport, "外部导入参考", "External Imported Reference"),
        (ModesKeys.Source.ExternalFrozenFormat, "外部导入参考 [{0} → 冻结 MATLAB]", "External Import [{0} → Frozen MATLAB]"),
        (ModesKeys.Source.SyntheticDev, "合成测试数据（仅开发/测试模式 · 非求解结果）", "Synthetic Test Data (Dev/Test Only · Not Solver Output)"),
        (ModesKeys.Source.Autonomous, "自主计算（需独立验收）", "Autonomous Solver (Requires Acceptance)"),
        (ModesKeys.Source.InternalMatlab, "内部 MATLAB 试验（非冻结/非自主）", "Internal MATLAB Experiment (Non-Frozen/Non-Autonomous)"),

        // End conditions
        (ModesKeys.EndCondition.SimplySupported, "S-S（两端简支）", "S-S (Simply Supported)"),
        (ModesKeys.EndCondition.ClampedClamped, "C-C（两端固支）", "C-C (Clamped-Clamped)"),
        (ModesKeys.EndCondition.SimplySupportedClamped, "S-C（y=0 简支 / y=L 固支）", "S-C (y=0 Simply Supported / y=L Clamped)"),
        (ModesKeys.EndCondition.SimplySupportedClampedReversed, "C-S（S-C 反向显示映射）", "C-S (Reversed S-C Display Mapping)"),

        // Classification
        (ModesKeys.Classification.NotRun, "未运行（未分类）", "Not Run (Unclassified)"),
        (ModesKeys.Classification.Unclassified, "未分类", "Unclassified"),
        (ModesKeys.Classification.Classified, "已分类", "Classified"),
        (ModesKeys.Classification.Mixed, "混合模态（未单独分类）", "Mixed (Unclassified)"),
        (ModesKeys.Classification.NotApplicable, "不适用（未分类）", "Not Applicable (Unclassified)"),
        (ModesKeys.Classification.Failed, "分类失败", "Classification Failed"),
        (ModesKeys.Classification.BannerBadgeFormat, "分类：{0} · 禁止规范输入", "Classification: {0} · Not For Design Input"),

        // Status & Overlays
        (ModesKeys.Status.ClearedTitle, "三维模态视口已清空（无有效同源特征对）", "3D Mode Viewport Cleared (No Valid Single-Source Eigenpair)"),
        (ModesKeys.Status.ClearedNoFallbackNote, "产品路径严禁独立读取参考文件、夹取越界索引或回退合成振型；请在恢复有效结果并选择有效特征点后查看。", "Product path forbids direct file loading, index clamping, or synthetic fallback; select a valid point from a current result to render."),
        (ModesKeys.Status.CodeLineFormat, "诊断码：{0}", "Diagnostic Code: {0}"),
        (ModesKeys.Status.DetailLineFormat, "说明：{0}", "Detail: {0}"),
        (ModesKeys.Status.TelemetryIdle, "三维视口空闲 — 等待同源特征对", "3D viewport idle — awaiting single-source eigenpair"),
        (ModesKeys.Status.TelemetryFormat, "CPU 软件光栅化 ({0}T) | {1}×{2} (DPI {3}×) | {4} ms ({5} FPS, P95 {6} ms) | 三角 {7}/{8} | 节点 {9} | 过期丢弃 {10}", "CPU Rasterizer ({0}T) | {1}×{2} (DPI {3}×) | {4} ms ({5} FPS, P95 {6} ms) | Tris {7}/{8} | Nodes {9} | Stale Dropped {10}"),
        (ModesKeys.Status.PickIdle, "悬停构件以拾取条带与相对位移", "Hover over member to pick strip & relative displacement"),
        (ModesKeys.Status.PickFormat, "拾取：条带 #{0} ({1} / {2}) | ξ={3}, η={4} | |u|={5}", "Pick: Strip #{0} ({1} / {2}) | ξ={3}, η={4} | |u|={5}"),
        (ModesKeys.Status.OverlayTitleFormat, "{0} · {1} · 模态 #{2}", "{0} · {1} · Mode #{2}"),
        (ModesKeys.Status.OverlayMetricsFormat, "{0} | λ={1} | 方向 {2} | {3} 节点 / {4} 条带 / {5} 三角形", "{0} | λ={1} | Sign {2} | {3} nodes / {4} strips / {5} tris"),
        (ModesKeys.Status.PngBannerLine1Format, "来源：{0} | {1}/{2} | 摘要：{3}", "Source: {0} | {1}/{2} | Digest: {3}"),
        (ModesKeys.Status.PngBannerLine2Format, "{0} | 模态 #{1} | λ={2} | {3} | 分类：{4} · 禁止规范输入", "{0} | Mode #{1} | λ={2} | {3} | Classification: {4} · Not For Design Input"),
        (ModesKeys.Status.StaleDiscardedFormat, "已丢弃过期快切场景：{0}", "Discarded stale fast-switch scenes: {0}"),

        // Error messages for ModesDiagnosticCodes (exact 1:1 with ModesDiagnosticCodes.AllCodes)
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.NoActiveResult), "当前工程无可用结果，三维视口已清空。", "No active result is attached to the workspace; 3D viewport cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.NoSelection), "尚未选择屈曲特征点，三维视口已清空。", "No buckling mode point is selected; 3D viewport cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.ResultStale), "当前结果已过期（输入或工程状态已变更），已拒绝配对并清空旧三维图。", "Active result is stale after input/project change; pairing rejected and previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.SyntheticDevModeRequired), "合成测试数据仅允许在显式开发/测试模式下显示，产品路径已拒绝并清空旧图。", "Synthetic test data is only permitted in explicit dev/test mode; rejected and previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.CrossSourceMismatch), "检测到跨源、摘要或工程版本不匹配，已拒绝配对并清空旧三维图。", "Cross-source, digest, or project-version mismatch detected; pairing rejected and previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.SelectionIndexOutOfRange), "选点长度索引或模态序号越界（严禁夹取索引），已拒绝并清空旧三维图。", "Selection length index or mode number is out of range (index clamping forbidden); rejected and previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.MissingEigenvector), "当前选点缺少有效特征向量（严禁插值或补合成向量），已拒绝并清空旧三维图。", "Selected point has no valid eigenvector (interpolation or synthetic fallback forbidden); rejected and previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.InvalidEigenvector), "返回的特征向量维度或有限性与网格/DOF 不一致，已拒绝并清空旧三维图。", "Returned eigenvector dimensions or finiteness do not match mesh/DOF map; rejected and previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.ReferencePortUnavailable), "参考数据解析模块 (ALPHA-REF) 未接线，无法解析特征对，已清空旧三维图。", "Reference data module (ALPHA-REF) is not wired; eigenpair cannot be resolved and previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.SamplingFailed), "Task F 三维模态重构失败，已清空旧三维图。", "Task F 3D mode reconstruction failed; previous 3D view cleared."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.ExportNoScene), "当前无有效三维场景，无法导出 PNG。", "No active 3D scene is available for PNG export."),
        (ModesKeys.ErrorKeyFor(ModesDiagnosticCodes.ExportFailed), "导出 PNG 失败，未覆盖已有文件。", "PNG export failed; existing files were not overwritten."));
}
