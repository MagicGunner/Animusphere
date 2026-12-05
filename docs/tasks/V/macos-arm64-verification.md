# Animusphere · Task V macOS ARM64 待验证项与实机测试指南

集成补记见[状态页](../../PROJECT_STATUS.md)。MAC-01 的构建与 14 项测试已在原生 ARM64 CI 通过。下表保留原始交付记录，目标实机复验与交互性能仍待补。


> [!IMPORTANT]
> 当前任务 V 执行主机为 **Windows 11 Pro (`win-x64`, Build 26300)**，本机无可用的 Apple Silicon (`macOS ARM64`) 实机硬件。按照 `AGENTS.md`、`docs/04-visualization.md` 和 `docs/agents/V.md` 的验收纪律，**所有 macOS ARM64 实机运行、Retina HiDPI、交互与性能项目均如实标记为 `Blocked / 待验证`**，不得以 Windows 结果外推或标记为双平台通过。

---

## 1. macOS ARM64 待验证清单（Blocked）

| 编号 | 验证项 | 当前状态 | 说明与放行条件 |
|---|---|---|---|
| MAC-01 | `.NET 10.x` SDK 还原、Release 构建与 xUnit 14 项单元测试（`osx-arm64` 进程架构） | **Blocked / 待验证** | 需在原生 Apple Silicon (`uname -m == arm64`) 运行，确认非 Rosetta x64 |
| MAC-02 | Avalonia 桌面窗口启动、中文字体回退（`PingFang SC`）与 Fluent Dark 主题排版 | **Blocked / 待验证** | 检查侧边栏、图例、模拟数据警告条与状态栏无裁切或乱码 |
| MAC-03 | Apple Retina 2× 缩放（`WindowRenderScaling`）与 `WriteableBitmap` 拷贝耗时 | **Blocked / 待验证** | 记录实机物理分辨率、DPI 缩放系数、位图拷贝耗时与帧时 P95 |
| MAC-04 | 1080p / 1 万三角形与 10 万三角形 CPU 光栅化性能（`osx-arm64-benchmark.json`） | **Blocked / 待验证** | 核验 1080p / 10k 三角形交互帧时 P95 ≤ 33 ms，评估 4K/Retina 表现 |
| MAC-05 | 触控板/鼠标交互：左键旋转、右键或 `Shift+左键` 平移、滚轮/双指缩放、双击复位、ID 拾取 | **Blocked / 待验证** | 验证 macOS 触控板双指滚动方向/灵敏度与 `Shift+左键` 平移体验 |
| MAC-06 | 100 次截面/模态/网格连续切换后的内存、句柄与 `WriteableBitmap` 释放 | **Blocked / 待验证** | 确认 `ActiveBitmapsAtEnd == 2`，无原生位图/内存持续增长 |
| MAC-07 | 1080p 视口导出与全窗口 PNG 截图导出及原生保存对话框（`StorageProvider`） | **Blocked / 待验证** | 核验 `osx-arm64` 截图与 `manifest.tsv` SHA-256 完整 |

---

## 2. 在 macOS ARM64 上直接运行的测试方法

### 2.1 前置环境要求

1. **硬件与系统**：Apple Silicon Mac（M1/M2/M3/M4，`uname -m` 输出 `arm64`），macOS 13+（具体支持边界以 .NET 10 与 Avalonia 11.3.23 实测为准）。
2. **.NET 10 SDK（ARM64 原生版）**：安装 `.NET 10.0.x` ARM64 SDK（`experiments/V/global.json` 锁定 `10.0.115` 并允许 `latestFeature` 前滚至任意 `10.0.x`，防止漂移到 `.NET 11`）。

检查命令：

```bash
uname -m
dotnet --list-sdks
```

### 2.2 一键执行完整自动化验证（推荐）

在仓库根目录检出 `codex/v` 分支并直接执行已提供的测试脚本：

```bash
git fetch origin codex/v
git checkout codex/v
bash experiments/V/scripts/run-macos-arm64.sh
```

脚本将依次自动完成：

1. 记录 macOS 版本、芯片型号、逻辑核心数、内存、显示器/Retina 信息与 `.NET 10` 版本至 `docs/tasks/V/benchmarks/osx-arm64-environment.txt`；
2. 以 `Release` 模式构建 `Animusphere.Visualization3D.Prototype.slnx` 并运行全部 14 项 xUnit 单元测试；
3. 运行全套 18 组 CPU 三维光栅化基准测试（2k–200k 三角形、720p–4K、多核/单核、半分辨率 LOD），输出：
   - `docs/tasks/V/benchmarks/osx-arm64-benchmark.json`
   - `docs/tasks/V/benchmarks/osx-arm64-benchmark.csv`
4. 启动真实 Avalonia macOS 桌面窗口，自动采集 7 张界面与视口截图、验证闭口方管深度遮挡拾取、实测 Retina `WriteableBitmap` 帧时并执行 100 次场景连续切换压测，输出：
   - `docs/tasks/V/benchmarks/osx-arm64-ui-verification.json`
   - `docs/tasks/V/screenshots-osx-arm64/*.png` 及 `manifest.tsv`

### 2.3 手工交互复核步骤

自动化脚本运行完成后，可启动交互式桌面程序进行人工手感与视觉复核：

```bash
cd experiments/V
dotnet run --project src/Animusphere.Visualization3D.Prototype -c Release --no-build
```

手工核对项：

1. 切换 **C 型钢**、**几字型钢**、**ST170×170 R40 大圆角方管**，确认顶部始终可见 `⚠ 模拟合成数据` 警告标识；
2. 测试 **左键旋转**、**`Shift+左键`（或右键/中键）平移**、**双指/滚轮缩放**、**双击复位**，检查无卡顿或视角翻转异常；
3. 开启 **纵向截面切片 (`y/L = 0.52`)** 并点击 **端部特写**，旋转观察 ST170 闭口方管内外壁深度遮挡，确认背面无穿透；
4. 拖动 **变形放大系数**（`0.00×`–`3.00×`）、切换 **色带/位移分量**、开启 **原始未变形叠加**，并点击 **播放屈曲动画** 观察连续谐波振动与底栏帧率/P95；
5. 点击 **导出 1080p 视口** 与 **导出完整界面 PNG**，确认 macOS 原生文件保存对话框与输出 PNG 图像正常；
6. 若 Retina 窗口在 100k 三角形全分辨率下帧时偏高，勾选 **交互半分辨率降采样 (0.5×)** 对比流畅度差异。

### 2.4 实机验证后结果回填

在 macOS ARM64 完成测试后，将生成的 `docs/tasks/V/benchmarks/osx-arm64-*` 与 `docs/tasks/V/screenshots-osx-arm64/` 提交至 `codex/v`（或任务 V 补测分支），并在 `docs/tasks/V/technical-report.md` 中更新 macOS ARM64 实测表与最终双平台放行结论。

---

## 3. macOS ARM64 预期关注点与跨平台兼容性说明

1. **像素格式与端序**：`FrameBuffers` 使用小端 `BGRA8888` (`PixelFormat.Bgra8888`, `AlphaFormat.Opaque`)，Apple Silicon (`arm64`) 与 Windows (`x64`) 同为 Little-Endian，无需字节序转换；`Avalonia.Native` + `SkiaSharp.NativeAssets.macOS` 已随 `Avalonia.Desktop 11.3.23` 完整包含在包锁中。
2. **Retina HiDPI 像素量**：MacBook Pro / 5K Studio Display 的 `RenderScaling` 通常为 `2.0`，与本次 Windows 4K 200% DPI 实测（视口物理像素 `2440×1662`）像素量接近。Apple Silicon 统一内存的高带宽预期对大分辨率 framebuffer 拷贝有利，但最终结论必须以实机 JSON 数据为准。
3. **无原生 GPU 绑定风险**：CPU 方案不调用 Direct3D、Vulkan 或已废弃的 macOS OpenGL，完全规避 macOS OpenGL 4.1 限制及 Metal 互操作开发成本。
4. **触控板交互兼容**：`Viewport3DControl` 已同时支持右键、中键及 **`Shift + 左键`** 平移，便于无三键鼠标的 MacBook 触控板操作。
