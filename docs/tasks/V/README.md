# Animusphere · 任务 V（三维交互显示技术验证）交付索引

- **任务分支**: `codex/v`（不合并至 `master`）
- **白名单合规**: 仅变更 `experiments/V/` 与 `docs/tasks/V/`，未修改任务 B 文件、根构建配置、CUFSM 核心算法或任何公共接口。
- **数据边界**: 本目录所有三维构件变形均为 **模拟合成数据（`SYNTHETIC_DEMO_DATA_NOT_CUFSM`）**，仅用于显示与性能技术验证。

## 交付清单

| 类别 | 路径 | 说明 |
|---|---|---|
| **技术报告与推荐方案** | [`technical-report.md`](technical-report.md) | Windows x64 实测全量性能表、资源释放结果、ADR03 CPU vs GPU 决策与首版推荐方案、依赖许可清单 |
| **macOS ARM64 测试指南** | [`macos-arm64-verification.md`](macos-arm64-verification.md) | macOS ARM64 `Blocked / 待验证` 项清单、一键执行命令与人工交互复核步骤 |
| **macOS 自动化脚本** | [`experiments/V/scripts/run-macos-arm64.sh`](../../../experiments/V/scripts/run-macos-arm64.sh) | 可在 Apple Silicon Mac 上直接运行的一键构建、测试、性能采集与实机截图脚本 |
| **独立 Avalonia 验证程序** | [`experiments/V/Animusphere.Visualization3D.Prototype.slnx`](../../../experiments/V/Animusphere.Visualization3D.Prototype.slnx) | `.NET 10.0.115` + `Avalonia 11.3.23` 独立原型与 14 项 xUnit 渲染/深度遮挡/近面裁剪/导出测试 |
| **原始性能与 UI 遥测数据** | [`benchmarks/win-x64-benchmark.json`](benchmarks/win-x64-benchmark.json)、[`benchmarks/win-x64-benchmark.csv`](benchmarks/win-x64-benchmark.csv)、[`benchmarks/win-x64-ui-verification.json`](benchmarks/win-x64-ui-verification.json) | Windows 11 x64 Release 实测原始指标 |
| **实机截图与校验清单** | [`screenshots/manifest.tsv`](screenshots/manifest.tsv) 与 `screenshots/01..07-*.png` | 4 张 Avalonia 全窗口截图 + 3 张 1080p 视口导出图（均含 SHA-256） |

## 平台验收摘要

- **Windows x64 (`win-x64`)**: **Passed**（1080p / 10k 三角形 CPU 光栅化 `P95 = 2.99 ms`；100k `P95 = 9.48 ms`；实机 4K 200% DPI 窗口 `2440×1662` 下 10k 端到端 `P95 = 5.54 ms`、100k `P95 = 13.98 ms`；100 次切换零位图与托管内存泄漏）。
- **macOS ARM64 (`osx-arm64`)**: **Blocked / 待验证**（待在 Apple Silicon 实机运行 `bash experiments/V/scripts/run-macos-arm64.sh` 补齐实机证据）。
