# K2-R2-UI 致总控集成人的跨目录变更说明

## 1. 现有公共接口与草稿字段核验结论

- `IInternalFsmAnalysisService`、`AnalysisInput.SignatureSweep`、`AnalysisResult` 均无需新增字段。
- `EditorDraftSnapshot`（`src/Animusphere.Desktop/Workspace/EditorDraftSnapshot.cs`）已包含 `HalfWavelengthUnit`、`HalfWavelengthsText`、`LogSweepMinText`、`LogSweepMaxText`、`LogSweepPointCountText`，在无附着 `Autonomous` 结果的工程保存与重开中已实测无损往返（含 `mm` 与 `m` 单位、已生成列表、未应用扫描设置与显式列表）。
- `Editor/`、`Curves/`、`Modes/` 已就绪，合入 `codex/k2-r2-core` 后即可直接消费 R2 的真实 `EvaluateAdmission` 与 2–16 点、`n=3–6`（≤124 DOF）求解结果。

## 2. 发现的 `Workspace` / `Bootstrap` 跨目录缺口（建议总控处理）

### 现象与定位
在 `DesktopCompositionRoot.cs:41-47` 中，`ActiveProjectWorkspace` 注入了 `RestoreReference`：

```csharp
RestoreReference = sp.GetRequiredService<OfficialFrozenReferenceDataPort>().RestoreVerifiedAsync
```

而在 `src/Animusphere.Desktop/Workspace/ActiveProjectWorkspace.cs:554-566` 中：

```csharp
if (RestoreReference is { } restore && loaded.LoadedResult is { } stored)
{
    if (!stored.IsReadOnlyReference)
        return new ProjectTransitionResult(ExecutionStatus.Failed, false, BuildSnapshot(),
            [Diagnostic.Create(WorkspaceDiagnosticCodes.TransitionFailedPreserved, DiagnosticSeverity.Error,
                AnalysisStage.Storage, "Stored result source is outside the supported reference scope.")]);
```

当用户在桌面端运行 K2 内部试算得到 `ResultSourceKind.Autonomous`（`IsReadOnlyReference == false`）结果后执行**保存**，包内会正常写入 `result.json` 与特征向量二进制块（保存成功）；但随后**重开**该 `.animusphere` 文件时，会被上述判断直接拒绝，报错 `"Stored result source is outside the supported reference scope."`，导致保存后的工程无法重开。

### 影响
`docs/agents/K.md` K2-R2 验收要求在最终交付 EXE 中手动输入非 R1 尺寸、运行扫描、查看曲线与三维，并验证**工程重开及旧结果失效**。若未在 `Workspace` / `Bootstrap` 侧处理该分支，用户在跑完 K2 后直接保存再重开会触发上述打开失败。

### 建议总控选定的处理方案（二选一）
1. **方案 A（推荐，保留已算结果或按哈希复核失效）**：在 `ActiveProjectWorkspace.OpenProjectAsync` 中，仅当 `stored.IsReadOnlyReference` 时走 `RestoreReference`；若 `stored.Provenance.SourceKind == ResultSourceKind.Autonomous`，允许加载由 `ProjectPackageReader` 已完成哈希/过期/剥离自宣批准校验的 `loaded.LoadedResult`（`K2InternalAnalysisViewModel` 已具备重开后自动同步 `Completed` / `Stale` 状态与同次运行点表的逻辑，并在 `K2R2UiVerifier` 的 `4c`–`4d` 中验证通过）。
2. **方案 B（若 R2 策略决定工程只存草稿、重开后需重算）**：在 `ActiveProjectWorkspace.OpenProjectAsync` 对 `ResultSourceKind.Autonomous` 丢弃已存结果并给出提示（或在 `SaveProjectAsync` 时不持久化内部试算 `Autonomous` 结果），保证工程本身始终可正常重开并完整恢复 `EditorDraftSnapshot`。

因 `src/Animusphere.Desktop/Workspace/` 与 `Bootstrap/` 不在 K2-R2-UI 白名单内，本分支未改动上述文件，留待总控集成时统一决定。
