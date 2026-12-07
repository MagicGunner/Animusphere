# ALPHA-UI · 接线请求（交 B / 集成人）

- **来源任务**：`ALPHA-UI`（分支 `copilot/alpha-ui`，工作树 `D:/00-Code/Animusphere-alpha-ui`）
- **开发基线**：`refs/tags/alpha2-product-a1` = `c6516a971ad00937c5781f06a108c6ade80aaafa`
- **白名单遵守**：`src/Animusphere.Desktop/Bootstrap/*`、`Animusphere.slnx`、`*.csproj`、`packages.lock.json` 属 B 独占，本任务只读未改。

## 1. 已自动生效项（无需修改 Bootstrap）

`EditorServiceCollectionExtensions.AddDesktopEditor()` 已在 `DesktopCompositionRoot.ConfigureServices` 中被调用，本次升级后会自动完成：
1. 注册 `EditorCatalog.Create()`（模块前缀 `editor`，完整 `zh-CN` / `en` 双语词表，通过 `ILocalizationService.Audit()` 零缺陷检查）；
2. 注册 `EditorLabels` 单例并注入 5 个 Editor ViewModel（构造函数参数均为可选，向后兼容既有单测与无 DI 调用方）；
3. `Animusphere.Desktop --verify-shell` 已实测验证 `EditorWorkspaceView` 在 `zh-CN` / `en` 动态切换下 0 缺键、0 回退、输入草稿/规范哈希/脏标志完全无损。

## 2. 请 B 在 Bootstrap 组合根补充的接线

在 `src/Animusphere.Desktop/Bootstrap/DesktopCompositionRoot.cs` 的 `ConfigureServices(IServiceCollection services)` 中，在 `services.AddDesktopShell();` 之后新增一行：

```csharp
using Animusphere.Desktop.Curves;
...
services.AddDesktopCurves();
```

`AddDesktopCurves()` 内部会注册：
- `LocalizationCatalog`：`CurveCatalog.Create()`（模块前缀 `curves`，完整 `zh-CN` / `en` 双语词表）；
- `CurveLabels`（消费 `ILocalizationService`）；
- `CurveWorkspaceViewModel`（仅消费只读 `IWorkspaceResultAccessor` 与可选 `IFsmAnalysisService`，不直接读文件、不修改核心契约、不解锁求解器）；
- `CurvesWorkspaceView`；
- `IShellModuleViewProvider`：`CurvesModuleViewProvider`（挂载 `ShellModuleSlot.BucklingCurve`，端口签名 `IWorkspaceResultAccessor + ModeSelectionKey (original indices)`）。

## 3. 与并行模块（ALPHA-REF / ALPHA-M / I）的接口对齐确认

| 交互边界 | ALPHA-UI 消费/发出的端口 | 对齐要求 |
| --- | --- | --- |
| `ALPHA-REF` → `ALPHA-UI` | `IWorkspaceResultAccessor.ActiveResult` (`WorkspaceResultDescriptor`) | 读取 `AnalysisResult.Points`（原索引 0-based）、`BucklingMode.ModeIndex`（原模态号 1-based）、`BucklingMode.ClusterId`（`0` 映射为 `null`，未知簇显式空）、`ResultProvenanceDescriptor`（含 `SourceKind`、`UnderlyingFrozenSourceKind`、`ImportChannel`、`IsVerifiedTrustedManifest`、`UnitsSummary`）。拒绝混用 `HalfWavelength` 与 `PhysicalMemberLength`。 |
| `ALPHA-UI` → `ALPHA-M` | `IWorkspaceResultAccessor.TrySelectMode(ModeSelectionKey)` | 仅用样本原始 `OriginalLengthIndex`（0-based）与 `OriginalModeNumber`（1-based）及 `BoundProjectVersion` 构造 `ModeSelectionKey`，永不按 `λ` 数值反查；非 `Valid` 样本不可选；过期/跨源由 `ActiveProjectWorkspace` 拒绝并清空选点。 |
| `Task I` / 工程包 | `EditorDraftSnapshot`、`ActiveProjectWorkspace` | `Editor` 保留全部既有属性与 `CanonicalInputHash` 计算逻辑，语言切换不触发 `InputChanged` 或脏标志变化。 |
| 求解锁 / A-01 锁 | `IFsmAnalysisService`、`DesktopEditorViewModel.IsSolverExecutionUnlocked` | 永久保持 `false` 与 `LockedFsmAnalysisService`；加载官方冻结参考或切换语言/主题均不解除任何锁。 |

## 4. 可选：将任务内 xUnit 测试纳入 CI

任务内独立测试项目位于 `docs/tasks/ALPHA-UI/tests/Animusphere.Desktop.AlphaUi.Tests/`（含自身 `packages.lock.json`，未修改根 `Animusphere.slnx` 或生产锁文件），可供集成人直接复跑或决定是否合入统一测试方案。
