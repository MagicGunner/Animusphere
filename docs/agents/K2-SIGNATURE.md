# K2-SIGNATURE · 普通 FSM 完整特征曲线

2026-12-09 P3 正式签发。执行模型 Codex GPT-6.2 Sol / High。开发分支 `codex/k2-signature`，起始提交 `eae939787c1dc4a29aeb0dca8ec484ffbc2ce92e`，对应已接受的 [R3.3 Windows x64 发布](../reviews/k2-r3.3/ACCEPTANCE.md)。从 `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-signature` 打开。此入口联接到已注册的 `C:/Users/MissBlue/.codex/worktrees/animusphere-k2-signature/Animusphere`。任务书以 P3 调度分支上的本文件为准。

## 当前安排

K2-SIGNATURE 已有曲线功能可用，取消独立新增开发；必要交付收尾并入后续集成。核验时分支 `codex/k2-signature` 仍在签发基线 `eae939787c1dc4a29aeb0dca8ec484ffbc2ce92e`，工作区干净，无独立开发提交。保留任务树与原签发记录，独立任务未按原矩阵验收。

用户在 R3.3 Windows x64 实测普通 FSM 对数扫描 40～10000 mm、48 个初始点和 34 个加密点。P3 从当前发布 EXE 的运行窗口另存原输入和求解结果，核对 82 个 CertifiedModes 长度点、82 份原始模态数据、各轮点数 48/8/8/8/8/2，以及结果身份 `g3r-sweep-ed34d27063b044deafc17ea211c22b4a`。工程 SHA-256 `7084e5bc1295c9078dcdae5dcadc677ef70e60339bd49b17bf7a3021a7c04899`。[用户试用回归工程](D:/00-Code/Animusphere-Evidence/K2-CFSM-BASIS/R33-USER-SIGNATURE-82/r33-axial-long-82.animusphere)

P3 在 B 的最终 Windows x64 包中加入上述完整工程，保留 R3.3 原两点站点样例。发布 EXE 一次复核保存重开、CSV/JSON 与实算点和选中模态一致、同一真实普通 FSM 运行的选点/分解/三维同源，以及分解不支持时普通曲线仍可用并显示诊断。保留未收敛、未分类、缺失等原状态。以上收尾不作为 B 开工前置条件。

## 原签发依据

发布包 examples/R33/axial-long.animusphere 的 editor-draft.json 中 HalfWavelengthsText 为 “40, 3000”，input.json 的 HalfWavelengthsMm 为 [40, 3000]，result.json 的 LengthCount 为 2，含两条原始向量文件。交接 docs/tasks/L/R33/README.md 及 K2R33ProductCheck.cs 说明索引 0 的 40 mm 是缺分解参考的见证，索引 1 是目标站点。保留原包、原样例及其预期。R3.1 已接受 48 点起扫、六路径共 482 个曲线对照点。[原验收](../reviews/k2-r3.1/ACCEPTANCE.md)

现有 AnalysisModeEditorViewModel.GenerateLogHalfWavelengths、EditorInputParsing.TryGenerateLogHalfWavelengthsMm、AnalysisInput.SignatureSweep、InternalFsmAnalysisService、SignatureScanPlanner、InternalFsmPublication、Curves 和 Modes 构成排查路径。默认编辑点数为 48，普通域初始最多 60 点，真实加密后每次最多 108 点、5 轮、8 区，自动扫描时限 3 min。先从固定发布目录复现已有功能；全链满足时，仅补完整示例、可发现的操作入口或说明、逐点证据，不另写扫描器。

## 文件所有权与任务

- A 独占所需的 src/Animusphere.Desktop/Editor、Curves 下普通 FSM 编辑/曲线文件；仅在确有编排缺陷时改 Workspace/SignatureScanPlanner.cs 或 Bootstrap/InternalFsmAnalysisService.cs 的扫描编排部分。任务新增测试、样例生成、对照和发布说明置于独立 Signature 子目录或专名文件，证据在仓库外 K2-SIGNATURE 目录。只读 cFSM、求解/认证、公共契约、组合根、存储格式与工程文件。实际 Core 缺陷保存输入、调用证据和根残差，由 P3 另签 Astra High 专项。
- 交付可直接打开的 60 点普通 FSM 工程，使用 R3.3 的 100×60×12、t=0.8 mm、每板三等分、均匀 +1 MPa、S–S、m=1 和已有材料。明确“手动列表”与“对数扫描”的生效配置、起止、数量、实际认证数、加密数。用真实点连接；失败点处显示状态及中断。cFSM 无证据的点继续呈现已认证的普通曲线和原始三维。
- 复用 λ、临界应力 MPa 和同源模态绑定。纯压用 λσref，轴弯沿已签总临界应力口径。坐标、纵轴与选点切换只更新显示；局部极小候选与扫描边界最低值分开。保留现有取消、失效、迟到拒收、资源与生产锁。

## 测试矩阵与接受条件

| 场景 | 独立复核的接受条件 |
| --- | --- |
| 两点手动 / 60 点自动 / 自定义起止与点数 | 手动 40、3000 精确往返；自动初始序列从 40 至 10000 mm，60 个严格递增点，内点符合 aᵢ=40(10000/40)^(i/59)，双精度生成相对差 ≤1e−12（核对序列，显示舍入单列）。改参数重生序列并使旧结果失效；打开手动工程保持手动列表。 |
| 输入到导出 | 逐点列请求长度、原始索引、真实求解调用/批次、状态、最低正有限认证根、原模态键和 CSV/JSON 行。60 个初始点全部有交代，另列加密点；正常验证例要求完整求解，失败证据如实保留并排查，不删点后宣告通过。多个模态行按同一长度键核对。 |
| 数值与模态 | 在冻结 CUFSM ab449cef8d05bb489df591d2e5b4e74571a793f5 隔离副本用相同实际长度列表（含发布的加密点）、材料、网格、参考应力、边界独立计算。每个可比根相对误差 ≤0.1%，非零临界压应力相对误差 ≤0.1%，原矩阵左右残差 ≤1e−8，更严原门槛继续执行。短中长代表点孤立 MAC ≥0.999，完整近根簇同维、最大主角 ≤1e−6 rad。保留逐点状态和误差。 |
| 窗口与失败 | 从发布 EXE 操作 60 点计算，切换 λ/MPa、点和模态、检查三维及谷值，导出、保存、退出、重开。改扫描或载荷、取消、超预算或缺结果均不发布伪根；另一运行的模态不能重绑。四种工况及两种加载路径受影响的显示沿用回归。 |

## 交付与独立接受

A 可先独立发布。交 Windows x64 完整运行目录、ZIP、可打开算例、受测 SHA、启动步骤、真实窗口截图、测试退出码、逐点 CSV/JSON、冻结参考身份及 SHA-256 清单。P3 从固定提交独立构建或核对包，再用发布目录 EXE 复核上述矩阵。共享接线、工程格式和公共契约归 P3；同名或越界文件先报 P3。另一任务的分类进度不阻塞本阶段接受。

## 原执行指令（已撤销，留档）

在 D:/00-Code/Animusphere-Worktrees/Animusphere-k2-signature，以 GPT-6.2 Sol / High 执行 K2-SIGNATURE。核对 codex/k2-signature 和 eae939787c1dc4a29aeb0dca8ec484ffbc2ce92e。依本 P3 任务书先复验手动两点及既有扫描器，交付 40–10000 mm、60 初始点普通曲线工程、独立逐点对照和 Windows x64 可运行包。按表验证显示、失效、工程往返及原模态。仅在白名单内本地提交；遇核心求解缺陷留证交 P3，不改认证基线、不推送、不合并。
