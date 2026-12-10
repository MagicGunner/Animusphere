# Animusphere K2-R3-UI 桌面界面交付与验证报告

## 1. 任务身份、基线与白名单核验

| 项目 | 实测值 |
|---|---|
| 任务范围 | Animusphere K2-R3-UI（四工况输入、组合工况默认固定轴力及可选同比例加载、轴向与弯曲符号提示、参考应力预览、曲线 `\|Mcr\|`/状态留空与三维同源联动，保留取消、输入变更失效、迟到结果拒收及同次运行原半波长索引与模态号绑定） |
| 专用工作树 | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r3-ui` |
| 分支 | `codex/k2-r3-ui` |
| 开工基线 | `1a881a9472803f22c3de1ab5f12223af18b968e7`（`Define the K2-R3 load path and preview contracts on accepted R2`） |
| 仅改白名单路径 | `src/Animusphere.Desktop/Editor/`（未改由 P3 持有的 `EditorInputFingerprint.cs`）、`src/Animusphere.Desktop/Curves/`、`src/Animusphere.Desktop/Modes/`、`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/R3/` |
| 受保护路径核验 | `src/Animusphere.Cufsm/`、`EditorInputFingerprint.cs`、`Workspace/`、`Storage/`、`Bootstrap/`、`Shell/`、`*.csproj`、`packages.lock.json`、R1/R2 文档与历史证据零修改 |
| 生产锁与 A-01 锁状态 | 完整保留：`IFsmAnalysisService`（`LockedFsmAnalysisService`）、Shell 菜单/工具栏锁、`DesktopEditorViewModel.IsSolverExecutionUnlocked => false`、主轴弯矩 `M11/M22` A-01 锁全部保持生效 |
| 测试替身隔离 | 生产目录 `src/Animusphere.Desktop/` 零 `IInternalFsmAnalysisService` / `IInternalFsmLoadingPreviewService` 测试替身；运行时验证器 `K2R3UiVerifier` 仅存放于临时目录，未进入仓库 |
| 实测平台 | Windows x64（`.NET SDK 10.0.115`）；Linux x64 / macOS ARM64 / 干净断网 Windows x64 客户机为 `NotRun` |
| 实机真实求解验收状态 | `PendingIntegrationWithK2R3Core`（待总控合入 `codex/k2-r3-core`、扩展 `EditorDraftSnapshot`/结果持久化并部署原生 G3-R 载荷后，在 Windows x64 交付目录实测四工况与两条路径） |

## 2. K2-R3-UI 功能逐项实现

1. **四工况输入与组合工况路径（`Editor/LoadingEditorViewModel.cs`、`K2LoadingDraftModels.cs`、`Views/EditorWorkspaceView.axaml`）**
   - 在荷载编辑卡新增 **K2-R3 四工况加载（结构化）** 与 **手工形心合力/节点应力（兼容 R1/R2）** 模式切换，默认保持旧 R1/R2/ST170 兼容路径。
   - 完整实现四种 `FsmLoadCase`：
     - **纯压（`PureCompression`）**：隐藏组合路径与弯曲控件；构造 `FsmLoadingRequest(PureCompression, Proportional, null, 0, null, null)`，由 Core 按当前网格自动生成 `Nref = A × 1 MPa`。
     - **纯弯（`PureBending`）**：隐藏组合路径，显示形心几何弯曲轴（`SectionHorizontalX` `Mx` / `SectionVerticalZ` `Mz`）与方向（`+1` / `-1`）；构造 `FsmLoadingRequest(PureBending, Proportional, axis, dir, null, null)`，由 Core 自动归一化 `max|σ_var| = 1 MPa`。
     - **压弯（`CompressionBending`）** 与 **拉弯（`TensionBending`）**：仅在此两类组合工况显示加载路径选择，默认 **固定轴力 `N0`（`FixedAxialForce`）**，可选 **同比例加载（`Proportional`）**。
   - **固定轴力 `N0` 与平均轴向应力辅助换算**：
     - 轴力输入默认单位 `kN`（支持 `kN` ↔ `N` 无损切换，不改变物理值与规范输入哈希，不重复调用 `PrepareLoading`）。
     - 压弯固定路径支持 `N0 ≥ 0`（含 `N0 = 0` 零预载，冻结后 `FixedAxialForceN = 0.0`，与纯弯 `FixedAxialForceN = null` 产生不同 `EditorInputFingerprint` 哈希），拒绝负值；拉弯要求严格负值 `N < 0`。
     - 平均轴向应力辅助输入按当前中线面积 `A` 一次性换算为 `N0` 并保存；后续修改截面尺寸或壁厚时严格保持 `N0` 不变、重新计算 `N0 / A` 并刷新预览。
   - **同比例加载（`Proportional`）**：
     - 输入带符号参考轴力 `Nref` 与严格正的参考弯矩幅值 `|Mref| > 0`（支持 `kN·m` ↔ `N·mm` 无损切换），由弯曲方向 `+1`/`-1` 唯一确定参考弯矩符号，并实时显示等效带符号参考弯矩。
   - **轴向与弯曲符号提示（中英文）**：
     - 动态呈现轴力压正拉负提示及 `Mx`/`Mz` 与 `+1`/`-1` 四种组合的受压/受拉侧提示（从 `-y` 向 `+y` 看，`+x` 向右、`+z` 向上；对称截面 `Ixz=0` 规则与非对称截面完整惯性张量 `Ixz` 耦合说明），语言切换不触碰草稿与规范哈希。

2. **参考应力预览与冻结输入接线（`LoadingEditorViewModel.cs`、`DesktopEditorViewModel.cs`、`EditorServiceCollectionExtensions.cs`、`SectionCanvasControl.cs`）**
   - DI 通过 `sp.GetService<IInternalFsmLoadingPreviewService>() ?? sp.GetService<IInternalFsmAnalysisService>() as IInternalFsmLoadingPreviewService` 可选解析预览服务，不在生产 DI 注册替身；缺少预览服务时报告 `K2.Blocked` 且绝不伪造应力。
   - 仅当网格（`ContentHash`）或单位换算后的物理 `FsmLoadingRequest` 改变时调用 `PrepareLoading(mesh, request)`，不启动 Worker 或发布结果；校验返回应力与当前网格节点 ID 严格对齐。
   - 荷载卡与截面画布（可选「应力预览」图层）实时展示规范化可变载荷、固定 `N0`、固定应力 `σ_fixed`、可变参考应力 `σ_variable` 及按真实节点 ID 对齐的逐节点应力表。
   - `DesktopEditorViewModel.EvaluateAll` 将预览返回的 `VariableLoading` 与 `FixedAxialForceN` 原样传入 `EditorInputFingerprint.Compute` 和 `AnalysisInput.CreateSignatureSweep`；若在一般边界构件模式携带 `FixedAxialForceN`，给出明确校验错误。

3. **曲线、分点状态与三维同源联动（`K2InternalAnalysisViewModel.cs`、`Curves/`、`Modes/`）**
   - **主结果与纵轴**：纯压主结果为 `Ncr`、`σcr`（默认纵轴 `λ`）；纯弯与轴弯 Autonomous 结果主结果为带符号 `Mcr`，曲线默认纵轴 `|Mcr| (kN·m)`（支持切换 `λ` 并保持选点），横轴半波长 `a (mm)`；`CurveSample.LoadFactor` 保持原无量纲 `λ` 以兼容既有冻结参考检查。
   - **逐半波状态（`FsmBucklingPointStatus`）**：完整区分 `CertifiedModes`、`InitialCritical`（初始已临界）、`InitialUnstable`（初始已失稳）、`InitialIndeterminate`（初态未确定）、`NoPositiveRoot`（未找到有效正根）及 `Uncertified`（未通过认证）。非认证点在曲线上留空且禁止选中，绝不填零、不取负根绝对值、不回退参考曲线；全扫描无有效正根时展示完整分点诊断且无可选曲线或三维模态。
   - **详情与总应力**：曲线详情与三维模态面板同时展示加载路径、`a`、模态号、簇 ID、残差、`λ`、带符号 `N0` 或参考/临界 `N/M`，以及分别列出的 `σ_fixed`、`σ_variable` 与按节点 ID 对齐计算的临界总应力 `σ_total = σ_fixed + λcr·σ_variable`。
   - **同次运行守卫与并发**：`ResolvedEigenpairSceneAdapter` 增加 `IsPointCertified(runPoint)` 门控，三维缩放仅作用于显示；保留取消、输入变更立即失效、迟到结果拒收（`WorkspaceAsyncToken` / `TryCommitAsyncResult`）以及按同次运行原半波长索引和原模态号绑定。

## 3. 自动化测试与验证证据

| 检查项 | 命令 | 平台 / SDK | 退出码 | 结果摘要 |
|---|---|---|---:|---|
| 锁定还原 | `dotnet restore Animusphere.slnx --locked-mode` | Win x64 / 10.0.115 | 0 | Pass |
| Release 构建 | `dotnet build Animusphere.slnx -c Release --no-restore` | Win x64 / 10.0.115 | 0 | Pass（0 警告，0 错误） |
| 全量 xUnit 测试 | `dotnet test Animusphere.slnx -c Release --no-build` | Win x64 / 10.0.115 | 0 | **342 / 342 通过**（含新增 2 项 K2-R3 静态守卫与契约测试，0 失败，0 跳过） |
| 桌面冒烟测试 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --smoke-test` | Win x64 / 10.0.115 | 0 | `Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| Shell 双语与渲染检查 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-shell <scratch>/shell2` | Win x64 / 10.0.115 | 0 | 双语目录审计干净（含全部 K2-R3 词条），草稿/脏状态/哈希不变，`zh.png` / `en.png` 渲染干净 |
| K1 Core 回归 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-k1-core <scratch>/k1-core2` | Win x64 / 10.0.115 | 0 | Pass |
| Product 参考联动回归 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-product <scratch>/product2` | Win x64 / 10.0.115 | 0 | Pass（1000 特征对 / 76000 DOF / 曲线 / 三维 / 保存重开） |
| K2 Core 实机检查（未打包目录） | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-k2-core <scratch>/k2-core2` | Win x64 / 10.0.115 | 2 | **Blocked**：未打包 `bin/Release/net10.0/` 不含原生 G3-R 库与清单，待总控集成 K2-R3-Core 后按交付目录实测 |
| K2-R3-UI 运行时验证（临时测试替身） | `dotnet run --project <scratch>/K2R3UiVerifier/K2R3UiVerifier.csproj -c Release -- <scratch>/k2-r3-ui-out2` | Win x64 / 10.0.115 | 0 | **101 / 101 断言通过**（四工况、固定默认/同比例切换、符号提示与中英切换不变性、无预览服务 `K2.Blocked`、`N0=0` 与纯弯哈希区分、`kN↔N` 哈希不变、平均应力换算与改壁厚保持 `N0` 重算 `N0/A`、`K2LoadingDraftState` 采集恢复往返、6 种 `FsmBucklingPointStatus` 混合扫描、`|Mcr|` 曲线与选点/簇绑定、全无根扫描、`σ_fixed+λcr·σ_variable`、三维缩放不变性、取消、输入失效、在途编辑迟到拒收及中英文渲染截图） |

## 4. 向 P3 交接事项与阻塞记录

- **工程草稿字段与持久化交接**：详见 [integrator-notes.md](integrator-notes.md)，已提供 `K2LoadingDraftState` 完整字段定义、默认值、规范 `FixedAxialForceN`（单位 `N`）规则、`CaptureK2LoadingDraft()` / `RestoreK2LoadingDraft(...)` 方法、旧 R1/R2 工程 `null` 回退语义，以及 `IInternalFsmLoadingPreviewService` 组合根接线说明。
- **平台与真实求解验收状态**：Windows x64 真实 K2-R3-Core 求解与打包交付验收状态为 `PendingIntegrationWithK2R3Core`；Linux x64、macOS ARM64 与干净断网 Windows x64 客户机保持 `NotRun`。
- 结构化验证记录见 [win-x64-verification.json](win-x64-verification.json)。
