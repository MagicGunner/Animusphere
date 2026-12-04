# 任务 A 静态审计验收报告

2026-12-05，Windows x64。任务 A 的静态交付已完成。未运行 MATLAB、C# 算法、三维演示或工程验收。B、C0、V 均未执行。不存在可据此用于工程设计的计算结果。

## 证据

| 检查 | 实际结果 |
|---|---|
| 官方来源 | GitHub Git Commits API 与本地 rev-parse 的提交及树一致，见[快照记录](inventory.md) |
| 原件保护 | 在参考仓库执行 git --no-optional-locks status --porcelain --untracked-files=no，输出为空。HEAD 仍为 ab449ce。438 个受控文件全部匹配，未跟踪内容不在审计范围 |
| 可复现性 | 在 Windows 运行 audit.py 生成后又以默认只读模式运行。三表逐字节一致。其他平台未运行 |
| 函数与路径 | 251 个 MATLAB 文件、338 行索引、6 组同名文件。逐一核对具名记录源行以 function 开始。对两个分析文档的 53 个固定提交行号链接检查文件存在、范围有效 |
| 许可 | 1 个根许可保留，203 个源文件待按用途核查，1 个独立声明、125 个指南文件和 108 个其他文件暂缓引入。副本的 Git blob 为 90a47c2775649f0d10b16b89524ed2fe154e8b5a |
| 调用链 | [普通求解](fsm.md)覆盖原例、应力、端部积分、矩阵、约化和筛根。[模态审计](modes.md)覆盖 cFSM、fcFSM、三维插值及脚本写文件的副作用 |
| 提交边界 | 基点 295f427。0c9e62a 已推送快照及许可，3f6c1e6 已推送算法审查。验收提交以 git log 为准。仅 docs/upstream 和 reference/manifests 有改动，不合并到 master |

## 未解决事项

| 编号 | 风险与负责人 | 解除条件 |
|---|---|---|
| A-01 | C、E 核实同名函数与 M11 正号、角度单位 | 保存解析路径和哈希，非对称截面比较主轴与形心轴的节点应力、受压侧和内力回算。冲突未解前禁止认证主轴弯曲 |
| A-02 | C 核实官方脚本的单位及执行环境 | 授权 MATLAB 在隔离副本复跑，核查实际 +50 轴压和加密后网格。保留原值与可追溯的换算依据 |
| A-03 | G、N 核实筛根、漏根和病态情况 | 对照独立全谱、原方程残差、有效根数与成簇模态。保留原版输出和差异原因 |
| A-04 | L、N 核实圆角闭口分类 | ST170 各边界、角区及项集验证并获独立复核。否则标未分类，不自动用于规范验算 |
| A-05 | F、K、N 核实三维位移 | 未放大采样点与 MATLAB 对照，包含纵向、转角与非对称点，不能以截图代替 |
| A-06 | 维护者与 O 核实实际分发清单 | 保留原始许可，未查清的第三方文件不得复制、移植或打包 |
| A-07 | 工程负责人补充真实工程内力与独立基准 | 标准化算法验证和真实工程验收分别签署，不外推 |

## 在其他电脑复查

打开 [私有仓库](https://github.com/MagicGunner/Animusphere)，按[换机指南](../handoff.md)获取 codex/a。在工作树中执行以下检查。默认不写入原件或清单。

```powershell
git status -sb
git diff --check origin/master...HEAD
git diff --name-only origin/master...HEAD
git log -3 --oneline
python reference/manifests/audit.py "$env:CUFSM_ROOT"
```

主目录若在当前电脑重命名，任务工作树也随父目录移动。关闭所有写入者后按换机指南操作，在新主目录运行 git worktree repair .worktrees/Animusphere-a，再检查两个工作树。新电脑直接克隆为 Animusphere，无需沿用旧目录名。

## Antigravity 接续指令

以下为独立会话模板。仅在用户明确启动相应任务后使用。新工作树基点须包含任务 A 的验收提交。若尚未合并，可从 origin/codex/a 创建分支。不得因授权推送 A 而推送其他任务。

### C0 环境核验

```text
在 Animusphere 执行 C0。先读 AGENTS.md、docs/upstream/acceptance.md 和 docs/agents/C0.md。从包含 A 验收的提交创建独立工作树和 codex/c0。核查 .NET 10、授权 MATLAB 与三平台可用性，只写 docs/tasks/C0。不要安装软件、修改系统、运行上游批处理或输出密钥。记录命令、证据和阻塞项，本地提交后停止。
```

### B 骨架与契约

```text
在 Animusphere 执行 B。先读 AGENTS.md、docs/upstream/acceptance.md、docs/upstream/fsm.md 和 docs/agents/B.md。从包含 A 验收的提交创建独立工作树和 codex/b。仅按白名单建立 Animusphere.slnx、三个项目、公共契约和 CI。记录轴向、角度与 DOF 映射，保留 A-01 为待验证项，不实现算法。验证须用 .NET 10 SDK，缺环境明确报告。本地提交后停止。
```

### V 三维技术验证

```text
在 Animusphere 执行 V。先读 AGENTS.md、docs/upstream/modes.md、docs/04-visualization.md 和 docs/agents/V.md。从包含 A 验收的提交创建独立工作树和 codex/v。只在 experiments/V 和 docs/tasks/V 用合成网格验证 Avalonia 三维交互、遮挡和性能。试验项目使用 Animusphere 前缀。缺少 Windows x64 或 macOS ARM64 实机时标记对应项受阻。不要实现工程求解或改生产项目。本地提交后停止。
```
