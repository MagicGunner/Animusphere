# Animusphere · 后续接入真实 FSM 结果的接口建议与文件清单（待 Codex 审查）

本文件面向集成人（任务 B）与 Codex 审查，说明在 **J、G2、N2、K、I 及 macOS 平台验证全部通过**并正式放行 **任务 M (`codex/m`)** 后，如何将本轮 `M-Preview` 独立三维显示组件零摩擦接入真实 `AnalysisResult` / `LengthAnalysisPointResult` / `BucklingMode`。

---

## 1. 现状契约兼容性评估

本轮 `M-Preview` 已直接消费现有 `Animusphere.Cufsm` 公共契约（未修改任何现有公共契约文件），验证了当前契约已满足 95% 以上三维显示需求：

- `SectionMesh`（Task D）：提供不可变 `Nodes`、`Strips`（含 `RegionId`、`RegionKind`、`ThicknessMm`）、`TopologyKind`（Open/ClosedSingleLoop）与 `ContentHash`。
- `BucklingMode`（Task B/K）：提供 `RawEigenvector`（`ReadOnlyMemory<double>`）、`DofMap`、`LoadFactorLambda`、`ModeIndex`、`ClusterId`、`NormalizedResidual` 与 `ModeClassificationResult`。
- `ModeShapeSampler.SampleMode(ModeSamplingRequest, CancellationToken)` 与 `ReverseLongitudinalDisplay(SampledModeMesh)`（Task F）：提供确定性、未放大、渲染器无关的三分量位移网格与解析截面切片。

---

## 2. 建议接口设计与接入方案（面向正式任务 M）

### 2.1 桌面显示层数据适配接口（放于 `src/Animusphere.Desktop/Results/`，不改核心契约）

建议在正式任务 M 启动时，将 `IBucklingModePreviewDataSource` 演进为统一的桌面结果视图提供接口，并内置**工况指纹防错配**与**工程验证门禁透传**：

```csharp
namespace Animusphere.Desktop.Results.Rendering;

/// <summary>
/// 标识当前 3D 视口展示结果的唯一工况指纹，用于检测切换工况/长度/阶次后的过期帧与错配。
/// </summary>
public sealed record ModeVisualizationKey(
    string CaseId,
    string InputHash,
    string MeshHash,
    LengthParameterKind LengthKind,
    double LengthMm,
    EndConditionKind EndCondition,
    int ModeIndex,
    int LongitudinalSegmentsPerHalfWave,
    int TransverseSegmentsPerStrip,
    bool ReverseLongitudinalDisplay);

/// <summary>
/// 统一封装真实 FSM 求解结果（来自 Task K AnalysisResult）的 3D 显示输入，
/// 严禁把未通过工程验收或未分类模态包装为“已认证设计结果”。
/// </summary>
public sealed record VerifiedModeDisplayInput(
    ModeVisualizationKey Key,
    SectionMesh SectionMesh,
    AnalysisResult AnalysisResult,
    LengthAnalysisPointResult PointResult,
    BucklingMode Mode,
    bool ReverseLongitudinalDisplay);

public interface IModeSceneBuilderService
{
    /// <summary>
    /// 在后台线程执行 Task F ModeShapeSampler.SampleMode 并构造不可变 BucklingRenderScene；
    /// 切换工况/阶次时通过 CancellationToken 取消前序采样请求，丢弃过期场景。
    /// </summary>
    Task<BucklingRenderScene> BuildSceneAsync(
        VerifiedModeDisplayInput input,
        CancellationToken cancellationToken);
}
```

### 2.2 接入真实 FSM 结果时的状态映射与安全门禁建议

1. **工况切换防错配（对应 `docs/04-visualization.md`）**：
   - 每次切换 `AnalysisResult`、长度点 `LengthAnalysisPointResult`、模态阶次 `ModeIndex` 或采样密度时，生成新 `ModeVisualizationKey` 并递增 `RenderFrameRequestManager` 版本号。
   - 渲染提交前核对 `scene.Key == activeKey`；若不一致立即丢弃过期采样/帧缓冲并记录 `DroppedFrames`。
   - 必须同步刷新：`LoadFactorLambda`、临界内力 (`CriticalAxialForceN` / `Mx` / `Mz`)、`LengthKind`（严禁混用半波长 $a$ 与构件实长 $L$）、`EndCondition`（含 S-C/C-S 方向）、`ClusterId` 与 `Classification`。
2. **分类与工程验证状态强制可见（对应 `AGENTS.md` 与 `docs/06-validation.md`）**：
   - 当 `Mode.Classification.Status == ModeClassificationStatus.Unclassified`（例如首版 ST170）或 `IsEligibleForDesignCodeInput == false` 时，3D 视口左上角及导出图片元数据必须显式显示“未分类”及 `UnclassifiedReason`。
   - 当 `AnalysisResult.EngineeringAcceptanceStatus != VerificationStatus.Passed` 或 `AlgorithmBenchmarkStatus != VerificationStatus.Passed` 时，顶部状态条必须保持非正式设计提示，严禁渲染绿色“工程通过”徽章。
   - 始终保留 `SampledModeMesh.RelativeModeShapeDisclaimer`（“无量纲相对振型，不得解释为实际位移”）。
3. **半波长与实长视图区分**：
   - `LengthKind == HalfWavelength` 时，坐标轴与标题明确标注“单半波长度 $a$（仅 S-S, $m=[1]$）”，禁用非 S-S 端部切换与 S-C 反向映射。
   - `LengthKind == PhysicalMemberLength` 时，标注构件实长 $L$、真实端部条件（S-S / C-C / S-C）及实际参与纵向项集 `LongitudinalTerms`（支持稀疏跳号）。
4. **重根簇（Cluster）交互提示**：
   - 当 `Mode.ClusterId > 0` 或同一长度点存在重根簇时，在模态选择器中并列标注簇编号与近简并特征值，提示用户单一特征向量仅代表该子空间的一组基方向。

### 2.3 供任务 B / Codex 评估的 2 项可选轻量契约增强（非阻塞）

本轮已证明**不改任何公共契约即可完成全部显示功能**；如集成人（任务 B）后续在正式 P3 阶段愿意做向后兼容的小幅增强，建议考虑：
1. 在 `SampledModeMesh` 上显式增加 `int LongitudinalStationCount` 与 `int TransverseStationCount` 只读属性（目前 `SampledModeRenderAdapter` 通过首条带首个 `xi` 的重复次数无损推算，显式暴露可进一步消除布局约定隐式依赖）。
2. 在 `ModeSamplingRequest` 增加可选的 `double[]? CrossSectionSlicePositionsXi` 实时单切片快速重载接口（仅重算单切片解析顶点而无需重采样整根构件曲面，可使拖动切片滑块实现 100% 精确解析轮廓零延迟更新）。

---

## 3. 正式任务 M 启动后的代码迁移映射建议

待正式任务 M 满足全部前置依赖并获得开工授权后，可将 `experiments/M-Preview/src/Animusphere.ModePreview3D/` 中以下核心渲染与控件文件直接迁入任务 M 白名单目录 `src/Animusphere.Desktop/Results/`（`DataSources/` 中的合成与冻结预览数据加载器仅保留在测试或调试夹具，不进入正式生产求解路径）：

| M-Preview 源路径 | 未来正式任务 M 目标路径 | 迁移说明 |
|---|---|---|
| `Rendering/Camera3D.cs` | `src/Animusphere.Desktop/Results/Rendering/Camera3D.cs` | 直接复用 |
| `Rendering/ColorMap.cs` | `src/Animusphere.Desktop/Results/Rendering/ColorMap.cs` | 直接复用 |
| `Rendering/FrameBuffers.cs` | `src/Animusphere.Desktop/Results/Rendering/FrameBuffers.cs` | 直接复用 |
| `Rendering/RenderOptions.cs` | `src/Animusphere.Desktop/Results/Rendering/RenderOptions.cs` | 直接复用 |
| `Rendering/CpuSoftwareRasterizer.cs` | `src/Animusphere.Desktop/Results/Rendering/CpuSoftwareRasterizer.cs` | 直接复用（含并行 SetupTriangles 与节点/坐标轴渲染） |
| `Rendering/RenderFrameRequestManager.cs` | `src/Animusphere.Desktop/Results/Rendering/RenderFrameRequestManager.cs` | 直接复用 |
| `Rendering/PngWriter.cs` | `src/Animusphere.Desktop/Results/Rendering/PngWriter.cs` | 直接复用 |
| `Scene/BucklingRenderScene.cs` | `src/Animusphere.Desktop/Results/Scene/BucklingRenderScene.cs` | 替换 `Provenance` 为 `ModeVisualizationKey` + `AnalysisResult` 元数据 |
| `Scene/SampledModeRenderAdapter.cs` | `src/Animusphere.Desktop/Results/Scene/SampledModeRenderAdapter.cs` | 直接复用 Task F 适配逻辑 |
| `Controls/BucklingModeViewport3D.cs` | `src/Animusphere.Desktop/Results/Controls/BucklingModeViewport3D.cs` | 直接复用为生产 Results 3D 视口控件 |

---

## 4. 本轮 M-Preview 完整新增文件清单

以下文件全部位于 `codex/m-preview` 分支下的 `experiments/M-Preview/` 与 `docs/tasks/M-Preview/`，**零修改主仓其他任何目录或文件**：

### 4.1 独立解决方案与三维预览核心库 (`experiments/M-Preview/`)
- `experiments/M-Preview/Animusphere.ModePreview3D.slnx`
- `experiments/M-Preview/scripts/run-macos-arm64.sh`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Animusphere.ModePreview3D.csproj`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/packages.lock.json`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Contracts/PreviewDataProvenance.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Scene/BucklingRenderScene.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Scene/SampledModeRenderAdapter.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/Camera3D.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/ColorMap.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/CpuSoftwareRasterizer.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/FrameBuffers.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/PngWriter.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/RenderFrameRequestManager.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Rendering/RenderOptions.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/Controls/BucklingModeViewport3D.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/DataSources/FrozenMatlabFixtureLoader.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/DataSources/SyntheticPreviewModeFactory.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D/DataSources/PreviewDataSourceCatalog.cs`

### 4.2 独立预览桌面壳与性能/UI 自动验证程序
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/Animusphere.ModePreview3D.App.csproj`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/packages.lock.json`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/app.manifest`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/App.axaml`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/App.axaml.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/Program.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/MainWindow.axaml`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/MainWindow.axaml.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/ViewModels/PreviewViewModel.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/Benchmarking/BenchmarkRunner.cs`
- `experiments/M-Preview/src/Animusphere.ModePreview3D.App/Benchmarking/UiVerificationRunner.cs`

### 4.3 xUnit 单元测试与隔离守卫套件
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/Animusphere.ModePreview3D.Tests.csproj`
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/packages.lock.json`
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/FrozenFixtureAndTaskFIntegrationTests.cs`
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/OpenAndClosedSceneAdapterTests.cs`
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/RasterizerFeaturesAndOcclusionTests.cs`
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/RenderFrameRequestManagerTests.cs`
- `experiments/M-Preview/tests/Animusphere.ModePreview3D.Tests/IsolationAndComplianceGuardTests.cs`

### 4.4 文档、性能数据与实机截图证据 (`docs/tasks/M-Preview/`)
- `docs/tasks/M-Preview/README.md`
- `docs/tasks/M-Preview/technical-report.md`
- `docs/tasks/M-Preview/fsm-integration-interface-proposal.md`
- `docs/tasks/M-Preview/macos-arm64-verification.md`
- `docs/tasks/M-Preview/benchmarks/win-x64-benchmark.csv`
- `docs/tasks/M-Preview/benchmarks/win-x64-benchmark.json`
- `docs/tasks/M-Preview/benchmarks/win-x64-ui-verification.json`
- `docs/tasks/M-Preview/screenshots/manifest.tsv`
- `docs/tasks/M-Preview/screenshots/01-ui-frozen-official-c-local.png`
- `docs/tasks/M-Preview/screenshots/02-ui-frozen-official-c-distortional.png`
- `docs/tasks/M-Preview/screenshots/03-ui-synthetic-st170-closed-local.png`
- `docs/tasks/M-Preview/screenshots/04-ui-synthetic-st170-slice-occlusion.png`
- `docs/tasks/M-Preview/screenshots/05-viewport-positive-vs-negative-direction.png`
- `docs/tasks/M-Preview/screenshots/06-viewport-scale-and-overlay-comparison.png`
- `docs/tasks/M-Preview/screenshots/07-viewport-animation-4phase.png`
- `docs/tasks/M-Preview/screenshots/08-viewport-st170-100k-stress.png`
