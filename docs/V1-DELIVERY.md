# Animusphere V1.0 · Windows x64 交付范围与开工契约

2026-12-10 · P3 总控与集成使用 Codex GPT-6.2 Sol High。三项并行任务由本轮签发，统一从本地标签 `k2-v1-kickoff` 的完整提交开工。只读参考、冻结算法和已接受的 Windows 包可直接复用。[计算域策略](COMPUTATION_DOMAINS.md) · [开发环境](DEV_ENVIRONMENT.md) · [ST170 四点结案](reviews/k2-st170-mesh-convergence/ACCEPTANCE.md)

## V1.0 成品范围

- 常用 C、Z、几字形等开口截面，圆角方管、矩形管和 ST170 等单室闭口截面，以及落入同一拓扑与数值适用域的合法自定义截面。域内尺寸、厚度、圆角和逐板及圆角网格支持连续或独立输入。
- 纯压、纯弯、压弯、拉弯，组合使用固定轴力增加弯矩或轴力与弯矩同比例放大。真实半波长特征曲线、自适应扫描、实际构件长度 L、S–S／C–C／S–C 多纵向项求解。保留 40～10000 mm 半波长自定义扫描和旧工程值。
- 正常计算入口、诊断和资源反馈、二维／三维模态及曲线联动、工程保存和结果恢复。保留既有 cFSM 分解。普通 FSM 和 cFSM 分别声明证书与适用范围，未分类的已认证普通 FSM 结果允许显示。
- 多截面和范围批算、曲线对照、Excel／CSV／必要图形导出。完整 Windows x64 安装版或自包含便携版，附实际工程示例、构件边界示例、批算与 Excel 示例、用户手册、适用范围、许可、发布清单和 SHA-256，并在干净 Windows 客户机验证安装或解包、真实计算、保存重开及导出。
- 规范承载力及 DSM、完整 CUFSM 复刻、非线性极限承载力、多室复杂截面、SAP2000、AI 设计、macOS／Linux 正式发布进入后续范围。产品包内容为运行所需文件及用户资料。工作树、构建缓存、MATLAB 原始证据及失败矩阵单独归档。

## 现有入口及共享契约

| 责任 | 当前代码及约定 |
| --- | --- |
| P3/B · 共享协议与运行服务 | 冻结输入使用 `AnalysisInput`、`SignatureSweepSpecification`、`MemberAnalysisSpecification`、`SectionMesh`、`FsmLoadingPathContracts`。结果使用 `AnalysisExecutionResponse`、`AnalysisResult`、逐点状态和诊断、部署与证书元数据。保持 `IFsmAnalysisService` 为正常入口、`IInternalFsmAnalysisService` 为当前受控验收入口；S–S 单项特征曲线可局部复扫，实际构件模式用 `LengthParameterKind.PhysicalMemberLength`，完整纵向项顺序随每个模态保存。P3 是 `Contracts/`、公开和内部计算服务接口/实现、`DesktopCompositionRoot.cs` 与桌面存档格式的唯一集成写入人。B 是 `WindowsG3Backend.cs`、共享项目/锁文件、原生部署与发布接线的唯一负责人。新增接口需求提交 P3 收口，由其确认兼容性并通知相关任务。 |
| 通用 Core · 域与输入 | 复用 `SectionMeshBuilder`、`SectionGeometryValidator`、`CustomPlateMesher`、截面应力和指纹。判定合法的单连通开口路径或单闭环；有限正厚度和有效几何、材料、可用分段、载荷及资源条件共同决定准入。输入哈希用于一致性绑定与结果失效。发布域须由独立对照及运行时认证共同支撑。 |
| 边界 Core · 矩阵与模态 | 复用 Task F/J、`LongitudinalExpansionSpec`、`GlobalMatrixAssembler`、`DofReductionMap`、`ModeShapeSampler`。边界 Core 独占 `Assembly/`、`Elements/`、`Longitudinal/`、`Reconstruction/`。S–C 固定 y=0 简支、y=L 固支；N/mm/MPa。以检查过的宽类型估算全阶 `4 × nodes × terms` 及分配字节，记录实际约化阶数、守护预算和重建映射。保留现有 240 阶求解限制和分配前资源检查。 |
| 产品 UI · 正常桌面交互 | 复用 Avalonia `AnalysisModeEditorViewModel`、`CustomSectionEditorViewModel`（已有 Z／几字形起始模板）、编辑器视图、Workspace、曲线、三维和工程往返。编辑与显示基于现有 DTO 和 Fsm 返回值，诊断包含域外、超预算、预载不确定、不稳定、无正根、取消、超时及失败。为有效几何保留预览与保存，输入变化沿用 Stale 机制。 |
| 批量与导出 · 作业编排 | `BatchAnalysisRequest`、`BatchProgressReport`、`BatchAnalysisResult`、现有 CSV／曲线和工程存储可复用。当前公开批量入口保持锁定，正常的范围展开、真实执行、隔离及汇总 Excel 仍待交付。 |

固定轴力继续保持预载 N，并认证预载全谱和初态后再解加弯矩；同比例路径同时缩放两个参考内力。G3-R 及现有资源、初态、复谱、近根完整簇的运行时认证保持冻结。实际闭口多纵向项需独立复核，已验证 ST170 S–S 单项的能量一致组装不能直接作为多项已认证路径。P3/B 接收两条 Core 的局部证据后统一接入服务和公开准入。

## 依赖与签发

| 任务 | 开工与集成 |
| --- | --- |
| [K2-GENERAL-CORE](agents/K2-GENERAL-CORE.md) | 即刻以现有半波长接口推进；第一批通用 C / 自定义开口与闭口作代表对照，再补 Z／几字形、矩形管及边界情况。独立于多纵向项实现。 |
| [K2-BOUNDARY-CORE](agents/K2-BOUNDARY-CORE.md) | 即刻以现有已验开口网格验证 S–S／C–C／S–C，多项耦合；随后与通用 Core 交叉验证其他 V1 拓扑。 |
| [K2-PRODUCT-UI](agents/K2-PRODUCT-UI.md) | 即刻从已有开关和真实已验入口推进桌面交互。随 Core 的已验增量接入新增域，端到端签署依赖对应真实执行服务。 |
| K2-BATCH · 下批仅保留一项 | 现有契约可用于设计范围展开和 Office 无关的 Excel 汇总。签发时复用统一真实服务。最终接线依赖通用／边界准入稳定。每病例独立状态、取消和额度；支持对照曲线、多格式结果及工程往返。归入同一任务，后续无需为每类扫参单独签发。 |
| B／P3 发布 | 可同时安排干净 Windows 原生部署和可再发行依赖的预验证。正式打开计算须由 B/P3 根据真实部署、锁定构建、故障与边界及两条 Core 的数值证据签署。UI/批量中间产物继续受控。 |

集成顺序按证据单元处理。通用半波长第一次交付可先于构件模式，边界内部实跑不等待新增截面，UI 不等待两个 Core 完成才开工。若代表性用例在 240 阶下无法满足预定纵向项及网格精度，集中提交一份隔离资源评估，量化阶数、内存、耗时、稳定性与认证。当前成品集成继续按冻结限制验证。每主要阶段发布可运行 Windows x64 候选，避免因无关功能拖延已验证内测。

## 发布门槛

同网格根差 ≤0.1%、原对残差、孤立 MAC 与完整簇继续按现有门槛，单列截面网格、纵向截断和半波长扫描收敛及运行时证书。每项用独立 CUFSM 或解析基准、代表性边界／内部例、负例及资源边界支持签署域。有限样本用于验证适用范围和反例，运行时按证书发布。工程应用的适用范围由 P3/B 实机验收及人工审定，相关产品说明在发行时随包发布。
