# ADR-0007 · 普通 FSM 数值后端与阶段试用

2026-12-06，总控通过架构方向和隔离原型的范围。继承 [ADR-0006](ADR-0006-p2.md) 全部准入要求。**B2 审定前不启动原生实现。** 本决定不授予生产依赖、公开分发或 K 接入许可。工程计算与产品试用两线推进。

## 复用边界

C#/.NET 10 保有材料、几何、参考应力、积分、单元、整体组装、约化、模态重构及分析编排。沿用三项目、离线内核、桌面 Avalonia/MVVM。保留 MathNet.Numerics 5.0.0 与 ManagedLinearAlgebraProvider。J 的 DenseMatrixBuffer、ReducedSystemMatrices 和 DofReductionMap 接现有 GeneralizedEigenProblem / IGeneralizedEigenSolver。复用 ReadOnlyMemory<double>、MatrixStorageOrder、DebugMatrixSnapshot。装配不引用求解器实现，UI 只消费业务结果。保留第三方类型不得进入公共 API 的测试。暂不另建 Numerics 或重复矩阵/求解契约。待第二个领域确有共用需求，再提取无工程依赖的分解、线性系统、特征值和诊断。

B2 优先在编排层提供只读伴随元数据，兼容旧 schema。先在隔离工程验证，确有缺口才由 B 改契约。

|记录|最小内容|
|---|---|
|能力与可用性|后端 ID、实现/库/ABI 版本和哈希、RID、整数宽度、支持的矩阵结构/阶数、精度与内存上限、线程/取消能力、环境检测及不可用原因|
|输入与来源|模型/网格/加载、矩阵字节与排列哈希、自由 DOF 映射、数值尺度和重建版本。Synthetic、FrozenMatlab、ExternalImport、Autonomous 分开，缺来源拒绝工程发布|
|逐次尝试|算法、变换、平衡、耗时、工作区、返回码、失败原因、下一次选择依据。记录完整链，禁止静默回退|
|认证|正负无穷/不可判/请求/交付计数、齐次根、完整簇、原坐标残差、误差界、条件估计、认证方法与状态、独立准入版本|
|权限|后端、模型、分类、收敛和工程验收分别判定。未知、取消、拒绝、资源不足均无可发布结果|

组合根显式选已准入版本。Managed、Native、将来的 Python Worker、高精度、稀疏和远端共用业务边界。远端须单独授权传输，Worker 用版本化消息校验端序、维度、哈希、超时、回收与隔离。首版无需安装 MATLAB/Python。G1、GR1、ExactInertia 保留回归，不更改职责。

## 数学路线与停止条件

1. 拒绝非有限、维数/存储错误、公共核、未经批准的约束或不安全 K。先保留原始自由矩阵。物理量纲规范化平移与转角，记录可逆 D 和二进制缩放，合同变换后用 φ=Dψ 还原。两矩阵不同倍率时还原 λ 比例。近对称的平均版本要单独编号，不能以其计数覆盖原始对。
2. 对严格对称、K 正定的对，优先 [DSYGVD](https://www.netlib.org/lapack/explore-html/d5/d0e/group__hegvd_gaf0bdec790208a5a56bbe0a5abcf581d0.html) 解 Kgψ=μKψ。只在有证据的非零 μ 上取倒数。弱方向不设经验阈值归零。奇异或不定 Kg 可存在。禁止显式求逆。
3. 请求未获认证时，记录原因后尝试 [DGGEVX](https://www.netlib.org/lapack/explore-html/d9/d3e/dggevx_8f_source.html) BALANC=N。保留 α/β、左右向量、尺度和平衡下的条件估计。其他平衡策略需同输入比较。β=0 的数值输出须核验核维数，0/0、非实、溢出和不可分离簇不得伪装为无穷或删除。求解器 INFO=0 不证明成功。必要时采用精确/区间认证及重算，否则整组拒绝。
4. 低成本研究先验证正定、零方向与全谱界。对称定对可用带舍入误差包围的 LDLᵀ 惯性计数 Kg−tK，区间两端差给 μ 根数，必须覆盖尾谱及 μ=0。只依据可证明的共同零块分块。含零主元、重叠区间或不安全界升级精度。非对称原对另用广义 Schur 分离估计加验证性包围或精确证书，不套用对称惯性。不能依靠事后知道参考解选路线。
5. 对原矩阵验齐次残差 ‖βKφ−αKgφ‖ / ((|β|‖K‖+|α|‖Kg‖)‖φ‖)，核对有限根原式、计数、区间分离、最低 k 及跨边界整簇。子空间用统一物理尺度下秩与主角，孤立向量用 MAC。残差、条件估计和两种同源 QZ 相符不能替代完整性。原输入、对称化、N 重建和 J 组装独立归档。时限或内存不足显式拒绝。

## 原型审批与许可证

批准送 B 审定的唯一实现范围为隔离目录 `experiments/G3/` 与其报告。优先自建可追溯 OpenBLAS/LAPACK 的薄 C ABI，固定导出版本、LP64、列主序和 leading dimension。复制只读输入，查询并限制工作区，检查整数溢出和 Fortran 字符参数，C# 不直接绑定私有符号。校验本地加载路径、线程、取消、原生内存归属与异常返回。每个 RID 在准入前进行实测，记录失败加载、离线依赖和实测资源。当前先验证 win-x64，osx-arm64 与 linux-x64 随各自后续交付验证。任何超范围变更须新决定。

[研究库版本与哈希](../tasks/G2/libs.json) 仅代表本轮研究环境。NumPy 与 SciPy 的库/整数宽度不可互换。核查 [LAPACK](https://www.netlib.org/lapack/LICENSE.txt)、[OpenBLAS](https://github.com/OpenMathLib/OpenBLAS/blob/v0.3.30/LICENSE) 及确切发行物、编译器和线程运行库的版权、许可全文、通知、源码供应义务和 SBOM。禁止直接分发 wheel 私有库。pyCUFSM LGPL-3.0、FLINT 及打包运行库另审，均不进入产品。Alpha 包仅汇集现有 NuGet 元数据、可得的顶层通知、.NET 与 CUFSM 许可，尚无对外再分发审定。

签署顺序为 B2 ABI/许可/预算 → G3 隔离原型+认证机制 → N2 按当前交付 RID 独立复核（平台顺序见 [ADR-0010](ADR-0010-p3.md)）→ B 与总控生产准入 → K → 端到端、收敛与工程签署。[任务书](../NEXT_TASKS.md)载明并行范围。[阶段交付制度](../reviews/alpha1/BUILD.md)适用于后续所有主要版本。
