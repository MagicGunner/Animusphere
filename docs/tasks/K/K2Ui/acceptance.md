# Animusphere K2-UI 桌面界面交付与验证报告

## 1. 任务身份、基线与白名单核验

| 项目 | 实测值 |
|---|---|
| 任务范围 | Animusphere K2-UI（复用 K1 编辑器、曲线和三维组件，对接 `IInternalFsmAnalysisService`） |
| 专用工作树 | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-ui` |
| 分支 | `codex/k2-ui` |
| 开工基线 | `35b7a74fd2c9310b53936b38508b0263488be4f5`（`Sign the K2 internal FSM contract and first Windows validation scope`） |
| 仅改白名单路径 | `src/Animusphere.Desktop/Editor/`、`src/Animusphere.Desktop/Curves/`、`src/Animusphere.Desktop/Modes/`、`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/` |
| 受保护路径核验 | `src/Animusphere.Cufsm/`、`Workspace/`、`Bootstrap/`、`Shell/`、`*.csproj`、`packages.lock.json`、冻结基准与历史证据零修改 |
| 生产锁状态 | 完整保留：`IFsmAnalysisService`（`LockedFsmAnalysisService`）、Shell 菜单/工具栏锁、`DesktopEditorViewModel.IsSolverExecutionUnlocked => false` 全部保持锁定 |
| 测试替身隔离 | 生产目录 `src/Animusphere.Desktop/` 零测试替身；测试替身仅用于独立临时验证程序（不提交至生产代码） |
| 实测平台 | Windows x64（`.NET SDK 10.0.115`）；Linux x64 / macOS ARM64 为 `NotRun` |
| 实机真实求解验收状态 | `PendingIntegration`（待总控合入 `codex/k2-core` 并在最终 Windows x64 内部包以真实 `IInternalFsmAnalysisService` 求解结果复核） |

## 2. K2-R1 UI 功能逐项实现

1. **复用 K1 编辑器并新增 K2-R1 内部验证编排（`Editor/`）**
   - 新增 `K2InternalAnalysisViewModel`（严格对接 `IInternalFsmAnalysisService`、`IActiveProjectWorkspace`、`DesktopEditorViewModel` 与双语 `EditorLabels`）。
   - 在 `EditorWorkspaceView.axaml` 顶部增加紧凑的 **K2-R1 内部验证条**（运行、取消、进度条、状态徽章、实时 `EvaluateAdmission` 准入预览、K2-R1 基准 `t=1.00` / 变体 `t=1.25` / 同步 `σref=1 MPa` 轴力快捷按钮，以及直达曲线与三维模态视图的导航按钮），并在右侧增加 `K2 计算` 页签（生产锁说明、实时准入、运行进度与同源哈希、结构化诊断列表、同次运行半波长可点击结果表）。
   - 未注册 `IInternalFsmAnalysisService` 时（合入前状态），DI 以可选方式解析（`GetService<IInternalFsmAnalysisService>()`），`ValidateOnBuild` 通过并诚实显示 `K2.Blocked`，绝不伪造或回退参考数据。
2. **进度、完成、失败、取消、输入失效与迟到结果拒绝**
   - **进度**：通过直接 UI 调度接收 `IProgress<AnalysisProgressReport>`，实时更新阶段、百分比和说明，且严格校验 `runId`、`WorkspaceAsyncToken`、规范输入哈希和网格哈希，丢弃过期进度事件。
   - **完成**：核验 `ExecutionStatus.Completed`、`ResultSourceKind.Autonomous`、`CertificationStatus != Failed`、`Manifest.InputHash`/`MeshHash` 一致及长度类型单一，计算确定性 `ResultDigestSha256`，经 `IActiveProjectWorkspace.TryCommitAsyncResult` 原子提交至工作区并自动绑定该次运行的主控最小正根特征对。
   - **失败与拒绝**：支持 `EvaluateAdmission` 及运行响应中的 `K2.NotSupported`、`K2.Blocked`、认证拒绝、超时与异常，展示结构化诊断，零结果绑定、绝不回退参考数据或合成数据。
   - **取消**：提供显式取消按钮，取消每轮独立 `CancellationTokenSource` 并同步响应 Shell/Workspace 取消；返回 `ExecutionStatus.Cancelled` 且无绑定结果。
   - **输入变化失效与迟到结果拒绝**：任意输入改动（如壁厚 `t=1.00 → 1.25 mm`、材料、荷载、半波长或工程切换）立即取消在途任务、标记旧结果为 `Stale`、清空曲线与三维视图；即使后端忽略取消令牌而迟到返回 `Completed`，`TryCommitAsyncResult` 与哈希/代号守卫也会严格拒绝并计入 `DiscardedLateResultCount` / `Workspace.DiscardedStaleAsyncResultCount`。
3. **曲线视图升级（`Curves/`）**
   - 复用 `CurveWorkspaceViewModel`、`CurveDatasetBuilder` 与 `CurvePlotControl`，新增 `ResultSourceKind.Autonomous` 徽章条（与生产锁条并存）及可选的在途运行进度/取消条。
   - 右侧检查器新增 **所选特征对明细**（`a/L`、`λ`、`Ncr`、`σcr`、残差、簇 ID）、**当前长度点全部模态（含簇内多模态）** 与 **同一次运行各长度点（最小正根）** 可点击列表，严格按原始长度索引与原始模态号调用 `TrySelectMode`（永不按 `λ` 查找）。
4. **三维模态同次运行绑定（`Modes/`）**
   - 强化 `ResolvedEigenpairSceneAdapter.ValidatePairingInvariants`：除既有的来源、数据集、模型、摘要、DOF 和纵向项检查外，新增校验 `BoundMeshHash` 与 `AnalysisResult.Points[OriginalLengthIndex]` 的精确半波长、边界条件、模态号、`λ`、`ClusterId` 及 `RawEigenvector` 逐分量一致，杜绝跨运行或跨半波长错配。
   - 为 `ResultSourceKind.Autonomous` 提供独立绿色来源徽章，显示 `Ncr`、残差及同次运行输入/网格绑定哈希；确认变形倍率 `DeformationScale` 与正负向翻转仅改变显示而不修改 `RawEigenvector` 或 `UnscaledDisplacements`。

## 3. 自动化测试与验证证据

| 检查项 | 命令 | 平台 / SDK | 退出码 | 结果摘要 |
|---|---|---|---:|---|
| 锁定还原 | `dotnet restore Animusphere.slnx --locked-mode` | Win x64 / 10.0.115 | 0 | Pass |
| Release 构建 | `dotnet build Animusphere.slnx -c Release --no-restore` | Win x64 / 10.0.115 | 0 | Pass（0 警告，0 错误） |
| 全量 xUnit 测试 | `dotnet test Animusphere.slnx -c Release --no-build` | Win x64 / 10.0.115 | 0 | **312 / 312 通过**（含既有 308 + 新增 K2-UI 4 项，0 跳过） |
| 桌面冒烟测试 | `Animusphere.Desktop.exe --smoke-test` | Win x64 / 10.0.115 | 0 | `Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| Shell 双语与草稿守卫 | `Animusphere.Desktop.exe --verify-shell` | Win x64 / 10.0.115 | 0 | 双语目录审计干净（含所有新增 K2 词条），草稿/脏状态/哈希不变 |
| K1 Core 回归 | `Animusphere.Desktop.exe --verify-k1-core` | Win x64 / 10.0.115 | 0 | 开/闭口/自定义建模、重开与求解锁全部通过 |
| Product 参考联动回归 | `Animusphere.Desktop.exe --verify-product` | Win x64 / 10.0.115 | 0 | ST170、工程往返、1000 对参考曲线与三维联动、生产锁全通过 |
| K2-UI 运行时验证（测试替身） | 独立临时程序 `K2UiVerifier`（仅测试，未入生产源码） | Win x64 / 10.0.115 | 0 | **41 / 41 断言通过**（未接线 `K2.Blocked`、进度、完成、`Autonomous` 曲线/三维联动、同次运行半波长与簇内选点、仅显示缩放、跨半波长拒绝、厚度改写失效与重算、协作取消、取消后迟到拒绝、编辑后迟到拒绝、新运行覆盖旧运行迟到拒绝、`K2.NotSupported`、失败/来源错/认证失败/哈希错拒绝、双语切换保护、生产锁复核） |

## 4. 阻塞项与后续集成依赖

- **实机真实求解验收**：本分支按白名单不包含 `IInternalFsmAnalysisService` 的真实求解实现（属 `codex/k2-core`）及 `Bootstrap` 注册（由总控集成）。待总控合入 `codex/k2-core` 与 `codex/k2-ui` 并在 `DesktopCompositionRoot` 注册真实 `IInternalFsmAnalysisService` 后，按 `docs/agents/K.md` K2-R1 在最终 Windows x64 内部包执行真实求解验收。
- **跨平台状态**：Linux x64、macOS ARM64 与干净断网 Windows x64 客户机保持 `NotRun`。
- 接线详情见 [wiring-request-for-K2Core.md](wiring-request-for-K2Core.md)，结构化验证记录见 [win-x64-verification.json](win-x64-verification.json)。
