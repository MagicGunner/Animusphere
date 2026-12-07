# Animusphere · B 架构集成

## B-PROD-WIN64 · 当前生产准入任务

执行方 Codex Astra。工作树 `D:/00-Code/Animusphere-b`、分支 `codex/b`。核对干净状态及 `HEAD = p3-b-production-base = 73c06ce1c32413061c215a5b24ba9d61413fca33`。本任务书取自 `D:/00-Code/Animusphere-integration-p3/docs/agents/B.md`。冻结原型、两份通过的 Release 实物和独立报告见[冻结登记](../PROJECT_STATUS.md)。正式结论须针对实际随产品交付的文件、真实调用路径及测得的适用范围。

|验收项|必须交付的证据|
|---|---|
|程序集一致性|从冻结源码、构建配置和依赖映射到产品包，列明项目、源差异、编译器、程序集身份、加载路径、文件 SHA-256。与 R4 两份实载程序集逐项比对。若封装、运行时或二进制不同，解释差异并在产品实际加载的程序集上重放相关强制回归。冻结算法作为只读参照。|
|Native 部署及 ABI|由交付目录在 Windows x64 实机离线启动，核对 DLL 及传递依赖、版本、许可、来源、固定加载、哈希、LP64 与三函数 ABI。记录 OS 实际加载文件；覆盖缺失、错版本、错架构、篡改及故障夹具隔离。装载失败须结构化拒绝。|
|Resource Guard 与 Worker|由产品发布目录的同一组合根、后端工厂及 Worker 入口发起内部验收请求，记录输入、实载模块、PID、Job 限额和全过程。复测启动及阶段预算、真实原生分配失败的状态和诊断、取消、单次/整对/批次超时、退出确认、隔离、旧请求/迟到结果及显式恢复后的健康请求。故障零发布；普通用户入口全程锁定。|
|Shell、Workspace、Storage|通过已交付 Shell 新建、编辑、保存、关闭并重开工程；Workspace 绑定后端能力、可用状态、结果来源和失效状态，Storage 往返保持输入、来源和锁。逐入口验证桌面命令、批处理、直接调用和工程重开均遵守锁，参考数据不冒充自主结果。|
|独立实机交付|锁定还原、Release 完整构建和测试。用打包的 EXE 在 Windows x64 实机启动运行，核验执行模块，对实际产品链路的正向、拒绝、故障与恢复分别留证。原资源/数学门槛沿用 R4，包含 192 组参考谱与 44,164 个端点。由独立审查人复核生产实物及试验，记录命令、退出码、差异、截图/日志和实测范围。|

本任务白名单为原 B 所有的共享项目、包锁与构建配置中本次必须的部署改动，`src/Animusphere.Cufsm/Numerics/` 的后端适配、Contracts 的兼容性接线、`src/Animusphere.Desktop/Bootstrap/` 和 Shell、Workspace、Storage 的必要接口接线，`tests/Animusphere.Cufsm.Tests/B/`、`docs/tasks/B/production/` 及 B 专项打包/实机验收脚本。保留现有三项目边界，平台加载与监督通过接口隔离。旧 G3-R/N2 证据、基准与原型只读。

交付 Windows x64 可运行接线验证版（EXE、完整运行目录、启动说明、SHA-256 清单、独立测试和实机报告）。内部见证使用受控测试输入与实际生产组件，公开自主 FSM 继续锁定。实际准入的后端版本、文件哈希、RID、截面/荷载/长度域、资源预算与域外拒绝由 B 和总控另行签署。提交后停止，B-K 及 K 开工须等该签署。Linux x64 和 macOS ARM64 记 NotRun。

推荐模型 `gpt-6.2-sol`，推理等级 `high`，分支 `codex/b`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为可先建骨架，冻结契约依赖 A，验证需 10.x SDK。
- 输入需求及 A 的接口发现。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付三项目、公共类型和架构决策。
- 只允许修改 根目录的 Animusphere.slnx、global.json、Directory.Build.props、Directory.Packages.props、NuGet.Config、.gitignore、.gitattributes、三项目的 .csproj 与包锁、src/Animusphere.Cufsm/Engineering、src/Animusphere.Cufsm/Contracts、src/Animusphere.Desktop/Bootstrap、.github/workflows、docs/adr、tests/Animusphere.Cufsm.Tests/B、docs/tasks/B。其他路径只读。
- 架构任务保留三平台契约断言和 CI，核心依赖检查通过，冻结单位与映射。当前 Windows x64 生产签署以本页生产准入边界为准。

## 当前生产准入边界

Windows x64 是当前唯一主交付 RID。生产准入须取得 Windows x64 的完整 N2 数值、资源安全与拒绝证据，核准该 RID 的原生装载、ABI、供应链、许可、哈希与离线部署，按实际模型及工况签署。其他 RID 各自取证后另签。Windows 加载与资源监督通过平台接口隔离，保留原生后端、依赖和资源监督的替换能力。[平台策略](../adr/ADR-0010-p3.md)

## 早期架构任务指令（历史记录）

```text
在本地 Animusphere 仓库执行任务 B（架构集成）。先读 AGENTS.md、docs/agents/B.md 和其中引用的规划。核对 Git 状态，从包含所需前置成果的提交使用独立工作树和 codex/b 分支。已有同名分支先核对，不覆盖。前置条件为可先建骨架，冻结契约依赖 A，验证需 10.x SDK。
仅建三个项目与契约、最小可启动桌面、真实架构断言和三平台 CI。锁定 SDK、包版本，明确 RID、DOF、单位与状态映射。不要实现计算算法。先与 A 对齐，再发布契约版本、构建与测试命令。
只修改任务书白名单。逐项报告验收证据、未执行项和阻塞。仅提交本任务到本地分支，不推送、不合并，不启动其他任务。
```
