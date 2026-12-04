# Animusphere · M 可视化与批算

推荐模型 `gpt-6.2-sol`，推理等级 `high`，分支 `codex/m`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为B、F、H、I、K、V。
- 输入 B、F、H、I、K、V。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付曲线、交互式三维模态、可配置并发与进度。
- 只允许修改 src/Animusphere.Desktop/Results、src/Animusphere.Desktop/Batch、tests/Animusphere.Cufsm.Tests/M、docs/tasks/M。其他路径只读。
- 验收要求为绘图采样数值与核心一致，显示真实端部，取消后已完成工况可追踪。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 M（可视化与批算）。先读 AGENTS.md、docs/agents/M.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/m 分支。已有同名分支先核对，不覆盖。前置条件为B、F、H、I、K、V。
用核心采样显示三维与截面。支持选阶、相机、幅值、取消、进度和并行度。检测过期帧及工况结果错配。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
