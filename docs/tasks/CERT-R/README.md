# CERT-R · 边界簇精确区间修复与 `J_Box_CC_UniformComp_L3000` 原始字节全谱认证

- **日期**：2026-12-06
- **工作树 / 分支**：`D:/00-Code/Animusphere-cert-r` / `codex/cert-r`
- **签发基点**：`alpha2-b-g` = `d8d649ef9ac256ab18e4cff994fe0268e0683a58`
- **执行环境**：Windows x64（`.NET SDK 10.0.115`、`Python 3.11.9`、`NumPy 2.4.6`、`SciPy 1.17.1` / LP64 OpenBLAS `0.3.30`、`python-flint 0.9.0` / FLINT `3.6.0`、`psutil 7.2.2`、`threadpoolctl 3.8.0`）
- **白名单范围**：仅新增/修改 `experiments/CERT-R/` 与 `docs/tasks/CERT-R/`；复用 `experiments/CERT/certifier.py` 已验证原语，未修改 `experiments/CERT/`、历史记录、冻结基准、共享项目文件、包锁或生产源码。
- **交付结论**：
  1. **复现并修复 `boundary.py` 边界簇截断缺陷**：原始 CERT 对 `g = 1000000000001` 返回 `Certified 1` 并退出 1；CERT-R 以精确有理/向外取整区间贯穿缩放、倒数、底限、簇分界与跨块合并，重放 `boundary.py` 完整返回 **2 根**（1 个 2 维簇，SVD 秩比 `1.0`），48/48 边界/尺度/顺序/链式簇/显式拒绝/历史反例全部通过。
  2. **完成 `J_Box_CC_UniformComp_L3000` 原始字节低段、整簇与全谱认证（零对称化覆盖）**：通过盲式精确符号置换对合分解（`Tier3I · ExactInvolution+Rational288`）与 `Tier1` 在 **145.4 ms**、峰值工作集 **72.6 MiB** 内认证全部 **96** 阶原始特征对（`96/0/0`，`published=7` 完整含 `[2,3]` 与 `[6,7]` 簇），原始右/左残差低段 $\le 5.00 \times 10^{-18}$、全谱 $\le 5.65 \times 10^{-16}$，两重簇 SVD 秩比均为 `1.0`，全谱 96 维右特征向量数值秩 `96/96`。单独编号的对称化对照仅留档对比，不覆盖原对。
  3. **179 对 G2 归档 + 10/10 实际 Task J 原始输入盲选复验全部通过**（B2 预算内：288-bit 精度上限、120 s 超时、512 MiB 内存上限），5 个核心模块通过 AST 静态盲选审计（零文件 I/O、零按样本名选路）。

---

## 1. `boundary.py` 复现与根因修复

### 1.1 原始失败复现
在基点 `d8d649ef9ac256ab18e4cff994fe0268e0683a58` 上直接执行 [boundary.py](../../reviews/alpha2/boundary.py)：
- 输出：`1000000/1000000000001 Certified 1`
- 退出码：`1`（`AssertionError: Truncated boundary cluster`）
- **根因**：
  1. `ExactScalar1x1` 与 Tier 3 将 `arb` 端点通过 `float(x.lower())` / `float(x.upper())` 转**最近** binary64（非向外取整），对 $\lambda_0 = \frac{999999000001}{1000000000001}$ 舍入为 `0.9999989999999999708... < \lambda_0`，区间不再包围真值；
  2. `_check_boundary_certification` 使用浮点近似 `CLUSTER_GAP = 1e-6` 与浮点减/乘判断分离，把相差 $10^{-18}$ 的精确间隙 $\frac{10^6}{10^{12}+1} < 10^{-6}$ 误判为严格分离；
  3. 同步排查出的衍生隐患：跨块多根组内部宽度未检验是否满足 $\le 10^{-6}$、前缀提取用浮点 `full_lambdas > FLOOR`、SVD 聚类切片用浮点 `CLUSTER_GAP`、`NearSymmetric` 对极小范数（$10^{-200}$）矩阵使用了 `max(k_max, 1.0)`、块级残差 `ldexp(K_blk, exp_shift)` 在极端相对尺度下可能溢出。

### 1.2 CERT-R 精确/向外取整区间贯穿设计
实现于 [intervals.py](../../../experiments/CERT-R/intervals.py) 与 [certifier_r.py](../../../experiments/CERT-R/certifier_r.py)：
- **精确区间表示 `ExactInterval(lo: fmpq, hi: fmpq)`**：
  - binary64 标量与 Gershgorin 圆盘 `[mu_hat - rad_safe, mu_hat + rad_safe]` 转精确二进有理数；
  - FLINT `arb` 球由精确中点与向外上界半径 `[mid.fmpq() - rad_outward, mid.fmpq() + rad_outward]` 构造；
  - 缩放 `scale_pow2(exp_shift)`、倒数 `reciprocal()`、精确十进制底限 `FLOOR_Q = 1/10^12` 分类、相对半宽 `REL_TOL_Q = 1/10^3` 检验与重叠合并全部在 `fmpq` 上精确执行；
  - 导出至 binary64/G3 线格式时采用严格向外取整 `fmpq_to_float_down` / `fmpq_to_float_up`（至多 1 次 `nextafter` 保证 `lo_f64 <= lo <= hi <= hi_f64`）。
- **精确簇分界与链式簇判定 `certify_boundary_exact`**：
  - 精确线性判据（避免除法与浮点 `1e-6` 误差），令 $g = \frac{1}{10^6}$：
    - 确定分离：$999999 \cdot \lambda_{R,\text{lo}} > 1000000 \cdot \lambda_{L,\text{hi}}$；
    - 确定同簇：$999999 \cdot \lambda_{R,\text{hi}} \le 1000000 \cdot \lambda_{L,\text{lo}}$；
    - 其余为 `AmbiguousBoundary`，仅升级边界所涉分块（含 `poly.factor()` 精确有理线性因子提取），仍不可判则**显式拒绝 `AmbiguousClusterBoundary`**（零发布）。
  - 若请求阶数 `request` 切入多根重叠组内部，或链式簇吸收多根组，强制验证该组整体宽度满足 $999999 \cdot \text{hi} \le 1000000 \cdot \text{lo}$，否则升级或显式拒绝。
  - 直接按认证组件列索引提取发布前缀与精确簇切片进行 SVD 秩与子空间投影核验，彻底消除浮点 `> FLOOR` 与浮点聚类分片漂移。

### 1.3 边界/尺度/顺序/链式簇/显式拒绝测试结果（48 / 48 通过）
明细见 [cert_r_tests.csv](cert_r_tests.csv)。涵盖：
- `boundary.py` 重放（[replay_boundary.py](../../../experiments/CERT-R/replay_boundary.py)）：`Certified`，`published_count = 2`（`1.46 ms`）；
- **间隙阈值两侧及等号**（对角 + 精确整数 Hadamard 耦合 $2\times 2$）：
  - $g = 10^{12}+1$（$< 10^{-6}$）：对角与耦合均返回 **2 根**；
  - $g = 10^{12}$（$= 10^{-6}$）：对角与耦合均返回 **2 根**；
  - $g = 10^{12}-1$（$> 10^{-6}$）：对角与耦合均返回 **1 根**；
- **输入顺序不变性**：反序 `[g, g-10^6]`、阈值外反序、5×5 乱序多块与乱序链式簇结果完全一致；
- **共同尺度与极端异尺度**：$c \in \{2^{-400}, 2^{400}, 3, 7\}$（对角及 $2^{\pm 300}$ 耦合）、$(s_K, s_G) = (2^{300}, 2^{-300})$、$(2^{-200}, 2^{-170})$ 均完整返回 2 根；$(2^{-200}, 2^{200})$（$\lambda \approx 2^{-400} < 10^{-12}$）精确判为 `floor=2`（`InsufficientRoots`），无溢出/下溢；
- **链式簇**：4 根链（总跨度 $2.7 \times 10^{-6} > 10^{-6}$、相邻间隙 $\approx 0.9 \times 10^{-6} \le 10^{-6}$）正序与乱序均返回 4 根；跨块耦合+1×1 精确等号 3 根链在链尾分离处精确停止于 3 根；
- **无法证明时显式拒绝**：
  - `CERTR_Refuse_AmbiguousIrrationalExactEq`（两无理根精确比 $\frac{1000000}{999999}$，288-bit 球必跨 $10^{-6}$）：显式拒绝 **`AmbiguousClusterBoundary`**，`published = 0`；
  - `CERTR_Refuse_BoundaryNoTier3`（禁用 Tier 3 时宽 Gershgorin 边界簇）：显式拒绝 **`EscalationBudgetRefused`**，`published = 0`；
  - `CERTR_Refuse_TinyNormAsymmetry`（$10^{-200}$ 范数完全非对称矩阵）：显式拒绝 **`Asymmetry`**，`published = 0`；
  - `CERTR_Refuse_NearSymDefectiveJordan`（近对称亏格 Jordan 块）：显式拒绝 **`UncertifiedSpectrum`**，`published = 0`；
- 全部 **22/22** 历史 CERT 假阳性与预算/超时/取消反例继续通过。

---

## 2. `J_Box_CC_UniformComp_L3000` 原始字节全谱认证

原始字节完整诊断摘要见 [jbox_cc_raw_summary.json](jbox_cc_raw_summary.json)。

- **原始输入身份（未对称化、逐比特不变）**：
  - `K` SHA-256：`af4907a0c1128ad27c890fca9aadb2619fe3c79a7b87668cecafc159b282e930`
  - `Kg` SHA-256：`ceea36ba2c90d924cd3f1e75de13273f5eb546d70210d4bcc5fbd0e7460034e9`
  - 阶数 `n = 96`，`request = 6`，对称性分类 `NearSymmetric`（`k_asym_rel = 7.643e-18`，`g_asym_rel = 0.0`），精确非零连通块 `[64, 32]`。
- **盲式精确代数分解机制（`Tier3I`，无任何样本名选路）**：
  - [involution.py](../../../experiments/CERT-R/involution.py) 仅凭矩阵元素精确值在 64×64 Block 0（`NearSymmetric`）上经 489 个搜索节点（`19.7 ms`）发现 3 个两两交换的**比特精确符号置换对合** $S_1, S_2, S_3$（机器验证 $S_b^2 = I, S_b^T = S_b, S_b K S_b^T = K, S_b G S_b^T = G$）。
  - 构造精确整数正交联合特征子空间基 $H = [H_0, H_1, H_2, H_3]$（维数 `[16, 16, 16, 16]`，机器验证 $H^T H = \operatorname{diag}(2\text{ 或 }4) \succ 0$ 及 $S_b H_c = \chi_c(b) H_c$，严格证明跨子空间耦合恒为零），在精确有理矩阵 `fmpq_mat` 上形成四个 16×16 子对并以 288-bit `Rational288` 逐一认证为 16 个**严格实单根**（彻底拆分原 64×64 上导致 `Ball288` 无法隔离的精确重根），再由 $\phi = H_c v_c, \psi = H_c u_c$ 提升回原坐标。
  - 32×32 Block 1（`StrictSymmetric`）由 `Tier1 · DSYGVD+Gershgorin+VerifiedLDL` 认证（3 项独立 $LDL^T$ 惯性检验通过）。
- **认证结果（低段、整簇与全谱）**：
  - **状态 / 耗时 / 内存**：`Certified` / **`145.4 ms`** / 峰值工作集 **`72.6 MiB`**（B2 上限 120 s / 512 MiB / 288 bit）。
  - **全谱计数**：`96` 正 / `0` 负 / `0` 无穷 / `0` 底限（全谱范围 `3575.686517718318` – `262918696.4606606`）。
  - **全谱原式残差与秩**：全谱 96 阶原始右/左归一化齐次残差最大 **`5.654e-16`** / **`5.654e-16`**；96 列单位化右特征向量矩阵数值秩 **`96 / 96`**（最小/最大奇异值比 `0.03381`）。
  - **低段与完整簇（`request = 6` $\to$ `published = 7`，补齐 `[6,7]` 边界簇）**：

| 簇号 | 1-based 阶次 | 重数 | 向外取整区间 $[\lambda_{\text{lo}}, \lambda_{\text{hi}}]$ | 原始右残差 | 原始左残差 | 簇 SVD 秩比 / 数值秩 | 子空间投影 $Q Q^T$ SHA-256（前 16 位） |
|---:|---|---:|---|---:|---:|---:|---|
| 0 | `[1]` | 1 | `[3575.686517718318, 3575.6865177183186]` | `5.93e-19` | `5.93e-19` | `1.000000000000` / 1 | `72c6d2040049e358` |
| 1 | `[2, 3]` | 2 | `[3667.956662297358, 3667.9566622973584]` | `1.76e-18` | `1.83e-18` | `1.000000000000` / 2 | `6291394b555ecab4` |
| 2 | `[4]` | 1 | `[5293.968405025198, 5293.968405408668]` | `5.00e-18` | `5.00e-18` | `1.000000000000` / 1 | `8f3032161c6f8ac1` |
| 3 | `[5]` | 1 | `[5636.501443275431, 5636.5014432754315]` | `1.60e-18` | `1.61e-18` | `1.000000000000` / 1 | `a1380f59407248ed` |
| 4 | `[6, 7]` | 2 | `[6018.210369486203, 6018.210369699859]` | `2.59e-18` | `2.59e-18` | `1.000000000000` / 2 | `1344086a5d56cdaf` |

- **单独编号对称化对照（不覆盖原对）**：`sym_J_Box_CC_UniformComp_L3000`（`K` SHA-256 `ee1c1135...`）同样发布 7 根；相对原对特征值最大相对差 `3.433e-13`，5 个簇子空间最大主角 $\le 2.261 \times 10^{-13}\text{ rad}$。

---

## 3. 179 对 G2 归档与 10 组实际 Task J 输入盲选复验

明细见 [blind_179_summary.csv](blind_179_summary.csv)、[j_inputs_summary.csv](j_inputs_summary.csv)、[independent_audit_r.json](independent_audit_r.json) 与 [run_meta.json](run_meta.json)。

- **179 对 G2 归档（3 进程受控并行，B2 预算：288-bit / 120 s / 512 MiB）**：
  - 墙钟耗时 **`37.36 s`**，单工作进程最大峰值工作集 **`137.0 MiB`**（最大 RSS **`91.1 MiB`**），均远低于 B2 512 MiB 上限。
  - 状态与计数 179/179 逐项匹配 G2 离线证书（`167 Certified` / `7 InsufficientRoots` / `5 Guard Refusals`；**0 假阳性、0 假阴性**）。
  - 167 项已认证前缀最差对标指标：相对根误 `3.391e-07`（$\le 10^{-3}$）、原式残差 `1.927e-15`（$\le 10^{-8}$）、孤立模态 `1 - MAC` `3.362e-13`（$\text{MAC} \ge 0.999$）、簇最大主角 `6.180e-11 rad`（$\le 10^{-6}\text{ rad}$）。
- **10 组实际 Task J 原始字节输入（含 J-01 与 `J_Box_CC_UniformComp_L3000`）**：
  - **10 / 10 全部在原始字节上 `Certified`**（零对称化覆盖），J-01 保持精确块秩 `[28, 28, 28]` 与 `42/42/12` 计数，`J_Box_SS_UniformComp_a200` 与 `J_Box_CC_UniformComp_L3000` 均正确发布 7 根，最差原式右/左残差 $\le 1.65 \times 10^{-15}$。
- **静态盲选审计**：`intervals.py`、`involution.py`、`certifier_r.py`、`certifier.py`、`g3_adapter.py` 共 5 个核心模块全部通过 AST 检查（零文件 I/O、零算例名/归档字面量）。

---

## 4. 面向 G3 的可重放适配层与限制

- **G3 适配入口**：[g3_adapter.py](../../../experiments/CERT-R/g3_adapter.py) 提供：
  - `certify_from_raw_bytes(k_bytes, g_bytes, order, request, storage_order="col_major"|"row_major", budget)`：直接消费 B2 C ABI v1 列主序或行主序原始字节并校验 SHA-256；
  - `validate_external_mu_disks(disks, exp_shift, request)`：供 G3 原生 `DSYGVD`/`DGGEVX-N` 阶段直接重放精确区间底限与 $10^{-6}$ 边界簇判定；
  - `format_g3_diagnostic_record(res)`：输出严格符合 RFC 8259（`allow_nan=False`）的 JSON 伴随诊断记录；
  - [certifier.py](../../../experiments/CERT-R/certifier.py) 兼容垫片可直接替代 `experiments/CERT/certifier.py` 重放 `boundary.py`。
- **已知失败、阻塞与限制**：
  1. **跨平台实测（Linux x64 / macOS ARM64）**：**NotRun / Blocked**（本机为 Windows x64）。
  2. **C# / G3 原生 C ABI 与生产求解器 K**：本任务仅限 `experiments/CERT-R/` 与 `docs/tasks/CERT-R/`，未改动 `src/`、`tests/` 或 G3 原型。
  3. **无精确符号置换对称性的非对称精确重根**：若近对称/非对称输入存在精确重根（或亏格 Jordan 块）且不具备比特级符号置换对合，CERT-R 不会对称化覆盖原对，在 288-bit 预算内无法分离时继续显式拒绝 `UncertifiedSpectrum`（如反例 `CERTR_Refuse_NearSymDefectiveJordan`）。
  4. **无理根恰好落在 $10^{-6}$ 精确等号处**：在 288-bit 球精度上限内不可判时显式拒绝 `AmbiguousClusterBoundary`（如反例 `CERTR_Refuse_AmbiguousIrrationalExactEq`），不作浮点猜测。
  5. **FLINT 原子调用取消粒度**：与 CERT 相同，单次 FLINT `acb_mat.eig` / `charpoly` 调用为原子 C 调用，取消与超时在阶段与块边界协作检查；硬进程回收由 G3 独立工作进程负责。
