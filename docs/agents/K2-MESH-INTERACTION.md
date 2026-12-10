# K2-MESH-INTERACTION · 截面逐板网格编辑

P3 于 2026-12-09 签发。独立 D 盘实体工作树为 `D:/00-Code/Animusphere-Worktrees/k2-mesh-interaction/Animusphere`，分支 `codex/k2-mesh-interaction`，完整起始 SHA `cf9f84fc9bf65ad625ca267ef739b098adc1fed3`。基线包含 ST170 可靠性产品提交 `11983a6f5857d846a2e03b4fdd2ddef79e1ecdf1` 及其验证交付。Core 由 GPT-6.2 Astra / High 先行。P3 核验并记录 Core 交付 SHA 后，由 GPT-6.2 Sol / High 在同一任务工作树接手 UI。两阶段依次写入。锁定工具链见[本机开发环境](../DEV_ENVIRONMENT.md)。

## P3 Core 已签收 · UI 已获准接手

Core 几何契约交付 HEAD 为 `832e35b323b7263aa764f2d3c223542c2b6328a2`。P3 于 2026-12-10 独立复验并签收准入接线 `e0331a71d3d61c1fd7e1ecfd7d9e3faff401abb9`，此提交为 Sol / High UI 正式起始 SHA。复用本任务工作树与分支，沿用已签收的原 1/2 和仅顶板 2 段的内部试算范围。[P3 独立签收与实算复验](../reviews/k2-mesh-interaction/CORE-ACCEPTANCE.md)

## 现状与获准的最小契约

- `CustomPlateLayout` 的 `SectionPlate.Subdivisions` 和 `CustomPlateDraft` 已支持每块自定义直板的独立分段和存档。该路径沿用现有 UI/视图模型更新命令与 `CustomPlateMesher`。原始节点/条带手工网格保持现有编辑语义。
- 预设的 `PresetSectionParameters` 只有全局 `StraightSubdivisions` 和 `CornerSubdivisions`。增加一个只读可选映射 `RegionSubdivisions`，键为当前模板现有的稳定 `SectionStrip.RegionId`，值为 ≥1 的分段数。缺项取原全局默认值。有圆角时按各圆角 ID 解析弦段数。无圆角的模板不接受不存在的圆角键。键按 Ordinal 比较，诊断并拒绝未知键或非法数值。等于默认值的项无需存储，属性缺失或为空时保持旧构造接口、旧网格、旧哈希及旧工程读取行为。
- 只在现有 `PresetSectionMeshGenerator` 向直段/圆弧生成器传参处选择有效数量，并按各区域有效值执行现有长度及几何校验。继续由 `SectionMeshBuilder` 生成、验证并计算身份，沿用现有连接节点和闭合端处理。使用现有 `SectionMeshGrouping` 定位到板件或整个圆角。相邻区共享接口节点，区域外的空间几何、分段参数及连接关系保持一致。节点或条带编号可以按原确定性生成规则变化。
- 在 `EditorDraftSnapshot` 的预设草稿捕获与恢复中追加同义可选字段，省略空值。继续由现有项目包保存草稿和已生成网格，不增加第二套网格模型、文件旁路或版本分支。进程重启须恢复真实编辑参数，其中自定义板使用现有分段字段。读取旧包时按原参数重建，并验证无编辑的旧模型/网格身份一致。
- 通过轻量拓扑与 DOF 计数核对候选修改，复用装配的 DOF/约化规则与 `G3BudgetV1.MaxOrder`。分别显示节点数、总 DOF 和按当前获准分析设置估算的约化阶数。240 阶及其他冻结预算沿用原值。提交增加前检查，超限反馈原阶数、预计阶数和上限，拒绝的操作不写草稿、不进撤销栈、不使结果失效。历史 8/8 等超限网格允许手工减密。恢复默认清除预设覆盖并回落到该工程的全局参数，自定义板回到原默认 1 段。如果这会把网格增加到 240 阶之上，保留当前网格并提示选用已有较低密度预设。正常编辑操作中不暗中改其他板件。验收覆盖 240→244 和用户可见的超限原因。

## 阶段范围与责任白名单

1. **Core/API**：仅修改 `src/Animusphere.Cufsm/Contracts/GeometryContracts.cs`、`src/Animusphere.Cufsm/Geometry/PresetSectionMeshGenerator.cs`，以及确有需要时的同目录 `SectionMeshBuilder.cs` 和 `SectionMeshGrouping.cs`。仅允许复用/暴露无矩阵分配的既有预算计数，涉及其他共享文件时由 P3 协调。新增测试限现有测试项目的任务专名文件。提交兼容性、逐区拓扑、边界与有效网格身份证据。
2. **UI/持久化**：限 `src/Animusphere.Desktop/Editor/Views/SectionCanvasControl.cs`、对应 `EditorWorkspaceView.axaml` / `.axaml.cs`、`EditorCatalog.cs`、`EditorLabels.cs`、`PresetSectionEditorViewModel.cs`、`CustomSectionEditorViewModel.cs`、`DesktopEditorViewModel.cs` 及 `Workspace/EditorDraftSnapshot.cs`。只有共享草稿入口还无法完成往返时，由 P3/B 批准具体存储文件。任务文档限 `docs/tasks/K/MeshInteraction/`，测试限任务专名文件。沿用现有草稿改变事件、Workspace、输入冻结、网格哈希和结果绑定。任何成功改网格后标记 StaleRequiresRecompute，并清除当前结果选点。曲线、三维和导出不得把旧结果标成当前。所有成功操作一次性提交并纳入网格模式的撤销/重做，历史在换工程时清空。撤销和重做同样遵守增加预算检查，动作失败保持历史和当前参数。
3. **变网格实算签收**：现有 `St170VerificationDomain` 只允许 t=2/4/6 mm、直段 1/每圆角 2、正 Mx 的特定采样与输入设置。UI 可以编辑和保存其他合法网格，该事实不构成求解准入。Core 先用冻结 CUFSM 隔离副本对照一组不同网格，首选 1/2 基础上仅将 `flat-top` 增至 2 段，验证 t=2/4/6 mm、S–S、m=1、正 Mx 与原 17 个长度点或经 P3 签收的明确子集。逐点核对有效根相对差 ≤0.1%、左右残差 ≤1e−8、孤立 MAC ≥0.999、完整簇同维且最大主角 ≤1e−6 rad；保留原输入、矩阵、模态及资源。P3 独立批准后，Core 才可在 `Analysis/St170VerificationDomain.cs` 与 `Desktop/Bootstrap/InternalFsmAnalysisService.cs` 的 ST170 内部准入分支接入已签收的具体网格/工况和样点，继续重建并比对绑哈希身份。任何超出范围的网格显示真实诊断。未取得签收时，第 10 项变网格重算仍待通过，禁止用旧结果、模型换回原网格或模拟求解抵作交付。

## 交互与 Windows x64 验收

进入独立的「网格分段编辑」模式后，用现有画布命中检测高亮整块板件或整个圆角，显示名称和当前有效分段/弦段数。在模式内左键 +1、右键 −1，最小 1。保持平移缩放等导航方式，避免右键减段触发上下文菜单或平移，退出后恢复原选择、几何编辑与右键语义。提供撤销、重做、恢复默认，预览和计算量即时更新。

用 ST170×170 R40 的 2/4/6 mm 三档，从实际发布 EXE 分别核验顶板增减、两侧腹板和底板独立操作、单个圆角增减、最小值、超限拒绝、节点连续、预览和 DOF/矩阵阶数、撤销/重做/恢复默认。保存并完全退出，用新进程重开验证逐区参数和网格身份。取得旧认证结果后，在同工程改网格，验证旧曲线/三维失效及已签收网格重新实算绑定到不同哈希的结果。留存实际操作截图和运行身份。

交付本地提交、锁定还原与 Release 构建及既有回归、任务验收记录、可运行 Windows x64 ZIP 和 SHA-256。发布复用既有脚本和冻结 G3-R DLL。大型证据、临时网格、截图和 ZIP 放到 D 盘独立目录。保留 ST170 0.5% 收敛目标和原失败证据。源代码和项目交付仅本地，生产锁继续生效。
