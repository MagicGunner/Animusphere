# CERT · ADR-0007 在线谱认证判据与盲选实证报告

- **日期**：2026-12-06
- **工作树 / 分支**：`D:/00-Code/Animusphere-cert` / `codex/cert`
- **锁定基点**：`refs/tags/alpha2-plan-base^{commit}` = `aaf7ec3584cbba1ca1074bc106249eced41533ae`
- **执行平台**：Windows x64（`.NET SDK 10.0.115`、`Python 3.11.9`、`NumPy 2.4.6`、`SciPy 1.17.1` / LP64 OpenBLAS `0.3.30`、`python-flint 0.9.0` / FLINT `3.6.0`、`psutil 7.2.2`、`threadpoolctl 3.8.0`）
- **白名单范围**：仅改动 `experiments/CERT/` 与 `docs/tasks/CERT/`。未改动生产源码、`ExactInertia`、共享项目文件、包锁、CI、冻结基准或任何其他工作树。
- **准入结论**：**在线盲选认证判据通过 Windows x64 离线验证（179/179 零假阳性、零假阴性，22/22 最小与假阳性反例通过，实际 J-01 输入完成独立复核）**；本任务仍属隔离算法研究，**不解锁 K、不替换 `ExactInertia`、不修改生产依赖**。跨平台（Linux x64 / macOS ARM64）与 G3 原生 C ABI 实测标记 **NotRun / Blocked**，待 B2 签署与 G3/N2 接入后复核。

---

## 1. 在线认证判据与数学规则

在线引擎实现于 [certifier.py](../../../experiments/CERT/certifier.py)，严格保持**盲选（Blind）**：唯一入口 `certify_pencil(K, G, request, budget)` 仅接受原始双精度矩阵 `(K, G)`、请求阶数 `request` 及资源预算 `CertBudget`，不接收算例名，不读取任何参考解或 G2 归档文件（已由 `verify_blind.py` 的 AST 静态审计验证：零文件 I/O、零 `csv`/`pathlib`/`os`/`scipy.io` 导入、零算例名常量）。

### 1.1 Stage 0 · 准入守卫、无损缩放与精确结构分块
1. **取消、超时与资源预算**：逐层检查协作取消标志 `cancel_event`、硬截止时间 `timeout_s`、阶数上限（默认 `max_order = 240`）与稠密工作内存估算（`12 × 8 × n²` 字节 $\le$ `max_memory_bytes`）。任一超限即显式返回 `Cancelled` / `Timeout` / `BudgetExceeded`，发布集合为空。
2. **有限性与对称性分类（严禁以平均矩阵覆盖原始对计数）**：
   - 拒绝任意 `NaN` / `±Inf`（`NonFinite`）。
   - 严格区分三类：`StrictSymmetric`（比特级 $K = K^T$ 且 $G = G^T$）、`NearSymmetric`（非比特对称且最大相对偏差 $\le 10^{-12}$）、`Asymmetric`（$> 10^{-12}$）。FSM 模式下默认拒绝 `Asymmetric`；通用非对称模式下禁止套用对称惯性或 `DSYGVD`，仅走非对称路径。
3. **无损二进制缩放**：分别提取 $e_K = \operatorname{ilogb}(\max|K|)$、$e_G = \operatorname{ilogb}(\max|G|)$ 并验证 `ldexp` 往返比特无损（否则拒绝 `ScaleLoss`）。所有 $\lambda$ 比例通过精确二进制指数平移 $2^{e_K - e_G}$ 还原。
4. **全局正定性与安全下界证明（必须在分块之前执行）**：
   - 采用 Higham 定理 10.5 与 Weyl 扰动界构成纯双精度 **Rump-Shifted Cholesky 正定性证明**：在精确 2 的幂对角平衡 $H = D \tilde{K}_s D$ 上对 $H - \alpha I$（$\alpha = \frac{2(n+1)u}{1-4(n+1)u}\operatorname{tr}(H) + 4u\max_i H_{ii} + 2\|K_a\|_F\max D^2$）执行 Cholesky，成功且主元 $> 10^{-150}$ 即数学证明 $K_s \succ 0$；边界情形升级至 FLINT 160-bit `arb_mat` 合同严格对角占优证明。
   - 若正定性失败：对 $n \le 32$ 用 FLINT 精确有理秩检验 $\operatorname{rank}_{\mathbb{Q}}([K; G]) < n$ 区分 `SingularPencil`（公共核）与 `NonPositiveK`；对 $n > 32$ 辅以堆叠 SVD 探针。
   - 在**完整原矩阵**上执行全局 `SmallPivot` 守卫（$\tilde{K}_s - 10^{-12}\|\tilde{K}_s\|_\infty I$ Cholesky），避免分块后丢失跨块刚度比（见反例 `FP_SmallPivotUnsafeK`）。
5. **精确非零连通分量分块**：仅按比特精确非零图 `(K != 0) | (K.T != 0) | (G != 0) | (G.T != 0)` 拆分独立子块（零阈值截断）。零 $G$ 子块在 $K \succ 0$ 获证后直接认证为精确 $\lambda = \infty$；$1 \times 1$ 子块用精确有理数 `fmpq` 直接与精确十进制底限 `fmpq(1, 10^12)` 比较。

### 1.2 带误差界的惯性计数、Gershgorin 包围、零核与完整簇分离
1. **严格浮点三矩阵乘积误差界（`triple_bound`）**：对 $A = U^T \tilde{K} V$、$B = U^T \tilde{G} V$ 用 4 次 BLAS DGEMM 给出逐元素数学上界 $E_A \ge |U^T \tilde{K} V - \hat{A}|$、$E_B \ge |U^T \tilde{G} V - \hat{B}|$。经 1360 项宽尺度（$2^{\pm 20}$）矩阵与 256-bit `arb_mat` 独立核验，零违例，最大实际误差/上界比 `0.1515`。
2. **独立误差包围 Bunch-Kaufman $LDL^T$ 合同惯性计数（`verified_ldl_inertia`，仅用于严格对称定对）**：
   - 在移位 $t$ 处分解 $P(\tilde{G} - t\tilde{K})P^T \approx L \hat{D} L^T$，对 $1\times 1$/$2\times 2$ 块构造 $W = |\hat{D}|^{-1/2} Q^T L^{-1} P$。
   - 由 `triple_bound` 严格界定 $\|W(\tilde{G} - t\tilde{K})W^T - J\|_2 \le \min(\|\cdot\|_F, \|\cdot\|_\infty) < 1$（$J = \operatorname{diag}(\pm 1)$）。一旦界 $< 1$，由 Weyl 不等式与 Sylvester 惯性定律**同时证明 $W$ 与 $\tilde{G} - t\tilde{K}$ 均非奇异且精确惯性等于 $J$ 的正负号数**，完全独立于特征值求解器。
   - 在 $t = 0$（正/负计数）、尾谱上下界 $t_{\text{lo}}, t_{\text{hi}}$（覆盖全部 $n$ 根）以及全局前缀簇切分点 $t_{\text{cut}}$ 上执行独立惯性复核；奇异 $G - tK$ 必然被拒绝。
3. **等价矩阵 Gershgorin / 对角相似全谱包围（`certify_gershgorin_block`）**：
   - 当 $\|A - I\|_F \le \theta_A < 0.5$ 时证明 $U, V, K$ 均可逆，进而界定 $M = A^{-1} B = \hat{M} + E_M$ 的逐元素扰动上界 $\bar{E}_M$。
   - 在四组全局有效相似变换（行/列及 $|\hat{\mu}|$ 缩放行/列）下按实区间左端点排序合并复平面连通圆盘分量：
     - **严格对称块**：由对称性 + $K \succ 0$ 保证全实谱，允许重根/近重根圆盘重叠，要求整簇 $\lambda$ 相对半宽 $\le 10^{-3}$、不跨零、不跨 `1e-12` 底限，并计算广义 **Davis-Kahan $\sin\Theta$** 子空间扰动界。
     - **近对称 / 非对称块**：**严禁假定重叠多根圆盘为实谱**！仅当每个有限连通分量基数为 `1` 时，利用实矩阵复共轭成对性质数学证明该根严格为实；任意有限分量基数 $\ge 2$ 立即升级精度（彻底杜绝 `FP_TinySkewComplexPair` 类假阳性）。
4. **零核认证与精确秩-Gershgorin 收缩定理**：
   - 若任何圆盘含 $0$ 且处于 Tier 1，禁止按经验阈值归零，立即升级 Tier 2。
   - 在 Tier 2 对 $n_b \le 32$ 子块用精确有理秩计算 $m_0 = n_b - \operatorname{rank}_{\mathbb{Q}}(G_b)$（非严格对称时同时校验链矩阵 $H_b = \begin{bmatrix} G_b & K_b \\ 0 & G_b \end{bmatrix}$ 的秩等于 $n_b + \operatorname{rank}_{\mathbb{Q}}(G_b)$，排除亏格无穷 Jordan 链，见 `FP_DefectiveInfiniteChain_General`）。
   - 用精确有理零空间替换零核列后，若含 $0$ 的 Gershgorin 连通分量基数**严格等于 $m_0$** 且与其余 $n_b - m_0$ 个非零圆盘不交，则数学证明恰好有 $m_0$ 个精确 $\mu = 0$（$\lambda = \infty$）根且其余 $n_b - m_0$ 个有限根全部被严格包围；若含 $0$ 分量基数 $> m_0$（存在极弱有限尾根，如 `raw_ssPureBending`），立即升级 Tier 3。
5. **广义 Schur 分离估计（`generalized_schur_sep`）**：Tier 2 对通过的块记录 `ordqz` 分离度估计（$n \le 24$ 为广义 Sylvester 算子最小奇异值，$n > 24$ 为块谱最小弦距）供诊断审计。
6. **跨块完整簇分离与发布规则**：
   - 汇总全部分块后验证总重数守恒 $\sum m_c + m_\infty = n$（含全部尾谱）。
   - 按认证区间上下界检查第 $h$（请求阶数）处的簇边界：须证明相邻组间**确定分离**（$\lambda_{\text{next,lo}} - \lambda_{\text{last,hi}} > 10^{-6}\lambda_{\text{next,hi}}$）或**确定同簇**（$\lambda_{\text{next,hi}} - \lambda_{\text{last,lo}} \le 10^{-6}\lambda_{\text{next,lo}}$）；若区间宽度跨过 $10^{-6}$ 阈值，仅对边界所涉分块升级 Tier 3 复算，仍不可判则拒绝 `AmbiguousClusterBoundary`。
   - 复核已发布前缀原坐标齐次残差 $\le 10^{-8}$ 及所有多根簇 SVD 奇异值比 $\sigma_{\min}/\sigma_{\max} > 10^{-12}$。正根总数 $< h$ 时明确返回 `InsufficientRoots` 且不发布任何模态。

### 1.3 分层升级、拒绝与超时状态机

| 层级 | 方法 | 适用与升级/拒绝条件 |
|---|---|---|
| Tier 0 | `Guard` / `ExactZeroG` | 取消、超时、超阶/超内存、非有限、非对称超限、公共核 `SingularPencil`、非正定 `NonPositiveK`、全局 `SmallPivot` 立即拒绝；零 $G$ 子块直接认证 |
| Tier 1 | `DSYGVD + Gershgorin (+ VerifiedLDL)` / `ExactScalar1x1` | 严格对称与近对称块首选；原坐标左右残差 $> 10^{-8}$、圆盘含零、相对误差界 $> 10^{-3}$、近对称重叠簇、跨底限或 $LDL^T$ 惯性未证 $\to$ 升级 Tier 2 |
| Tier 2 | `DGGEVX-N + ExactNullity + Gershgorin + ordqz` | 不默认启用 `S/B` 平衡；若含亏格无穷链直接拒绝 `DefectiveInfiniteChain`；若出现复候选、$0/0$、大块近零 $\beta$、残差超限、含零分量超核维数或候选与认证计数不符 $\to$ 升级 Tier 3 |
| Tier 3A | `Rational384`（FLINT `fmpq_mat` + `arb_mat`，$n_b \le 32$） | 受 `allow_tier3`、`timeout_s`、`max_ball_order` 约束；检出复谱立即拒绝 `ComplexSpectrum`；非有理重根转 Tier 3B |
| Tier 3B | `Ball160` $\to$ `Ball288`（FLINT `acb_mat`） | 160-bit 不足自动升 288-bit；检出非实球立即拒绝 `ComplexSpectrum`；无法分离且非严格对称 $\to$ 拒绝 `UncertifiedSpectrum` |
| Tier 3C | `SymCluster288`（**仅限严格对称**） | 仅当 `StrictSymmetric` 且 `arb_mat` 正定获证时启用；仍失败则拒绝 `UncertifiedSpectrum` |

---

## 2. 最小反例与假阳性反例验收（22 / 22 通过）

完整明细见 [counterexamples.csv](counterexamples.csv)。核心假阳性阻断验证如下：

| 反例类别 | 代表用例 | 朴素认证器的假阳性风险 | CERT 实际行为与耗时 |
|---|---|---|---|
| 近对称微扰成复根 | `FP_TinySkewComplexPair`（$10^{-14}$）、`FP_NearSymDoubleRoot_1e16Skew`（$10^{-16}$） | 平均化后套用对称惯性，错把零实根的复共轭对当成 2 个实根 | Tier 1 拒绝近对称重叠簇 $\to$ Tier 3A 证明 `ComplexSpectrum` 并拒绝（`1.3–1.7 ms`） |
| 近对称微扰变秩 | `FP_TinySkewRankLift`（$G_{12}=-G_{21}=10^{-14}, G_{22}=0$） | 平均化把满秩 $G$（$\lambda_2=10^{28}$）降为秩 1 错报无穷根 | Tier 2 检出候选/认证计数冲突 $\to$ Tier 3A 认证 2 个有限正根、0 无穷（`1.84 ms`） |
| 低残差高根误 | `FP_ResidualOK_RootWrong_d52`（$\delta = 2^{-52}$） | `DSYGVD`（20% 误）与 `DGGEVX-N`（27.3% 误）残差均 $\sim 2\times 10^{-16}$ | Tier 1/2 Gershgorin 拒绝 $\to$ Tier 3A 精确认证 $\lambda_2 = 2^{52}$（`1.32 ms`） |
| 真零核 vs 弱有限根 | `FP_TrueNull_n17`（$d=0$）与 `FP_WeakFinite_n17_d48`（$d=2^{-48}$） | 经验阈值会误杀弱方向或把真零变有限根 | `d=0` 在 Tier 2 证 16 正 1 无穷（`3.97 ms`）；`d=2^-48` 在 Tier 3A 证 17 正 0 无穷（`3.62 ms`） |
| 簇边界截断 | `FP_BorderlineCluster_Inside`（$0.9999\times 10^{-6}$）vs `Outside`（$1.0001\times 10^{-6}$） | 浮点误差翻转簇归属或按 `request=1` 截簇 | 按认证区间严格输出 `pub=2` 与 `pub=1`（`0.84–1.00 ms`） |
| 底限精确值 | `FP_FloorExactCoupled`（精确 $\lambda = 10^{-12}$ 耦合对） | 浮点倒数或二进制 `1e-12` 近似误判为正根 | 精确十进制底限 `fmpq(1,10^12)` 判为 `floor=2, pos=0` $\to$ `InsufficientRoots`（`1.23 ms`） |
| 亏格无穷链 | `FP_DefectiveInfiniteChain_General`（$G=\begin{bmatrix}0&1\\0&0\end{bmatrix}$） | 仅凭 $\dim\ker G = 1$ 漏计代数重数为 2 的无穷链 | 链矩阵秩校验识别并拒绝 `DefectiveInfiniteChain`（`0.46 ms`）；FSM 守卫直接拒绝 `Asymmetry` |
| 公共核与不安全 $K$ | `FP_CommonNullSingular_3x3`、`FP_SmallPivotUnsafeK`、`FP_SubtleIndefiniteK` | `0/0` 伪有限根、分块掩盖对角比 $10^{-13}$、正对角不定 $K$ | Tier 0 分别精确拒绝 `SingularPencil`、`SmallPivot`、`NonPositiveK`（`0.09–0.14 ms`） |
| 隐藏尾谱与低请求 | `FP_HiddenTailRoot_Tier3Allowed` / `Tier3Blocked`（$n=18, \text{req}=1$，尾部藏 $d=2^{-52}$ 块） | 只验最低根 $0.1$ 放行未认证尾谱 | 允许 Tier 3 时仅升级尾块认证全部 18 根；禁用 Tier 3 时拒绝 `EscalationBudgetRefused` |
| 资源/超时/取消 | `FP_OrderBudgetExceeded`、`FP_MemoryBudgetExceeded`、`FP_PreCancelled`、`FP_HardTimeout` | 超限截断或返回未认证部分结果 | 全部显式拒绝、零发布（`< 0.02 ms`） |

---

## 3. 179 对 G2 存档盲选与独立事后对标结果

全量 179 对盲测明细见 [blind_179_summary.csv](blind_179_summary.csv)，独立对标 JSON 见 [independent_audit.json](independent_audit.json)。

### 3.1 盲选路径分布与耗时（3 进程受控并行，每进程单 BLAS 线程）
- **179 对总墙钟耗时**：**33.82 s**（全进程最高峰值工作集 `134.8 MiB` / 单例 `132.8 MiB`）。
- **状态完全匹配 G2 独立离线证书（零假阳性、零假阴性）**：
  - `Certified`：**167 / 167**（Tier 1: **123**，Tier 2: **5**，Tier 3A: **9**，Tier 3B: **30**）
  - `InsufficientRoots`：**7 / 7**（`Short`, `Tension`, `Unloaded`, `Floor`, `d-58s-700`, `d-58s0`, `d-58s700`）
  - 守卫拒绝：**5 / 5**（`NonPositiveK`: 3，`SmallPivot`: 1，`SingularPencil`: 1）

| 状态 / 最高层级 | 数量 | 单例耗时中位数 (ms) | 单例耗时范围 (ms) | 累计耗时 (ms) | 代表算例 |
|---|---:|---:|---:|---:|---|
| `Certified / Tier1` | 123 | 6.11 | 0.92 – 24.09 | 795.84 | 全 109 对非纯轴压 R40（含 240 阶）、`len_001/020/029`、`bend_5/30`、`cc_135`、`sc_135`、`integral_*Compression` |
| `Certified / Tier2` | 5 | 3.71 | 1.72 – 11.61 | 30.99 | `len_055`、`block16-null`、`block17-null`、`block64-null`、`Singular` |
| `Certified / Tier3A` | 9 | 4.38 | 1.45 – 1639.96 | 3816.15 | `d-52s*`（3）、`block*-tiny`（3）、`raw/average_ssPureBending`、`raw_ssUniformCompression` |
| `Certified / Tier3B` | 30 | 1877.43 | 720.83 – 10235.04 | 87613.58 | 27 对近对称双根 `R40_*_P_2`、`raw_ccUniformCompression`、`len_100`、`integral_ssPureBending` |
| `InsufficientRoots` | 7 | 0.99 | 0.44 – 1.39 | 6.43 | `Unloaded`, `Floor`, `Short`, `Tension`, `d-58s*` |
| `Guard Refusal` | 5 | 0.20 | 0.12 – 0.25 | 0.99 | `Zero`, `Complex`, `IndefiniteK`, `SmallPivot`, `CommonNull` |

### 3.2 代表算例对比 G2 离线全谱证书的加速效果

| 算例 | 阶数 | 盲选层级与路径 | CERT 在线耗时 | G2 离线证书耗时 | 加速比 |
|---|---:|---|---:|---:|---:|
| `R40_20_9000_S-C_Mx_4` | 240 | Tier 1 · `DSYGVD+Gershgorin` | **24.09 ms** | 29244.16 ms | **1214×** |
| `R40_20_9000_S-C_Mx_2` | 144 | Tier 1 · `DSYGVD+Gershgorin` | **8.33 ms** | 12219.43 ms | **1467×** |
| `integral_ccUniformCompressionL3000mmM123` | 96 | Tier 1 · `DSYGVD+Gershgorin+VerifiedLDL` | **12.60 ms** | 12960.48 ms | **1029×** |
| `integral_ssUniformCompressionA200mm` | 32 | Tier 1 · `DSYGVD+Gershgorin+VerifiedLDL` | **3.09 ms** | 354.77 ms | **115×** |
| `len_055` | 76 | Tier 2 · `DGGEVX-N+Gershgorin` | **11.61 ms** | 2056.85 ms | **177×** |
| `len_001` | 76 | Tier 1 · `DSYGVD+Gershgorin` | **3.38 ms** | 408.63 ms | **121×** |
| `raw_ssPureBending1kNmL3000mmM123` | 96 | Tier 3A · `Rational384` | 1639.96 ms | 1671.18 ms | 1.02×（必须高精度） |
| `integral_ssPureBending1kNmL3000mmM123` | 96 | Tier 3B · `Ball288` | 1710.34 ms | 1709.60 ms | 1.00×（必须高精度） |

### 3.3 独立事后对标最差指标（167 对已认证前缀 vs G2 离线证书）
- **输入 SHA-256 校验**：179/179 与 `docs/tasks/G2/inventory.csv` 逐比特一致。
- **全谱计数 `(pos, neg, inf, floor)`**：174/174 适用矩阵 100% 一致；发布前缀长度（含全部边界整簇：`Repeated`/`Near`=3、闭口轴压=7、两项 R40 轴压=7）167/167 一致。
- **最差发布根相对误差**：`3.391 × 10⁻⁷`（门槛 `≤ 1.0 × 10⁻³`）
- **最差原坐标齐次残差**：`1.928 × 10⁻¹⁵`（门槛 `≤ 1.0 × 10⁻⁸`）
- **最差孤立模态 `1 − MAC`**：`3.362 × 10⁻¹³`（`MAC ≥ 0.99999999999966`，门槛 `≥ 0.999`）
- **最差整簇最大主角**：`6.180 × 10⁻¹¹ rad`（门槛 `≤ 1.0 × 10⁻⁶ rad`）

---

## 4. 实际 Task J 组装输入复核（含 J-01）

通过隔离的 .NET 10 导出器 [JExporter](../../../experiments/CERT/JExporter/Program.cs) 直接调用锁定 Release 构建的 `Animusphere.Cufsm.dll` 导出 10 组真实 J 组装矩阵（未改 `src/` 或 `tests/`），逐一执行盲选在线认证与独立复核。完整明细见 [j01_summary.csv](j01_summary.csv)。

| 算例 | 阶数 | 对称性 | 认证状态 / 层级 | 计数 (正/负/无穷) | 发布 | 最差发布残差 | 耗时 (ms) |
|---|---:|---|---|---|---:|---:|---:|
| `J01_PB_Centroid` | 96 | `StrictSymmetric` | `Certified` / **Tier 2** | **42 / 42 / 12** | 6 | `1.39e-16` | **16.8** |
| `J01_PB_FrozenStress` | 96 | `StrictSymmetric` | `Certified` / **Tier 2** | **42 / 42 / 12** | 6 | `1.04e-16` | **16.9** |
| `J_Box_SS_UniformComp_a200` | 32 | `StrictSymmetric` | `Certified` / **Tier 1** | 32 / 0 / 0 | **7**（补齐 6/7 簇） | `1.88e-16` | **3.4** |
| `J_Box_CC_UniformComp_L3000`（原始） | 96 | `NearSymmetric`（`7.64e-18`） | **`UncertifiedSpectrum`** / Tier 3B | — | **0（显式拒绝）** | — | 782.5 |
| `sym_J_Box_CC_UniformComp_L3000`（另编号） | 96 | `StrictSymmetric` | `Certified` / **Tier 1** | 96 / 0 / 0 | **7**（补齐 6/7 簇） | `7.68e-18` | **9.0** |
| `J_Official_len_001` | 76 | `StrictSymmetric` | `Certified` / **Tier 1** | 76 / 0 / 0 | 10 | `8.18e-18` | 16.9 |
| `J_Official_len_055` | 76 | `StrictSymmetric` | `Certified` / **Tier 1** | 76 / 0 / 0 | 10 | `3.74e-17` | 10.2 |
| `J_Official_len_100` | 76 | `StrictSymmetric` | `Certified` / **Tier 2** | 76 / 0 / 0 | 10 | `3.85e-16` | 12.9 |
| `J_Derived_cc_135` | 120 | `NearSymmetric`（`1.60e-17`） | `Certified` / **Tier 1** | 120 / 0 / 0 | 6 | `2.70e-17` | 6.4 |
| `J_Derived_sc_123` | 120 | `StrictSymmetric` | `Certified` / **Tier 1** | 120 / 0 / 0 | 6 | `2.56e-17` | 23.3 |
| `J_Derived_pb_a30` | 40 | `StrictSymmetric` | `Certified` / **Tier 1** | 20 / 20 / 0 | 10 | `1.65e-15` | 4.3 |

### 关键工程发现（供 J-R / B2 / G3 跟踪）
1. **J-01 闭口纯弯实际输入（`J01_PB_Centroid` 与 `J01_PB_FrozenStress`）**：
   - 两份输入的 $K$ 比特相同（SHA-256 `91d799e9...`），$K_g$ 因形心应力与冻结应力差异而哈希不同（`be77529e...` vs `2c9b799d...`），但二者均为严格对称、精确拆分为 3 个 $32\times 32$ 项块，独立有理秩核验每块 $\operatorname{rank}_{\mathbb{Q}}(G_b) = 28$（总计 12 个精确零核，**42 正 / 42 负 / 12 无穷**），不存在 MATLAB 原始矩阵的 6 个 $10^{24}$ 弱有限尾根。因此 CERT 在 **Tier 2 仅用 ~17 ms** 即完成全谱认证！
   - 最低 6 根：`830.482461, 994.258323, 1008.326715, 1405.519311, 1498.273613, 1833.285553`，与 MATLAB 参考值相对差 $< 10^{-11}$，原坐标残差 $\le 1.39 \times 10^{-16}$。
2. **重要实测发现——`J_Box_CC_UniformComp_L3000` 的 1-ULP 跨项非对称**：
   - 实际 J 组装的 C-C 方管均压矩阵在 $(m=1, 3)$ 耦合块存在 48 个 1-ULP 非对称项（`ElasticAsymRelFro = 7.64e-18`），恰与方管四重对称精确重根叠加。
   - **CERT 未静默平均化，亦未降门槛放行**，在 288-bit 仍无法在非对称矩阵上排除复共轭微劈裂后，诚实返回 `UncertifiedSpectrum`（0 发布）；当按 ADR-0007 规则 1 显式构造**独立编号**的平均副本 `sym_J_Box_CC_UniformComp_L3000` 时，Tier 1 在 `9.0 ms` 内完成认证并补齐第 6/7 重根簇（原矩阵残差亦为 `7.68e-18`）。
   - **对 J-R / 组装层的建议**：C-C/S-C 跨项整体组装在累加 $(m, n)$ 与 $(n, m)$ 块时保证比特级上/下三角对称，可直接消除此类 1-ULP 伪非对称，并把 27 组 `R40_*_P_2` 轴压工况的在线认证时间从 `~2 s`（Tier 3B）降至 **`~10 ms`（Tier 1）**！

---

## 5. 并行、资源预算、超时与进行中取消实测

完整 JSON 见 [stress_report.json](stress_report.json)（18 组跨层级代表矩阵，单进程 `OPENBLAS_NUM_THREADS=1`）：

| 测试项 | 配置 | 实测结果 | 峰值工作集 / 延迟 | 结论 |
|---|---|---|---|---|
| 受控并行扩展 | 1 / 2 / 3 工作进程（18 组代表例） | 墙钟 `14.22 s` $\to$ `8.00 s` $\to$ `5.79 s`（`2.46×` 加速），三档状态 100% 确定性一致 | 单进程峰值 `127.0 – 132.8 MiB`（`132.8 MiB` @ 1 worker） | Pass |
| 硬超时拒绝 | `integral_ssPureBending` 设 `timeout_s = 0.05` | 返回 `Timeout`，`published_count = 0`，`Block0Failed(Timeout)` | `601.62 ms`（单次 FLINT `ball160` 原子调用结束后立即中止，未进 `ball288`） | Pass |
| 升级预算拒绝 | `allow_tier3=False` 测 `raw_ssPureBending` / `d-52s0` | 均返回 `EscalationBudgetRefused`，`published_count = 0` | `6.31 ms` / `1.13 ms` | Pass |
| 阶数预算拒绝 | `max_order=200` 测 `R40_20_9000_S-C_Mx_4`（$n=240$） | 返回 `BudgetExceeded`，`published_count = 0` | `0.66 ms` | Pass |
| 进行中协作取消 | 子进程运行 `integral_ssPureBending`，15 ms 后触发 `cancel_event` | 退出码 `0`，返回 `Cancelled`，`published_count = 0` | 取消信号至丢弃结果延迟 **`583.8 ms`**（等待当前原子 FLINT 调用退出并丢弃），峰值 `88.6 MiB` | Pass |

> **注意**：当前 Python/FLINT 原型中的 `acb_mat.eig` 为原子 C 调用，无法在调用内部抢占，因此进行中取消与硬超时均呈协作式退出（最坏响应取决于当前单次原子调用耗时，G3 原生 C ABI 应在逐块/逐阶段边界及外部进程隔离中继续控制取消延迟）。

---

## 6. 交付清单、命令记录与阻塞项

- **接口与契约建议**：详见 [interfaces-b2-g3.md](interfaces-b2-g3.md)（面向 B2 的只读伴随记录建议与面向 G3 的最小 C ABI / 诊断负载规范，保留 `ExactInertia` 不变）。
- **独立复现步骤**：详见 [reproduce.md](reproduce.md)。
- **修改与新增文件（全部在白名单 `experiments/CERT/` 与 `docs/tasks/CERT/` 内）**：
  - `experiments/CERT/certifier.py`
  - `experiments/CERT/counterexamples.py`
  - `experiments/CERT/run_benchmark.py`
  - `experiments/CERT/verify_blind.py`
  - `experiments/CERT/JExporter/Directory.Build.props`
  - `experiments/CERT/JExporter/JExporter.csproj`
  - `experiments/CERT/JExporter/Program.cs`
  - `docs/tasks/CERT/README.md`
  - `docs/tasks/CERT/interfaces-b2-g3.md`
  - `docs/tasks/CERT/reproduce.md`
  - `docs/tasks/CERT/blind_179_summary.csv`
  - `docs/tasks/CERT/j01_summary.csv`
  - `docs/tasks/CERT/counterexamples.csv`
  - `docs/tasks/CERT/stress_report.json`
  - `docs/tasks/CERT/independent_audit.json`
- **未执行 / 阻塞项**：
  - **Linux x64 / macOS ARM64 跨平台实测**：**NotRun / Blocked**（本机为 Windows x64，且本任务禁止推送触发远端 CI）。
  - **C# 原生 C ABI（G3）与生产求解器（K）接线**：**NotRun / Blocked**（须待 B2 签署 ABI/许可/预算后由 G3 与 N2 依次执行；本任务不改 `src/`）。
  - **界面实跑与截图**：不适用（CERT 为纯数值算法研究任务，无桌面 UI 改动）。
