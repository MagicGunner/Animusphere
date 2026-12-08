# Animusphere K2-R2-UI 桌面界面交付与验证报告

## 1. 任务身份、基线与白名单核验

| 项目 | 实测值 |
|---|---|
| 任务范围 | Animusphere K2-R2-UI（参数化尖角卷边 C 型轴压试算：复用 K1 编辑器、对数扫描生成器与既有 `EditorDraftSnapshot` 字段，明确显示支持范围与半波长含义，保留 R1 示例、取消、失效、迟到拒收及同次运行曲线/三维绑定） |
| 专用工作树 | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r2-ui` |
| 分支 | `codex/k2-r2-ui` |
| 开工基线 | `df426b4fab5aa92f8695998e708ca51272ba62ee`（`Sign K2-R2 scoped parametric lipped channel verification`） |
| 仅改白名单路径 | `src/Animusphere.Desktop/Editor/`、`src/Animusphere.Desktop/Curves/`、`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/R2/`（`Modes/` 复核既有同次运行守卫与 31 节点/124 DOF 兼容，无需额外源码修改） |
| 受保护路径核验 | `src/Animusphere.Cufsm/`、`Workspace/`、`Storage/`、`Bootstrap/`、`Shell/`、`*.csproj`、`packages.lock.json`、R1 文档与历史证据零修改 |
| 生产锁状态 | 完整保留：`IFsmAnalysisService`（`LockedFsmAnalysisService`）、Shell 菜单/工具栏锁、`DesktopEditorViewModel.IsSolverExecutionUnlocked => false` 全部保持锁定 |
| 测试替身隔离 | 生产目录 `src/Animusphere.Desktop/` 零测试替身；运行时验证器 `K2R2UiVerifier` 仅存放于临时目录，未进入仓库 |
| 实测平台 | Windows x64（`.NET SDK 10.0.115`）；Linux x64 / macOS ARM64 / 干净断网 Windows x64 客户机为 `NotRun` |
| 实机真实求解验收状态 | `PendingIntegration`（待总控合入 `codex/k2-r2-core` 并按集成包部署原生 G3-R 载荷后，在最终 Windows x64 交付 EXE 手动实跑非 R1 尺寸与扫描） |

## 2. K2-R2-UI 功能逐项实现

1. **明确显示 K2-R2 支持范围与半波长含义（`Editor/`、`Curves/`）**
   - 在顶部 K2 条、左侧「截面与网格」（当选择 `LippedChannel` 开口预设时）、左侧「边界与算例」特征曲线面板以及右侧「K2 计算」页签中，中英文完整展示 K2-R2 支持范围：
     - **截面**：尖角等翼缘等卷边 `LippedChannel`（`R=0`），`H=100–180`、`B=50–100`、`D=12–25`（翼缘外表面至卷边自由端）、`t=0.80–2.00 mm`，`B/H=0.30–0.85`、`D/B=0.12–0.35`（含端点），中线 `Hm=H−t`、`Bm=B−t`、`Dm=D−t/2`。
     - **网格**：每块直板等分 `n=3–6`（`5n` 条带、`5n+1` 节点，全节点 U/V/W/R 自由，单纵向项 ≤124 自由度，圆角细分 `0`）。
     - **工况**：`S-S`、`m=[1]`；默认钢材 `E=210000 MPa`、`ν=0.30`、推导 `G`；形心均匀轴压 `σref=1 MPa`（`Nref=A×1 MPa`，`Mx=Mz=0`）；`λ` 无量纲、`Ncr=λ·Nref`。
     - **扫描与半波长含义**：明确标注半波长 `a` 为纵向单个半波长度（`y ∈ [0, a]`，单位 `mm`，**不是**实际构件长度 `L`）；`40–6000 mm` 严格递增无重复、每次 `2–16` 点（对数生成含起止点，也保留合规显式序列）；默认请求 `k=10` 根并保留完整边界簇。
   - 在 `K2InternalAnalysisViewModel` 中新增只读实时参数概览（`R2LiveSectionParametersSummary` 显示当前 `H/B/D/t`、`B/H`、`D/B`、`Hm/Bm/Dm`、`n` 与自由度数）以及 `NeedsUnitStressSync` / `UnitStressSyncNotice` 荷载同步提示（改变尺寸或壁厚后提示点击「同步 σref=1 MPa 轴力」，不静默改写用户荷载）。
   - 更新 `CurveCatalog.cs` 中 `Autonomous` 横幅表述，覆盖 R1 与 R2 内部试算。

2. **复用 K1 编辑器、对数扫描生成器与现有 `EditorDraftSnapshot` 字段**
   - 无需新增任何 `EditorDraftSnapshot` 或存储字段，继续复用既有的 `HalfWavelengthUnit`、`LogSweepMinText`、`LogSweepMaxText`、`LogSweepPointCountText`、`HalfWavelengthsText`。
   - 在 `EditorWorkspaceView.axaml` 特征曲线表单中，为 `a_min`、`a_max`、`N` 补充清晰单位标签与 `AutomationId`（`K2LogSweepMinBox`、`K2LogSweepMaxBox`、`K2LogSweepCountBox`、`K2GenerateLogSweepBtn`、`K2HalfWavelengthsBox`）。
   - 在 `AnalysisModeEditorViewModel` 中新增未应用扫描设置守卫（`HasUnappliedLogSweepSettings`、`DoesLogSweepMatchActiveList`、`UnappliedLogSweepNotice`、`LogSweepErrorNotice`、`ActiveHalfWavelengthSummary`）：
     - 修改起点、终点或点数但尚未点击「生成对数扫描」时，在特征曲线区、顶部 K2 条及右侧「K2 计算」页签立即显示醒目琥珀色提示并提供一键生成按钮，避免用户误用旧列表。
     - 保留合规显式序列（如 R1 七点 `[60, 100, 300, 600, 1200, 3000, 6000]` 或手动输入 `[40, 375, 4800]`）的编辑与运行能力，不触发误报。
     - 工程保存与重开（含 `mm` 与 `m` 单位、已生成列表、未应用生成器改动及显式序列）经真实 `ProjectStoragePort` + `ActiveProjectWorkspace` 验证，完整恢复起点、终点、点数、列表与单位。

3. **保留 R1 示例、取消、旧结果失效、迟到拒收及同次运行绑定**
   - 保留 R1 `t=1.00` 与 `t=1.25` 快捷按钮作示例（`ApplyK2R1BaselinePreset`），并同步更新扫描起点/终点/点数显示框且不触发误报。
   - 强化 `K2InternalAnalysisViewModel.ValidatePublicationPreconditions`，额外校验返回点数与逐点半波长同提交的 `SignatureSweep.HalfWavelengthsMm` 一致；并在重开携带有效 `Autonomous` 结果的工程时同步恢复运行状态与同次运行点表。
   - 复核取消、几何/荷载/扫描变更导致旧结果立即失效、迟到结果拒收、以及曲线与三维视图按同次运行原长度索引（最多 16 点）与原模态号（含边界簇）绑定和 31 节点/30 条带/124 DOF 仅显示缩放不变性。

## 3. 自动化测试与验证证据

| 检查项 | 命令 | 平台 / SDK | 退出码 | 结果摘要 |
|---|---|---|---:|---|
| 锁定还原 | `dotnet restore Animusphere.slnx --locked-mode` | Win x64 / 10.0.115 | 0 | Pass |
| Release 构建 | `dotnet build Animusphere.slnx -c Release --no-restore` | Win x64 / 10.0.115 | 0 | Pass（0 警告，0 错误） |
| 全量 xUnit 测试 | `dotnet test Animusphere.slnx -c Release --no-build` | Win x64 / 10.0.115 | 0 | **320 / 320 通过**（含新增 2 项 K2-R2 静态守卫与参数化契约测试，0 跳过） |
| 桌面冒烟测试 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --smoke-test` | Win x64 / 10.0.115 | 0 | `Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| Shell 双语与渲染检查 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-shell <scratch>` | Win x64 / 10.0.115 | 0 | 双语目录审计干净（含全部新增 K2-R2 词条），草稿/脏状态/哈希不变，`zh.png` / `en.png` 渲染干净无裁切 |
| K1 Core 回归 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-k1-core <scratch>` | Win x64 / 10.0.115 | 0 | Pass |
| Product 参考联动回归 | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-product <scratch>` | Win x64 / 10.0.115 | 0 | Pass |
| K2 Core 实机检查（未打包目录） | `dotnet src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.dll --verify-k2-core <scratch>` | Win x64 / 10.0.115 | 2 | **Blocked**：未打包 `bin/Release/net10.0/` 不含原生 G3-R 库与清单（`G3DeploymentException: native library or manifest missing`），须由总控合入 `codex/k2-r2-core` 并按发布脚本打包后实测 |
| K2-R2-UI 运行时验证（临时测试替身） | `dotnet run --project <scratch>/K2R2UiVerifier/K2R2UiVerifier.csproj -c Release -- <scratch>/k2-r2-ui-out` | Win x64 / 10.0.115 | 0 | **63 / 63 断言通过**（双语范围与半波长语义、R1 示例、未应用扫描提示、无效扫描报错保护、16 点对数生成含起止点、显式序列、180×95×25 t=2.00 n=6 124 DOF 16 点运行、曲线/三维同次运行索引绑定与仅显示缩放、真实 `.animusphere` `mm`/`m`/未应用/显式保存重开、几何/荷载/扫描失效、取消与迟到拒收、点数不匹配拒收、越界 `K2.NotSupported`、生产锁） |

## 4. 阻塞项与提交总控的跨目录说明

- **发现一处 `Workspace` / `Bootstrap` 跨目录缺口（白名单外，未修改）**：
  - 当工程尚未附着 `Autonomous` 结果时，经真实 `DesktopCompositionRoot` + `ProjectStoragePort` 保存与重开 `.animusphere` 完整无损恢复 `H/B/D/t/n`、`HalfWavelengthUnit`、`LogSweepMinText`、`LogSweepMaxText`、`LogSweepPointCountText`、`HalfWavelengthsText` 及未应用状态。
  - **但是**，当用户先运行 K2 生成 `ResultSourceKind.Autonomous` 结果后再保存 `.animusphere`，重开该文件会在 `src/Animusphere.Desktop/Workspace/ActiveProjectWorkspace.cs:554-566` 被拒（原因：`"Stored result source is outside the supported reference scope."`），因为 `DesktopCompositionRoot.cs:46` 注入了 `RestoreReference`，而 `ActiveProjectWorkspace.OpenProjectAsync` 在 `RestoreReference != null` 时无条件拒绝所有 `IsReadOnlyReference == false` 的已存结果。
  - 详见 [integrator-notes.md](integrator-notes.md) 中的复现路径与建议修复方案，请总控在集成阶段统一决策并处理。
- **跨平台状态**：Linux x64、macOS ARM64 与干净断网 Windows x64 客户机保持 `NotRun`。
- 结构化验证记录见 [win-x64-verification.json](win-x64-verification.json)。
