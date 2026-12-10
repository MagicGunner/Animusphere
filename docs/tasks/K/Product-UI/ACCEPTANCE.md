# K2-PRODUCT-UI · Windows x64 阶段验收与集成说明

2026-12-10。工作树 `D:/00-Code/Animusphere-Worktrees/k2-product-ui/Animusphere`，分支 `codex/k2-product-ui`。开工时工作树干净，HEAD 与 `k2-v1-kickoff` 同为 `1fcd79a150965a7ee67041722de771d22aff074b`。

| UI 提交 | 内容 |
| --- | --- |
| `50143532c455ba16b258177f6a92afae16c36926` | 受控计算命令采用已有准入决定，显示真实进度与终态。当前结果显示运行 ID、后端、哈希和计算或恢复来源。 |
| `94a9d251727acc52070882965429603a897fdec4` | 区分构件实长未准入与半波长输入错误，标明 S–S／C–C／S–C 和预计阶数，澄清公开生产锁提示。候选 EXE 与此提交对应。 |

改动位于 [AnalysisModeEditorViewModel.cs](../../../../src/Animusphere.Desktop/Editor/AnalysisModeEditorViewModel.cs)、[EditorCatalog.cs](../../../../src/Animusphere.Desktop/Editor/EditorCatalog.cs)、[K2InternalAnalysisViewModel.cs](../../../../src/Animusphere.Desktop/Editor/K2InternalAnalysisViewModel.cs)、[EditorWorkspaceView.axaml](../../../../src/Animusphere.Desktop/Editor/Views/EditorWorkspaceView.axaml)及 [ShellStringResources.cs](../../../../src/Animusphere.Desktop/Shell/Localization/ShellStringResources.cs)。

## Windows x64 证据

平台 Windows x64 10.0.26300，PowerShell 7.6.9，Git 2.52.0.windows.1。使用 `D:/00-Code/Animusphere-Toolchain/dotnet/dotnet.exe` 10.0.116。

| 检查 | 退出码与观察 |
| --- | --- |
| `dotnet restore Animusphere.slnx --locked-mode` | 0。还原三个项目。 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | 0。最终 UI 代码 0 警告、0 错误。 |
| `dotnet test Animusphere.slnx -c Release --no-build` | 0。411 通过、0 失败、0 跳过。 |
| `dotnet publish src/Animusphere.Desktop -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=false -p:SourceRevisionId=94a9d251727acc52070882965429603a897fdec4` | 0。从提交的隔离归档发布，逐项比对桌面包锁原有内容哈希。工作树包锁未改。 |
| `Animusphere.Desktop.exe --verify-k1-core <output>` | 0。开口和闭口预设、自定义板件、材料／网格／边界草稿、旧工程兼容和保存重开。 |
| `Animusphere.Desktop.exe --verify-k2-r2-core <output>` | 0。原生求解和在装配进度回调取消。保存关闭重开后恢复同一摘要、原始索引和特征向量。加载绑定失效的存档需要重算。 |
| `Animusphere.Desktop.exe --verify-k2-r3-integration <output>` | 0。11 个工况，包含纯压、纯弯、压弯、拉弯，验证固定轴力及同比例、域内结果、负例和同源选点。 |
| `Animusphere.Desktop.exe --verify-b-production <output>` | 0。公开生产锁仍由既有服务和诊断执行。 |
| `Animusphere.Desktop.exe --verify-k2-r32-product <output>` | 2。恢复结果身份断言通过后，`axial-20k reopened CSV differs`。同一 SDK、原生 DLL 和命令在签发 SHA `1fcd79a150965a7ee67041722de771d22aff074b` 的自包含对照包也退出 2。该长波导出专项仍未通过。 |
| 阶段 ZIP 解包后 `Animusphere.Desktop.exe --smoke-test` | 0。核对清单覆盖的 288 个文件，每项 SHA-256 一致。 |

窗口实测记录如下。

- 首个 UI 提交的候选 EXE 中，使用 R1 卷边 C 型纯压示例，7/7 点可查看模态。点击曲线 `a=100 mm` 得到原始长度索引 1、模态 1、λ≈68.7921、Ncr≈21325.5 N、σcr≈68.7921 MPa。切换三维及截面视角后保持该特征对。另存、关闭工程并重开后恢复同一选点和三维模态。 [C 型窗口实算工程](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/checks/window-r1-100.animusphere)
- 最终候选 EXE 中，中文默认构件页显示 L=6000 mm、S–S、m=[1,2,3,4,5]，清楚显示构件工况未准入且运行禁用。切换英文后保持同一输入哈希及准入。打开随包 ST170 4 mm 示例，显示恢复来源，保留原 17 个半波长点。点击运行获得 17/17 点、170 个模态，状态为 `Analysis complete`。实算存档 ID 为 `g3r-6f2bf52194d3`，摘要为 `9a333905134deba4aa0a0e39b66938615207261e610f026f84972158edd1c672`。随后复制为自定义闭口截面，旧结果立即进入 Stale，曲线与三维按钮禁用，服务返回 `K2.NotSupported`。 [ST170 窗口实算工程](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/final-stage/checks/window-st170-t4.animusphere)
- 窗口按钮的中途取消为 NotRun。上述在计算进度回调取消由真实服务专项通过。干净断网客户端、正式安装、批算及 Excel 为 NotRun。

[专项命令及退出码](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/final-stage/checks/commands.jsonl) · [基线长波检查失败日志](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/checks/baseline-k2-r32-product/failure.txt)

## 阶段包

[Windows x64 ZIP](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/final-stage/K2-PRODUCT-UI-94a9d25-win-x64.zip) · [SHA-256](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/final-stage/K2-PRODUCT-UI-94a9d25-win-x64.zip.sha256) · [使用说明](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/final-stage/package/START.md)

ZIP SHA-256 `cee777ca0e35eb8e3b0e657ecf564bd8a02fce3a14d4180d2b061939cadfb304`。EXE SHA-256 `be2e1b0895dc34769e14f675d9e934a63f7fad48abe891762c963fd7e642ff8f`。复用已验收 Windows 包的 ABI v1 冻结 DLL，SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`，随包保留许可和示例。

## P3 集成依赖

- 通用 Core 已见 `0a4a2476ea4c3b6c4ccdb8c6b781cb9a80c470a5`，构件边界 Core 已见 `26acf0cdc9438cd75167e7d1f6298ba8814c6154`。两条分支尚无 P3 已签署的桌面运行服务增量。通用开口／闭口实际求解与构件边界实算在桌面均为 Blocked。当前包保留签发基线受控范围。
- 由 P3/B 在现有服务中接入各证据域并发布准入决定及诊断。建议由服务明确返回构件未覆盖或具体域外原因，避免实长任务收到旧半波长验证提示。实长结果须以 `PhysicalMemberLength` 返回，携带所提交的 L、端部及有序纵向项。当前 UI 在发布前核对这些值。接线后应实测 S–S、C–C、S–C 以及 240 阶拒绝、结果重建和工程恢复，再按证据决定生产准入。
- 普通 FSM 结果显示未分类及原因。R3.2 长波重开 CSV 一致性留给 P3 与导出负责人复核。正式包和批算／Excel 并入 [V1.0 交付契约](../../../V1-DELIVERY.md) 的集成与验收。
