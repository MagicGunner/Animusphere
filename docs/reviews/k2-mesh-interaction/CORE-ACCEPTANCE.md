# K2-MESH-INTERACTION · P3 Core 独立签收

2026-12-09，P3 在 Windows x64 10.0.26300 核验 `codex/k2-mesh-interaction`。起始 SHA `cf9f84fc9bf65ad625ca267ef739b098adc1fed3`，产品与测试复验源码 `026298589cdeae62b2fe68cc5b689de5f5e824bd`，Core 交付与本轮 P3 实跑 HEAD `832e35b323b7263aa764f2d3c223542c2b6328a2`。

## 独立核验结果

- 逐一检查 Core 原始清单的 642 个文件，SHA-256 全部一致。原清单 SHA-256 `ec043c8a656c3217c67a0e788a452aa1aa30f1acf6f790dc36b03935a2d6e199`。冻结 G3-R DLL SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。差异复核覆盖现有几何契约、生成器、DOF 计数、任务测试及验证宿主，原内部准入保持在交付基线。
- 使用项目本地 .NET SDK 10.0.116、MATLAB R2025b、Python 3.11.2 在 D 盘新目录复跑。锁定还原、Release 构建与宿主构建均通过，0 警告、0 错误。既有测试 404/404，0 跳过。旧发布工程重开后，输入哈希及网格哈希与原证据逐字节相同。1 项 60 节点网格计数 240 阶，顶板增加后 61 节点、244 阶，与冻结上限 240 一致。窗口按钮的拒绝行为由 UI 阶段验证。
- 以冻结 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 的隔离归档生成独立参考。51/51 个样点及 510/510 个模态通过，最大相对根差 9.026e−10，最大左、右残差均 ≤3.264e−14，最小孤立 MAC ≥0.999999999999999。此次比较前缀均为孤立根，多维簇主角无适用样本。逐点复核 13 节点、13 条带、52 阶、无重复节点、单闭环接口共享及区域分段构成。本轮实际网格标识、节点、条带和 K/G 与交付记录逐点一致。
- P3 复跑文件清单 SHA-256 `51066139671172319860470981c71ba5b1cb1359f61b1aa5040f3d9ae98b85bd`。最长单点 286.475 ms，Job commit 峰值 170651648 B，LAPACK 工作区峰值 46912 B。 [运行命令](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-core-replay-832e35b/commands.log) · [逐点](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-core-replay-832e35b/final/points.csv) · [左右残差及网格标识](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-core-replay-832e35b/final/residuals.csv) · [复跑清单](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-core-replay-832e35b/files.csv)

## 允许接入的内部试算域

P3 接受逐区分段 Core 契约，并批准将以下同网格验证范围接入既有 ST170 内部试算准入。ST170×170 外 R40 的标准预设，t=2/4/6 mm，默认钢，S–S、m=1，归一化正 Mx 纯弯，默认精度与完整边界簇。仅 `flat-top=2`，其他三块直板各 1 段，每圆角各 2 弦。使用 `40 × 250^(i/16) mm`（i=0…16）的原 17 个离散点或沿用旧样点校验允许的严格递增子集。按同截面 ID 重建预设并核对模板、网格哈希、节点、条带及输入身份。保留原 1/2 网格通路和原有预算，其他网格或工况仍按既有准入拒绝。

由 Core 在原任务分支先提交最小准入接线，并验证原 1/2 网格仍可运行、签收 52 阶网格可运行、其他区域调整或工况继续拒绝。Core 完成后，UI 以该准入提交 SHA 在同一工作树顺序接手。实际 EXE 的编辑、保存退出重开、变网格结果失效与重算、截图及 Windows x64 ZIP 由 UI 阶段交付。网格收敛保持原 0.5% 目标和历史证据，生产锁沿用现有签署。

## 2026-12-10 · 内部准入接线复验与 UI 接手

P3 在 Windows x64 用项目本地 .NET SDK 10.0.116 复跑 `e0331a71d3d61c1fd7e1ecfd7d9e3faff401abb9`。锁定还原、Release 构建及测试、桌面服务检查宿主均退出 0，回归 404/404，零跳过。通过桌面 DI 和冻结 G3-R 原生 DLL 分别实算 4 mm 原 48 阶网格及 2/4/6 mm 的顶板加密 52 阶网格。每组取 40、10000 mm 两点，共 8 个认证点和 80 个模态。四份运行清单的实际输入、网格和提交身份与交付记录一致。12 个域外或身份用例拒绝且无结果，244 阶拒绝诊断明确显示上限 240，四组试算输入对生产服务均返回锁定。原 51 点、510 模态同模型数值签收继续适用。

UI 以 `e0331a71d3d61c1fd7e1ecfd7d9e3faff401abb9` 为正式起始 SHA，模型 GPT-6.2 Sol / High，复用 `codex/k2-mesh-interaction` 的 D 盘实体工作树。试算可用性取冻结输入的 `IInternalFsmAnalysisService.EvaluateAdmission` 判定，域外合法网格的编辑、预览和保存仍可用。最终窗口交互、跨进程草稿恢复、旧结果失效、按新网格实算及 Windows x64 ZIP 进入 UI 验收。

复验 `admission.json` SHA-256 为 `ef7608e82b5b2e82e939eed02b059910127c3d40d52b21ee9ca4cbbc39d136fa`。[P3 准入逐项结果](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-admission-e0331a7/actual/admission.json) · [Release TRX](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-admission-e0331a7/admission-release.trx) · [复跑日志](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-admission-e0331a7/commands.log) · [Core 交接](D:/00-Code/Animusphere-Worktrees/k2-mesh-interaction/Animusphere/docs/tasks/K/MeshInteraction/ADMISSION-HANDOFF.md)
