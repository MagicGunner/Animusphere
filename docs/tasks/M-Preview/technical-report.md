# Animusphere · M-Preview 三维屈曲模态预览模块技术报告与性能验收

- **任务编号**：`M-Preview`（三维屈曲模态显示前置技术开发，非正式任务 M）
- **分支 / 工作树**：`codex/m-preview` @ `D:/00-Code/Animusphere-m-preview`
- **基点提交**：`725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`
- **报告日期**：2026-12-06
- **SDK 与核心依赖**：`.NET SDK 10.0.115`（运行时 `.NET 10.0.15`）、`Avalonia 12.2.1`（直接继承主仓 `Directory.Packages.props` 锁定版本，未引入任何新三维引擎）
- **平台验收状态**：
  - **Windows x64 (`win-x64`)**：**Passed**
  - **macOS ARM64 (`osx-arm64`)**：**Blocked**（本机无 macOS ARM64 硬件，未实测）

> [!WARNING]
> **数据源边界与非工程求解声明**：
> 1. **冻结基准模态数据（`FROZEN_MATLAB_BENCHMARK_FIXTURE_NOT_ANIMUSPHERE_SOLVER`）**：只读加载主仓冻结的任务 C 官方 MATLAB 基准 `benchmarks/fixtures/official_batchcufsm5/`（`shapes.bin` SHA-256 与 `manifest.json` 一致校验通过），经由任务 F `ModeShapeSampler` 完成三维重构显示；**并非**本程序求解器（G-R/G2）的计算结果。
> 2. **合成测试模态数据（`SYNTHETIC_PREVIEW_DATA_NOT_SOLVER_RESULT`）**：基于任务 D 真实预设薄壁网格（`SectionMeshBuilder`）构造显式标记的合成 DOF 向量，再经由任务 F `ModeShapeSampler` 完成三维重构显示；**严禁冒充真实工程屈曲分析结果**。
> 3. 本模块**零调用** `Animusphere.Cufsm.Numerics`（G-R/G2 求解器），并已通过 `IsolationAndComplianceGuardTests` 自动化静态守卫校验。

---

## 1. 复用策略与架构设计

本轮直接构建了可独立编译、可测试、且未来可平滑迁入 `src/Animusphere.Desktop/Results/` 的三项目解决方案 `experiments/M-Preview/Animusphere.ModePreview3D.slnx`：

1. **直接复用任务 D + 任务 F 核心能力（只读引用 `src/Animusphere.Cufsm`）**：
   - 使用任务 D `SectionMeshBuilder.BuildMesh(...)` 生成真实开口截面（卷边槽钢 `C200×75×20×2.0`、普通槽钢 `U160×60×2.5`、冻结官方 C 截面 custom mesh）与真实闭口截面（标准化 `ST170×170 R40 t=3.0` 大圆角方管、矩形管 `RHS 160×100×3.0 R12`）。
   - 使用任务 F `ModeShapeSampler.SampleMode(ModeSamplingRequest)` 与 `ModeShapeSampler.ReverseLongitudinalDisplay(...)` 执行全自由度局部-整体变换、条带法向三次 Hermite 插值、S-S / C-C / S-C 纵向基函数 $Y_m(\xi)$ 与 $G_m(\xi)$ 多项叠加及未放大三分量位移采样。
   - **英制冻结基准量纲一致性处理**：加载 `official_batchcufsm5`（原单位 `in`）转换至规范内部单位 `mm`（× `25.4`）时，同步将平动特征向量分量 $(U, V, W)$ 乘以 `25.4` 而保持转角斜率 $R$（`rad`）不变，确保 Hermite 项 $w(\eta)$ 与 $b \cdot r$ 严格量纲一致。
   - 新增 `SampledModeRenderAdapter` 将 `SectionMesh` + `SampledModeMesh` 转换为不可变渲染场景 `BucklingRenderScene`，仅用于显示的归一化位移与 `max|u|` 与原始未放大向量完全分离，**绝不修改 `BucklingMode.RawEigenvector`**。
2. **复用并增强任务 V 验证过的 CPU 多核软件渲染管线**：
   - 复用任务 V 的透视/正交相机、视空间近面 Sutherland-Hodgman 裁剪、32 位浮点逐像素 Z-buffer 深度遮挡、32 位逐像素三角形 ID 缓冲拾取、水平 32px 分带无锁并行光栅化、Turbo/Viridis/Coolwarm 逐像素色带查表、`RenderFrameRequestManager` 过期帧取消/丢弃机制、纯 C# `PngWriter` 以及 Avalonia 双缓冲 `WriteableBitmap`。
   - **升级至主仓锁定的 Avalonia `12.2.1`**（适配 `TopLevel.GetTopLevel(this)?.RenderScaling` 与 `PngBitmapEncoderOptions`）。
   - **落实任务 V 报告建议的头号优化项（`SetupTriangles` 分块并行化）**：当三角形数 ≥ 4096 时按处理器核数分块并行执行裁剪、双面光照与投影，再确定性合并写入，经单元测试验证与单线程版本**像素级完全一致（0 像素差异）**，147k 三角形下几何设置阶段提速 **2.26×**（`4.37 ms → 1.93 ms`）。
   - **补齐本轮全部 10 项工程交互与显示特性**：新增 CUFSM 节点 3D 深度测试标记（金黄色端节点 + 亮白站位节点）、条带边界网格 vs 细分采样网格切换、正负模态方向 `+1 / -1` 无损切换（同时翻转有符号分量色带）、构件原点 3D 坐标轴 + 角落坐标轴 Triad、显式视角重置按钮/`R` 快捷键/双击复位。

---

## 2. 本轮 10 项核心功能逐项验收矩阵

| # | 要求功能 | 实现位置 | Windows x64 验收状态与证据 | macOS ARM64 |
|---|---|---|---|---|
| 1 | **开口及闭口薄壁构件三维显示** | `FrozenMatlabFixtureLoader`, `SyntheticPreviewModeFactory`, `SampledModeRenderAdapter` | **Passed**：覆盖冻结官方开口 C 截面、合成开口 C/U 截面、闭口 ST170×170 R40 及 RHS 160×100；闭口接缝连续性单测 + 侧视外壁遮挡 ID 拾取 (`Strip #9, avgX=83.50 mm`) 通过；截图 `01`、`02`、`03`、`04` | **Blocked** |
| 2 | **节点及条带网格显示** | `SampledModeRenderAdapter` (`SectionNodeMarkers`, `StripMeshEdges`, `FineMeshEdges`), `CpuSoftwareRasterizer` | **Passed**：独立开关 CUFSM 节点 3D 标记（覆盖全部 `SectionMesh.Nodes`）、4 种渲染模式（曲面+条带网格 / 曲面+细分网格 / 仅曲面 / 仅线框）；单测 `NodeMarkersOverlayAndWorldAxes_EachContributeVisiblePixels` 通过；截图 `01`–`04` | **Blocked** |
| 3 | **鼠标旋转、平移及缩放** | `Camera3D`, `BucklingModeViewport3D` | **Passed**：左键旋转 Orbit、右键/中键/Shift+左键平移 Pan、滚轮缩放 Zoom、透视/正交切换；单测 `CameraOrbitPanZoomAndResetView_RestoresDefaultEngineeringView` 与 100 次交互压测通过 | **Blocked** |
| 4 | **原始形状和变形形状叠加** | `BucklingRenderScene.UndeformedOverlayEdges`, `CpuSoftwareRasterizer` | **Passed**：基于 `ReferencePositionMm` 深度测试叠加未变形参考线框；单测 + 截图 `01`–`08` 直观可见屈曲偏离 | **Blocked** |
| 5 | **变形放大倍数** | `RenderOptions.DeformationScale`, `PreviewViewModel` | **Passed**：`0.00×–3.00×` 实时缩放，严禁修改底层基准位移；单测 `DeformationMagnification_AltersOutputWithoutMutatingBaseDisplacements` + 对比截图 `06` (`0.45×` vs `2.25×`) 验证 | **Blocked** |
| 6 | **正负模态方向切换** | `RenderOptions.ModeDirectionSign` (`+1`/`-1`), `PreviewViewModel.ToggleModeDirection` | **Passed**：一键切换正向 `+1` / 反向 `-1`，同步翻转变形方向与 `Ux/Uy/Uz` 符号映射而不修改底层向量；单测 `ModeDirectionSignToggle_FlipsDeformationAndOutputWithoutMutatingScene` + 对比截图 `05` 验证 | **Blocked** |
| 7 | **模态变形动画** | `PreviewViewModel.StepAnimation`, `MainWindow` (`DispatcherTimer`), `RenderFrameRequestManager` | **Passed**：谐波 `sin(ωt)` 播放/暂停/调频 (`0.25–2.5 Hz`) + 过期帧取消丢弃；单测 `RenderFrameRequestManagerTests` + 四相位截图 `07` (`sin=0/+1/-0.5/-1`) 验证 | **Blocked** |
| 8 | **位移幅值颜色映射** | `ColorMap`, `CpuSoftwareRasterizer`, `MainWindow` 右侧渐变图例 | **Passed**：逐像素插值查表 `Turbo / Viridis / Coolwarm` 与 `|u| / Ux / Uy / Uz` 分量切换，图例明确标示“无量纲相对振型”；截图 `01`（Turbo）、`02`（Viridis）、`05`（Coolwarm）验证 | **Blocked** |
| 9 | **坐标轴及视角重置** | `CpuSoftwareRasterizer` (`ShowWorldAxes`, `ShowOrientationTriad`), `Camera3D.ResetView`, `BucklingModeViewport3D.ResetView` | **Passed**：左下角 3D 方向轴 Triad + 构件原点深度测试 3D `X/Y/Z` 坐标轴；顶部“重置视角 (R)”按钮 + 双击 + `R` 键复位；UI 验证 `ViewResetVerified=true` + 单测通过 | **Blocked** |
| 10 | **渲染性能测试** | `BenchmarkRunner`, `UiVerificationRunner` | **Passed**：19 组 CPU 渲染基准（2k–307k 三角形、720p–4K）全员 P95 ≤ 33 ms，真实 Avalonia 12 4K 200% HiDPI 端到端 10k/100k 均远优于 33 ms，100 次切换零泄漏 | **Blocked** |

---

## 3. Windows x64 实测性能报告

- **实机环境**：Microsoft Windows 11 (`10.0.26300`), `win-x64`, 20 逻辑处理器 (Intel Core i7-12700), 3840×2160 @ **200% HiDPI (`RenderScaling = 2.00`)**, `.NET 10.0.115` / `.NET 10.0.15`, `Avalonia 12.2.1` Release。
- **原始数据文件**：[`benchmarks/win-x64-benchmark.csv`](benchmarks/win-x64-benchmark.csv)、[`benchmarks/win-x64-benchmark.json`](benchmarks/win-x64-benchmark.json)、[`benchmarks/win-x64-ui-verification.json`](benchmarks/win-x64-ui-verification.json)。

### 3.1 CPU 渲染核心基准矩阵（全部通过 Task D + Task F 真实采样构建）

| 场景名称 | 数据源 | 节点/条带 | 三角形数 | 分辨率 | 场景构建 (ms) | Avg (ms) | **P95 (ms)** | 等效 FPS (P95) | `Setup / Raster` (ms) | ≤ 33 ms |
|---|---|---|---:|---|---:|---:|---:|---:|---:|:---:|
| 冻结官方 C 局部屈曲（节点+条带+叠加+坐标轴） | 冻结基准 | 19 / 18 | **2,880** | 1920×1080 | 54.0* | 2.41 | **2.90** | 345.2 | `0.80 / 1.31` | **PASS** |
| 冻结官方 C 畸变屈曲（细分网格+节点+叠加） | 冻结基准 | 19 / 18 | **4,608** | 1920×1080 | 1.3 | 2.61 | **3.18** | 314.1 | `0.42 / 1.82` | **PASS** |
| 开口卷边槽钢 C200（节点+条带+叠加+坐标轴） | 合成预览 | 25 / 24 | **8,832** | 1920×1080 | 3.3 | 1.52 | **1.86** | 538.5 | `0.10 / 1.24` | **PASS** |
| 闭口矩形管 RHS 160×100（节点+条带+叠加） | 合成预览 | 40 / 40 | **7,680** | 1920×1080 | 2.2 | 1.27 | **1.59** | 626.8 | `0.08 / 1.03` | **PASS** |
| 闭口 ST170 2k 档（节点+条带+叠加+坐标轴） | 合成预览 | 24 / 24 | **3,456** | 1920×1080 | 19.9 | 2.24 | **2.77** | 360.4 | `0.75 / 1.16` | **PASS** |
| 闭口 ST170 10k 档（基准目标） | 合成预览 | 40 / 40 | **15,360** | 1920×1080 | 13.7 | 3.05 | **3.62** | 276.4 | `1.09 / 1.48` | **PASS** |
| 闭口 ST170 30k 档 | 合成预览 | 48 / 48 | **48,384** | 1920×1080 | 8.4 | 4.01 | **4.77** | 209.5 | `1.17 / 2.10` | **PASS** |
| 闭口 ST170 50k 档 | 合成预览 | 56 / 56 | **86,016** | 1920×1080 | 11.0 | 4.52 | **5.46** | 183.2 | `1.12 / 2.51` | **PASS** |
| 闭口 ST170 100k 档（压力目标，**并行 Setup**） | 合成预览 | 64 / 64 | **147,456** | 1920×1080 | 17.6 | 5.92 | **6.50** | 154.0 | **`1.93` / 2.83** | **PASS** |
| 闭口 ST170 100k 档（对照：**单线程 Setup**） | 合成预览 | 64 / 64 | **147,456** | 1920×1080 | 18.0 | 7.68 | **8.06** | 124.1 | **`4.37` / 2.52** | **PASS** |
| 闭口 ST170 100k 档（仅曲面） | 合成预览 | 64 / 64 | **147,456** | 1920×1080 | 20.8 | 4.12 | **4.49** | 222.6 | `1.70 / 2.24` | **PASS** |
| 闭口 ST170 100k 档（交互 0.5× 半分辨率） | 合成预览 | 64 / 64 | **147,456** | 960×540 | 16.4 | 4.46 | **5.38** | 185.9 | `1.70 / 1.99` | **PASS** |
| 闭口 ST170 200k+ 极限评估 | 合成预览 | 80 / 80 | **307,200** | 1920×1080 | 36.3 | 10.57 | **11.29** | 88.6 | `4.64 / 4.24` | **PASS** |
| 闭口 ST170 10k 档（单线程对照） | 合成预览 | 40 / 40 | **15,360** | 1920×1080 | 2.9 | 6.50 | **7.20** | 138.8 | `0.46 / 5.74` | **PASS** |
| 闭口 ST170 10k @ **720p** | 合成预览 | 40 / 40 | **15,360** | 1280×720 | 2.4 | 1.01 | **1.30** | 769.7 | `0.18 / 0.63` | **PASS** |
| 闭口 ST170 10k @ **1440p** | 合成预览 | 40 / 40 | **15,360** | 2560×1440 | 2.4 | 2.54 | **2.90** | 344.5 | `0.22 / 2.10` | **PASS** |
| 闭口 ST170 10k @ **4K Native** | 合成预览 | 40 / 40 | **15,360** | 3840×2160 | 2.7 | 15.20 | **17.76** | 56.3 | `0.82 / 13.90` | **PASS** |
| 闭口 ST170 10k @ **4K + 0.5× 交互降采样** | 合成预览 | 40 / 40 | **15,360** | 1920×1080 | 7.0 | 5.50 | **7.21** | 138.7 | `0.60 / 4.53` | **PASS** |
| 闭口 ST170 147k @ **4K Native（仅曲面）** | 合成预览 | 64 / 64 | **147,456** | 3840×2160 | 35.7 | 25.89 | **30.77** | 32.5 | `5.89 / 19.59` | **PASS** |

> \*首例 54.0 ms 含首次读取解析 `official_batchcufsm5` JSON + `shapes.bin` (608 KB) 及 SHA-256 校验缓存；缓存命中后 Task F 重构与场景适配仅需 **1.3 ms**。
>
> **关键提升**：落实任务 V 建议的 `SetupTriangles` 分块并行优化后，147k 三角形几何设置从 `4.37 ms` 降至 `1.93 ms`（**2.26× 加速**），即便是原生 4K + 147k 三角形压力场景也压降至 **`P95 = 30.77 ms ≤ 33 ms`**（对比任务 V 4K + 100k 单线程 Setup 时的 `49.53 ms` 明显改善）。

### 3.2 真实 Avalonia 12.2.1 桌面端到端帧时与 100 次切换资源稳定性

| 指标 | 实测值（Windows 11 x64, 4K @ 200% DPI） | 结论 |
|---|---|---|
| Avalonia 窗口逻辑尺寸 / 缩放系数 | `1580 × 940` / **`RenderScaling = 2.00`** | 完整覆盖 HiDPI |
| 3D 视口实际物理像素 | **`2440 × 1708`（4.17M 像素 ≈ 2.01× 1080p）** | 高于标准 1080p 负载 |
| 实机 ~15k 三角形端到端 P95（含 `WriteableBitmap` 拷贝） | 光栅化均值 `3.82 ms` + 位图拷贝 `1.67 ms` → **总 P95 = `6.28 ms`** | ~159 FPS 等效，远优于 33 ms |
| 实机 ~147k 三角形端到端 P95（含 `WriteableBitmap` 拷贝） | 光栅化均值 `10.65 ms` + 位图拷贝 `1.66 ms` → **总 P95 = `14.56 ms`** | ~68.7 FPS 等效 |
| 100 次连续跨算例/模态/边界/正负号切换耗时 P95 | **`45.73 ms`**（含实时重新执行 Task D + Task F 全量采样与首帧光栅化） | 切换流畅无卡顿 |
| 100 次切换前后托管堆（GC 后） | `181.41 MB → 144.38 MB`（净变化 `-37.03 MB`） | **无托管内存泄漏** |
| 100 次切换前后进程工作集（GC 后） | `611.45 MB`（峰值 `666.95 MB`）→ `586.54 MB`（净变化 `-24.91 MB`） | 受控平稳 |
| `WriteableBitmap` 生命周期 | 分配 `4`、释放 `2`、结束存活 **`2`**（前后双缓冲复用） | **零位图泄漏** |
| 闭口 ST170 侧视深度遮挡实机 ID 拾取 | `Hit Strip #9 (flat-right/Flat), avgX=83.50 mm (>40mm front wall), Z=0.99617` | **通过** |
| 视角重置程序化验收 | `ViewResetVerified = true` | **通过** |

---

## 4. 实机截图证据清单

完整 SHA-256 校验清单见 [`screenshots/manifest.tsv`](screenshots/manifest.tsv)：

| 文件 | 采集类型 | 分辨率 | 验证重点 |
|---|---|---:|---|
| [`01-ui-frozen-official-c-local.png`](screenshots/01-ui-frozen-official-c-local.png) | Avalonia 12 全窗口 | `3160×1880` | 冻结 MATLAB 官方 C 截面 (`len_020`, `a=95.6 mm`) 经 Task F 重构的局部屈曲、节点标记、条带网格、未变形叠加、Turbo 云图、原点与角落坐标轴及 `143.7 FPS` 遥测 |
| [`02-ui-frozen-official-c-distortional.png`](screenshots/02-ui-frozen-official-c-distortional.png) | Avalonia 12 全窗口 | `3160×1880` | 冻结 MATLAB 官方 C 截面 (`len_048`, `a=674.6 mm`) 畸变屈曲、Viridis 色带、节点与条带网格 |
| [`03-ui-synthetic-st170-closed-local.png`](screenshots/03-ui-synthetic-st170-closed-local.png) | Avalonia 12 全窗口 | `3160×1880` | 合成预览闭口大圆角方管 ST170×170 R40 (C-C 多项 `[1,3,5]`)、节点/条带网格、未变形叠加与顶部琥珀色合成数据警示条 |
| [`04-ui-synthetic-st170-slice-occlusion.png`](screenshots/04-ui-synthetic-st170-slice-occlusion.png) | Avalonia 12 全窗口 | `3160×1880` | ST170 闭口方管纵向切片 (`y/L=0.52`) 端部特写，琥珀色切割轮廓与闭口内外壁 Z-buffer 深度遮挡 |
| [`05-viewport-positive-vs-negative-direction.png`](screenshots/05-viewport-positive-vs-negative-direction.png) | 1080p 视口导出 | `1920×1080` | 正负模态方向切换对比（左 `+1` 正向 vs 右 `-1` 反向，Coolwarm `Ux` 色带 + 原始形状叠加 + 节点） |
| [`06-viewport-scale-and-overlay-comparison.png`](screenshots/06-viewport-scale-and-overlay-comparison.png) | 1080p 视口导出 | `1920×1080` | 变形放大倍数对比（左 `0.45×` vs 右 `2.25×`，开口 C 截面 + 节点 + 未变形线框叠加） |
| [`07-viewport-animation-4phase.png`](screenshots/07-viewport-animation-4phase.png) | 1080p 视口导出 | `1920×1080` | ST170 闭口方管模态变形动画四相位合成（`sin=0.0 / +1.0 / -0.5 / -1.0`） |
| [`08-viewport-st170-100k-stress.png`](screenshots/08-viewport-st170-100k-stress.png) | 1080p 视口导出 | `1920×1080` | 闭口 ST170 压力场景（147,456 三角形）+ 节点/条带网格/未变形叠加/坐标轴导出 |

---

## 5. 单元测试与隔离守卫结果

命令：`dotnet test Animusphere.ModePreview3D.slnx -c Release`（`.NET 10.0.115`），退出码 `0`，**0 警告、0 错误**，**23 / 23 通过**：
- `FrozenFixtureAndTaskFIntegrationTests`（5 项）：验证 `official_batchcufsm5` SHA-256 与 `manifest.json` 严格一致、英制→毫米平移/转角量纲一致性、Task F `ModeShapeSampler` 零篡改采样。
- `OpenAndClosedSceneAdapterTests`（7 项）：覆盖全部开口与闭口薄壁算例、ST170 闭环接缝节点位移连续性、S-C 反向显示映射（`y→L-y, dY→-dY`）与非求解数据源标记。
- `RasterizerFeaturesAndOcclusionTests`（8 项）：闭口 ST170 外壁遮挡内壁 ID 拾取、相机穿透近面裁剪无 NaN、正负模态方向切换无损翻转、变形放大倍数不可变性、节点/未变形叠加/坐标轴像素贡献、并行 vs 单线程 `SetupTriangles` 零像素偏差、相机轨道/平移/缩放与视角重置、PNG 编码合法性。
- `RenderFrameRequestManagerTests`（1 项）：过期请求令牌取消与旧帧丢弃。
- `IsolationAndComplianceGuardTests`（2 项）：程序集反射与源码扫描确认零引用 `Animusphere.Desktop`、零外部 3D 引擎、零调用 `Animusphere.Cufsm.Numerics`（G-R/G2 求解器）。

---

## 6. 依赖与许可证审查

`experiments/M-Preview/` 直接继承仓库根 `Directory.Packages.props`，**未新增任何第三方包、未新增任何三维图形引擎**：
- `Animusphere.Cufsm`（项目引用，仅消费 `Contracts`、`Engineering`、`Geometry`、`Longitudinal`、`Reconstruction`）
- `Avalonia` / `Avalonia.Desktop` / `Avalonia.Themes.Fluent` / `Avalonia.Fonts.Inter`：`12.2.1`（MIT，与主仓 `Animusphere.Desktop` 完全一致）
- `Microsoft.NET.Test.Sdk` `18.12.0`、`xunit` `2.9.3`、`xunit.runner.visualstudio` `4.0.2`（仅测试项目，MIT / Apache-2.0）
