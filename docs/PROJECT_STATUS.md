# Animusphere 项目状态

## V1.0.1 Windows x64

[版本变更与使用范围](../CHANGELOG.md) · [通用弯曲数值验收](reviews/v1.0.1/generality.md) · [失败日志验收](reviews/v1.0.1/failure-log.md)。

## V1.0（Windows 受限范围版）已封版

本地标签 `v1.0.0-win-x64` 指向构建源码 `04c9841c09adbdff8e1a82e10620352938a66aad`。[验收摘要](V1-WINDOWS-ACCEPTANCE.md)记录本机 Windows x64 通过项，[使用说明](V1-WINDOWS-USER.md)列有开放范围。普通工具栏可运行已验证的弹性屈曲组合；240 阶和冻结 G3-R 继续生效，实际构件仍按已取证组合准入。已认证普通 FSM 模态可查看，L/D/G 族临界值尚无自动汇总。干净断网 Windows、macOS 和 Linux 为 NotRun。

ZIP 位于 `D:/00-Code/Animusphere-Evidence/releases/Animusphere-V1.0-Windows-x64.zip`，SHA-256 为 `c9789699a2babb4950f8ec4fc71d94af110d29ece8b03b07468bb95380d39f1c`。

## V1.0 集成试用历史

[集成候选](tasks/K/V1-Integration/ACCEPTANCE.md)已接通通用半波长和受限实长，加入长波导出修复和受控批量内核。局部证据保留 240 阶预算及原认证，公开生产入口保持锁定。批量窗口、容量专项和干净 Windows 部署仍在收尾。

## 当前开发 · 普通 FSM 正常流程与 ST170

[K2-ST170-PARAMETRIC](reviews/k2-st170-parametric/ACCEPTANCE.md)已接受 Windows x64 限域内部试用，P3 集成基线 `a7af47d26351f944dfb7b425094743eb0a04a2f5`，307/307 点及 3,075 根同网格对照。240 阶偏密方案在已测内部谷通过既定网格门槛，四个中波超差点以对称圆角增密通过 [P3 定点验收](reviews/k2-st170-mesh-convergence/ACCEPTANCE.md)，ST170 专项结案。下一批按 [V1.0 交付](V1-DELIVERY.md) 并行执行。生产入口保持锁定。

[K2-MESH-INTERACTION](reviews/k2-mesh-interaction/ACCEPTANCE.md)已正式接受 Windows x64 限域内部试用。逐区网格编辑、工程恢复和新网格绑定验证通过，计算准入仍按已签收 ST170 网格和工况。

cFSM 专项结案，本地标签 `k2-cfsm-basis-win-x64` 指向 `3ab1fd723ef1c8b3f683f3bf9519b799c21bbd64`。保持已验收的预设尖角等翼缘卷边 C 型、默认等向钢、S–S、m=1、40～10000 mm、归一化纯压或正 Mx，支持人工辅助与完整近根簇。普通 FSM 结果与分类的适用范围独立。[冻结接受](reviews/k2-cfsm-basis/ACCEPTANCE.md)

[K2-FSM-ENTRY](reviews/k2-fsm-entry/ACCEPTANCE.md) 已通过当前 Windows x64 主机限域内部试算验收。[ST170 数值可靠性修复](agents/K2-ST170-RELIABILITY.md)已签发。后续使用[新机工具链](DEV_ENVIRONMENT.md)。ST170 圆角编辑、J 组装及 G2/CERT/N2 矩阵证据继续复用，闭口轴弯和半波长结果按限域接受，网格收敛仍按已有签署的代表点与域边界追溯。现有主机 B 通过，干净断网 Windows 与 VCRUNTIME140.dll 待实证，生产入口保持锁定。

## K1 已签发 · B 干净环境复验 Deferred

B Windows x64 现有主机独立交付验收通过。干净、断网 Windows x64 客户机验证本阶段排期 Deferred，执行仍为 NotRun。系统 VCRUNTIME140.dll 在干净环境上的可用性待验，B 完整生产准入尚未签署。现有 EXE、B 候选源码与交接标签、SHA-256、独立报告和证据保持冻结。G3-R 继续通过既定公共契约使用。

K1 Windows x64 集成试用版已交付，源码 `273dc711be79668d5885cab5e45880b36ec0bd1d`，包及证据位于 `D:/00-Code/Animusphere-Evidence/releases/K1-Integration-273dc71-win-x64` 与 `D:/00-Code/Animusphere-Evidence/K1-INTEGRATION/273dc71-win-x64`。2026-12-08 用户反馈为“Windows 本机编辑流程试用无明显阻碍”，范围为编辑、预览和保存恢复。

K2-R1 Windows x64 内部验证已交付，受测集成提交为 `6f818a3c51f987cdc9f21ef0b60ac3ad63fec04a`。运行包为 `D:/00-Code/Animusphere-Evidence/releases/K2-Integration-6f818a3-win-x64.zip`，原验收证据为 `D:/00-Code/Animusphere-Evidence/K2-INTEGRATION/6f818a3-win-x64`。2026-12-08 用户反馈记录为「Windows 本机已试用，流程与交付说明一致」。既有窗口取消待补验、干净断网 Windows 客户机、Linux x64 和 macOS ARM64 NotRun 均沿用原记录。

K2-R2 Windows x64 内部试算已正式接受，受测集成提交为 `65ec263a581bede1c84802008fa114154b9e8a15`。2026-12-08 用户反馈为“R2 Windows x64 候选包已完成人工检查，未发现影响使用的问题”。交付 ZIP 为 `D:/00-Code/Animusphere-Evidence/releases/K2-R2-65ec263-win-x64.zip`，接受记录为 `D:/00-Code/Animusphere-Evidence/K2-R2-INTEGRATION/65ec263-win-x64/R2-ACCEPTANCE.md`。集成已完成工程重开修复，沿用原 340/340 回归、包内真实求解往返及独立数值对照。干净断网 Windows 客户机、Linux x64、macOS ARM64 保持 NotRun。

K2-R3 Windows x64 内部试算已交付。实机从交付 EXE 完成四工况、两种加载、曲线／三维联动，以及工程保存、完全退出和重开。受测源码为 `2753f1832a75ed20064093316366fa2e9a5c17ad`，包为 `D:/00-Code/Animusphere-Evidence/releases/K2-R3-2753f18-win-x64.zip`，证据为 `D:/00-Code/Animusphere-Evidence/K2-R3-INTEGRATION/2753f18-win-x64/ACCEPTANCE.md`。共同开工提交 `1a881a9472803f22c3de1ab5f12223af18b968e7` 的直接父提交是上述已接受 R2 源码。Core/UI 分驻独立 D 盘工作树。四工况为纯压、纯弯、压弯与拉弯，组合工况默认固定轴力，另提供同比例加载。345/345 测试与 180 根独立对照通过。干净断网 Windows 客户机、Linux x64、macOS ARM64 保持 NotRun。普通 FSM 与主轴按既定准入处理。[任务分配](NEXT_TASKS.md) · [K 任务书](agents/K.md)

## K2-R3 屈曲特征曲线补充交付

K2-R3 Signature Curve 补充包已通过 Windows x64 基础特征曲线验收。源码 `3f7084e186e9614775baffbe8014441d62e45689`，包 `D:/00-Code/Animusphere-Evidence/releases/K2-R3-Signature-3f7084e-win-x64.zip`，证据 `D:/00-Code/Animusphere-Evidence/K2-R3-SIGNATURE/3f7084e-win-x64/ACCEPTANCE.md`。对数扫描、最低有效正根、三种显示量、手动真实复扫与二维／三维联动已交付。固定 CUFSM 对照覆盖纯弯主扫描及四批局部复扫的 64 个实算点。

K2-R3 自适应特征曲线已通过当前 Windows x64 主机的内部试用验收。受测源码 `1cf7fcff4afad162e80a102cbe6c5189305d76ed`，交付 ZIP `D:/00-Code/Animusphere-Evidence/releases/K2-R3-Adaptive-1cf7fcf-win-x64.zip`，报告 `D:/00-Code/Animusphere-Evidence/K2-R3-ADAPTIVE/1cf7fcf-win-x64/ACCEPTANCE.md`。纯弯 C 型 40–10000 mm 采用 48 个初始对数点，自动加密为 80 点，窗口追加短波加密为 82 点。已核验完整和局部视图、窗口 CSV、二维及三维同源联动、保存退出后重开。冻结 CUFSM 逐点对照通过。纯压与两类轴弯已完成显示量及换算回归。普通生产入口保持锁定。

K2-R3.1 已通过当前 Windows x64 主机的限定内部试用验收。源码 `5139ca81df267c8c530366705888aa32e2ae2f06`，运行包 `D:/00-Code/Animusphere-Evidence/releases/K2-R3.1-5139ca8-win-x64.zip`，报告 `D:/00-Code/Animusphere-Evidence/K2-R3.1/5139ca8-win-x64/ACCEPTANCE.md`。四种工况共六条全曲线，固定与同比例加载分别求解，852 条最低有效正根通过冻结 CUFSM 独立对照。纯弯短、中波两谷完成半波长收敛，并以同几何的 3–6 等分做截面网格对照。10000 mm 长波端仍下降，仅登记搜索边界。普通生产入口继续锁定。

P3 已正式接受 K2-R3.1 Windows x64 限定内部试用版。发布源码、最终集成基线、354 个交付文件和 304 份证据见[正式接受记录](reviews/k2-r3.1/ACCEPTANCE.md)。用户已开始人工试用，逐项结果待补录。

P3 已签发 [K2-R3.2 长波专项](agents/K2-R3.2.md)。共用接口提交 `d887c1cdaa2caba27f63f2b7e5311bdd489e15e4` 通过 347/347 Release 回归并固定 Core/UI 本地分支。

K2-R3.2 Windows x64 已于 2026-12-09 正式接受。发布源和最终基线 `4a6cf2e296afe11a071c18e263d6305663526608`，锁定 Release 351/351、发布文件 373 个、实际窗口 7/7。普通内部半波长上限 10000 mm，24 段 360 点次保留 300 个认证点和 60 个未认证或初态拒绝点。见[正式接受与交付](reviews/k2-r3.2/ACCEPTANCE.md)。

## K2-R3.3 六站点分类证据

K2-R3.3 Windows x64 六站点人工辅助分类已于 2026-12-09 正式接受，最终受测集成 `eae939787c1dc4a29aeb0dca8ec484ffbc2ce92e`，Release 362/362，发布 EXE 六站点 18 个模态选择，实际窗口 7/7。普通 FSM 生产入口保持锁定。见[验收与可运行包](reviews/k2-r3.3/ACCEPTANCE.md)。[K2-CFSM-BASIS Windows x64 限域内部试用已接受](reviews/k2-cfsm-basis/ACCEPTANCE.md)，受测源码 `3ab1fd723ef1c8b3f683f3bf9519b799c21bbd64`。82 点回归工程已随包交付。普通 FSM 生产准入可独立准备。

[K2-SIGNATURE](agents/K2-SIGNATURE.md) K2-SIGNATURE 已有曲线功能可用，取消独立新增开发；必要交付收尾并入后续集成。核验时分支 `codex/k2-signature` 仍在签发基线 `eae939787c1dc4a29aeb0dca8ec484ffbc2ce92e`，工作区干净，无独立开发提交。保留任务树与原签发记录，独立任务未按原矩阵验收。

用户在 R3.3 Windows x64 实测普通 FSM 对数扫描 40～10000 mm、48 个初始点和 34 个加密点。P3 从当前发布 EXE 的运行窗口另存原输入和求解结果，核对 82 个 CertifiedModes 长度点、82 份原始模态数据、各轮点数 48/8/8/8/8/2，以及结果身份 `g3r-sweep-ed34d27063b044deafc17ea211c22b4a`。工程 SHA-256 `7084e5bc1295c9078dcdae5dcadc677ef70e60339bd49b17bf7a3021a7c04899`。[用户试用回归工程](D:/00-Code/Animusphere-Evidence/K2-CFSM-BASIS/R33-USER-SIGNATURE-82/r33-axial-long-82.animusphere)

K2-CFSM-BASIS 最终 Windows x64 包已加入完整工程并保留原站点样例。实际 EXE 的保存重开、CSV/JSON、同源选点与三维及域外诊断均已核验。

## B 最终交付验收记录 · 生产准入待离线实证

Windows x64 B 候选源码 `c10f2d15862a145c0f694b69ea7c788f6c4ab6ff` 和交接 `eaac2ac0b20640b577f1b6b241d65942c9dfca5c` 已分别以 `p3-b-win64-review-source`、`p3-b-win64-review-handoff` 冻结。交付包的 339 个文件逐项通过 SHA-256 验证，清单摘要为 `61bd2c08d93a7449d4049689b00517983e609f91f7131c4158b4c5dcd117f0eb`。

独立审查在现有 Windows x64 主机从原交付目录启动 EXE。实载 Native ABI v1、LP64、Job Object、超时及取消、隔离与显式恢复、Shell/Workspace/Storage 往返和结果锁，以及部署拒绝均取得实证。独立此前四次无参数启动退出 -1，后按 Windows 隐藏启动方式成功显示主窗口并正常退出 0，初始原因未确定。独立观察器初次工程重开未定位参考包，在包目录重跑后通过。保留所有初次和重跑证据。

独立报告、命令、退出码、截图与 93 个文件的 SHA-256 清单位于 `C:/Users/MissBlue/Documents/ChatGPT/光伏支架全栈软件设计/B-Production-c10f2d1-independent-win-x64-20261207`。总控的依赖清单、系统 PATH 限制复验、客体探测及可携带离线复验脚本位于 `C:/Users/MissBlue/Documents/ChatGPT/光伏支架全栈软件设计/Animusphere-B-WIN64-P3-Review`。独立报告 SHA-256 为 `7daea977fb5d105d97e521aaf2e40213a9db8c7ddd1e01ab7a8b75faa9bbd0e0`，独立证据清单 SHA-256 为 `e2750c00c358f2a2af6339d38b09ede4bfcab52e17f12315eac211ad41709d21`。宿主实跑确认使用系统 VCRUNTIME140.dll，干净主机是否预装该依赖尚待验证。

干净断网 Windows x64 实跑为 NotRun。按 [B 任务书](agents/B.md) 的离线实机门槛，P3 生产准入暂缓。B-K、K 及公开计算入口继续等待。Linux x64 和 macOS ARM64 为 NotRun。

## G3-R 冻结，B-PROD-WIN64 已签发

N2-R4 在 Windows x64 的隔离原型验收通过。冻结开发标签 `g3-r-win-x64-frozen` 指向 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`；签署基线 `p3-b-n-r4` 为 `73c06ce1c32413061c215a5b24ba9d61413fca33`。停止 G3-R 数学与 Resource Guard 研究。后续实际缺陷另案登记。B 生产准入待验证，普通 FSM 及公开主轴锁继续生效。

原始证据根目录为 `D:/00-Code/Animusphere-Evidence/N2/`。本次逐文件复核以下归档的字节数与 SHA-256。

|轮次与独立结果|归档子目录|文件数|all-files.csv SHA-256|
|---|---|---:|---|
|R1 Failed|`c615d53-win-x64-c13f5c76`|1,104|`b8bcbb1fa7ff2ba48fd26e3227a9fcaf4ea0b49c1dcbe65411489274297084d7`|
|R2 Failed|`22d32ce-round-2-win-x64-9874e19c`|1,137|`9032987f5fc8ab32e42024dd530bd6904d57332ea116401f913156aae3e93d92`|
|R3 Failed|`a882066-round-3-win-x64-7cbf4cdc`|1,890|`8351f0fb4b5c82cb13a7670f162a9f23d2c570699835dc6bb291b0d4f237edc6`|
|R4 初判 Failed，最终两次 Pass|`73c06ce-round-4-win-x64-32dfc4ff`|1,924|`0fd045d88db112278e1d98b47e13cf4d71a5c55210b7c1ea2464e017aa0c891f`|

R4 的完整报告为归档内 `README.md`（SHA-256 `91085d35f49641734a4926a46f48746fe4fc0c14b1834dbb5714456f77fb437a`）。`decision-first.json` 保留因九原对与一个对称对照的行数断言产生的初判；按输入哈希核对后，`decision.json` 和 `repeat-decision.json` 分别记录两份实载程序集的通过判决。完整命令在 `commands.jsonl`。首次三轮结论及第四轮全部中间结果均按原归档保存。Linux x64、macOS ARM64 为 NotRun。

[当前 B 签发与依赖](NEXT_TASKS.md) · [可运行桌面交付标准](agents/ALPHA3-DELIVERY.md)

## N2 第二轮完成 · 仅 Resource Guard 未通过

第二轮独立验收在 `7b12819afa4c88a3d68f79f6c8f660a61004e361` 交付。Windows x64 的 192 对数值、44,164 个精确有理端点和四类数学修复通过，完整验收因资源门槛为 Failed。剩余见证为 120 B 标量进程、5,200 B 显式阶段、32,768 B 进程启动上限和 100 ms 单次原生调用。Linux x64 与 macOS ARM64 环境 Blocked，用例 NotRun。总控已重新核验第二轮归档的 1,137 个文件，首轮报告和两轮证据均保留。

当前交付目标为 Windows x64 Alpha 3.1，Windows 的完整数值与资源验收仍待 G3-R 修复后的独立复验。Linux x64 与 macOS ARM64 的验收单独规划。[平台策略](adr/ADR-0010-p3.md)

仅签发 [G3-R Resource Guard 定点修复](agents/G3-R-RESOURCE-GUARD.md)。修复交付后由原 N2 会话独立复验，生产准入及计算解锁继续等待。

## N2 第二轮签发记录

G3-R 修复 `b4ecf61192b071c847106e5798c4dfd0948f48c8` 已核验。总控重跑 Windows x64 锁定还原、Release 构建与测试，292/292 通过。核对 21 个交付清单项、214 个外部文件、192 个参考谱输入身份及 44,164 个精确有理端点。交付包中的 G2 为 167 认证、7 不足、5 拒绝，J 为 10 个原对加一个对称化对照，C-R 为两个候选原对。上述结果用于交付核验，第二轮独立结论待出。

新基点为 `p3-b-n-r2` = `22d32ce0021a1462f170935a72e0c7558c6afb66`。首轮 Failed 审查提交及其 1,104 个归档文件仍完整。独立复验范围见[当前签发](NEXT_TASKS.md)。B、K 及计算解锁仍等待正式签署。

## N2 独立验收完成 · Failed

受测 B-N 为 `c615d537c5dba1efe34360f2db133b3f573c1ce8`。独立报告已提交到 `codex/n2` 的 `4859d3609b09facf7f35e4304a1ebdd3221b54d9`。Windows x64 复现退出 0，ABI/故障 33/33、边界 11/11、Release 292/292；独立复核发现三组全谱认证假阳性，一个实际官方开口例受影响。另有前缀误合簇、资源护栏与精确端点证据缺口。Linux x64、macOS ARM64 环境 Blocked，实跑用例 NotRun。生产可准入范围为空。

外部归档 `D:/00-Code/Animusphere-Evidence/N2/c615d53-win-x64-c13f5c76` 的 1,104 个文件已由总控逐项核对，`all-files.csv` SHA-256 为 `b8bcbb1fa7ff2ba48fd26e3227a9fcaf4ea0b49c1dcbe65411489274297084d7`。仅安排 [G3-R 定点修复](NEXT_TASKS.md)，B、K、自主 FSM 及公开主轴继续等待相应签署。

## 2026-12-07 · P3 接管记录

总控树 `D:/00-Code/Animusphere-integration-p3`、`codex/integration-p3` 核验时干净，HEAD 与 `p3-handover-base` 同为 `6788e104c4d0aca77995f77c181cfc1deaab2b59`。G3-R 现有树核验时干净，HEAD 与 `g3-r-base` 一致。Alpha 2 Windows x64 产品标签和便携入口 SHA-256 与签署记录一致，本次沿用既有实测。P2 工程验收仍开放。

当前仅 G3-R 可开工。N2、B、K 与产品端到端分别等待签发。优先评估开口截面的受限发布，独立验收、生产批准及产品实跑三项齐备后才开放。当前自主 FSM 和公开主轴入口继续锁定。[启动配置](NEXT_TASKS.md) · [路线](07-roadmap.md) · [准入决策](adr/ADR-0010-p3.md)

## 2026-12-07 · Alpha 2 Windows 内部便携版已交付，P2 工程验收开放

产品标签 alpha2-product-release 指向 f099bdeab41d452791b1b734e15c354c019fd544。Windows 实包已通过工程重开、双语草稿保护、官方数据 1000 对与 76000 分量及曲线/三维联动。A-01-R、G3、CERT-R 已按内部试验范围集成。普通 FSM 与公开主轴入口锁定。下一步仅 G3-R 已签发。[最终验收](reviews/alpha2/FINAL.md) · [P3 总控交接](handover/P3.md) · [试用方法](reviews/alpha2/PRODUCT-TRIAL.md)

以下各节保留历史阶段签发状态。

## A1 桌面试用已交付，P2 开放

[当前验收](reviews/alpha2/README.md) · [启动与限制](reviews/alpha2/TRIAL.md) · [任务分配](NEXT_TASKS.md) · [交付决策](adr/ADR-0009-delivery.md)

产品签发 A1。工程文件、参考浏览、同源联动和编辑器双语待完成。J-01 因果定位通过。CERT 边界误认证及实际闭口 C-C 拒绝交 CERT-R。B-L、B-G 分项签发内部双轴与隔离源码原型。N2、K 待签，普通 FSM 锁定。以下为历史快照。

## 2026-12-06 · 双线启动准备完成

产品已交付 Alpha 1。Alpha 2 调整为统一桌面、双语、工程管理及同源参考浏览。Alpha 3 才接经准入的自主 FSM。Beta 增加获准规范验算、报告及正式跨平台交付。**P2 核心工程验收开放**，原门槛、冻结数据、失败记录和计算锁不变。

本轮从本地 `alpha1-review-base`（`2f512e2`）核对 25 个干净工作树，无新增开发成果。只在 `codex/integration-p3` 更新文档。首批使用固定标签 `alpha2-plan-base`，未启动任务或创建工作树。J-01 的首个因果差异仍未定位，MATLAB 内部后端与原生原型均未获产品准入。

[双线架构](adr/ADR-0008-dual-track.md) · [数值研发与诊断](research/p2-route.md) · [版本路线](07-roadmap.md) · [正式任务与指令](NEXT_TASKS.md)

以下是既有验收记录，其中的排期与开工指令已由新批次替代。

## 2026-12-06 · Alpha 1 内部试用已交，P2 工程验收未关闭

[阶段报告](reviews/alpha1/README.md) · [试用清单](reviews/alpha1/TRIAL.md) · [问题表](reviews/alpha1/ISSUES.md) · [任务分配](NEXT_TASKS.md) · [数值架构](adr/ADR-0007-alpha.md) · [版本路线](07-roadmap.md)

- 独立集成树 `codex/integration-p3`，共同基点 `725b1e3`，软件 `0050a71`，试用审查与任务标签 `alpha1-review-base`。未推送或合入 master。
- Windows x64 自包含三程序可操作。真实截面、网格、属性与形心参考应力，独立合成曲线、冻结 MATLAB/合成三维演示。无跨窗联动或自主屈曲。主/L/M 回归 270/25/23，状态脚本 20 断言，三程序已实际启动。
- G2 离线 167 对满足请求、7 不足、5 不适用。J 组装回归通过，发现 J-01 闭口纯弯谱差异。A-01 符号研究通过，主轴生产锁保留。C-R、FC-B 为候选。B2 未审批原生原型，N2、K 与 27 组先导待验。969 组移至 Beta，E1 仍待实际输入。闭口弹性屈曲与分类分开，禁止未分类设计输入。

## 先前状态快照

2026-12-06 · 0.1.0-alpha.1 · schema 1.0.0。P2 分层集成，普通 FSM 工程验收仍未通过。Windows 桌面可运行真实网格输入预览。正式设计、规范承载力与求解入口保持锁定。

|领域|状态和下一步|
|---|---|
|E|同网格薄壁属性、形心几何轴应力与回算通过。A-01 主轴符号和角度仍 Blocked，待 N2 及工程签署。|
|H|四预设、网格显示、输入校验、求解锁定通过 Windows 预览。Z、几字预设及 Mac 实机交互尚待补充。|
|G1 / GR1|受限试验。GR1 修复 TinyMu 和 len_100，9 对矩阵前缀 82/82。96 阶闭口纯弯和 17/64 阶弱方向拒绝，正式求解 Failed。|
|N|独立分层复核已执行。71 个哈希匹配，轴压两项截簇，原坐标 QZ 存在大根误差及误计无穷。|
|平台|三平台托管 CI 通过。外部完整谱跨平台复核及 Mac 三维实机 Blocked。|
|ST170|969 个 ID 已登记，求解、收敛、分类和工程验收未运行。分类显示“未分类”，缺少独立分类验证。|
|E1|Blocked，须实际图纸、内力、焊缝及工程签署。|

## 首版范围

C、Z、几字、矩形及方管、大圆角闭口。ST170×170 外 R40 mm，t=2.0～6.0 mm 步长 0.1，实长 3000～9000 mm 步长 1000，S-S/C-C/S-C。纯弯 +1 kN·m 为 41×7×3=861，轴压 1 MPa 为 27，三档压弯为 81。压应力按纯弯峰值的 0.5、1、2 倍叠加。代表厚度、长度、精度、项集和补测按[验收文件](06-validation.md)。网格和纵向项分别加密，工程输入独立登记。

## 交接

[阶段报告及提交](reviews/p2/README.md) · [数值与许可决策](adr/ADR-0006-p2.md) · [任务分配](NEXT_TASKS.md)。G2 阶段一、C-R、FC、J 可并行，N2 与 K 等前置。分类研究独立于普通 FSM。保留 [P1](reviews/p1/README.md) 和 [P0](reviews/p0/README.md) 历史结论。
