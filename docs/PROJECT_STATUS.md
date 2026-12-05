# Animusphere 项目状态

更新于 2026-12-05。版本 0.1.0-alpha.1，契约和项目包 schema 1.0.0。当前可做算法研发。尚无 CUFSM 计算结果、真实工程验收或正式设计功能。P0 的官方 MATLAB 基准仍待 C，不能把集成完成视为 P0 全部验收。

## Git 基线

私有仓库 [MagicGunner/Animusphere](https://github.com/MagicGunner/Animusphere)。主工作树 `D:\00-Code\Animusphere`。本轮 fetch 后四个既有工作树均干净，所有本地分支与远程一致。A 仅有远程跟踪引用。依赖为 master 原基点 → A → C0，再分出 B 和 V。

| 分支或检查点 | 提交 | 审查结论 |
|---|---|---|
| master 集成前 | 295f427c2f56ad0ce732b0caa61359b38bd5138e | 保留原始历史 |
| codex/a | 54d2b071ae29beb496fc4faa17e036ac1abbdd80 | 静态审计已复验 |
| codex/c0 | ff9b43eb76237da5ef4265937d04239f5287b0d6 | Windows SDK、MATLAB 探测通过 |
| codex/b | dd740cbbb35e11e82addbe812b16ce6bce02b5fd | 原 27 项通过。公共契约在集成分支加固 |
| codex/v | 8e38518b09dec67fc642c75596f0ee4b4abaa689 | 仅纳入独立实验和证据。Mac 交互待验 |
| codex/integration-p0 合并点 | 41eb4f7 | 保留两条历史，尚有中央包冲突 |
| 集成代码复验点 | d9d09119193a3a1a5c8209322eb73e06905dd2e1 | 冲突已修复，三平台 CI 通过 |

此状态文档随交接提交进入主线。最新提交用 `git rev-parse origin/master` 查询，最新状态查 [master CI](https://github.com/MagicGunner/Animusphere/actions/workflows/ci.yml?query=branch%3Amaster)。新会话须 fetch 并比对 SHA，不以旧截图代替最新检查。

## 验证状态

[原 B CI](https://github.com/MagicGunner/Animusphere/actions/runs/47396968543) 的 Mac 作业未获 Runner，取消且无执行记录。[集成代码 CI](https://github.com/MagicGunner/Animusphere/actions/runs/47457153757) 的三个作业全部通过，无跳过。Windows 本地独立复测见[审查报告与原始数据](reviews/p0/README.md)。

| 平台 | 核心与契约 | 桌面组合根 | V 原型 |
|---|---|---|---|
| Windows x64 | 35 通过 | 自检通过 | 14 通过，合成窗口与性能复测 |
| macOS ARM64 | 35 通过 | 自检通过 | 14 通过。Mac 实机交互、Retina、性能 Blocked |
| Linux x64 | 35 通过 | 不在范围 | 不在范围 |

## 决策和未完成工作

[ADR 0004](adr/ADR-0004-integration.md)约束输入快照、材料与单位、DOF、分类和渲染。v1 不允许主轴弯曲输入进入求解，不允许分类自行授权规范验算。CPU 路线有条件适用于单构件不透明显示。V 不进入生产程序集。

| 风险或证据 | 状态 | 负责人和解除条件 |
|---|---|---|
| A-01 与搜索路径 | 未解 | C/E 固定实际文件、θ 单位及 M11 符号，用非对称例和内力回算核查 |
| MATLAB 官方基准 | NotRun | C 在隔离副本复跑，N 独立核对分层导出和单位 |
| 广义特征值 | NotRun | G 验证不定及奇异 Kg、有效正根、缺根、重根和残差，N 复核全谱 |
| 收敛与标准化对标 | NotRun | D/F/J/K/N 分别细化直段、角区与项集。保留 969 组和同离散荷载系数相对误差 ≤ 0.1% |
| ST170 闭口分类 | 未验证 | L/N 单独验证 fcFSM。未通过标未分类及原因，禁自动代入规范 |
| 三维实机与重构 | 部分受阻 | V 补 Mac 实机，F/K/M/N 验证真实三分量、生产 UI、自动降采样和动画 |
| 许可与分发 | 未放行 | O 核查字体、原生包、第三方 NOTICE 和上游资产 |
| E1 工程验收 | 待补 | 真实工程内力、图纸与独立复核另列。未验证不得标为正式设计 |

[下一阶段分配与可复制指令](NEXT_TASKS.md) · [换机指南](handoff.md) · [原始任务书](agents/README.md)
