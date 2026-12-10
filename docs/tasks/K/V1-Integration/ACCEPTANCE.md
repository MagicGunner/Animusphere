# Animusphere V1.0 · Windows x64 受控集成候选

本地 `codex/integration-p3`。共同开发基线 `1fcd79a150965a7ee67041722de771d22aff074b`，三路交付已合入 `be9a250664f0de6feaa5299129631ebb9f778a00`，本包接线源码 `92897126f0855ea8923cede058de9b66d9b0cbd8`。三条原开发工作树和引用保持独立，历史证据只读。

| 任务 | 受测提交 | 交付提交与差异 |
| --- | --- | --- |
| General Core | `ba355f9cc74647f75b3e6060efc98ba919db2b02` | `54b364cd4c1572adbd93ea2d187a618107d066e2`，交接文本和审查打包工具 |
| Boundary Core | `37777ff639a6b862affb2364e38150f5d7af5a32` | `e57d04a76dfca10b13280f4715061dfd6a09a723`，交接、复跑及独立证据；78 项原始散列全部匹配 |
| Product UI | `94a9d251727acc52070882965429603a897fdec4` | `40123dd6382088d7c23517d6e56a23d83e277a79`，交接报告 |

各任务差异分别为 15、17、6 个文件，符合白名单且无重叠。开发侧共享契约、启动注册、存档格式、项目/包锁和冻结后端没有改动。P3 接线复用已注册受控服务及独立的公开锁定服务。P3 工厂和存档读取接通成员固定轴力，沿用现有字段并绑定实际输入指纹。冻结 G3-R 原生散列 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。

## 实测与交付

- 锁定还原、Release 无警告构建、421/421 回归、B 自包含发布、后端与产品冒烟、打包 EXE 旧四工况及两条加载路径专项均退出 0。按包内清单读回共 356 个 ZIP 文件，含 9 份可打开的示例。 [发布命令](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/publish-9289712/commands.jsonl) · [实际打包 EXE 检查](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/packaged-exe-checks.jsonl)
- 通用截面采用合法开口/闭口参数化准入。40～10000 mm、S–S 单项继续受控，当前开口可用已有自适应扫描，闭口先按签署范围固定采样。独立集成宿主用实际 DI 和原生 G3-R 完成自定义 Z 型 14 点与矩形管 4 点，每点 10 根，打包窗口也实跑了 Z 型 14 点并跟踪同一特征对到三维。[Z 型服务](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/service-v1/general-Z.json) · [矩形管服务](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/service-v1/general-Rect.json) · [Z 型窗口](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/window-z.jpeg)
- 实际构件受控服务仅试用 Boundary Core 已取证的 65 个预设组合，包含真实安全拒绝，要求 k=3、完整簇和全阶 ≤240。集成实跑 600 mm C 型 S–S、C–C、S–C，每点 3 根；256 阶分配前拒绝。1200 mm S–C 固定 1000 N 增弯在独立工作区中保存并重开，保持实长、端部、项序、输入哈希、模态向量和摘要，打包窗口可重开并重新计算该样例。实际构件精度和纵向收敛未按全域签署。[256 阶拒绝](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/service-v1/member-256.json) · [固定轴力往返](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/service-v1/roundtrip.json) · [实长窗口](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/window-member.jpeg)

[Windows x64 ZIP](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/Animusphere-V1-Integration-9289712-win-x64.zip) · [SHA-256](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/Animusphere-V1-Integration-9289712-win-x64.zip.sha256)

## 未达标与后续

复用 General Core 的 53 个认证点、533 根及 414 项开发回归。14 个定长未达标由 10 个细网根差超限、3 个长波固定轴压力点无可比较最低根及 1 个位移 MAC 未达标构成。6 个内部谷在倒数第二轮的谷位变化超限，最后一轮单独达标，仍保留失败状态。8 个实际正根低于请求 10 根的 Z 型同比例拉弯、全拉零正根、预载区间覆盖 1 和 240 阶矩形管超时均保留各自诊断和零模态。当前证据未认定新的通用组装算法缺陷。[逐点及拒绝](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/final/points.csv) · [网格](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/mesh.csv) · [扫长](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/scan.csv)

容量专项复用 Boundary Core 的 67 点证据和 600 mm S–C 192→256 阶、首根下降 19.33% 见证。3000～9000 mm 实长、各端部高阶原生认证与收敛留在隔离任务。K2-BATCH、长波导出与诊断收尾已按依赖启动。窗口取消已有 P3 独立实测。当前包的批量／Excel、R3.2 完整长波回归、干净 Windows 和公开生产准入等待各自的交付及独立签署。[窗口取消](../../../reviews/k2-product-ui/ACCEPTANCE.md) · [收尾任务](../../../agents/K2-V1-FINISH.md) · [实际聊天调度](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/dispatch.json)

## 第二个集成候选

源码 `f1a57aa2cce08382b4de01d2f8959f2c4af6d628`，继承第一候选的通用与构件数值服务。已合入 Product UI 收尾 `2a543eec61693a43e97ca9e54cc573056bdd7afa` 和 K2-BATCH 内核 `3d4ef786da1e34f251965508523ec670da31aa59`。长波导出保存稳定 cFSM 选择身份，在加载当前选点证据期间等待导出。JSON 顶层继续记录真实工作区版本。两项修复与核心数值范围的变化独立。

批量执行器注册到实际桌面 DI，复用受控单算。独立主机以注册实例实跑 8 项，6 项认证覆盖 10 个站点，2 项按现有构件域拒绝。取消只保留已完成项，同一服务重试成功。混合与取消样本的 Open XML 校验零错误，Excel/CSV 逐字段一致，进度和诊断留存。批量结果示例随包，桌面批量面板和干净无 Office 客户机待验。现有生产公开入口保持锁定。[批量独立运行](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/registered-batch/results/evidence.json) · [批量验收与复跑](../../../../tests/K2-Batch/README.md)

锁定还原与 421/421 Release 回归、B 后端和产品验证、解包启动均通过。ZIP 含 360 个文件，已读回逐项验真。ZIP SHA-256 `08810841ee0063a7112014f05cc0a9be73246caee67fec135eb567d573394621`。[更新的 Windows x64 ZIP](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/Animusphere-V1-Integration-f1a57aa-win-x64.zip) · [发布记录](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/publish-f1a57aa/commands.jsonl) · [解包启动](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/unpack-f1a57aa-smoke.json) · [收尾 UI 的 25 工况导出](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/verified/checks/r32-export-roundtrip.json)

同一集成 EXE 的 R3.2 试验全部退出 0，25 工况、425 点及 3650 根，重开 CSV 字节一致，JSON 校验除顶层实际工程版本外全部相同。普通半波长上限仍为 10000 mm。当前解包候选的 R3.3 选点与工程往返专项也退出 0。[集成 R3.2](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/packaged-r32-f1a57aa/summary.json) · [解包 R3.3](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/packaged-r33-f1a57aa.json)

批量原聊天已切换到同一 D 盘工作树的新阶段，起点 `f1a57aa2cce08382b4de01d2f8959f2c4af6d628`，继续完成受控窗口入口。客户端实际配置为 Sol High。容量工作树与聊天保持单一写入任务，所有高阶实证均在隔离路径，不修改现有上限。Windows 正式准入仍需干净客户机。

## 容量专项复核

`codex/k2-matrix-capacity` 交付 `88419d8f9676644a2ae650f576566ee80ec423a5`。P3 逐项复核了 422 份原始证据及白名单。81 次试验中 65 次取得全谱证书，另有 8 次超时、5 次阶段资源拒绝、2 次阶数拒绝和 1 次预载失稳。生产源码和冻结 DLL 无变化。

600 mm 开口 S–C 的独立首根从三项 192 阶到四项 256 阶下降 19.33%。扩大隔离预算后，512 阶试验通过，原对认证使用冻结规则，候选来自托管 G1，耗时 31.96 s、峰值提交内存 204.3 MiB。9000 mm 的 S–C 同截面 384、512 阶均达到 120 s 截止，未发布结果。3000 mm 的 S–S 有代表性反例，独立谐波窗口内第 30 项控制，前四项会高估最低值 10.93%，冻结原生在稀疏 192 阶项集中复现该根。当前 P3 接受容量评估与反例，生产仍使用 240 阶；原生后端高于 240 阶和更高容量尚未签署，适用域不得由试验托管证书外推。[隔离交付](D:/00-Code/Animusphere-Worktrees/k2-matrix-capacity/Animusphere/docs/tasks/K/Matrix-Capacity/HANDOFF.md) · [P3 散列复核](D:/00-Code/Animusphere-Evidence/K2-V1-INTEGRATION/capacity-audit.json)
