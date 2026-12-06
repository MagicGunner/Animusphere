# Animusphere · ALPHA-REF 向 B（集成人）提交的接线说明与协作发现

- **提交来源**：`ALPHA-REF`（分支 `codex/alpha-ref`，基点 `alpha2-product-a1` = `c6516a971ad00937c5781f06a108c6ade80aaafa`）
- **目标对象**：B 职能集成人（独占 `src/Animusphere.Desktop/Bootstrap/`、项目文件、包锁与 CI）及 `ALPHA-UI` / `ALPHA-M` / `ALPHA-SHELL`

---

## 1. `Bootstrap/DesktopCompositionRoot.cs` 最小接线步骤

在 `DesktopCompositionRoot.ConfigureServices(IServiceCollection services)` 中，**在 `services.AddDesktopShell();` 之前**添加 `services.AddDesktopReferenceData();`：

```csharp
using Animusphere.Desktop.ReferenceData;

// 在 AddDesktopLocalization() 之后、AddDesktopShell() 之前注册：
services.AddDesktopReferenceData();
services.AddDesktopShell();
```

说明：
1. `AddDesktopReferenceData()` 会自动完成以下 4 项注册，无需新增任何 NuGet 依赖：
   - 向 `ILocalizationService` 注册 `ReferenceDataCatalog.Create()`（模块前缀 `ref`，全部 18 个 `REF_*` 错误码与 UI 键在 `zh-CN` / `en` 均已通过 `LocalizationAudit.IsClean` 审计）；
   - 以单例注册 `OfficialFrozenReferenceDataPort` 并替换 `IReferenceDataPort`（覆盖 `ShellServiceCollectionExtensions` 默认的 `UnavailableReferenceDataPort`）；
   - 注册只读检视接口 `IOfficialFrozenReferenceReader`；
   - 注册 `ReferenceInspectorViewModel`、`ReferenceInspectorView` 及 `IShellModuleViewProvider`（激活 `ShellModuleSlot.ReferenceInspector`）。
2. 已通过 `ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }` 严格验证。

---

## 2. 建议 Shell / B 修复的交互缺陷（超出 ALPHA-REF 白名单）

在实跑 `ShellWorkspaceView` 时发现：`src/Animusphere.Desktop/Shell/Views/ShellWorkspaceView.axaml` 第 196–199 行当前写法为：

```xml
<ContentControl Grid.Row="1"
                IsVisible="{Binding ShowHostedControl}"
                IsEnabled="{Binding IsEditorInteractive}"
                Content="{Binding ActiveHostedControl}" />
```

其中 `ShellViewModel.IsEditorInteractive => !_workspace.IsReadOnlyReference`。当加载只读官方冻结参考后，该属性变为 `false`，导致不仅是 `Editor` 槽位被禁用，`ReferenceInspector`、`BucklingCurve (ALPHA-UI)` 与 `Mode3D (ALPHA-M)` 槽位内的交互控件也会被统一禁用。

**建议最小修复（交 B / ALPHA-SHELL 审定）**：
在 `ShellViewModel` 增加：
```csharp
public bool IsHostedControlInteractive => !IsEditorSlotActive || IsEditorInteractive;
```
并将 `ShellWorkspaceView.axaml` 第 198 行改为 `IsEnabled="{Binding IsHostedControlInteractive}"`，使只读参考仅锁定编辑面板而不阻塞曲线选点、三维交互与参考检视切换。

---

## 3. 给 `ALPHA-UI`（曲线）与 `ALPHA-M`（三维）的同源消费约定

- **曲线数据来源（`ALPHA-UI`）**：通过 `IWorkspaceResultAccessor.ActiveResult.AnalysisResult.Points` 读取全部 100 个 `LengthAnalysisPointResult`（单位已换算为规范 `mm`，`LengthKind == LengthParameterKind.HalfWavelength`，`EndCondition == SimplySupported`，`LongitudinalTerms == [1]`，每个测点含 10 个按原始序号 `1..10` 排列的 `BucklingMode`）。
- **选点键构造（`ALPHA-UI` → `IWorkspaceResultAccessor.TrySelectMode`）**：
  - `SourceKind`、`DatasetId`、`ModelId`、`ResultDigestSha256` 必须直接取自 `ActiveResult.Provenance`（注意外部核验副本的 `SourceKind` 为 `ExternalImport`，同时保留 `UnderlyingFrozenSourceKind = FrozenMatlab` 与 `ImportChannel`）；
  - `LengthKind = LengthParameterKind.HalfWavelength`（禁止传 `PhysicalMemberLength`）；
  - `OriginalLengthIndex` 为 0 基 `0..99`（显示序号使用 `DisplayLengthOrdinal` = `1..100`）；
  - `OriginalModeNumber` 为 1 基 `1..10`；
  - `ClusterOrBasisId = null`（官方冻结数据无簇元数据，传非空值将被 `REF_CLUSTER_IDENTITY_UNAVAILABLE` 拒绝）；
  - `ProjectVersion = CurrentSnapshot.EditVersion`。
- **三维振型解析（`ALPHA-M` → `IWorkspaceResultAccessor.TryResolveSelectedEigenpair()` / `TryResolveEigenpair(key)`）**：
  - `ActiveProjectWorkspace` 自动委托给 `OfficialFrozenReferenceDataPort.TryResolveEigenpair`，返回与曲线点完全同源的 `ResolvedEigenpair`（含 `SectionMesh`、`LengthMm`、`BucklingMode`、`DofMap`、`UnitsNote`、`ClusterLimitationNote`）。
  - 76 DOF 向量已完成 SI 换算：`U/V/W` 已乘 `25.4`（mm），`R` 保持无量纲（rad），可直接传入核心 `ModeShapeSampler.SampleMode(new ModeSamplingRequest(...))`。
  - 越界、跨源、陈旧版本或未核验描述符均严格返回失败诊断，**绝不截断（无 `Math.Clamp`）且绝不补合成向量**；调用方失败时应清空三维显示。
