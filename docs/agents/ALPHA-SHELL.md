# ALPHA-SHELL · Alpha 2 产品任务书

Antigravity / Gemini Pro · High。基点 T，可并行首批。锁定本地标签 alpha2-plan-base 对应提交。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 可复制执行指令

```text
只执行 Animusphere ALPHA-SHELL。打开 D:/00-Code/Animusphere-alpha-shell，分支 codex/alpha-shell。可并行首批。锁定本地标签 alpha2-plan-base 对应提交。用 git rev-parse 'refs/tags/alpha2-plan-base^{commit}' 固定完整 SHA。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/ALPHA-SHELL.md 及所引规则。
复用 H 建立单活动工程、视图宿主、菜单、工具栏、主题、配置和命令路由。先提供 ADR-0008 的桌面只读结果/选择键及模块端口、锁定的分析服务边界。服务既无可运行后端也不能由设置解锁。交视图、端口签名、接线说明、脏工程处理及双语资源。B 职能集成人连接 Bootstrap 后形成 A1。
证明编辑、切换、关闭取消、旧异步结果失效和多入口锁定。未接模块显示不可用。遇共享契约缺口先交 B 审，不复制核心接口。
仅改 src/Animusphere.Desktop/Shell/、src/Animusphere.Desktop/Workspace/、docs/tasks/ALPHA-SHELL/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
