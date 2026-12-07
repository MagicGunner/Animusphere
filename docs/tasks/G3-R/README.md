# Animusphere G3-R · CERT-R 认证机制接入 G3 C# 原型实证报告

- **日期**：2026-12-07
- **工作树 / 分支**：`D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r` · `codex/g3-r`（仅本地提交，未合并、未推送、未解除产品安全锁）
- **签署基线核验**：`git rev-parse HEAD` = `d8f8ef602e5e1f96e194240f9c55e3b7224788e0`（开工前分支与干净状态核对一致）
- **实测平台与工具链**：
  - OS：Windows x64（`win-x64`）实跑通过；`linux-x64` 与 `osx-arm64` 为 **Blocked / NotRun**（本机无实机）
  - `.NET SDK`：`10.0.115`（精确匹配 `global.json`；零新增 NuGet 依赖）
  - 原生 C ABI v1 后端：复用 G3 锁定自建 OpenBLAS `v0.3.30` + LAPACK `3.12.0`（LP64 单线程、`animusphere_g3_abi_v1.dll` SHA-256 `3ae9916fbc5a97f6402967d11adb40b02a601e2051b41420ccdcfab676b44115`，三函数 ABI 零改动）
  - 独立离线复核 Python 环境：`$env:TEMP/Animusphere-G2-725b1e3/env/Scripts/python.exe`（仅用于离线事后审计；G3-R C# 运行期 **100% 纯离线、零 Python/MATLAB/FLINT**）
- **严格白名单遵从**：
  - 仅修改 `experiments/G3/src/Animusphere.Experiments.G3/` 内 C# 认证逻辑及调用点（`ExactMath.cs`、`ExactInvolution.cs`、`CompanionModels.cs`、`DenseVerificationMath.cs`、`HighPrecisionCertifier.cs`、`OnlineCertifier.cs`、`Program.cs`），未改动 `.csproj`、原生 C ABI、构建脚本、生产源码 `src/`、测试 `tests/`、公共契约、包锁、CI、冻结基准及 G3/CERT-R 历史证据；
  - 新增 `experiments/G3-R/`（独立盲选与事后审计器 `audit_g3r.py`、一键复现脚本 `run_g3r_reproduce.ps1`）与 `docs/tasks/G3-R/` 小摘要证据；大型逐例 JSON 包络归档于仓库外独立证据目录 `D:/00-Code/Animusphere-Evidence/G3-R/`。

---

## 1. 预注册验收标准与架构变更摘要

### 1.1 预注册数值与安全门槛（沿用 `docs/research/p2-route.md`、ADR-0007、B2 与 CERT-R）
| 项 | 预注册门槛 | G3-R 实测结果 | 结论 |
|---|---|---|---|
| 同模型有效正根相对误差 | $\le 0.1\%$（$10^{-3}$） | G2 167 认证最差 `3.391e-07`；Task J 最差 `5.048e-08`；C-R 最差 `6.178e-13` | **Pass** |
| 原矩阵归一化齐次残差（右 & 左） | $\le 10^{-8}$ | G2 167 最差右/左 `3.532e-15` / `3.532e-15`；Task J 最差右/左 `5.220e-15` / `1.589e-11` | **Pass** |
| 孤立模态 MAC | $\ge 0.999$ | G2 167 最差 $1 - \text{MAC} = 1.180 \times 10^{-12}$（$\text{MAC} \ge 0.9999999999988$） | **Pass** |
| 完整簇同维与最大主角 | 同维且 $\le 10^{-6}\text{ rad}$ | G2 167 最差 `6.180e-11 rad`；C-R 最差 `4.169e-13 rad`；`J_Box_CC` raw vs sym 最差 `2.802e-13 rad` | **Pass** |
| 资源与安全预算（B2） | $n \le 240$、精度 $\le 288\text{ bit}$、内存 $\le 512\text{ MiB}$、单对 $\le 120\text{ s}$ | 峰值工作集 `55.0 MiB`、Win32 Job 峰值提交 `158.2 MiB`、179 对总耗时 `181.6 s` | **Pass** |
| 零假阳性 / 零计数差 / 盲选静态审计 | 0 假阳性、0 计数差、5 核心文件零 I/O 零算例名 | 0 假阳性、0 计数差、5/5 核心 C# 文件通过盲选静态审计 | **Pass** |
| 生产准入锁 | 禁止解锁 K 或发布正式工程结果 | `CanPublishEngineeringResults = false`，生产 `src/` 零改动，`292/292` 测试通过 | **Locked / Pass** |

### 1.2 核心 C# 认证机制升级（严格盲选、零外部依赖）
1. **精确有理区间与向外取整**（[ExactMath.cs](../../../experiments/G3/src/Animusphere.Experiments.G3/ExactMath.cs)、[DenseVerificationMath.cs](../../../experiments/G3/src/Animusphere.Experiments.G3/DenseVerificationMath.cs)）：
   - `ExactRational.ToDoubleDown()` / `ToDoubleUp()` 覆盖极端量级（含 $10^{\pm 300}$ 溢出/下溢钳位），保证有限结果恒满足 $\text{lo}_{\text{f64}} \le q \le \text{hi}_{\text{f64}}$；
   - Gershgorin 圆盘直接构造精确二进有理区间 `ExactInterval.FromFloatDisk(center, radSafe)`，缩放、倒数、精确底限 $10^{-12}$ 分类与相对半宽 $\le 10^{-3}$ 判定全程无浮点舍入。
2. **完整边界根簇闭包与显式拒绝**（[OnlineCertifier.cs](../../../experiments/G3/src/Animusphere.Experiments.G3/OnlineCertifier.cs)）：
   - 移植 CERT-R `certify_boundary_exact`：精确超级组上下界 $(\text{lo}_{\min}, \text{lo}_{\max}, \text{hi}_{\min}, \text{hi}_{\max})$、精确线性三值间隙判定（$999999\lambda_{R,\text{lo}} > 1000000\lambda_{L,\text{hi}}$ 分离、$999999\lambda_{R,\text{hi}} \le 1000000\lambda_{L,\text{lo}}$ 同簇、其余升级或显式拒绝 `AmbiguousClusterBoundary`）、多根组内部宽度验证、基于 `GlobalCols` 直接提取前缀与精确簇切片 SVD/子空间投影审计、按 `IsMaxRefined` 终止并显式拒绝不可证无理边界。
   - 补齐尺度不变对称审计（拒绝 $10^{-200}$ 极小范数非对称矩阵）与无溢出双幂缩放原式左右残差。
3. **盲式精确符号置换对合分解 `Tier3IExactInvolution`**（[ExactInvolution.cs](../../../experiments/G3/src/Animusphere.Experiments.G3/ExactInvolution.cs)）：
   - 仅读原始 $(K, G)$ 搜索并逐元素机器验证 $S_b^T = S_b, S_b^2 = I, S_b K S_b^T = K, S_b G S_b^T = G$、正整数正交基 $H_{\text{all}}^T H_{\text{all}} = \operatorname{diag}(d_i) \succ 0$ 及 $S_b H_c = \chi_c(b) H_c$；在 `ExactRational` 上精确形成降阶子对 $(H_c^T K H_c, H_c^T G H_c)$，以 288-bit 认证后提升回原坐标并在**原矩阵**上校验左右残差 $\le 10^{-8}$；若分解条件不满足则自动回退常规路由或显式拒绝。
4. **零分配 5-limb 288-bit `BigFloat288` 与分离式块簇精化**（[HighPrecisionCertifier.cs](../../../experiments/G3/src/Animusphere.Experiments.G3/HighPrecisionCertifier.cs)）：
   - 栈分配 288-bit 定宽浮点（硬件 `Math.BigMul`、2,500 次随机加减乘除开方对 `ExactRational` 最大相对误差 `1.024e-86`）；
   - 2×2 精确有理开方（`TryExactSqrt`）产出零宽精确区间；
   - $n \le 32$ 奇异 $G$ 块直接以 288-bit 精确有理零空间注入（$G V_0 = 0, U_0^T G = 0$ 达 $10^{-86}$）；
   - 将簇间块 Newton-Sylvester 与簇内对角化（2×2 精确判别式 + 3–24 阶 288-bit 对称 Cholesky+Cyclic Jacobi）解耦并在每步间刷新 $M = U^T G V$，彻底解决 5 例 `R40_*_P_2` 近重根与 3 例 `ssPureBending` 弱尾根，并将 G2 全量 179 对批耗时由 `669.7 s` 缩短至 **`181.6 s`**（提速 **3.7×**）。

---

## 2. 九个锁定缺口输入与 `boundary.py` 新旧盲跑对照

完整明细见 [g3r_9_gaps_old_vs_new.csv](g3r_9_gaps_old_vs_new.csv) 与 [g3r_boundary_suite.json](g3r_boundary_suite.json)。

| 算例（按字节 SHA-256 锁定） | 阶数 | 旧 G3 状态 / 耗时 | 新 G3-R 状态 / 路由 / 耗时 | 谱计数 (`pos/neg/inf/flr`) | 发布数 | 相对误差 vs 参考 | 原式右 / 左残差 | 孤立 MAC / 簇主角 |
|---|---:|---|---|---|---:|---:|---:|---:|
| `R40_20_3000_S-C_P_2` | 144 | `RefusedMath` (`85.67 s`) | **`Certified`** `Ball288` (`11.38 s`) | `144/0/0/0` | `6` | `2.80e-12` | `7.14e-18` / `7.59e-18` | `1.0` / `4.84e-12 rad` |
| `R40_20_6000_S-S_P_2` | 144 | `RefusedMath` (`1.24 s`) | **`Certified`** `Ball288` (`1.43 s`) | `144/0/0/0` | `6` | `2.54e-10` | `7.78e-18` / `9.73e-18` | `1.0` / `5.75e-12 rad` |
| `R40_40_6000_S-C_P_2` | 144 | `RefusedMath` (`37.98 s`) | **`Certified`** `Ball288` (`11.57 s`) | `144/0/0/0` | `6` | `4.67e-11` | `3.60e-18` / `3.29e-18` | `1.0` / `1.50e-11 rad` |
| `R40_60_9000_C-C_P_2` | 144 | `RefusedMath` (`12.22 s`) | **`Certified`** `Ball288` (`3.79 s`) | `144/0/0/0` | `6` | `5.84e-11` | `1.23e-18` / `1.38e-18` | `1.0` / `3.12e-11 rad` |
| `R40_60_9000_S-C_P_2` | 144 | `RefusedMath` (`38.52 s`) | **`Certified`** `Ball288` (`11.15 s`) | `144/0/0/0` | `6` | `1.66e-10` | `1.53e-18` / `1.48e-18` | `1.0` / `6.18e-11 rad` |
| `average_ssPureBending1kNmL3000mmM123` | 96 | `RefusedMath` (`0.48 s`) | **`Certified`** `Ball288` (`1.51 s`) | `48/42/6/0` | `6` | `1.11e-16` | `6.39e-17` / `2.82e-18` | `1.0` / `0.0 rad` |
| `integral_ssPureBending1kNmL3000mmM123` | 96 | `RefusedMath` (`10.80 s`) | **`Certified`** `Ball288` (`3.08 s`) | `48/48/0/0` | `6` | `1.11e-16` | `2.74e-18` / `2.37e-18` | `1.0` / `0.0 rad` |
| `raw_ssPureBending1kNmL3000mmM123` | 96 | `RefusedMath` (`2.29 s`) | **`Certified`** `Ball288` (`11.65 s`) | `48/42/6/0` | `6` | `1.11e-16` | `6.39e-17` / `2.82e-18` | `1.0` / `0.0 rad` |
| **`J_Box_CC_UniformComp_L3000`（原对）** | 96 | `RefusedMath` (`5.36 s`) | **`Certified`** `Tier3IExactInvolution` (`0.31 s`) | `96/0/0/0` | **`7`** | `5.09e-16` | `5.47e-18` / `5.47e-18` | `1.0` / `2.80e-13 rad` |
| *`sym_J_Box_CC_UniformComp_L3000`（单列对照）* | 96 | `Certified` (`0.08 s`) | `Certified` `Tier1` (`0.04 s`) | `96/0/0/0` | `7` | `2.54e-16` | `1.02e-17` / `1.02e-17` | — |

### 2.1 实际 `J_Box_CC_UniformComp_L3000` 原始矩阵低段 5 簇与全谱 96 阶验证
详细诊断见 [g3r_jbox_cc_raw_full_audit.json](g3r_jbox_cc_raw_full_audit.json)。
- **原始输入哈希保持逐比特不变**：`K` SHA-256 `af4907a0c1128ad27c890fca9aadb2619fe3c79a7b87668cecafc159b282e930`，`Kg` SHA-256 `ceea36ba2c90d924cd3f1e75de13273f5eb546d70210d4bcc5fbd0e7460034e9`。
- **全谱 96 阶验证**：`96` 正 / `0` 负 / `0` 无穷 / `0` 底限；全谱最大原始右/左残差 **`8.798e-16`** / **`8.798e-16`**；96 列单位化右特征向量矩阵数值秩 **`96 / 96`**（最小/最大奇异值比 `0.03381`）。
- **低段跨边界完整 7 根（5 簇）**：

| 簇号 | 1-based 阶次 | 重数 | 向外取整区间 $[\lambda_{\text{lo}}, \lambda_{\text{hi}}]$ | 原始右残差 | 原始左残差 | SVD 秩比 / 秩 | 子空间投影 SHA-256（前 16 位） | Raw vs Sym 主角 |
|---:|---|---:|---|---:|---:|---|---|---:|
| 0 | `[1]` | 1 | `[3575.686517718318, 3575.6865177183186]` | `1.01e-19` | `1.02e-19` | `1.000000000000` / 1 | `ec2f986544518394` | `1.47e-14 rad` |
| 1 | `[2, 3]` | 2 | `[3667.956662297358, 3667.9566622973584]` | `4.74e-18` | `2.61e-18` | `1.000000000000` / 2 | `d9ce6e93e0c9773c` | `2.77e-13 rad` |
| 2 | `[4]` | 1 | `[5293.9684048932595, 5293.9684055418165]` | `5.47e-18` | `5.47e-18` | `1.000000000000` / 1 | `daf48f681036de27` | `1.94e-16 rad` |
| 3 | `[5]` | 1 | `[5636.501443275431, 5636.5014432754315]` | `1.58e-18` | `3.07e-18` | `1.000000000000` / 1 | `4d7fc2d8897af81d` | `2.80e-13 rad` |
| 4 | `[6, 7]` | 2 | `[6018.210369366437, 6018.210369820039]` | `3.78e-18` | `3.78e-18` | `1.000000000000` / 2 | `1baad2c31be7551d` | `2.08e-16 rad` |

### 2.2 `boundary.py` 与扩展边界/拒绝套件（11 / 11 通过）
明细见 [g3r_boundary_suite.json](g3r_boundary_suite.json)：
- 精确原语：`PRIM_01`（11 个极端/边界有理数向外取整、缩放/倒数往返、精确三值间隙）与 `PRIM_02`（2,500 次 `BigFloat288` 运算对 `ExactRational` 最大相对误 `1.024e-86`）；
- 边界与等号：`boundary.py`（$g=10^{12}+1 \Rightarrow \text{pub}=2$）、对角与 Hadamard 耦合 $2\times 2$ 的 $< 10^{-6}$、`== 10^{-6}`、$> 10^{-6}$ 全通过；
- 顺序/尺度/链式簇：反序、5×5 乱序 4 根链（总跨度 $2.7\times 10^{-6}$）、$2^{\pm 400}/3/7$ 同尺度、$(2^{300}, 2^{-300})$ 异尺度耦合、$(2^{-200}, 2^{200})$ 精确判底限 `floor=2`（`InsufficientPositiveRoots`）、跨块耦合+1×1 等号 3 根链全部通过；
- **显式拒绝与失败重放保留**：
  - `BND_G3R_08_RefuseAmbiguousIrrationalExactEq`（无理根精确比 $10^6/999999$）：显式拒绝 **`AmbiguousClusterBoundary`**，`pub=0`；
  - `BND_G3R_09_RefuseTinyNormAsymmetryAndDefectiveJordan`：$10^{-200}$ 极小范数非对称矩阵拒绝 **`Asymmetry`**（`pub=0`），无精确对称性近对称亏格 Jordan 块拒绝 **`Block0Failed(UncertifiedSpectrum)`**（`pub=0`）。

---

## 3. 全量回归验证结果

完整明细与独立审计 JSON：[g3r_g2_179_summary.csv](g3r_g2_179_summary.csv)、[g3r_j_summary.csv](g3r_j_summary.csv)、[g3r_cr_summary.csv](g3r_cr_summary.csv)、[abi_and_counterexamples.json](abi_and_counterexamples.json)、[g3r_independent_audit.json](g3r_independent_audit.json)。

1. **G2 归档全 179 对盲测**：
   - **`179 / 179`** 输入 SHA-256 与 `docs/tasks/G2/inventory.csv` 逐比特吻合；
   - 状态与计数逐例 100% 吻合：**`167 CertifiedFullSpectrum`** / **`7 InsufficientPositiveRoots`** / **`5 RefusedGuard`** / **`0` 剩余拒绝** / **`0` 假阳性** / **`0` 计数差**；
   - 全部 167 认证项独立对标 `<archive>/scored/*.npz`：最差相对根误 `3.391e-07`、最差 $1-\text{MAC}$ `1.180e-12`、最差簇主角 `6.180e-11 rad`、最差原式右/左/独立残差 `3.532e-15`；
   - 批总耗时 `181.59 s`（B2 上限 `7,200 s`），单工作进程最高工作集 `55.0 MiB`（`57,626,624 B`）、Win32 Job 内核峰值提交 `158.2 MiB`（`165,892,096 B` $\ll$ `512 MiB`）。
2. **实际 Task J 矩阵（10 原始 + 1 单列对称化对照）**：
   - **`10 / 10`** 原始输入全部 `CertifiedFullSpectrum`（零对称化覆盖），与 CERT-R 计数/前缀 100% 吻合，最差相对差 `5.048e-08`，最差右/左残差 `5.220e-15` / `1.589e-11`。
3. **C-R 候选闭口重根簇（2 / 2 认证通过，保留候选状态与独立 QZ 适用限制）**：
   - `CR_ssUniformCompressionA200mm`：`pub=7`，相对差 `4.414e-14`，簇 `(2,3)/(6,7)` 最大主角 `6.897e-14 rad`，耗时 `237.4 ms`；
   - `CR_ccUniformCompressionL3000mmM123`：`pub=7`，相对差 `6.178e-13`，簇 `(2,3)/(6,7)` 最大主角 `4.169e-13 rad`，耗时 `654.8 ms`。
4. **原 33 项 ABI / 故障 / 离线加载 / 崩溃 / 取消 / 反例回归**：**`33 / 33` 通过，`0` 失败**（含进程崩溃自动恢复、366.4 ms 内强杀取消、只读目录 + `PATH` 投毒防抢占）。
5. **生产解决方案回归（`Animusphere.slnx`）**：`0 警告，0 错误`，**`292 / 292` 测试通过**（零改动生产代码）。

---

## 4. 三平台状态、适用边界与仍锁定事项

- **三平台执行记录**：
  - **Windows x64 (`win-x64`)**：**Run & Pass**（全量构建、33/33 ABI、11/11 边界原语、179/179 G2、10+1 Task J、2/2 C-R、292/292 主方案测试、独立 Python 盲选审计全部通过）；
  - **Linux x64 (`linux-x64`)**：**Blocked / NotRun**（本机无 Linux/WSL 实机环境，跨平台 C# 代码无 Windows 专属依赖）；
  - **macOS ARM64 (`osx-arm64`)**：**Blocked / NotRun**（本机无 macOS ARM64 实机环境）。
- **可独立验收域 vs 受限/拒绝域**：
  - **可独立验收域（移交 N2）**：Windows x64 下符合 FSM 对称与正定守卫的稠密广义特征值对（含 `n <= 240`、近重根、精确符号置换对称重根、弱有限尾根、奇异 $G$ 零空间与跨边界整簇）；
  - **显式拒绝域（发布数为 0，不降门槛）**：无精确符号置换对称性的非对称精确重根/亏格 Jordan 块（`UncertifiedSpectrum`）、288-bit 球仍跨精确 $10^{-6}$ 阈值的无理根边界（`AmbiguousClusterBoundary`）、亏格无穷链（`DefectiveInfiniteChain`）、复谱（`ComplexSpectrum`）、超预算/超时/取消及非正定/小主元/奇异束守卫；
  - **仍锁定域**：生产求解器 K 接入、工程发布解锁、桌面 UI 接线、跨平台 Linux/macOS 实机复核及 Win32 二进制签名均保持锁定，待 N2 独立复核与 B/总控签发 `B-N`。
- **外部大证据目录**：`D:/00-Code/Animusphere-Evidence/G3-R/`（历史初版）与 `D:/00-Code/Animusphere-Evidence/G3-R-n2fix/`（N2 定点修复复现全量包络与 192 对交叉核验）。
- **N2 失败项定点修复详报**：见 [n2-targeted-fix.md](n2-targeted-fix.md)（修复两例闭口纯弯远根右 MAC 与精确左核子空间、`J_Official_len_100` 第 70 根最终左列残差与全局全谱验证、2×2 前缀内部边界误合簇、分配前形状/预算/批次截止/Win32 Job 托管内存保护，以及 44,164 个精确有理端点零截断持久化；`292/292` Release、`33/33` ABI、`16/16` 边界与 N2 回归、`179/179` G2、`10+1` Task J、`2/2` C-R 及 `192/192` 全谱独立交叉核验零问题，等待 Codex N2 独立复核）。
- **文件与 SHA-256 清单**：见 [files_sha256.json](files_sha256.json)。
