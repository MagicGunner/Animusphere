# Animusphere · L 分类

推荐模型 `gpt-6.2-astra`，推理等级 `high`，分支 `codex/l`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为A、C、D、K。
- 输入 A、C、D、K。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付开口 cFSM、闭口 fcFSM 可行性报告及获准实现。
- 只允许修改 src/Animusphere.Cufsm/Classification、tests/Animusphere.Cufsm.Tests/L、docs/tasks/L。其他路径只读。
- 验收要求为分类贡献、约束解和残差分开，ST170 分类未验证时返回“未分类”及原因。缺少依赖或平台的部分必须报告受阻。

[K2-R3.3 开口 C 型先导](K2-R3.3.md)记录参考审计、分解对照和人工辅助分类的待签发范围。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 L（分类）。先读 AGENTS.md、docs/agents/L.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/l 分支。已有同名分支先核对，不覆盖。前置条件为A、C、D、K。
开口先验证传统分类，闭口独立评估 fcFSM。区分贡献和约束解，不把能量残差当作 Other。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
