# Animusphere · ALPHA-M 验收报告

- **交付日期**：2026-12-06
- **执行工作树**：`D:/00-Code/Animusphere-alpha-m`
- **执行分支**：`codex/alpha-m`（仅本地提交，未合并、未推送、未启动后续任务）
- **总控签署开工基点**：`alpha2-product-a1` = `c6516a971ad00937c5781f06a108c6ade80aaafa`
- **契约版本**：`ContractSchemaVersion = 1.0.0`（核心契约只读未修改、未复制）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`
- **运行平台**：`Microsoft Windows 10.0.26300`（`win-x64` / `X64`），`.NET SDK 10.0.115`（精确命中 `global.json`），运行时 `.NET 10.0.15`，Avalonia `12.2.1`
- **执行模型**：Gemini 4 Neon (High)

---

## 1. 验收逐项结论

| 验收项 | 状态 | 实测证据摘要 |
| --- | --- | --- |
| 基点与工作树核对 | **Passed** | `HEAD == refs/tags/alpha2-product-a1^{commit} == c6516a971ad00937c5781f06a108c6ade80aaafa`，工作树 `D:/00-Code/Animusphere-alpha-m`，分支 `codex/alpha-m`，开工工作区干净 |
| 复用 Task F 重构与 M-Preview 视图/光栅化 | **Passed** | `ResolvedEigenpairSceneAdapter` 直接调用 `Animusphere.Cufsm.Reconstruction.ModeShapeSampler.SampleMode` / `ReverseLongitudinalDisplay`；`Modes/Rendering/` 与 `ModeViewport3D` 复用 Task V / M-Preview 多核 CPU 软件光栅化、Z-buffer 遮挡、ID 拾取与双缓冲 `WriteableBitmap`（100% 托管安全代码，无 `unsafe`） |
| 仅消费同一选点键返回的特征对（零读文件/零夹取/零合成回退） | **Passed** | `Mode3DViewModel` 仅依赖 `IWorkspaceResultAccessor` 与 `ILocalizationService`；静态守卫 `DesktopModesProductComplianceGuardTests` 验证 `src/Animusphere.Desktop/Modes/` 零直接读取参考文件、零 `Math.Clamp` 索引替换、零合成回退、零未准入求解器引用、零 `unsafe`；`SYNTH-01` 验证产品模式（`syntheticDevelopmentMode=false`）拒绝合成数据并清图 |
| 保留旋转、缩放、变形倍率、动画与带来源 PNG | **Passed** | `INTERACT-01` 验证旋转/平移/缩放/重置视角、`+1/-1` 模态符号、变形倍率、谐波动画及原始特征向量零篡改；`11-export-viewport-len020-zh.png` 与 `12-export-viewport-st170-en.png` 实测独立 1080p PNG 顶部直接嵌入来源、摘要、长度类型与数值、模态号、`λ`、单位与「未分类 / Unclassified · 禁止规范输入」警示条 |
| 同秒连续导出 PNG 防冲突处理 | **Passed** | `ModePngExportPathAllocator`（及 M-Preview 同步补齐的 `PngExportPathAllocator`）采用 `FileMode.CreateNew` 原子占位 + 临时文件校验后原子移动；`ExportCollisionAndViewportClearTests`（5 次同秒串行 + 8 线程同秒并发 + 失败自动清理）与 `PNG-01`（5 次固定同秒视口/视图导出均产出独立无覆盖 PNG）全部通过 |
| 覆盖快切、失效、丢向量与错源清图 | **Passed** | `FAST-01`（50 次连续快切）、`FAST-02`（异步取消与过期场景丢弃 `DiscardedStaleSceneCount=1`）、`INVAL-01..03`（参考复制可编辑、编辑致过期、显式清选均立停动画并清空视口）、`MISSING-01..02`（丢向量与维数/项集不匹配均立即清图并报 `MODES_MISSING_EIGENVECTOR`/`MODES_INVALID_EIGENVECTOR`）、`XSRC-01..03`（错源返回、越界索引 999 拒绝无夹取、错摘要均立即清图）全通过 |
| `len_020`/`len_048`/`len_084` 与测试用合成 `ST170` 双语截图（标明未分类） | **Passed** | 实跑 Avalonia 12 窗口并人工逐张目检 12 张截图（详见第 4 节与 `screenshots/manifest.tsv`），所有界面与导出 PNG 均清晰标明 `未分类` / `Unclassified` 及 `禁止规范输入`；`I18N-01` 验证中英切换无损保留场景、选点与三维相机视角，且 `LocalizationAudit` 330 键 0 问题 |
| 锁定还原、Release 构建与单元测试 | **Passed** | `Animusphere.slnx`：`dotnet restore --locked-mode` 退出码 `0`、`Release` 构建 0 警告 0 错误、xUnit `270/270` 通过、`--smoke-test` 退出码 `0`；`experiments/M-Preview/Animusphere.ModePreview3D.slnx`：`--locked-mode` 还原、`Release` 构建 0 警告 0 错误、xUnit `30/30` 通过 |
| `Bootstrap` 组合根接线（接入统一主窗口） | **NotRun / Blocked（待 B 审定接线）** | `src/Animusphere.Desktop/Bootstrap/*` 属 B 独占白名单，只读未改；已提供 `docs/tasks/ALPHA-M/wiring-request-for-B.md` |
| 与 `ALPHA-REF`（真实清单验签与参考解码）及 `ALPHA-UI`（曲线选点）端到端联动 | **NotRun** | 数据验证交 `ALPHA-REF`，曲线选点交 `ALPHA-UI`，本轮仅通过独立测试宿主中的测试用 `IReferenceDataPort` 验证端口契约与三维消费行为，真实三模块联动待总控集成后实测 |
| macOS ARM64 / Linux x64 跨平台复核与普通 FSM 自主求解 | **NotRun / Blocked** | 本机仅 Windows x64 且按指令仅本地提交不推送；普通 FSM 求解锁保持不变，未解除任何验收门槛 |

---

## 2. 交付文件清单与白名单核查

全部新增/修改文件严格限定在白名单 `src/Animusphere.Desktop/Modes/`、`experiments/M-Preview/src/`、`experiments/M-Preview/tests/`、`docs/tasks/ALPHA-M/` 内；未触碰任何 `.csproj`、`packages.lock.json`、`Animusphere.slnx`、`Bootstrap/`、`Shell/`、`Workspace/`、`Editor/`、`Localization/`、`Animusphere.Cufsm/`、`tests/Animusphere.Cufsm.Tests/`、CI、冻结数据、上游参考或其他工作树。

### 2.1 `src/Animusphere.Desktop/Modes/`（18 个文件）
- `ModesDiagnosticCodes.cs`：区域无关的稳定诊断码（`MODES_NO_ACTIVE_RESULT`、`MODES_NO_SELECTION`、`MODES_RESULT_STALE`、`MODES_SYNTHETIC_DEV_MODE_REQUIRED`、`MODES_CROSS_SOURCE_MISMATCH`、`MODES_SELECTION_INDEX_OUT_OF_RANGE`、`MODES_MISSING_EIGENVECTOR`、`MODES_INVALID_EIGENVECTOR`、`MODES_REFERENCE_PORT_UNAVAILABLE`、`MODES_SAMPLING_FAILED`、`MODES_EXPORT_NO_SCENE`、`MODES_EXPORT_FAILED`）。
- `Localization/ModesKeys.cs` 与 `Localization/ModesCatalog.cs`：遵循 `ALPHA-I18N` 规范的 `modes.*` 双语词表（`zh-CN` / `en` 全对齐，零缺键零回退）。
- `Rendering/ModeCamera3D.cs`、`ModeColorMap.cs`、`ModeFrameBuffers.cs`、`ModeRenderOptions.cs`、`ModeRenderFrameRequestManager.cs`、`ModeCpuSoftwareRasterizer.cs`、`ModePngExportPathAllocator.cs`：复用 Task V / M-Preview 的安全托管 CPU 软件光栅化、视角快照、过期帧取消及同秒防冲突原子 PNG 导出。
- `Scene/ModeRenderScene.cs`、`ResolvedEigenpairSceneAdapter.cs`：严格单源 `ResolvedEigenpair` 校验（核对键、来源、摘要、模式号、有限性、DOF 长度与节点/项集对齐）并调用 Task F `ModeShapeSampler` 采样，禁止读文件、夹取索引或回退合成数据。
- `Controls/ModeViewport3D.cs`：安全托管双缓冲 `WriteableBitmap` 三维视口（旋转/平移/缩放/重置/拾取/显式全清 `ClearScene()`/带来源 1080p PNG 导出）。
- `Mode3DViewModel.cs`：消费 `IWorkspaceResultAccessor` 与 `ILocalizationService`；支持快切取消、失效/丢向量/错源即时清图、就地双语刷新（保留相机与场景）、变形倍率与谐波动画。
- `Views/Mode3DWorkspaceView.axaml` 与 `Mode3DWorkspaceView.axaml.cs`：Avalonia 12 编译绑定主视图（全 `x:DataType` 声明、显著未分类/来源徽章、清图诊断卡片、色带图例与导出操作）。
- `Mode3DModuleViewProvider.cs`、`ModesServiceCollectionExtensions.cs`：`ShellModuleSlot.Mode3D` 视图提供者与 `services.AddDesktopModes()` DI 扩展。

### 2.2 `experiments/M-Preview/src/` 与 `experiments/M-Preview/tests/`（6 个文件）
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/PngExportPathAllocator.cs`（新增）：同秒防冲突原子 PNG 导出分配器。
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/RenderFrameRequestManager.cs`（修改）：新增 `CancelPendingRequests()`。
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Controls/BucklingModeViewport3D.cs`（修改）：新增 `ClearScene()`，导出改用原子提交与支持中文的字体族。
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/MainWindow.axaml.cs`（修改）：`OnExportViewportPng` / `OnExportWindowPng` 接入 `PngExportPathAllocator` 消除同秒覆盖冲突。
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/ExportCollisionAndViewportClearTests.cs`（新增）：5 项单测覆盖同秒串行/并发防冲突、失败清理、请求取消与视口清图。
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/DesktopModesProductComplianceGuardTests.cs`（新增）：2 项静态合规守卫验证 `src/Animusphere.Desktop/Modes/` 文件结构、Avalonia 编译绑定、零读文件、零索引夹取、零合成回退、零未准入求解器与零 `unsafe`。

### 2.3 `docs/tasks/ALPHA-M/`
- `acceptance.md`（本报告）
- `wiring-request-for-B.md`（向 B 与 Shell 提交的 DI 接线步骤及只读参考下 `ShellWorkspaceView` 禁用宿主控件的跨界缺口说明）
- `win-x64-verification.json`（25 项实跑断言与 12 张截图的完整结构化结果）
- `screenshots/manifest.tsv` 与 `screenshots/01..12-*.png`（12 张实跑双语界面与 1080p 带来源导出 PNG 截图）

---

## 3. 实测命令、退出码与保留失败记录

### 3.1 实测命令与退出码

| 序号 | 命令 | 退出码 | 实测结果摘要 |
| --- | --- | --- | --- |
| 1 | `git -C D:/00-Code/Animusphere-alpha-m worktree list` / `branch --show-current` / `rev-parse HEAD` / `status --short --branch` | `0` | `D:/00-Code/Animusphere-alpha-m`，`codex/alpha-m`，`c6516a971ad00937c5781f06a108c6ade80aaafa`（== `alpha2-product-a1`），干净 |
| 2 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet --version"` | `0` | `10.0.115`（精确命中 `global.json`） |
| 3 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet restore Animusphere.slnx --locked-mode"` | `0` | 3 个项目包锁校验通过 |
| 4 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet build Animusphere.slnx -c Release --no-restore"` | `0` | `0 个警告，0 个错误`（含 `Mode3DWorkspaceView.axaml` 编译绑定） |
| 5 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet test Animusphere.slnx -c Release --no-build"` | `0` | `失败: 0，通过: 270，跳过: 0，总计: 270` |
| 6 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test"` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| 7 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet restore experiments/M-Preview/Animusphere.ModePreview3D.slnx --locked-mode"` | `0` | 4 个项目包锁校验通过 |
| 8 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet build experiments/M-Preview/Animusphere.ModePreview3D.slnx -c Release --no-restore"` | `0` | `0 个警告，0 个错误` |
| 9 | `pwsh -NoProfile -Command "Set-Location D:/00-Code/Animusphere-alpha-m; dotnet test experiments/M-Preview/Animusphere.ModePreview3D.slnx -c Release --no-build"` | `0` | `失败: 0，通过: 30，跳过: 0，总计: 30` |
| 10 | 隔离 Avalonia 12 实跑验证程序 `AlphaModesVerifier`（仓库外 scratch 目录，引用 `Animusphere.Desktop.csproj`） | `0` | `25/25 passed, 0 failed, 12 screenshots captured`（详见 `win-x64-verification.json`） |

### 3.2 保留失败与修复记录（未降低验收标准）

1. **首次运行 `AlphaModesVerifier` 捕获 `MISSING-01` 失败（退出码 `1`，`23/24`）**：当 `ActiveProjectWorkspace.TryResolveEigenpair` 因丢向量失败时，会先同步清空选点并触发 `SelectionChanged` 与尾部 `WorkspaceChanged("Selected length #...")`，导致 `Mode3DViewModel` 误将 `MODES_MISSING_EIGENVECTOR` 降级覆盖为泛化的 `MODES_NO_SELECTION`。已在 `Mode3DViewModel` 中精准保留同版本解析失败诊断（且在显式 `ClearSelection` 或成功切换后立即重置），复跑 `MISSING-01` / `XSRC-02` / `XSRC-03` / `INVAL-03` 全部通过（`25/25`）。
2. **首轮目检英文截图发现语言切换后 `ComboBox` 选中文本空白**：原实现在 `LanguageChanged` 时整体替换选项列表实例导致 Avalonia `ComboBox` 丢失当前 `SelectedItem` 呈现。已改为 `ObservableEditorObject` 就地更新各选项 `Label`（不替换 `ItemsSource`），重新构建并复拍确认全部 `ComboBox` 在中英文往返切换后均清晰显示。
3. **首次构建发现 Avalonia 警告 `AVLN3001` 与合规守卫注释误判**：为 `Mode3DWorkspaceView` 补齐无参构造器消除 `AVLN3001`（`0 警告`）；将 `DesktopModesProductComplianceGuardTests` 中的 `unsafe` 检测收紧为非注释行代码正则，避免匹配 XML 文档注释中说明「无 unsafe」的措辞。

---

## 4. 实跑双语截图清单（12 张，均已目检）

详见 `docs/tasks/ALPHA-M/screenshots/manifest.tsv`：

| 截图文件 | 语言 | 类型 / 分辨率 | 验证内容 |
| --- | --- | --- | --- |
| `screenshots/01-len020-zh.png` | `zh-CN` | Full Window (`2960×1800`) | `official_batchcufsm5` `len_020`（半波长 `a=95.63 mm`、`λ=0.550091`），冻结参考 · `未分类` · `禁止规范输入` |
| `screenshots/02-len020-en.png` | `en` | Full Window (`2960×1800`) | 同上英文界面；验证中英切换无损保留场景、旋转缩放后视角与全部下拉项标签，标明 `Unclassified` |
| `screenshots/03-len048-zh.png` | `zh-CN` | Full Window (`2960×1800`) | `official_batchcufsm5` `len_048`（`a=674.65 mm`、`λ=0.702694`），Viridis 色带，标明 `未分类` |
| `screenshots/04-len048-en.png` | `en` | Full Window (`2960×1800`) | `official_batchcufsm5` `len_048` 英文界面，Viridis 色带，标明 `Unclassified` |
| `screenshots/05-len084-zh.png` | `zh-CN` | Full Window (`2960×1800`) | `official_batchcufsm5` `len_084`（`a=8317.35 mm`、`λ=0.109023`），Turbo 色带，标明 `未分类` |
| `screenshots/06-len084-en.png` | `en` | Full Window (`2960×1800`) | `official_batchcufsm5` `len_084` 英文界面，Turbo 色带，标明 `Unclassified` |
| `screenshots/07-synthetic-st170-zh.png` | `zh-CN` | Full Window (`2960×1800`) | 仅测试/开发模式合成闭口 `ST170×170 R40`（`L=4000 mm`、`C-C`、`[1,3,5]`），显著标明「合成测试数据 · 非求解结果」与「未分类」 |
| `screenshots/08-synthetic-st170-en.png` | `en` | Full Window (`2960×1800`) | 测试用合成 `ST170×170 R40` 英文界面，显著标明 `Synthetic Test Data (Dev/Test Only)` 与 `Unclassified` |
| `screenshots/09-cleared-missing-vector-zh.png` | `zh-CN` | Full Window (`2960×1800`) | 丢向量故障注入后旧三维图彻底清空（零残留像素），展示 `MODES_MISSING_EIGENVECTOR` 诊断卡并禁用导出 |
| `screenshots/10-cleared-cross-source-en.png` | `en` | Full Window (`2960×1800`) | 错源返回特征对后旧三维图彻底清空，展示 `MODES_CROSS_SOURCE_MISMATCH` 诊断卡 |
| `screenshots/11-export-viewport-len020-zh.png` | `zh-CN` | 1080p Viewport (`1920×1080`) | 独立导出带来源 1080p PNG（`len_020`），顶部嵌入来源/摘要/半波长/`λ`/单位/`未分类 · 禁止规范输入` |
| `screenshots/12-export-viewport-st170-en.png` | `en` | 1080p Viewport (`1920×1080`) | 独立导出带来源 1080p PNG（测试合成 `ST170`），顶部嵌入 `Synthetic Test Data` 与 `Unclassified · Not For Design Input` |

---

## 5. 差异、阻塞与后续依赖

1. **Blocked（待 B 接线）**：`Bootstrap/DesktopCompositionRoot.cs` 属 B 独占白名单，需按 `docs/tasks/ALPHA-M/wiring-request-for-B.md` 调用 `services.AddDesktopModes()`。
2. **跨界缺口（待 `ALPHA-SHELL` / B 修复）**：`ShellWorkspaceView.axaml:198` 将整个中央宿主 `ContentControl.IsEnabled` 绑定至 `IsEditorInteractive`（`!IsReadOnlyReference`），在加载只读参考时会连带禁用 `Mode3D` 视图交互；已在 `wiring-request-for-B.md` 第 2 节提交精确修复方案。
3. **NotRun（并行模块与跨平台）**：
   - `ALPHA-REF` 真实可信清单验签与 76 DOF 解码（数据验证交 `ALPHA-REF`，本报告中的 `len_020`/`048`/`084` 截图经由测试宿主端口注入）；
   - `ALPHA-UI` 曲线选点与 `ALPHA-M` 三维视图的真实跨面板联动（需总控完成 `ALPHA-REF` + `ALPHA-UI` + `ALPHA-M` 集成后复验）；
   - `osx-arm64` / `linux-x64` 跨平台复核与普通 FSM 自主求解（未解锁、未执行）。
