# K2-ST170-MESH-CONVERGENCE · 网格收敛与必要资源评估

P3 于 2026-12-10 签发。唯一后续 ST170 专项。基线为已接受的集成提交 `a7af47d26351f944dfb7b425094743eb0a04a2f5`。分支 `codex/k2-st170-mesh-convergence`，D 盘实体工作树 `D:/00-Code/Animusphere-Worktrees/k2-st170-mesh-convergence/Animusphere`。Core 使用 GPT-6.2 Astra High，复杂数学按需 Extra High，P3 与必要 UI 验证使用 GPT-6.2 Sol High。[P3 阶段审定](../reviews/k2-st170-parametric/ACCEPTANCE.md)

## 范围与验收

1. 对照 P3 保存的 240 阶分配、细参考和复扫数据，先确认板件与弦段误差来源。以固定物理轴力及弯矩、共同半波长、同一位移子空间评估直板与圆角分配。从已通过 20 个内部谷的 212→220→240 阶受压侧偏密方案出发，优先复查约 632.46 mm 的 2/3.14159/4 mm 纯压与 2 mm 同比例压弯四项差异。比较压边偏密与压应力分布相应的对称分配，并覆盖短、中、长波、薄厚端点与非整数内部厚度，以及六条既有加载路径。开放参数范围按可重复的准入条件和证据限定。
2. 将两次连续的相对根变化 ≤0.5% 与细参考偏差同时报告。比较网格根时共用半波长与载荷，比较扫描时固定网格并分别记录谷位和根值。近根完整簇同维、换支、缺根、边界最低、超时、残差和方案未通过分别留证。复用冻结 CUFSM、共同位移场和批量清单，验证工具继续面向单室闭口计算域。
3. 若 240 阶候选仍无法达到目标，提交独立数值见证和隔离扩容评估。比较 240 阶与候选阶数的数值稳定性、谱认证、全程内存、矩阵组装／每点／整扫耗时、超限拒绝、超时与取消。涵盖固定轴力的预载全谱和移位两阶段，记录峰值及 512 MiB 隔离、16/32 MiB、10 s/120 s 与整扫 180 s 各预算的适用性。调整生产上限或冻结 G3-R 须另行审定。
4. 保留原失败及冻结证据、当前内部试用范围、普通 FSM 与 cFSM 独立放行。10000 mm 边界只记录试扫边界。正式工程、实际构件、一般端部和新增截面由后续计算域任务处理。本专项复用现有 UI、曲线、三维、求解器及工程管理。

白名单为 `docs/tasks/K/ST170-Mesh-Convergence/`，与任务同名的隔离证据和试验工具。若隔离结果支持修改共用几何、准入、矩阵组装或资源规则，先提交最小见证及影响范围供 P3/B 审定。交付独立参考、逐点差异、通过范围、未通过见证、资源报告、Release 受影响回归和冻结的可运行 Windows x64 试用包。已有包可由 P3 复用，运行代码若有批准改动，须以新包验证。

## Codex 启动指令

先在 Codex 选择 GPT-6.2 Astra High，再在以下工作树开工。任务书路径由 P3 维护，基线分支供 Core 开发。

```powershell
Set-Location -LiteralPath 'D:/00-Code/Animusphere-Worktrees/k2-st170-mesh-convergence/Animusphere'
git status --short --branch
git rev-parse HEAD
Get-Content -Encoding utf8 -LiteralPath 'D:/00-Code/Animusphere-Worktrees/Animusphere-integration-p3/docs/agents/K2-ST170-MESH-CONVERGENCE.md'
```

启动消息可直接复制。

> 执行 K2-ST170-MESH-CONVERGENCE。先核对分支和完整基线，阅读任务书与 P3 审定，复用既有脚本与证据。从已保留的 240 阶误差见证开始，验证分配方案及独立高阶参考。若仍有明确缺口，只做隔离规模评估。分别验收网格、扫长、认证、资源。保留冻结 G3-R、240 阶护栏、生产锁和原始失败。无需重做 UI 或历史审计。保持本地开发。
