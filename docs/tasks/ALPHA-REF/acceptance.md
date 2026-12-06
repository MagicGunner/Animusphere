# Animusphere · ALPHA-REF 验收报告

- **交付日期**：2026-12-06
- **执行工作树**：`D:/00-Code/Animusphere-alpha-ref`
- **执行分支**：`codex/alpha-ref`（仅本地提交，未合并、未推送、未启动后续任务）
- **总控签发开工基点**：`refs/tags/alpha2-product-a1^{commit}` = `c6516a971ad00937c5781f06a108c6ade80aaafa`
- **契约版本**：`ContractSchemaVersion = 1.0.0`（核心契约、项目文件、包锁、CI、冻结数据与上游只读未改）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）
- **运行平台**：`Microsoft Windows 10.0.26300`（`win-x64` / `X64`），`.NET SDK 10.0.115`（命中 `global.json`），运行时 `.NET 10.0.15`，Avalonia `12.2.1`
- **执行模型**：Gemini 4 Neon (High)

---

## 1. 验收逐项结论

| 验收项 | 状态 | 实测证据摘要 |
| --- | --- | --- |
| 基点、工作树与状态核对 | **Passed** | `HEAD == refs/tags/alpha2-product-a1^{commit} == c6516a971ad00937c5781f06a108c6ade80aaafa`，分支 `codex/alpha-ref`，开工工作区干净无他人改动 |
| 唯一冻结数据读取器与格式限制 | **Passed** | `OfficialFrozenReferenceDataPort` 实现 A1 `IReferenceDataPort`；仅接受官方 `official_batchcufsm5` 目录；拒绝 `.mat`/`.m`/`.mlx`/`.zip`/脚本等任意文件与含非法文件目录；同一次内存读入字节用于 SHA-256 校验与 JSON/二进制解码（无二次读取 TOCTOU） |
| 发行版内置可信清单验签与反伪清单 | **Passed** | `TrustedFrozenManifestCatalog` 内置 `metadata.json`（11448 B）、`curve.json`（29632 B）、`shapes.meta.json`（351 B）、`shapes.bin`（608000 B）确切字节数、SHA-256 与上游 SHA；不信任用户替换的 `manifest.json`，随附/父目录伪清单全部以 `REF_FORGED_MANIFEST` 拒绝 |
| 复用 M 已验证单位/排列知识与去截断 | **Passed** | `in → mm`（×25.4）、`kip → N`（×4448.2216152605）、`ksi → MPa`（×6.894757293168361）；材料 100 保留上游舍入 `G = 11346.15 ksi`；`U/V/W` ×25.4、`R` ×1（无量纲转角）、`λ` 无量纲；彻底移除 M 原型 `Math.Clamp` 索引替代 |
| 只读参考工程隔离（不挂接当前编辑模型） | **Passed** | `LoadedReferenceDataset.ReferenceModelDraft = null`、`WorkspaceResultDescriptor.BoundInputHash = null`；导入后切换为 `ProjectAccessMode.ReadOnlyReference`，`DesktopEditorViewModel.ResultLifecycle.Freshness == None`；复制到可编辑工程后清除结果资格 |
| 真实来源区分（随仓冻结 vs 外部核验副本） | **Passed** | 随仓 `benchmarks/fixtures/official_batchcufsm5` 记 `FrozenMatlab`（`BundledOfficialFixture`）；通过同一可信清单校验的外部目录副本记 `ExternalImport` 并同时保留 `UnderlyingFrozenSourceKind = FrozenMatlab` 与 `ImportChannel = ExternalFrozenDirectoryImport` |
| 独立遍历 100×10 核对 λ 与 76 DOF 列索引 | **Passed** | `TRAV-02` 独立直读磁盘 `curve.json` 与 `shapes.bin`（零基偏移 `8*(d+76*(m+10*l))`），全量比对 1,000 个特征对与 76,000 个 DOF 分量：`maxLambdaDiff = 0.0`、`maxLengthDiff = 0.0`、`maxDofDiff = 0.0`；曲线 `AnalysisResult` 与三维 `ResolvedEigenpair` 完全同源一致 |
| 首末点、极值点、Task F 重构与 5 探针残差复核 | **Passed** | `ENDPOINT-01` 核对 `len_001`（`a=25.4 mm`, `λ1=5.472685484`, `λ10=8.145324510`）、`len_100`（`a=25400 mm`, `λ1=0.020829259`）、`len_029`（`λ1=0.352708710`）、`len_055`（`λ1=0.537283745`）；`PROBE-01` 通过 7 代表测点 Task F 三维重构及 5 探针 50 个特征对 `Kφ=λKgφ` 归一化残差检验（最大 `4.778e-16 <= 1e-12`） |
| 错单位、坏材料、越界、伪清单、跨源与陈旧导入 | **Passed** | `NEG-OOB-01`、`NEG-CLUSTER-01`、`NEG-CROSS-01`、`NEG-STALE-01`、`NEG-STALE-02`、`NEG-PRESERVE-01`、`NEG-SEMANTIC-01` 全部通过；拒绝补值与合成向量；验证失败时原活动工程（含脏标记、草稿、输入哈希、ProjectId、EditVersion）逐字节保持不变 |
| 自主求解锁与未分类限制保持 | **Passed** | `LOCK-01`：导入随仓与外部官方参考后 `IFsmAnalysisService.GetCapabilityReport().IsRunnable == false`、`CanBeUnlockedByReferenceImport == false`、`EvaluateAdmission` 恒拒绝；所有模态均为 `Unclassified`、`IsEligibleForDesignCodeInput == false`、`ClusterOrBasisId == null` |
| 双语资源（`ref.*`）与界面实跑截图 | **Passed** | `I18N-01`：`LocalizationAudit.IsClean == true`，18 个 `REF_*` 错误码与全部 `ref.ui.*` 键在 `zh-CN`/`en` 均精确命中；`UI-01` 实跑 Avalonia 12 并产出 4 张截图（详见第 4 节） |
| 锁定还原、Release 构建与基线回归测试 | **Passed** | `dotnet restore Animusphere.slnx --locked-mode` 退出码 `0`；`dotnet build -c Release --no-restore` `0` 警告 `0` 错误；xUnit `270/270` 全通过；`Animusphere.Desktop --smoke-test` 退出码 `0` |
| 组合根接线（`Bootstrap/DesktopCompositionRoot`） | **NotRun / Blocked（待 B 接线）** | `src/Animusphere.Desktop/Bootstrap/*` 属 B 独占白名单，只读未改；已提交 `docs/tasks/ALPHA-REF/wiring-request-for-B.md` |
| 与 `ALPHA-UI` 曲线视图、`ALPHA-M` 三维视图、`Task I` 项目包真实端到端联动 | **NotRun** | 均在 A1 并行分支中，尚未合入组合根接线；本任务已通过 A1 `IReferenceDataPort`、`IWorkspaceResultAccessor`、`AnalysisResult`、`ResolvedEigenpair` 与核心 Task F `ModeShapeSampler` 独立验证数据与端口契约 |
| `osx-arm64` / `linux-x64` 跨平台运行与普通 FSM 自主求解 | **NotRun / Blocked** | 本机仅 Windows x64 且按指令仅本地提交不推送；普通 FSM 求解按 ADR-0007/0008 保持永久锁定 |

---

## 2. 修改与新增文件清单（严格白名单）

全部新增文件仅位于 `src/Animusphere.Desktop/ReferenceData/` 与 `docs/tasks/ALPHA-REF/`；未触碰 `Bootstrap/`、`Shell/`、`Workspace/`、`Editor/`、`Localization/`、`Animusphere.Cufsm/`、`tests/`、`*.csproj`、`packages.lock.json`、CI、冻结基准、上游或其他工作树。

### 2.1 `src/Animusphere.Desktop/ReferenceData/`（12 个文件）
- `ReferenceDataDiagnosticCodes.cs`：18 个区域无关的稳定诊断/错误码（`REF_*`）及未分类/缺簇声明常量。
- `TrustedFrozenManifestCatalog.cs`：发行版内置可信清单（`official_batchcufsm5` 4 文件确切字节数与 SHA-256、上游锁定 SHA、精确 SI 换算系数、格式禁用扩展名表、随附/父目录伪清单交叉校验）。
- `OfficialFrozenReferenceModels.cs`：同字节输入包 `FrozenReferenceByteBundle`、不可变已核验数据集模型 `VerifiedFrozenReferenceDataset` 与只读检视接口 `IOfficialFrozenReferenceReader`。
- `OfficialFrozenReferenceParser.cs`：零 I/O 语义校验与解码器（校验 `metadata.json` / `curve.json` / `shapes.meta.json` / `shapes.bin` 的模型、单位、材料、截面面积与轴力回算、维度、字节序/列主序/76 DOF 排列、有限性与非零列，按 `DofMap` 将 `U/V/W` ×25.4、`R` ×1，构建 `SectionMesh`、`ReferenceStressResult`、`AnalysisResult`、`WorkspaceResultDescriptor`）。
- `OfficialFrozenReferenceDataPort.cs`：实现 A1 `IReferenceDataPort` 的唯一冻结读取器与同源特征对解析器（格式限制、单次有界读字节、可信 SHA 校验、真实来源/导入渠道区分、无 `Math.Clamp` 越界拒绝、跨源/陈旧/伪造描述符/伪造簇标识拒绝）。
- `ReferenceDataKeys.cs`：`ref.*` 模块键常量与 `ForErrorCode` 确定性映射。
- `ReferenceDataCatalog.cs`：`zh-CN` / `en` 双语资源表（覆盖全部界面文案与 18 个 `REF_*` 错误码）。
- `ReferenceInspectorViewModel.cs`：只读参考浏览器 ViewModel（接入 `IActiveProjectWorkspace`、`IOfficialFrozenReferenceReader`、`ILocalizationService`，支持无损实时双语切换与代表性半波长测点解析）。
- `Views/ReferenceInspectorView.axaml` 与 `Views/ReferenceInspectorView.axaml.cs`：Avalonia 12 编译绑定只读检视面板。
- `ReferenceInspectorModuleViewProvider.cs`：`IShellModuleViewProvider`（`ShellModuleSlot.ReferenceInspector`）。
- `ReferenceDataServiceCollectionExtensions.cs`：`services.AddDesktopReferenceData(...)` DI 注册扩展（通过 `ValidateScopes` 与 `ValidateOnBuild`）。

### 2.2 `docs/tasks/ALPHA-REF/`（8 个文件）
- `acceptance.md`（本报告）
- `wiring-request-for-B.md`（提交给 B / 集成人的接线步骤与 Shell 交互发现）
- `win-x64-verification.json`（16 项自动化断言与 4 张截图的结构化复核记录）
- `screenshots/manifest.tsv` 与 `screenshots/01..04-*.png`（4 张 Avalonia 12 实跑截图）

---

## 3. 实测命令与退出码记录

> 说明：本机全局 PowerShell 配置含 Starship 提示符，在非交互终端出现 `[ERROR] - (starship::print): Under a 'dumb' terminal (TERM=dumb).`，所有命令均通过 `pwsh -NoProfile` 执行，不影响退出码与结果。

| 序号 | 命令 | 退出码 | 实测结果摘要 |
| --- | --- | --- | --- |
| 1 | `git -C D:/00-Code/Animusphere-alpha-ref worktree list` | `0` | 确认 `D:/00-Code/Animusphere-alpha-ref` 位于 `codex/alpha-ref` |
| 2 | `git -C D:/00-Code/Animusphere-alpha-ref rev-parse --verify "refs/tags/alpha2-product-a1^{commit}"` 与 `rev-parse HEAD` | `0` | 两者均精确等于 `c6516a971ad00937c5781f06a108c6ade80aaafa` |
| 3 | `git -C D:/00-Code/Animusphere-alpha-ref status --short --branch` | `0` | 开工前 `## codex/alpha-ref`（干净） |
| 4 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-ref; dotnet --version"` | `0` | `10.0.115`（精确命中 `global.json`） |
| 5 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-ref; dotnet restore Animusphere.slnx --locked-mode"` | `0` | 3 个项目包锁校验通过 |
| 6 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-ref; dotnet build Animusphere.slnx -c Release --no-restore"` | `0` | `0 个警告，0 个错误`（含 `ReferenceInspectorView.axaml` 编译绑定） |
| 7 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-ref; dotnet test Animusphere.slnx -c Release --no-build"` | `0` | `失败: 0，通过: 270，跳过: 0，总计: 270`（912 ms） |
| 8 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-ref; dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test"` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| 9 | 仓库外独立验证程序 `AlphaRefVerifier`（Release 构建并实跑，引用 `Animusphere.Desktop.csproj` 与 `Animusphere.Cufsm.csproj`） | `0` | `16/16 passed, 0 failed, 4 screenshots`（含 100×10 全遍历 76,000 DOF、5 探针残差、9 类文件/伪清单拒绝、语义校验与实时双语 UI） |

### 3.1 过程问题与修复留档（保留失败记录）
1. **首次 Release 构建（1 警告）**：`ReferenceInspectorView.axaml` 使用了 Avalonia 12 已弃用属性 `TextBox.Watermark`（`AVLN5001`），已改为 `PlaceholderText`，复建达到 `0 警告 0 错误`。
2. **验证器首次编译失败（仅仓库外测试脚本）**：测试脚本中调用了不存在的 `ModeShapeSampler.Sample`（实际签名为 `ModeShapeSampler.SampleMode`）且缺少非泛型 `PumpUntilCompleted(Task)` 重载，修正后 `0 警告 0 错误` 并全量通过。
3. **首轮截图人工视觉复核发现 2 处 UI 缺陷并已修复复拍**：
   - `ReferenceInspectorViewModel.LastFeedbackText` 原先在导入时静态格式化，导致在中文导入后切至英文界面时反馈条仍停留在中文；已改为保存结构化反馈状态并在 `OnLanguageChanged` 实时重格式化，并新增 `refVm.LastFeedbackText.StartsWith("Verified:")` 自动化断言。
   - Avalonia `Button` 默认将单个 `_` 识别为助记符前缀，导致 `len_001` 按钮显示为 `len001`；已改为在 `Button` 内显式使用 `<TextBlock Text="{Binding Label}" />` 渲染字面下划线。

---

## 4. 实跑界面截图清单（4 张，已逐张视觉复核）

详见 `docs/tasks/ALPHA-REF/screenshots/manifest.tsv` 与 `docs/tasks/ALPHA-REF/win-x64-verification.json`：

| 截图文件 | 分辨率 | 验证内容 |
| --- | --- | --- |
| `screenshots/01-ref-zh-light-ready.png` | 1440×960 | `ShellWorkspaceView`（简体中文 + 浅色主题）：`参考数据与同源特征对 (ALPHA-REF)` 槽位激活，导入前展示发行版可信清单 ID、锁定上游 SHA、格式约束与永久锁定安全条 |
| `screenshots/02-ref-zh-light-loaded-len029.png` | 1280×1200 | `ReferenceInspectorView`（简体中文 + 浅色主题）：加载随仓 `official_batchcufsm5`，显示 `FrozenMatlab` / `BundledOfficialFixture`、未分类、与编辑模型隔离、19 节点/18 条带与 SI 材料/应力换算、`len_029` Mode #1 解析（`a = 179.192 mm`, `λ = 0.35270871`）及 4 文件 SHA-256 摘要 |
| `screenshots/03-ref-en-dark-external-len001.png` | 1280×1200 | `ReferenceInspectorView`（English + 深色主题）：加载外部核验副本（`ExternalImport` + 保留 `Underlying Frozen Identity: FrozenMatlab` + `ExternalFrozenDirectoryImport`），`len_001` Mode #1（`a = 25.400 mm`, `λ = 5.47268548`），中英与深浅主题切换后全界面（含反馈条）实时翻译且保留状态 |
| `screenshots/04-ref-zh-light-rejected-forged.png` | 1280×1200 | `ReferenceInspectorView`（简体中文 + 浅色主题）：尝试导入含伪造 `manifest.json` 的目录时被 `REF_FORGED_MANIFEST` 拒绝并显示高对比度错误提示，原已加载工程与选点保持不变 |

---

## 5. 差异、阻塞与后续依赖

1. **Blocked（待 B 接线）**：`src/Animusphere.Desktop/Bootstrap/DesktopCompositionRoot.cs` 属 B 独占白名单，需集成人按 `docs/tasks/ALPHA-REF/wiring-request-for-B.md` 审阅并接入 `services.AddDesktopReferenceData()`。
2. **发现并提交给 B / Shell 的交互问题（超出本任务白名单，未越权修改）**：`src/Animusphere.Desktop/Shell/Views/ShellWorkspaceView.axaml` 第 198 行在共享 `<ContentControl>` 上绑定了 `IsEnabled="{Binding IsEditorInteractive}"`（当 `IsReadOnlyReference == true` 时为 `false`），这会在加载只读参考后连带禁用 `ReferenceInspector`、`BucklingCurve`、`Mode3D` 视图内交互控件。已在 `wiring-request-for-B.md` 中提出最小修复建议（仅对 `Editor` 槽位生效）。
3. **NotRun（未接线端到端）**：
   - `ALPHA-REF` + `ALPHA-UI`（曲线选点）+ `ALPHA-M`（三维渲染）真实组合根端到端联动；
   - `ALPHA-REF` + `Task I`（项目包保存/重开往返保留来源与外部导入渠道）。
4. **NotRun / Blocked（跨平台与数值线）**：
   - `osx-arm64` 实机交互与 `linux-x64` 无界面复跑（本机仅 Windows x64）；
   - 普通 FSM 自主求解与 ST170 分类/规范承载力输入按 ADR-0007/0008 继续保持永久锁定。
