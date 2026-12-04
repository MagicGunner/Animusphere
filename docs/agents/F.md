# Animusphere · F 纵向函数

推荐模型 `gpt-6.2-astra`，推理等级 `high`，分支 `codex/f`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为A、B，正式对标依赖 C。
- 输入 A、B 和端部定义。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付三种基函数、积分与形态重构。
- 只允许修改 src/Animusphere.Cufsm/Longitudinal、src/Animusphere.Cufsm/Reconstruction、tests/Animusphere.Cufsm.Tests/F、docs/tasks/F。其他路径只读。
- 验收要求为端部值与斜率、项间积分、S-C 方向及项序检验通过。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 F（纵向函数）。先读 AGENTS.md、docs/agents/F.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/f 分支。已有同名分支先核对，不覆盖。前置条件为A、B，正式对标依赖 C。
核对每对项的五个积分及独立积分结果。实现全自由度插值和未放大位移采样。测试纯 V、纯 R、端点和非对称内点。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
