# Animusphere I · 桌面接线与集成说明

- **来源**：Task I，分支 `codex/i`，基点 `refs/tags/alpha2-product-a1` = `c6516a971ad00937c5781f06a108c6ade80aaafa`
- **白名单边界**：以下内容位于 `Bootstrap/`、`Shell/` 或解决方案文件（属 B / 集成人或 Shell 独占），本任务未修改，交总控集成时接线。

## 1. 给 B / 集成人（`src/Animusphere.Desktop/Bootstrap/DesktopCompositionRoot.cs`）

1. 在 `DesktopCompositionRoot.ConfigureServices(IServiceCollection services)` 中增加：

```csharp
using Animusphere.Desktop.Storage;
...
services.AddProjectStorage();
```

说明：
- `AddProjectStorage()` 默认将最近工程清单写入 `LocalApplicationData/Animusphere/recent-projects.json`（与 `JsonShellSettingsStore` 同目录）；也提供 `AddProjectStorage(ProjectStorageOptions options)` 与 `AddProjectStorage(Func<ProjectStorageOptions, ProjectStorageOptions> configure)` 重载供测试或便携模式覆盖。
- `AddProjectStorage` 内部使用 `services.Replace(ServiceDescriptor.Singleton<IProjectStoragePort>(...))`，无论在 `AddDesktopShell()` 之前还是之后调用，都会替换默认的 `UnavailableProjectStoragePort`。
- 同时自动注册 `ProjectCatalog.Create()`（`project.*` 双语词表，含全部 `StorageDiagnosticCodes` 与 `ExportDiagnosticCodes` 键），已在严格模式 `LocalizationService.Audit()` 与 `ValidateScopes = true, ValidateOnBuild = true` 下验证通过。
- **未修改任何生产 `.csproj`、`packages.lock.json` 或 `Animusphere.Cufsm` 契约**，无新增第三方依赖。

2. 可选（由 B 决定）：将 `docs/tasks/I/tests/Animusphere.Desktop.Storage.Tests/Animusphere.Desktop.Storage.Tests.csproj` 纳入 CI 运行（该测试项目独立于核心测试 `Animusphere.Cufsm.Tests`，不引入 Avalonia）。

## 2. 给 Shell（菜单、文件对话框与最近工程列表）

1. **打开 / 保存 / 另存为对话框**：
   - 文件过滤器文案使用 `project.dialog.file_filter_name`（扩展名固定 `.animusphere`）。
   - 另存为或覆盖前可调用 `ProjectStoragePort.EvaluateSaveTarget(path)` 检查目标路径合法性与文件是否已存在；若存在，先弹窗（`project.dialog.overwrite_title` / `project.dialog.overwrite_message`）确认后再传入 `overwriteExisting: true`（未确认传 `false` 将返回 `STORAGE_OVERWRITE_NOT_CONFIRMED` 且不修改原文件）。
   - `FileOpen` / `FileSave` / `FileSaveAs` 已在 `ShellViewModel` 中对接 `IActiveProjectWorkspace`，待补充 Avalonia `StorageProvider` 文件选择器并将路径作为命令参数传入即可；`ActiveProjectWorkspace` 的未保存状态（`IsDirty`）与窗口关闭保护（`ShellWindowClosingCoordinator` + `IDirtyProjectPrompt`）在 `IProjectStoragePort.IsAvailable == true` 后将自动启用“保存”分支。
2. **最近工程子菜单**：
   - 读取：`await storagePort.GetRecentProjectsAsync(ct)`；列表为空时显示 `project.recent.empty`。
   - 缺失文件自动隐藏并发出 `STORAGE_RECENT_ENTRY_MISSING` 信息诊断，不永久删除原记录。
   - 移除/清空：`ProjectStoragePort.RemoveRecentProjectAsync(path)` / `ClearRecentProjectsAsync()`（文案键 `project.recent.clear`）。
3. **无 Office 导出（CSV / JSON）**：
   - 调用 `ResultExporter.ExportToFileAsync(descriptor, ResultExportFormat.Csv | ResultExportFormat.Json, filePath, overwriteExisting, ct)`；已内置来源、冻结身份、导入渠道、过期状态、未分类标记、单位、公式注入防护及原子写入。
   - Excel 长表与工程报告按任务书留待 Beta 阶段实施。
4. **诊断本地化**：
   - 所有存储/导出失败与警告均返回稳定机器码（`STORAGE_*` / `EXPORT_*`），通过 `ProjectCatalog.ErrorKey(code)`（即 `project.error.<小写码>`）映射双语文本。
