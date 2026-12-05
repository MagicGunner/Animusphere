# Animusphere · 任务 H（桌面输入）验收报告

- **交付日期**：2026-12-05
- **执行工作树**：`D:\00-Code\Animusphere-h`
- **执行分支**：`codex/h`（仅本地提交，未推送、未合并）
- **基点提交**：`e90179d04f676d357ffa3c2ba14c904392f8a7ed`（`docs: close P1 review`）
- **契约版本**：`ContractSchemaVersion = 1.0.0`（公共契约只读未修改）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`
- **实际执行模型**：Gemini 4 Neon (High)（按 `docs/NEXT_TASKS.md` 规定记录实际可用模型，验收标准不变）

---

## 1. 验收结论摘要

| 验收项 | 状态 | 实测证据摘要 |
|---|---|---|
| 材料表单（均质各向同性钢材、单位与非法输入） | **Passed** | 默认 `E = 210000 MPa`、`ν = 0.3`、派生 `G = E/(2(1+ν))`；支持 `MPa`/`GPa` 无损双向切换；拒绝 `E <= 0`、`ν <= -1`、`ν >= 0.5`、`NaN`/`Infinity` 及非一致显式 `G`；正交异性模型保持锁定 |
| 四种预设截面与网格离散表单 | **Passed** | 完整支持 `Channel`、`LippedChannel`、`RectangularTube`、`RoundedCornerSquareTube` 及 ST170 整数十分之一毫米 41 档（`20..60` -> `2.0..6.0 mm`）；直段/圆角细分独立可调；实时调用 `SectionMeshBuilder.BuildMesh` 与 `SectionGeometryValidator.Analyze` 预览并拒绝非法几何；未构建通用手工截面编辑器 |
| 加载表单（形心轴内力 vs 逐节点应力互斥） | **Passed** | 强制 `CentroidalResultants` 与 `NodalLongitudinalStress` 二选一互斥；支持 `kN`/`N`、`kN·m`/`N·mm`（`1 kN·m = 10^6 N·mm`）显示切换且保持规范值不变；内置 ADR06 纯弯 `+Mx = 1 kN·m` 与均匀 1 MPa 快捷填充；节点应力自动同步网格节点并拒绝缺失/重复/非有限值 |
| 半波长与构件实长严格分离 | **Passed** | `SignatureCurve`（半波长 $a$，锁定 `S-S` 与 `m = [1]`，支持列表与对数扫描生成）与 `GeneralBoundaryMember`（构件实长 $L$，`S-S`/`C-C`/`S-C` 与严格升序正项集/显式 `msort`）字段与契约完全分离，禁止混用 |
| 输入变更使过期结果失效 | **Passed** | `EditorInputFingerprint` 基于规范内部单位计算 SHA-256 指纹；纯 UI 单位切换不触发误失效；修改材料、几何、离散、荷载、分析模式、实长、边界、项集或精度立即将附着结果标为 `Stale`、记录原因并撤销验证通过标识 |
| A-01 主轴弯矩与未验证求解入口锁定 | **Passed** | `MomentAxisConvention.PrincipalAxes`（`M11`/`M22`）保持锁定并拒绝切换（返回 `EDITOR_PRINCIPAL_AXES_LOCKED_A01`）；`RunSingleAnalysisCommand` / `RunBatchAnalysisCommand` `CanExecute` 恒为 `false`，`TryRequestSolverExecution()` 返回 `Failed`（`EDITOR_SOLVER_ENTRY_LOCKED`） |
| 白名单与三项目依赖隔离 | **Passed** | 全部改动严格限定于 `src/Animusphere.Desktop/Editor`、`tests/Animusphere.Cufsm.Tests/H`、`docs/tasks/H`；未触碰 `Bootstrap`、`Animusphere.Cufsm`、项目文件、`packages.lock.json`、冻结数据或 CI |
| 本机 Windows x64 构建、全测与专项运行时检查 | **Passed** | `.NET SDK 10.0.115` 锁定还原通过；Release 0 警告 0 错误（含 Avalonia 编译绑定）；xUnit 全测 `160/160`（含 H 17/17）；桌面 `--smoke-test` 退出码 `0`；独立桌面运行时验证器 `50/50` 全通过 |
| 桌面主窗口集成接线与常驻桌面测试项目 | **Blocked（待 B 接线）** | `Bootstrap/*` 与 `*.csproj` 属任务 B 独占白名单；已交付 `AddDesktopEditor()` 扩展与 `EditorWorkspaceView`，并提交 `docs/tasks/H/wiring-request-for-B.md` |
| Linux x64 / macOS ARM64 跨平台验证与 GUI 实机交互截图 | **Blocked** | 本机仅 Windows x64，且按指令仅本地提交不推送远程 CI；无主窗口接线前暂无法直接通过 `MainWindow` 录屏验收，待 B 接线后在 Windows x64 与 macOS ARM64 实机补测 |

---

## 2. 交付文件与白名单核查

### 2.1 `src/Animusphere.Desktop/Editor`（15 个文件）

- `EditorDiagnosticCodes.cs`：输入诊断码及 A-01、未验证求解、仅预设编辑、ST170 假设与半波长/实长分离声明常量。
- `EditorUnitOptions.cs`：界面单位枚举（`mm`/`m`、`MPa`/`GPa`、`kN`/`N`、`kN·m`/`N·mm`）与边界显式换算工具。
- `EditorInputParsing.cs`：严格 `InvariantCulture` 数值/整数/半波长列表/对数扫描/严格升序纵向项集解析器。
- `EditorInputFingerprint.cs`：基于规范内部单位与 `SectionMesh.ContentHash` 的确定性 SHA-256 输入指纹生成器。
- `EditorResultInvalidation.cs`：`EditorResultFreshness`（`None`/`Current`/`Stale`）与 `EditorResultStateTracker` 过期失效追踪器。
- `EditorValidationModels.cs`：`FrozenEditorInputSnapshot`（含约化前 DOF 阶数 `n = 4*nodes*terms` 与稠密双矩阵 `16 n^2` 字节预估）与 `EditorValidationSummary`。
- `ObservableEditorObject.cs`：零外部依赖 MVVM 基类（`INotifyPropertyChanged` + `INotifyDataErrorInfo`）与 `EditorRelayCommand`。
- `MaterialEditorViewModel.cs`：均质各向同性钢材表单（默认钢材、单位切换、派生 `G`、一致性校验、锁定正交异性）。
- `PresetSectionEditorViewModel.cs`：四种预设参数、ST170 41 档快捷配置、直段/圆角离散与实时 `SectionMeshBuilder` 校验。
- `LoadingEditorViewModel.cs`：形心轴内力与逐节点应力互斥表单、`NodalStressRowViewModel` 网格节点同步、A-01 主轴锁定。
- `AnalysisModeEditorViewModel.cs`：特征曲线（半波长 $a$，锁定 S-S 与 `m=[1]`）与一般边界构件分析（实长 $L$、S-S/C-C/S-C、项集与显式 `msort`）严格分离表单及 `SolverPrecisionOptions`。
- `DesktopEditorViewModel.cs`：聚合根 ViewModel（全量校验、冻结快照、结果失效联动、未验证求解入口永久锁定）。
- `EditorServiceCollectionExtensions.cs`：供任务 B 调用的 `services.AddDesktopEditor()` DI 注册扩展。
- `Views/EditorWorkspaceView.axaml` 与 `Views/EditorWorkspaceView.axaml.cs`：原生 Avalonia Fluent 编译绑定视图（全 `x:DataType` 显式声明，无额外 NuGet 包）。

### 2.2 `tests/Animusphere.Cufsm.Tests/H`（2 个文件，17 个 xUnit 测试用例）

- `DesktopInputContractBoundaryTests.cs`：核心单位往返、材料非法参数、四种预设网格构建与冻结、非法几何诊断、荷载互斥与节点覆盖、A-01 主轴拒绝、半波长 vs 实长分离契约测试。
- `DesktopEditorStaticGuardTests.cs`：Linux 无界面安全静态守卫测试（核对 15 个 Editor 文件、AXAML `x:DataType` 编译绑定、求解锁定、A-01 锁定、排除手工截面编辑器与 DI 扩展点）。

### 2.3 `docs/tasks/H`（2 个文件）

- `docs/tasks/H/acceptance.md`（本报告）
- `docs/tasks/H/wiring-request-for-B.md`（向 B 与集成人提交的组合根、主窗口、自检与桌面测试接线申请）

---

## 3. 本机实测命令、环境与退出状态

- **运行环境**：`Microsoft Windows 10.0.26300`（`X64`），`.NET SDK 10.0.115`（运行时 `.NET 10.0.15`，VSTest `18.0.2`，xUnit VSTest Adapter `v4.0.2`）

| 序号 | 命令 | 退出码 | 实测结果摘要 |
|---|---|---|---|
| 1 | `git status --short --branch; git rev-parse HEAD` | `0` | 分支 `codex/h`，启动基线 `e90179d04f676d357ffa3c2ba14c904392f8a7ed` |
| 2 | `dotnet --version`（于 `D:\00-Code\Animusphere-h` 内） | `0` | `10.0.115`（精确命中 `global.json` 锁定版本） |
| 3 | `dotnet restore Animusphere.slnx --locked-mode` | `0` | 全部 3 个项目包锁校验通过 |
| 4 | `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 个警告，0 个错误`（含 `EditorWorkspaceView.axaml` 编译绑定验证） |
| 5 | `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal` | `0` | `测试总数: 160，通过数: 160，失败数: 0，跳过数: 0`（原 143 + 任务 H 17；含 `ArchitectureDependencyTests` 与 `IntegrationGuardTests`） |
| 6 | `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| 7 | `dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode` & `dotnet build ... -c Release --no-restore` | `0` | 无界面核心子集 `0 个警告，0 个错误` |
| 8 | `dotnet test ... --filter "FullyQualifiedName~Animusphere.Cufsm.Tests.H" --verbosity normal` | `0` | 任务 H 专项测试 `17/17` 全部通过（`0.6029s`） |
| 9 | 隔离运行时验证器 `DesktopEditorVerifier`（加载 `Animusphere.Desktop.dll` 实测 `Editor` 全部类） | `0` | `50/50` 运行时断言全部通过（详见第 4 节） |

---

## 4. 桌面 Editor 运行时专项验证明细（50/50 通过）

由于 `Animusphere.Cufsm.Tests` 不能引用 `Animusphere.Desktop`，本轮在仓库外隔离 scratch 目录运行 `.NET 10` 验证程序直接引用 `Animusphere.Desktop.csproj`（Release），实测以下 8 组共 50 项断言（全部 `PASS`）：

1. **DI 组合根验证（1 项）**：`DI-01` — `services.AddDesktopEditor()` 在 `ValidateScopes = true, ValidateOnBuild = true` 下成功解析 `DesktopEditorViewModel` 并初始化为有效输入。
2. **未验证求解入口锁定（4 项）**：`LOCK-01..04` — `IsSolverExecutionUnlocked == false`；输入有效时 `RunSingleAnalysisCommand.CanExecute` 与 `RunBatchAnalysisCommand.CanExecute` 仍为 `false`；`TryRequestSolverExecution()` 返回 `ExecutionStatus.Failed` 与 `EDITOR_SOLVER_ENTRY_LOCKED`。
3. **A-01 主轴弯矩锁定（3 项）**：`A01-01..03` — `IsPrincipalAxisLocked == true`；尝试选择 `MomentAxisConvention.PrincipalAxes` 返回 `false` 并产出 `EDITOR_PRINCIPAL_AXES_LOCKED_A01`，活动轴系保持 `CentroidalGeometricAxes`。
4. **材料表单与单位换算（8 项）**：`MAT-01..08` — `210000 MPa ↔ 210 GPa` 切换保持规范指纹不变；负数 `E`、`ν = 0.5`、`ν = NaN`、不一致显式 `G = 65000 MPa` 均被拒绝且禁用冻结命令；`ResetToDefaultSteel()` 恢复默认钢材与派生 `G`。
5. **四种预设、ST170 41 档、离散与非法几何（10 项）**：`PRESET-Channel` / `LippedChannel` / `RectangularTube` / `RoundedCornerSquareTube` 全部构建有效网格并冻结快照；`PRESET-NO-CUSTOM` 拒绝通用手工截面；`PRESET-ST170-41` 全量遍历 `20..60`（2.0–6.0 mm）；`mm ↔ m` 切换（`170 mm -> 0.17 m`、`40 mm -> 0.04 m`）保持规范指纹不变；`R = 90 mm > B/2` 与 `straightSubdivisions = 0` 被准确拒绝。
6. **荷载互斥、单位换算与非法输入（6 项）**：`LOAD-01..06` — ADR06 `+Mx = 1 kN·m -> 10^6 N·mm`；`kN·m ↔ N·mm` 保持规范指纹不变；全零荷载产生 `EDITOR_ZERO_REFERENCE_LOADING` 警告；非数字 `"abc"` 被拒；切换逐节点应力自动覆盖全部网格节点且清空 `CentroidalLoading`；单节点 `"Infinity"` 被拒。
7. **半波长与构件实长严格分离（9 项）**：`MODE-01..09` — 构件实长 `6000 mm ↔ 6 m`（S-C，项集 `1-3, 5 -> [1,2,3,5]`）与特征曲线半波长对数扫描（10 点、锁定 S-S、`m=[1]`）冻结输出互不混用；乱序/0/重复项集在严格模式下拒绝，显式 `msort` 规范化 `[3,0,1,2,2] -> [1,2,3]`，负数项号在 `msort` 下仍被拒绝；修改半波长列表不改变实长字段；`ValidateLengthModeSeparation` 拦截 `HalfWavelength + C-C`。
8. **输入变更使过期结果失效（9 项）**：`STALE-01..09` — 附着匹配哈希结果后处于 `Current`；纯 UI 单位切换（`kN·m -> N·mm`）不触发误失效；修改材料 `E`、直段细分、荷载 `Mx`、端部条件或填入非法 `E = 0` 均立即将结果置为 `Stale`、清空可继承验证状态（`CanCarryForwardVerificationBadge == false`、`LastBenchmarkStatus == NotRun`、`LastEngineeringStatus == NotRun`）并记录变更原因；恢复原规范输入重新匹配哈希后恢复 `Current`，`ClearAttachedResult()` 回到 `None`。

---

## 5. 阻塞项、未执行项与后续依赖

1. **Blocked — 桌面组合根/主窗口接线与常驻桌面测试项目**：需任务 B 审阅 `docs/tasks/H/wiring-request-for-B.md` 后在 `Bootstrap/*` 与（可选）独立桌面测试项目中接线。
2. **Blocked — `linux-x64` / `osx-arm64` 跨平台 CI 与 macOS 实机交互检查**：本机仅 Windows x64，且本任务按指令仅本地提交不推送；待集成审核推送后由 `.github/workflows/ci.yml` 与实机补齐。
3. **Blocked — A-01 主轴弯矩（`M11`/`M22`）**：待任务 E、N 与工程负责人审定上游 `stresgen.m` 符号与转角单位分歧前保持锁定。
4. **Blocked — ST170 真实工程图纸核对（E1）**：界面已显式提示当前为外包 170×170、外 R40、等厚同心、忽略焊缝的标准化算法假设，待 E1 到位。
5. **NotRun — 非任务 H 范围项**：
   - 普通 FSM 数值求解、属性回算、969 组对标与网格收敛（待任务 E、G-R、J、K、N 验收，当前求解入口已锁定）。
   - 项目包读写与 Excel 导出（任务 I）、曲线/三维结果显示与批算调度（任务 M）。
