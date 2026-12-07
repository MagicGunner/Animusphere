# Animusphere · ALPHA-UI 验收报告

- **交付日期**：2026-12-07
- **执行工作树**：`D:/00-Code/Animusphere-alpha-ui`
- **执行分支**：`copilot/alpha-ui`（仅本地提交，未合并、未推送、未新建工作树）
- **锁定开发基线（A1）**：`refs/tags/alpha2-product-a1` = `c6516a971ad00937c5781f06a108c6ade80aaafa`
- **契约版本**：`ContractSchemaVersion = 1.0.0`（核心契约与共享端口只读未改）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`
- **运行平台**：`Microsoft Windows 10.0.26300`（`win-x64` / `X64`），`.NET SDK 10.0.115`（精确命中 `global.json`），运行时 `.NET 10.0.15`，Avalonia `12.2.1`
- **接管说明**：接管因 Copilot 月度额度耗尽而中断的会话；完整保留并复用其已建立的 `Curves` 模块、`EditorCatalog`/`EditorLabels`/`EditorFormatConverter` 成果，恢复中断前被删除的 `EditorWorkspaceView.axaml` 并补齐全部剩余功能、缺陷修复、专项测试与实跑截图。

---

## 1. 接管检查与已有成果复用情况

### 1.1 接管初始现场（2026-12-06 23:22）
- `HEAD` 与 `refs/tags/alpha2-product-a1` 均为 `c6516a971ad00937c5781f06a108c6ade80aaafa`，分支 `copilot/alpha-ui`，暂存区为空。
- `git status` 显示 `src/Animusphere.Desktop/Editor/Views/EditorWorkspaceView.axaml` 处于已删除状态（Copilot 中断前备份原文件至 `$env:TEMP\EditorWorkspaceView.orig.axaml` 后尚未写入新版双语 XAML），导致初始构建在 `EditorWorkspaceView.axaml.cs` 报 `CS0103: InitializeComponent`。
- 未跟踪文件中已完整存在 `src/Animusphere.Desktop/Curves/`（13 个文件）以及 `Editor/EditorCatalog.cs`、`Editor/EditorLabels.cs`、`Editor/Views/EditorFormatConverter.cs`，且 `Curves` 模块本身零错误编译通过。

### 1.2 复用与定点修复汇总
- **完整复用**：保留 `Curves` 模块全部目录结构与类设计（`CurveModel`、`CurveDatasetBuilder`、`CurveExporter`、`CurveLocalMinimumFinder`、`PlotView`、`AxisTicks`、`PlotHitTester`、`CurvePlotControl`、`CurveWorkspaceViewModel`、`CurveCatalog`、`CurveLabels`、`CurvesModuleViewProvider`、`CurvesWorkspaceView`），以及 `EditorCatalog`、`EditorLabels`、`EditorFormatConverter`，未重复造轮子。
- **审计发现并修复的缺陷**：
  1. **缩放修饰键反转**：原 `CurvePlotControl.OnPointerWheelChanged` 将 `Shift`/`Ctrl` 逻辑写反（与工具提示 `Shift = 仅 Y，Ctrl = 仅 X` 相反），已修正为 `zoomX = !shift || ctrl; zoomY = !ctrl || shift;`。
  2. **物理符号冲突**：原 `CurveCatalog` 将半波长写作 `λ (mm)`，与荷载因子 `λ` 冲突；已统一为半波长 `a (mm)`、构件实长 `L (mm)`、荷载因子 `λ（无量纲）`，与 ADR-0002 / ADR-0008 / Editor 保持一致。
  3. **未知簇标识显式空**：`CurveDatasetBuilder` 原将 `BucklingMode.ClusterId == 0` 转为 `"0"`；已修正为 `mode.ClusterId > 0 ? ... : null`，确保 `official_batchcufsm5` 等无簇冻结数据的 `ModeSelectionKey.ClusterOrBasisId` 显式为 `null`。
  4. **跨索引跳点防误连线**：在 `CurvePlotControl.DrawSeries` 与 `CurveLocalMinimumFinder.Find` 增加 `OriginalLengthIndex == prev + 1` 校验，避免跳过无效长度后误连线段或误判极小点。
  5. **悬停提示序号对齐**：`CurvePlotControl.DrawTooltip` 统一同时展示 1-based 长度序号与 0-based 原始索引（`#20（原始索引 19）`），符合 ADR-0008。
  6. **外部冻结来源完整展示与导出**：在 `ProvenanceRows`、`CurvePlotControl.DrawHeader`（同步落入 PNG 导出）、`CurveExporter.ToCsv`/`ToJson` 补齐 `UnderlyingFrozenSourceKind`、`ImportChannel`、`IsVerifiedTrustedManifest` 与 `Unclassified` 状态标记；在工具栏新增 `清除选点` 按钮。
  7. **实跑截图暴露的布局重叠修复**：首轮 Avalonia 12 实跑截图发现 `CurvesWorkspaceView` 在 1440×900 壳层内底部来源表挤压图表并遮挡工具栏，且合成横幅与 Y 轴标题重叠；已重构为左右双栏布局（左主图 + 右可滚动选点/来源侧栏）并加高图表顶边距至 `64px`，复拍后全部 7 张截图零重叠、高对比度清晰可读。

---

## 2. 验收逐项结论

| 验收项 | 状态 | 实测证据摘要 |
| --- | --- | --- |
| 基点、分支与白名单核对 | **Passed** | `HEAD == refs/tags/alpha2-product-a1 == c6516a971ad00937c5781f06a108c6ade80aaafa`，分支 `copilot/alpha-ui`；全部改动严格位于 `src/Animusphere.Desktop/Editor/`、`src/Animusphere.Desktop/Curves/`、`docs/tasks/ALPHA-UI/`，未改 Bootstrap/项目文件/包锁/CI/冻结数据/上游 |
| Editor XAML 恢复与动态双语切换 | **Passed** | 恢复 `EditorWorkspaceView.axaml`（全 `x:DataType` 编译绑定，通过 `DesktopEditorStaticGuardTests`）；将 `EditorLabels` 注入 5 个 Editor ViewModel 并在 `AddDesktopEditor()` 自动注册 `EditorCatalog`；`EditorCatalog + CurveCatalog + CommonCatalog + Shell` 经 `ILocalizationService.Audit()` **0 缺键、0 回退、0 占位符错配** |
| 数字草稿、输入哈希与未保存状态保护 | **Passed** | `ShellCheck`（`--verify-shell`）与 `EditorLanguageSwitch_UpdatesAllDynamicTextWhilePreservingDraftsHashAndDirtyFlag` 在 `de-DE` 进程文化下验证：`zh-CN ↔ en` 切换保留 `"-"` / `"1,5"` / `"1.25e-"` 草稿、`CanonicalInputHash`、`IsDirty`、`EditVersion` 与进程文化完全不变 |
| 编辑失效与求解锁 / A-01 锁 | **Passed** | 修改壁厚等参数立即触发 `EditorResultFreshness.Stale` 与 `CurveAvailability.Stale`、清空选点并禁用导出；`CopyReferenceToEditableProject` 清空结果资格；`IsSolverExecutionUnlocked == false`、`LockedFsmAnalysisService`、A-01 主轴锁在切换语言及加载官方参考后永久生效 |
| 屈曲曲线正式接入与交互 | **Passed** | `CurvesModuleViewProvider` + `AddDesktopCurves()` 实现 `IShellModuleViewProvider(BucklingCurve)`；支持滚轮缩放（Shift 仅 Y、Ctrl 仅 X）、拖动平移、双击/按钮重置、LogX/LogY 保持可见窗口、图例隐藏/显示、断点状态带（Failed/NotConverged/Missing 断线且不可选）、半波长/构件实长隔离（混用拒绝）、局部极小点非分类声明 |
| 曲线点与模态选择（原索引，不按 λ 反查） | **Passed** | 在重复 `λ = 2.50`（跨长度+同长度重根）算例及 `official_batchcufsm5`（100×10，抽检索引 0/19/47/83/99）中，按原索引与原模态号发出 `ModeSelectionKey`，经 `IWorkspaceResultAccessor.TryResolveSelectedEigenpair()` 精确解析对应 76-DOF 特征对 |
| 切换语言保留缩放、隐藏系列与选点 | **Passed** | `CurveLanguageSwitch_PreservesZoomPanScalesHiddenModesAndSelection` 与实跑验证 `UI-CURVE-LANG-PRESERVE` 验证 `zh-CN → en` 与 `Light → Dark` 后 `TXMin/TXMax/TYMin/TYMax`、坐标尺度、`HiddenModes` 与 `SelectedSample` 逐位一致 |
| 官方参考来源标识与 CSV/JSON/PNG 导出 | **Passed** | `FrozenMatlab`、经可信清单核验的 `ExternalImport`（保留 `ImportChannel` + `FrozenMatlab`）、显式开发模式 `Synthetic`（非开发模式阻断，开发模式强红色非工程横幅）均在界面、CSV（InvariantCulture）、JSON 及 PNG 标题中完整保留来源、单位、SHA-256 摘要与 `Unclassified` 状态 |
| 与 ALPHA-REF / ALPHA-M 端口兼容性 | **Passed** | 通过只读 `IWorkspaceResultAccessor`、`IReferenceDataPort`（测试适配器加载真实 `official_batchcufsm5` 100×10）、`ModeSelectionKey`、`ResolvedEigenpair` 全链路验通；未复制或修改任何公共契约 |
| 锁定还原、Release 构建与单元测试 | **Passed** | `Animusphere.slnx` 锁定还原 0 错、Release 构建 0 警告 0 错误、`270/270` 通过；`L-Preview` `25/25` 通过；任务内 `Animusphere.Desktop.AlphaUi.Tests` 锁定还原 0 错、Release 构建 0 警告 0 错误、`12/12` 通过；`--smoke-test` 与 `--verify-shell` 退出码均为 `0` |
| Avalonia 12 界面实跑与截图 | **Passed** | `AlphaUiVerifier` 实跑 `23/23` 断言全通过，产出 7 张 PNG 截图并逐张视觉复核（详见第 4 节及 `screenshots/manifest.tsv`、`win-x64-verification.json`） |
| Bootstrap 正式接线（`AddDesktopCurves()`） | **NotRun / Blocked（待 B 接线）** | `Bootstrap/DesktopCompositionRoot.cs` 属 B 独占白名单，只读未改；已提交 `docs/tasks/ALPHA-UI/wiring-request-for-B.md` |
| 真实 `ALPHA-REF` + `ALPHA-M` + `Task I` 联调与 macOS/Linux 实测 | **NotRun / Blocked** | 需总控合并并行分支并由 B 在 Bootstrap 统一接线后执行；本机仅 Windows x64 环境 |

---

## 3. 交付文件清单

### 3.1 `src/Animusphere.Desktop/Editor/`
- `EditorCatalog.cs`、`EditorLabels.cs`、`Views/EditorFormatConverter.cs`（复用并扩充动态摘要/提示/结果状态双语键）
- `Views/EditorWorkspaceView.axaml`（完整恢复并升级为 Avalonia 12 编译绑定双语视图）
- `DesktopEditorViewModel.cs`、`MaterialEditorViewModel.cs`、`PresetSectionEditorViewModel.cs`、`LoadingEditorViewModel.cs`、`AnalysisModeEditorViewModel.cs`（注入可选 `EditorLabels`，语言切换仅刷新显示属性）
- `EditorServiceCollectionExtensions.cs`（自动注册 `EditorCatalog` 与 `EditorLabels`）

### 3.2 `src/Animusphere.Desktop/Curves/`
- `CurveCatalog.cs`、`CurveLabels.cs`、`CurveWorkspaceViewModel.cs`、`CurvesModuleViewProvider.cs`
- `Model/CurveModel.cs`、`Model/CurveDatasetBuilder.cs`、`Model/CurveExporter.cs`
- `Plot/PlotView.cs`、`Plot/AxisTicks.cs`、`Plot/PlotHitTester.cs`、`Plot/CurvePlotControl.cs`
- `Views/CurvesWorkspaceView.axaml`、`Views/CurvesWorkspaceView.axaml.cs`

### 3.3 `docs/tasks/ALPHA-UI/`
- `acceptance.md`（本报告）
- `wiring-request-for-B.md`（交 B/集成人的组合根接线说明）
- `win-x64-verification.json`（23 项运行时断言与 7 张截图结构化记录）
- `screenshots/manifest.tsv` 与 `screenshots/01..07-*.png`（7 张实跑 PNG 截图）
- `tests/Animusphere.Desktop.AlphaUi.Tests/`（12 项任务内 xUnit 专项测试，含独立 `packages.lock.json`）

---

## 4. 实测命令与退出码记录

| 序号 | 命令 | 退出码 | 实测结果摘要 |
| --- | --- | --- | --- |
| 1 | `git -C D:/00-Code/Animusphere-alpha-ui rev-parse HEAD refs/tags/alpha2-product-a1` | `0` | 两者均等于 `c6516a971ad00937c5781f06a108c6ade80aaafa` |
| 2 | `dotnet restore Animusphere.slnx --locked-mode` | `0` | 3 个解决方案项目锁文件校验通过 |
| 3 | `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 个警告，0 个错误`（含 `EditorWorkspaceView.axaml`、`CurvesWorkspaceView.axaml` 编译绑定） |
| 4 | `dotnet test Animusphere.slnx -c Release --no-build` | `0` | `失败: 0，通过: 270，跳过: 0，总计: 270` |
| 5 | `dotnet restore/build/test experiments/L-Preview/Animusphere.BucklingCurve.Prototype.slnx` | `0` | `0 个警告，0 个错误`，`25/25` 通过 |
| 6 | `dotnet restore docs/tasks/ALPHA-UI/tests/Animusphere.Desktop.AlphaUi.Tests/Animusphere.Desktop.AlphaUi.Tests.csproj --locked-mode` | `0` | 任务内测试锁文件校验通过 |
| 7 | `dotnet test docs/tasks/ALPHA-UI/tests/Animusphere.Desktop.AlphaUi.Tests/Animusphere.Desktop.AlphaUi.Tests.csproj -c Release` | `0` | `0 个警告，0 个错误`，`12/12` 通过 |
| 8 | `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| 9 | `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --verify-shell <scratch>/shell-check-final` | `0` | `ShellCheck` 全通过（语言审核、哈希/脏标志/残缺草稿 `"-"` 保护、求解锁） |
| 10 | 仓库外隔离验证程序 `AlphaUiVerifier.exe`（引用 `Animusphere.Desktop.csproj` 并注册 `AddDesktopCurves()`） | `0` | `23/23 passed, 0 failed, 7 screenshots captured`（详见 `win-x64-verification.json`） |

---

## 5. 实跑界面截图清单（7 张，均已逐张视觉复核）

详见 `docs/tasks/ALPHA-UI/screenshots/manifest.tsv`：

| 截图文件 | 分辨率 | 验证内容 |
| --- | --- | --- |
| `screenshots/01-editor-zh-light.png` | 1440×900 | `zh-CN` + 浅色：外壳内嵌双语 `EditorWorkspaceView`，ST170 实时网格预览、冻结截面属性与参考应力、求解锁定按钮 |
| `screenshots/02-editor-en-dark-draft.png` | 1440×900 | `en` + 深色：输入残缺草稿 `"-"` 后动态切换语言与主题，完整保留草稿、无效诊断、脏标志 `*` 与高对比度锁定安全条 |
| `screenshots/03-curves-official-frozen-zh-light.png` | 1440×900 | `zh-CN` + 浅色：真实 `official_batchcufsm5`（100×10）冻结 MATLAB 特征曲线（双对数坐标 `a (mm)` vs `λ`），开启局部极小点，选中 `len_020`（序号 `#20` / 原索引 `19` / 模态 `1`），展示十字准线、悬停提示（`簇/基底：未声明`）与右侧完整来源/单位面板 |
| `screenshots/04-curves-official-frozen-en-dark-zoomed.png` | 1440×900 | `en` + 深色：对同一曲线缩放平移并隐藏模态 10 后切换英文与深色主题，缩放窗口、隐藏状态与选点零丢失 |
| `screenshots/05-curves-breakpoints-external-zh-light.png` | 1440×900 | `zh-CN` + 浅色：构件实长 `L (mm)` 线性坐标曲线，底部状态带展示 `Failed` / `Missing` 断点（严禁跨断点连线，点击失败点被明确拒绝），来源面板完整展示经核验 `ExternalImport` 的 `导入渠道 (LocalVerifiedCopy)` 与 `底层冻结身份 (冻结 MATLAB 参考)` |
| `screenshots/06-curves-synthetic-devmode-en-light.png` | 1440×900 | `en` + 浅色：显式开发模式下的合成演示曲线，顶部与画布均醒目标注红色 `SYNTHETIC — development demonstration data, not an engineering result` 横幅 |
| `screenshots/07-exported-curve-plot.png` | 872×336 | 由 `CurvePlotControl.SavePng` 直接导出的独立 PNG 图表，内嵌来源、数据集、模型、SHA-256 摘要、单位与 `Unclassified` 状态（不含悬停浮层） |

---

## 6. 遗留问题与阻塞说明

1. **Bootstrap 接线（Blocked，待 B 执行）**：需 B 按 `wiring-request-for-B.md` 在 `DesktopCompositionRoot.ConfigureServices` 中添加 `services.AddDesktopCurves();`。
2. **多模块真实端到端联调（NotRun）**：真实 `ALPHA-REF` 导入校验 + `ALPHA-UI` 选点 + `ALPHA-M` 三维振型联动 + `Task I` 工程包往返保存/重开，须待总控在后续集成基线上统一联调验证。
3. **ComboBox 枚举项显示名称**：编辑器内 `ComboBox`（如 `CaseOrigin`、`SelectedPreset`、`ModulusUnit`、`EndConditionKind`）当前保留稳定核心枚举名以确保与 `EditorDraftSnapshot` / 核心契约值完全一致；如需本地化下拉项文本，可在不改变绑定值类型的前提下作为后续增强项补充。
4. **跨平台验证与数值求解（NotRun / Blocked）**：本机仅 Windows x64，macOS ARM64 / Linux x64 复核记 NotRun；普通 FSM 求解与 ST170 分类/规范承载力输入按 ADR-0007 / ADR-0008 继续保持永久锁定。
