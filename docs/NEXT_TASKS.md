# 双线任务分配 · 2026-12-08

## 2026-12-10 · V1.0 三任务并行开工

[通用数值 Core](agents/K2-GENERAL-CORE.md)、[构件边界 Core](agents/K2-BOUNDARY-CORE.md)和[产品 UI](agents/K2-PRODUCT-UI.md)已签发。使用各自 D 盘实体工作树和共同签发标签。矩阵文件由构件边界 Core 独占，公共契约与公开服务由 P3/B 集中维护。[共享契约及交付门槛](V1-DELIVERY.md)

[ST170 四点独立审定](reviews/k2-st170-mesh-convergence/ACCEPTANCE.md)完成，专项结案。原阶段试用包继续使用。K2-BATCH 待公共计算服务接线稳定后集中交付。

## 2026-12-10 · K2-ST170-PARAMETRIC 已接受

[ST170 独立审定](reviews/k2-st170-parametric/ACCEPTANCE.md)接受标准 R40 的限域参数化内部试用，交付 Windows x64。集成基线 `a7af47d26351f944dfb7b425094743eb0a04a2f5`。已签发唯一的 [K2-ST170-MESH-CONVERGENCE](agents/K2-ST170-MESH-CONVERGENCE.md)，优先解决 240 阶约 632.46 mm 的四个剩余网格见证。独立资源评估保留为条件项。

## 2026-12-10 · 后续计算任务按计算域签发

采用[计算域与批量验证策略](COMPUTATION_DOMAINS.md)。后续任务以有共同数学条件的计算域及受影响代码为单位。参数组合纳入同一批量验证清单。K2-ST170-PARAMETRIC 的连续厚度、合法独立网格和可配置扫描已按上方范围接受。

## 2026-12-10 · K2-ST170-PARAMETRIC 已签发

[ST170 参数化内部计算](agents/K2-ST170-PARAMETRIC.md)从已接受的网格交互集成 0b35011fa707699d6e430f3645825388deb4856f 开工。分支 codex/k2-st170-parametric，D 盘实体工作树。先独立验证参数化准入、同网格一致性、离散收敛、认证和资源，再分批签收计算域。

## 2026-12-10 · K2-MESH-INTERACTION 已接受

[Windows x64 限域内部试用](reviews/k2-mesh-interaction/ACCEPTANCE.md)已完成独立验收。集成源码 0b35011fa707699d6e430f3645825388deb4856f，本地标签 k2-mesh-interaction-win-x64。已验证原 1/2 和仅顶板 2 段的网格。生产入口继续锁定。

## 2026-12-09 · K2-MESH-INTERACTION 已签发

[逐板网格编辑任务](agents/K2-MESH-INTERACTION.md)从 ST170 可靠性交付 HEAD 开工，使用独立 D 盘实体工作树和 `codex/k2-mesh-interaction`。Core 先交付预设逐区分段契约，UI 接续画布交互和工程往返。变网格实算按具体网格、工况与样点独立对照并签收。

## 2026-12-09 · ST170 数值可靠性修复已签发

[修复任务书](agents/K2-ST170-RELIABILITY.md)从 ST170 交付 HEAD 定点处理 61 个纯压拒绝、32 个固定轴力初态不确定、大圆角网格收敛和资源边界。续用现有 Core 工作树。新增验证使用[新机实际工具链](DEV_ENVIRONMENT.md)，保留冻结基准和历史失败证据。

## 当前签发 · 普通 FSM 用户流程与 ST170 闭口

共同基线为 [cFSM 限域试用冻结版](reviews/k2-cfsm-basis/ACCEPTANCE.md) `3ab1fd723ef1c8b3f683f3bf9519b799c21bbd64`，本地标签 `k2-cfsm-basis-win-x64`。cFSM 专项收尾，现阶段维持已接受的开口 C 型范围、完整簇与人工辅助。255 个包载荷和 84 个 P3 证据文件已逐项复核，393/393、独立数值与 82 点回归留存。

| 任务 | Codex 模型 | 本机开发入口与分支 | 本轮依赖 |
| --- | --- | --- | --- |
| [K2-FSM-ENTRY](agents/K2-FSM-ENTRY.md) | GPT-6.2 Sol / High | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-fsm-entry` · `codex/k2-fsm-entry` | [当前主机限域内部试算已接受](reviews/k2-fsm-entry/ACCEPTANCE.md)。正式入口须 B 干净环境证据及 P3 准入签署。 |
| [K2-ST170-CORE](agents/K2-ST170-CORE.md) | GPT-6.2 Astra / High | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-st170-core` · `codex/k2-st170-core` | 独立验证闭口的真实普通 FSM，先纯压及纯弯，再固定轴力和同比例两套轴弯。 |

两线以现有公共契约独立推进。P3 总控和常规集成使用 Sol High，数值 Core 使用 Astra High，UI 使用 Sol High。Extra High 仅用于复杂数学或关键独立验收。每阶段交付 Windows x64 可运行包。后续能力按计算域及数学模型变化签发。实际构件长度与多纵向项按相应范围验证。

## 后续任务签发默认分工

当前规则自 K2-R3.3-UI 之后的新任务起生效。[K2-R3.3-UI](agents/K2-R3.3.md) 已由 Antigravity 在原工作树交付。

- **UI** 默认使用 Codex GPT-6.2 Sol，推理等级 High。每项任务使用独立 Codex UI 会话和 P3 指定的 D 盘工作树，统一在 `D:/00-Code/Animusphere-Worktrees/` 下。优先复用现有组件、Core 返回的数据和仍适用的验收证据。复杂跨模块问题可由 P3 单独指定 Astra High，Extra High 不作为 UI 默认。
- **Core** 默认使用 Codex GPT-6.2 Astra，推理等级 High。负责数学定义、数值求解、cFSM 分解算法及分类指标计算。UI 负责交互、展示及相应验证。
- **P3 总控** 负责公共契约、文件责任边界、开发协调、集成和交付。共享契约变更统一由 P3 协调。复用现有主仓库和符合条件的任务工作树，验证覆盖本次变更及必要回归。
- P3 签发 UI 时直接给出适用于 Codex 的可复制启动指令，包含任务编号、GPT-6.2 Sol / High、独立 D 盘目录、分支、完整起始 SHA、任务书、写入白名单、可复用的 Core 契约、验收要求及本地交付项。

## 已交付 · K2-R3 Windows x64 内部试算

P3 于 2026-12-08 正式签发 K2-R3，Core 和 UI 已完成独立开发。P3 合入后已完成真实求解、实机操作与工程保存重启复验。交付源码为 `2753f1832a75ed20064093316366fa2e9a5c17ad`，报告为 `D:/00-Code/Animusphere-Evidence/K2-R3-INTEGRATION/2753f18-win-x64/ACCEPTANCE.md`。共同开工提交为 `1a881a9472803f22c3de1ab5f12223af18b968e7`（`codex/k2-r3-contract`），直接父提交为正式接受的 K2-R2 集成源码 `65ec263a581bede1c84802008fa114154b9e8a15`。共同提交使用 .NET SDK 10.0.115 通过锁定还原及 Release 构建，零警告零错误。

| 任务 | 执行方 | 分支 | D 盘实体工作树 |
| --- | --- | --- | --- |
| K2-R3-Core | Codex | `codex/k2-r3-core` | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r3-core` |
| K2-R3-UI | Antigravity | `codex/k2-r3-ui` | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r3-ui` |

两树的 Git 共用目录均为 `D:/00-Code/Animusphere/.git`，交接时工作区均干净、HEAD 一致。[共享契约、写入白名单及验收](agents/K.md#k2-r3--纯压纯弯压弯和拉弯)。Core 负责实应力及两加载路径，UI 负责四工况交互、应力和真实结果显示。P3 统一处理共享契约、持久化、集成及 Windows x64 可运行交付。普通生产入口与主轴按既定准入处理。

K2-R3 Signature Curve 补充包已通过 Windows x64 基础特征曲线验收。源码 `3f7084e186e9614775baffbe8014441d62e45689`，包 `D:/00-Code/Animusphere-Evidence/releases/K2-R3-Signature-3f7084e-win-x64.zip`，证据 `D:/00-Code/Animusphere-Evidence/K2-R3-SIGNATURE/3f7084e-win-x64/ACCEPTANCE.md`。对数扫描、最低有效正根、三种显示量、手动真实复扫与二维／三维联动已交付。固定 CUFSM 对照覆盖纯弯主扫描及四批局部复扫的 64 个实算点。

## 已交付 · K2-R3 自适应屈曲特征曲线

K2-R3 自适应特征曲线已通过当前 Windows x64 主机的内部试用验收。受测源码 `1cf7fcff4afad162e80a102cbe6c5189305d76ed`，交付 ZIP `D:/00-Code/Animusphere-Evidence/releases/K2-R3-Adaptive-1cf7fcf-win-x64.zip`，报告 `D:/00-Code/Animusphere-Evidence/K2-R3-ADAPTIVE/1cf7fcf-win-x64/ACCEPTANCE.md`。纯弯 C 型 40–10000 mm 采用 48 个初始对数点，自动加密为 80 点，窗口追加短波加密为 82 点。已核验完整和局部视图、窗口 CSV、二维及三维同源联动、保存退出后重开。冻结 CUFSM 逐点对照通过。纯压与两类轴弯已完成显示量及换算回归。普通生产入口保持锁定。

## 已接受 · K2-R3.1 数值可靠性与四工况验证

K2-R3.1 已通过当前 Windows x64 主机的限定内部试用验收。源码 `5139ca81df267c8c530366705888aa32e2ae2f06`，运行包 `D:/00-Code/Animusphere-Evidence/releases/K2-R3.1-5139ca8-win-x64.zip`，报告 `D:/00-Code/Animusphere-Evidence/K2-R3.1/5139ca8-win-x64/ACCEPTANCE.md`。四种工况共六条全曲线，固定与同比例加载分别求解，852 条最低有效正根通过冻结 CUFSM 独立对照。纯弯短、中波两谷完成半波长收敛，并以同几何的 3–6 等分做截面网格对照。10000 mm 长波端仍下降，仅登记搜索边界。普通生产入口继续锁定。

[正式接受与冻结记录](reviews/k2-r3.1/ACCEPTANCE.md)。本地发布标签 `k2-r3.1-win-x64` 对应受测源码。用户反馈已进入人工试用，逐项结果待补录。

## R3.3 与自主构基 Windows x64 内部版已接受

K2-R3.3 Windows x64 六站点人工辅助分类已于 2026-12-09 正式接受，最终受测集成 `eae939787c1dc4a29aeb0dca8ec484ffbc2ce92e`，Release 362/362，发布 EXE 六站点 18 个模态选择，实际窗口 7/7。普通 FSM 生产入口保持锁定。见[验收与可运行包](reviews/k2-r3.3/ACCEPTANCE.md)。[K2-CFSM-BASIS Windows x64 限域内部试用已接受](reviews/k2-cfsm-basis/ACCEPTANCE.md)，受测源码 `3ab1fd723ef1c8b3f683f3bf9519b799c21bbd64`。82 点回归工程已随包交付。普通 FSM 生产准入可独立准备。

[K2-SIGNATURE](agents/K2-SIGNATURE.md) K2-SIGNATURE 已有曲线功能可用，取消独立新增开发；必要交付收尾并入后续集成。核验时分支 `codex/k2-signature` 仍在签发基线 `eae939787c1dc4a29aeb0dca8ec484ffbc2ce92e`，工作区干净，无独立开发提交。保留任务树与原签发记录，独立任务未按原矩阵验收。

用户在 R3.3 Windows x64 实测普通 FSM 对数扫描 40～10000 mm、48 个初始点和 34 个加密点。P3 从当前发布 EXE 的运行窗口另存原输入和求解结果，核对 82 个 CertifiedModes 长度点、82 份原始模态数据、各轮点数 48/8/8/8/8/2，以及结果身份 `g3r-sweep-ed34d27063b044deafc17ea211c22b4a`。工程 SHA-256 `7084e5bc1295c9078dcdae5dcadc677ef70e60339bd49b17bf7a3021a7c04899`。[用户试用回归工程](D:/00-Code/Animusphere-Evidence/K2-CFSM-BASIS/R33-USER-SIGNATURE-82/r33-axial-long-82.animusphere)

K2-CFSM-BASIS 最终 Windows x64 包已加入完整工程并保留原站点样例。实际 EXE 的保存重开、CSV/JSON、同源选点与三维及域外诊断均已核验。

## R3.2 Windows 已接受 · R3.3 历史签发

| 任务 | 前置 | 交付 |
| --- | --- | --- |
| [K2-R3.2 长波屈曲完善](agents/K2-R3.2.md) | Windows x64 限定内部试用已接受 | 受控扩展、长波分支及状态核验、冻结 CUFSM 同模型对照与 Windows x64 内部试用包 |
| [K2-R3.3 cFSM 人工辅助分类](agents/K2-R3.3.md) | R3.2 已接受；共同契约与本地分支已固定 | 开口 C 型独立分解对照、人工判断界面与 Windows x64 内部试用包 |

P3 已签发 K2-R3.3-Core 与 K2-R3.3-UI。共同开工提交 `5412415d9065f7b61f33220d223cc949dc568446`，两条本地分支已固定；R3.3-UI 已登记在原 D 盘工作树，继续按其签发任务执行。见[任务书及启动登记](agents/K2-R3.3.md)和[公共契约](agents/K2-R3.3-CONTRACT.md)。

K2-R3.2 Windows x64 已于 2026-12-09 正式接受。发布源和最终基线 `4a6cf2e296afe11a071c18e263d6305663526608`，锁定 Release 351/351、发布文件 373 个、实际窗口 7/7。普通内部半波长上限 10000 mm，24 段 360 点次保留 300 个认证点和 60 个未认证或初态拒绝点。见[正式接受与交付](reviews/k2-r3.2/ACCEPTANCE.md)。

## 已接受 · K2-R2 参数化 C 型截面轴压试算

Windows x64 候选包 `D:/00-Code/Animusphere-Evidence/releases/K2-R2-65ec263-win-x64.zip` 已正式接受，受测源码 `65ec263a581bede1c84802008fa114154b9e8a15`。用户人工检查反馈为“未发现影响使用的问题”。正式记录 `D:/00-Code/Animusphere-Evidence/K2-R2-INTEGRATION/65ec263-win-x64/R2-ACCEPTANCE.md`。原候选报告、历史失败工程、归档与命令记录保留。干净断网 Windows 客户机、Linux x64、macOS ARM64 为 NotRun。

R2 开工契约 `df426b4fab5aa92f8695998e708ca51272ba62ee` 派生自 R1 交付 `6f818a3c51f987cdc9f21ef0b60ac3ad63fec04a`。Core 受测实现 `4c4b9afaa247ff9a08aadbd4e7ef2d2e1ef4cd30`，证据 HEAD `8e57f2dae95d3de42184f087a2831cc05c252e97`，UI `5f6658915fe77bf87f5a25e480e55e9ce4ac66e0`。R2 集成修复工程重开，原开发工作树保留。

## 历史签发 · K2-R1 Windows x64 内部验证

K1 已交付，实际源码为 `273dc711be79668d5885cab5e45880b36ec0bd1d`。2026-12-08 用户反馈为“Windows 本机编辑流程试用无明显阻碍”。K1 包及原验收证据留存。

K2 两任务从公共契约提交 `35b7a74fd2c9310b53936b38508b0263488be4f5`（`codex/k2-contract`，父提交为上述 K1 交付）开工。实体工作树均位于统一 D 盘池，C 盘绑定只作 Codex 入口。

| 任务 | 执行方 | 分支 | 实体工作树 |
| --- | --- | --- | --- |
| K2-Core | 新 Codex 开发会话（Sol High） | `codex/k2-core` | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-core` |
| K2-UI | Antigravity Gemini Neon High | `codex/k2-ui` | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-ui` |

[首轮工况、公共契约、数值门槛和写入范围](agents/K.md#k2-r1--windows-x64-首轮内部验证)。R1 已完成集成并签发 Windows x64 可运行内部包。B 的当前主机独立交付验收通过，干净断网客户机 Deferred / NotRun，VCRUNTIME140.dll 仍待干净环境验证。B 完整准入、B-K 与公开生产入口状态沿用现行签署。

## 历史状态 · B-PROD-WIN64 最终交付验收

B 候选包及交接已冻结。标签 `p3-b-win64-review-source` 指向 `c10f2d15862a145c0f694b69ea7c788f6c4ab6ff`，标签 `p3-b-win64-review-handoff` 指向 `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`。候选包位于 `D:/00-Code/Animusphere-Evidence/releases/B-Production-c10f2d1-win-x64`。

现有 Windows x64 主机实机独立检查见[项目状态](PROJECT_STATUS.md)。干净断网 Windows x64 客体为 NotRun，P3 暂缓签署 B 生产准入。后续在可用的干净离线宿主补齐原生依赖及实机链路证据后，再按 [B 任务书](agents/B.md)审定。B-K、K 和公开计算入口继续等待签署。Linux x64、macOS ARM64 为 NotRun。

## 历史签发 · B-PROD-WIN64 生产准入

G3-R 修复阶段结束。Windows x64 技术基线为 `g3-r-win-x64-frozen`，对应开发提交 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`；独立基线 `p3-b-n-r4` 对应 `73c06ce1c32413061c215a5b24ba9d61413fca33`。冻结范围、报告及逐轮证据摘要见[项目状态](PROJECT_STATUS.md)。真实缺陷另签任务、另存证据。

仅启动 **B-PROD-WIN64**。Codex Astra 复用 `D:/00-Code/Animusphere-b`、`codex/b`，从 `p3-b-production-base` = `73c06ce1c32413061c215a5b24ba9d61413fca33` 开工。执行本次 P3 签发的 [B 生产准入任务书](agents/B.md)，以总控树中的本次任务书为准。交付可运行的 Windows x64 后端接线验证版及独立实机报告。B 与总控书面签署通过范围后另签 B-K；[K 准备稿](agents/K.md)仅供准备。Linux x64、macOS ARM64 本轮 NotRun。

## 历史签发 · N2-R4 Windows x64 独立验收

总控授权原 Codex N2 独立审查人在既有 `codex/n2` 工作树执行 **N2-R4**。验收基线 `p3-b-n-r4` = `73c06ce1c32413061c215a5b24ba9d61413fca33`。受测开发提交 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`，直接父提交 `230baa09e08ce9558aecd161b09be7abccb692ea`。第三轮 Windows 独立判定为 Failed，剩余 P1-5 认证器隔离和 P1-3 原生分配失败诊断。前三轮报告、证据和标签均保留。

第四轮仅验 Windows x64；Linux x64、macOS ARM64 为 NotRun。B 生产准入、生产接线、K 及安全锁继续等待。[第四轮授权与验收清单](agents/N2.md#n2-r4-windows-x64-第四轮授权)

## N2-R3 Windows x64 独立验收签发记录

总控正式授权 **N2-R3** 在既有独立 `codex/n2` 工作树开展第三轮 Windows x64 验收。验收基线 `p3-b-n-r3` = `a88206665a3943b1437b34297bd566363a96cead`。受测开发提交 `230baa09e08ce9558aecd161b09be7abccb692ea`，直接父提交 `cd0f5b2d056e97c63ade258f709d9a055961ba7e`，均已核对。签发范围是独立复验，B 生产准入、K 及安全锁继续等待。

[第三轮授权与验收清单](agents/N2.md#n2-r3-windows-x64-第三轮授权) · [Resource Guard 任务书](agents/G3-R-RESOURCE-GUARD.md) · [平台策略](adr/ADR-0010-p3.md)

## G3-R Resource Guard 定点修复签发记录

N2 第二轮审查提交 `7b12819afa4c88a3d68f79f6c8f660a61004e361` 判定 Failed。192 对独立数值复核和四类数学修复已通过，剩余四项资源见证。仅签发 [G3-R Resource Guard 定点修复](agents/G3-R-RESOURCE-GUARD.md)，由 Antigravity / Gemini Pro High 在原 `D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r`、`codex/g3-r` 执行，基线 `g3-r-resource-guard-base` = `b4ecf61192b071c847106e5798c4dfd0948f48c8`。任务书规定逐项门槛、白名单和交付。修复后另签完整 SHA 交原 N2 会话复验。B、K 和生产解锁继续等待。

## N2 第二轮独立验收签发记录

G3-R 定点修复提交 `b4ecf61192b071c847106e5798c4dfd0948f48c8` 已通过交付核验。总控在原 `codex/n2` 专用工作树签发 `p3-b-n-r2` = `22d32ce0021a1462f170935a72e0c7558c6afb66`，并发回执行首轮的独立 Codex 会话。基点以首轮 Failed 审查提交 `4859d3609b09facf7f35e4304a1ebdd3221b54d9` 为第一亲本，以本次修复为第二亲本。首轮标签 `p3-b-n`、报告及归档保留。

第二轮使用独立运行目录、报告和归档。优先重放首轮五类失败见证，再按原门槛复核 192 组输入、完整有理端点、资源及平台证据，并重跑 ABI、边界与 Release 回归。证据写入 N2 白名单下的 `round-2/`；首轮报告不得覆盖。B 须等第二轮独立验收通过后另行签署，K 与安全锁继续等待。

## 首轮 N2 Failed 与 G3-R 定点修复记录

独立 N2 基点 `p3-b-n` 为 `c615d537c5dba1efe34360f2db133b3f573c1ce8`，审查提交为 `4859d3609b09facf7f35e4304a1ebdd3221b54d9`。在该提交读取 `docs/tasks/N2/README.md`、`cases.md`、`reproduce.md` 及 `benchmarks/reports/N2/witness.json`。Windows x64 的回归通过，独立认证判定 Failed。Linux x64、macOS ARM64 的环境 Blocked、用例 NotRun。当前生产可准入范围为空，B、K 和发布解锁继续等待。

**执行方 Antigravity / Gemini Pro High。** 复用 `D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r`、`codex/g3-r`，直接从干净的 `0b531c45e33d4340edb3570821decb69a8460b7f` 开工。保留 `g3-r-base` 和既有交付证据。沿用 [G3-R](agents/G3-R.md) 白名单，仅修改隔离原型认证及调用点，新增隔离回归和修复证据。发现起点不符或既有改动即停并报告。

|失败见证|本轮修复与验收|
|---|---|
|J_Official_len_100 最终左列超限，信封沿用变换前残差|用原 K、Kg 对所有最终返回的左右列重算并绑定残差和空间证据。保留第 70 根见证，超限则重算或结构化拒绝。|
|raw 与 average 闭口纯弯的远根右方向、无穷根左空间|用两份原对及各自 SHA 回归，核对第 89 根孤立 MAC 和精确左核子空间。要求全谱最终列逐项通过，未获证时零发布。|
|2×2 前缀内相邻根误合簇|请求一根和两根均回归。前缀内相邻关系须证明同簇或分离，未决则精化或拒绝。保留等号和跨界链。|
|预算护栏晚于分配，畸形尺寸抛异常，托管认证未受硬上限及批次截止约束|在复制或分配前校验形状、取消、阶数与预算；覆盖认证和原生进程、整批截止及结构化失败。复测 64 B 与畸形尺寸见证。|
|精确端点字符串被截断|以完整可往返的有理端点持久化，逐项复核原有二进制外包围、端点关系及 9,120 个原截断端点的精确恢复。|

先复现全部失败，再运行受影响的 G3-R 强制回归，记录原输入 SHA、关键信封、命令、原退出码和结果。保持原阈值、预算、冻结数据、生产求解器及两道安全锁。仅在原隔离分支本地提交后停止。总控另签新的受测 SHA 交给独立 N2 复验，复验通过前不签 B 生产准入。本次安排不启动修复会话。

## Alpha 3.1 产品交付要求

Windows x64 是当前唯一主交付平台。G3-R 与 N2 须完成该 RID 的原有强制实测和资源专项。B 仅在 Windows x64 证据齐备后签署该 RID 及获准工况。Linux x64、macOS ARM64 分别如实登记 Blocked / NotRun，后续独立安排实机与原生资源验收。其环境缺口只影响各自准入。[平台决策](adr/ADR-0010-p3.md)

G3-R 和 N2-R4 已结案。K2-R2 已接受，K2-R3 Windows x64 内部试算已交付。B 生产准入和最终产品签署用于开放正式入口。

待 K 经审查后另签产品 SHA，按 [Alpha 3 桌面交付任务书](agents/ALPHA3-DELIVERY.md) 验收。首包在已签署开口轴压域内完成自定义截面编辑、自主组装和求解、进度与错误显示、曲线与三维联动、工程往返及导出，含独立 CUFSM 对照。后续按[批次路线](07-roadmap.md)逐项扩域。每个通过独立验收的计算阶段交付 Windows x64 EXE、完整运行目录、启动说明、测试报告及 SHA-256。依赖签署、人工桌面实跑和产品证据齐备后方可交付。

## 2026-12-07 · P3 接管时签发记录

[签署交接](handover/P3.md) · [Alpha 2 最终验收](reviews/alpha2/FINAL.md) · [P3 准入决策](adr/ADR-0010-p3.md)

总控沿用 `D:/00-Code/Animusphere-integration-p3`、`codex/integration-p3`。接管基线 `p3-handover-base` 为 `6788e104c4d0aca77995f77c181cfc1deaab2b59`。当前只有 G3-R 可开工。其余路径及分支供签发时核对，完整 SHA 由总控届时书面确认。

|顺序|任务与执行方|基点、分支和开工条件|
|---|---|---|
|1|[G3-R](agents/G3-R.md) · Antigravity / Gemini Pro High|已签 `g3-r-base`。复用现有树，启动指令见下方。|
|2|[N2](agents/N2.md) · Codex Astra Extra High|待签 B-N。计划 `codex/n2`，须包含经审查集成的 G3-R、B2、A-01-R、J-R、CERT-R、G3、C-R、N2-PRE 所需材料。按原强制例全量复核，提交三 RID、实际原对、拒绝和逐域建议；白名单以 N2 任务书为准。|
|3|[B 生产准入](agents/B.md) · Codex Astra|待签生产准入起点。拟沿用 `codex/b` 的 B 职责，正式签发时核对既有树和明确白名单。输入为 N2 的独立通过范围、三平台证据及生产 ABI、供应链与部署审查。B 与总控批准生产接线、拒绝策略和授权域后签 B-K。|
|4|[K](agents/K.md) · Antigravity / Gemini Pro High|待签 B-K，计划 `codex/k`。D/E/F/J、双轴与生产后端均须具备相应范围证据。按任务书实现普通 FSM 编排、长度扫描、模态还原、取消和来源，保持发布锁。|
|5|Alpha 3 端到端 · Codex Astra 独立验收及集成|K 经审查集成后，另签产品完整 SHA。按 ADR-0010 实跑并交付通过的模型、工况及平台，书面授权后才开放相应自主入口。|

Codex Sol 负责调度、文档、Git 和常规审查。Codex Astra 负责架构、核心数学审查和正式集成。Extra High 保留给关键数值问题及 N2。Antigravity 负责开发和测试，Copilot 备用。独立且已签发的任务通常并行 2 至 3 项，本链按依赖顺序执行。

### G3-R 可复制启动配置

```text
执行方 Antigravity / Gemini Pro High。只执行 Animusphere G3-R。
工作树 D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r，分支 codex/g3-r。
在该工作树运行 git worktree list、git branch --show-current、git status --short --branch，以及 git rev-parse HEAD 'g3-r-base^{commit}'。两 SHA 均应为 d8f8ef602e5e1f96e194240f9c55e3b7224788e0。发现差异或已有改动先报告并保留现场。
先读本树 AGENTS.md、docs/agents/G3-R.md，以及总控树 docs/handover/P3.md、docs/reviews/alpha2/FINAL.md。按 G3-R 白名单把已验证的 CERT-R 认证接入隔离 C# 原型。先盲跑八个 G2 缺口、实际 J 闭口 C-C 原对和边界反例，再做原任务书全量及 ABI/故障回归。比较原字节、全谱、完整簇、原式残差、拒绝和资源护栏，逐平台记录实跑、Blocked 或 NotRun。
只写 experiments/G3/src/Animusphere.Experiments.G3/ 内认证逻辑及调用点、experiments/G3-R/ 和 docs/tasks/G3-R/；保留历史证据、原矩阵、冻结基准和产品锁。记录完整基点、提交、环境、命令与退出状态、证据路径和未通过范围。仅本地提交，交付即停，等待 B-N 签发。
```

## 历史任务分配

以下内容为先前批次记录。当前开工条件以本页首节为准。

### 后续任务调度（历史）

该历史批次的开发任务默认由 Antigravity 实施。Codex 负责架构决策、核心数学审查、独立数值验收、阶段集成和软件发布验收。Copilot 仅作备用。旧任务表的工具建议作为签发时记录保留。今后的 UI 和 Core 开工指令按[后续任务签发默认分工](#后续任务签发默认分工)执行。

已启动的 I、ALPHA-REF、ALPHA-UI、ALPHA-M、A-01-R、G3、CERT-R 沿用原安排。待各项交付后按产品与算法依赖分别审查。优先完成可试用的 Alpha 2 和普通 FSM 最小闭环，集中解决已支持工况中影响最低根、完整簇或发布资格的问题。域外工况显式拒绝，提速与高级分类分期处理。后端准入、独立验收和工程门槛继续按 ADR-0009 与正式任务书执行。


[七项正式启动指令与完整 SHA](reviews/alpha2/START.md)。七个 D 盘工作树及对应分支已就绪。

## 已签 B-G 与定点修复

总控签署本地标签 `alpha2-b-g`。G3 限 B2 审定的隔离源码，按 RID 先核许可证与闭包再装载。同步开 [CERT-R](agents/CERT-R.md)，Antigravity / Gemini Pro High，codex/cert-r，D:/00-Code/Animusphere-cert-r，仅改 experiments/CERT-R 和 docs/tasks/CERT-R。G3 完整验收须带 CERT-R。B-L 为 `0a8afda22e00dc294ea249cb67e44fcadeb69ae7`。见[阶段报告](reviews/alpha2/README.md)及[最新决定](adr/ADR-0009-delivery.md)。N2、K 继续等待。

## 已签产品基点 A1

本地固定标签 `alpha2-product-a1` 对应 A1。本签署覆盖下文历史待签表述。I、ALPHA-REF、ALPHA-UI、ALPHA-M 在该标签的完整 SHA 并行，核对总控指令及目录后开工。Shell 已在 Bootstrap 接线。使用现有 Workspace 端口，模块提供独立注册扩展及双语资源，最终统一由集成人接线。ALPHA-UI 负责补齐 H 的英文界面。保留求解锁。

## 已签 B-L

双轴契约 B2 7a62b96 的伴随字段与兼容性回归通过。总控签署独立本地标签 `alpha2-b-l`，A-01-R 可在其完整 SHA 上执行内部修复。保持主轴锁，验证退化拒绝、双轴回算及旋转。产品 A1 固定为 `c6516a971ad00937c5781f06a108c6ade80aaafa`。

## 原批次分配

只在用户单独启动时执行。代码起点 `alpha1-review-base` 为 `2f512e2c483a3642143f874a2aa59ea0f38317f9`。**首批基点 T** 是本地固定标签 `refs/tags/alpha2-plan-base` 所指的文档提交，与代码起点的源码、基准和依赖相同。新任务必须带上新任务书。不得移动两个标签。旧批次分配保存在 alpha1-review-base，旧指令停止使用。

## 开工顺序

- **产品**　T 上的 ALPHA-SHELL、ALPHA-I18N 并行。集成人独立审查并接线，签发 A1。I、ALPHA-REF、ALPHA-UI、ALPHA-M 在 A1 并行，各用端口测试。真实联动须等 REF + UI + M，工程往返另需 I。MAT-REF 可选，独立书面研究。A1 不依赖数值线。
- **算法**　T 上的 B2、J-R、CERT、N2-PRE 并行。B-L 为 B2 双轴契约签署后的集成 SHA，B-G 为隔离 ABI/许可/预算签署后的集成 SHA。分别触发 A-01-R、G3。G3 初期装载可先做，完整试验须等 CERT 与 J-R。B-N 包含合格原型、双轴、实际组装和独立候选复核材料，方可启动 N2。B-K 还须 N2 通过以及 B 与总控完成生产准入和接线。K 后另验端到端。
- A1、B-L、B-G、B-N、B-K 是待签的里程碑代号，不是 Git 引用。禁止猜 SHA、使用浮动 HEAD 或默认 master。某一任务失败只阻断其下游。分类、规范、E1 和 969 组单独跟踪。

## 正式任务与可复制指令

点击任务编号获取完整指令、白名单、阶段验收与停止条件。工具与模型为推荐，使用当日可用的同等级型号。分支前缀沿用已有任务约定，不代表执行工具。目录、分支均为预约，本轮未创建。独立审查人不得兼任同项实现人。

|任务|工具 / 模型 / 推理|分支|工作树|基点|
|---|---|---|---|---|
|[ALPHA-SHELL](agents/ALPHA-SHELL.md)|Antigravity / Gemini Pro · High|`codex/alpha-shell`|`D:/00-Code/Animusphere-alpha-shell`|T|
|[ALPHA-I18N](agents/ALPHA-I18N.md)|Copilot / Claude Sonnet · High|`copilot/alpha-i18n`|`D:/00-Code/Animusphere-alpha-i18n`|T|
|[MAT-REF](agents/MAT-REF.md)|Antigravity / Gemini Pro · High|`codex/mat-ref`|`D:/00-Code/Animusphere-mat-ref`|T|
|[I](agents/I.md)|Copilot / Claude Sonnet · High|`codex/i`|`D:/00-Code/Animusphere-i`|A1|
|[ALPHA-REF](agents/ALPHA-REF.md)|Antigravity / Gemini Pro · High|`codex/alpha-ref`|`D:/00-Code/Animusphere-alpha-ref`|A1|
|[ALPHA-UI](agents/ALPHA-UI.md)|Copilot / Claude Sonnet · High|`copilot/alpha-ui`|`D:/00-Code/Animusphere-alpha-ui`|A1|
|[ALPHA-M](agents/ALPHA-M.md)|Antigravity / Gemini Pro · High|`codex/alpha-m`|`D:/00-Code/Animusphere-alpha-m`|A1|
|[B2](agents/B2.md)|Codex Astra · Extra High|`codex/b2`|`D:/00-Code/Animusphere-b2`|T|
|[J-R](agents/J-R.md)|Antigravity / Gemini Pro · High|`codex/j-r`|`D:/00-Code/Animusphere-j-r`|T|
|[CERT](agents/CERT.md)|Antigravity / Gemini Pro · High|`codex/cert`|`D:/00-Code/Animusphere-cert`|T|
|[N2-PRE](agents/N2-PRE.md)|Codex Astra · High|`codex/n2-pre`|`D:/00-Code/Animusphere-n2-pre`|T|
|[A-01-R](agents/A-01-R.md)|Antigravity / Gemini Pro · High|`codex/a-01-r`|`D:/00-Code/Animusphere-a-01-r`|B-L|
|[G3](agents/G3.md)|Antigravity / Gemini Pro · High|`codex/g3`|`D:/00-Code/Animusphere-g3`|B-G|
|[N2](agents/N2.md)|Codex Astra · High|`codex/n2`|`D:/00-Code/Animusphere-n2`|B-N|
|[K](agents/K.md)|Antigravity / Gemini Pro · High|`codex/k`|`D:/00-Code/Animusphere-k`|B-K|

[总控集成](agents/INTEGRATION.md)使用现有树。无法解决的最小反例可按[独立研究](agents/RESEARCH.md)分别下发 RES-A、RES-B，限时停止并交 N2。保留已完成的 J、A-01、G2、C-R、FC、FC-B、H、L/M-Preview 与状态工具，不重复派发。

## 工作树与会话绑定

总控在用户明确开工后确认会话空闲、分支和路径。已有树须核对起点、分支、状态后复用，绝不覆盖。下列为人工绑定首批新任务的 PowerShell 示例，只改编号。在 AI 工具中打开已登记的本地目录，不再建立自动副本。受其他工具路径策略限制时停止自动创建，由用户在本机绑定。

```powershell
$id = 'ALPHA-SHELL'
$ready = @('ALPHA-SHELL','ALPHA-I18N','MAT-REF','B2','J-R','CERT','N2-PRE')
if ($id -notin $ready) { throw 'Wait for a signed SHA' }
$repo = 'D:/00-Code/Animusphere'
$name = $id.ToLowerInvariant()
$dir = "$repo-$name"
$prefix = if ($id -eq 'ALPHA-I18N') { 'copilot' } else { 'codex' }
$branch = "$prefix/$name"
$base = git -C $repo rev-parse --verify 'refs/tags/alpha2-plan-base^{commit}'
if ($LASTEXITCODE -or !$base) { throw 'Missing T' }
git -C $repo worktree list
if ($LASTEXITCODE) { throw 'Invalid repository' }
$existing = git -C $repo branch --list $branch
if ($LASTEXITCODE -or $existing -or (Test-Path -LiteralPath $dir)) { throw 'Check existing checkout first' }
git -C $repo worktree add -b $branch $dir $base
if ($LASTEXITCODE) { throw 'Worktree creation failed' }
git -C $dir status -sb
git -C $dir rev-parse HEAD
```

## 统一验收

以[工程验收](06-validation.md)、[数值路线](research/p2-route.md)、[双线架构](adr/ADR-0008-dual-track.md)和[交付制度](reviews/alpha1/BUILD.md)为准。所有任务白名单均排除共享项目文件、包锁、CI、参考源码和冻结基准。J-R、CERT、G3 仅在独立试验子目录按 B 审定范围管理试验配置。B2 独占核心契约与 B 架构测试，集成人按 B 职能独占 Bootstrap。桌面模块的双语资源和独立验证材料分别放本模块及本人报告目录，禁止为测试把 Avalonia 引入核心。跨界缺口提交建议，由所有者实施或另签。缺环境记 Blocked，未执行记 NotRun。

产品线每次集成须复验独立锁定机制和参考数据来源。算法线不因产品试用解除任何门槛。两线共享集成分支时，串行签署每次集成并注明独立父 SHA，另一线不得在未签署版本上接续。
