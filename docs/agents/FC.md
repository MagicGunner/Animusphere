# FC · 闭口 fcFSM 分类研究

Codex Astra high。锁定源码及文献，可并行。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。分支 `codex/fc`，目录 `D:/00-Code/Animusphere-fc`。
只允许修改 docs/tasks/FC/。其他目录只读。遵守[任务分配及统一验收](../NEXT_TASKS.md)、[数值决策](../adr/ADR-0006-p2.md)、[复验证据](../reviews/p2/README.md)和[正式验收](../06-validation.md)。

对照 stripmain_fcFSM、SecAnal_fcFSM、传统 cFSM、力与位移约束原始论文，记录版本、页码、公式、许可及实验条件。分析开闭口、多边形、圆弧与 ST170 角区划分，逐项论证 S-S/C-C/S-C 与纵向耦合。检查基底秩、重根内换基、能量与投影权重、重构误差、局部/畸变/整体/其他及混合态，严禁把闭合误差当其他模态。给出验证例、量化误差及阈值依据，未证实逐项标未分类。与规范分类临界值的对接须工程审定。FC 无求解器发布权，不阻塞普通 FSM、曲线或真实三维显示。

## 独立会话指令

```text
仅执行 Animusphere FC。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。打开 D:/00-Code/Animusphere-fc，核对 codex/fc、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/FC.md 及引用文档。仅研究数学与源码，交付适用范围、反例及后续验证设计。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```
