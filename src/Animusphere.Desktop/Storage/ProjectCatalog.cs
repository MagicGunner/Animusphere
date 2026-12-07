using Animusphere.Desktop.Export;
using Animusphere.Desktop.Localization;

namespace Animusphere.Desktop.Storage;

/// <summary>Bilingual <c>project.*</c> vocabulary for file dialogs and storage diagnostics (zh-CN authoritative).</summary>
public static class ProjectCatalog
{
    public const string FileFilterName = "project.dialog.file_filter_name";
    public const string OverwriteTitle = "project.dialog.overwrite_title";
    public const string OverwriteMessage = "project.dialog.overwrite_message";
    public const string OpenTitle = "project.dialog.open_title";
    public const string SaveAsTitle = "project.dialog.save_as_title";
    public const string RecentEmpty = "project.recent.empty";
    public const string RecentClear = "project.recent.clear";
    public const string ExportCsv = "project.export.csv_title";
    public const string ExportJson = "project.export.json_title";
    public const string Unclassified = "project.export.unclassified";

    public static string ErrorKey(string code) => LocalizationKeys.ForErrorCode(LocalizationModules.Project, code);

    public static LocalizationCatalog Create() => LocalizationCatalog.FromEntries(
        LocalizationModules.Project,
        (FileFilterName, "Animusphere 工程 (*.animusphere)", "Animusphere project (*.animusphere)"),
        (OverwriteTitle, "覆盖现有文件？", "Overwrite existing file?"),
        (OverwriteMessage, "目标文件已存在。覆盖会替换其内容；保存失败时原文件保持不变。", "The target file already exists. Overwriting replaces its content; if saving fails the original stays unchanged."),
        (OpenTitle, "打开工程", "Open project"),
        (SaveAsTitle, "工程另存为", "Save project as"),
        (RecentEmpty, "没有最近使用的工程", "No recent projects"),
        (RecentClear, "清除最近列表", "Clear recent list"),
        (ExportCsv, "导出 CSV", "Export CSV"),
        (ExportJson, "导出 JSON", "Export JSON"),
        (Unclassified, "未分类", "Unclassified"),

        (ErrorKey(StorageDiagnosticCodes.PathInvalid), "文件路径无效。", "The file path is invalid."),
        (ErrorKey(StorageDiagnosticCodes.PathExtensionInvalid), "工程文件必须使用 .animusphere 扩展名。", "A project file must use the .animusphere extension."),
        (ErrorKey(StorageDiagnosticCodes.PathDirectoryMissing), "目标文件夹不存在。", "The target folder does not exist."),
        (ErrorKey(StorageDiagnosticCodes.FileNotFound), "找不到工程文件。", "The project file was not found."),
        (ErrorKey(StorageDiagnosticCodes.FileTooLarge), "文件超过允许的大小上限。", "The file exceeds the allowed size limit."),
        (ErrorKey(StorageDiagnosticCodes.FileReadFailed), "无法读取工程文件。", "The project file could not be read."),
        (ErrorKey(StorageDiagnosticCodes.OverwriteNotConfirmed), "目标文件已存在，未确认覆盖，未保存。", "The target exists and overwrite was not confirmed; nothing was saved."),
        (ErrorKey(StorageDiagnosticCodes.PackageCorrupt), "工程文件已损坏或不是有效的工程包。", "The project file is corrupt or not a valid project package."),
        (ErrorKey(StorageDiagnosticCodes.PackageUnknownVersion), "工程文件版本未知，当前版本无法安全读取。", "The project file version is unknown and cannot be read safely."),
        (ErrorKey(StorageDiagnosticCodes.PackageSchemaInvalid), "工程文件内容不符合预期格式。", "The project file content does not match the expected format."),
        (ErrorKey(StorageDiagnosticCodes.EntryMissing), "工程包缺少必需内容。", "The project package is missing required content."),
        (ErrorKey(StorageDiagnosticCodes.EntryUnexpected), "工程包含有未登记的内容。", "The project package contains unlisted content."),
        (ErrorKey(StorageDiagnosticCodes.EntryNameInvalid), "工程包含有不安全的条目名称。", "The project package contains an unsafe entry name."),
        (ErrorKey(StorageDiagnosticCodes.EntryLimitExceeded), "工程包条目数量超过上限。", "The project package has too many entries."),
        (ErrorKey(StorageDiagnosticCodes.SizeLimitExceeded), "工程包解压后超过大小上限。", "The project package expands beyond the size limit."),
        (ErrorKey(StorageDiagnosticCodes.CompressionRatioExceeded), "工程包压缩比异常，已拒绝。", "The project package has an abnormal compression ratio and was rejected."),
        (ErrorKey(StorageDiagnosticCodes.EntryHashMismatch), "工程包内容校验失败。", "The project package failed its integrity check."),
        (ErrorKey(StorageDiagnosticCodes.InputHashMismatch), "输入快照哈希与内容不一致。", "The input snapshot hash does not match its content."),
        (ErrorKey(StorageDiagnosticCodes.EigenvectorMismatch), "特征向量数据与描述不一致。", "The eigenvector data does not match its descriptor."),
        (ErrorKey(StorageDiagnosticCodes.ApprovalNotTrusted), "文件声称的验收状态不被信任，已重置为未运行。", "The approval status claimed by the file is not trusted and was reset to NotRun."),
        (ErrorKey(StorageDiagnosticCodes.ForgedApprovalRejected), "文件声称已获设计规范输入资格，疑为伪造，已拒绝。", "The file claims design-code eligibility; it looks forged and was rejected."),
        (ErrorKey(StorageDiagnosticCodes.TrustFlagStripped), "文件声称的可信清单标记已清除。", "The trusted-manifest claim in the file was cleared."),
        (ErrorKey(StorageDiagnosticCodes.StaleResultReference), "结果所引用的输入或网格已不匹配，已标为过期，需要重新计算。", "The result refers to input or mesh that no longer matches; it is marked stale and must be recomputed."),
        (ErrorKey(StorageDiagnosticCodes.SelectionDropped), "已保存的模态选择无法恢复。", "The saved mode selection could not be restored."),
        (ErrorKey(StorageDiagnosticCodes.SyntheticResultLoaded), "该工程含合成的开发用结果，不得作为工程结果。", "The project holds a synthetic development-only result; do not treat it as an engineering result."),
        (ErrorKey(StorageDiagnosticCodes.InvalidSaveRequest), "保存请求无效，未保存。", "The save request is invalid; nothing was saved."),
        (ErrorKey(StorageDiagnosticCodes.WriteFailed), "写入失败，原文件保持不变。", "Writing failed; the original file is unchanged."),
        (ErrorKey(StorageDiagnosticCodes.VerifyFailed), "写入前校验失败，原文件保持不变。", "Verification failed before replacing; the original file is unchanged."),
        (ErrorKey(StorageDiagnosticCodes.RecentListCorrupt), "最近工程列表已损坏，已忽略。", "The recent-projects list is corrupt and was ignored."),
        (ErrorKey(StorageDiagnosticCodes.RecentListWriteFailed), "无法保存最近工程列表。", "The recent-projects list could not be saved."),
        (ErrorKey(StorageDiagnosticCodes.RecentEntryMissing), "最近工程已不存在，已隐藏。", "A recent project no longer exists and is hidden."),
        (ErrorKey(StorageDiagnosticCodes.Cancelled), "操作已取消，未更改任何文件。", "The operation was cancelled; no file was changed."),

        (ErrorKey(ExportDiagnosticCodes.NoResultData), "该结果只有摘要，没有可导出的逐模态数值。", "The result holds only a summary; there are no per-mode values to export."),
        (ErrorKey(ExportDiagnosticCodes.PathExtensionInvalid), "导出文件的扩展名与所选格式不符。", "The export file extension does not match the chosen format."),
        (ErrorKey(ExportDiagnosticCodes.OverwriteNotConfirmed), "导出目标已存在，未确认覆盖，未导出。", "The export target exists and overwrite was not confirmed; nothing was exported."));
}
