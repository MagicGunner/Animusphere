# B2 集成建议 · 与 ADR-0007 对照

依据 [ADR-0007](../../adr/ADR-0007-alpha.md) 和 [P2 门槛](../../research/p2-route.md)。仅补已确认缺口的 [加载伴随记录](loading.md)。数值伴随数据先在 G3 编排层实现，不改核心返回值、接口或工程包。无独立准入的任何记录只能供研究。桌面选择键归 Shell，Bootstrap 归集成人，A1 不依赖本项。

## 现有类型与缺口

|职责|T 上的现有类型|隔离试验需要补的只读数据|
|---|---|---|
|矩阵/约化|[DenseMatrixBuffer](../../../src/Animusphere.Cufsm/Elements/DenseMatrixBuffer.cs)、[ReducedSystemMatrices](../../../src/Animusphere.Cufsm/Assembly/AssembledSystemMatrices.cs)、[DofReductionMap](../../../src/Animusphere.Cufsm/Assembly/DofReductionMap.cs)、DebugMatrixSnapshot|原自由对、每份派生对及排列哈希，完整映射与尺度。对称化单列来源|
|能力与可用性|[IGeneralizedEigenSolver](../../../src/Animusphere.Cufsm/Contracts/SolverAndBatchContracts.cs) 的 BackendName/Version、SolverPrecisionOptions、BatchAnalysisRequest|后端 ID、实现/库/ABI 版本、摘要、RID、整数宽度、结构、阶数、精度、线程、预算、取消方式、环境探测和不可用原因|
|输入与来源|[AnalysisInput、RunManifest](../../../src/Animusphere.Cufsm/Contracts/AnalysisContracts.cs)、CaseOriginKind、ProjectPackageManifest|Synthetic / FrozenMatlab / ExternalImport / Autonomous 单列数据来源，不能映射到 Official / Derived / Standardized / RealProject 替代。记录来源提交、文件/模型/网格/加载摘要、单位、长度类型及值、端部、项集与重建版本|
|逐次尝试|GeneralizedEigenSolveResult、Diagnostic、ExecutionStatus|有序算法和选项、输入引用、变换、平衡、耗时、工作区和峰值、ABI 与库返回码、失败原因、下一次选择依据或终止理由。首条也要记选择规则与版本|
|认证|GeneralizedEigenCandidate、EigenCandidateDisposition、LengthAnalysisPointResult、BucklingMode|完整齐次谱和分类计数、请求/交付、跨界整簇、左右列、原对残差、误差包围、条件估计、证据与认证方法版本。旧枚举不能表示无穷和不可判，不得用 RejectedNonFinite 代替认证|
|权限|[VerificationStatus、ConvergenceStatus](../../../src/Animusphere.Cufsm/Engineering/DiagnosticsAndStatuses.cs)、AnalysisResult、ModeClassificationResult|后端版本/RID 准入、模型适用性、算法对标、收敛、工程与分类分别判定，关联独立签署版本和范围。缺项拒绝对应权限|

## G3 记录与回接

1. 从 ReducedSystem 的两块方阵读取 Values，验证阶数等于 FreeDofCount、两者排列相同，连接 GeneralizedEigenProblem 与 IGeneralizedEigenSolver.Solve。同步借用期间禁止改写或回收原缓冲。异步/进程边界复制。保留 DebugMatrixSnapshot 和映射，不另建矩阵或求解接口。组合根只显式选获准版本，装配和 UI 均不引用数值实现。G1、GR1 及 ExactInertia（一般非对角块上限 16）继续原回归，保留 MathNet.Numerics 5.0.0 托管路径。
2. 建议每对一个版本化清单和只读数组文件。清单含运行 ID、上述六组数据、上级清单摘要和各文件字节数/SHA-256。矩阵摘要针对确切 binary64 小端序字节，另记录形状、排列和类型。节点、项、DOF 分量和 FreeToFull 顺序明确编码再取摘要。不得归一负零或平均原矩阵后冒用原哈希。逐尝试保存输入输出引用，不复用可写工作区。缺来源、哈希、映射或重建版本，拒绝工程发布。
3. 设 K′=a DᵀKD、Kg′=b DᵀKgD，记录可逆 D、二进制倍率及置换。撤销排列和平衡后 φ=Dψ，原对齐次量 (α,β)=(bα′,aβ′)，避免直接相除溢出。op 1 用 (1,μ)。原自由对完成认证后才按 DofReductionMap.ExpandReducedVector 恢复全量。非对称原对单独认证，禁止用对称化后的计数覆盖。
4. 所有原生槽有原索引和可用性。有限正、负、零、非实、无穷、不可判按代数重数合计 n。无穷保留符号证据或明确无定向，不能从 β 的符号位推断。0/0 属不可判。明确请求 k、可用、交付、短缺、簇成员和区间，跨 k 必须补齐整簇。缺根、预算超限、取消、身份不明或认证失败都无可发布结果。诊断可保留。
5. 原自由对齐次及有限残差 ≤ 1e-8，同模型有效根误差 ≤ 0.1%，孤立 MAC ≥ 0.999，完整簇同维且最大主角 ≤ 1e-6 rad。还须满足更严分项、全谱计数、最低 k、分离、秩与独立 QZ。INFO=0 或新旧后端相符均不足以认证。原型内的状态不写入工程验收。未分类不得用于依赖分类的设计。

[B2 架构断言](../../../tests/Animusphere.Cufsm.Tests/B/ArchitectureDependencyTests.cs) 使用程序集身份白名单，遍历公开/受保护签名、泛型约束、嵌套元素与转发类型，另禁核心 P/Invoke。若新增 BCL 公共类型来自另一程序集，须经 B 显式复核。此测试不证明原生依赖闭包或阻止所有动态加载。不得把第三方矩阵、求解、平台或容器类型加入契约。

只有总控签署独立 B-L / B-G 后才分别开放对应任务。完整 G3 等待 CERT、J-R。B-N、N2 独立验收、B 与总控生产签署、B-K、K、端到端与工程验收顺序不变。
