using System.Collections.ObjectModel;
using System.Reflection;

namespace Animusphere.Desktop.Shell.Localization;

/// <summary>
/// Built-in bilingual (zh-CN and en) resources owned by ALPHA-SHELL.
/// Uses stable culture-independent keys so ALPHA-I18N can integrate seamlessly at A1
/// while ensuring Shell works standalone with zero missing keys.
/// </summary>
public static class ShellStringResources
{
    private static readonly string ProductVersion = typeof(ShellStringResources).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public const string ZhCn = "zh-CN";
    public const string En = "en";

    public static IReadOnlyList<string> SupportedCultures { get; } = Array.AsReadOnly([ZhCn, En]);

    private static readonly IReadOnlyDictionary<string, string> ZhCnStrings = new ReadOnlyDictionary<string, string>(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Window & Header
            ["shell.app.title"] = "Animusphere · Alpha 2 桌面外壳",
            ["shell.app.title.format"] = "Animusphere · {0}{1}",
            ["shell.app.dirtySuffix"] = " *",

            // Menus
            ["shell.menu.file"] = "文件(_F)",
            ["shell.menu.file.new"] = "新建工程(_N)",
            ["shell.menu.file.open"] = "打开工程(_O)...",
            ["shell.menu.file.save"] = "保存工程(_S)",
            ["shell.menu.file.saveAs"] = "另存为(_A)...",
            ["shell.menu.file.close"] = "关闭工程(_C)",
            ["shell.menu.file.importReference"] = "导入官方冻结参考(_R)...",
            ["shell.menu.file.reloadReference"] = "重新加载参考(_L)",
            ["shell.menu.file.copyReferenceToEditable"] = "复制参考为可编辑模型(_E)",
            ["shell.menu.file.exit"] = "退出(_X)",
            ["shell.menu.file.properties"] = "工程属性...",
            ["shell.menu.edit"] = "编辑(_E)",
            ["shell.menu.edit.undo"] = "撤销网格编辑",
            ["shell.menu.edit.redo"] = "重做网格编辑",
            ["shell.menu.edit.copyCustom"] = "复制为自定义截面",
            ["shell.menu.edit.delete"] = "删除所选对象",
            ["shell.menu.tools"] = "工具(_T)",
            ["shell.menu.tools.customizeToolbar"] = "自定义工具栏...",
            ["shell.menu.help"] = "帮助(_H)",
            ["shell.menu.help.shortcuts"] = "快捷键与操作说明",
            ["shell.menu.help.scope"] = "计算适用范围",
            ["shell.menu.view.toolbar"] = "显示工具栏",
            ["shell.menu.view.leftPanel"] = "属性编辑面板",
            ["shell.menu.view.rightPanel"] = "节点与单元面板",
            ["shell.menu.view.statusBar"] = "显示状态栏",
            ["shell.menu.view.details"] = "计算详情与诊断...",
            ["shell.menu.view.resetLayout"] = "恢复默认布局",
            ["shell.status.ready"] = "就绪",
            ["shell.status.running"] = "正在计算",
            ["shell.status.completed"] = "计算完成",
            ["shell.status.invalid"] = "输入有误",
            ["shell.status.stale"] = "结果已过期",
            ["shell.status.orderExceeded"] = "矩阵阶数超限",
            ["shell.status.failedFormat"] = "计算失败：{0}",
            ["shell.status.failedKeepPriorFormat"] = "本次计算失败（保留上次结果）：{0}",
            ["shell.status.rejectedFormat"] = "计算被拒绝：{0}",
            ["shell.status.rejectedKeepPriorFormat"] = "本次计算被拒绝（保留上次结果）：{0}",
            ["shell.status.cancelled"] = "计算已取消",
            ["shell.status.cancelledKeepPrior"] = "本次计算已取消（保留上次结果）",
            ["shell.status.detailsBtn"] = "详情",
            ["shell.notice.export3dSuccessFormat"] = "已导出三维图像：{0}",
            ["shell.notice.export3dFailedFormat"] = "三维图像导出失败：{0}",
            ["shell.notice.export3dNoScene"] = "当前无有效三维模态可导出",
            ["shell.notice.prefsSaveFailedFormat"] = "界面设置保存失败：{0}",
            ["shell.status.nodesFormat"] = "节点 {0}",
            ["shell.status.stripsFormat"] = "单元 {0}",
            ["shell.status.orderFormat"] = "阶数 {0}/{1}",

            ["shell.menu.view"] = "视图(_V)",
            ["shell.menu.view.editor"] = "截面编辑",
            ["shell.menu.view.curves"] = "屈曲特征曲线",
            ["shell.menu.view.mode3d"] = "三维模态",
            ["shell.menu.view.reference"] = "参考数据",
            ["shell.menu.view.diagnostics"] = "计算诊断",

            ["shell.menu.section"] = "截面(_S)",
            ["shell.menu.analysis"] = "分析(_A)",
            ["shell.menu.analysis.runSingle"] = "计算当前工况",
            ["shell.menu.analysis.runBatch"] = "批量计算…",
            ["shell.menu.analysis.capabilities"] = "查看后端能力与准入锁",

            ["shell.menu.preferences"] = "设置(_P)",
            ["shell.menu.preferences.language"] = "界面语言",
            ["shell.menu.preferences.language.zhCn"] = "简体中文 (zh-CN)",
            ["shell.menu.preferences.language.en"] = "English (en)",
            ["shell.menu.preferences.theme"] = "界面主题",
            ["shell.menu.preferences.theme.light"] = "浅色主题 (Light)",
            ["shell.menu.preferences.theme.dark"] = "深色主题 (Dark)",
            ["shell.menu.preferences.theme.system"] = "跟随系统 (System)",

            // Toolbar
            ["shell.toolbar.new"] = "新建",
            ["shell.toolbar.open"] = "打开",
            ["shell.toolbar.save"] = "保存",
            ["shell.toolbar.close"] = "关闭",
            ["shell.toolbar.importRef"] = "导入参考",
            ["shell.toolbar.copyEditable"] = "复制可编辑",
            ["shell.toolbar.runSingleLocked"] = "计算",
            ["shell.toolbar.runBatchLocked"] = "批量求解 [已锁定]",
            ["shell.toolbar.cancelOp"] = "取消异步",
            ["shell.toolbar.toggleLanguage"] = "中文 / EN",
            ["shell.toolbar.themeLight"] = "浅色",
            ["shell.toolbar.themeDark"] = "深色",
            ["shell.toolbar.themeSystem"] = "系统",

            // Persistent Safety / Lock / Provenance / Classification Strip
            ["about.title"] = "关于软件",
            ["about.analysis"] = "计算范围",
            ["about.scope"] = "采用有限条法计算线弹性屈曲。半波长扫描按简支、单纵向项求解，与构件实长分析分开。矩阵上限为 240 阶，通过数值认证后仍需校核网格收敛。",
            ["about.modes"] = "振型与分类",
            ["about.classification"] = "普通 FSM 振型可供人工判断。cFSM 参与度只描述所选振型，不代表独立的局部、畸变或整体临界值。圆角和闭口截面保持未分类。人工标注不改变求解结果。",
            ["about.project"] = "当前工程与结果来源",
            ["about.domain"] = "cFSM 适用截面与网格",
            ["about.empty"] = "尚未计算",
            ["about.current"] = "结果有效",
            ["about.stale"] = "结果已过期，请重算",
            ["shell.banner.lockTitle"] = $"Animusphere V{ProductVersion} · 结构有限条弹性屈曲分析",
            ["shell.banner.lockDetail"] = "计算前核对当前工况的适用范围。结果用于弹性屈曲分析，不作设计合格判定。",
            ["shell.banner.projectFormat"] = "活动工程：{0} · {1} · 版本 v{2} · {3}",
            ["shell.banner.access.editable"] = "可编辑工程",
            ["shell.banner.access.readonlyReference"] = "只读参考算例",
            ["shell.banner.dirty.clean"] = "已保存/干净",
            ["shell.banner.dirty.modified"] = "未保存更改 (*)",
            ["shell.banner.provenanceFormat"] = "结果来源：{0} · 状态：{1}",
            ["shell.banner.classificationFormat"] = "分类状态：{0} · 规范设计输入：禁止 (IsEligibleForDesignCodeInput=false)",
            ["shell.banner.readonlyEditorNotice"] = "当前为只读参考算例：模型、单位、端部与项集绑定参考自身。可在参考视图浏览原网格。选择“新建”开始可编辑工程。",

            // Result Sources & Statuses
            ["source.none"] = "无结果 (None)",
            ["source.frozenMatlab"] = "冻结 MATLAB 官方参考 (FrozenMatlab)",
            ["source.externalImport"] = "外部导入参考 (ExternalImport)",
            ["source.synthetic"] = "合成演示数据 [仅开发/测试] (Synthetic)",
            ["source.autonomous"] = "自主 FSM 计算 (Autonomous)",
            ["source.internalMatlabExperiment"] = "内部 MATLAB 试验 (InternalMatlabExperiment)",

            ["status.staleness.none"] = "无附着结果",
            ["status.staleness.current"] = "当前有效 (Current)",
            ["status.staleness.stale"] = "已过期需重算/重载 (Stale)",
            ["status.classification.notRun"] = "未运行 (NotRun)",
            ["status.classification.unclassified"] = "未分类 (Unclassified)",
            ["status.classification.classified"] = "已分类 (Classified)",
            ["status.classification.mixed"] = "混合模态 (Mixed)",
            ["status.classification.notApplicable"] = "不适用 (NotApplicable)",
            ["status.classification.failed"] = "失败 (Failed)",
            ["status.availability.available"] = "可用",
            ["status.availability.unavailable"] = "不可用（未接线）",
            ["status.availability.locked"] = "已锁定",
            ["status.analysis.locked"] = "公开计算已锁定",

            // Module Host & Unavailable Cards
            ["shell.module.unavailableTitle"] = "模块当前不可用（尚未在组合根接线）",
            ["shell.module.ownerLabel"] = "负责模块：",
            ["shell.module.portLabel"] = "桌面端口签名：",
            ["shell.module.statusLabel"] = "当前状态：",
            ["shell.module.reasonLabel"] = "不可用说明：",
            ["workspace.module.storage.unavailable"] = "项目包存储模块 (Task I / IProjectStoragePort) 尚未由集成人在 Bootstrap 接线，打开/保存暂不可用。",
            ["workspace.module.reference.unavailable"] = "冻结参考数据模块 (ALPHA-REF / IReferenceDataPort) 尚未由集成人在 Bootstrap 接线，参考导入与特征对解析暂不可用（禁止补合成向量）。",
            ["workspace.module.curves.unavailable"] = "屈曲特征曲线模块 尚未由集成人在 Bootstrap 接线；A1 签发后将消费 IWorkspaceResultAccessor 与 ModeSelectionKey。",
            ["workspace.module.mode3d.unavailable"] = "三维模态振型模块 尚未由集成人在 Bootstrap 接线；A1 签发后将消费同一 ModeSelectionKey 返回的 ResolvedEigenpair。",

            // Analysis Diagnostics View
            ["shell.diag.header"] = "普通 FSM 分析服务边界、能力说明与多入口准入锁",
            ["shell.diag.backendId"] = "后端标识",
            ["shell.diag.backendVersion"] = "后端版本",
            ["shell.diag.platform"] = "运行平台 / RID",
            ["shell.diag.runnable"] = "可执行状态",
            ["shell.diag.settingsUnlock"] = "可由设置解锁",
            ["shell.diag.certification"] = "独立数值认证",
            ["shell.diag.constraintsHeader"] = "输入与工程约束",
            ["shell.diag.attemptsHeader"] = "准入检查与失败链记录（禁止静默回退）",
            ["shell.diag.logHeader"] = "外壳命令路由与工作区事件日志",
            ["shell.diag.boolTrue"] = "是 (true)",
            ["shell.diag.boolFalse"] = "否 (false)",
            ["shell.diag.noAttempts"] = "尚无分析调用尝试记录（所有入口均已锁定）。",

            // Status Bar
            ["shell.statusbar.selectionNone"] = "当前选点：无",
            ["shell.statusbar.selectionFormat"] = "当前选点：{0} · {1} · 长度#{2} · 模态#{3} · 版本v{4}",
            ["shell.statusbar.hashFormat"] = "输入哈希：{0} | 网格哈希：{1}",
            ["shell.statusbar.staleAsyncFormat"] = "已丢弃旧异步结果：{0}",
            ["shell.statusbar.prefFormat"] = "语言：{0} | 主题：{1}",

            // Dirty Project Dialog
            ["shell.dirty.title"] = "保存未保存的更改？",
            ["shell.dirty.messageFormat"] = "活动工程“{0}”存在未保存的编辑。继续“{1}”之前，请选择保存、放弃更改或取消以保留当前工程。",
            ["shell.dirty.saveUnavailableNote"] = "提示：存储模块 (Task I) 当前未接线，选择“保存”将报告失败并保留当前工程，不会丢失编辑。",
            ["shell.dirty.button.save"] = "保存并继续",
            ["shell.dirty.button.discard"] = "放弃更改",
            ["shell.dirty.button.cancel"] = "取消",
            ["shell.dirty.transition.new"] = "新建工程",
            ["shell.dirty.transition.open"] = "打开工程",
            ["shell.dirty.transition.importRef"] = "导入官方冻结参考",
            ["shell.dirty.transition.reloadRef"] = "重新加载参考",
            ["shell.dirty.transition.close"] = "关闭工程",
            ["shell.dirty.transition.exit"] = "退出程序",

            // Command feedback messages
            ["shell.command.lockedRejected"] = "分析命令已被准入锁拒绝（{0}）：Alpha 2 无可执行普通 FSM 后端。",
            ["shell.command.moduleUnavailable"] = "命令无法执行（{0}）：对应模块尚未接线。",
            ["shell.command.languageSwitched"] = "界面语言已切换为 {0}（工程、脏标志、草稿与选点均已保留）。",
            ["shell.command.themeSwitched"] = "界面主题已切换为 {0}（锁定原因、来源与分类状态保持可见）。",
            ["shell.command.cancelledOps"] = "已取消进行中的异步操作并废弃旧版本回调。",
            ["shell.command.selectionCleared"] = "已清空当前选点。",
            ["shell.command.projectTransitionOk"] = "工程状态已更新：{0}"
        });

    private static readonly IReadOnlyDictionary<string, string> EnStrings = new ReadOnlyDictionary<string, string>(
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Window & Header
            ["shell.app.title"] = "Animusphere · Alpha 2 Desktop Shell",
            ["shell.app.title.format"] = "Animusphere · {0}{1}",
            ["shell.app.dirtySuffix"] = " *",

            // Menus
            ["shell.menu.file"] = "_File",
            ["shell.menu.file.new"] = "_New Project",
            ["shell.menu.file.open"] = "_Open Project...",
            ["shell.menu.file.save"] = "_Save Project",
            ["shell.menu.file.saveAs"] = "Save _As...",
            ["shell.menu.file.close"] = "_Close Project",
            ["shell.menu.file.importReference"] = "Import Official Frozen _Reference...",
            ["shell.menu.file.reloadReference"] = "Re_load Reference",
            ["shell.menu.file.copyReferenceToEditable"] = "Copy Reference to _Editable Model",
            ["shell.menu.file.exit"] = "E_xit",
            ["shell.menu.file.properties"] = "Project Properties...",
            ["shell.menu.edit"] = "_Edit",
            ["shell.menu.edit.undo"] = "Undo Mesh Edit",
            ["shell.menu.edit.redo"] = "Redo Mesh Edit",
            ["shell.menu.edit.copyCustom"] = "Copy Preset to Custom",
            ["shell.menu.edit.delete"] = "Delete Selected",
            ["shell.menu.tools"] = "_Tools",
            ["shell.menu.tools.customizeToolbar"] = "Customize Toolbar...",
            ["shell.menu.help"] = "_Help",
            ["shell.menu.help.shortcuts"] = "Keyboard Shortcuts",
            ["shell.menu.help.scope"] = "Analysis Scope",
            ["shell.menu.view.toolbar"] = "Show Toolbar",
            ["shell.menu.view.leftPanel"] = "Properties Panel",
            ["shell.menu.view.rightPanel"] = "Nodes & Strips Panel",
            ["shell.menu.view.statusBar"] = "Show Status Bar",
            ["shell.menu.view.details"] = "Calculation Details...",
            ["shell.menu.view.resetLayout"] = "Reset Default Layout",
            ["shell.status.ready"] = "Ready",
            ["shell.status.running"] = "Calculating",
            ["shell.status.completed"] = "Completed",
            ["shell.status.invalid"] = "Input error",
            ["shell.status.stale"] = "Result stale",
            ["shell.status.orderExceeded"] = "Order limit exceeded",
            ["shell.status.failedFormat"] = "Calculation failed: {0}",
            ["shell.status.failedKeepPriorFormat"] = "Calculation failed (prior result kept): {0}",
            ["shell.status.rejectedFormat"] = "Calculation rejected: {0}",
            ["shell.status.rejectedKeepPriorFormat"] = "Calculation rejected (prior result kept): {0}",
            ["shell.status.cancelled"] = "Calculation cancelled",
            ["shell.status.cancelledKeepPrior"] = "Calculation cancelled (prior result kept)",
            ["shell.status.detailsBtn"] = "Details",
            ["shell.notice.export3dSuccessFormat"] = "3D image exported: {0}",
            ["shell.notice.export3dFailedFormat"] = "3D image export failed: {0}",
            ["shell.notice.export3dNoScene"] = "No active 3D mode scene to export",
            ["shell.notice.prefsSaveFailedFormat"] = "Failed to save UI preferences: {0}",
            ["shell.status.nodesFormat"] = "Nodes {0}",
            ["shell.status.stripsFormat"] = "Strips {0}",
            ["shell.status.orderFormat"] = "DOF {0}/{1}",

            ["shell.menu.view"] = "_View",
            ["shell.menu.view.editor"] = "Section Editor",
            ["shell.menu.view.curves"] = "Buckling Curve",
            ["shell.menu.view.mode3d"] = "3D Mode",
            ["shell.menu.view.reference"] = "Reference Data & Eigenpairs",
            ["shell.menu.view.diagnostics"] = "Diagnostics",

            ["shell.menu.section"] = "_Section",
            ["shell.menu.analysis"] = "_Analysis",
            ["shell.menu.analysis.runSingle"] = "Calculate Current Case",
            ["shell.menu.analysis.runBatch"] = "Batch Analysis…",
            ["shell.menu.analysis.capabilities"] = "Inspect Backend Capabilities & Lock",

            ["shell.menu.preferences"] = "_Preferences",
            ["shell.menu.preferences.language"] = "Language",
            ["shell.menu.preferences.language.zhCn"] = "简体中文 (zh-CN)",
            ["shell.menu.preferences.language.en"] = "English (en)",
            ["shell.menu.preferences.theme"] = "Theme",
            ["shell.menu.preferences.theme.light"] = "Light Theme",
            ["shell.menu.preferences.theme.dark"] = "Dark Theme",
            ["shell.menu.preferences.theme.system"] = "System Default",

            // Toolbar
            ["shell.toolbar.new"] = "New",
            ["shell.toolbar.open"] = "Open",
            ["shell.toolbar.save"] = "Save",
            ["shell.toolbar.close"] = "Close",
            ["shell.toolbar.importRef"] = "Import Ref",
            ["shell.toolbar.copyEditable"] = "Copy Editable",
            ["shell.toolbar.runSingleLocked"] = "Calculate",
            ["shell.toolbar.runBatchLocked"] = "Run Batch [Locked]",
            ["shell.toolbar.cancelOp"] = "Cancel Async",
            ["shell.toolbar.toggleLanguage"] = "中文 / EN",
            ["shell.toolbar.themeLight"] = "Light",
            ["shell.toolbar.themeDark"] = "Dark",
            ["shell.toolbar.themeSystem"] = "System",

            // Persistent Safety / Lock / Provenance / Classification Strip
            ["about.title"] = "About",
            ["about.analysis"] = "Analysis scope",
            ["about.scope"] = "Finite strip analysis of elastic buckling. Simply supported single-term half-wave scans are separate from member-length analysis. The limit is 240 DOFs. Check mesh convergence separately.",
            ["about.modes"] = "Modes and classification",
            ["about.classification"] = "Ordinary modes can be reviewed manually. cFSM participation describes a selected mode and gives no independent local, distortional or global critical values. Rounded and closed sections remain unclassified. Manual labels do not affect results.",
            ["about.project"] = "Current project and provenance",
            ["about.domain"] = "cFSM section and mesh limits",
            ["about.empty"] = "No result",
            ["about.current"] = "Current result",
            ["about.stale"] = "Stale result, recalculate",
            ["shell.banner.lockTitle"] = $"Animusphere V{ProductVersion} · Finite Strip Buckling Analysis",
            ["shell.banner.lockDetail"] = "Check case eligibility before calculating. Results describe elastic buckling and do not establish design compliance.",
            ["shell.banner.projectFormat"] = "Active Project: {0} · {1} · Version v{2} · {3}",
            ["shell.banner.access.editable"] = "Editable Project",
            ["shell.banner.access.readonlyReference"] = "Read-Only Reference Case",
            ["shell.banner.dirty.clean"] = "Clean / Saved",
            ["shell.banner.dirty.modified"] = "Unsaved Changes (*)",
            ["shell.banner.provenanceFormat"] = "Result Source: {0} · State: {1}",
            ["shell.banner.classificationFormat"] = "Classification: {0} · Design-Code Input: Prohibited (IsEligibleForDesignCodeInput=false)",
            ["shell.banner.readonlyEditorNotice"] = "Active case is a read-only reference: model, units, end condition, and terms stay bound to the reference. Inspect the original mesh in the reference views. Choose New to start an editable project.",

            // Result Sources & Statuses
            ["source.none"] = "None",
            ["source.frozenMatlab"] = "Frozen MATLAB Official Reference (FrozenMatlab)",
            ["source.externalImport"] = "External Imported Reference (ExternalImport)",
            ["source.synthetic"] = "Synthetic Demo [Dev/Test Only] (Synthetic)",
            ["source.autonomous"] = "Autonomous FSM Compute (Autonomous)",
            ["source.internalMatlabExperiment"] = "Internal MATLAB Experiment (InternalMatlabExperiment)",

            ["status.staleness.none"] = "No Attached Result",
            ["status.staleness.current"] = "Current",
            ["status.staleness.stale"] = "Stale (Recompute / Reload Required)",
            ["status.classification.notRun"] = "NotRun",
            ["status.classification.unclassified"] = "Unclassified",
            ["status.classification.classified"] = "Classified",
            ["status.classification.mixed"] = "Mixed",
            ["status.classification.notApplicable"] = "NotApplicable",
            ["status.classification.failed"] = "Failed",
            ["status.availability.available"] = "Available",
            ["status.availability.unavailable"] = "Unavailable (Not Wired)",
            ["status.availability.locked"] = "Locked",
            ["status.analysis.locked"] = "Public analysis locked",

            // Module Host & Unavailable Cards
            ["shell.module.unavailableTitle"] = "Module Unavailable (Not Wired in Composition Root)",
            ["shell.module.ownerLabel"] = "Module Owner: ",
            ["shell.module.portLabel"] = "Desktop Port Signature: ",
            ["shell.module.statusLabel"] = "Current State: ",
            ["shell.module.reasonLabel"] = "Reason: ",
            ["workspace.module.storage.unavailable"] = "Project package storage module (Task I / IProjectStoragePort) is not wired in Bootstrap yet; Open/Save are unavailable.",
            ["workspace.module.reference.unavailable"] = "Frozen reference data module (ALPHA-REF / IReferenceDataPort) is not wired in Bootstrap yet; reference import and eigenpair resolution are unavailable (no synthetic fallback).",
            ["workspace.module.curves.unavailable"] = "Buckling curve module is not wired in Bootstrap yet; after A1 sign-off it consumes IWorkspaceResultAccessor and ModeSelectionKey.",
            ["workspace.module.mode3d.unavailable"] = "3D mode shape module is not wired in Bootstrap yet; after A1 sign-off it consumes ResolvedEigenpair from the same ModeSelectionKey.",

            // Analysis Diagnostics View
            ["shell.diag.header"] = "Ordinary FSM Analysis Boundary, Capability Report & Multi-Entry Admission Lock",
            ["shell.diag.backendId"] = "Backend ID",
            ["shell.diag.backendVersion"] = "Backend Version",
            ["shell.diag.platform"] = "Platform / RID",
            ["shell.diag.runnable"] = "Is Runnable",
            ["shell.diag.settingsUnlock"] = "Unlockable via Settings",
            ["shell.diag.certification"] = "Numerical Certification",
            ["shell.diag.constraintsHeader"] = "Input & Engineering Constraints",
            ["shell.diag.attemptsHeader"] = "Admission & Attempt Failure Chain (No Silent Fallback)",
            ["shell.diag.logHeader"] = "Shell Command Routing & Workspace Event Log",
            ["shell.diag.boolTrue"] = "Yes (true)",
            ["shell.diag.boolFalse"] = "No (false)",
            ["shell.diag.noAttempts"] = "No analysis invocation attempts recorded yet (all entry points remain locked).",

            // Status Bar
            ["shell.statusbar.selectionNone"] = "Selection: None",
            ["shell.statusbar.selectionFormat"] = "Selection: {0} · {1} · Length #{2} · Mode #{3} · v{4}",
            ["shell.statusbar.hashFormat"] = "Input Hash: {0} | Mesh Hash: {1}",
            ["shell.statusbar.staleAsyncFormat"] = "Discarded Stale Async Results: {0}",
            ["shell.statusbar.prefFormat"] = "Language: {0} | Theme: {1}",

            // Dirty Project Dialog
            ["shell.dirty.title"] = "Save Unsaved Changes?",
            ["shell.dirty.messageFormat"] = "Active project '{0}' has unsaved edits. Before '{1}', choose Save, Discard Changes, or Cancel to keep the current project.",
            ["shell.dirty.saveUnavailableNote"] = "Note: Storage module (Task I) is currently not wired; choosing Save will report failure and preserve your current project without data loss.",
            ["shell.dirty.button.save"] = "Save & Continue",
            ["shell.dirty.button.discard"] = "Discard Changes",
            ["shell.dirty.button.cancel"] = "Cancel",
            ["shell.dirty.transition.new"] = "New Project",
            ["shell.dirty.transition.open"] = "Open Project",
            ["shell.dirty.transition.importRef"] = "Import Official Reference",
            ["shell.dirty.transition.reloadRef"] = "Reload Reference",
            ["shell.dirty.transition.close"] = "Close Project",
            ["shell.dirty.transition.exit"] = "Exit Application",

            // Command feedback messages
            ["shell.command.lockedRejected"] = "Analysis command rejected by admission lock ({0}): Alpha 2 has no runnable ordinary FSM backend.",
            ["shell.command.moduleUnavailable"] = "Command unavailable ({0}): target module is not wired.",
            ["shell.command.languageSwitched"] = "UI language switched to {0} (project, dirty flag, drafts, and selection preserved).",
            ["shell.command.themeSwitched"] = "UI theme switched to {0} (lock reason, provenance, and classification remain visible).",
            ["shell.command.cancelledOps"] = "Cancelled active async operations and invalidated stale callbacks.",
            ["shell.command.selectionCleared"] = "Cleared active mode selection.",
            ["shell.command.projectTransitionOk"] = "Workspace updated: {0}"
        });

    public static IReadOnlyList<string> AllKeys { get; } = Array.AsReadOnly(ZhCnStrings.Keys.ToArray());

    public static bool TryGet(string cultureCode, string key, out string value)
    {
        IReadOnlyDictionary<string, string> table = NormalizeCulture(cultureCode) == En
            ? EnStrings
            : ZhCnStrings;
        return table.TryGetValue(key, out value!);
    }

    public static string NormalizeCulture(string? cultureCode)
    {
        if (string.IsNullOrWhiteSpace(cultureCode))
        {
            return ZhCn;
        }

        string trimmed = cultureCode.Trim();
        if (trimmed.StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            return En;
        }

        if (trimmed.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            return ZhCn;
        }

        return ZhCn;
    }

    public static IReadOnlyList<string> FindMissingKeys(string cultureCode)
    {
        string normalized = NormalizeCulture(cultureCode);
        IReadOnlyDictionary<string, string> target = normalized == En ? EnStrings : ZhCnStrings;
        var union = new SortedSet<string>(ZhCnStrings.Keys, StringComparer.Ordinal);
        foreach (string k in EnStrings.Keys)
        {
            union.Add(k);
        }

        var missing = new List<string>();
        foreach (string key in union)
        {
            if (!target.TryGetValue(key, out string? val) || string.IsNullOrWhiteSpace(val))
            {
                missing.Add(key);
            }
        }

        return Array.AsReadOnly(missing.ToArray());
    }
}
