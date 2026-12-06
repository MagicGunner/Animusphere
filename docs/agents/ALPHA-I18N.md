# ALPHA-I18N · Alpha 2 产品任务书

Copilot / Claude Sonnet · High。基点 T，可并行首批。锁定本地标签 alpha2-plan-base 对应提交。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 可复制执行指令

```text
只执行 Animusphere ALPHA-I18N。打开 D:/00-Code/Animusphere-alpha-i18n，分支 copilot/alpha-i18n。可并行首批。锁定本地标签 alpha2-plan-base 对应提交。用 git rev-parse 'refs/tags/alpha2-plan-base^{commit}' 固定完整 SHA。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/ALPHA-I18N.md 及所引规则。
实现 zh-CN/en 的运行时资源与切换通知，提供公共菜单、命令、单位、状态和错误码词表，定义模块键前缀、回退及缺键检查。模块资源在各自白名单内，主题和语言持久化交 Shell。
先测语言往返、缺键与数字草稿无损。接线后由总控查两种语言全流程、无遗漏且哈希/导出不变。无法动态刷新时记录缺口，禁止用重建工程代替切换。
仅改 src/Animusphere.Desktop/Localization/、docs/tasks/ALPHA-I18N/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
