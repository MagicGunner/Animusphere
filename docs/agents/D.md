# Animusphere · D 几何

推荐模型 `gpt-6.2-sol`，推理等级 `high`，分支 `codex/d`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为B，图纸仅 E1 需要。
- 输入 B 和标准化尺寸，工程图纸在 E1 补充。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付模板、手工网格、圆角分组。
- 只允许修改 src/Animusphere.Cufsm/Geometry、tests/Animusphere.Cufsm.Tests/D、docs/tasks/D。其他路径只读。
- 验收要求为四模板及手工节点可复现，闭环、重编号和网格加密通过。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 D（几何）。先读 AGENTS.md、docs/agents/D.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/d 分支。已有同名分支先核对，不覆盖。前置条件为B，图纸仅 E1 需要。
实现有向中线和角区标签，分别细化直段与圆角。ST170 用外包与同心假设。支持通用节点单元输入，不做自定义编辑器。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
