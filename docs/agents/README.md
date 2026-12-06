# Animusphere · 独立 AI Agent 任务书

Alpha 阶段按[当前批次](../NEXT_TASKS.md)开工。旧指令与当前任务书冲突时以当前批次为准。等依赖的新任务不得复用旧 SHA。

当前任务按[最新分配](../NEXT_TASKS.md)执行。新增 [G2](G2.md)、[C-R](C-R.md)、[FC](FC.md)、[N2](N2.md)。下表保留最初分工，K 准入以新依赖为准。

历史首批为 A、C0、B、V。当前请按[下一批任务](../NEXT_TASKS.md)和[状态页](../PROJECT_STATUS.md)执行，不要重跑历史建仓指令。A、C0 不写业务代码。B 可先起草骨架，待 A 的映射确认后冻结契约。V 运行依赖 .NET 10 和设备。缺环境可提交试验方案，不能将构建、演示或测试记为通过。

各会话打开分配给自己的本地任务目录。Windows 新任务按[工作树与会话绑定](../NEXT_TASKS.md#工作树与会话绑定)从已确认基点建立 Git 原生工作树，基点须包含所需前置提交。已有工区直接复用。集成人逐项审核，按 A、C0、B、V 的顺序整合首批成果。模型与推理等级为调度建议。

| 任务书 | 推荐模型 | 推理等级 | 分支 | 前置依赖 |
|---|---|---|---|---|
| [A 上游审计](A.md) | gpt-6.2-astra | high | `codex/a` | 无，需读取锁定的上游提交 |
| [C0 环境核验](C0.md) | gpt-6.2-sol | medium | `codex/c0` | 无 |
| [B 架构集成](B.md) | gpt-6.2-sol | high | `codex/b` | 可先建骨架，冻结契约依赖 A，验证需 10.x SDK |
| [V 三维技术试验](V.md) | gpt-6.2-sol | high | `codex/v` | 无生产项目依赖，运行需 10.x SDK 和两平台 |
| [C 基准维护](C.md) | gpt-6.2-astra | high | `codex/c` | A、B、C0、授权 MATLAB |
| [D 几何](D.md) | gpt-6.2-sol | high | `codex/d` | B，图纸仅 E1 需要 |
| [E 属性与加载](E.md) | gpt-6.2-astra | high | `codex/e` | B，正式对标依赖 C |
| [F 纵向函数](F.md) | gpt-6.2-astra | high | `codex/f` | A、B，正式对标依赖 C |
| [G 数值后端](G.md) | gpt-6.2-astra | xhigh | `codex/g` | B，正式对标依赖 C |
| [H 桌面输入](H.md) | gpt-6.2-sol | medium | `codex/h` | B |
| [I 文件与导出](I.md) | gpt-6.2-sol | medium | `codex/i` | B |
| [J 单元和组装](J.md) | gpt-6.2-astra | xhigh | `codex/j` | B、C、E、F |
| [K 分析编排](K.md) | gpt-6.2-astra | high | `codex/k` | D、E、F、G、J |
| [L 分类](L.md) | gpt-6.2-astra | high | `codex/l` | A、C、D、K |
| [M 可视化与批算](M.md) | gpt-6.2-sol | high | `codex/m` | B、F、H、I、K、V |
| [N 独立对标](N.md) | gpt-6.2-astra | xhigh | `codex/n` | C 后启动，集成依赖 K，分类与显示分别依赖 L、M |
| [O 发布审核](O.md) | gpt-6.2-sol | high | `codex/o` | I、M、N、P4 独立复核材料 |

## A 上游审计

```text
在本地 Animusphere 仓库执行任务 A（上游审计）。先读 AGENTS.md、docs/agents/A.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/a 分支。已有同名分支先核对，不覆盖。前置条件为无，需读取锁定的上游提交。
逐组追踪普通 FSM、传统 cFSM、fcFSM 与三维显示。检查同名路径、闭口限制、特征根筛选、单位、原例实际应力和第三方许可。输出原文件行号、对应操作、风险与快照哈希清单。只读源码，不移植。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。任务 A 已授权分阶段推送至经核验的私有 origin/codex/a。禁止合并或启动其他任务。
```

## C0 环境核验

```text
在本地 Animusphere 仓库执行任务 C0（环境核验）。先读 AGENTS.md、docs/agents/C0.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/c0 分支。已有同名分支先核对，不覆盖。前置条件为无。
核查本机 .NET 10 SDK、MATLAB 入口、授权可用性及三平台执行条件。仅在可用且有许可时运行版本和路径探测。不要安装软件或改系统配置，不记录许可证密钥。无 MATLAB 时给出授权机器复验步骤。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```

## B 架构集成

```text
在本地 Animusphere 仓库执行任务 B（架构集成）。先读 AGENTS.md、docs/agents/B.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/b 分支。已有同名分支先核对，不覆盖。前置条件为可先建骨架，冻结契约依赖 A，验证需 10.x SDK。
仅建三个项目与契约、最小可启动桌面、真实架构断言和三平台 CI。锁定 SDK、包版本，明确 RID、DOF、单位与状态映射。不要实现计算算法。先与 A 对齐，再发布契约版本、构建与测试命令。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```

## V 三维技术试验

```text
在本地 Animusphere 仓库执行任务 V（三维技术试验）。先读 AGENTS.md、docs/agents/V.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/v 分支。已有同名分支先核对，不覆盖。前置条件为无生产项目依赖，运行需 10.x SDK 和两平台。
仅用合成网格做可丢弃的 Avalonia 三维交互试验。按 04 文档测深度遮挡、交互、1 万及 10 万三角形、P95、DPI 和资源释放。给出 CPU 默认路线是否达标及 GPU 切换依据。禁止把样本当成工程模态。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
