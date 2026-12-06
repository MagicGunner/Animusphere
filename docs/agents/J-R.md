# J-R · P2 算法任务书

Antigravity / Gemini Pro · High。基点 T，可并行首批。锁定本地标签 alpha2-plan-base 对应提交。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 可复制执行指令

```text
只执行 Animusphere J-R。打开 D:/00-Code/Animusphere-j-r，分支 codex/j-r。可并行首批。锁定本地标签 alpha2-plan-base 对应提交。用 git rev-parse 'refs/tags/alpha2-plan-base^{commit}' 固定完整 SHA。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/J-R.md 及所引规则。
追溯 J-01。按 check_j.py 复现并保留哈希，对原 MATLAB、平均、N 重建、J 形心和冻结应力输入分别给秩/惯性、全谱、最低 6 根及边界簇。逐条定位几何、应力、旋转和项间零块的来源，用解析/高精度辨别模型与舍入差异。若需改 J 生产实现先报告具体缺陷与最小补丁建议。不得把不同输入强行调成相同尾谱。
按 p2-route.md 逐层比对并以单因素交换验证首个因果差异，保留可重放输入。证据不足停在相邻层，申请 RES-A/B 独立复核。
仅改 experiments/J-R/、tests/Animusphere.Cufsm.Tests/J-R/、docs/tasks/J-R/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
