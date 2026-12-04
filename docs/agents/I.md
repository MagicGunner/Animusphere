# Animusphere · I 文件与导出

推荐模型 `gpt-6.2-sol`，推理等级 `medium`，分支 `codex/i`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为B。
- 输入 B 的结果契约。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付项目包及 Excel。
- 只允许修改 src/Animusphere.Desktop/Storage、src/Animusphere.Desktop/Export、tests/Animusphere.Cufsm.Tests/I、docs/tasks/I。其他路径只读。
- 验收要求为无 Office 可导出，往返无精度损失，损坏包和未知版本有诊断。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 I（文件与导出）。先读 AGENTS.md、docs/agents/I.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/i 分支。已有同名分支先核对，不覆盖。前置条件为B。
实现版本化项目包、哈希校验和无 Office 的 Excel 导出。保留未分类原因、工况来源、未收敛与失败状态。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
