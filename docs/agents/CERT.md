# CERT · P2 算法任务书

Antigravity / Gemini Pro · High。基点 T，可并行首批。锁定本地标签 alpha2-plan-base 对应提交。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 可复制执行指令

```text
只执行 Animusphere CERT。打开 D:/00-Code/Animusphere-cert，分支 codex/cert。可并行首批。锁定本地标签 alpha2-plan-base 对应提交。用 git rev-parse 'refs/tags/alpha2-plan-base^{commit}' 固定完整 SHA。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/CERT.md 及所引规则。
验证 ADR-0007 的在线认证判据，先用存档与 J-01 输入。给出带误差界的惯性/区间计数、零核、完整簇分离、尾谱、升级/拒绝及超时规则。做盲选路径、并行/预算与假阳性反例，报告运行时间及峰值。禁止查参考答案选路。交 B2/G3 接口建议，不替换 ExactInertia。
先做最小反例，再对 179 对盲选并复核实际 J 输入。低成本证据不够则升级高精度，资源不足明确拒绝。没有完整谱证据即停止准入。
仅改 experiments/CERT/、docs/tasks/CERT/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
