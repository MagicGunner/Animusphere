# CERT 面向 B2 / G3 的接口与契约建议

本文档基于 CERT 在 179 对 G2 存档、22 项最小/假阳性反例与 11 组 Task J 实际矩阵上的盲选实证，向 **B2**（核心伴随契约与预算审批）和 **G3**（隔离 .NET 10 + 最小 C ABI 原型）提交只读接口建议。

**硬性边界**：
- **不替换 `ExactInertia`**（`src/Animusphere.Cufsm/Numerics/ExactInertia.cs` 继续保留为 GR1 历史回归与受限小阶精确检查）。
- **不破坏 `schema 1.0.0` 与现有 `IGeneralizedEigenSolver` / `GeneralizedEigenSolveResult`**；所有新增字段以可选只读伴随元数据提供，严禁泄漏任何第三方类型（MathNet / FLINT / SciPy / 原生指针）进入公共契约。
- **不提前解锁 K、不引入生产依赖**。

---

## 1. 给 B2 的伴随契约建议（Contracts 只读伴随记录）

按 [ADR-0007](../../adr/ADR-0007-alpha.md) 的五类最小记录（能力与可用性、输入与来源、逐次尝试、认证、权限），建议 B2 在审定核心伴随元数据时覆盖以下语义（所有类型为纯 BCL 值类型/不可变 `record`）：

### 1.1 认证状态与显式拒绝枚举（不允许模糊合并）
```csharp
public enum SpectrumCertificationStatus
{
    NotCertified = 0,            // 未运行或外部不可验证来源
    CertifiedFullSpectrum = 1,   // 完整谱、零核、尾谱、边界整簇与残差全部获证
    InsufficientPositiveRoots = 2, // 完整谱获证，但有效正根总数 < RequestedModeCount
    RefusedGuard = 3,            // NonFinite / InvalidInput / Asymmetry / NonPositiveK / SmallPivot / SingularPencil / ScaleLoss
    RefusedMathematical = 4,     // ComplexSpectrum / DefectiveInfiniteChain / AmbiguousClusterBoundary / ClusterRankDeficient / UncertifiedSpectrum
    RefusedResourceBudget = 5,   // BudgetExceeded / EscalationBudgetRefused
    RefusedTimeout = 6,
    Cancelled = 7
}

public enum InputSymmetryClassification
{
    StrictSymmetric = 0,   // K == K^T && Kg == Kg^T 比特级严格对称
    NearSymmetric = 1,     // 0 < maxRelAsym <= SymmetryTolerance（禁止用平均矩阵计数覆盖原对）
    Asymmetric = 2         // 超出对称容差（仅非对称路径，或 FSM 守卫拒绝）
}

public enum CertificationTier
{
    Tier0GuardOrExactZero = 0,
    Tier1SymmetricReciprocalOnline = 1, // DSYGVD + Gershgorin (+ Verified LDL^T Inertia)
    Tier2HomogeneousQzOnline = 2,       // DGGEVX-N + ExactNullity + Gershgorin + ordqz
    Tier3AExactRational = 3,            // 小块精确有理特征多项式（n_b <= 32）
    Tier3BIntervalBall = 4,             // 高精度复区间球包围（160 -> 288 bit）
    Tier3CStrictSymClusterBall = 5      // 仅限 StrictSymmetric 的多根簇区间包围
}
```

### 1.2 伴随诊断负载（只读、可空附加，向后兼容现有 `GeneralizedEigenSolveResult`）
1. **`SpectrumCertificationRecord`**（挂接在编排层伴随结果或可选属性，保持 `GeneralizedEigenSolveResult` 原构造函数/序列化兼容）：
   - **输入与对称性溯源**：`KSha256`, `KgSha256`, `SymmetryClass`, `KAsymmetryRelativeFrobenius`, `KgAsymmetryRelativeFrobenius`, `IsDerivedSymmetrizedCopy`（布尔值，若为 `(A+A^T)/2` 副本须携带 `SourceKSha256`/`SourceKgSha256`，不得冒充原始对）, `ExactBlockOrders`（`IReadOnlyList<int>`）。
   - **完整谱计数与守恒**：`PositiveCount`, `NegativeCount`, `InfiniteCount`, `FloorCount`, `PublishedCount`（硬约束：`Positive + Negative + Infinite + Floor == Dimension`）。
   - **认证误差界与独立复核证据**：
     - `Status`（`SpectrumCertificationStatus`）、`HighestTier`（`CertificationTier`）、`RefusalReasonCode`（稳定英文键，供 I18N 映射）
     - `WorstLambdaRelativeBound`（全谱最大相对误差上界，须 $\le 10^{-3}$）
     - `MaxOriginalRightResidual`, `MaxOriginalLeftResidual`, `MaxPublishedResidual`（均须 $\le 10^{-8}$）
     - `MinPublishedClusterSvdRatio`（多根簇列向量秩比，须 $> 10^{-12}$）
     - `MaxDavisKahanSinTheta`（对称块子空间扰动上界，可空）
     - `GeneralizedSchurMinSeparation`（Tier 2 `ordqz` 分离度估计，可空）
     - `VerifiedLdlInertiaChecks`（每次移位 $t$ 的 `Shift`, `NegativeCount`, `PositiveCount`, `CongruenceResidualBound < 1`, `Verified`）
   - **逐次尝试链（`IReadOnlyList<SolverAttemptRecord>`）**：
     - `BlockId`, `BlockOrder`, `Tier`, `MethodId`, `Outcome`（`Certified` / `Escalated` / `Refused`）, `ReasonCode`, `ElapsedMilliseconds`
   - **资源与预算实测**：`TotalElapsedMilliseconds`, `PeakWorkingSetBytes`, `BudgetApplied`（`MaxOrder`, `MaxMemoryBytes`, `TimeoutMilliseconds`, `AllowHighPrecisionEscalation`, `MaxWorkerConcurrency`）。

2. **对 B2 资源预算审定的量化输入（来自 CERT Windows x64 实测）**：
   - `Tier 1 / Tier 2`（$n \le 240$）：单次耗时 `1 – 25 ms`，单工作进程峰值工作集 $\le 135\text{ MiB}$（含宿主与 BLAS 工作区），3 并发进程加速比 `2.46×` 且结果 100% 确定。
   - `Tier 3`（需要升级高精度时）：$n = 144$ 的 `Ball288` 单次约 `1.9 – 10.2 s`（取决于是否 144 阶单块），且调用期为原子计算（取消延迟实测 `~584 ms` on $n=96$）。因此建议 B2 预算明确区分：
     - **常规在线预算（Tier 0–2）**：单次超时建议 `5 s`、并发度 `1..3`（每工作线程 `OPENBLAS_NUM_THREADS=1`）；
     - **高精度升级预算（Tier 3）**：须显式授权 `AllowTier3`、独立超时上限（如 `30 – 60 s`）、独立最大块阶数上限（如 `max_exact_block_order = 32`, `max_ball_order = 240`），且默认在隔离工作进程执行以便硬超时/取消回收。

---

## 2. 给 G3 的最小 C ABI 与在线认证对接建议

G3（`experiments/G3/`）应保持 C ABI 极简、固定 LP64 整数宽度（`int32_t`）、列主序、只读输入复制与显式工作区查询，并把 CERT 判据直接编入 G3 的在线认证管线：

### 2.1 G3 最小 C ABI 建议覆盖的 4 个原生核心原语
所有函数返回固定错误码 `int32_t`（`0=OK`, `<0=参数/溢出/工作区错误`, `>0=LAPACK INFO`），外部传入 `ld` 与工作区大小并支持 `lwork == -1` 查询：

1. **`as_dpotrf_check`**（封装 `DPOTRF`）：用于全局 `SmallPivot` 守卫（$\tilde{K}_s - 10^{-12}\|\tilde{K}_s\|_\infty I$）及 Rump-Shifted Cholesky 正定性证明（Tier 0/1）。
2. **`as_dsygvd_reciprocal`**（封装 `DSYGVD`）：在精确 2 的幂对角平衡后解 $G_D \psi = \mu K_D \psi$，复制只读输入，返回 $\mu$ 与原坐标还原向量 $\phi = D \psi$（Tier 1）。
3. **`as_dsytrf_ldl`**（封装 `DSYTRF` + `DTRTRS`，可选但强烈推荐）：支持 `StrictSymmetric` 块上的独立误差包围 Bunch-Kaufman $LDL^T$ 合同惯性计数（$t = 0$、尾谱上下界与前缀切分点 $t_{\text{cut}}$），仅需 $O(n^3/3)$ 且与 `DSYGVD` 相互独立。
4. **`as_dggevx_n`**（封装 `DGGEVX` 固定 `BALANC='N', JOBVL='V', JOBVR='V', SENSE='B'`）：返回齐次 `alpha_r, alpha_i, beta`、未覆盖的原始左右向量、`ilo/ihi`、`abnrm/bbnrm`、`rconde/rcondv`（Tier 2）。**禁止在默认路径开启 `BALANC='S'/'B'`**（已在 `len_100` 与箱形算例上证伪）。
5. **可选 `as_dgges_tgsen`**（封装 `DGGES` + `DTGSEN`）：用于非对称或 Tier 2 簇分离度（`dif_u`, `dif_l`, `pl`, `pr`）诊断，不替代原坐标回代与 Gershgorin/高精度认证。

### 2.2 G3 在线认证执行顺序（直接复用 CERT 判据）
1. **托管 C# 层（零原生依赖）完成**：输入 SHA-256、有限性检查、对称性分类（`StrictSymmetric` / `NearSymmetric` / `Asymmetric`）、无损二进制缩放、精确非零连通分量分块、原坐标齐次残差计算、簇 SVD 秩检验与跨块簇边界区间检查。
2. **Tier 0 / Tier 1（原生 BLAS/LAPACK）**：
   - 先对完整矩阵执行全局 Rump-Shifted Cholesky 正定证明与 `SmallPivot` 守卫（切忌分块后再查 `SmallPivot`）。
   - 对每个 `StrictSymmetric` / `NearSymmetric` 子块调用 `as_dsygvd_reciprocal`，再用 C# + 原生 `DGEMM` 计算严格三矩阵乘积误差界 `triple_bound` 与 Gershgorin 圆盘包围；严格对称块同步执行 `as_dsytrf_ldl` 合同惯性复核。
   - **硬规则**：对 `NearSymmetric` 块，一旦任意有限连通圆盘分量基数 $\ge 2$，**禁止在双精度下宣告实谱**，必须升级。
3. **Tier 2（原生 `DGGEVX-N`）**：
   - Tier 1 失败（如 `len_100` 残差超限、`block*-null` 圆盘含零、`len_055` 需更紧双正交基）时显式记录尝试链并升级 `as_dggevx_n`。
   - 若出现零或极小 $\beta$，先验证精确核维数（小块可走隔离高精度/有理工作进程，或对 $n_b \le 16$ 复用托管有理秩校验而不替换 `ExactInertia`），再检验精确秩-Gershgorin 收缩定理；同时验证 `DGGEVX-N` 候选的无穷/正根计数与认证区间计数完全一致。
4. **Tier 3（隔离高精度工作进程，或显式预算拒绝）**：
   - G3 纯双精度原生原语无法认证时（如 `d-52s*` 20%/27% 尾根误差、`raw/average/integral_ssPureBending` 的 $10^{24}$ 弱方向、27 组近对称双根 `R40_*_P_2`），必须**明确升级至隔离高精度认证器**，或在无高精度后端/超预算时**显式返回 `EscalationBudgetRefused` / `UncertifiedSpectrum`**，绝不回退发布未认证解。
5. **面向 J-R / 组装层的协同提示**：
   - 如实测 `J_Box_CC_UniformComp_L3000` 所示，组装层只要保证 C-C/S-C 跨项刚度矩阵比特级对称（`StrictSymmetric`），即可将四重对称方管及全部 27 组 R40 轴压算例从秒级 Tier 3B 降至毫秒级 Tier 1，且避免 1-ULP 伪非对称触发合法的 `UncertifiedSpectrum` 拒绝。
