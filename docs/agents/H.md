# Animusphere · H 桌面输入

推荐模型 `gpt-6.2-sol`，推理等级 `medium`，分支 `codex/h`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为B。
- 输入 B 和样本。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付材料、预设参数、网格精度、应力和两种分析入口。
- 只允许修改 src/Animusphere.Desktop/Editor、tests/Animusphere.Cufsm.Tests/H、docs/tasks/H。其他路径只读。
- 验收要求为单位换算和非法输入反馈通过，半波长与实长不可混用。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 H（桌面输入）。先读 AGENTS.md、docs/agents/H.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/h 分支。已有同名分支先核对，不覆盖。前置条件为B。
编辑预设几何、材料、网格、项集和两种荷载入口。修改输入使过期结果失效。不得创建通用截面编辑器。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
