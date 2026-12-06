# Animusphere · ALPHA-SHELL 向 B（集成人）提交的端口签名、接线说明与契约审查单

- **提交来源**：`ALPHA-SHELL`（分支 `codex/alpha-shell`，基点 `refs/tags/alpha2-plan-base^{commit}` = `aaf7ec3584cbba1ca1074bc106249eced41533ae`）
- **目标对象**：B 职能集成人（独占 `src/Animusphere.Desktop/Bootstrap/`、核心契约、项目文件、包锁与 CI）
- **目标里程碑**：与 `ALPHA-I18N` 审查合入并连接 `Bootstrap` 后签发 **A1**

---

## 1. 共享契约缺口审查结论（零核心接口复制）

经核查 `src/Animusphere.Cufsm/Contracts/*` 与 `src/Animusphere.Cufsm/Engineering/*`，**本任务未复制任何核心契约，也无需为 A1 修改 `Animusphere.Cufsm`**：
- 直接复用核心类型：`AnalysisInput`、`AnalysisResult`、`LengthAnalysisPointResult`、`BucklingMode`、`BatchAnalysisRequest`、`BatchProgressReport`、`BatchAnalysisResult`、`SectionMesh`、`ProjectPackageManifest`、`EigenvectorBinaryDescriptor`、`ResultStalenessState`、`LengthParameterKind`、`EndConditionKind`、`ExecutionStatus`、`ConvergenceStatus`、`VerificationStatus`、`ModeClassificationStatus`、`Diagnostic`、`OperationResult<T>`。
- 所有新增桌面端口均位于 `Animusphere.Desktop.Workspace` 与 `Animusphere.Desktop.Shell`，核心库 `Animusphere.Cufsm` 保持零 UI / DI / 存储依赖（已由 `ArchitectureDependencyTests` 回归验证）。

### 供 B 后续评估的 2 项非阻塞契约建议（不阻塞 A1）
1. **`IFsmAnalysisService` 未来归属**：当前按 ADR-0008 置于 `Animusphere.Desktop.Workspace`（仅 Alpha 2 不可执行实现 `LockedFsmAnalysisService`）。待 Alpha 3 / Task K 准入时，如无界面 CLI/批处理也需要同一应用服务边界，建议由 B 将 `IFsmAnalysisService` 及其核心结果包装类型审定后上移至 `Animusphere.Cufsm.Contracts`（保持现有方法签名与 `AnalysisInput`/`AnalysisResult` 复用不变）。
2. **`ProjectPackageManifest` 来源字段扩展**：当前 `ProjectPackageManifest` 已覆盖 `InputSnapshotSha256`、`StalenessState`、`ExecutionStatus`、`VerificationStatus` 与 `EigenvectorEntries`；后续 Task I 在保存外部导入冻结参考时，可由 B 评估在包内元数据中附带 `ResultProvenanceDescriptor`（来源枚举、导入渠道与冻结身份）以全程保持 ADR-0008 溯源。

---

## 2. 桌面核心端口签名一览（供 A1 后下游模块消费）

### 2.1 只读结果与选择键端口（`Animusphere.Desktop.Workspace`）
- **`ResultSourceKind`**：`None | FrozenMatlab | ExternalImport | Synthetic | Autonomous | InternalMatlabExperiment`
- **`ResultProvenanceDescriptor`**：记录实际来源、`UnderlyingFrozenSourceKind`（外部冻结副本保留冻结身份）、`ImportChannel`、`DatasetId`、`ModelId`、`ResultDigestSha256`、`UnitsSummary`、`IsReadOnlyReference`、`IsSyntheticDevelopmentOnly`、`IsVerifiedTrustedManifest`、`UpstreamCommit`。
- **`ModeSelectionKey`**（严格遵循 ADR-0008）：
  - `SourceKind`、`DatasetId`、`ModelId`、`ResultDigestSha256`、`LengthKind`、`OriginalLengthIndex`（0 基，`DisplayLengthOrdinal = OriginalLengthIndex + 1`）、`OriginalModeNumber`（1 基）、`ClusterOrBasisId`（未知显式 `null`）、`ProjectVersion`。
- **`IWorkspaceResultAccessor`**（供 `ALPHA-UI`、`ALPHA-M`、`I` 消费）：
  - `WorkspaceSnapshot CurrentSnapshot { get; }`
  - `WorkspaceResultDescriptor? ActiveResult { get; }`
  - `ModeSelectionKey? ActiveSelection { get; }`
  - `bool HasCurrentUsableResult { get; }`
  - `event EventHandler<WorkspaceChangedEventArgs>? WorkspaceChanged;`
  - `event EventHandler<ModeSelectionChangedEventArgs>? SelectionChanged;`
  - `OperationResult<ModeSelectionKey> TrySelectMode(ModeSelectionKey key);`
  - `void ClearSelection(string reason);`
  - `OperationResult<ResolvedEigenpair> TryResolveSelectedEigenpair();`
  - `OperationResult<ResolvedEigenpair> TryResolveEigenpair(ModeSelectionKey key);`

### 2.2 锁定的普通 FSM 分析服务边界（`Animusphere.Desktop.Workspace`）
- **`IFsmAnalysisService`**（Alpha 2 默认绑定 `LockedFsmAnalysisService`）：
  - `AnalysisCapabilityReport GetCapabilityReport();`
  - `AnalysisAdmissionDecision EvaluateAdmission(AnalysisInvocationOrigin origin, AnalysisInput? input = null, WorkspaceSnapshot? workspace = null);`
  - `Task<AnalysisExecutionResponse> RunSingleAnalysisAsync(AnalysisInput input, AnalysisInvocationOrigin origin, IProgress<AnalysisProgressReport>? progress = null, CancellationToken cancellationToken = default);`
  - `Task<OperationResult<BatchAnalysisResult>> RunBatchAnalysisAsync(BatchAnalysisRequest request, AnalysisInvocationOrigin origin, IProgress<BatchProgressReport>? progress = null, CancellationToken cancellationToken = default);`

### 2.3 下游模块接入端口（`TryAddSingleton` 可直接替换）
| 下游模块 | 需实现的桌面接口 | Shell 默认回退行为 |
| --- | --- | --- |
| `ALPHA-I18N` | `IShellLocalizationBackend` | `ShellLocalizationService` 内置 `zh-CN` / `en` 101 键兜底，接入后优先委托外部后端并同步 `CultureChanged` |
| `I` | `IProjectStoragePort` | `UnavailableProjectStoragePort`（返回 `WORKSPACE_STORAGE_PORT_UNAVAILABLE`，脏工程保存失败时保留原工程） |
| `ALPHA-REF` | `IReferenceDataPort` + `IShellModuleViewProvider(ReferenceInspector)` | `UnavailableReferenceDataPort`（返回 `WORKSPACE_REFERENCE_PORT_UNAVAILABLE`，拒绝补合成向量） |
| `ALPHA-UI` | `IShellModuleViewProvider(BucklingCurve)`（消费 `IWorkspaceResultAccessor`） | 宿主视图展示不可用卡片与端口签名 |
| `ALPHA-M` | `IShellModuleViewProvider(Mode3D)`（消费 `IWorkspaceResultAccessor.TryResolveEigenpair`） | 宿主视图展示不可用卡片与端口签名 |

---

## 3. `Bootstrap/` 最小接线步骤（形成 A1）

### 3.1 `src/Animusphere.Desktop/Bootstrap/DesktopCompositionRoot.cs`
在 `services.AddDesktopEditor();` 之后注册 `ALPHA-I18N` 适配器（若同批合入）及 `services.AddDesktopShell();`：

```csharp
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Shell;
// 若同批合入 ALPHA-I18N，在 AddDesktopShell() 之前注册其 IShellLocalizationBackend 适配器：
// services.AddSingleton<IShellLocalizationBackend, ...>();

services.AddDesktopEditor();
services.AddDesktopShell();
```

说明：
- `AddDesktopShell()` 已通过 `ValidateScopes = true, ValidateOnBuild = true` 严格验证。
- 所有可选模块端口均采用 `TryAddSingleton`，因此 B 在 `AddDesktopShell()` 之前注册真实实现即可自动覆盖默认 `Unavailable*` 适配器；多个 `IShellModuleViewProvider` 通过 `IEnumerable<IShellModuleViewProvider>` 自动聚合。

### 3.2 `src/Animusphere.Desktop/Bootstrap/MainWindow.axaml.cs`
将主窗口内容从 `EditorWorkspaceView` 升级为 `ShellWorkspaceView`，并挂载窗口关闭脏工程拦截器 `ShellWindowClosingCoordinator`：

```csharp
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Views;

public MainWindow(
    MainWindowViewModel viewModel,
    ShellWorkspaceView shellView,
    ShellViewModel shellViewModel,
    ShellWindowClosingCoordinator closingCoordinator)
    : this(viewModel)
{
    Content = shellView;
    Title = shellViewModel.WindowTitle;
    shellViewModel.PropertyChanged += (_, e) =>
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(ShellViewModel.WindowTitle))
        {
            Title = shellViewModel.WindowTitle;
        }
    };
    closingCoordinator.Attach(this, shellViewModel);
}
```

建议同步将 `MainWindow.axaml` 默认尺寸调整为 `Width="1400" Height="880" MinWidth="1040" MinHeight="620"`。

### 3.3 `src/Animusphere.Desktop/Bootstrap/Program.cs`（`--smoke-test` 扩展建议）
在 `RunStartupSmokeTest()` 中增加解析 `ShellViewModel` 与 `IFsmAnalysisService` 并断言：
1. `!analysisService.GetCapabilityReport().IsRunnable`
2. `!analysisService.GetCapabilityReport().CanBeUnlockedBySettings`
3. `!shellViewModel.IsAnalysisUnlocked`
4. `shellViewModel.Localization.FindMissingKeys("zh-CN").Count == 0`
5. `shellViewModel.Localization.FindMissingKeys("en").Count == 0`
6. `!shellViewModel.CommandRouter.CanExecute(ShellCommandId.AnalysisRunSingle)`

---

## 4. 脏工程处理与安全边界核对要点（供独立审查）
- **脏工程四类流转**：`NewProjectAsync`、`OpenProjectAsync`、`ImportReferenceAsync` / `ReloadReferenceAsync`、`CloseProjectAsync`、`RequestExitAsync` 均先经 `HandleDirtyGuardAsync` 询问 `Save / Discard / Cancel`。
- **取消与失败零破坏**：选择 `Cancel` 或 `Save` 失败、打开损坏包失败、导入伪造清单参考失败时，原活动工程 `ProjectId`、`IsDirty`、`EditVersion`、草稿输入与结果引用保持原样不破坏。
- **只读参考与复制可编辑**：导入参考切换为 `ProjectAccessMode.ReadOnlyReference`；调用 `CopyReferenceToEditableProject()` 立即清空 `ActiveResult` 与 `ActiveSelection`（剥离参考结果资格）。
- **多入口分析锁**：菜单、工具栏、Task H 编辑器、命令路由、批处理、直接服务调用及项目重开共 7 类入口均经 `IFsmAnalysisService.EvaluateAdmission` 校验，Alpha 2 恒为拒绝并写入 `AttemptChain`。
