# K2-R3-UI 向 P3 总控交接说明（工程草稿字段、接线与持久化）

本分支（`codex/k2-r3-ui`）严格限定于 UI 白名单（`Editor/`（不含 `EditorInputFingerprint.cs`）、`Curves/`、`Modes/`、`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/R3/`），未改动 `Workspace/`、`Storage/`、`Bootstrap/` 或 `src/Animusphere.Cufsm/`。以下列出 P3 集成 `codex/k2-r3-core` 与 `codex/k2-r3-ui` 时所需的精确草稿字段、默认值、恢复规则和接线说明。

## 1. `EditorDraftSnapshot` 需扩展的 K2-R3 工程草稿字段

UI 已在 `src/Animusphere.Desktop/Editor/K2LoadingDraftModels.cs` 定义只读草稿记录 `K2LoadingDraftState`，并在 `DesktopEditorViewModel` 与 `LoadingEditorViewModel` 上提供成对的采集/恢复接口（与 K1 `CustomPlateDraft` 模式完全一致）：

- 采集：`editor.CaptureK2LoadingDraft()`（内部调用 `editor.Loading.CaptureK2LoadingDraft()`）
- 恢复：`editor.RestoreK2LoadingDraft(K2LoadingDraftState? draft)`（内部调用 `editor.Loading.RestoreK2LoadingDraft(draft)` 并触发 `EvaluateAll(null)`）

建议在 `EditorDraftSnapshot` 上增加一个可空兼容属性（旧工程 JSON 缺省时自动为 `null`，走既有 R1/R2 路径）：

```csharp
[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
public K2LoadingDraftState? K2Loading { get; init; }
```

### `K2LoadingDraftState` 逐字段规范与默认值

| 属性名 | 类型 | 默认值（`draft == null` / 旧 R1/R2 工程） | 物理单位与保存/校验规则 |
|---|---|---|---|
| `UseK2LoadCaseMode` | `bool` | `false` | `false` 表示沿用旧 R1/R2 手工形心合力/节点应力路径；`CaptureK2LoadingDraft()` 在 `false` 时直接返回 `null`，确保旧工程格式兼容。 |
| `LoadCase` | `FsmLoadCase` | `FsmLoadCase.PureCompression` | 枚举：`PureCompression` / `PureBending` / `CompressionBending` / `TensionBending`。 |
| `LoadingPath` | `FsmLoadingPath` | `FsmLoadingPath.FixedAxialForce` | 组合工况默认 `FixedAxialForce`，可选 `Proportional`；纯压与纯弯采集时归一化写入 `Proportional`。 |
| `BendingAxis` | `CoordinateAxis?` | `null`（UI 内部默认 `SectionHorizontalX`） | 仅允许形心几何轴 `SectionHorizontalX` (`Mx`) 或 `SectionVerticalZ` (`Mz`)；纯压采集时为 `null`。主轴 `M11/M22` 保持 A-01 锁定。 |
| `BendingDirection` | `int` | `0`（纯压）/ `+1`（含弯矩默认） | 纯压为 `0`；纯弯与组合弯矩为 `+1` 或 `-1`，唯一确定弯矩符号。 |
| `FixedAxialForceN` | `double?` | `null` | **按规范单位 `N`（压正拉负）保存**。仅当 `UseK2LoadCaseMode == true`、组合工况且 `LoadingPath == FixedAxialForce` 且轴力输入有效时为有限值（允许 `0.0` 表示固定零预载）；其余情形为 `null`。 |
| `K2AxialForceText` | `string` | `"10"`（按当前 `ForceUnit` 格式化） | 用户在当前 `ForceUnit`（默认 `kN`）下输入的原始文本，保留未完成或非法草稿；恢复时若 `K2AxialForceText` 为空但 `FixedAxialForceN` 有值，自动按当前 `ForceUnit` 换算还原。 |
| `K2ReferenceMomentMagnitudeText` | `string` | `"1"`（按当前 `MomentUnit` 格式化） | 同比例组合工况下的正参考弯矩幅值 `\|Mref\| > 0` 原始文本（按当前 `MomentUnit` 保存，符号由 `BendingDirection` 唯一决定）。 |
| `AverageAxialStressHelperText` | `string` | `""` | 仅作辅助输入框草稿回显，恢复或改截面时**绝不**覆盖已保存的 `N0`；改截面后保持 `N0` 并按新面积 `A` 重算 `N0 / A`。 |

### `EditorDraftSnapshot.Capture` 与 `ApplyTo` 建议接线

1. 在 `EditorDraftSnapshot.Capture(DesktopEditorViewModel editor)` 的对象初始化器中补充：
   ```csharp
   CustomPlates = editor.CaptureCustomPlateDraft(),
   K2Loading = editor.CaptureK2LoadingDraft()
   ```
2. 在 `EditorDraftSnapshot.ApplyTo(DesktopEditorViewModel editor)` 中，在设置完 `ForceUnit`、`MomentUnit` 及既有 `Loading` 字段后调用：
   ```csharp
   editor.RestoreK2LoadingDraft(K2Loading);
   ```
   - 当重开旧 R1/R2 工程或新建默认工程（`K2Loading == null`）时，`RestoreK2LoadingDraft(null)` 自动关闭 `UseK2LoadCaseMode`，沿用既有 `AxialForceText`/`MomentXText`/`MomentZText`/`NodalStressDrafts`，与历史 `CanonicalInputHash` 100% 一致。
   - 当重开 K2-R3 工程（`K2Loading != null`）时，`RestoreK2LoadingDraft(K2Loading)` 恢复四工况、路径、弯曲轴、方向、`FixedAxialForceN`（按 `N`）及原始文本，并立即通过 `IInternalFsmLoadingPreviewService.PrepareLoading` 刷新当前网格参考应力预览与规范哈希。

## 2. `DesktopCompositionRoot` / `IInternalFsmLoadingPreviewService` 接线核验

- `EditorServiceCollectionExtensions.AddDesktopEditor()` 已改为：
  ```csharp
  services.AddSingleton(sp => new LoadingEditorViewModel(
      sp.GetService<EditorLabels>(),
      sp.GetService<IInternalFsmLoadingPreviewService>() ?? sp.GetService<IInternalFsmAnalysisService>() as IInternalFsmLoadingPreviewService));
  ```
- 只要 K2-R3-Core 在 `InternalFsmAnalysisService` 上实现 `IInternalFsmLoadingPreviewService`（或总控在 `DesktopCompositionRoot` 额外注册 `services.AddSingleton<IInternalFsmLoadingPreviewService>(sp => (IInternalFsmLoadingPreviewService)sp.GetRequiredService<IInternalFsmAnalysisService>())`），UI 即可零修改自动获取真实预览服务。
- 生产代码目录（`src/Animusphere.Desktop/`）中未注册任何替身；若未注入预览服务，切换至 K2-R3 结构化模式时会明确报 `K2.Blocked` 错误并禁止冻结。

## 3. 结果持久化与重开核验要点（供 P3 参考）

UI 已按共享契约消费并展示以下结果字段，请 P3 在 `Storage/` 与 `InternalFsmPublication.ComputeResultDigest` 中同步覆盖：
- `AnalysisInput.FixedAxialForceN`（区分 `null` 与 `0.0`，已由 `DesktopEditorViewModel` 同步传入 `EditorInputFingerprint.Compute` 和 `AnalysisInput.CreateSignatureSweep`）。
- `AnalysisResult.FixedStress`（固定路径必有，含实际 `N0`；同比例路径为 `null`）与 `AnalysisResult.ReferenceStress`（可变参考应力）。
- `LengthAnalysisPointResult.BucklingStatus`（6 种 `FsmBucklingPointStatus` 枚举值，旧结果缺省为 `null`）与逐点 `Diagnostics`；`BucklingMode` 的带符号 `CriticalAxialForceN`、`CriticalMomentXMxNmm`、`CriticalMomentZMzNmm`、簇 ID 与残差。
- 全扫描无有效正根（所有点为 `InitialUnstable` / `NoPositiveRoot` 等）时，UI 会发布并呈现逐点状态与诊断，同时保持 `ActiveSelection == null` 且三维视口清空，重开核验通过后应保持相同表现。
