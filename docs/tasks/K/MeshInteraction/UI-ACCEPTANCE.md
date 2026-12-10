# K2-MESH-INTERACTION · UI 交付

2026-12-10，Windows x64 10.0.26300，.NET SDK 10.0.116，PowerShell 7.6.9，Git 2.52.0.windows.1，Python 3.11.2。复用 `codex/k2-mesh-interaction` 的 D 盘独立工作树。开始时工作树干净，起始 SHA 为 `e0331a71d3d61c1fd7e1ecfd7d9e3faff401abb9`，发布源码为 `87fba20ead43a81edca39853a799df6995a17c09`。源码及验收记录均提交到本地任务分支。

## Windows x64 交付

解压 ZIP 后运行 `Editor/Animusphere.Desktop.exe`。包含启动说明、4 mm 旧版 1/2 网格示例、冻结 G3-R DLL 和清单。发布脚本由干净源码导出构建，随后加入本任务启动说明和原试用示例，重新生成包内清单和 ZIP。所有包内清单条目在最终 ZIP 的独立解压目录重算一致。 [ZIP](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/K2-Mesh-Interaction-win-x64.zip) · [SHA-256 文件](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/K2-Mesh-Interaction-win-x64.zip.sha256) · [启动说明](UI-START.md)

| 文件 | SHA-256 |
|---|---|
| ZIP | `5646ade694f6504426cc254cf0448cdb3b8d215cecd5dcf2d9e2e76f011c579c` |
| 解压后的 EXE | `7ffc8c918d456e4e0fb97fa03877c9d826ef2101cce046d82f8dc7d8094bfe87` |
| 解压后的冻结 G3-R DLL | `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50` |

## 实机验收

使用最终 ZIP 解压出的 EXE。2、4、6 mm 各自从标准 1/2 网格进入网格编辑，将顶板加至两段，然后在窗口运行、保存。左腹板、右腹板、底板和单圆角分别在下列实际窗口取证。三档均额外跑过逐区加减、连通性、最小值、撤销重做和域外保存重开的桌面状态回归。 [桌面状态回归](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/editor-regression-r2/editor-check.json)

| 验收 | 实机结果 |
|---|---|
| 独立操作与预览 | 2 mm 左腹板加到 2 段后右键减回 1 段。4 mm 右腹板单独加到 2 段。6 mm 左上角 2→3→2 弦，并独立加密底板。命中高亮覆盖完整区域。 [左腹板](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/06-t2-left-web.jpg) · [右腹板](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/04-t4-right-web-domain-reject.jpg) · [圆角](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/09-t6-corner-three.jpg) · [底板](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/10-t6-bottom-two.jpg) |
| 模式与历史 | 4 mm 在顶板一段执行右键减密，版本、有效结果和选点保持。6 mm 恢复默认后撤销回底板两段，重做回 48 阶和原网格哈希。退出后左键重新选取节点。滚轮从 100% 变到 115%，网格哈希相同。 [最小值](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/02-t4-minimum-current.jpg) · [重做](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/11-t6-redo-default.jpg) · [选择](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/24-exit-restores-selection.jpg) · [缩放](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/25-wheel-zoom.jpg) |
| 预算 | 5/10 工程为 60 节点、240 总 DOF、240 阶。尝试增加时显示 240→244，项目版本、网格哈希和空撤销栈无变化。历史 8/8 工程可由 256 减至 252 阶。反向撤销和恢复默认增加到 256 阶，保留 252 阶网格和撤销历史。 [240 阶拒绝](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/13-budget-exceeded-240-244.jpg) · [减密](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/21-historical-mesh-decreased.jpg) · [撤销](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/22-historical-undo-rejected.jpg) · [恢复默认](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/23-historical-default-rejected.jpg) |
| 域外草稿 | 4 mm 顶板与右腹板各 2 段时，`EvaluateAdmission` 返回 `K2.NotSupported` 和原诊断，计算按钮禁用。保存、退出 PID 8988，在 PID 16584 重开，恢复 14 节点、56 阶、两个覆盖项、相同网格哈希，撤销和重做为空。 [保存包](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/gui/t4-outside-saved.animusphere) · [重开](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/14-outside-fresh-process-reopen.jpg) · [进程记录](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/gui/process-restart.txt) |
| 结果失效 | 4 mm 旧包初次重开为 Current，原哈希 `eba5eba5c4a9…`。顶板加密后显示 Stale，选点清空，旧曲线、导出和 3D 不可用。域外保存包保有旧结果的独立过期标记和原绑定。 [旧包](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/01-t4-legacy-current.jpg) · [编辑后](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/03-t4-top-stale.jpg) · [旧曲线](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/15-stale-curve-export-disabled.jpg) · [旧振型](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/16-stale-mode3d-cleared.jpg) |
| 新结果重开 | 新进程重开三档顶板两段工程，均恢复 Current、13 节点的新 3D 及新网格绑定。6 mm 曲线显示 17 点并恢复选点。 [2 mm](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/18-t2-reopened.jpg) · [4 mm](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/17-t4-reopened-new-3d.jpg) · [6 mm](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/19-t6-reopened.jpg) · [新曲线](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/20-t6-reopened-curve.jpg) |

## 三档实际计算与身份核对

每档 17 个 S–S 单项正 Mx 样点、每点 10 个认证模态、52 阶。逐点验证包内输入哈希和网格哈希与结果清单完全相同，节点（含自由度约束）和条带与 P3 复跑完全相同，51 个特征向量条目的长度与 SHA-256 全部一致。编辑器沿用 G12 样点写法，与复跑样点按冻结的 `5e−12` 相对容差核对。51 个首根与 P3 已签收的独立参考对照，最大相对差 `9.026e−10`（向上取整）。全部 510 根与 P3 实际端复跑对照，最大相对差 `3.600e−10`（向上取整）。 [发布 EXE 保存包核验](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/gui/verified-runs.json) · [只读核验脚本](verify_gui_packages.py)

| t（mm） | 40 mm 首根 | 新网格 SHA-256 | 实际保存包 |
|---:|---:|---|---|
| 2 | 717.935312 | `3e72e376cb94f7a6892ee20ac5bb040354ac1358bc2a22ba2f160ad699cce65d` | [工程](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/gui/t2.animusphere) · [完成](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/08-t2-refined-solved.jpg) |
| 4 | 2675.613234 | `05afee0b5b3864d145d0eb3f2b70513fa61e918bfc6d87db2502060d0f0de330` | [工程](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/gui/t4.animusphere) · [完成](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/05-t4-refined-solved.jpg) |
| 6 | 5675.729668 | `97090d930b97230396c66c2d72bcc92db7fcc00cada2d32a4aab0fff30b85fa1` | [工程](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/gui/t6.animusphere) · [完成](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/screenshots/12-t6-refined-solved.jpg) |

## 回归和边界

- `dotnet restore Animusphere.slnx --locked-mode`、`dotnet build Animusphere.slnx -c Release --no-restore`、`dotnet test Animusphere.slnx -c Release --no-build` 退出均为 0。构建零警告、零错误，测试 404/404、零跳过。使用 [Publish-K1Win64.ps1](../K1Core/Publish-K1Win64.ps1) 和 `-K2R3` 发布自包含 win-x64 包，六项发布 EXE 回归均退出 0。临时 RID 还原锁由脚本核对。 [命令和状态](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/checks/commands.jsonl) · [TRX](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/checks/K1-Win64.trx)
- 使用 [Check.targets](Check.targets) 的绝对路径作为 `CustomAfterMicrosoftCommonTargets` 构建 Release 检查宿主。用 `Animusphere.Desktop.exe <目录> --ui <旧工程>` 验证逐区拓扑、工作区编辑次数、自定义板默认 1 段、保存重开及结果生命周期。按 [准入接线交接](ADMISSION-HANDOFF.md) 复跑 `--admission` 与旧包身份，均退出 0。生产服务检查继续返回 `WORKSPACE_ANALYSIS_SERVICE_LOCKED`，240 阶及冻结 G3-R 保持原值。 [专项源码](MeshEditorCheck.cs) · [专项结果](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/editor-regression-r2/editor-check.json) · [准入复验](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/host-admission/admission.json) · [旧包](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/ui-win-x64/host-legacy/legacy.json)
- 初次发布日志保留双语目录漏项和非法本地化键失败，修正后最终发布回归通过。包核验适配了 P3 证据与工程包不同的字段形状，并采用原准入样点容差。ST170 原 0.5% 收敛目标和 P3 数值证据沿用，闭口结果仍为未分类。生产锁与项目文件、包锁、核心和 CI 均保持原版本。
- 中键拖动及退出后右键拖动在代码中复用原平移路径，实机自动化未注入中键或右键拖动，记为 NotRun。Linux 和 macOS 桌面实机亦为 NotRun。

## 修改文件

- Desktop 编辑器的 `DesktopEditorViewModel.cs`、`PresetSectionEditorViewModel.cs`、`CustomSectionEditorViewModel.cs`、`EditorCatalog.cs`、`EditorLabels.cs` 和 `Views/SectionCanvasControl.cs`、`Views/EditorWorkspaceView.axaml`、`Views/EditorWorkspaceView.axaml.cs`。
- Workspace 的 `EditorDraftSnapshot.cs`。
- 本任务目录的 `Check.targets`、`MeshInteractionCheck.cs`、`MeshEditorCheck.cs`、`verify_gui_packages.py`、`UI-START.md` 和本记录。
