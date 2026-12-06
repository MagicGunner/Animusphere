# N2-PRE · P2 算法任务书

Codex Astra · High。基点 T，可并行首批。锁定本地标签 alpha2-plan-base 对应提交。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 可复制执行指令

```text
只执行 Animusphere N2-PRE。打开 D:/00-Code/Animusphere-n2-pre，分支 codex/n2-pre。可并行首批。锁定本地标签 alpha2-plan-base 对应提交。用 git rev-parse 'refs/tags/alpha2-plan-base^{commit}' 固定完整 SHA。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/N2-PRE.md 及所引规则。
独立复核 C-R 原始导出、文件、矩阵、完整第 6/7 簇及第 8 根间隔，调查 G2 的四项 MATLAB 秩失败、尾根与 J-01。独立核对 FC/FC-B 模态子空间、闭合、重根跨类及三端部适用反例。分开给出基准晋升建议、分类限制和未执行项。不得修改预期，不代签正式 N2。
先审来源，再核独立空间证据。秩不足保留失败，另查复向量张成空间，不改变原列。分类专项独立结论，未通过不阻塞普通 FSM。
仅改 benchmarks/reports/N2-PRE/、tests/Animusphere.Cufsm.Tests/N2-PRE/、docs/tasks/N2-PRE/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
