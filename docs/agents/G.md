# Animusphere · G 数值后端

推荐模型 `gpt-6.2-astra`，推理等级 `xhigh`，分支 `codex/g`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为B，正式对标依赖 C。
- 输入 B 与构造矩阵对。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付广义特征求解、残差及资源报告。
- 只允许修改 src/Animusphere.Cufsm/Numerics、tests/Animusphere.Cufsm.Tests/G、docs/tasks/G。其他路径只读。
- 验收要求为不定、奇异、重根、无有效正根和病态例均有明确结果，对照独立全谱。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 G（数值后端）。先读 AGENTS.md、docs/agents/G.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/g 分支。已有同名分支先核对，不覆盖。前置条件为B，正式对标依赖 C。
比较正定弹性刚度下的倒数谱变换与独立 QZ 全谱。检查残差、缺根与成簇根。依赖变更交 B，不直接求逆。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
