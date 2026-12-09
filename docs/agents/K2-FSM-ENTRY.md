# K2-FSM-ENTRY · Windows 普通 FSM 用户流程

P3 于 2026-12-09 正式签发。执行模型 Codex GPT-6.2 Sol / High，分支 `codex/k2-fsm-entry`。从 `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-fsm-entry` 开工，起始提交 `3ab1fd723ef1c8b3f683f3bf9519b799c21bbd64`。D 盘入口联接到 Codex 管理的独立 Git 检出 `C:/Users/MissBlue/.codex/worktrees/animusphere-k2-fsm-entry/Animusphere`。共同基点为 [K2-CFSM-BASIS 冻结交付](../reviews/k2-cfsm-basis/ACCEPTANCE.md)。

## 现状与首阶段

DesktopCompositionRoot 为公开 IFsmAnalysisService 注册 LockedFsmAnalysisService，ShellCommandRouter 在实际快照上调用该服务的准入。编辑器 K2InternalAnalysisViewModel 使用 IInternalFsmAnalysisService 做已验证内部计算，由 InternalFsmPublication 校对认证、输入与结果身份后发布。因此已有结果可用，公开普通计算仍需 B 部署及产品范围签署。

当前授权交付可操作的 Windows x64 **限域试用流程**。在单工程编辑、校验、查看结果的常用位置，让用户发现并执行明确标注为“内部试算”的既有 K2 命令。沿用现有支持范围、K2 准入、结果发布与状态，用真实服务显示进度、错误、曲线、二维/三维入口、保存和导出。复用 Workspace 及既有命令，避免新增第二条求解或结果发布通路。普通 FSM 自身成功时 cFSM 未分类不阻塞结果。

公开菜单、工具栏、快捷键、直接服务调用及批处理继续按原生产锁处理。UI 不增加本机可改的解锁标志，不改变正式生产服务的注册和准入。未来正式入口由 P3/B 独立签署，签完后再由总控令公开单工程命令通过受准入的服务共用现有求解及发布链。批处理、公开主轴、域外工况分别签署。

## B 生产开闸依赖

B 主机交付验收已通过，干净断网 Windows x64 执行仍 NotRun，排期 Deferred，系统 VCRUNTIME140.dll 和干净客户机加载仍待实证，B 完整生产准入未签。后续须对实际候选包复验不依赖开发机 PATH/SDK 的安装与启动、Native ABI v1/LP64/清单/哈希、部署失败及拒绝、Job Object、实时预算/取消/超时/终止恢复，并签署实际开放的几何、工况和半波长范围。此门槛阻止正式入口开闸，内部试用包和 ST170 核心开发可先行。[B 任务书](B.md) · [现有证据](../PROJECT_STATUS.md)

## 写入责任与验收

- UI 文件限 Desktop 下 Shell/Views、Shell/Commands 及 Shell 中必要的 ViewModel/资源，Editor 下对应操作面、视图模型、帮助和中英文资源。仅按需补任务专名的 UI 检查和 docs/tasks/K/Entry。内部求解服务、正式 IFsmAnalysisService、桌面 DI、公共契约、项目格式、发布及共享接线由 P3/B 所有。需要跨界先交接；ST170 Core 独占闭口准入与内部服务相应实现。
- 最终 EXE 做同一 C 型输入的旧入口和新试用流程一致性验证，至少重跑原 82 点工程，核对提交输入、真实点、状态、原模态索引、曲线与三维、CSV/JSON、保存重开。改输入、在途取消、迟到结果、非法/域外输入和原生部署拒绝按现有语义验证。cFSM 关闭、无证据或不支持时普通曲线可用。公开菜单、工具栏、快捷键、直接调用及批处理应继续给出锁定状态。
- 输出本地受测 SHA、命令/退出码、实机截图、可运行 Windows x64 运行目录及 ZIP、SHA-256。P3 独立复核所有入口。封存的 393 项回归作为基线，受影响路径补跑。
