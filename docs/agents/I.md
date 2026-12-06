# I · Alpha 2 产品任务书

Copilot / Claude Sonnet · High。基点 A1，等待 Shell + I18N 桌面端口验收及组合根接线。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 沿用的分项要求（Excel 留待 Beta）

- 输入 B 的结果契约。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 验收要求为无 Office 可导出，往返无精度损失，损坏包和未知版本有诊断。缺少依赖或平台的部分必须报告受阻。

## 可复制执行指令

```text
只执行 Animusphere I。打开 D:/00-Code/Animusphere-i，分支 codex/i。等待 Shell + I18N 桌面端口验收及组合根接线。只使用总控为 A1 书面签发的完整集成 SHA，缺项即停止。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/I.md 及所引规则。
沿用 I 项目包任务。实现新建、打开、保存、另存、关闭所需服务及最近文件，菜单接线交 Shell。复用 StorageContracts，保留模型、版本、来源、摘要、状态和合法向量索引。文件校验、原子保存、覆盖确认、损坏/未知版本诊断、路径和解压上限保护。
往返无精度损失，失败不破坏旧文件。拒伪造审批状态和过期引用，参考权限重验。UI 技术依赖不得加到核心测试。Excel 长表与工程报告留 Beta，保留无需 Office 原要求。
仅改 src/Animusphere.Desktop/Storage/、src/Animusphere.Desktop/Export/、tests/Animusphere.Cufsm.Tests/I/、docs/tasks/I/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
