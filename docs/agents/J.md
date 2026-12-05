# Animusphere · J 单元和组装

P2 已通过形心几何轴加载及直接节点应力的前置审查。复用 D:/00-Code/Animusphere-j。主轴入口锁定。独立复核和基点按[最新分配](../NEXT_TASKS.md)执行。

推荐模型 `gpt-6.2-astra`，推理等级 `xhigh`，分支 `codex/j`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为B、C、E、F。
- 输入 B、C、F，E 的端应力。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付单元、变换、总体矩阵及约化。
- 只允许修改 src/Animusphere.Cufsm/Elements、src/Animusphere.Cufsm/Assembly、tests/Animusphere.Cufsm.Tests/J、docs/tasks/J。其他路径只读。
- 验收要求为单项和多项对标通过，任意节点 ID、倾斜条带和耦合块正确。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 J（单元和组装）。先读 AGENTS.md、docs/agents/J.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/j 分支。已有同名分支先核对，不覆盖。前置条件为B、C、E、F。
按标量路径对齐矩阵、项间耦合、坐标变换和输入置换。只支持首版约束范围，拒绝静默忽略未知约束。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
