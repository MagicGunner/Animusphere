# K · 普通 FSM 第一阶段任务书

## 授权范围

K1、K2 可在独立工作树及内部验证程序中开发和测试。B 的干净断网 Windows x64 客户机验证排期 Deferred，执行状态 NotRun，VCRUNTIME140.dll 的干净环境验证待补。现有 Windows 主机独立交付验收通过。B 完整准入和 B-K 尚未签署，普通 FSM 与公开主轴生产入口保持锁定。G3-R 冻结标签 `g3-r-win-x64-frozen` 对应 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`。通过既有求解器公共契约调用冻结实现，不变更原型、基准、ABI 或历史证据。[当前状态](../PROJECT_STATUS.md) · [验收标准](../06-validation.md)

第一阶段交付与 CUFSM 相当的普通 FSM 核心功能。覆盖常见开口、闭口和自定义薄壁截面，截面几何、板件网格、材料、厚度、边界，弹性刚度及几何刚度组装、广义特征值求解和半波长曲线。交付局部、畸变、整体屈曲模态的验证和展示、三维可视化、CSV/Excel 导出及工程保存、重开和结果管理。仅在模态识别有独立证据时输出局部、畸变或整体标签，证据不足的模态保留原特征向量并显示未分类。规范抗弯承载力、DSM、光伏支架专项设计和高级 cFSM 属后续范围。

## K1 · 截面建模与板件网格

|任务|执行方|工作树与分支|开工基线|
|---|---|---|---|
|K1 核心与集成|Codex Sol High|`C:/Users/MissBlue/.codex/worktrees/animusphere-k1-core/Animusphere`，`codex/k1-core`|`p3-k1-development-base` = `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`|
|K1 桌面 UI|Antigravity Gemini Neon High|`C:/Users/MissBlue/.codex/worktrees/animusphere-k1-ui/Animusphere`，`codex/k1-ui`|同一固定基线|

- **核心与集成**复用 `SectionDefinition`、`CustomSectionDefinition`、`SectionMesh`、D 的几何生成与验证，负责常见开口与闭口模板及自定义板件的稳定建模，验证材料、厚度、连通性、端部录入和网格诊断。确认节点和条带身份、单位、规范化输入摘要，以及保存重开后的网格与结果失效。遇到共享契约缺口，由 Codex 负责兼容扩展和版本记录。先公布接口、样例、拒绝语义和完整提交，再同步 UI。核心验收通过后，Codex 串行审查 UI 提交并集成到核心树。
- **桌面 UI**复用现有编辑器和网格预览，通过已存在的契约编辑截面、板件和材料，呈现开口、闭口、自定义网格及验证错误。保持静态几何预览和普通 FSM 入口锁。K1 中的曲线与三维原有参考浏览继续可用。UI 遇公共契约、存储或组合根缺口时提交需求，由核心与集成人统一处理。UI 进展可与核心并行，共享接口变更待固定提交再接线。
- **核心白名单**为 `src/Animusphere.Cufsm/Geometry/`、`src/Animusphere.Cufsm/Contracts/` 的兼容扩展、`src/Animusphere.Desktop/Bootstrap/`、`Workspace/`、`Storage/` 的必要接线，以及 `tests/Animusphere.Cufsm.Tests/K1Core/`、`docs/tasks/K/K1Core/` 和 K1 专项发布脚本。集成人独占共享接线。共享构建或包锁确需变更，走仓库既有 B 负责人审查。
- **UI 白名单**为 `src/Animusphere.Desktop/Editor/`、`tests/Animusphere.Cufsm.Tests/K1Ui/`、`docs/tasks/K/K1Ui/`。UI 的第三维视图和曲线代码属 K2 UI。两项各自提交，不在对方工作树编辑。未列路径只读。

K1 必须从打包 EXE 实际操作开口预设、闭口预设、自定义输入、板件网格可视化、坏输入拒绝、修改材料或厚度后的网格更新及工程重开。交付 Windows x64 EXE、完整运行目录、启动说明、构建和测试命令及退出码、实际运行截图、文件 SHA-256 与验收报告。报告注明 K1 验收范围和实测平台。

## K2-R1 · Windows x64 首轮内部验证

### 范围和验收目标

- K1 已交付基线为 `273dc711be79668d5885cab5e45880b36ec0bd1d`。2026-12-08 用户反馈记录为“Windows 本机编辑流程试用无明显阻碍”。保留 K1 包和独立验收证据。
- 输入域限开口尖角卷边 C 型、单一各向同性材料（E = 210000 MPa，ν = 0.30，G = E / [2(1+ν)]）、S–S、\(m=1\)、全部节点 U/V/W/R 自由、形心均匀轴压、零弯矩。试用随 K1 编辑器输入生成的网格运行。首轮只拟核准下列两种厚度及列明的半波长；其余工况保留编辑能力并提示 NotSupported。
- 独立算例源：锁定 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 的 `examples/fcFSM_examples/C_120X80X15X1/modelData.m`，中线尺寸 120×80×15 mm，t=1.00 mm，17 节点/16 条带，均匀 1 MPa，S–S、m=1。保留 Task FC A1 独立历史结果，只作交叉检查；用锁定 MATLAB/CUFSM 的普通 FSM 重新导出原输入、全精度 K/Kg、根与向量。`official_batchcufsm5` 冻结输入应力有梯度，不充当均匀轴压基准。
- Windows 编辑器验收基准使用同中线几何的 `LippedChannel` 尖角预设，外尺寸 H/B/D=121/81/15.5 mm，t=1.00 mm，各直板 3 等分，圆角 0。厚度变体保持外尺寸及细分设置，t=1.25 mm。两者分别用上游独立 MATLAB CUFSM 生成与编辑器完全相同的坐标、条带方向、材料、约束和荷载的基准，按 K1 的明确外尺寸规则独立构造中线 `H-t`、`B-t`、`D-t/2`，以 `x,z` 几何比对节点而不是使用 C# 结果作期望值。上游原 17 节点网格单列验证，禁止比较不同网格的根来判定 0.1%。
- 默认扫描 a=60、100、300、600、1200、3000、6000 mm。首轮三组输入均对照七点，最低有限正根与独立普通 FSM 的相对差 ≤0.1%，原约化矩阵对的左右残差各 ≤1e-8，沿用既有更严分项判据及统一尺度。孤立模态映射至同一坐标和自由度后 MAC ≥0.999。边界簇完整同维且最大主角 ≤1e-6 rad，不逐列强配。分别记录物理对标和数值认证。保存 MATLAB/CUFSM 版本、原输入、矩阵 SHA、每根残差和命令退出码，原冻结基准保持只读。
- 从最终 Windows x64 内部包触发真实计算并复核选点、三维同源、进度、取消、失败、域外输入与过期结果。至少实测修改厚度后重算。闭口、自定义、弯曲、组合荷载、广义端部、弹簧、自动分类、设计规范及公开生产入口留待相应签署。Linux x64、macOS ARM64、干净客户机保持 NotRun，当前包属内部验证，B/B-K 准入状态沿用现状。

### 公共契约与接线

|层|沿用类型与行为|
|---|---|
|冻结输入|编辑器 `ValidateAndFreeze` 所给 `AnalysisInput` 与 canonical input hash，`SectionMesh.ContentHash` 为网格身份。`SignatureSweepSpecification` 固定 S–S、[1]、`HalfWavelength`；`a` 以 mm 表示一个半波，y 从 0 到 a。模型单位 N、mm、MPa，截面坐标 x/z，构件轴 y；从 −y 向 +y 看，+x 向右、+z 向上。|
|组装与约束|`SectionMesh.Nodes` 顺序及其稳定外部 ID 为索引，`Strips` 保持起点→终点方向、厚度与材料，按 ID 查找节点，不用 ID 当数组下标。每项 DofMap 块 `(U0,V0,…) (W0,R0,…)`，U/V/W 对应 x/y/z，R 是局部 Hermite 法向斜率。S–S 由纵向基函数施加，不映射成整条节点线固定。`DofReductionMap` 从节点自由标识约化，`ExpandReducedVector` 对固定分量补零；首轮节点约化为恒等映射。|
|荷载与特征对|`ReferenceStressBuilder` 以压正约定从形心 `Nref>0、Mx=Mz=0` 生成 σref=Nref/A。对照固定 σref=1 MPa，Nref 按该网格中线面积换算，不沿用上次面积。`GlobalMatrixAssembler` 生成 K/Kg 并约化。以 `GeneralizedEigenProblem` 的实际存储序传入原 Kff/Kgff，求解 `Kff φ=λ Kgff φ`。λ 是无量纲参考荷载因子，`Ncr=λ Nref`（N），`σcr=λ σref`（MPa），无抗力换算。|
|内部服务边界|`IInternalFsmAnalysisService` 是独立的内部验证入口，沿用 `AnalysisAdmissionDecision`、`AnalysisProgressReport`、`AnalysisExecutionResponse` 及现有 `AnalysisResult`。常规 `IFsmAnalysisService` 与 Shell 生产锁继续生效。域外用诊断代码 `K2.NotSupported`，部署、权限或后端缺失用 `K2.Blocked`；取消用 `ExecutionStatus.Cancelled`，超时、失败、认证拒绝使用结构化原因及失败状态。失败或取消的响应无可绑定结果，不切换到参考数据。|
|输出与联动|`AnalysisResult.Points` 保留输入长度的索引，`LengthAnalysisPointResult` 携带长度类型/值、端部、纵向项、诊断和根数；`BucklingMode` 携带模式序号、载荷因子、临界力、残差、簇 ID、`DofMap` 和完整向量。最小正根绘制曲线；簇需完整保存。响应标记 `ResultSourceKind.Autonomous`，发布仍以认证、项目 ID、编辑版本、操作代号和 canonical/hash 一致为前提。用 `WorkspaceAsyncToken`、`TryCommitAsyncResult`、`ModeSelectionKey`、`ModeShapeSampler` 处理并发、选点及重构；模态放大只改变显示。|

|现状|结论|
|---|---|
|可复用|K1 冻结输入及摘要，`ReferenceStressBuilder`，`GlobalMatrixAssembler`，`LongitudinalExpansionSpec.ForHalfWavelength`，`DofMap`/`DofReductionMap`，`ModeShapeSampler`、曲线、三维和 Workspace 已实现。|
|尚未接入|Windows G3 部署核验、`WindowsG3Backend.Open`、隔离 Worker、Resource Guard 与 `G3GeneralizedEigenSolverAdapter` 已在树内。产品 DI 仍只注册 `LockedFsmAnalysisService`。旧适配器未逐根填充簇 ID，以最大残差填充候选残差；K2-Core 必须在接线层结合冻结认证信封和原矩阵回代补足真实逐根和簇信息，并保留已有拒绝、预算、终止和恢复。|
|本轮补齐|域校验、从当前输入组装并扫描、认证信封到真实结果的映射、内部服务装配、独立 MATLAB 对照、Autonomous 曲线/选点/模态及取消/失效。发布动作仍走 Workspace 版本检查。|

### 签发及写入范围

|执行方|专用工作树和分支|写入范围|
|---|---|---|
|新的 Codex K2-Core 开发会话|`D:/00-Code/Animusphere-Worktrees/Animusphere-k2-core` · `codex/k2-core`|`src/Animusphere.Cufsm/Analysis/`、`src/Animusphere.Desktop/Bootstrap/` 与 `Workspace/` 中本轮必要适配和内部入口实现、`tests/Animusphere.Cufsm.Tests/K2Core/`、`docs/tasks/K/K2Core/`。新增独立基准只进新专项证据目录，保留原基准和上游。|
|Antigravity K2-UI|`D:/00-Code/Animusphere-Worktrees/Animusphere-k2-ui` · `codex/k2-ui`|`src/Animusphere.Desktop/Editor/`、`Curves/`、`Modes/`，`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/`。公共接口、Workspace、Bootstrap、Shell 及生产锁由总控协调。|

两树从同一 `codex/k2-contract` 提交开工，完整 SHA 按 P3 [NEXT_TASKS](../NEXT_TASKS.md) 登记。公共接口变更由总控统一发新 SHA。两个开发任务各自在其分支本地提交，交付命令、退出码和证据目录。总控接收后另做合入、Windows x64 回归及实机包。项目文件、包锁、CI、冻结 G3-R/ABI、历史证据和其他工作树保持保护，生产准入和安全锁按现有签署要求办理。

## K2-R2 · 参数化尖角卷边 C 型轴压试算

**开发基础。** 已交付 `codex/k2-integration` 的 `6f818a3c51f987cdc9f21ef0b60ac3ad63fec04a`。2026-12-08 用户反馈为「Windows 本机已试用，流程与交付说明一致」。R1 交付、算例、证据和各项原验收状态保留。R2 首包为 Windows x64 限定内部试算；以下范围是开发和验证目标，准入以集成证据为准。

| 项 | 首包拟验证范围 |
| --- | --- |
| 截面 | 尖角、等翼缘、等卷边、均匀厚度 `LippedChannel`。外包尺寸 H=100–180、B=50–100、D=12–25、t=0.80–2.00 mm，`B/H=0.30–0.85`、`D/B=0.12–0.35`，均含端点。D 沿卷边从翼缘外表面量至自由端。沿用 K1 转换 `Hm=H−t`、`Bm=B−t`、`Dm=D−t/2`，改厚后按外尺寸重新生成中线。保留几何守卫，含正中线板长、两侧卷边不相遇、单连通无相交开链、角半径为零。|
| 网格 | 每块直板等分 `n=3–6`，五块板，共 `5n` 条带、`5n+1` 节点，每节点 U/V/W/R 全自由，单纵向项最大 124 个自由度。检查当前预设网格的拓扑、定向板段、材料、尺寸、均匀细分和摘要；继续沿用实际节点及条带顺序。总分段和扫描上限是工作量边界。|
| 工况 | S–S、`m=1`。钢材 E=210000 MPa、ν=0.30、`G=E/[2(1+ν)]`。形心均匀轴压，压正，`σref=1 MPa`、`Nref=A×1 MPa`，两弯矩为零；以当前中线面积同步并校验，单位和浮点容差说明随对照记录。λ 无量纲，`Ncr=λ Nref`。|
| 扫描与资源 | 半波长 `a` 为纵向一个半波，单位 mm。40–6000 mm 内严格递增且无重复，每次 2–16 点；对数生成包含起止点，也保留合规的现有显式序列。默认请求最低十根，保留完整边界簇。单隔离 Worker，沿用 G3-R 既有阶数、内存、原生调用及批次时限，不扩大预算。|

**接口与缺口。** `EvaluateAdmission` 仍限制七个长度，`K2VerificationDomain` 对照固定网格。`SectionMeshBuilder`、`DofMap`、`GlobalMatrixAssembler` 和现有求解循环已读取当前输入；Core 须将准入替换成有界的尖角预设网格验证，保留输入与网格哈希、认证、残差、整簇及明确的域外诊断。继续用 `IInternalFsmAnalysisService`、`AnalysisInput.SignatureSweep` 和 `AnalysisResult`，无需新增字段。UI 复用已有起止、点数和列表，对未应用的扫描设置提示生成，避免沿用旧列表；保存、重开验证 `EditorDraftSnapshot` 已有四项及单位。几何、荷载或扫描变化后按既有规则失效，继续按运行、原长度索引和模态号绑定并拒收迟到结果。R1 快捷按钮保留作示例。

**验收。** 保留 R1 三组对照，新增外尺寸 `100×60×12, t=0.80` 与 `180×95×25, t=2.00`，同网格在 40/375/4800 与 75/950/6000 mm 分别作独立普通 FSM 对照。用锁定 MATLAB/CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5`，单列同网格根误差 ≤0.1%、原矩阵左右残差 ≤1e−8（更严项从其原约定）、孤立 MAC ≥0.999 或完整簇最大主角 ≤1e−6 rad。对代表短、中、长点作 `n=3/4/6` 加密，独立记录同支根和模态变化，并按变化给出网格使用提示。覆盖最大网格及 16 点真实运行、越界和取消。最终在交付 EXE 手动输入非 R1 尺寸、扫描、查看曲线和同源三维，并验证工程重开及旧结果失效。保留普通生产锁；干净 Windows、Linux 和 macOS 继续后置。

| 分工 | 写入范围 |
| --- | --- |
| K2-R2-Core · Codex | `src/Animusphere.Cufsm/Analysis/`、`src/Animusphere.Desktop/Bootstrap/` 内部服务及核验、`tests/Animusphere.Cufsm.Tests/K2Core/`、`docs/tasks/K/K2Core/R2/` 新证据与对照。|
| K2-R2-UI · Antigravity | `src/Animusphere.Desktop/Editor/`、`Curves/`、`Modes/`、`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/R2/`；存储或公共接口确有缺口时由总控协调。|

工作树、共同 SHA 和分支见 [P3 签发登记](../NEXT_TASKS.md)。各自仅本地提交并向总控交接验证证据。

## K2-R3 · 纯压、纯弯、压弯和拉弯

**签发前置。** 从正式接受的 K2-R2 集成提交派生。R2 继续按原任务完成参数化 C 型轴压、工程往返和 Windows x64 交付。R3 首批继承 R2 实际通过的截面、材料、边界、网格和扫描范围，仅新增获证据支持的加载；S–S、m=1 和 G3-R 资源预算沿用。普通生产及公开主轴入口继续按独立准入签署。

### 加载与最小输入输出契约

内部量采用 N、N·mm、mm、MPa，压轴力为正、拉轴力为负。固定轴力输入默认 kN，换算以签名数值进行。首批弯曲轴使用已有形心几何 x/z，沿用正 Mx 使对称截面 +z 侧受压、正 Mz 使 +x 侧受拉的约定。任意形心几何轴应力按完整惯性张量和 Ixz 耦合计算。主轴请求继续走既有 A-01 准入，另行确认角度、轴方向和 M11/M22 到 Mx/Mz 的转换后才开放；界面保持轴系标识和符号一致。

| 工况 | 用户输入 | 冻结荷载和输出 |
| --- | --- | --- |
| 纯压 | 截面、材料及扫描 | 以 1 MPa 正参考压应力自动生成 Nref=A×1 MPa，M=0。输出 λcr、Ncr=λcr Nref 及 σcr=Ncr/A。 |
| 纯弯 | 弯曲轴和方向 | N=0，按当前网格与选定方向生成带符号 Mref，使弯曲参考应力的最大绝对值为 1 MPa，并记录其数值、单位及规则。输出带符号 Mcr=λcr Mref。 |
| 压弯/拉弯 · 固定轴力，默认 | 带符号 N0、弯曲轴和方向 | N0 在全部半波长及本次加载路径中恒定。Mref 沿用纯弯归一化规则。输出 Ncr=N0、Mcr=λcr Mref。辅助输入平均轴向应力时，按当前 A 换算一次并保存 N0；改截面后保持 N0、重新计算 N0/A。 |
| 压弯/拉弯 · 同比例 | 参考 Nref、参考 Mref、弯曲轴和方向 | 参考 N/M 可以是实际受力或仅定义比例；方向与带符号参考弯矩统一成一个输入含义。输出 λcr、Ncr=λcr Nref 及 Mcr=λcr Mref，保留符号。 |

继续用 `IInternalFsmAnalysisService`、`AnalysisInput`、`AnalysisResult` 与已有 `BucklingMode` 载荷因子、临界 N/M 和模态字段。冻结输入只补加载路径和有符号固定轴力，用现有形心参考 N/M 载荷承载可变部分；四工况由规范化零值、符号及路径唯一确定，轴及方向由轴约定和非零带符号弯矩唯一表达。UI 草稿保存所选工况、路径、轴和方向及有关输入。结果复用现有参考应力字段作为可变参考应力，仅补固定应力、实际路径/固定值回显及逐半波状态。新字段用兼容扩展，旧 R1/R2 纯压工程保持可读；落盘与读回校验覆盖路径、轴、方向、参考荷载和固定值，以及既有输入、网格和运行身份。工程保存时持久化；重开后只以重新核验过的绑定判断结果是否当前。规范化模态位移和 λ 分别是显示用模态幅值与荷载因子。

### 数值与发布约定

- 按相同网格、自由度与长度分开生成 `σfixed`、`σvariable` 并组装对应 Kg。固定模式为 `(K−Kg_fixed)φ=λ Kg_variable φ`，其中固定部分只有 N0，弯矩为可变部分。同比例模式的固定部分为零，变量部分包含完整参考轴弯载荷；纯压、纯弯为其中的单分量。保留原始 K、两份 Kg 及送证有效矩阵的身份、残差与整簇。不直接求逆、改写原矩阵或放宽冻结认证。
- 每个半波长先判断初始状态。优先以同网格纯压临界力的已认证包围或等价的可复核刚度谱判据核验固定压力。按证据分别记录稳定、已达临界或失稳；接近临界且现有精度无法区分时显示初态未能确定，同样停止该点的临界弯矩发布。G3-R 现有路径要求左侧矩阵通过正定与小主元保护，失败的正定检查本身不能证明失稳。稳定时才送入冻结 G3-R；混合受压/受拉应力导致的 Kg 不定必须用实际矩阵验证支持性。固定拉力可从全截面受拉起步，继续检查增加弯矩的正向谱。
- 区分「初始已临界」「初始已失稳」「初态未确定」「未找到有效正根」及技术失败/取消/超时。只有在可信谱计数已排除有效正根时报告无有效正根；根数不足、落入分辨阈值或认证不确定单列诊断。曲线上无有效结果的点留空并可查状态；仅经认证的有效正向特征对可绑定模态。保留整簇，不取负根绝对值，不以零值或参考曲线填补。
- 纯压主结果为 Ncr 和 σcr。轴弯和纯弯主结果为 Mcr，曲线默认纵轴 |Mcr|、横轴半波长；详情保留符号、路径、半波长、模态号及 N0 或参考/临界 N/M、λ。应力分别显示固定、可变参考和所选临界总应力 `σfixed+λcr σvariable`。输入修改立即失效，沿用 Workspace 的取消、过期拒收及本次运行的长度索引/模态号绑定。

### 验收与责任边界

独立对照与被测加载路径逐点相同。固定路径由隔离 MATLAB/CUFSM 单独组装 K、Kg(N0)、Kg(Mref)，在同一自由度下求解移位矩阵对，并核对临界总应力的 N 仍为 N0。同比例使用相同参考比值的普通完整应力装配。两种对照分别保存版本、符号、原输入和矩阵。沿用相同模型根误差 ≤0.1%、原矩阵左/右残差 ≤1e−8、孤立 MAC ≥0.999 和完整边界簇的既有判据。应力积分对照轴力及两弯矩，纯弯的近零 N 用与 `A×max|σ|` 比较的尺度化误差并在验收前固定。至少覆盖纯压回归、N0=0 退化纯弯、两轴及方向、固定正压/负拉、全拉起点、初始已临界/失稳、无有效正根、两种路径各自验证、固定模式单独缩放 Mref 时 Mcr 不变、同比例同时缩放 Nref/Mref 时临界 N/M 不变、固定 N0 改截面、单位、工程往返、旧结果失效及曲线/三维同源。先核对冻结后端对各类实际矩阵的适用性；后端拒绝按证据保留，未经验证的范围显示不可用。

- **Codex Core** 持有计算编排、必要应力扩展和内部门控、独立对照与 Core 测试。沿用 `Geometry`、`Assembly`、`DofMap`、G3-R 及重建模块；跨目录必要改动由总控签发。
- **Antigravity UI** 持有 `Editor/`、`Curves/`、`Modes/` 与 UI 验收。固定方式默认，仅压弯/拉弯出现方式选择；按工况显示字段、符号和单位。
- **P3 总控** 持有公共契约、摘要/持久化边界、共享接线、生产锁和最终集成。R2 接受后先提交共用接口，再从同一完整 SHA 为两个任务签独立 D 盘工作树。完成每批范围的真实 Windows 操作、签署与可运行包，登记受测 SHA、启动及试算步骤。更密扫描、自适应加密、其他平台、规范承载、非线性及全量 CUFSM 覆盖另行安排。

### 共同开发契约 · 2026-12-08

- 已接受 R2 源码为 `65ec263a581bede1c84802008fa114154b9e8a15`。本次共享提交直接派生于该源码。两个开发任务先核对各自分支、共同签发 SHA 和干净状态。正式登记见 P3 [NEXT_TASKS](../NEXT_TASKS.md)。
- `FsmLoadingRequest` 通过同一内部服务的 `IInternalFsmLoadingPreviewService.PrepareLoading(SectionMesh, FsmLoadingRequest)` 生成 `FsmLoadingPreview`。Core 在原 `InternalFsmAnalysisService` 上实现该接口，UI 从已注入的内部服务获取预览能力；总控审查接线。预览使用当前编辑器冻结的实际网格，返回规范化可变载荷、固定 N0 及按真实网格节点 ID 对齐的两份应力。网格、加载输入或单位换算后的物理值改变时，重新准备；预览过程不启动 Worker 或发布结果。
- 请求使用 `FsmLoadCase`、`FsmLoadingPath` 和形心几何 `CoordinateAxis.SectionHorizontalX` / `SectionVerticalZ`。纯压为 `Proportional`、轴空、方向 0、两载荷字段空，由 Core 用 A×1 MPa。纯弯为 `Proportional`、轴必选、方向 +1/−1、两载荷字段空，由 Core 提供归一化 Mref。固定轴弯为 `FixedAxialForce`、输入带符号 `AxialForceN`，参考弯矩幅值留空；同比例轴弯同时输入带符号参考轴力及正的 `ReferenceMomentMagnitudeNmm`，弯矩符号由方向唯一确定。独立验收可构造固定 N0=0 的有效矩阵对，与纯弯核对。首版输入参考 N/M 表示同比例加载比值。
- 使用预览的 `VariableLoading` 和 `FixedAxialForceN` 构造 `AnalysisInput.CreateSignatureSweep`，同一固定值也传入 `EditorInputFingerprint.Compute`。`null` 为单独放大现有参考荷载；`0` 是固定轴力路径的零预载，两者摘要不同。弯曲轴、方向及参考 N/M 进入可变载荷的规范化摘要；纯压旧摘要保持兼容。Core 接收冻结输入后复核归一化载荷和摘要。
- `AnalysisResult.ReferenceStress` 为可变部分，`FixedStress` 在固定模式总是存在且含实际 N0，其它模式为空。以点的 `BucklingStatus` 区分 `CertifiedModes`、`InitialCritical`、`InitialUnstable`、`InitialIndeterminate`、`NoPositiveRoot`、`Uncertified`，旧结果缺字段时沿用原语义。记录点诊断并保持原下标和整簇。只有经认证的点带模式。整次失败、取消、超时及实际资源拒绝走既有执行状态，禁止从失败中发布可用曲线。全扫描无可用模式时呈现分点诊断，无可选曲线或三维模式。
- P3 扩展工程持久化与摘要：`EditorDraftSnapshot` 保存 UI 的加载选择与有效输入，旧工程缺字段时走既有 R2 路径；固定 N0 按 N 保存。结果持久化覆盖固定和可变应力、逐点状态、带符号临界 N/M 及运行身份，保留对旧 R2 保存结果的摘要验证。UI 向 P3 提供草稿采集和恢复所需的属性、默认值及验证说明；集成前的测试替身仅限测试。

| 任务 | 写入白名单 |
| --- | --- |
| K2-R3-Core · Codex | `src/Animusphere.Cufsm/Analysis/`、`Loading/`，`src/Animusphere.Desktop/Bootstrap/InternalFsmAnalysisService.cs`、`K2CertifiedPoint.cs`、新增 `K2R3*.cs`，`tests/Animusphere.Cufsm.Tests/K2Core/`、`docs/tasks/K/K2Core/R3/`。 |
| K2-R3-UI · Antigravity | `src/Animusphere.Desktop/Editor/`（已签发的 `EditorInputFingerprint.cs` 由 P3 持有）、`Curves/`、`Modes/`，`tests/Animusphere.Cufsm.Tests/K2Ui/`、`docs/tasks/K/K2Ui/R3/`。 |
| P3 总控 | 共同契约、摘要、`Workspace/`、`Storage/`、组合根及交付接线。冻结 G3-R、原始基准、ABI、项目文件和包锁遵循仓库保护规则。 |

每项分别本地提交。交接带完整代码 SHA、真实运行命令、退出码、证据及文件清单。数值覆盖未通过的工况保持受限。总控验收从 Windows x64 交付目录启动，覆盖四工况、两条加载路径、应力预览、曲线／三维、取消和输入失效、保存重开。

## K2-R3 后续专项

[R3.1 正式接受记录](../reviews/k2-r3.1/ACCEPTANCE.md)为共同基线依据。[K2-R3.2 长波屈曲](K2-R3.2.md)和[K2-R3.3 cFSM 人工辅助分类](K2-R3.3.md)为独立任务，按各自验收标准签发。

## K1 可复制启动指令

先阅读总控树 `D:/00-Code/Animusphere-integration-p3/docs/agents/K.md` 及 `docs/NEXT_TASKS.md`，再读任务树 AGENTS.md。以下核验分别从对应工作树执行。

~~~powershell
git worktree list
git branch --show-current
git status --short --branch
git rev-parse HEAD 'p3-k1-development-base^{commit}'
~~~

- **发给 Codex Sol High。** 执行 K1 核心与集成。打开 `C:/Users/MissBlue/.codex/worktrees/animusphere-k1-core/Animusphere`。确认分支 `codex/k1-core`、干净状态及两个 SHA 均为 `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`。按核心白名单实现几何和网格、公开稳定接口与用例，审查 UI 后集成并交付可运行 Windows x64 K1 包。只在任务分支本地提交。
- **发给 Antigravity Gemini Neon High。** 执行 K1 桌面 UI。打开 `C:/Users/MissBlue/.codex/worktrees/animusphere-k1-ui/Animusphere`。确认分支 `codex/k1-ui`、干净状态及两个 SHA 均为 `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`。按 UI 白名单完成截面编辑、网格预览、校验提示和实机截图。提交兼容性报告及 SHA，由 Codex 审查集成。只在任务分支本地提交。

任一身份不符或工作树已有改动，先保留现场并报告。
