# MAT-REF · Alpha 2 产品任务书

Antigravity / Gemini Pro · High。基点 T，可并行首批。锁定本地标签 alpha2-plan-base 对应提交。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 可复制执行指令

```text
只执行 Animusphere MAT-REF。打开 D:/00-Code/Animusphere-mat-ref，分支 codex/mat-ref。可并行首批。锁定本地标签 alpha2-plan-base 对应提交。用 git rev-parse 'refs/tags/alpha2-plan-base^{commit}' 固定完整 SHA。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/MAT-REF.md 及所引规则。
仅作内部 MATLAB 后端可行性书面评估。核对固定 ab449ce、函数遮蔽、输入映射、批处理进程、错误码、许可与隐私、离线成本、超时清理、原始结果及失败留存。比较冻结导入和一次性授权机运行的能力与风险。
列最小对照例、内部试验输出身份、部署限制及 Go/No-Go。许可或证据缺失转冻结导入。不得启动 MATLAB、编写适配器、接 UI 或要求用户安装。
仅改 docs/tasks/MAT-REF/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。检查引用、Git 差异与结论依据。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
