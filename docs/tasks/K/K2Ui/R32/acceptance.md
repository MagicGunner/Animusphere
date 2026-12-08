# Animusphere K2-R3.2-UI 桌面界面交付与验证报告

## 1. 任务身份、基线与白名单核验

| 项目 | 实测值 |
|---|---|
| 任务范围 | Animusphere K2-R3.2-UI（复用现有编辑器、曲线和三维组件；经签署扫描上限说明与范围边界提示；分别显示扫描边界最小值、内部谷值及其状态；通过同次运行原长度索引与原模态号联动三维；展示分支证据、完整根簇及未判定/歧义状态；模态类别沿用未分类 `ModeClassificationStatus.Unclassified`） |
| 专用工作树 | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r32-ui` |
| 分支 | `codex/k2-r32-ui` |
| 开工基线 | `d887c1cdaa2caba27f63f2b7e5311bdd489e15e4`（`Define the K2-R3.2 long-wavelength result contract`） |
| 仅改白名单路径 | `src/Animusphere.Desktop/Editor/`（未改由 P3 持有的 `EditorInputFingerprint.cs`）、`src/Animusphere.Desktop/Curves/`、`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/R32/` |
| 受保护路径核验 | `src/Animusphere.Cufsm/`、`EditorInputFingerprint.cs`、`src/Animusphere.Desktop/Modes/`（严格通过现有接口复用）、`Workspace/`、`Storage/`、`Bootstrap/`、`Shell/`、`*.csproj`、`packages.lock.json` 与历史证据零修改 |
| 生产锁与 A-01 锁状态 | 完整保留：`IFsmAnalysisService`（`LockedFsmAnalysisService`）、Shell 锁、`DesktopEditorViewModel.IsSolverExecutionUnlocked => false`、主轴弯矩 `M11/M22` A-01 锁全部保持生效 |
| 测试替身隔离 | 生产目录 `src/Animusphere.Desktop/` 零 `IInternalFsmAnalysisService` / `IInternalFsmLoadingPreviewService` 测试替身；运行时验证器 `K2R32UiVerifier` 仅存放于会话临时目录，未进入仓库 |
| 实测平台 | Windows x64（`.NET SDK 10.0.115`）；Linux x64 / macOS ARM64 / 干净断网 Windows x64 客户机为 `NotRun` |
| 实机真实求解验收状态 | `PendingIntegrationWithK2R32Core`（待 P3 合入 `codex/k2-r32-core`、补齐 `LongWavelength` 非空发布/摘要/持久化结构校验及开放范围签署后，在 Windows x64 交付目录完成真实求解验收） |

## 2. K2-R3.2-UI 功能逐项实现

1. **曲线扫描边界最小值与内部谷值分离展示（`Curves/Model/CurveLongWavelengthModels.cs`、`Curves/CurveWorkspaceViewModel.cs`、`Curves/Plot/CurvePlotControl.cs`、`Curves/Views/CurvesWorkspaceView.axaml`）**
   - **遗留结果兼容**：当 `AnalysisResult.SignatureScan?.LongWavelength` 为 `null` 时，`CurveWorkspaceViewModel.HasLongWavelengthTrace` 为 `false`，完整沿用既有曲线显示、摘要与 JSON 导出（不输出 `LongWavelength` 键）。
   - **扫描边界最小值（`LowerScanBoundary` / `UpperScanBoundary`）**：
     - 独立分组展示在「扫描边界最小值（非内部谷）」，严格要求 `Bracket == null`、对应本次请求端点（`0` 或 `Points.Count - 1` 且匹配 `Passes[0]` 端点）并通过认证；**绝不沿用内部谷值收敛状态（`BracketState = null`）**，且选中时不触发内部谷缩放/加密（`CanZoomValley == false`）。
     - 在曲线图中使用独立的青绿色倒三角标记（与橙色菱形内部谷值区分），并同步增加独立图例项与悬停提示。
   - **内部谷值（`Interior`）**：
     - 独立分组展示在「内部谷值（两侧已认证点包围）」，严格校验 `Bracket != null`、`LowerLengthIndex < OriginalLengthIndex < UpperLengthIndex` 且两侧均含有效正根，展示夹逼区间 `[a_L, a_U] mm` 及谷值状态（`Converged` / `BudgetLimited` / `Incomplete`）。
     - 当本次扫描未发布内部谷值（如最低值位于边界、并列极小、断支或采样不足）时，显式显示未发布内部谷值提示并保留全部实际点与诊断。
   - **端点失败与防冒充守卫**：
     - 检测请求下/上边界端点（`idx = 0` / `idx = N-1`）；若端点处于 `InitialCritical`、`InitialUnstable`、`InitialIndeterminate`、`NoPositiveRoot`、`Uncertified` 或无有效正根，显式输出端点未判定提示与点诊断，**严禁以邻近有效点冒充端点**；若契约记录将内部索引标为边界最小，UI 标记为无效且禁止选中。

2. **分支证据、完整根簇、未判定状态与三维同源联动（`Curves/`、`Editor/`，复用 `Modes/ResolvedEigenpairSceneAdapter`）**
   - 按 `SignatureBranchTrack` 展示唯一 `TrackId`、可查阅的 `EvidenceReference`、观测点数量/范围及分支形状判读（`Flexural` / `Torsional` / `FlexuralTorsional` / `Undetermined`），并显式声明其为 K2-R3.2 长波形状观测依据，**产品模态类别沿用原有 `ModeClassificationStatus.Unclassified`**（`IsUnclassifiedBannerVisible` 保持生效，三维 `ResolvedEigenpairSceneAdapter` 保持 `Unclassified`）。
   - 每条 `SignatureBranchObservation` 按原长度索引展示：
     - 孤立根显示真实原模态号与 `AdjacentMac`（首点为 `null` 时明确标注无邻点指标）；
     - 根簇保留该簇**全部** `OriginalModeNumbers`（如 `[M2, M3]`）与 `AdjacentMaxSubspaceAngleRadians`，并为簇内每个原模态提供独立可点击按钮；
     - 换支歧义/缺点/未判定显式标记 `Ambiguous` / `Undetermined`。
   - 所有极值点、分支观测点及簇成员均严格通过 `CurveWorkspaceViewModel.TrySelectByOriginalIndices(originalLengthIndex, originalModeNumber)` -> `ModeSelectionKey` -> `ResolvedEigenpairSceneAdapter` 联动同次运行的真实三维特征对，不按 `λ` 或半波长近似查找。

3. **编辑器经签署扫描上限说明、范围边界提示与当前点状态（`Editor/AnalysisModeEditorViewModel.cs`、`Editor/K2InternalAnalysisViewModel.cs`、`Editor/Views/EditorWorkspaceView.axaml`、`Editor/EditorCatalog.cs`、`Editor/EditorLabels.cs`）**
   - `AnalysisModeEditorViewModel` 动态读取 `SignatureScanPlanner.MaximumHalfWavelengthMm`（当前为经签署的 `10000 mm`，待 P3 签署后自动同步）、初始 `2–60` 点、全量 `≤108` 点与最多 `5` 轮加密说明，明确标注 20,000 / 40,000 mm 等候选节点需 P3 签署后开放。
   - 实时计算 `ScanRangeBoundaryNotice` / `HasScanRangeBoundaryAlert`，在越界（`> SignedMax`、`< 40 mm`、点数或单调性不合规）和触及上边界（`a_max == SignedMax`）时分别给出清晰提示，同时保持半波长 `a` 与实际构件长 `L` / `S-S` 隔离，不修改 `EditorInputFingerprint.cs`。
   - `K2InternalAnalysisViewModel` 与 `K2TabRunStatus` 展示当前选中点状态（原索引、原模态号、`BucklingStatus`、边界/内部谷状态、分支证据、端点未判定告警及 `Unclassified` 状态），并在 `SameRunPointItems` 附加紧凑长波标签。

## 3. 自动化测试与验证证据

| 检查项 | 命令 | 平台 / SDK | 退出码 | 结果摘要 |
|---|---|---|---:|---|
| 锁定还原 | `dotnet restore Animusphere.slnx --locked-mode` | Win x64 / 10.0.115 | 0 | Pass |
| Release 构建 | `dotnet build Animusphere.slnx -c Release --no-restore` | Win x64 / 10.0.115 | 0 | Pass（0 警告，0 错误） |
| 全量 xUnit 测试 | `dotnet test Animusphere.slnx -c Release --no-build` | Win x64 / 10.0.115 | 0 | **349 / 349 通过**（含新增 2 项 `K2R32UiStaticGuardAndContractTests`，0 失败，0 跳过） |
| 桌面冒烟测试 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --smoke-test` | Win x64 / 10.0.115 | 0 | `Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| Shell 双语与渲染检查 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-shell <scratch>/shell` | Win x64 / 10.0.115 | 0 | 双语目录审计干净（含全部 K2-R3.2 词条），草稿/脏状态/哈希不变，`zh.png` / `en.png` 渲染干净 |
| K1 Core 回归 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-k1-core <scratch>/k1-core` | Win x64 / 10.0.115 | 0 | Pass |
| Product 参考联动回归 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-product <scratch>/product` | Win x64 / 10.0.115 | 0 | Pass |
| K2 Core 实机检查（未打包目录） | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-k2-core <scratch>/k2-core` | Win x64 / 10.0.115 | 2 | **Blocked**：未打包 `bin/Release/net10.0/` 不含原生 G3-R 库与清单，待 P3 集成 K2-R3.2-Core 后按交付目录实测 |
| K2-R3.2-UI 运行时验证（临时测试替身） | `dotnet run --project <scratch>/K2R32UiVerifier/K2R32UiVerifier.csproj -c Release -- <scratch>/k2-r32-ui-out-final` | Win x64 / 10.0.115 | 0 | **88 / 88 断言通过**（双语目录审计、经签署 10000 mm 上限与 20000/20/乱序边界提示、遗留无 `LongWavelength` 兼容与 JSON 省略、边界最小 vs 内部谷分离及禁止对边界最小启用谷值缩放、端点失败未判定提示与禁止内部点冒充端点、无内部谷提示、根簇 `[2, 3]` 逐成员 `TrySelectByOriginalIndices` 联动三维 distinct 特征向量且保持 `Unclassified`、`Ambiguous`/`Undetermined` 展示、`EvidenceReference` 回显、输入失效与在途编辑迟到拒收、中英文无头渲染 PNG 核验） |

## 4. 向 P3 交接事项与阻塞记录

- 集成接线、发布校验与开放上限动态同步说明详见 [integrator-notes.md](integrator-notes.md)。
- 结构化验证记录见 [win-x64-verification.json](win-x64-verification.json)。
- 平台与真实求解验收状态：Windows x64 真实 K2-R3.2-Core 求解与打包交付验收状态为 `PendingIntegrationWithK2R32Core`；Linux x64、macOS ARM64 与干净断网 Windows x64 客户机保持 `NotRun`。
