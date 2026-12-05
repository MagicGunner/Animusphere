# Animusphere · K 分析编排

等待集成人签署准入并下发新的集成 SHA。G1、GR1 均为受限试验。依赖或证据不足即停止，见[最新分配](../NEXT_TASKS.md)。

推荐模型 `gpt-6.2-astra`，推理等级 `high`，分支 `codex/k`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为D、E、F、已验收的 J、G2 后端准入与 N2 独立复核。
- 输入 D、E、F、已验收的 J、G2 后端准入与 N2 独立复核。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付单工况和曲线、模态还原。
- 只允许修改 src/Animusphere.Cufsm/Analysis、tests/Animusphere.Cufsm.Tests/K、docs/tasks/K。其他路径只读。
- 验收要求为P1 官方例、三端部、重构和取消测试通过，缺根不静默。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 K（分析编排）。先读 AGENTS.md、docs/agents/K.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/k 分支。已有同名分支先核对，不覆盖。前置条件为D、E、F、已验收的 J、G2 后端准入与 N2 独立复核。
分别实现半波长与实长入口。S-S 单项一致、多项对照并集。恢复全空间振型，测试缺根、取消与可重复性。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
