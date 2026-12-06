# Animusphere · 待核验事项与风险清单

Alpha 2 新增风险为跨工程误挂参考振型、错列/单位、导入伪造资格、语言改变数值以及外部 MATLAB 环境。处置见 [ADR-0008](adr/ADR-0008-dual-track.md)。J-01 按[分层诊断](research/p2-route.md)追溯，算法风险独立于产品试用。

当前阻断项见[问题表](reviews/alpha1/ISSUES.md)。J-01 暴露矩阵范数接近却改变核维数的风险。精确惯性也只描述当前输入。任何选路、阈值或对称化不得掩盖输入差异。原生 ABI、Python/FLINT、传递依赖及商业分发按 [ADR-0007](adr/ADR-0007-alpha.md) 逐版本审定。

P2 新增风险见[反例证据](reviews/p2/README.md)与[准入决策](adr/ADR-0006-p2.md)。G2 处理弱 β、秩误判、微小后向误差掩盖前向误差和大阶认证，B 审 ABI、资源与分发。C-R 补齐截断簇，N2 独立验证。FC 核查角区、混合态和分类边界。Z 与几字预设、ST170 全量、A-01、E1 仍待验收。

2026-12-05 更新见[风险状态](PROJECT_STATUS.md)和[数值证据](reviews/p1/README.md)。R2026b 与 SDK 10.0.115 已可用，早期环境记录仅供追溯。G1 在 TinyMu 漏根、len_100 整组失败，正式接入受阻。A-01、E1、N、969 组、收敛、分类与三维实机限制均保留。

无待用户决定的规划阻塞项。以下记录区分已核实的环境信息、可调整默认值、后续必须取得的证据。任何缺口均按其实际影响范围记录。

## 规划时的历史快照

以下为早期记录。环境阻塞已由 C0 复核，现状见[项目状态](PROJECT_STATUS.md)。

2026-12-04 在本机核对 MATLAB 命令、常见安装位置和 R2025b 目录。PATH 无 matlab，`D:\Program Files\MATLAB\R2025b` 有版本文件，未发现 bin/matlab.exe 或 bin/win64/MATLAB.exe。许可和其他安装位置未知，不能据此判断未安装。未启动 MATLAB、未生成基准。原始结果生成与对标验收当前为 Blocked，数值测试 NotRun。

`dotnet --list-sdks` 列出 8.0.319、11.0.100，未见 10.x SDK。实施前核实或配置 10.x 与匹配运行时，避免用 11 代替版本锁定。未运行构建、三维性能或三平台测试。未确认可用的 macOS ARM64 实机。

## 风险与放行责任

| 事项 | 触发条件与措施 | 主责及验收点 |
|---|---|---|
| 授权 MATLAB | 无可用启动入口、许可或工具箱时，在有许可机器运行同提交并传回带哈希清单。原版结果缺失时只能做独立测试 | C0、C，P0 对标前 |
| SDK 与系统 | 锁 10.x SDK 与包版本。按操作系统、CPU 与渲染后端分别登记最低版本和实测环境 | B、V、O，P3/P4 |
| 源码与公式 | 固定提交，核对路径覆盖与上游已知错误。方法卡列原文件、函数与行号、文献、适用条件、单位、版本及独立证据。缺失处如实记录 | A、C、N，P0/P4 |
| 病态、漏根和近重根 | 检查尺度、机构、有效根数、原方程残差和子空间。必要时全谱复核。分类结论不得由根序推断 | G、K、N，P1/P2 |
| 网格和纵向项截断 | 直段、角区、项集独立加密，补高阶短波。预算耗尽标未收敛，不接受单次近似 | D、F、N，P2 |
| 数据量与并发 | 试算最大阶数和矩阵工作区。按块比较并限定并行度，追踪取消和批次遗漏 | G、M、N，P2/P4 |
| ST170 几何 | 算法试验按外包、等厚、同心、无焊缝建模。实际图纸及应力适用性在真实数据到位后核对 | D 与工程负责人，E1 |
| 模态分类 | 开口与闭口分别验证。ST170 证据不足标未分类和原因，可发布其他通过项 | L、M、O，P3/P4 |
| 三维 | 纵向缩放、转角方向、断环、端部翻转及显存泄漏分别测试。双平台性能不足调整后端 | F、V、M、N，P3 |
| 验收阈值 | 0.1% 用于相同离散的有效根。其他候选阈值、模态簇划分和资源上限按先导结果冻结 | 工程负责人，P2 |
| 工程数据与审核 | 工程内力、图纸及复核人待补。真实项目数据脱敏且默认不入 Git。未工程验证不得发布正式设计结论 | 工程负责人，E1 |
| 分发 | 仅个人和内部验证。逐包核对版本、许可文本、传递依赖与本机原生包。公开或商业分发前另审 | A、O，P4 |
| 外部求解与规范 | SAP2000 合同、V26 补丁版、规范正文与版本在各自阶段核实。首版不依赖这些资源 | 后续模块负责人 |

## 平台与许可证

| 候选 | 选择理由与发布前检查 |
|---|---|
| [CUFSM](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/LICENSE) | 根许可证 MIT。保留版权、许可及引用，逐项检查第三方脚本、图标和示例的分发权限。 |
| [Math.NET](https://github.com/mathnet/mathnet-numerics/blob/master/LICENSE.md)、[Avalonia 核心](https://github.com/AvaloniaUI/Avalonia/blob/master/licence.md)、[Open XML SDK](https://github.com/dotnet/Open-XML-SDK/blob/main/LICENSE) | 主项目 MIT，核对锁定版本、附加条款与传递依赖。Avalonia 商业组件另审。 |
| [xUnit](https://github.com/xunit/xunit/blob/main/LICENSE) | Apache 2.0，按版本处理许可证与 NOTICE。 |
| [LAPACK](https://www.netlib.org/lapack/LICENSE.txt)、[OpenBLAS](https://github.com/OpenMathLib/OpenBLAS) | BSD 类许可。若分发原生二进制，另审构建包、Fortran 运行库和线程库，核对整数宽度、列主序及动态加载。 |
| MATLAB 与 SAP2000 | 商业软件。MATLAB 仅供有许可的基准维护者使用。SAP2000 不随首版分发。 |

锁定 SDK 与包版本，生成依赖清单和第三方声明。依据 [.NET 生命周期](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)在 .NET 10 支持结束前安排迁移。依据 [Avalonia 平台说明](https://docs.avaloniaui.net/docs/supported-platforms)锁定最低系统版本。 内部验证版不做授权系统。优先选择允许商用的开源库。

Windows x64、macOS ARM64、Linux x64 在 [GitHub Actions](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)分别验证运行进程架构与核心结果。桌面发布先做 win-x64 与 osx-arm64 自包含包，实机断网检查字体、缩放、文件路径、权限、导出、签名及 macOS 公证。最低系统版本取 .NET 10、Avalonia、渲染后端实测支持范围的交集。Linux x64 验证无界面核心与测试。

[.NET 10 支持的系统](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)与实际渲染后端要求须同时满足。[CUFSM 原始许可副本](../reference/licenses/CUFSM-MIT.txt)仅约束对应上游内容。当前规划不替整个新项目选择对外开源许可证。
