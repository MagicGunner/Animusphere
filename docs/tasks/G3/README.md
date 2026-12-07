# Animusphere G3 · 隔离 .NET 10 原型、最小 C ABI v1 与在线认证实证报告

- **日期**：2026-12-07
- **工作树 / 分支**：`D:/00-Code/Animusphere-g3` · `codex/g3`（仅本地提交，未合并、未推送、未启动后续任务）
- **总控签发基点**：`refs/tags/alpha2-b-g^{commit}` = `d8d649ef9ac256ab18e4cff994fe0268e0683a58`（开工前 `HEAD`、标签与干净状态核对完全一致）
- **实测平台与工具链**：
  - OS：Windows 10.0.26300 x64（`win-x64`）
  - .NET：锁定 SDK `10.0.115`（运行时 `.NET 10.0.15`、VSTest `18.0.2`）
  - 原生构建工具链：Visual Studio Community 2026 `18.12.1`（MSVC `19.52.37029.0` Hostx64/x64、CMake `4.3.1-msvc1`、Ninja `1.13.2`）
  - 锁定上游源码：OpenBLAS `v0.3.30`（`24,699,801` B，SHA-256 `27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d`，PAX `993fad6aebbce34a97d3f8c34d6d79d35b64cc48`，包内 `LAPACK 3.12.0` + `C_LAPACK` + `LAPACKE`）
- **严格白名单范围**：仅新增 `experiments/G3/` 与 `docs/tasks/G3/`。未改动生产源码 `src/`、测试 `tests/`、`Animusphere.slnx`、包锁、CI、冻结基准、只读上游或其他工作树。
- **准入结论（严守 ADR-0007 / ADR-0009 / B2）**：
  - **`win-x64` 隔离源码原型实现与验证通过**（供应链/PE 闭包/SBOM/离线装载、`33/33` ABI/故障/取消/崩溃恢复/`boundary.py`/反例测试、三算法对比至 `n=240`、Task J 实际输入与 C-R 候选闭口簇、G2 179 对盲测零假阳性零计数差）。
  - **正式工程准入与生产求解仍保持锁定（未解锁 K，禁止发布工程计算结果）**：
    1. 完整认证覆盖尚待并行任务 **CERT-R** 合并复验（本原型纯 C# 288-bit 路径在 G2 179 对中对 `8` 对难例及实际 `J_Box_CC_UniformComp_L3000` 原对安全拒绝 `pub=0`，已全部原样保留，未降门槛）；
    2. **`linux-x64` 与 `osx-arm64` 原生自建与实机运行为 `Blocked / NotRun`**（本机无 Linux/WSL 或 macOS ARM64 实机，仅交付对应构建脚本与跨平台 CLI）；
    3. `win-x64` 自建 DLL 未签名，仅限可追溯本地隔离原型试验，禁止对外分发。

---

## 1. 架构与 B2 规范遵从摘要

1. **严格冻结的 C ABI v1 导出**（[as_g3_abi_v1.h](../../../experiments/G3/native/as_g3_abi_v1.h)、[as_g3_abi_v1.c](../../../experiments/G3/native/as_g3_abi_v1.c)）：
   - 仅导出 B2 批准的 3 个无修饰 C 符号：`as_g3_abi_v1`（返回 `0x00010000`）、`as_g3_query_v1`、`as_g3_run_v1`（Windows `cdecl` + `.def`；Linux 版本脚本 `.ld`；macOS `.exp`）。
   - 编译期静态断言 `sizeof(void*)==8`、`sizeof(double)==8`、`sizeof(lapack_int)==4`、`sizeof(lapack_logical)==4`、`sizeof(blasint)==4` 且禁用 `USE64BITINT`/`LAPACK_ILP64`。
   - 运行期启动核验小端序、`openblas_get_config()` 不含 `USE64BITINT`/`USE_OPENMP`、`openblas_get_parallel()==0`、`openblas_get_num_threads()==1`、`LAPACK_ilaver==3.12.0`。
   - 全指针非空、自然对齐、防溢出字节区间重叠校验先于任何输出写入；未调用 LAPACK 时 `*info = INT32_MIN`；全尺寸合法临时查询缓冲与工作区预算校验（上限 `16 MiB`，禁止静默缩小）；私有输入副本 + 私有输出暂存缓冲（失败时 `out` 零污染，原输入字节不变）。
   - 仅调用本构建列主序分支 `LAPACKE_dsygvd_work`（`op=1`，强制预检严格对称与 K 正定）、`LAPACKE_dggevx_work`（`op=2`，固定 `BALANC='N', JOBVL='V', JOBVR='V', SENSE='B'`）、`LAPACKE_dggev_work`（`op=3`，仅作比较）。
2. **隔离 `.NET 10` 原型与进程边界**（[experiments/G3/src/Animusphere.Experiments.G3](../../../experiments/G3/src/Animusphere.Experiments.G3/)）：
   - 零新增 NuGet 依赖，仅引用 `.NET 10` BCL 与锁定 Release 构建的 `Animusphere.Cufsm.dll`，通过 [G3GeneralizedEigenSolverAdapter](../../../experiments/G3/src/Animusphere.Experiments.G3/OnlineCertifier.cs) 直接复用 `GeneralizedEigenProblem`、`IGeneralizedEigenSolver`、`DenseMatrixBuffer`、`ReducedSystemMatrices`、`DofReductionMap`。
   - 仅在独立子工作进程（`--worker`）中通过 `[LibraryImport]` + `CallConvCdecl` 与严格固定路径解析器加载原生库（Windows 使用 `LoadLibraryExW(LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32)` + `GetModuleFileNameW` 回核，拒绝相对路径、符号链接、清单缺失、SHA-256 篡改与 `PATH` 抢占）。
   - Windows 使用 **Win32 Job Object（`JOB_OBJECT_LIMIT_JOB_MEMORY = 512 MiB` + `KILL_ON_JOB_CLOSE`）** 施加硬提交上限并读取内核精确跟踪的 `PeakJobMemoryUsed` + `PeakWorkingSet64`；显式双精度阶段分配前按 `32 MiB` 记账；父子进程版本化二进制 IPC 双向校验端序与 SHA-256，并在每次调用后复核原输入哈希未变；取消时 1 s 内强杀进程树并回收。
3. **修复 `boundary.py` 的在线盲选认证引擎**（[ExactMath.cs](../../../experiments/G3/src/Animusphere.Experiments.G3/ExactMath.cs)、[OnlineCertifier.cs](../../../experiments/G3/src/Animusphere.Experiments.G3/OnlineCertifier.cs)）：
   - 完整实现 ADR-0007 五组只读伴随记录与 CERT 分层判据（Stage 0 守卫 + Rump-Shifted Cholesky + 全局 `SmallPivot` + 精确非零连通块；Tier 1 `DSYGVD` + 4 相似 Gershgorin `TripleBound` + 独立 Bunch-Kaufman $LDL^T$ 合同惯性复核；Tier 2 `DGGEVX-N` + 精确有理秩/亏格无穷链校验/零空间替换 + Gershgorin；Tier 3 纯 C# 288-bit `BigFloat` 精化与严格 Gershgorin）。
   - **彻底修复 `docs/reviews/alpha2/boundary.py`**：使用 `ExactRational`（`BigInteger` 精确有理数）与向外取整的 `ExactInterval` 贯穿二进制缩放、倒数与跨块簇边界判定（严格按有理不等式比较精确阈值 $1/10^6$ 与底限 $1/10^{12}$），杜绝浮点舍入拆簇。

---

## 2. 阶段一：ABI 故障、装载、取消、崩溃、小矩阵与反例验收（33 / 33 通过）

明细 JSON：[abi_and_counterexamples.json](abi_and_counterexamples.json)（退出码 `0`）。

| 类别 | 覆盖项 | 实测结果 |
|---|---|---|
| 供应链与离线加载（6 项） | 相对路径、缺失文件、缺失清单、SHA-256 篡改、错误架构 PE（Win32 error 193）、**只读目录 + `PATH` 首项投毒 + 清空 Python/MATLAB 环境变量** | **6 / 6 Pass**（仅加载固定 SHA 合法 DLL） |
| C ABI 契约（3 项） | `op=0/4`、`n=0/241/INT_MAX`、`ld!=n`、`work_cap` 过小或超 `16 MiB`、`NaN/Inf`、非对称入 `op=1`（`rc=2`）、非正定 K 入 `op=1`（`rc=6, info=3, out=null`）、NULL/错对齐/指针重叠（`k==kg`/`out` 重叠/`ilo==ihi`）/短缓冲/计数溢出且失败不写输出 | **3 / 3 Pass** |
| 故障注入、崩溃与取消（5 项） | 错 ABI 版本 `0x00020000`、模拟 ILP64 `0x0`、6 类损坏查询（`NaN`/`Inf`/`100.5`/低于下界/超 `INT32_MAX`/`qinfo=-4` 均 `rc=5`）、`INFO=+3/-7`（`rc=6`）、未知返回码 `99` 拒收、**工作进程原生崩溃 `0xC0000005` 后父进程自动回收且连续 3 次正常调用通过**、**预取消即时中止 & 5 s 阻塞调用在发信号后 `359.7 ms` 内强杀进程树并回收** | **5 / 5 Pass** |
| 小矩阵与核心接口集成（5 项） | `n=1` 三算子、`3×3` 非对称可辨转置（`VL != VR`、`swappedRes=0.34`）、共轭复根正虚部在前、奇异 $K_g$ 精确 $\beta=0$、公共核 `0/0`、极小 $\beta=2^{-52}$、`IGeneralizedEigenSolver` 接实际 J `ReducedSystemMatrices` 并经 `DofReductionMap.ExpandReducedVector` 还原 | **5 / 5 Pass** |
| `boundary.py` 精确簇边界（4 项） | 原 `boundary.py`（$10^6/(10^{12}+1) < 10^{-6} \Rightarrow \text{pub}=2$）、精确等号（$10^{-6} \Rightarrow \text{pub}=2$）、严格大于（$10^6/(10^{12}-1) > 10^{-6} \Rightarrow \text{pub}=1$）、乱序 + $2^{40}$ 缩放 + 3 根链式簇（$\text{pub}=3$） | **4 / 4 Pass** |
| CERT 假阳性与最小反例（10 组） | 近对称 $10^{-14}/10^{-16}$ 复劈裂（拒 `ComplexSpectrum`）、近对称微扰抬秩（证 2 有限正根 0 无穷）、`d=2^-52` 残差低根误高（Tier 3 精确 $2^{52}$，相对误 `0.0`）、`n=17` 真零核（Tier 2 `16/0/1`）vs `d=2^-48` 弱有限根（Tier 3 `17/0/0`）、精确底限 `1e-12`、亏格无穷链、公共核/`SmallPivot`/不定 K、隐藏尾谱（允许/禁用 Tier 3）、阶数/内存/超时/取消预算守卫 | **10 / 10 Pass** |

---

## 3. 阶段二：DSYGVD / DGGEVX-N / DGGEV 同输入性能与精度对比

完整明细：[solver_comparison.csv](solver_comparison.csv)（单线程、隔离工作进程、同字节输入，记录首次冷启动与预热 1 次后 3 次中位数；全部输入在调用前后哈希均 `inputs_unchanged=True`）。

| 算例 | 阶数 $n$ | 算子 | `rc` | 冷启动 (ms) | 预热中位数 (ms) | 工作区 (B) | Job 峰值提交 (MiB) | 候选计数 (正/负/无穷) | 原式残差 |
|---|---:|---|---:|---:|---:|---:|---:|---|---:|
| `J_Box_SS_UniformComp_a200` | 32 | `DSYGVD` / `DGGEVX-N` / `DGGEV` | 0 / 0 / 0 | 126.8 / 116.8 / 109.9 | 9.02 / 11.40 / 11.44 | 18,688 / 18,880 / 9,984 | 138.4 / 138.4 / 137.3 | 32/0/0（一致） | `6.56e-16` / `1.48e-16` / `1.48e-16` |
| `J_Official_len_100` | 76 | `DSYGVD` / `DGGEVX-N` / `DGGEV` | 0 / 0 / 0 | 117.2 / 128.3 / 114.0 | 12.17 / 17.88 / 15.08 | 97,664 / 98,112 / 23,744 | 140.0 / 140.1 / 140.1 | 76/0/0（一致） | **`1.66e-07`（超限）** / `2.83e-16` / `3.51e-16` |
| `J01_PB_Centroid` | 96 | `DSYGVD` / `DGGEVX-N` / `DGGEV` | 0 / 0 / 0 | 150.0 / 144.4 / 147.9 | 12.84 / 22.03 / 21.57 | 154,112 / 154,560 / 29,952 | 141.2 / 141.2 / 141.2 | **`47/49/0`** / `42/42/12` / `42/42/12` | `3.48e-15` / `3.10e-16` / `3.17e-16` |
| `J_Box_CC_UniformComp_L3000` | 96 | `DSYGVD` / `DGGEVX-N` / `DGGEV` | **2** / 0 / 0 | 112.3 / 123.8 / 115.1 | 11.02 / 21.42 / 16.08 | 154,112 / 154,560 / 29,952 | 12.1 / 141.2 / 139.9 | 拒非严格对称 / 96/0/0 / 96/0/0 | — / `2.20e-16` / `2.80e-16` |
| `G2_R40_20_9000_S-C_Mx_2` | 144 | `DSYGVD` / `DGGEVX-N` / `DGGEV` | **2** / 0 / 0 | 188.8 / 193.9 / 155.5 | 15.22 / 49.73 / 39.63 | 341,696 / 342,336 / 44,928 | 12.2 / 141.7 / 142.1 | 拒非严格对称 / 72/72/0 / 72/72/0 | — / `1.66e-16` / `1.82e-16` |
| **`G2_R40_20_9000_S-C_Mx_4`** | **240** | `DSYGVD` / `DGGEVX-N` / `DGGEV` | **2** / 0 / 0 | 214.7 / 284.1 / 189.7 | 24.81 / **150.94** / 84.08 | **938,048 / 939,072 / 74,880** | 23.5 / **153.8** / 152.3 | 拒非严格对称 / 120/120/0 / 120/120/0 | — / **`5.85e-16`** / `5.80e-16` |
| `G2_d-52s0` | 2 | `DSYGVD` / `DGGEVX-N` / `DGGEV` | 0 / 0 / 0 | 129.2 / 121.7 / 136.5 | 11.62 / 13.14 / 16.74 | 256 / 704 / 640 | 138.0 / 136.8 / 138.1 | 2/0/0（低残差但根误 20%–27%） | `1.65e-16` / `2.10e-16` / `2.10e-16` |

> **关键观察**：最大阶 $n=240$ 上 `DGGEVX-N` 预热中位数 `150.94 ms`（B2 预算 `10,000 ms`）、工作区 `0.90 MiB`（预算 `16 MiB`）、Win32 Job 硬上限内核峰值 `153.8 MiB`（预算 `512 MiB`）。同时实验直接复现了：(a) `op=1` 严格拒绝任何非比特对称原对（`rc=2`）；(b) `J01_PB_Centroid` 上 `DSYGVD` 将 12 零根随机劈裂为 `47/49/0`；(c) `J_Official_len_100` 无缩放 `DSYGVD` 残差超限 `1.66e-7`；(d) `G2_d-52s0` 三算子残差均 $\sim 10^{-16}$ 但尾根误差仍达 20%–27%，印证必须经由在线认证判据放行。

---

## 4. 阶段三：在线盲选认证结果（Task J、C-R 与 G2 179 对）

全量均在**完全离线、零 Python/MATLAB/FLINT、纯 C# `.NET 10` + 自建 OpenBLAS C ABI v1** 下实跑完成。

### 4.1 实际 Task J 组装输入（11 项，明细见 [g3_j_summary.csv](g3_j_summary.csv)）
- **10 / 11 认证通过（含全部完整边界簇）**，与 CERT 基线逐项完全一致：
  - `J01_PB_Centroid`（96 阶，严格对称）：**Tier 2 `CertifiedFullSpectrum`**，精确计数 **`42/42/12`**，发布 `6` 根（首根 `830.482461`），原式残差 `1.12e-16`，耗时 `228.5 ms`。
  - `J01_PB_FrozenStress`（96 阶，严格对称）：**Tier 2 `CertifiedFullSpectrum`**，精确计数 **`42/42/12`**，发布 `6` 根，原式残差 `1.49e-16`，耗时 `220.8 ms`。
  - `J_Box_SS_UniformComp_a200`（32 阶）：**Tier 1 `CertifiedFullSpectrum`**，`32/0/0`，完整补齐 6/7 簇 **发布 `7` 根**，残差 `2.04e-16`，耗时 `18.4 ms`。
  - **`J_Box_CC_UniformComp_L3000`（原始 96 阶，1-ULP 近对称）**：**诚实拒绝 `RefusedMathematical`（`pub=0`，`5356.8 ms`）**，未静默平均化，保留安全拒绝并等待 CERT-R / N2。
  - `sym_J_Box_CC_UniformComp_L3000`（另行编号对称化副本，独立登记源哈希）：**Tier 1 `CertifiedFullSpectrum`**，`96/0/0`，完整补齐 6/7 簇 **发布 `7` 根**，残差 `9.94e-18`，耗时 `83.0 ms`。
  - `J_Official_len_001`（Tier 1，`1.28e-17`）、`J_Official_len_055`（Tier 1，`7.50e-17`）、`J_Official_len_100`（Tier 2，`3.36e-16`）、`J_Derived_cc_135`（Tier 1，`5.60e-17`）、`J_Derived_sc_123`（Tier 1，`4.83e-17`）、`J_Derived_pb_a30`（Tier 1，`5.22e-15`）全部通过。

### 4.2 C-R 候选闭口重根簇（2 / 2 认证通过，明细见 [g3_cr_summary.csv](g3_cr_summary.csv)）
- `CR_ssUniformCompressionA200mm`（32 阶，原 MATLAB 近对称 `2.47e-32`）：纯 C# 288-bit Tier 3 认证 **`pub=7`**（完整 6/7 簇），相对 C-R 候选 7 根最大相对差 **`4.41e-14`**，簇 `(2,3)/(6,7)` 最大主角 **`6.90e-14 rad`**（门槛 `1e-6 rad`），耗时 `947.1 ms`。
- `CR_ccUniformCompressionL3000mmM123`（96 阶，原 MATLAB 近对称 `3.08e-33`）：纯 C# 288-bit Tier 3 认证 **`pub=7`**（完整 6/7 簇），相对 C-R 候选 7 根最大相对差 **`6.18e-13`**，簇 `(2,3)/(6,7)` 最大主角 **`4.17e-13 rad`**，耗时 `8033.7 ms`。

### 4.3 G2 179 对存档盲测与独立事后核对（明细见 [g3_g2_179_summary.csv](g3_g2_179_summary.csv)、[g3_posthoc_audit.json](g3_posthoc_audit.json)）
- **整批总耗时**：`669.67 s`（`11.16 min`，远低于 B2 2 小时批预算）；单工作进程最高峰值工作集 **`58.6 MiB`**（`61,485,056 B`），Win32 Job 内核峰值提交 **`162.3 MiB`**（`170,209,280 B`，远低于 B2 `512 MiB` 上限）。
- **事后独立审计（`audit_g3_results.py`，退出码 `0`）**：
  - **输入 SHA-256 校验**：**`179 / 179`** 与 `docs/tasks/G2/inventory.csv` 逐比特一致。
  - **假阳性 / 计数差**：**`0` 假阳性，`0` 计数差**（所有已认证/不足/守卫项的 `pos/neg/inf/floor/published` 与独立参考 100% 一致）。
  - **状态分布**：
    - `CertifiedFullSpectrum`：**`159 / 167`**（含 22/27 组 144 阶近对称双根 `R40_*_P_2`、全部 `d-52s*`、`block*-tiny`/`null`、`len_055`/`len_100`、`raw_ss/ccUniformCompression` 及全部 240 阶算例；最差发布残差 **`3.532e-15`**，最差首根相对差 **`7.392e-11`**）；
    - `InsufficientPositiveRoots`：**`7 / 7`**（`pub=0`）；
    - `RefusedGuard`：**`5 / 5`**（`pub=0`）；
    - **诚实安全拒绝（`RefusedMathematical`，`pub=0`，原样保留待 CERT-R）**：**`8`** 对：
      1. 3 份 MATLAB/N 闭口纯弯含 $10^{22}\text{–}10^{25}$ 弱尾根变体（`raw_ssPureBending1kNmL3000mmM123`、`average_ssPureBending1kNmL3000mmM123`、`integral_ssPureBending1kNmL3000mmM123`）——注：Task J 自身实际组装的 `J01_PB_Centroid` 与 `J01_PB_FrozenStress` 均已于 Tier 2（`~225 ms`）全谱认证；
      2. 5 组 144 阶近对称双根 `R40_*_P_2`（`R40_20_3000_S-C_P_2`、`R40_20_6000_S-S_P_2`、`R40_40_6000_S-C_P_2`、`R40_60_9000_C-C_P_2`、`R40_60_9000_S-C_P_2`），纯 C# 288-bit Newton-Sylvester 精化未能严格证明其近重根分离，因此显式拒绝，零误放行。

---

## 5. 供应链、许可证、SBOM、三平台与未执行/阻塞项

详细供应链、逐对象链接映射审计、许可证原文副本与 SBOM 见：[supply-chain.md](supply-chain.md)、[supply-chain-manifest.json](supply-chain-manifest.json)、[sbom-win-x64.cdx.json](sbom-win-x64.cdx.json)、[sbom-win-x64.spdx.json](sbom-win-x64.spdx.json) 及 [notices/](notices/)。

- **Blocked / NotRun 项**：
  1. **`linux-x64` 与 `osx-arm64` 原生自建与实机运行**：**Blocked / NotRun**（本机无 Linux/WSL 与 macOS ARM64 实机；已交付 `build-linux-x64.sh`、`build-osx-arm64.sh`、导出脚本与跨 RID CLI，待实机复核）。
  2. **完整认证收口与 8 对 G2 / `J_Box_CC_UniformComp_L3000` 覆盖**：**Pending CERT-R & N2**（按 ADR-0009 等待并行 CERT-R 交付及 N2 在真实集成 SHA 上独立复核）。
  3. **桌面 UI 接线、实跑与截图**：**NotRun（不适用）**（G3 为纯数值隔离原型任务，禁止修改桌面或解锁求解入口）。
  4. **生产依赖引入、分发签名与 K 接入**：**Locked（未获批准）**。

---

## 6. 实测命令与退出码台账

所有命令均在 `D:/00-Code/Animusphere-g3`（基点 `d8d649ef9ac256ab18e4cff994fe0268e0683a58`）执行；完整复现步骤见 [reproduce.md](reproduce.md)。

| 命令 | 退出码 | 结果摘要 |
|---|---:|---|
| `git worktree list`、`git branch --show-current`、`git rev-parse HEAD refs/tags/alpha2-b-g^{commit}`、`git status -sb` | `0` | `codex/g3`，基点 `d8d649ef9ac256ab18e4cff994fe0268e0683a58` 精确匹配，开工干净 |
| `dotnet --version` | `0` | `10.0.115`（精确匹配 `global.json`） |
| `dotnet restore Animusphere.slnx --locked-mode` | `0` | 锁定还原通过，锁文件零改动 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 警告，0 错误` |
| `dotnet test Animusphere.slnx -c Release --no-build --logger "console;verbosity=minimal"` | `0` | `282 / 282` 通过，`0` 失败，`0` 跳过 |
| `pwsh -NoProfile -File experiments/G3/native/build-win-x64.ps1 -WorkDir $env:TEMP\Animusphere-G3-build -BuildFaultFixture` | `0` | 自建 OpenBLAS `v0.3.30`（`C_LAPACK=ON` LP64 单线程 `/fp:precise`）+ `animusphere_g3_abi_v1.dll`（`450,560 B`，3 导出，8 系统/CRT PE 依赖） |
| `python experiments/G3/scripts/audit_supply_chain.py ...` | `0` | 3 导出、8 PE 依赖、248 链接对象、0 禁用命中；产出 CycloneDX 1.5、SPDX 2.3、`notices/` 与总清单 |
| `dotnet build experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release` | `0` | `0 警告，0 错误`（零新增 NuGet） |
| `dotnet run ... -- probe --native-dir ...` | `0` | 清单/SHA-256/固定加载/ABI `0x00010000`/Win32 Job Object 探针通过 |
| `dotnet run ... -- verify-abi --native-dir ... --fault-dll ... --out ...` | `0` | **`33 / 33` 通过，`0` 失败**（含 `boundary.py` 4 项、CERT 10 组反例、离线防抢占、崩溃恢复、360 ms 取消强杀） |
| `dotnet run ... -- compare --native-dir ... --repo-root ... --g2-archive ... --out ...` | `0` | 11 算例 × 3 算子（含 `n=240`）冷启动/预热中位数/工作区/Job 峰值/残差全部落盘 |
| `dotnet run ... -- certify-all --native-dir ... --repo-root ... --g2-archive ... --out ...` | `0` | Task J `10/11` 认证 + `1` 原对安全拒绝；C-R `2/2` 认证（`pub=7`）；G2 179 对 `159` 认证 + `7` 不足 + `5` 守卫 + `8` 安全拒绝 |
| `python experiments/G3/scripts/audit_g3_results.py ...` | `0` | `179/179` SHA-256 匹配、`0` 假阳性、`0` 计数差、最差残差 `3.532e-15`、Job 峰值 `162.3 MiB` |

---

## 7. 白名单交付文件清单

- **原生 C ABI 与三平台构建脚本（`experiments/G3/native/`）**：`as_g3_abi_v1.h`、`as_g3_abi_v1.c`、`as_g3_abi_v1.def`、`as_g3_abi_v1.ld`、`as_g3_abi_v1.exp`、`as_g3_abi_fault_fixture.c`、`as_g3_abi_fault_fixture.def`、`CMakeLists.txt`、`build-win-x64.ps1`、`build-linux-x64.sh`、`build-osx-arm64.sh`
- **隔离 `.NET 10` 原型与离线 CLI（`experiments/G3/src/`）**：`Directory.Build.props`、`Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj`、`CompanionModels.cs`、`NativeAbiV1.cs`、`WorkerProcessHost.cs`、`ExactMath.cs`、`DenseVerificationMath.cs`、`HighPrecisionCertifier.cs`、`OnlineCertifier.cs`、`MatV5Reader.cs`、`AbiAndCounterexampleSuite.cs`、`Program.cs`
- **复现与审计脚本（`experiments/G3/scripts/`）**：`audit_supply_chain.py`、`audit_g3_results.py`、`run_g3_reproduce.ps1`
- **文档、SBOM、许可证通知与实测数据（`docs/tasks/G3/`）**：`README.md`、`supply-chain.md`、`reproduce.md`、`supply-chain-manifest.json`、`sbom-win-x64.cdx.json`、`sbom-win-x64.spdx.json`、`abi_and_counterexamples.json`、`solver_comparison.csv`、`g3_j_summary.csv`、`g3_cr_summary.csv`、`g3_g2_179_summary.csv`、`g3_posthoc_audit.json`、`notices/*.txt`（4 份）
