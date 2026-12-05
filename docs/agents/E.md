# Animusphere · E 属性与加载

推荐模型 `gpt-6.2-astra`，推理等级 `high`，分支 `codex/e`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为B，正式对标依赖 C。
- 输入 B、C 的网格样本。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付属性与节点应力。
- 只允许修改 src/Animusphere.Cufsm/Section、src/Animusphere.Cufsm/Loading、tests/Animusphere.Cufsm.Tests/E、docs/tasks/E。其他路径只读。
- 验收要求为同网格对标、反号及内力回算通过，不可用项有原因。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 E（属性与加载）。先读 AGENTS.md、docs/agents/E.md 和其中引用的规划。打开现有本地目录 D:/00-Code/Animusphere-e，核对 codex/e、HEAD、已有改动和运行状态。开发中的检出沿用当前路径。最新工作树说明见主仓库 docs/NEXT_TASKS.md。前置条件为B，正式对标依赖 C。
保留上游单位与默认材料的区别。核对闭口不可用项、惯性积及受压侧。生成三档标准化压弯并回算内力。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
