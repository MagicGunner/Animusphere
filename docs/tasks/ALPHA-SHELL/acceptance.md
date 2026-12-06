# Animusphere · ALPHA-SHELL 验收报告

- **交付日期**：2026-12-06
- **执行工作树**：`D:/00-Code/Animusphere-alpha-shell`
- **执行分支**：`codex/alpha-shell`（仅本地提交，未合并、未推送、未启动后续任务）
- **锁定基点标签**：`refs/tags/alpha2-plan-base^{commit}` = `aaf7ec3584cbba1ca1074bc106249eced41533ae`
- **契约版本**：`ContractSchemaVersion = 1.0.0`（核心契约只读未修改、未复制）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`
- **运行平台**：`Microsoft Windows 10.0.26300`（`win-x64` / `X64`），`.NET SDK 10.0.115`（精确命中 `global.json`），运行时 `.NET 10.0.15`，Avalonia `12.2.1`
- **执行模型**：Gemini 4 Neon (High)

---

## 1. 验收逐项结论

| 验收项 | 状态 | 实测证据摘要 |
| --- | --- | --- |
| 基点与工作树核对 | **Passed** | `HEAD == refs/tags/alpha2-plan-base^{commit} == aaf7ec3584cbba1ca1074bc106249eced41533ae`，分支 `codex/alpha-shell`，开工工作区干净 |
| 复用 Task H 与单活动工程上下文 | **Passed** | `ActiveProjectWorkspace` 直接复用 `DesktopEditorViewModel`（不复制验证/指纹/失效逻辑）；保存 `ProjectId`、`ProjectName`、`ProjectFilePath`、`AccessMode`、`IsDirty`、`EditVersion`、输入/网格哈希、不可变结果身份、当前选点与过期状态 |
| ADR-0008 桌面只读结果/选择键与模块端口 | **Passed** | 提供 `ResultSourceKind`、`ResultProvenanceDescriptor`（外部导入冻结副本同时保留导入渠道与 `FrozenMatlab` 身份）、`ModeSelectionKey`（含来源、数据集/模型/摘要、长度类型与 0 基原索引、1 基原模态号、显式可空簇标识、工程版本）、`IWorkspaceResultAccessor`、`IProjectStoragePort`、`IReferenceDataPort`、`IShellLocalizationBackend`、`IShellModuleViewProvider` |
| 永久锁定的普通 FSM 分析服务边界 | **Passed** | `IFsmAnalysisService` 复用核心 `AnalysisInput` / `AnalysisResult` / `BatchAnalysisRequest` / `BatchAnalysisResult`；`LockedFsmAnalysisService` 无任何可执行后端、`IsRunnable == false`、`CanBeUnlockedBySettings == false`；覆盖 7 类入口（Menu/Toolbar/Editor/CommandRouter/BatchQueue/DirectServiceCall/ProjectReopen），篡改 `settings.json` 与加载参考数据均无法解锁并记录完整失败链 |
| 编辑、切换、关闭取消与脏工程保护 | **Passed** | `EDIT-01..07`、`DIRTY-01..06`、`SWITCH-01..03` 全通过：纯显示单位切换不误脏；编辑递增 `EditVersion`、置脏、清空选点、标结果过期；脏工程关闭/退出取消保留原工程；保存失败/打开失败/导入失败保留原工程不变；参考复制为可编辑模型清除结果资格；项目重开剥离未认证 `Passed` 自称审批状态 |
| 旧异步结果失效与取消 | **Passed** | `ASYNC-01..03` 全通过：`WorkspaceAsyncToken` 绑定 `(ProjectId, EditVersion, OperationGeneration, CancellationToken)`；编辑、切换或显式取消立即取消旧令牌并丢弃晚到异步回调，计入 `DiscardedStaleAsyncResultCount` |
| 未接模块显式显示不可用 | **Passed** | `UNWIRED-01..05` 全通过：Task H 编辑器可用；未接线的 `ALPHA-UI`、`ALPHA-M`、`ALPHA-REF` 视图槽明确展示不可用卡片与端口签名；未接线的 `Task I` / `ALPHA-REF` 命令返回 `WORKSPACE_STORAGE_PORT_UNAVAILABLE` / `WORKSPACE_REFERENCE_PORT_UNAVAILABLE` |
| 双语资源（`zh-CN` / `en`）、主题与原子配置持久化 | **Passed** | `I18N-01..04` 全通过：双语词表 101 键 0 缺失；切换语言与浅色/深色主题完整保留工程、脏标志、草稿与选点；锁定原因/来源/分类安全条在浅色与深色主题下均高对比度可见；`JsonShellSettingsStore` 采用临时文件写入→回读校验→原子替换，且忽略篡改解锁字段 |
| 锁定还原、Release 构建与单元测试 | **Passed** | `dotnet restore Animusphere.slnx --locked-mode` 退出码 `0`；`dotnet build -c Release --no-restore` 0 警告 0 错误（含 Avalonia 编译绑定）；xUnit `270/270` 全通过；`Animusphere.Desktop --smoke-test` 退出码 `0` |
| 界面实跑与截图证据 | **Passed** | 独立验证器 `41/41` 断言全通过，实跑 Avalonia 12 窗口并产出 6 张全窗口 PNG 截图（详见第 4 节与 `screenshots/manifest.tsv`） |
| 组合根接线（Bootstrap → A1） | **NotRun / Blocked（待 B 审定接线）** | `src/Animusphere.Desktop/Bootstrap/*` 属 B 独占白名单，保持只读未改；已提交 `docs/tasks/ALPHA-SHELL/wiring-request-for-B.md` |
| 下游模块真实端到端联动（`ALPHA-I18N` / `I` / `ALPHA-REF` / `ALPHA-UI` / `ALPHA-M`） | **NotRun** | 属 A1 之后第二批或并行模块，当前未在 `Bootstrap` 接线；端口与不可用回退均已验证 |
| macOS ARM64 / Linux x64 跨平台复核与普通 FSM 自主求解 | **NotRun / Blocked** | 本机仅 Windows x64 且按指令仅本地提交不推送；普通 FSM 求解按 ADR-0007/0008 保持永久锁定 |

---

## 2. 交付文件清单与白名单核查

全部新增/修改文件严格限定在白名单 `src/Animusphere.Desktop/Workspace/`、`src/Animusphere.Desktop/Shell/`、`docs/tasks/ALPHA-SHELL/` 内；未触碰 `Bootstrap/`、`Editor/`、`Animusphere.Cufsm/`、`tests/`、`*.csproj`、`packages.lock.json`、CI、冻结数据、上游或其他工作树。

### 2.1 `src/Animusphere.Desktop/Workspace/`（6 个文件）
- `WorkspaceDiagnosticCodes.cs`：区域无关的稳定诊断码与错误码常量（分析锁、模块不可用、选点校验、异步过期、脏工程保护、配置防篡改）。
- `ResultProvenanceAndSelectionModels.cs`：`ResultSourceKind`、`ResultProvenanceDescriptor`、`ModeSelectionKey`（严格遵守 ADR-0008 字段）、`WorkspaceResultDescriptor`、`ResolvedEigenpair`。
- `DesktopModulePorts.cs`：`ModuleAvailabilityState`、`ShellModuleSlot`、`IWorkspaceResultAccessor`、`IProjectStoragePort` / `UnavailableProjectStoragePort`、`IReferenceDataPort` / `UnavailableReferenceDataPort`、`IDirtyProjectPrompt` / `CancelDefaultDirtyProjectPrompt`、`IShellLocalizationBackend`。
- `FsmAnalysisServiceBoundary.cs`：`AnalysisInvocationOrigin`（7 类入口）、`AnalysisCapabilityReport`、`AnalysisAttemptRecord`、`AnalysisAdmissionDecision`、`AnalysisExecutionResponse`、`IFsmAnalysisService`、`LockedFsmAnalysisService`。
- `EditorDraftSnapshot.cs`：无损捕获/应用/重置 Task H `DesktopEditorViewModel` 输入草稿与单位的桥接记录（不修改 `Editor/`）。
- `ActiveProjectWorkspace.cs`：`IActiveProjectWorkspace`、`ActiveProjectWorkspace`、`WorkspaceSnapshot`、`WorkspaceAsyncToken`、`ProjectTransitionResult`（单活动工程、编辑版本、脏工程守卫、只读参考与复制可编辑、异步取消与旧结果丢弃、重开剥离未认证审批状态）。

### 2.2 `src/Animusphere.Desktop/Shell/`（13 个文件）
- `Localization/ShellStringResources.cs`：`zh-CN` / `en` 完整双语资源词表（101 键全对齐）与缺键检查。
- `Localization/ShellLocalizationService.cs`：`IShellLocalizationService` / `ShellLocalizationService`（支持运行时无损切换与 `ALPHA-I18N` 后端桥接）。
- `Settings/ShellSettingsStore.cs`：`ShellThemePreference`、`ShellSettings`、`IShellSettingsStore`、`JsonShellSettingsStore`（原子替换、坏文件安全回退、忽略篡改解锁属性）。
- `Theme/ShellThemeService.cs`：`IShellThemeService` / `ShellThemeService`（Light / Dark / System 切换）。
- `Commands/ShellCommandRouter.cs`：`ShellCommandId`、`IShellCommandRouter` / `ShellCommandRouter`（集中命令路由与多入口分析锁拦截）。
- `Hosting/ShellModuleHostRegistry.cs`：`IShellModuleViewProvider`、`EditorModuleViewProvider`、`IShellModuleHostRegistry` / `ShellModuleHostRegistry`（宿主槽位与未接线不可用元数据）。
- `ShellViewModel.cs`：外壳聚合根 ViewModel（菜单、工具栏、高对比度持久安全条、视图宿主切换、能力诊断页、命令日志、状态栏）。
- `ShellServiceCollectionExtensions.cs`：`services.AddDesktopShell(...)` DI 注册扩展（对下游模块端口使用 `TryAddSingleton`）。
- `Views/ShellWorkspaceView.axaml` 与 `Views/ShellWorkspaceView.axaml.cs`：Avalonia 12 编译绑定主视图（全 `x:DataType` 声明）。
- `Views/DirtyProjectDialogWindow.axaml` 与 `Views/DirtyProjectDialogWindow.axaml.cs`：双语保存/放弃/取消确认对话框与 `AvaloniaDirtyProjectPrompt`。
- `Views/ShellWindowClosingCoordinator.cs`：供 B 在 `MainWindow.axaml.cs` 挂载的窗口关闭脏工程拦截器。

### 2.3 `docs/tasks/ALPHA-SHELL/`（10 个文件）
- `acceptance.md`（本报告）
- `wiring-request-for-B.md`（向 B 与集成人提交的 Bootstrap 接线说明、端口签名汇总与契约审查意见）
- `win-x64-verification.json`（41 项运行时断言与 6 张截图的结构化校验记录）
- `screenshots/manifest.tsv` 与 `screenshots/01..06-*.png`（6 张 Avalonia 12 实跑全窗口截图）

---

## 3. 实测命令与退出码记录

> 说明：本机全局 PowerShell 配置包含 Starship 提示符，在非交互终端下会出现 `[ERROR] - (starship::print): Under a 'dumb' terminal (TERM=dumb).`；所有验证命令均已使用 `pwsh -NoProfile` 执行，不影响任何命令退出码与验证结果。

| 序号 | 命令 | 退出码 | 实测结果摘要 |
| --- | --- | --- | --- |
| 1 | `git -C D:/00-Code/Animusphere-alpha-shell worktree list` | `0` | 确认 `D:/00-Code/Animusphere-alpha-shell` 登记在 `codex/alpha-shell` |
| 2 | `git -C D:/00-Code/Animusphere-alpha-shell rev-parse "refs/tags/alpha2-plan-base^{commit}" HEAD` | `0` | 两者均精确等于 `aaf7ec3584cbba1ca1074bc106249eced41533ae` |
| 3 | `git -C D:/00-Code/Animusphere-alpha-shell status --short --branch` | `0` | 启动前 `## codex/alpha-shell`（干净） |
| 4 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-shell; dotnet --version"` | `0` | `10.0.115`（命中 `global.json`） |
| 5 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-shell; dotnet restore Animusphere.slnx --locked-mode"` | `0` | 3 个项目包锁校验通过 |
| 6 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-shell; dotnet build Animusphere.slnx -c Release --no-restore"` | `0` | `0 个警告，0 个错误`（含 `ShellWorkspaceView.axaml`、`DirtyProjectDialogWindow.axaml` 编译绑定） |
| 7 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-shell; dotnet test Animusphere.slnx -c Release --no-build"` | `0` | `失败: 0，通过: 270，跳过: 0，总计: 270`（含 `ArchitectureDependencyTests`、`IntegrationGuardTests` 与 Task H 守卫测试） |
| 8 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-shell; dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test"` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| 9 | 隔离运行时与界面验证程序 `AlphaShellVerifier.exe`（位于仓库外 scratch 目录，编译并实跑引用 `Animusphere.Desktop.csproj`） | `0` | `41/41 passed, 0 failed, 6 screenshots captured`（详见 `win-x64-verification.json`） |

### 3.1 验证器首次超时挂起根因与修复记录
首次运行仓库外临时测试程序 `AlphaShellVerifier` 时，在 `SetupWithoutStarting()` 安装 `AvaloniaSynchronizationContext` 后于 STA 线程直接调用了 `.GetAwaiter().GetResult()` 等待异步测试任务，导致经典 `AvaloniaSynchronizationContext` 线程死锁。已通过以下措施彻底修复并复验通过：
1. 在测试程序内改为 `PumpUntilCompleted` 循环泵送 `Dispatcher.UIThread.RunJobs()` 并附带单步 15s 超时；
2. 增加 60s 全局看门狗超时保护，超时即打印诊断并以退出码 `124` 退出；
3. 窗口关闭并刷新 `Dispatcher` 后显式调用 `Environment.Exit(exitCode)` 确保进程立即退出。
该问题仅存在于仓库外验证器脚本中；生产 `Shell` / `Workspace` 代码均遵循异步 `await` 链路，无同步阻塞调用。

---

## 4. 实跑界面截图清单（6 张全窗口验证）

详见 `docs/tasks/ALPHA-SHELL/screenshots/manifest.tsv`，所有截图均已人工逐张视觉复查（并在首轮检查中发现浅色主题下锁定条右上按钮对比度偏低，已显式加固为高对比度琥珀色按钮后重新构建并复拍）：

| 截图文件 | 分辨率 | 验证内容 |
| --- | --- | --- |
| `screenshots/01-shell-zh-light-editor.png` | 1440×900 | 简体中文 + 浅色主题：顶部菜单/工具栏、高对比度锁定/来源/分类持久安全条、宿主内嵌 Task H 编辑器与 ST170 实时截面预览、编辑后脏标记 `*` 与 `版本 v2` |
| `screenshots/02-shell-en-dark-editor.png` | 1440×900 | English + 深色主题：切换语言与主题后无损保留编辑草稿（`t = 4.2`）、脏标志与输入/网格哈希，安全条与按钮在深色模式下高对比度清晰可读 |
| `screenshots/03-shell-zh-light-unavailable-curves.png` | 1440×900 | 简体中文 + 浅色主题：`屈曲特征曲线 (ALPHA-UI)` 未接线槽位清晰展示模块不可用卡片、负责模块、端口签名与不可用原因 |
| `screenshots/04-shell-en-dark-unavailable-mode3d.png` | 1440×900 | English + 深色主题：`3D Mode Shape (ALPHA-M)` 未接线槽位清晰展示不可用卡片与同源特征对端口签名 |
| `screenshots/05-shell-zh-light-analysis-lock-diagnostics.png` | 1440×900 | 简体中文 + 浅色主题：`分析锁与能力诊断` 视图展示 `LockedFsmAnalysisService` 能力报告（`IsRunnable=false`、`CanBeUnlockedBySettings=false`、`Blocked`）、输入约束、多入口失败链及外壳命令日志 |
| `screenshots/06-shell-zh-dirty-project-dialog.png` | 520×179 | 简体中文：脏工程关闭确认对话框（`保存并继续` / `放弃更改` / `取消`），并明确提示 Task I 未接线时选择保存将报告失败并保留原工程 |

---

## 5. 差异、阻塞与后续依赖

1. **Blocked（待 B 接线形成 A1）**：`Bootstrap/DesktopCompositionRoot.cs`、`Bootstrap/MainWindow.axaml(.cs)`、`Bootstrap/Program.cs` 属 B 独占白名单，需集成人按 `docs/tasks/ALPHA-SHELL/wiring-request-for-B.md` 审阅并接线，结合 `ALPHA-I18N` 形成正式产品基点 **A1**。
2. **NotRun（未接线模块端到端）**：
   - 真实 `ALPHA-I18N` 外部资源桥接（接口 `IShellLocalizationBackend` 已预留）；
   - 真实 `Task I` 项目包往返、损坏包/未知版本诊断与原子保存（接口 `IProjectStoragePort` 已预留，当前由 `UnavailableProjectStoragePort` 显式报不可用）；
   - 真实 `ALPHA-REF` 100×10 冻结目录验签与 76 DOF 列解析（接口 `IReferenceDataPort` 已预留）；
   - 真实 `ALPHA-UI` 曲线视图与 `ALPHA-M` 三维振型视图交互联动（接口 `IWorkspaceResultAccessor` + `ModeSelectionKey` + `IShellModuleViewProvider` 已预留）。
3. **NotRun / Blocked（跨平台与数值线）**：
   - `osx-arm64` 实机交互与 `linux-x64` 无界面 CI 复跑（本机仅 Windows x64，且本任务不推送远程）；
   - 普通 FSM 自主求解与 ST170 分类/规范承载力输入按 ADR-0007 / ADR-0008 继续保持永久锁定。
