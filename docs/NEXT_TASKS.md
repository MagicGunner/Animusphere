# P2 审查后任务分配

只准备独立开发，收到明确开工指令后实施。历史 E、H、G-R、N 的原基点为 e90179d04f676d357ffa3c2ba14c904392f8a7ed。审查记录见 [P2](reviews/p2/README.md)。

## 工作树与会话绑定

主库 `D:/00-Code/Animusphere`。Windows 采用 `D:/00-Code/Animusphere-小写任务编号` 的原生 Git 工作树。先查 `git worktree list`、路径占用、分支、HEAD 和未提交改动。已存在的检出直接绑定本地目录。已开工 E、H 保留原检出和现有 D 盘联接。G-R、N 使用 D 盘实体目录。禁止覆盖、重复创建或擅自移动他人工作树。

G2、C-R、FC、J 共用本页所在的 P2 收尾提交，含代码检查点 cb92e1a。主库用以下命令取唯一完整 SHA，并核验任务分支基点。N2、K 由集成人分别在前置验收完成后另发完整 SHA 和检出，严禁用当前基点提前启动。

```powershell
git -C D:/00-Code/Animusphere log master --format=%H --grep='^docs: close P2 review and assign numerical validation$'
```

Codex 选择本地模式，Antigravity 打开对应目录。Astra 指 gpt-6.2-astra。Antigravity 无对应型号时选择同等级可用模型并记录实际型号。各任务分阶段本地提交，交集成人审核。独立复核者不得兼任实现或基准作者。

## 统一验收

同模型每个有效正根相对误差 ≤0.1%。要求计数、排序、符号、有限/无穷判定及完整簇，漏根或多根失败。沿用 N 的试验门槛，原自由矩阵归一化残差 ≤10⁻⁸，统一 DOF 尺度后孤立 MAC ≥0.999，完整簇同维且最大主角 ≤10⁻⁶ rad。矩阵、载荷、单位和约束先逐层核对，零或近零按物理绝对容差单列。最终全量容差按[验收规则](06-validation.md)冻结。保留全部失败及 NotRun/Blocked。FC 研究单独验收，J 先比矩阵和规定探针。全量 ST170 与 E1 分开。

|任务书|工具与推理|前置与并行|分支|本地目录|
|---|---|---|---|---|
|[G2](agents/G2.md)|Codex Astra xhigh|G-R、N，阶段一可并行|`codex/g2`|`D:/00-Code/Animusphere-g2`|
|[C-R](agents/C-R.md)|Antigravity 高能力模型 high|C、N，可并行，按 C 的基准维护权限执行|`codex/c-r`|`D:/00-Code/Animusphere-c-r`|
|[FC](agents/FC.md)|Codex Astra high|锁定源码及文献，可并行|`codex/fc`|`D:/00-Code/Animusphere-fc`|
|[J](agents/J.md)|Antigravity Astra xhigh，Codex 独立复核|B、C、E、F 已满足，可并行|`codex/j`|`D:/00-Code/Animusphere-j`|
|[N2](agents/N2.md)|Codex Astra high|等待 G2 获批原型、C-R 候选及新集成基线|`codex/n2`|`D:/00-Code/Animusphere-n2`|
|[K](agents/K.md)|Codex Astra high|等待 J 通过、G2 正式准入及 N2 后端复核，新集成基线|`codex/k`|`D:/00-Code/Animusphere-k`|

## G2 · 成熟广义特征值后端验证

允许写入 experiments/G2/、docs/tasks/G2/。

```text
仅执行 Animusphere G2。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。打开 D:/00-Code/Animusphere-g2，核对 codex/g2、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/G2.md 及引用文档。仅启动阶段一，先解两类弱方向反例。不得注册生产后端。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```

## C-R · MATLAB 闭口重根簇补充

允许写入 benchmarks/matlab/CR/、benchmarks/supplements/CR-v1/、tests/Animusphere.Cufsm.Tests/CR/、docs/tasks/CR/。

```text
仅执行 Animusphere C-R。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。打开 D:/00-Code/Animusphere-c-r，核对 codex/c-r、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/C-R.md 及引用文档。实际运行隔离 MATLAB，补全两项闭口轴压跨界簇，交 N2 独立审核。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```

## FC · 闭口 fcFSM 分类研究

允许写入 docs/tasks/FC/。

```text
仅执行 Animusphere FC。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。打开 D:/00-Code/Animusphere-fc，核对 codex/fc、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/FC.md 及引用文档。仅研究数学与源码，交付适用范围、反例及后续验证设计。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```

## J · 单元矩阵与组装

允许写入 src/Animusphere.Cufsm/Elements/、src/Animusphere.Cufsm/Assembly/、tests/Animusphere.Cufsm.Tests/J/、docs/tasks/J/。

```text
仅执行 Animusphere J。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。打开 D:/00-Code/Animusphere-j，核对 codex/j、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/J.md 及引用文档。仅接形心几何轴或直接节点应力。对标局部 K/Kg、变换、散加与约化，覆盖三端部、稀疏项、倾斜、反向和非连续 ID。交 Codex 独立逐块复核。禁止接入试验求解器。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```

## N2 · 补充基准与候选后端独立复核

允许写入 tests/Animusphere.Cufsm.Tests/N2/、benchmarks/reports/N2/、docs/tasks/N2/。

```text
仅执行 Animusphere N2。等待集成人提供已验收依赖的新 SHA 和工作树，缺项即停止。打开 D:/00-Code/Animusphere-n2，核对 codex/n2、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/N2.md 及引用文档。独立于 G2、C-R、J。验证谱、完整簇、条件与平台差异，再决定能否接入 K。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```

## K · 分析编排

允许写入 src/Animusphere.Cufsm/Analysis/、tests/Animusphere.Cufsm.Tests/K/、docs/tasks/K/。

```text
仅执行 Animusphere K。等待集成人提供已验收依赖的新 SHA 和工作树，缺项即停止。打开 D:/00-Code/Animusphere-k，核对 codex/k、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/K.md 及引用文档。核验签署及新基线后才接入批准后端，交付单工况、曲线、向量还原和取消。缺根不得静默。端到端独立验收前锁定工程入口。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```
