# K2-MESH-INTERACTION · P3 阶段交付与独立验收

2026-12-10 在 Windows x64 10.0.26300 接受限域内部试用。集成及正式包源为 `0b35011fa707699d6e430f3645825388deb4856f`，本地标签 `k2-mesh-interaction-win-x64`。总控原基点 `c143f1d969659bdfa77ba70fcf1a54a299068cb4`，UI 起始 `e0331a71d3d61c1fd7e1ecfd7d9e3faff401abb9`，原发布源 `87fba20ead43a81edca39853a799df6995a17c09`，原验收提交 `964de27097f8a279da02ddd72163f89490e41724`。最小手势修复和回归为 `504f4e9e6cc85439738b2fd01a12ee6d67763308`。合入 P3 时保留三份有冲突的 P3 历史任务文档版本，其余集成产品源码与修复提交一致。

## 原 UI 证据与本次补验

- 原包 ZIP、351 个载荷、冻结原生 DLL 和 25 张实机截图复核通过。用原任务只读脚本重新核对三档保存工程的 51 个样点、510 个认证模态、向量与输入/网格身份，复用已签收独立 CUFSM 对照。51 个首根最大相对差 9.026e−10，510 根相对 P3 实际端复跑最大差 3.600e−10。原图覆盖板件与圆角独立调整、最小分段、撤销重做和恢复默认、合法域外保存重开、240→244 阶拒绝、过期曲线和三维隔离、三档真实重算及恢复。 [原 UI 验收和证据](../../tasks/K/MeshInteraction/UI-ACCEPTANCE.md)
- 原实机包将右键按下立即解释为减段。修复后，网格模式的右键单击在释放时减一段，达到拖动阈值则平移且保留网格。实际 Windows Avalonia 窗口内的路由事件探针验证左/右单击、轻微抖动、丢失捕获，另验证网格模式内右键和中键拖动、退出模式后的右键拖动。三次拖动均改变两个视图坐标，网格编辑次数保持不变。拖动使用进程内事件补验，发布 EXE 另用桌面鼠标直接验证左右单击。 [手势证据](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-integrated-service-0b35011/gestures/gestures.json)
- 从最终 ZIP 新解包启动，打开 4 mm 原工程。左键仅将顶板加至两段，显示 13 节点、52 阶、Stale 和空选点。右键减回 48 阶，撤销减段后回到 52 阶。窗口原生求解 17 点、170 模态，验证新运行清单提交与输入和网格身份、保存工程的顶板覆盖和旧证据一致性。完整退出并重开，恢复同一运行 `g3r-5acdccbbd74c`、第 3 个长度点模态 1，三维显示 13 节点，半波长约 79.76 mm、λ≈1560.62。 [集成包实算工程](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-integration-0b35011/t4-integrated.animusphere) · [重算截图](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-integration-0b35011/mesh-p3-0b35011-resolved.jpg) · [新进程三维截图](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-integration-0b35011/mesh-p3-0b35011-reopened-3d.jpg)
- 用本机 SDK 10.0.116 锁定还原、Release 构建、Windows 自包含发布、6 项发布 EXE 检查均退出 0，404/404 回归无跳过。集成版进程内手势、UI/持久化、桌面准入三个专项也均退出 0。域外几何仍可编辑预览和保存，现有 240 阶上限、冻结 G3-R、试算准入与生产锁保持原签署。闭口未分类，0.5% 网格收敛目标及原失败证据仍适用。 [发布命令](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-integration-0b35011/release-checks/commands.jsonl) · [专项日志](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-integrated-service-0b35011/commands.log)

## 正式 Windows x64 包

正式 ZIP SHA-256 `8c07dddb8d60c05b886e41026bf4a710039384a93302935c0f12dd2bda936ee7`。清单 351 项经新解包逐条重算，EXE SHA-256 `f8a205635f910ef50842e12fd788a500cfbac41fc7420d258dc0c3a6c5433510`，原生 DLL 与旧认证 SHA 一致。解压整个包，执行 `Editor/Animusphere.Desktop.exe` 或 `Editor.cmd`，打开 `examples/ST170-R40-t4.animusphere`。干净断网 Windows、Linux、macOS 为 NotRun。 [Windows x64 ZIP](D:/00-Code/Animusphere-Evidence/releases/K2-MESH-INTERACTION-0b35011-win-x64.zip) · [SHA-256 文件](D:/00-Code/Animusphere-Evidence/releases/K2-MESH-INTERACTION-0b35011-win-x64.zip.sha256) · [包复核记录](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-integration-0b35011/package-verification.json)
