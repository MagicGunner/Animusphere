# Animusphere · B 架构集成

推荐模型 `gpt-6.2-sol`，推理等级 `high`，分支 `codex/b`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为可先建骨架，冻结契约依赖 A，验证需 10.x SDK。
- 输入需求及 A 的接口发现。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付三项目、公共类型和架构决策。
- 只允许修改 根目录的 Animusphere.slnx、global.json、Directory.Build.props、Directory.Packages.props、NuGet.Config、.gitignore、.gitattributes、三项目的 .csproj 与包锁、src/Animusphere.Cufsm/Engineering、src/Animusphere.Cufsm/Contracts、src/Animusphere.Desktop/Bootstrap、.github/workflows、docs/adr、tests/Animusphere.Cufsm.Tests/B、docs/tasks/B。其他路径只读。
- 验收要求为三平台运行契约断言，核心依赖检查通过，冻结单位与映射。缺少依赖或平台的部分必须报告受阻。

## 新会话执行指令

```text
在本地 Animusphere 仓库执行任务 B（架构集成）。先读 AGENTS.md、docs/agents/B.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/b 分支。已有同名分支先核对，不覆盖。前置条件为可先建骨架，冻结契约依赖 A，验证需 10.x SDK。
仅建三个项目与契约、最小可启动桌面、真实架构断言和三平台 CI。锁定 SDK、包版本，明确 RID、DOF、单位与状态映射。不要实现计算算法。先与 A 对齐，再发布契约版本、构建与测试命令。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
