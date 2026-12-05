# Animusphere 第二轮集成后任务分配

E、H、G-R、N 的共同开发基点为 `e90179d04f676d357ffa3c2ba14c904392f8a7ed`，包含代码检查点 `74ff975`。复核远程时，在主库运行下列命令。各任务报告记录原基点和实际 HEAD。J、K 在依赖验收后使用包含依赖的新 master 提交。

```powershell
git fetch origin
git log -1 --format=%H --fixed-strings --grep="docs: close P1 review" origin/master
```

Astra 与 Sol 分别指 gpt-6.2-astra 和 gpt-6.2-sol。Antigravity 无对应模型时用可用的同等级模型并记录实际型号。N 的作者不得兼任 G-R 实现者。G-R 为 G 的补充工作。I 已满足 B，可延后到结果导出阶段。L、M 等 K，O 等完整验收。

|任务书|执行工具和推理等级|启动条件|分支|工作树|
|---|---|---|---|---|
|[E](agents/E.md)|Antigravity · Astra high|B、C 已到位，可并行|`codex/e`|`D:\00-Code\Animusphere-e`|
|[N](agents/N.md)|Codex · Astra xhigh，独立会话|C 已到位，可并行开发比较器|`codex/n`|`D:\00-Code\Animusphere-n`|
|[G-R](tasks/G/repair.md)|Codex · Astra xhigh，独立于 N|B、C、G 已到位，可并行|`codex/g-r`|`D:\00-Code\Animusphere-g-r`|
|[H](agents/H.md)|Antigravity · Sol medium|B、D 已到位，可并行|`codex/h`|`D:\00-Code\Animusphere-h`|
|[J](agents/J.md)|Antigravity · Astra xhigh，Codex 数值复核|等待 B、C、E、F 中的 E 审查通过|`codex/j`|`D:\00-Code\Animusphere-j`|
|[K](agents/K.md)|Codex · Astra high|等待 D、E、F、G-R、J 及 N 后端独立复核|`codex/k`|`D:\00-Code\Animusphere-k`|

## 工作树与会话绑定

主仓库为 `D:/00-Code/Animusphere`。Windows 新任务使用 Git 原生工作树，目录统一为 `D:/00-Code/Animusphere-<小写任务编号>`，分支遵循任务书。创建前在主库检查 `git worktree list`、目标分支和目录。目标路径须空闲，已有检出直接复用。替换命令中的任务编号和基线 SHA，再按分支状态选用一条。

```powershell
# 新任务分支，从已确认的完整 SHA 创建
git -C D:/00-Code/Animusphere worktree add -b 'codex/<任务编号>' 'D:/00-Code/Animusphere-<任务编号>' '<基线SHA>'
# 分支已存在且未被其他工作树检出
git -C D:/00-Code/Animusphere worktree add 'D:/00-Code/Animusphere-<任务编号>' 'codex/<任务编号>'
```

- E、H 已开工。继续使用表中的 D 盘目录联接访问原检出，保留现场文件和会话。迁移须等任务停止并由负责人核对。
- G-R、N 的 Git 注册及实际检出均位于表中的 D 盘目录。旧 Codex 会话的 C 盘路径仍可经目录联接访问同一检出。
- Codex 中用「打开文件夹／添加本地项目」选择表中的 D 盘目录，以本地模式进入。桌面若无法修改旧聊天的工作目录，在该本地目录开启会话并带入原任务指令。命令行也可用 `codex resume -C 'D:/00-Code/Animusphere-<任务编号>' '<原会话ID>'` 恢复。Antigravity 选择现有本地目录。进入后用 `git status --short --branch` 和 `git rev-parse HEAD` 核对分支和提交。

## E

```text
仅执行 Animusphere E。B、C 已到位，可并行。打开 D:/00-Code/Animusphere-e，核对工作区状态、分支 codex/e 和当前 HEAD。原基点为 e90179d04f676d357ffa3c2ba14c904392f8a7ed。保留当前检出和已有开发改动。阅读主仓库的最新 docs/NEXT_TASKS.md 和 AGENTS.md，再读任务工作树内的 docs/agents/E.md 及其引用文档。
交付同网格截面属性、参考荷载到节点应力及反算。复核闭口不可用项、非对称形心轴与主轴、反号和两份 stresgen，交付 A-01 契约建议。只在试验中比较主轴定义，审定前禁止开放 M11/M22，E1 图纸未核验。
只在本任务书白名单编辑，冻结数据、上游、公共契约及根配置只读。执行锁定还原、Release 构建、全测和任务专项检查，记录平台、版本、基点、命令、退出码、证据、阻塞和下一步。分阶段本地提交，交集成人审核，不合并或推送。
```

## N

```text
仅执行 Animusphere N。C 已到位，可并行开发比较器。打开 D:/00-Code/Animusphere-n，核对工作区状态、分支 codex/n 和当前 HEAD。原基点为 e90179d04f676d357ffa3c2ba14c904392f8a7ed。将 Codex 指向该本地目录，复用现有 Git 工作树。阅读主仓库的最新 docs/NEXT_TASKS.md 和 AGENTS.md，再读任务工作树内的 docs/agents/N.md 及其引用文档。
先审 C 的来源、冗余字段与 SHA，独立开发比较器，不复用 P1 或 G 的计算逻辑生成预期。检测置换、单位、漏根、错误载荷反号，允许特征向量整体反号，按共同 DOF 尺度比较 MAC 和重根子空间维数及主角。先交付故障注入及单层报告。端到端等 K，分类等 L，显示等 M，969 组缺数据逐项 NotRun/Blocked。
只在本任务书白名单编辑，冻结数据、上游、公共契约及根配置只读。执行锁定还原、Release 构建、全测和任务专项检查，记录平台、版本、基点、命令、退出码、证据、阻塞和下一步。分阶段本地提交，交集成人审核，不合并或推送。
```

## G-R

```text
仅执行 Animusphere G-R。B、C、G 已到位，可并行。打开 D:/00-Code/Animusphere-g-r，核对工作区状态、分支 codex/g-r 和当前 HEAD。原基点为 e90179d04f676d357ffa3c2ba14c904392f8a7ed。将 Codex 指向该本地目录，复用现有 Git 工作树。阅读主仓库的最新 docs/NEXT_TASKS.md 和 AGENTS.md，再读任务工作树内的 docs/agents/G.md 和 docs/tasks/G/repair.md 及其引用文档。
执行 G 修复附录 docs/tasks/G/repair.md。交付 TinyMu 完整有限根与 len_100 严格求解成功证据、原始矩阵残差与独立全谱复核。失败不得缩减谱或调低标准。保留实验隔离和原 G1 复现路径。
只在本任务书白名单编辑，冻结数据、上游、公共契约及根配置只读。执行锁定还原、Release 构建、全测和任务专项检查，记录平台、版本、基点、命令、退出码、证据、阻塞和下一步。分阶段本地提交，交集成人审核，不合并或推送。
```

## H

```text
仅执行 Animusphere H。B、D 已到位，可并行。打开 D:/00-Code/Animusphere-h，核对工作区状态、分支 codex/h 和当前 HEAD。原基点为 e90179d04f676d357ffa3c2ba14c904392f8a7ed。保留当前检出和已有开发改动。阅读主仓库的最新 docs/NEXT_TASKS.md 和 AGENTS.md，再读任务工作树内的 docs/agents/H.md 及其引用文档。
实现材料、四种预设、离散和加载表单，分离实长与半波长，测试单位和非法输入。只做输入，锁住 A-01 和未验证求解入口。测试项目不能引用桌面时用现有核心测试与桌面手动证据，写明缺口并向 B 提接线申请。
只在本任务书白名单编辑，冻结数据、上游、公共契约及根配置只读。执行锁定还原、Release 构建、全测和任务专项检查，记录平台、版本、基点、命令、退出码、证据、阻塞和下一步。分阶段本地提交，交集成人审核，不合并或推送。
```

## J

```text
仅执行 Animusphere J。等待 B、C、E、F 中的 E 审查通过。先在 D:\00-Code\Animusphere 核对工作树和 git fetch origin，读 AGENTS.md、README.md、docs/07-roadmap.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md 和 docs/agents/J.md。依赖未审查合入就停止，齐备后取 origin/master 完整 SHA。确认基点含 74ff975，按「工作树与会话绑定」用 Git 原生命令在 D:/00-Code/Animusphere-j 检出 codex/j，已有路径或分支先核对。将执行会话绑定到该本地目录。
确认 E 属性与载荷契约已审定。实现单元局部矩阵、变换、总体矩阵与约化。对齐 C 的探针、稀疏项耦合、倾斜条带和非连续 ID，逐层比较，禁止更改基准或调用试验后端。
只在本任务书白名单编辑，冻结数据、上游、公共契约及根配置只读。执行锁定还原、Release 构建、全测和任务专项检查，记录平台、版本、基点、命令、退出码、证据、阻塞和下一步。分阶段本地提交，交集成人审核，不合并或推送。
```

## K

```text
仅执行 Animusphere K。等待 D、E、F、G-R、J 及 N 后端独立复核。先在 D:\00-Code\Animusphere 核对工作树和 git fetch origin，读 AGENTS.md、README.md、docs/07-roadmap.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md 和 docs/agents/K.md。依赖未审查合入就停止，齐备后取 origin/master 完整 SHA。确认基点含 74ff975，按「工作树与会话绑定」用 Git 原生命令在 D:/00-Code/Animusphere-k 检出 codex/k，已有路径或分支先核对。将执行会话绑定到该本地目录。
核验已审定后端与 N 的分层数值复核记录。交付单工况、曲线、约化向量还原与取消测试。三端部、官方例与缺根失败均需证据。N 端到端复核前不得开放正式入口。
只在本任务书白名单编辑，冻结数据、上游、公共契约及根配置只读。执行锁定还原、Release 构建、全测和任务专项检查，记录平台、版本、基点、命令、退出码、证据、阻塞和下一步。分阶段本地提交，交集成人审核，不合并或推送。
```
