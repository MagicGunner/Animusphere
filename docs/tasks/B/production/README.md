# B-PROD-WIN64 接线实测与独立验收交接

## 签发与实物

|项目|记录|
|---|---|
|工作树|D:/00-Code/Animusphere-b，codex/b|
|P3 签发|794fbb1b03f29ec36f2745606ae28b145f0ba5d6|
|B 基线、N2-R4 基线|73c06ce1c32413061c215a5b24ba9d61413fca33|
|冻结 G3-R|f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea|
|包内编译源码|c10f2d15862a145c0f694b69ea7c788f6c4ab6ff|
|可运行目录|D:/00-Code/Animusphere-Evidence/releases/B-Production-c10f2d1-win-x64|
|独立审查输入|D:/00-Code/Animusphere-Evidence/releases/B-Production-c10f2d1-win-x64-evidence|
|平台|Windows x64 10.0.26300，SDK 10.0.115，实载 .NET 10.0.15。Linux x64、macOS ARM64 为 NotRun|

本报告记录 B 实施者的运行和可复查输入。B 生产准入、B-K 及公开入口仍待独立审查人与总控签署。N2-R4 通过结论适用于冻结原型。正式准入的模型、工况与长度域由后续签署确定。

## 产品接线

- `Animusphere.Desktop.csproj` 编译链接冻结 G3 源文件，其 Git 子树 `375bf74afe13853c62973f84c87d54ce108426a5` 与冻结标签一致。产品程序集为 `Animusphere.Desktop.dll`，SHA-256 `68f02397805985e431e673c5257324c5b314f56d655eecd51ace8f0ec869850a`。R4 常规和专项程序集分别为 `8008bc22e44451b5ecf0dccd2d49d0b2a3fc3f8f36a7274b632e7ccbc06943` 与 `9b7ca38a39eaa65ff449071ef4b4309c7d3ef23a1c203b888ceb34fe8b85af2a`。宿主、依赖和 PE 身份有差异，因此用实际包内程序集运行回归。产品包中的 EXE SHA-256 为 `cde5a88c19c6efece338631406ce0acef82523444dbb4e2fe26cbec343b874ac`。
- 桌面组合根注册 Windows 后端工厂，Shell 的能力诊断经 Workspace 读取受锁服务。包内 EXE 以固定 `native/win-x64` 路径启动同一主程序的 Worker 入口，以冻结 Resource Guard 监督。部署检查固定 R4 Native DLL 的 SHA-256、版本、位数、manifest 和路径。产品 Worker 只接受固定包内路径及正式 manifest。内置验收只执行固定解析算例。普通 FSM、公开主轴、应用设置、项目导入及工程重开均不能启用生产计算。
- Workspace 与 Storage 继续使用现有工程格式和可信参考结果往返。桌面实跑验证新建、编辑、保存、项目重开、结果来源、选点联动、导出和失效。B 后端验收结果留在包外报告，工程自主结果由 K 在授权范围内接入。界面保留既有 Alpha 2 锁提示文案，能力诊断显示当前候选后端与待准入状态。

## 实机验收记录

|检查|实物与结果|
|---|---|
|锁定构建|源码副本 locked restore、Release build、Release test 全部退出 0，292/292。J/A-01-R 分层 59/59。win-x64 自包含发布在源码副本扩充 RID 锁目标，原锁的包哈希逐项比较通过。详见证据目录 `commands.jsonl`、`B-Windows.trx` 和 `B-layers.trx`。|
|正常启动与界面|打包 EXE 无参数启动，窗口 Animusphere · Untitled，正常退出 0。另从交付目录运行 `--verify-product`，核对 1,000 个冻结特征对和 76,000 个自由度值，并保存界面截图及导出。见 `normal-launch.json` 和 `screenshots/`。|
|原生实物|包内 Native SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50` 与 R4 相同。PE 为 x64，ABI 为 0x00010000、LP64，导出仅 as_g3_abi_v1、as_g3_query_v1、as_g3_run_v1。系统组件与 MSVC CRT 由宿主提供，实载 `VCRUNTIME140.dll` 为 14.52.37029.0。冻结原生文件无 Authenticode 签名，当前包供内部审查。见 `native-pe.log`、`loaded-module-hashes.json`、包内 `notices/`。|
|装载拒绝|包外副本的缺 DLL、错误 ABI、错误 manifest 架构、篡改、实际 x86 文件替换和故障 DLL 替换六项均返回预期结构化拒绝，执行验收命令退出 0。见 `deployment-final/commands.jsonl`。|
|包内 EXE 的计算证据|同一组合根和 Worker 用 8 阶解析算例发布 1 个内部验证根 2.120614758428183，左右原式残差均约 1.51e-16。Windows Job 启动前读回 536,870,912 B 限额，解析对测得峰值提交 148,828,160 B。实际 OS 模块、PID、显式阶段与启动预算拒绝、取消、隔离、批截止、显式恢复与回收见 `backend/b-product-check.json`。首轮探针在取消后直接发起下一项，触发隔离，原失败保存在 `B-Production-ad1a975-win-x64-evidence/backend/failure.txt`。正式复验显式验证隔离和恢复。|
|同一生产程序集的故障回归|包外观察器按 SHA 确认使用包内相同的 Desktop 与 Cufsm 程序集。R4 独立判据重放 28/28，另 16/16 退回见证、28/28 资源专项、33/33 ABI/故障、16/16 边界。见 `replay-final/`。故障夹具只在包外观察器使用。|
|同一生产程序集的数值复核|192/192 通过。G2 的 179 对中 167 认证、7 正根不足和 5 护栏拒绝，J 原对 10 个、对称化对照 1 个、C-R 2 个。独立原矩阵比较最大全谱相对差约 6.62742e-7，最大左右原式残差约 3.75192e-12。44,164 个有理端点的规范流为 71350004a2c85c470a5dda57a802bd30c8f3528ce03582373439b8b9c6ae0298，与 R4 一致。见 `replay-final/pairs.json`、`compare192.log` 及 `endpoints.log`。|

包清单 `SHA256SUMS` 共 339 个载荷，已逐项核对，SHA-256 `61bd2c08d93a7449d4049689b00517983e609f91f7131c4158b4c5dcd117f0eb`。验收证据清单 `B-evidence-sha256.csv` 包含 7,742 个文件，SHA-256 为 `e6bfe4426d47fd7d69b815673e3a463dde71b305cb891c448d8cdd3fc5568960`。启动见 [START.md](START.md)。本机实跑使用包内运行时与本地依赖，未另行断开主机网络。干净离线主机复验与正式独立判定留给签署人。

## 独立审查复跑

在固定 B 提交的干净工作树执行，使用全新的包目录与包外证据目录。复现依赖本机 Win x64、锁定 .NET SDK、MSVC x64 运行时及现有 N2/G2 归档。Python 测试环境仅在包外使用，wheel 按 N2 清单校验后离线安装。实际产品运行无需 Python、MATLAB 或网络。

~~~powershell
pwsh -NoProfile -File scripts/Publish-BProductionWin64.ps1 -Revision c10f2d15862a145c0f694b69ea7c788f6c4ab6ff -Output D:/B-review-package -Evidence D:/B-review-host
pwsh -NoProfile -File scripts/Test-BDeploymentWin64.ps1 -Package D:/B-review-package -Evidence D:/B-review-deployment
pwsh -NoProfile -File scripts/Test-BProductionWin64.ps1 -Package D:/B-review-package -Evidence D:/B-review-replay
~~~

在发布目录人工复验分析菜单与工具栏锁、工程编辑及保存重开、冻结参考身份和数据失效，再对照上述包内执行证据。复核输入须带回正式的独立判定、实际签署工况范围及失败记录。
