# K2-PRODUCT-UI 收尾 · Windows 验证

2026-12-10。分支 `codex/k2-product-ui-finish`，初始工作树干净，基点 `a0c72d145d3d56950fcfbe69e3a2e93fc025b0f8` 与 `k2-v1-integration-work` 一致。

| 提交 | 改动 |
| --- | --- |
| `614162eb66ed5c3475474c405183d7f347bb8651` | 稳定导出 cFSM 选择身份，逐项保留 CSV 和 JSON 的重开前后输出。运行状态正文按当前界面语言生成。 |
| `63c8110d5d9ae78b8163f4904ca833a365d7ef1f` | 当前选点的 cFSM 证据读取期间禁用窗口 CSV／JSON 导出。R3.2 专项在重开前后显式读取真实选点证据。Windows 阶段候选对应此提交。 |

实现文件为 [CurveExporter.cs](../../../../src/Animusphere.Desktop/Curves/Model/CurveExporter.cs)、[CurveWorkspaceViewModel.cs](../../../../src/Animusphere.Desktop/Curves/CurveWorkspaceViewModel.cs)、[CurvesWorkspaceView.axaml](../../../../src/Animusphere.Desktop/Curves/Views/CurvesWorkspaceView.axaml)、[CurvesWorkspaceView.axaml.cs](../../../../src/Animusphere.Desktop/Curves/Views/CurvesWorkspaceView.axaml.cs)、[K2R32ProductCheck.cs](../../../../src/Animusphere.Desktop/Bootstrap/K2R32ProductCheck.cs)、[EditorCatalog.cs](../../../../src/Animusphere.Desktop/Editor/EditorCatalog.cs)及 [K2InternalAnalysisViewModel.cs](../../../../src/Animusphere.Desktop/Editor/K2InternalAnalysisViewModel.cs)。

## 重开差异及处理

- P3 首次复核已定位 `axial-20k` 的唯一差异为 `cfsm_selection.selection.ProjectVersion`。该版本继续参与工作区的实时选点授权。CSV 和 JSON 的嵌套 cFSM 选择只导出可随结果持久复核的身份。保留来源、数据集、模型、摘要、长度类型、原始索引、显示序号、原始模态号、簇／子空间身份和 cFSM 内容。JSON 顶层 `projectVersion` 仍分别记录重开前后真实工程版本。 [P3 独立复核](../../../reviews/k2-product-ui/ACCEPTANCE.md)
- 第一版修复使 `axial-20k` 通过，专项继续发现 `bending-valley` 的重开版本多了一条 cFSM 证据行。定位为选点后的异步读取完成时点不同。窗口现在等待读取结束，专项使用既有真实异步读取并校验完整 CSV、JSON 及同源原始特征向量。 [首次专项见证](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/checks/r32-product/bending-valley)
- 失效状态、取消和求解过程的本地化正文随语言切换。具体服务原因及底层诊断保留原文，便于追溯诊断码。

## 执行记录

Windows x64 10.0.26300，PowerShell 7.6.9，Git 2.52.0.windows.1，`D:/00-Code/Animusphere-Toolchain/dotnet/dotnet.exe` 10.0.116。

| 命令 | 退出状态与证据 |
| --- | --- |
| `dotnet restore Animusphere.slnx --locked-mode` | 0，三个项目锁定还原。 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | 0，0 警告、0 错误。 |
| `dotnet test Animusphere.slnx -c Release --no-build` | 0，421/421 通过，0 跳过。 |
| `dotnet publish src/Animusphere.Desktop -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=false -p:SourceRevisionId=63c8110d5d9ae78b8163f4904ca833a365d7ef1f` | 0，在提交归档中执行，逐项复核原桌面包锁内容哈希。 |
| `Animusphere.Desktop.exe --verify-k2-r32-product <output>` | 0，25 工况、425 长度点、3650 根记录。25 对 CSV 字节一致。JSON 只允许顶层实际版本随重开变化，其余字段逐项相等。校验同源选点、原始模态及 cFSM 选择。 |
| `Animusphere.Desktop.exe --verify-k2-r3-integration <output>` | 0，四工况、两种组合路径、同源曲线及计算取消。 |
| `Animusphere.Desktop.exe --verify-k2-r33-product <output>` | 0，cFSM 证据和人工备注、导出、工程重开。 |
| `Animusphere.Desktop.exe --verify-b-production <output>` | 0，生产锁和冻结后端校验。 |
| `Animusphere.Desktop.exe --smoke-test` | 0，从阶段 ZIP 独立解包运行，清单中 288 个文件的 SHA-256 全部一致。 |

[命令与退出码](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/verified/checks/commands.jsonl) · [25 个工况的导出摘要](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/verified/checks/r32-export-roundtrip.json) · [R3.2 完整专项摘要](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/verified/checks/r32-product/summary.json)

## P3 服务组合验证

在隔离归档中组合 P3 服务 `92897126f0855ea8923cede058de9b66d9b0cbd8` 与 UI `63c8110d5d9ae78b8163f4904ca833a365d7ef1f`。两组变更文件无交集。通过仅供验收的启动宿主调用真实桌面工作区、受控入口、原生 DLL 和保存服务，`Animusphere.Desktop.exe --verify-product-ui-finish <examples> <output>` 退出 0。

- Z 型纯弯真实半波长结果，所选点 a=10000 mm、λ≈37.8334，三维采样 2880 三角面。
- S–C 固定轴力加 Z 向弯矩实长案例，L=1200 mm、m=[1,2]，λ≈1006.6048，三维采样 11520 三角面。保存关闭重开后原结果摘要、选点及特征向量一致。
- 两个实算工程重开后 CSV 和 JSON 通过同样一致性检查。将实长项集改为 [1,2,3] 时，252 阶明确被 240 阶上限拒绝，旧结果变为 Stale 并清除选点。保留同一失效状态切换中英文，正文随语言更新。 [组合验证结果](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/p3-service-witness/record/summary.json) · [最小验收宿主](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/p3-service-witness/source/src/Animusphere.Desktop/Bootstrap/ProductUiFinishProbe.cs)
- 窗口取消复用 P3 的 124 阶在途取消和同输入重算证据。原候选的曲线点选、二维截面与三维视角实测沿用 [上一阶段验收](ACCEPTANCE.md)。收尾候选实看默认构件拒绝和计算状态标签。组合快照的窗口文件对话框自动化没有完成，实际构件的交互式二维／三维和取消按钮复验记为 NotRun。组合验证覆盖桌面模型和三维采样。正式部署和干净客户端仍待 P3/B 验收。

## 候选包

[Windows x64 阶段 ZIP](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/verified/K2-PRODUCT-UI-Finish-63c8110-win-x64.zip) · [SHA-256](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/v1-finish/verified/K2-PRODUCT-UI-Finish-63c8110-win-x64.zip.sha256)

ZIP SHA-256 `05af1dfa009ed2418572ab66fb90ce377366abb3c22e25901e25e5374ec5fcbc`。EXE SHA-256 `342553689e3df06e9bd31c5ac3aaf287e27aa26176961aacee87edab8db66501`。沿用已通过检查的 ABI v1 DLL，SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。P3 集成及生产准入仍遵循 [V1.0 契约](../../../V1-DELIVERY.md)。
