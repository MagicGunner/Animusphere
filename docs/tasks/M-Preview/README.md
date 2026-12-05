# Animusphere · M-Preview（三维屈曲模态显示前置技术开发）

- **任务性质**：独立前置实验任务（**不启动、不替代、不修改正式任务 M 或 K 的启动条件**）
- **独立分支**：`codex/m-preview`
- **独立工作树**：`D:/00-Code/Animusphere-m-preview`
- **基点提交**：`725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`（`docs: close P2 review and assign numerical validation`）
- **允许写入范围**：仅 `experiments/M-Preview/` 与 `docs/tasks/M-Preview/`（主仓库、核心库 `src/Animusphere.Cufsm`、公共契约、桌面生产工程 `src/Animusphere.Desktop`、正式任务 M 目录及其他任务工作树均保持只读未改）
- **平台验证状态**：
  - **Windows x64 (`win-x64`)**：**Passed**（`.NET 10.0.115` Release 0 警告 0 错误、23/23 xUnit 单元测试与隔离守卫通过、19 组 CPU 渲染性能测试全部 ≤ 33 ms、真实 Avalonia 12.2.1 4K 200% HiDPI 桌面运行与 100 次切换压测通过、8 张实机截图验收）
  - **macOS ARM64 (`osx-arm64`)**：**Blocked**（当前开发主机为 Windows x64，无 macOS ARM64 实机，未实测项已明确标 `Blocked` 并提供可直接运行的复测脚本 [`run-macos-arm64.sh`](../../../experiments/M-Preview/scripts/run-macos-arm64.sh)）

---

## 1. 现有任务依赖核验结论（为何仅启动 M-Preview 而非正式 M）

依据 `docs/agents/M.md`、`docs/PROJECT_STATUS.md`、`docs/NEXT_TASKS.md` 与 `docs/07-roadmap.md`，正式任务 **M（可视化与批算）** 明确要求前置依赖 **`B、F、H、I、K、V`** 全部就绪。在基点 `725b1e3` 上逐项核验如下：

| 前置任务 | 当前主线（`master @ 725b1e3`）状态 | 是否满足正式 M 启动条件 | 说明 |
|---|---|---:|---|
| **B** 架构与公共契约 | 已集成（P0/P1/P2） | **满足** | 三项目边界、单位、DOF 映射与重构契约已冻结 |
| **F** 纵向展开与模态采样 | 已集成（P1，`ModeShapeSampler`） | **部分满足** | 本机 74/74 测试通过，但与 C 的正式 MATLAB 对标及跨平台复测仍待收口 |
| **H** 桌面输入 | 已集成 P2 预览版 | **部分满足** | Windows 预览通过，Z/几字预设与 macOS 交互待补 |
| **I** 文件与导出 | **尚未集成到主线** | **不满足** | `src/Animusphere.Desktop` 尚无 `Storage` / `Export` 实现 |
| **K** 分析编排 | **未启动 / Blocked** | **不满足** | 等待 J 通过、G2 正式准入与 N2 独立后端复核后再由集成人发新基线 |
| **V** 三维技术验证 | Windows x64 Passed / macOS ARM64 **Blocked** | **部分满足** | CPU 多核光栅化路线在 Windows 已验证，macOS ARM64 仍 Blocked |

**核验结论**：正式任务 **M (`codex/m`) 当前严禁启动**。因此本轮仅在独立分支 `codex/m-preview` 与工作树 `D:/00-Code/Animusphere-m-preview` 下建立可独立验证、可整体迁移的 **`M-Preview`** 前置组件，**完全保留原任务 M 与 K 的启动门槛与生产代码零污染**。

---

## 2. 交付文档导航

1. [**技术报告与 Windows 性能/截图验收**](technical-report.md)：架构设计、Task V 与 Task F 复用说明、10 项核心功能逐项证据、19 组 CPU 渲染基准数据、真实 Avalonia 12.2.1 HiDPI 100 次切换压测及 8 张实机截图清单。
2. [**后续接入真实 FSM 结果的接口建议与文件清单**](fsm-integration-interface-proposal.md)：面向正式任务 M 与 Codex 审查的接口适配设计、工况防错配机制、分类/验收门禁联动方案与完整新增文件清单。
3. [**macOS ARM64 补测清单（Blocked）**](macos-arm64-verification.md)：在 macOS ARM64 实机补齐跨平台证据的执行步骤。

---

## 3. 快速复现命令（Windows x64）

```powershell
Set-Location D:\00-Code\Animusphere-m-preview\experiments\M-Preview

# 1. 核对锁定 .NET 10.0.115 SDK 并运行 Release 构建与 23 项 xUnit 测试
dotnet --version
dotnet test Animusphere.ModePreview3D.slnx -c Release

# 2. 运行 19 组 CPU 渲染性能测试矩阵（输出 CSV + JSON）
dotnet run --project src/Animusphere.ModePreview3D.App -c Release --no-build -- --benchmark --out D:\00-Code\Animusphere-m-preview\docs\tasks\M-Preview\benchmarks --frames 40

# 3. 运行真实 Avalonia 12 桌面验证（HiDPI 帧时 + 100 次切换压测 + 8 张实机截图）
dotnet run --project src/Animusphere.ModePreview3D.App -c Release --no-build -- --ui-verify --out D:\00-Code\Animusphere-m-preview\docs\tasks\M-Preview\benchmarks --screenshots D:\00-Code\Animusphere-m-preview\docs\tasks\M-Preview\screenshots

# 4. 启动交互式三维屈曲模态预览程序进行手工旋转/平移/缩放/正负方向/动画体验
dotnet run --project src/Animusphere.ModePreview3D.App -c Release --no-build
```
