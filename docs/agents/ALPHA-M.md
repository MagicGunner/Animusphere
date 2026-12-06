# ALPHA-M · Alpha 2 产品任务书

Antigravity / Gemini Pro · High。基点 A1，等待 Shell + I18N 桌面端口验收及组合根接线。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 可复制执行指令

```text
只执行 Animusphere ALPHA-M。打开 D:/00-Code/Animusphere-alpha-m，分支 codex/alpha-m。等待 Shell + I18N 桌面端口验收及组合根接线。只使用总控为 A1 书面签发的完整集成 SHA，缺项即停止。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/ALPHA-M.md 及所引规则。
复用 F 与 M 的重构和视图，仅消费同一选点键返回的特征对，产品路径禁止独立读取文件、夹取索引或回退合成数据。保留旋转、缩放、变形倍率、动画和带来源 PNG，处理同秒连续导出冲突。
覆盖快切、失效、丢向量与错源清图。给 len_020/048/084 和测试用合成 ST170 双语截图，标明未分类。数据验证交 ALPHA-REF。
仅改 src/Animusphere.Desktop/Modes/、experiments/M-Preview/src/、experiments/M-Preview/tests/、docs/tasks/ALPHA-M/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
