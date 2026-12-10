# K2-UI -> 总控 / K2-Core 集成与接线说明

- **提交方**：Antigravity（K2-UI）
- **专用工作树与分支**：`D:/00-Code/Animusphere-Worktrees/Animusphere-k2-ui` · `codex/k2-ui`
- **开工基线**：`35b7a74fd2c9310b53936b38508b0263488be4f5`

## 1. 总控集成接线方式（零额外 UI 改动）

`EditorServiceCollectionExtensions.AddDesktopEditor` 已注册 `K2InternalAnalysisViewModel` 并通过 `sp.GetService<IInternalFsmAnalysisService>()` 可选解析内部服务：

1. 在 `DesktopCompositionRoot.ConfigureServices(IServiceCollection services)` 中保持现有 `IFsmAnalysisService -> LockedFsmAnalysisService` 生产锁不动。
2. 注册 K2-Core 的真实实现：
   ```csharp
   services.AddSingleton<IInternalFsmAnalysisService, /* K2-Core concrete implementation */>();
   ```
3. 无需修改 `Editor/`、`Curves/` 或 `Modes/` 内的任何代码：`K2InternalAnalysisViewModel`、`EditorWorkspaceView`、`CurveWorkspaceViewModel` 与 `Mode3DViewModel` 会自动发现并使用真实 `IInternalFsmAnalysisService`。

## 2. K2-UI 对 `IInternalFsmAnalysisService` 响应契约的核验要求

| 项目 | UI 校验与处理行为 |
|---|---|
| `EvaluateAdmission(AnalysisInput)` | 输入有效时实时调用；返回 `IsAllowed == false` 时展示 `Code`（如 `K2.NotSupported`、`K2.Blocked`）与 `Reason`/`Diagnostics`，点击运行亦直接拒绝且不绑定结果。 |
| `IProgress<AnalysisProgressReport>` | 接收 `Stage`、`FractionComplete`（夹取 `[0, 1]`）、`StatusKey`、`Detail`；迟到或已取消运行的进度自动忽略。 |
| `ExecutionStatus.Completed` | 必须同时满足 `SourceKind == ResultSourceKind.Autonomous`、`Result != null`、`Result.ExecutionStatus == Completed`、`CapabilitySnapshot.CertificationStatus != Failed`、`Points.Count > 0`、长度类型单一，以及非空 `Manifest.InputHash` / `Manifest.MeshHash` 与提交快照完全一致。 |
| `ExecutionStatus.Cancelled` / `OperationCanceledException` | 进入 `Cancelled` 状态，不绑定任何结果，不回退参考数据。 |
| `ExecutionStatus.Failed` | 进入 `Failed` 状态，展示全部 `Diagnostics`（含 `K2.NotSupported`、`K2.Blocked`、认证失败、超时等），不绑定任何结果，不回退参考数据。 |
| 迟到结果保护 | 通过 `IActiveProjectWorkspace.BeginAsyncOperation` + `TryCommitAsyncResult` + `CanonicalInputHash` + `Mesh.ContentHash` + `runId` 五重校核；即使后端忽略取消令牌而在编辑/取消/新运行后返回 `Completed`，也会被丢弃并计数。 |
| 三维模态同源绑定 | `ResolvedEigenpairSceneAdapter` 校验 `BoundMeshHash` 与 `AnalysisResult.Points[OriginalLengthIndex]` 中的 `LengthMm`、`LengthKind`、`EndCondition`、`LongitudinalTerms`、`ModeIndex`、`LoadFactorLambda`、`ClusterId` 及 `RawEigenvector` 逐分量一致。 |

## 3. 安全锁与范围确认

- `IFsmAnalysisService`、`LockedFsmAnalysisService`、Shell 生产锁、`DesktopEditorViewModel.IsSolverExecutionUnlocked => false` 全部保留。
- `src/Animusphere.Desktop/` 内不含任何 `IInternalFsmAnalysisService` 测试替身。
