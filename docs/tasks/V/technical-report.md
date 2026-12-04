# Animusphere · 任务 V 三维交互显示技术验证报告与推荐方案

- **任务编号**: V（三维交互显示技术验证）
- **执行分支**: `codex/v`（基点 `ff9b43e`，基于 `origin/codex/c0`）
- **验证程序目录**: `experiments/V/`（完全独立，未修改根构建、任务 B 契约、CUFSM 核心算法或公共接口）
- **报告日期**: 2026-12-05
- **平台验证状态**:
  - **Windows x64 (`win-x64`)**: **Passed**（已完成 .NET 10.0.115 Release 构建、14 项 xUnit 渲染正确性测试、18 组 CPU 性能矩阵、真实 4K 200% DPI Avalonia 桌面窗口实机运行、100 次连续切换资源稳定性压测与 7 张实机截图验收）
  - **macOS ARM64 (`osx-arm64`)**: **Blocked / 待验证**（当前主机无 macOS ARM64 实机，已提供可直接运行的自动化测试脚本 [`run-macos-arm64.sh`](../../../experiments/V/scripts/run-macos-arm64.sh) 与[操作清单](macos-arm64-verification.md)）

> [!WARNING]
> **模拟数据边界声明**：本验证程序使用的 **C 型钢（C200×75×20×2.0）**、**几字型钢（Hat140×80×30×2.5）** 和 **ST170×170 R40 大圆角方管（t=3.0）** 三维变形均为 **模拟合成数据（`SYNTHETIC_DEMO_DATA_NOT_CUFSM`）**，仅用于检验渲染管线、深度遮挡、交互、导出与性能扩展边界。**合成演示通过不能证明 CUFSM 位移重构数值正确**；数值重构对标仍归属任务 F、K、N。

---

## 1. 执行结论与推荐方案（ADR03 评估）

### 1.1 核心结论

在 **Windows 11 x64（Intel i7-12700 12C/20T、3840×2160 @ 200% DPI、.NET 10.0.115 Release）** 实机测试下，按照 `docs/04-visualization.md` 优先验证的 **“默认 CPU 多核光栅化 + Avalonia 双缓冲 `WriteableBitmap`”** 路线**显著优于首版目标阈值**：

1. **1080p / 1 万三角形（`docs/04-visualization.md` 核心目标：P95 ≤ 33 ms）**：
   - ST170 闭口方管（三维曲面 + 网格线 + 原始未变形叠加）：**Avg 2.46 ms，P95 2.99 ms（333.9 FPS）**，低于 33 ms 目标 **11 倍**。
   - C 型钢 10k：**P95 1.97 ms（506.9 FPS）**；几字型钢 10k：**P95 2.24 ms（445.6 FPS）**。
   - 即使关闭多线程（单核）：1080p / 10k 仍达 **P95 5.75 ms（173.9 FPS）**。
2. **1080p / 10 万三角形（压力试验）与 20 万三角形（极限评估）**：
   - 100k 三角形（曲面 + 网格 + 叠加）：**Avg 8.35 ms，P95 9.48 ms（105.5 FPS）**，远低于 33 ms。
   - 100k 三角形（仅曲面）：**P95 5.72 ms（175.0 FPS）**。
   - 200k 三角形（曲面 + 网格 + 叠加）：**P95 14.98 ms（66.7 FPS）**，依然流畅交互。
3. **真实 Avalonia 4K 200% HiDPI 桌面实机（物理视口 `2440×1662` ≈ 405 万像素，约为 1080p 的 2 倍）**：
   - 10k 三角形端到端（光栅化 + `WriteableBitmap` 锁帧内存拷贝）：**P95 5.54 ms**（其中位图拷贝仅 **1.66 ms**）。
   - 100k 三角形端到端：**P95 13.98 ms**（其中位图拷贝 **1.45 ms**）。
   - **100 次连续切换压测**：托管堆 GC 后由 `93.52 MB` 降至 `78.56 MB`（无托管泄漏），系统句柄 `997 → 998`（+1），存活 `WriteableBitmap` 恒定为 `2`（双缓冲前后帧），**零资源泄漏**。
4. **已测出的性能拐点与扩展上限**：
   - 当**全屏原生 4K（`3840×2160`，829 万像素）与 100k 三角形叠加**时，帧时达到 **Avg 33.06 ms、P95 49.53 ms（20.2 FPS，超过 33 ms 目标）**。
   - 性能剖析明确指出两大瓶颈：① 4K 下 Color(4B)+Depth(4B)+ID(4B) 三缓冲合计 **99.5 MB/帧** 超出 CPU L3 缓存，填充带宽耗时达 `21.88 ms`；② 当前原型中三角形裁剪/投影设置（`SetupTriangles`）为单线程，100k 时占 `10.42 ms`。
   - 开启**仅影响显示的交互半分辨率降采样（0.5×）** 后，4K / 10k 帧时 P95 由 `29.83 ms` 降至 `14.41 ms`；1080p / 100k 降至 `5.47 ms`。

### 1.2 面向任务 M 与首版（v1）的推荐方案

| 阶段 | 推荐方案 | 依据与边界 |
|---|---|---|
| **首版生产默认路线（推荐立即采用）** | **多核水平分带 CPU 软件光栅化 + Avalonia 双缓冲 `WriteableBitmap` + 自适应交互降采样（仅影响显示）** | Windows x64 实测 10k/100k 在 1080p 与 200% HiDPI 窗口下均远优于 33 ms 预算；无额外第三方图形库或驱动兼容风险；100% 确定性 Z-buffer/ID 缓冲易于编写自动化回归测试；完全保留软件渲染基线。 |
| **任务 M 集成优化项（低成本高收益）** | ① 将 `SetupTriangles` 并行化（按块并发设置再合并分带），可将 100k 三角形几何阶段耗时从 ~3–10 ms 压缩至 ~1–2 ms；<br>② 当物理视口 > 300 万像素（如 4K/Retina 全屏）且交互拖动帧时 > 20 ms 时，拖动期间自动启用 0.5× 降采样并在松手后 80 ms 内回绘 100% 全分辨率；<br>③ 保持显示网格采样与求解网格解耦。 | 在不引入任何原生 GPU 互操作复杂度的前提下，使 4K/Retina + 100k 交互同样满足 ≤ 33 ms。 |
| **GPU 路线切换触发条件（暂不实施）** | 仅在满足以下任一条件时启动 GPU 离屏后端（Windows D3D11 / macOS Metal，或经实机验证的 Skia/Veldrid/Silk.NET 封装）：<br>1. **macOS ARM64 实机补测**发现 1080p/Retina 下 10k 三角形即便开启交互降采样仍无法稳定达到 `P95 ≤ 33 ms`；<br>2. 后续扩展至**光伏整架/多构件装配体**，单场景规模突破 **30 万–100 万三角形**，或需要半透明排序、实时阴影、硬件 MSAA 与 PBR 材质。 | 避免首版被 macOS OpenGL 4.1 废弃、跨平台图形上下文差异、原生包体积与驱动崩溃拖累交付；即便未来引入 GPU 后端，也保留本 CPU 光栅化器作为软件回退（符合 `docs/04-visualization.md`）。 |

> [!NOTE]
> **最终双平台放行前提**：虽然 Windows x64 实机验证已全部通过，但依据 `docs/04-visualization.md`“任一平台无可靠交互时，三维交付保持未通过”，**ADR03 的双平台最终冻结仍需在 macOS ARM64 实机执行 `run-macos-arm64.sh` 补齐 `osx-arm64` 证据**。

---

## 2. 实测环境与硬件快照

| 项目 | Windows x64 实测环境 | macOS ARM64 环境 |
|---|---|---|
| 操作系统 | Microsoft Windows 11 专业版（`10.0.26300`, Build `26300`） | **Blocked / 待验证**（本机无硬件） |
| 进程架构 / RID | `X64` / `win-x64` | 目标 `Arm64` / `osx-arm64` |
| CPU | 12th Gen Intel Core i7-12700（12 核 / 20 逻辑处理器） | 待实机记录 |
| 内存 | 32 GB（`33,289,648 KB` 可见物理内存） | 待实机记录 |
| 显卡与显示输出 | NVIDIA GeForce RTX 3060（驱动 `32.0.16.1088`），`3840×2160`，实测 Avalonia `RenderScaling = 2.00` | 待实机记录（预期 Retina `2.00`） |
| .NET SDK / 运行时 | `.NET 10.0.115`（通过 `experiments/V/global.json` 锁定）/ `.NET 10.0.15` | 需 `.NET 10.0.x` ARM64 SDK |
| Avalonia 版本 | `Avalonia 11.3.23`（`Avalonia.Desktop`, `Themes.Fluent`, `Fonts.Inter`） | 同锁定版本（`packages.lock.json`） |

---

## 3. 原型架构与关键技术实现

独立验证解决方案位于 `experiments/V/Animusphere.Visualization3D.Prototype.slnx`，包含桌面验证程序与 xUnit 自动化测试两项目：

1. **模拟薄壁截面与模态数据生成器 (`Models/SyntheticSectionFactory.cs`)**：
   - 严格沿用 `docs/05-contracts.md` 坐标系：截面位于 `(x, z)` 平面（从 `-y` 看向 `+y` 时 `+x` 向右、`+z` 向上），构件纵向沿 `y ∈ [0, L]`。
   - 参数化生成三类典型薄壁截面并显式标记 `IsSyntheticData = true`：
     - **C 型钢**：卷边 C200×75×20×2.0 mm，圆角 `r=4 mm`，`L=3000 mm`（开口截面，区分 Lip / Flange / Corner / Web 区域）。
     - **几字型钢**：Hat140×80×30×2.5 mm，顶宽 60 mm、外翼缘 30 mm、斜腹板与圆角过渡，`L=3000 mm`（开口截面）。
     - **ST170×170 R40 大圆角方管**：按 `docs/05-contracts.md` 外包 170×170 mm、外圆角 `R_out=40 mm`、壁厚 `t=3.0 mm` 偏置得到**中线边长 167 mm、中线圆角 `R_mid=38.5 mm`**，`L=6000 mm`；直段与圆角独立离散，**闭环共享接缝节点 0、无重复边**。
   - 支持精确网格档位：`2,000`、`10,000`（04 文档基准）、`30,000`、`49,920`、`100,000`（04 文档压力）、`200,192` 三角形。
   - 提供局部、畸变/壁板失稳、整体弯曲、整体弯扭 4 种合成形态及 `S-S` / `C-C` / `S-C` 三种纵向包络，基准位移归一化至 `max|u|=1.0` 且严格不可变（放大系数不写回原数据）。
2. **多核 CPU 软件光栅化引擎 (`Rendering/CpuSoftwareRasterizer.cs`)**：
   - **透视与正交投影**：`Camera3D` 支持轨道旋转（Orbit）、平移（Pan）、滚轮缩放（Zoom）、预设视角与双击复位。
   - **视空间近面裁剪**：对跨越 `z_view = -nearPlane` 的三角形与线段执行 Sutherland-Hodgman 裁剪（输出 1–2 个有效裁剪三角形），消除相机贴近或进入闭口方管内部时的反转/溢出伪影。
   - **逐像素 Z-buffer 深度遮挡与 ID 缓冲**：绝不采用面中心排序（Painter's Algorithm）；采用 32 位浮点 Z-buffer（透视投影下 `ndcZ = A + B/d` 在屏幕空间仿射线性，保证逐像素精确深度比较）及 32 位逐像素三角形 ID 缓冲，实现任意提交顺序下的精确遮挡与条带悬停拾取。
   - **无锁水平分带并行光栅化（Horizontal Band Parallelism）**：按 32 像素高度将视口切分为水平条带，先将投影后的三角形与线段按 `[minY, maxY]` 分桶，再由 `Parallel.For` 并发清空并光栅化各自独立的扫描线区间——**零锁竞争、零伪共享、稳态零堆分配**。
   - **双面光照 + 逐像素色带查找**：薄壁内外表面均可见（背面自动翻转法向并轻微压暗 0.84× 以增强立体辨识度）；逐像素插值标量查表 `Turbo / Viridis / Coolwarm`，避免顶点颜色插值发灰。
   - **深度偏移线框、未变形叠加与纵向切片**：线框网格与未变形参考线框均参与深度测试并施加微小深度偏置防 Z-fighting；支持 `y/L` 纵向截面切片并高亮琥珀色切割轮廓。
3. **Avalonia 桌面集成与防过期帧调度 (`Controls/Viewport3DControl.cs`, `Rendering/RenderFrameRequestManager.cs`)**：
   - 双缓冲 `WriteableBitmap`（`Bgra8888`, `Opaque`），按 `VisualRoot.RenderScaling` 动态适配 HiDPI，通过 `Buffer.MemoryCopy` 整块拷贝至原生帧缓冲；尺寸变化或控件卸载时立即 `Dispose` 释放旧位图。
   - `RenderFrameRequestManager` 以单调版本号和 `CancellationTokenSource` 取消过期请求并丢弃陈旧帧。
   - 内置零外部依赖的纯 C# `PngWriter`（支持无头/确定性 1080p 导出）及 Avalonia `RenderTargetBitmap` 全窗口截图导出。

---

## 4. 功能逐项验收矩阵

| 验证项 | 验收标准与测试手段 | Windows x64 状态与实测证据 | macOS ARM64 状态 |
|---|---|---|---|
| **薄壁构件三维曲面和网格** | 覆盖 C 型钢、几字型钢、ST170×170 R40 闭口方管；支持曲面+网格 / 仅曲面 / 仅线框；闭口接缝闭合无重边 | **Passed**：`SyntheticSectionFactoryTests` 全部通过；截图 [`01`](screenshots/01-ui-csection-local-10k.png)、[`02`](screenshots/02-ui-hat-distortional-10k.png)、[`03`](screenshots/03-ui-st170-local-10k.png) 实机确认 | **Blocked / 待验证** |
| **深度遮挡与近面裁剪** | 禁止面中心排序；任意提交顺序下前表面稳定遮挡后表面；ST170 闭口内外壁无穿透；相机近距裁剪无 NaN | **Passed**：`DepthBuffer_OccludesFarTriangleRegardlessOfSubmissionOrder`、`St170ClosedTube_FrontWallOccludesBackWallInSideView`、`NearPlaneClipping_HandlesCameraIntersectingMeshSafely` 均通过；实机 ID 拾取命中 `Strip #36 (avgX=83.50 mm > 40 mm)`；截图 [`04`](screenshots/04-ui-st170-slice-occlusion.png)（含 `近面裁剪 88`）直观验证 | **Blocked / 待验证** |
| **旋转、缩放及平移** | 鼠标左键旋转、右键/中键/Shift+左键平移、滚轮缩放、透视/正交切换、5 组工程视角预设与双击复位 | **Passed**：`Camera3D` + `Viewport3DControl` 完整实现；基准测试与 UI 压测每帧驱动连续 Orbit 正常；`SlicePlaneAndOrthographicProjection_WorkAsExpected` 通过 | **Blocked / 待验证** |
| **原始形状与屈曲模态叠加** | 可开关原始未变形线框叠加，对比屈曲前后几何偏离 | **Passed**：截图 [`01`](screenshots/01-ui-csection-local-10k.png)、[`02`](screenshots/02-ui-hat-distortional-10k.png)、[`04`](screenshots/04-ui-st170-slice-occlusion.png)、[`05`](screenshots/05-viewport-csection-scale-comparison.png)、[`07`](screenshots/07-viewport-st170-100k-stress.png) 清晰展示未变形参考线框 | **Blocked / 待验证** |
| **位移颜色映射与图例** | 支持 Turbo / Viridis / Coolwarm 色带及 `|u|/Ux/Uy/Uz` 分量切换；界面与图例显式注明“相对振型（模拟数据）” | **Passed**：截图 [`01`](screenshots/01-ui-csection-local-10k.png)（Turbo）、[`02`](screenshots/02-ui-hat-distortional-10k.png)（Viridis）、[`06`](screenshots/06-viewport-animation-4phase.png) 及右侧渐变图例均清晰准确 | **Blocked / 待验证** |
| **变形放大系数** | 0.00×–3.00× 实时缩放，严禁修改底层基准位移数组 | **Passed**：`DeformationScale_DoesNotMutateBaseDisplacementsAndAltersRenderOutput` 通过；对比截图 [`05`](screenshots/05-viewport-csection-scale-comparison.png)（0.4× vs 2.5×）验证 | **Blocked / 待验证** |
| **屈曲动画与防过期帧** | 谐波 `sin(ωt)` 往复振动、播放/暂停、调频；取消旧请求并丢弃过期帧 | **Passed**：`RenderFrameRequestManagerTests` 通过；四相位合成导出 [`06`](screenshots/06-viewport-animation-4phase.png)（`sin=0/+1/-0.5/-1`）验证 | **Blocked / 待验证** |
| **截图及图片导出** | 1080p 视口导出（纯 C# PNG）与完整 Avalonia 界面截图导出，PNG 头与校验和合法 | **Passed**：`PngWriter_ProducesValidPngWithExpectedHeaderAndDimensions` 通过；7 张实机 PNG 已入库并登记 [`manifest.tsv`](screenshots/manifest.tsv) | **Blocked / 待验证** |
| **多网格规模与 DPI 性能、资源释放** | 覆盖 2k–200k 三角形、720p–4K DPI、100 次切换内存与位图释放 | **Passed**（详见第 5 节实测表，原始数据见 [`win-x64-benchmark.json`](benchmarks/win-x64-benchmark.json) 与 [`win-x64-ui-verification.json`](benchmarks/win-x64-ui-verification.json)） | **Blocked / 待验证** |

---

## 5. Windows x64 实测性能与资源稳定性数据

### 5.1 CPU 光栅化核心基准矩阵（Release，40/25 帧连续交互旋转 + 动画采样）

数据来源：[`docs/tasks/V/benchmarks/win-x64-benchmark.json`](benchmarks/win-x64-benchmark.json) / [`.csv`](benchmarks/win-x64-benchmark.csv)。

#### (A) 1080p（`1920×1080`）不同网格规模扩展性（ST170 闭口方管，曲面 + 网格线 + 未变形叠加）

| 网格规模（三角形） | 渲染分辨率 | Avg (ms) | P50 (ms) | **P95 (ms)** | P99 (ms) | 等效 FPS (P95) | 分阶段均值 (ms) `Transform / Setup / Raster / Overlay` | 峰值工作集 (MB) | ≤ 33 ms 达标 |
|---:|---|---:|---:|---:|---:|---:|---|---:|:---:|
| **2,000** | 1920×1080 | 2.20 | 2.15 | **2.74** | 3.29 | 365.2 | `0.09 / 0.71 / 1.26 / 0.14` | 57.95 | **PASS** |
| **10,000（基准目标）** | 1920×1080 | 2.46 | 2.41 | **2.99** | 4.47 | 333.9 | `0.21 / 0.39 / 1.58 / 0.28` | 61.61 | **PASS** |
| **30,000** | 1920×1080 | 3.70 | 3.55 | **4.42** | 7.06 | 226.3 | `0.29 / 0.96 / 1.86 / 0.60` | 72.26 | **PASS** |
| **49,920** | 1920×1080 | 5.05 | 5.02 | **5.52** | 6.60 | 181.3 | `0.30 / 1.56 / 2.26 / 0.93` | 84.36 | **PASS** |
| **100,000（压力目标）** | 1920×1080 | 8.35 | 8.00 | **9.48** | 10.70 | 105.5 | `0.29 / 3.23 / 3.14 / 1.70` | 109.01 | **PASS** |
| **200,192（极限评估）** | 1920×1080 | 14.50 | 14.38 | **14.98** | 15.75 | 66.7 | `0.23 / 6.14 / 4.65 / 3.48` | 144.06 | **PASS** |

#### (B) 截面类型、渲染模式、投影与多核并行对比（`1920×1080`）

| 测试场景 | 三角形数 | 渲染分辨率 | Avg (ms) | **P95 (ms)** | 等效 FPS (P95) | 说明 |
|---|---:|---|---:|---:|---:|---|
| C 型钢 10k（曲面+网格+叠加） | 10,000 | 1920×1080 | 1.67 | **1.97** | 506.9 | 开口薄壁局部屈曲 |
| 几字型钢 10k（曲面+网格+叠加） | 10,000 | 1920×1080 | 1.69 | **2.24** | 445.6 | 开口薄壁畸变屈曲 |
| ST170 10k（仅曲面，无网格线） | 10,000 | 1920×1080 | 1.25 | **1.56** | 641.1 | 线框与叠加额外开销约 `1.2 ms` |
| ST170 10k（正交投影） | 10,000 | 1920×1080 | 1.48 | **1.74** | 575.6 | 与透视投影性能接近 |
| ST170 10k（**单线程**对照） | 10,000 | 1920×1080 | 5.32 | **5.75** | 173.9 | 水平分带并行带来 **~2.2×–3.0×** 实测加速（Raster `4.74 → 1.58 ms`） |
| ST170 100k（仅曲面） | 100,000 | 1920×1080 | 5.26 | **5.72** | 175.0 | 10 万面纯曲面超 170 FPS |
| ST170 100k（0.5× 交互降采样） | 100,000 | 960×540 | 5.03 | **5.47** | 182.9 | 此时瓶颈转为单线程 `SetupMs (3.10 ms)` |

#### (C) 分辨率与 HiDPI 扩展测试（ST170 闭口方管）

| 分辨率 / DPI 档位 | 三角形数 | 实际光栅像素 | Avg (ms) | **P95 (ms)** | 等效 FPS (P95) | `Setup / Raster` (ms) | ≤ 33 ms 达标 |
|---|---:|---|---:|---:|---:|---|:---:|
| **720p** (`1280×720`) | 10,000 | 0.92 M | 1.20 | **1.38** | 725.4 | `0.31 / 0.65` | **PASS** |
| **1080p** (`1920×1080`) | 10,000 | 2.07 M | 2.46 | **2.99** | 333.9 | `0.39 / 1.58` | **PASS** |
| **1440p** (`2560×1440`) | 10,000 | 3.69 M | 2.91 | **3.20** | 312.7 | `0.32 / 2.33` | **PASS** |
| **4K HiDPI** (`3840×2160`) | 10,000 | 8.29 M | 16.81 | **29.83** | 33.5 | `0.72 / 14.78` | **PASS（逼近阈值）** |
| **4K HiDPI + 0.5× 降采样** | 10,000 | 2.07 M | 9.37 | **14.41** | 69.4 | `0.98 / 7.05` | **PASS** |
| **4K HiDPI + 100k（仅曲面）** | 100,000 | 8.29 M | 33.06 | **49.53** | 20.2 | `10.42 / 21.88` | **FAIL（超出 33 ms）** |

### 5.2 真实 Avalonia 桌面窗口、位图拷贝与 100 次切换资源稳定性实测

数据来源：[`docs/tasks/V/benchmarks/win-x64-ui-verification.json`](benchmarks/win-x64-ui-verification.json)。

| 指标 | 实测值（Windows 11 x64, 4K @ 200% DPI） | 评估结论 |
|---|---|---|
| Avalonia 窗口逻辑尺寸 / 缩放系数 | `1560 × 920` / **`RenderScaling = 2.00`** | 完整覆盖高分屏 HiDPI 场景 |
| 3D 视口物理像素 | **`2440 × 1662`（4.05M 像素 ≈ 1.96× 1080p）** | 高于标准 1080p 负载 |
| 实机 10k 端到端帧时（含位图拷贝） | 光栅化 `3.38 ms` + `WriteableBitmap` 拷贝 `1.66 ms` → **总 P95 = `5.54 ms`** | 远优于 33 ms（~180 FPS 等效） |
| 实机 100k 端到端帧时（含位图拷贝） | 光栅化 `11.36 ms` + `WriteableBitmap` 拷贝 `1.45 ms` → **总 P95 = `13.98 ms`** | 200% HiDPI 下 10 万面仍达 ~71 FPS |
| 100 次连续切换单次耗时 P95（含重建网格与重绘） | **`31.70 ms`**（覆盖 3 截面 × 4 模态 × 3 边界 × 2k–30k 网格） | 切换工况即时响应，无 UI 冻结 |
| 100 次切换前后托管堆（GC 后） | `93.52 MB` → **`78.56 MB`**（净变化 `-14.96 MB`） | **无托管内存泄漏** |
| 100 次切换前后进程工作集（Peak / GC 后） | 初始 `361.42 MB` / 峰值 `435.98 MB` / GC 后 `421.02 MB` | 受控平稳（含 .NET/Skia 预留页） |
| 100 次切换前后 OS 句柄数 | `997` → **`998`**（+1） | **无 GDI/OS 句柄泄漏** |
| `WriteableBitmap` 生命周期 | 运行期间分配 `2` 个，结束存活 `2` 个（前后双缓冲复用） | **无位图对象泄漏** |
| 闭口 ST170 深度遮挡实机 ID 拾取 | `Hit Strip #36 (右板直段), avgX=83.50 mm (>40mm front wall), Z=0.99619` | **通过** |

---

## 6. 实机截图证据清单

所有截图均由真实 Windows 11 x64 桌面运行生成并通过人工目视复核，完整 SHA-256 清单见 [`docs/tasks/V/screenshots/manifest.tsv`](screenshots/manifest.tsv)：

| 文件 | 采集类型 | 分辨率 | 验证重点 |
|---|---|---:|---|
| [`01-ui-csection-local-10k.png`](screenshots/01-ui-csection-local-10k.png) | Avalonia 全窗口 | `3120×1840` | C 型钢模拟局部屈曲（10k）、Turbo 云图、网格线、原始未变形叠加、图例、模拟数据警告条与实时性能 HUD（`145.6 FPS, P95 7.11 ms`） |
| [`02-ui-hat-distortional-10k.png`](screenshots/02-ui-hat-distortional-10k.png) | Avalonia 全窗口 | `3120×1840` | 几字型钢模拟畸变屈曲（10k, S-C 边界包络）、Viridis 色带、原始未变形叠加 |
| [`03-ui-st170-local-10k.png`](screenshots/03-ui-st170-local-10k.png) | Avalonia 全窗口 | `3120×1840` | ST170×170 R40 闭口大圆角方管模拟局部屈曲（10k），闭口外壁圆角平滑着色与交替屈曲半波 |
| [`04-ui-st170-slice-occlusion.png`](screenshots/04-ui-st170-slice-occlusion.png) | Avalonia 全窗口 | `3120×1840` | ST170 纵向截面切片（`y/L=0.52`）端部特写，琥珀色切割轮廓、近面裁剪（88 个三角形）、闭口内外壁 Z-buffer 精确遮挡 |
| [`05-viewport-csection-scale-comparison.png`](screenshots/05-viewport-csection-scale-comparison.png) | 1080p 视口导出 | `1920×1080` | 变形放大系数对比（左 `0.4×` vs 右 `2.5×`，叠加未变形线框） |
| [`06-viewport-animation-4phase.png`](screenshots/06-viewport-animation-4phase.png) | 1080p 视口导出 | `1920×1080` | 屈曲谐波动画四相位合成（`sin=0 / +1.0 / -0.5 / -1.0`） |
| [`07-viewport-st170-100k-stress.png`](screenshots/07-viewport-st170-100k-stress.png) | 1080p 视口导出 | `1920×1080` | ST170 100,000 三角形压力场景 + 未变形参考线框叠加导出 |

---

## 7. 性能瓶颈分析与扩展限制评估

1. **像素填充带宽限制（HiDPI / 4K 拐点）**：
   - 本引擎每像素占用 12 字节（`BGRA 4B + Depth 4B + ID 4B`）。1080p（2.07M 像素）总缓冲仅 `24.9 MB`，恰好可大部分驻留现代桌面 CPU L3 缓存（i7-12700 L3 为 25 MB），因此 1080p 光栅化极快（`1.58 ms`）。
   - 升至原生 4K（8.29M 像素）时，缓冲膨胀至 `99.5 MB`，彻底溢出 L3 缓存触发主存读写，`RasterMs` 从 `1.58 ms` 跃升至 `14.78–21.88 ms`。
   - **缓解措施**：在交互拖动期间开启 0.5× 渲染分辨率（4K → 1080p，仅影响显示，不影响任何物理坐标或导出分辨率），可立即重新落回 L3 缓存甜蜜点。
2. **几何设置单线程限制（>100k 三角形）**：
   - 100k 三角形时 `SetupMs` 占 `3.23 ms`（1080p）至 `10.42 ms`（4K），200k 时占 `6.14 ms`，因目前 `SetupTriangles` 与分带分桶为单线程循环。若任务 M 将其改为分块并行设置，预计 100k–200k 三角形的几何吞吐量还可再提升 3–5 倍。
3. **不支持原生抗锯齿（MSAA）与复杂着色**：
   - CPU 光栅化采用 1× 每像素采样，细密网格线在远景下存在一定走样；首版结构工程模态查看完全可接受（必要时对高密网格自动稀疏线框步长或切换“仅曲面”模式）。若未来引入半透明构件、环境光遮蔽、实时阴影或 >30 万面整架模型，应切换至 GPU 离屏后端。
4. **GPU 备选路线简评（留作未来升级参考）**：
   - **Avalonia `OpenGlControlBase`**：在 Windows（ANGLE→D3D11）与 Linux 可用，但 **macOS 已正式废弃 OpenGL（仅停留在 4.1 且存在驱动维护风险）**，不建议作为长期首选。
   - **原生 D3D11（Windows）+ Metal（macOS）或 Silk.NET / Veldrid 抽象层**：性能上限极高（百万面 4K 60 FPS），但需处理双平台原生上下文互操作、纹理回读/共享表面、资源释放与原生分发包审计，工程复杂度显著高于当前 CPU 方案。

---

## 8. 依赖包与许可证审查清单

通过 `dotnet list package --include-transitive` 从锁定文件 `experiments/V/src/Animusphere.Visualization3D.Prototype/packages.lock.json` 核对：

| 包名 | 锁定版本 | 依赖类型 | 许可证 | 商用许可与跨平台说明 |
|---|---|---|---|---|
| `Avalonia` / `Avalonia.Desktop` / `Themes.Fluent` / `Fonts.Inter` | `11.3.23` | 直接依赖 | **MIT** | 允许商用；内置 `Win32`、`Native(macOS)`、`X11/FreeDesktop` 后端 |
| `SkiaSharp` & `SkiaSharp.NativeAssets.{Win32,macOS,Linux}` | `2.88.9` | 传递依赖（Avalonia） | **MIT** | 允许商用；含 `win-x64` / `osx-arm64` / `linux-x64` 原生库 |
| `HarfBuzzSharp` & `NativeAssets.*` | `8.3.1.1` | 传递依赖（Avalonia） | **MIT** | 允许商用；字体排版引擎 |
| `Avalonia.Angle.Windows.Natives` | `2.1.25547.20250602` | 传递依赖（Windows） | **BSD-3-Clause** | 允许商用；Windows 图形呈现支持 |
| `MicroCom.Runtime` / `Tmds.DBus.Protocol` | `0.11.0` / `0.21.3` | 传递依赖（Avalonia） | **MIT** | 允许商用 |
| `xunit` / `xunit.runner.visualstudio` / `Microsoft.NET.Test.Sdk` | `2.9.3` / `3.0.2` / `17.13.0` | 仅测试项目 | **Apache-2.0 / MIT** | 仅用于测试，不随应用分发 |

> **关键优势**：CPU 三维渲染验证程序**未引入任何额外的第三方 3D 引擎、原生图形绑定或商业组件**，PNG 导出亦采用标准库 `System.IO.Compression.ZLibStream` 自实现，许可证审计负担为零。

---

## 9. 复现命令汇总

```powershell
# 1. 进入独立试验目录（自动激活 global.json 锁定的 .NET 10.0.115 SDK）
Set-Location D:\00-Code\Animusphere-v\experiments\V

# 2. 核对 SDK 版本并运行 Release 构建与 14 项 xUnit 渲染/遮挡单元测试
dotnet --version
dotnet test Animusphere.Visualization3D.Prototype.slnx -c Release

# 3. 运行 18 组 CPU 性能基准测试
dotnet run --project src\Animusphere.Visualization3D.Prototype -c Release --no-build -- --benchmark --out D:\00-Code\Animusphere-v\docs\tasks\V\benchmarks --frames 40

# 4. 运行实机 Avalonia UI 验证（4K HiDPI 帧时 + 100 次切换压测 + 7 张截图导出）
dotnet run --project src\Animusphere.Visualization3D.Prototype -c Release --no-build -- --ui-verify --out D:\00-Code\Animusphere-v\docs\tasks\V\benchmarks --screenshots D:\00-Code\Animusphere-v\docs\tasks\V\screenshots

# 5. 启动交互式桌面验证程序进行手工旋转/缩放/平移/动画体验
dotnet run --project src\Animusphere.Visualization3D.Prototype -c Release --no-build
```
