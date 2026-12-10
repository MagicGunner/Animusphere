# Animusphere · 结构工程软件路线图与 CUFSM 首版规划

[阶段路线](docs/07-roadmap.md) · [第一阶段需求](docs/01-requirements.md) · [P3 准入决策](docs/adr/ADR-0010-p3.md) · [当前任务](docs/NEXT_TASKS.md)。当前目标为可独立运行的 Windows x64 弹性屈曲分析软件，按 [V1.0 交付范围与共享契约](docs/V1-DELIVERY.md)推进通用截面、实际构件边界、正常桌面流程和批量导出。

[Alpha 2 Windows x64 内部试用](docs/reviews/alpha2/PRODUCT-TRIAL.md)已交付。自主 FSM 和公开主轴入口仍锁定。[项目状态](docs/PROJECT_STATUS.md)记录独立验收与工程状态。Windows x64 是当前唯一主交付平台。macOS ARM64 桌面与 Linux x64 无界面核心保留为后续独立计划。

根解决方案为 Animusphere.slnx。换机与进度见[协作指南](docs/handoff.md)。

## 阅读与执行

- [仓库规则](AGENTS.md)
- [项目需求](docs/01-requirements.md)
- [总体架构与决策](docs/02-architecture.md)
- [CUFSM 源码与算法移植](docs/03-port.md)
- [三维模态重构与显示技术验证](docs/04-visualization.md)
- [工程数据模型与接口契约](docs/05-contracts.md)
- [MATLAB 对标与工程验收](docs/06-validation.md)
- [阶段交付、任务清单和依赖](docs/07-roadmap.md)
- [待核验事项、风险和许可证](docs/08-risks.md)
- [17 份独立任务书及首批可复制指令](docs/agents/README.md)
- [原始 CUFSM 许可证与版权](reference/licenses/CUFSM-MIT.txt)

## 关键验收边界

先复现官方 MATLAB 原例，再对标 ST170 标准化工况。纯弯 861 组、轴压 27 组、三档压弯各 27 组，共 969 组。实际工程内力与图纸另建验收集。算法对标、离散收敛、工程验收和模态分类分别记录。

已验证构建与契约。MATLAB 已完成冻结矩阵分层对标，端到端组装、求解和工程验收待办。未完成工程验证不得作为正式工程设计功能。ST170 可在分类未验证时发布其余通过项，明确标记“未分类”。

## 协作基点

Git 中版本化的文档是实施依据。[规划页](https://chatgpt.com/space/page_01365a2507608191ac15708dc202a351)保留讨论与评审摘要。实施中的决策变更先记录 ADR 再同步摘要。E、H 已阶段集成，G1、GR1 仅供实验，正式求解未通过。按状态页启动后续任务。
