using Animusphere.Desktop.Shell.Settings;

namespace Animusphere.Desktop.Shell.Toolbar;

/// <summary>
/// Metadata descriptor for a registered command shared across menus, customizable toolbar, and shortcuts.
/// </summary>
public sealed record ToolbarCommandDescriptor(
    string Id,
    ToolbarGroupId Group,
    string IconKey,
    string LabelZh,
    string LabelEn,
    string DescriptionZh,
    string DescriptionEn,
    string? Shortcut = null,
    string? AutomationId = null,
    bool IsPrimaryAction = false,
    bool IsDangerAction = false,
    bool IsToggle = false)
{
    public string GetLabel(bool isEnglish) => isEnglish ? LabelEn : LabelZh;
    public string GetDescription(bool isEnglish) => isEnglish ? DescriptionEn : DescriptionZh;
}

/// <summary>
/// Single source of truth for all real, executable desktop toolbar commands.
/// Every command delegates to existing Shell/Editor/Curves/Mode3D ViewModels without duplicating business logic.
/// </summary>
public static class ToolbarCommandCatalog
{
    public static IReadOnlyList<ToolbarCommandDescriptor> All { get; } = Array.AsReadOnly<ToolbarCommandDescriptor>(
    [
        // File
        new("file.new", ToolbarGroupId.File, "Icon.FileNew",
            "新建", "New",
            "创建新的空白结构工程。", "Create a new editable project.",
            "Ctrl+N"),
        new("file.open", ToolbarGroupId.File, "Icon.FileOpen",
            "打开", "Open",
            "打开本地 .animusphere 工程文件。", "Open an existing .animusphere project file.",
            "Ctrl+O"),
        new("file.save", ToolbarGroupId.File, "Icon.FileSave",
            "保存", "Save",
            "保存当前模型、分析设置与计算结果。", "Save current model, analysis settings, and results.",
            "Ctrl+S"),
        new("file.saveAs", ToolbarGroupId.File, "Icon.FileSaveAs",
            "另存为", "Save As",
            "将当前工程另存为新的文件。", "Save the current project to a new file.",
            "Ctrl+Shift+S"),

        // Edit
        new("edit.undo", ToolbarGroupId.Edit, "Icon.Undo",
            "撤销", "Undo",
            "撤销上一步网格分段修改。", "Undo the last mesh subdivision change.",
            "Ctrl+Z"),
        new("edit.redo", ToolbarGroupId.Edit, "Icon.Redo",
            "重做", "Redo",
            "重做已撤销的网格分段修改。", "Redo the previously undone mesh change.",
            "Ctrl+Y"),
        new("edit.copyToCustom", ToolbarGroupId.Edit, "Icon.Copy",
            "复制为自定义", "Copy to Custom",
            "将当前预设截面复制为可自由编辑的自定义截面。", "Copy the current preset section into an editable custom section."),
        new("edit.delete", ToolbarGroupId.Edit, "Icon.Delete",
            "删除", "Delete",
            "删除自定义截面中选中的节点或单元。", "Delete the selected node or strip in custom section mode.",
            "Delete"),

        // Section
        new("section.open", ToolbarGroupId.Section, "Icon.SectionOpen",
            "开口截面", "Open Section",
            "切换到开口薄壁预设截面（如卷边槽钢）。", "Switch to open thin-walled preset sections.",
            IsToggle: true),
        new("section.closed", ToolbarGroupId.Section, "Icon.SectionClosed",
            "闭口截面", "Closed Section",
            "切换到闭口薄壁预设截面（方管、正八角管、切角八角管）。", "Switch to closed preset sections (square/octagonal tubes).",
            IsToggle: true),
        new("section.custom", ToolbarGroupId.Section, "Icon.SectionCustom",
            "自定义截面", "Custom Section",
            "切换到自由绘制与编辑的自定义截面模式。", "Switch to custom section drawing and editing mode.",
            IsToggle: true),
        new("section.meshEdit", ToolbarGroupId.Section, "Icon.MeshEdit",
            "网格编辑", "Mesh Edit",
            "进入网格交互编辑：左键增加分段，右键减少分段。", "Toggle interactive mesh editing: left-click to refine, right-click to coarsen.",
            IsToggle: true),
        new("section.meshRestore", ToolbarGroupId.Section, "Icon.MeshReset",
            "恢复默认网格", "Restore Mesh",
            "将当前截面恢复为默认网格划分。", "Restore the section mesh to default subdivisions."),

        // View
        new("view.zoomIn", ToolbarGroupId.View, "Icon.ZoomIn",
            "放大", "Zoom In",
            "放大当前二维截面视图。", "Zoom into the 2D section viewport."),
        new("view.zoomOut", ToolbarGroupId.View, "Icon.ZoomOut",
            "缩小", "Zoom Out",
            "缩小当前二维截面视图。", "Zoom out of the 2D section viewport."),
        new("view.fit", ToolbarGroupId.View, "Icon.FitView",
            "适应窗口", "Fit View",
            "将截面或曲线自动缩放至当前工作区视野。", "Fit the entire section or curve cleanly inside the viewport.",
            "F"),
        new("view.grid", ToolbarGroupId.View, "Icon.Grid",
            "网格", "Grid",
            "显示或隐藏绘图区坐标网格。", "Show or hide coordinate grid lines.",
            IsToggle: true),
        new("view.nodes", ToolbarGroupId.View, "Icon.Nodes",
            "节点编号", "Node IDs",
            "显示或隐藏截面节点编号标注。", "Show or hide section node ID labels.",
            IsToggle: true),
        new("view.strips", ToolbarGroupId.View, "Icon.StripIds",
            "单元编号", "Strip IDs",
            "显示或隐藏有限条单元编号标注。", "Show or hide plate strip ID labels.",
            IsToggle: true),
        new("view.dims", ToolbarGroupId.View, "Icon.Dimensions",
            "形心与尺寸", "Dimensions",
            "显示或隐藏截面形心及外包络尺寸标注。", "Show or hide centroid marker and outer dimensions.",
            IsToggle: true),
        new("view.stress", ToolbarGroupId.View, "Icon.Stress",
            "应力预览", "Stress Preview",
            "在截面上叠加显示当前工况的参考纵向应力分布。", "Overlay nodal reference longitudinal stress distribution on the section.",
            IsToggle: true),

        // Analysis
        new("analysis.run", ToolbarGroupId.Analysis, "Icon.Play",
            "开始计算", "Calculate",
            "启动当前截面的有限条弹性屈曲特征值计算。", "Run finite strip elastic buckling analysis for the current model.",
            "F5", IsPrimaryAction: true),
        new("analysis.cancel", ToolbarGroupId.Analysis, "Icon.Stop",
            "取消计算", "Cancel",
            "中止正在进行的弹性屈曲计算任务。", "Cancel the active buckling analysis task.",
            "Shift+F5", IsDangerAction: true),
        new("analysis.batch", ToolbarGroupId.Analysis, "Icon.Batch",
            "批量计算", "Batch Run",
            "打开批量参数化工况队列窗口。", "Open the parametric batch analysis queue window."),
        new("analysis.details", ToolbarGroupId.Analysis, "Icon.Details",
            "计算详情", "Details",
            "查看求解器能力、结果溯源、哈希校验与诊断日志。", "Inspect solver capabilities, result provenance, hashes, and diagnostics."),

        // Result
        new("result.curves", ToolbarGroupId.Result, "Icon.Curve",
            "特征曲线", "Buckling Curve",
            "切换到屈曲特征曲线工作区查看临界荷载曲线。", "Switch to the buckling signature curve workspace.",
            "Ctrl+2", IsToggle: true),
        new("result.mode3d", ToolbarGroupId.Result, "Icon.Mode3D",
            "三维模态", "3D Mode",
            "切换到三维屈曲模态工作区查看失稳振型。", "Switch to the 3D buckling mode shape workspace.",
            "Ctrl+3", IsToggle: true),
        new("result.exportCsv", ToolbarGroupId.Result, "Icon.ExportData",
            "导出 CSV", "Export CSV",
            "将当前屈曲曲线数据导出为 CSV 表格。", "Export the current buckling curve dataset as CSV."),
        new("result.exportPng", ToolbarGroupId.Result, "Icon.ExportImage",
            "导出图片", "Export PNG",
            "将当前曲线图或三维模态视口导出为高清 PNG 图片。", "Export the active curve plot or 3D viewport as a PNG image.")
    ]);

    public static IReadOnlyDictionary<string, ToolbarCommandDescriptor> ById { get; } =
        All.ToDictionary(d => d.Id, StringComparer.Ordinal);

    public static string GetGroupLabel(ToolbarGroupId group, bool isEnglish) => group switch
    {
        ToolbarGroupId.File => isEnglish ? "File" : "文件",
        ToolbarGroupId.Edit => isEnglish ? "Edit" : "编辑",
        ToolbarGroupId.Section => isEnglish ? "Section" : "截面",
        ToolbarGroupId.View => isEnglish ? "View" : "视图",
        ToolbarGroupId.Analysis => isEnglish ? "Analysis" : "分析",
        ToolbarGroupId.Result => isEnglish ? "Results" : "结果",
        _ => group.ToString()
    };
}
