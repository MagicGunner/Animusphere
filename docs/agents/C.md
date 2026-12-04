# Animusphere · C 基准维护

推荐模型 `gpt-6.2-astra`，推理等级 `high`，分支 `codex/c`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为A、B、C0、授权 MATLAB。
- 输入 A、B、C0 和授权 MATLAB。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付导出脚本、清单及数据。
- 只允许修改 benchmarks/matlab、benchmarks/fixtures、tests/Animusphere.Cufsm.Tests/C、docs/tasks/C。其他路径只读。
- 验收要求为原版与观测副本输出一致，可重复生成。无授权环境时登记阻塞，不生成替代真值。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 C（基准维护）。先读 AGENTS.md、docs/agents/C.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/c 分支。已有同名分支先核对，不覆盖。前置条件为A、B、C0、授权 MATLAB。
锁定实际 which -all 路径和标量路径，官方原例原样运行。观测副本补丁单列，验证最终结果一致，输出中间矩阵、模态、采样点、清单与哈希。无授权环境只写导出方案，记录受阻。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
