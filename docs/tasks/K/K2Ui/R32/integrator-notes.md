# K2-R3.2-UI 向 P3 总控交接说明

本分支（`codex/k2-r32-ui`）严格限定于 `K2-R3.2-CONTRACT.md` 规定的 UI 白名单（`src/Animusphere.Desktop/Editor/` 不含 `EditorInputFingerprint.cs`、`src/Animusphere.Desktop/Curves/`、`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/R32/`），未改动 `Contracts/`、`Modes/`、`Workspace/`、`Storage/`、`Bootstrap/` 或 `Shell/`。

## 1. 经签署扫描上限动态同步

- `AnalysisModeEditorViewModel.SignedScanMaxHalfWavelengthMm`、`SignedScanLimitNotice` 和 `ScanRangeBoundaryNotice` 直接读取 `SignatureScanPlanner.MaximumHalfWavelengthMm`（当前为 `10000`）、`SignatureScanPlanner.MaximumInitialPoints`（`60`）、`SignatureScanPlanner.MaximumPoints`（`108`）与 `SignatureScanPlanner.MaximumRefinementPasses`（`5`）。
- 后续若 P3 根据独立验收在 `SignatureScanPlanner` 中正式签署开放更高上限，Editor 的扫描上限说明与范围边界提示将自动同步更新，无需额外修改 UI 硬编码常量（旧文案 `EditorKeys.AnalysisHalfWavelengthMeaning` / `K2R2ScopeSweepLine` / `K2R2ScopeCompactHint` 若随正式开放范围调整，可一并由 P3 同步）。

## 2. `LongWavelengthSignatureTrace` 发布与持久化校验建议（供 P3）

UI 已在展示层（`CurveLongWavelengthProjection` 与 `K2InternalAnalysisViewModel`）对 `SignatureScan.LongWavelength` 执行防御性校验，并建议 P3 在 `InternalFsmPublication`、`SignatureScanPlanner.Matches` 与 `Storage/` 读回校验中保持同等约束：

1. **遗留兼容**：当 `SignatureScan?.LongWavelength == null` 时，`SignatureScanTrace` 与 `CurveExporter.ToJson` 保持原有序列化身份；UI 不渲染 R3.2 长波分区。
2. **极小值结构**：
   - `Interior` 必须具备 `Bracket` 且 `0 <= LowerLengthIndex < Mode.OriginalLengthIndex < UpperLengthIndex < Points.Count`，三处均须为已认证有效正根点，`Mode.OriginalModeNumber` 存在于该点 certified `Modes` 中。
   - `LowerScanBoundary` / `UpperScanBoundary` 必须满足 `Bracket == null`，且 `Mode.OriginalLengthIndex` 严格对应本次请求的首/末点（`0` 或 `Points.Count - 1`）并匹配 `Passes[0]` 端点；端点失败时严禁用邻近有效点替代。
3. **分支跟踪结构**：
   - `SignatureBranchTrack.TrackId` 在同次结果内唯一；`Observations` 按 `OriginalLengthIndex` 严格递增；`OriginalModeNumbers` 中每个模态号均须存在于该长度点的已认证 `Modes` 集合中。
   - `InternalFsmPublication.ComputeResultDigest` 已对 `result.SignatureScan` 参与摘要计算，因此非空 `LongWavelength` 将自动纳入结果摘要；请 P3 在最终集成验收中连同旧工程重开兼容一并复验。

## 3. 三维联动与未分类边界

- UI 未修改 `src/Animusphere.Desktop/Modes/`，所有极值点与分支观测点（含完整根簇内每一个原模态号）均通过 `CurveWorkspaceViewModel.TrySelectByOriginalIndices(originalLengthIndex, originalModeNumber)` -> `ModeSelectionKey` -> `ResolvedEigenpairSceneAdapter` 复用现有三维重建边界。
- 实测中需注意：`ActiveProjectWorkspace.TryResolveEigenpair` 对 `Autonomous` 结果强制核对 `key.ClusterOrBasisId == exactMode.ClusterId.ToString()`，因此 `K2-R3.2-Core` 发布的全部已认证模态应继续保持 1-based `ClusterId >= 1`。
- `ModeClassificationStatus` 在编辑器、曲线与三维视图中全链路保持 `Unclassified`，长波分支行为仅作为 K2-R3.2 技术观测证据展示。
