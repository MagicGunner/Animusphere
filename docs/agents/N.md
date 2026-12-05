# Animusphere · N 独立对标

推荐模型 `gpt-6.2-astra`，推理等级 `xhigh`，分支 `codex/n`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为C 后启动，集成依赖 K，分类与显示分别依赖 L、M。
- 输入 C、K、冻结容差及 L 已交付的分类范围。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付分层比较器、969 组标准化工况与补测差异报告。
- 只允许修改 tests/Animusphere.Cufsm.Tests/Verification、benchmarks/reports、tests/Animusphere.Cufsm.Tests/N、docs/tasks/N。其他路径只读。
- 验收要求为逐工况记录状态，不外推验证范围，检测误置换、反号、漏根及错误单位，不能改预期值。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 N（独立对标）。先读 AGENTS.md、docs/agents/N.md 和其中引用的规划。将 Codex 绑定到现有本地目录 D:/00-Code/Animusphere-n，核对 codex/n、HEAD 和已有改动。会话绑定见主仓库 docs/NEXT_TASKS.md。复用现有 Git 工作树。前置条件为C 后启动，集成依赖 K，分类与显示分别依赖 L、M。
独立执行 06 的逐层验证，核对 969 个唯一 ID 和补测。报告最差有效根误差、模态子空间、收敛和平台差异。真实工程另行登记。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
