# Animusphere · 任务 C-R（闭口截面重根簇基准补充）验收报告

- **交付日期**：2026-12-06
- **执行工作树**：`D:/00-Code/Animusphere-c-r`（复用 P2 收尾工作树）
- **执行分支**：`codex/c-r`（仅本地提交，未推送、未合并）
- **开发基线（HEAD）**：`725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`（`docs: close P2 review and assign numerical validation`）
- **候选补充版本**：`benchmarks/supplements/CR-v1/`（状态：`CandidatePendingN2Review`，**未**标记为正式冻结基准，等待 N2 独立复核）
- **锁定上游 MATLAB CUFSM**：`D:/00-Code/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（树 `9c786d418b4cd577215898c043a4c9737062db7b`，`v5.70-13-gab449ce`，全程只读）
- **只读外部交叉参考 pyCUFSM**：`D:/00-Code/pyCUFSM` @ `7e5a25aedff60ea23d76cd64f3d82bede43131fe`（LGPL-3.0，仅作只读交叉观察，不作真值）
- **实测平台与工具版本**：
  - OS：Windows x64
  - MATLAB：`26.2.0.3386108 (R2026b)`，`win64`，`-batch` 干净会话（`restoredefaultpath`），`maxNumCompThreads = 12`，默认 RNG `twister / seed 0`，95 个已安装工具箱
  - Python：`3.11.9`；临时隔离辅助库 `NumPy 2.4.6`、`SciPy 1.17.1`（`OPENBLAS_NUM_THREADS=1`、`OMP_NUM_THREADS=1`）
  - .NET：锁定 SDK `10.0.115`（运行时 `.NET 10.0.15`）、`xUnit VSTest Adapter v4.0.2`

> [!IMPORTANT]
> 本任务**未修改**既有 71 份冻结基准文件、冻结清单 `benchmarks/fixtures/manifest.json`（SHA-256 保持 `ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94`）、原始 MATLAB/pyCUFSM 源码、生产求解器或验收阈值。全部改动严格位于任务书允许的四个白名单目录内。

---

## 1. 验收项结论摘要

| 验收项 | 状态 | 实测证据摘要 |
|---|---|---|
| 原件只读保护与既有 71 份冻结基准不变 | **Passed** | `D:\00-Code\cufsm-git` 前后均为 `ab449ce` 且 `audit.py` 438/438 匹配；`benchmarks/fixtures/manifest.json`（SHA-256 `ba143be4...`）及全部 71 份冻结文件逐字节不变 |
| 原输入 `neigs=6` 重放与 `orig_copy == obs_copy` | **Passed** | 两例均按冻结 `closed_box.json`（SHA-256 `eea1371c...`）原输入在 `helpers/` 优先路径下重放 `k=6`，与旧冻结 6 根最大偏差严格为 `0`，`orig_copy` vs `obs_copy` 在 `k=6,7,8,9` 均严格一致（差 `0`） |
| 递增求解跨越第 7 根并核定重根簇边界 | **Passed** | 逐级递增 `k=6,7,8,9` 并以 MATLAB 全谱 `eig(..., 'chol')` + 下一根间隙核定：两例跨 `k=6` 边界簇均为第 `(6,7)` 二重根，完整前缀为 **7 根**；第 7→8 根相对间隙分别达 `42.23%` 与 `8.46%`（远大于 `1e-6`） |
| 原矩阵 `K/Kg/R`、DOF 映射与原矩阵残差 | **Passed** | 导出双精度小端列主序 `K.bin`、`Kg.bin`、`R.bin` 与完整振型矩阵；`R == I` 精确成立；两例完整 7 根原矩阵 Frobenius 归一化残差分别 `≤ 4.19e-15`、`≤ 1.44e-17`（远低于 `1e-8` 门槛） |
| $D_4$ 群对称性解析证明与 SciPy 全谱验证 | **Passed** | 解析构造正方形 90° 旋转矩阵 $P_{90}$：$\|P_{90}^T K P_{90} - K\|_F/\|K\|_F \le 3.04\times 10^{-17}$，证实 `(2,3)`、`(6,7)`（及 C-C 的 `(8,9)`）均属 $D_4$ 的二维不可约表示 $E$（$C_4$ 特征值 $\pm i$，必为精确二重根）；SciPy `eigh` 全谱主夹角均 `≤ 1.95e-10 rad` |
| 两轮独立隔离重复导出（Run 1 vs Run 2） | **Passed** | 在两份独立 `git archive` 临时目录中分别执行完整 MATLAB 导出，全部 18 个算例二进制/JSON 文件及脱敏日志 **100% 字节一致**（`overallMaxEigenvalueRelDiff = 0`、`overallMaxBinaryAbsDiff = 0`） |
| 候选清单、一对多映射与 C# 自动化验证 | **Passed** | 产出 `benchmarks/supplements/CR-v1/manifest.json`（20 个候选文件 SHA-256，全量纳入 Git 跟踪，`status = CandidatePendingN2Review`）；`.NET 10.0.115` Release 0 警告 0 错误，xUnit **224/224** 通过（含 4 项新增 C-R 测试），桌面自检退出 0 |
| 任务 N2 独立复核与跨平台 CI | **NotRun** | 候选补充基准明确标为 `CandidatePendingN2Review`，等待 N2 独立复核与集成审查后再决定是否晋升；按指令不推送远端 |

---

## 2. 问题根因与重根簇识别依据

### 2.1 任务 N 发现的冻结截断问题

冻结文件 [closed_box.json](../../../benchmarks/fixtures/derived_small_suite/closed_box.json)（SHA-256：`eea1371c0a82a3a92605a2d13b2b0980606971de13cb9357790b6cc474cc2fd5`）仅按 `neigs = 6` 记录了两项闭口轴压算例的前 6 个荷载系数，既未导出 `K / Kg / R` 与特征向量，也将第 6、7 根所属的二重重根簇拦腰截断，导致任务 N 在 [frozen.txt](../../../benchmarks/reports/N/frozen.txt) 中对这两例报 `incomplete frozen cluster, need 7`。

### 2.2 数值判据与解析群论证明（双重核定）

1. **统一数值簇判据**（与 [NEXT_TASKS.md](../../NEXT_TASKS.md) 及 [compare.py](../../../tests/Animusphere.Cufsm.Tests/Verification/compare.py) 一致）：
   - 对升序正特征值，相邻两根满足 $|\lambda_i - \lambda_{i-1}| \le 10^{-6}\max(|\lambda_i|, |\lambda_{i-1}|)$ 归入同一重根簇；超过该相对间隙则簇闭合。
   - 跨基础请求 `k = 6` 边界时，必须取至包含第 6 根的完整簇末尾（即第 7 根），并核查后续第 8 根间隙及全谱边界。
2. **解析对称性证明（$D_4$ 二面体群）**：
   - `170×170×4 mm`（中线 `166×166 mm`、8 节点 8 等长等厚条带、均匀 `1 MPa` 轴压）正方形闭口箱形截面具有精确的 $D_4$ 群对称性（90° 逆时针旋转 $C_4: (x,z)\mapsto(-z,x)$ 与轴反射 $S_x: (x,z)\mapsto(-x,z)$）。
   - 在 CUFSM 每项自由度 `[U_1,V_1,...,U_8,V_8, W_1,R_1,...,W_8,R_8]` 下，$C_4$ 对应正交置换符号矩阵 $P_{90}$（节点 $i \mapsto (i+2)\bmod 8$，$U'=-W, V'=V, W'=U, R'=R$），实测满足：
     - `ssUniformCompressionA200mm`：$\|P_{90}^T K P_{90} - K\|_F/\|K\|_F = 3.04\times 10^{-17}$，$\|P_{90}^T K_g P_{90} - K_g\|_F/\|K_g\|_F = 6.89\times 10^{-18}$；
     - `ccUniformCompressionL3000mmM123`：$\|P_{90}^T K P_{90} - K\|_F/\|K\|_F = 2.99\times 10^{-17}$，$\|P_{90}^T K_g P_{90} - K_g\|_F/\|K_g\|_F = 5.79\times 10^{-18}$。
   - $D_4$ 的实不可约表示仅包含四个 1 维表示（$A_1, A_2, B_1, B_2$，$C_4$ 特征值为 $\pm 1$）与一个 **2 维不可约表示 $E$**（$C_4$ 特征值为 $\pm i$，投影矩阵 $M = Q^T P_{90} Q$ 满足 $\operatorname{tr}(M)=0, \det(M)=+1, M^2 + I_2 = 0$）。
   - 凡属 $E$-表示的屈曲模态在数学上必然严格成对出现（重数 = 2），旋转 90° 后得到正交简并模态。两项算例中第 `(2,3)` 与第 `(6,7)` 簇（以及 C-C 的第 `(8,9)` 簇）经验证均严格满足 $\|M^2 + I_2\|_F < 10^{-15}$ 且子空间不变误差 $\le 1.08\times 10^{-11}$，构成重数为 2 的解析证明。

---

## 3. 两项算例实测结果汇总

### 3.1 `ssUniformCompressionA200mm`（`S-S`，`a = 200 mm`，`m = [1]`，32 DOF）

- **矩阵性质**：$K, K_g, R \in \mathbb{R}^{32\times 32}$；$R = I_{32}$ 精确成立；$K$ 严格对称（最大不对称 `0`），$K_g$ 最大不对称 `2.47e-32`；$\kappa_2(K)=5191.08$，$\kappa_2(K_g)=878.01$；$K$ 与 $(K_g+K_g^T)/2$ 均 Cholesky 正定。
- **全谱计数**：32 个有限正根、0 负根、0 无穷根（MATLAB `eig(..., 'chol')`、MATLAB `eig(..., 'qz')` 与 SciPy `eigh` 完全一致；注：SciPy 原始未对称化 `eigvals(K, Kg)` 因 $10^{-32}$ 级舍入不对称报出 2 个虚部最大 `3.02e-9` 的弱复根诊断，已如实记录，不投影实部）。
- **前 9 根簇结构与递增核定**（以 `k=8` / `k=9` 完整簇结果为准）：

| 簇序 | 模态位次 | 重数 | $D_4$ 表示 | 荷载系数 $\lambda$ | 簇内最大相对离散 | 与下一簇相对间隙 | 跨 `k=6` 边界 |
|---:|---:|---:|---|---:|---:|---:|---|
| 1 | 1 | 1 | $B_1/B_2$ ($-1$) | `456.926187321791` | `0` | `37.09%` | 否 |
| 2 | 2..3 | 2 | $E$ ($\pm i$) | `726.301878950618`, `726.301878950638` | `2.80e-14` | `39.83%` | 否 |
| 3 | 4 | 1 | $A_1/A_2$ ($+1$) | `1207.043332486901` | `0` | `70.39%` | 否 |
| 4 | 5 | 1 | $A_1/A_2$ ($+1$) | `4076.044326862516` | `0` | `38.71%` | 否 |
| **5** | **6..7** | **2** | **$E$ ($\pm i$)** | **`6650.488811814064`, `6650.488811814103`** | **`5.74e-15`** | **`42.23%`** | **是（补齐至 7 根）** |
| 6 | 8 | 1 | $B_1/B_2$ ($-1$) | `11511.118401174850` | `0` | `46.93%` | 否（下界确认根） |
| 7 | 9 | 1 | $B_1/B_2$ ($-1$) | `21688.839863891051` | `0` | `39.98%` | 否 |

- **残差与子空间主夹角**（统一 SI 尺度：`mm / rad`，权值 `1`）：
  - `k=6` 重放 vs 冻结 `closed_box.json`：最大相对差 **`0`**。
  - `eigs(k=8)` 完成 7 根原矩阵 Frobenius 归一化残差最大 **`4.19e-15`**（2-范数 `8.62e-15`）；`eigs(k=7)` 最大 **`2.16e-16`**。
  - `eigs(k=7)` vs `eigs(k=8)`（1..7）：特征值最大相对差 `4.37e-14`，孤立最大 `1-MAC = 2.22e-16`，簇最大主夹角 **`6.91e-14 rad`**。
  - `eigs(k=8)` vs MATLAB 全谱 `chol`（1..7）：特征值最大相对差 `0`（注：$N_{\text{req}}=16 = n/2$ 触发 MATLAB 稠密求解），簇最大主夹角 **`1.60e-16 rad`**。
  - `eigs(k=8)` vs SciPy `eigh`（1..7）：特征值最大相对差 `1.41e-13`，孤立最大 `1-MAC = 2.22e-16`，簇 `(2,3)` 主夹角 `2.25e-13 rad`，簇 `(6,7)` 主夹角 **`7.50e-14 rad`**。
  - 只读 `pyCUFSM`（`7e5a25a`，9 根）：与 MATLAB `k=8` 前 7 根最大相对差 **`9.48e-14`**。

### 3.2 `ccUniformCompressionL3000mmM123`（`C-C`，`L = 3000 mm`，`m = [1, 2, 3]`，96 DOF）

- **矩阵性质**：$K, K_g, R \in \mathbb{R}^{96\times 96}$；$R = I_{96}$ 精确成立；$K$ 严格对称（最大不对称 `0`），$K_g$ 最大不对称 `3.08e-33`；$\kappa_2(K)=1.24\times 10^5$，$\kappa_2(K_g)=6017.99$；$K$ 与 $(K_g+K_g^T)/2$ 均 Cholesky 正定。
- **全谱计数**：96 个有限正根、0 负根、0 无穷根（MATLAB `chol`、`qz` 及 SciPy `eigh` / 原始 QZ 均 0 非实根）。
- **前 10 根簇结构与递增核定**：

| 簇序 | 模态位次 | 重数 | $D_4$ 表示 | 荷载系数 $\lambda$ | 簇内最大相对离散 | 与下一簇相对间隙 | 跨 `k=6` 边界 |
|---:|---:|---:|---|---:|---:|---:|---|
| 1 | 1 | 1 | $B_1/B_2$ ($-1$) | `3575.686517718318` | `0` | `2.52%` | 否 |
| 2 | 2..3 | 2 | $E$ ($\pm i$) | `3667.956662296713`, `3667.956662299621` | `7.93e-13` | `30.71%` | 否 |
| 3 | 4 | 1 | $B_1/B_2$ ($-1$) | `5293.968405216610` | `0` | `6.08%` | 否 |
| 4 | 5 | 1 | $B_1/B_2$ ($-1$) | `5636.501443275376` | `0` | `6.34%` | 否 |
| **5** | **6..7** | **2** | **$E$ ($\pm i$)** | **`6018.210369592704`, `6018.210369593040`** | **`5.59e-14`** | **`8.46%`** | **是（补齐至 7 根）** |
| 6 | 8..9 | 2 | $E$ ($\pm i$) | `6574.323000371701`, `6574.323000372543` | `1.28e-13` | `12.01%` | 否（注意：8..9 自身亦为二重簇） |
| 7 | 10 | 1 | $B_1/B_2$ ($-1$) | `7471.559877615719` | `0` | `39.28%` | 否 |

> [!NOTE]
> **重要发现（供 N2 与下游求解器注意）**：在 `ccUniformCompressionL3000mmM123` 中，紧随第 `(6,7)` 重根簇之后的第 **8、9 根（`6574.323000`）本身也是 $D_4$ $E$-表示二重根簇**。因此若只请求 `neigs = 8` 并将第 8 根视作孤立振型做单向量 MAC，会因截断 `(8,9)` 簇而失败；核对前 6 根的完整簇必须切片取 **1..7**，若要核对包含下一簇的完整振型空间则须取至 **1..9**（已由 `modes_eigs_k9.bin` 提供，对 MATLAB 全谱 `chol` 主夹角 `7.50e-12 rad`，对 SciPy `eigh` 主夹角 `1.95e-10 rad`）。

- **残差与子空间主夹角**（统一 SI 尺度：`mm / rad`，权值 `1`）：
  - `k=6` 重放 vs 冻结 `closed_box.json`：最大相对差 **`0`**。
  - `eigs(k=8)` 完成 7 根原矩阵 Frobenius 归一化残差最大 **`1.44e-17`**（2-范数 `3.55e-17`）；`eigs(k=7)` 最大 **`1.15e-17`**。
  - `eigs(k=7)` vs `eigs(k=8)`（1..7）：特征值最大相对差 `1.29e-15`，孤立最大 `1-MAC = 0`，簇最大主夹角 **`1.09e-14 rad`**。
  - `eigs(k=8)` vs MATLAB 全谱 `chol`（1..7）：特征值最大相对差 `6.09e-13`，孤立最大 `1-MAC = 0`，簇 `(2,3)` 主夹角 `7.50e-12 rad`，簇 `(6,7)` 主夹角 **`4.72e-12 rad`**。
  - `eigs(k=8)` vs SciPy `eigh`（1..7）：特征值最大相对差 `1.79e-12`，孤立最大 `1-MAC = 0`，簇 `(2,3)` 主夹角 `1.95e-10 rad`，簇 `(6,7)` 主夹角 **`4.69e-12 rad`**。
  - 只读 `pyCUFSM`（`7e5a25a`）观察：多纵向项 `m=[1,2,3]` 在上游 `pycufsm/fsm.py:472` 触发 `ValueError: could not broadcast input array from shape (9,96) into shape (9,32)`（上游预分配 `4*n_nodes` 未乘项数），未修改上游源码，按只读观察如实记录于 [auxiliary_verification.json](../../../benchmarks/supplements/CR-v1/auxiliary_verification.json)。

---

## 4. 候选补充基准位置、清单与一对多映射

- **候选目录**：`benchmarks/supplements/CR-v1/`
- **候选清单**：[benchmarks/supplements/CR-v1/manifest.json](../../../benchmarks/supplements/CR-v1/manifest.json)
  - 清单自身 SHA-256：`404f16747ffe68b4561d4ae3cc7ea7b0af3c233fb570bdd62aad3002e21f6141`
  - 登记候选文件数：**20 个**（含两例的 `K.bin`、`Kg.bin`、`R.bin`、`modes_eigs_k6..k9.bin`、`modes_full_chol.bin`、`case.json`，以及 `auxiliary_verification.json` 与 LF JSON 格式脱敏日志 `logs/matlab_runs.json`；全部为 `.json`/`.bin` 以满足 `.gitattributes` 跨平台 SHA-256 一致且不被 `.gitignore` 忽略）
  - 明确状态字段：`"status": "CandidatePendingN2Review"`、`"supersedesFrozenFixtures": false`
- **旧 ID 到候选文件一对多映射**：
  - `derived_closed_box` (`benchmarks/fixtures/derived_small_suite/closed_box.json` 字段 `ssUniformCompressionA200mm`，6 根) $\rightarrow$ `benchmarks/supplements/CR-v1/ssUniformCompressionA200mm/*`（9 个文件，完整 7 根 + `k=6..9` 递增 + 32 根全谱）
  - `derived_closed_box` (`benchmarks/fixtures/derived_small_suite/closed_box.json` 字段 `ccUniformCompressionL3000mmM123`，6 根) $\rightarrow$ `benchmarks/supplements/CR-v1/ccUniformCompressionL3000mmM123/*`（9 个文件，完整 7 根 + `k=6..9` 递增 + 96 根全谱）

---

## 5. 复现命令与实测退出码

### 5.1 一键复现隔离 MATLAB 导出（输出至仓库外临时目录，安全核对）

```powershell
pwsh -NoProfile -File benchmarks/matlab/CR/run_cr_export.ps1 `
    -CufsmRoot "D:\00-Code\cufsm-git" `
    -PyCufsmRoot "D:\00-Code\pyCUFSM" `
    -PythonPathExtra "$env:TEMP\animusphere-cr-pylibs"
```

### 5.2 生成/刷新候选目录 `benchmarks/supplements/CR-v1/`

```powershell
pwsh -NoProfile -File benchmarks/matlab/CR/run_cr_export.ps1 `
    -CufsmRoot "D:\00-Code\cufsm-git" `
    -PyCufsmRoot "D:\00-Code\pyCUFSM" `
    -OutputDir "D:\00-Code\Animusphere-c-r\benchmarks\supplements\CR-v1" `
    -AllowRepoOutput `
    -PythonPathExtra "$env:TEMP\animusphere-cr-pylibs"
```

### 5.3 离线 .NET 构建与全量测试（无需 MATLAB 与 Python）

```powershell
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal
dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test
```

### 5.4 本轮实测命令与退出码记录

| 命令 | 环境 / 版本 | 退出码 | 结果摘要 |
|---|---|---:|---|
| `git rev-parse HEAD` / `branch --show-current` / `status -sb` | Git / Windows x64 | `0` | 分支 `codex/c-r`，基线 `725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`，初始干净 |
| `python reference/manifests/audit.py "D:\00-Code\cufsm-git"` | Python 3.11.9 | `0` | `ab449ce` 锁定 438/438 文件全量匹配（导出前后均核验） |
| `pwsh -NoProfile -File benchmarks/matlab/CR/run_cr_export.ps1 ... -AllowRepoOutput` | MATLAB `R2026b` + Python `3.11.9` + SciPy `1.17.1` | `0` | Run 1 & Run 2 字节完全一致；20 个候选文件哈希写入清单；71 份冻结文件哈希通过 |
| `dotnet --version` | `.NET SDK 10.0.115` | `0` | 精确命中 `10.0.115` |
| `dotnet restore Animusphere.slnx --locked-mode` | `.NET SDK 10.0.115` | `0` | 三个项目包锁校验通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `.NET SDK 10.0.115` | `0` | `0 个警告，0 个错误` |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build` | `.NET 10.0.15` / xUnit `v4.0.2` | `0` | `总计 224，通过 224，失败 0，跳过 0`（原 220 + 新增 4 项 C-R 测试） |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `.NET 10.0.15` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |

---

## 6. 白名单合规清单

全部新增/修改文件均严格位于任务书允许的四目录内：

- `benchmarks/matlab/CR/`：`run_cr_export.ps1`、`export_cr_supplement.m`、`verify_cr_auxiliary.py`、`finalize_cr_manifest.py`、`README.md`
- `benchmarks/supplements/CR-v1/`：`manifest.json`、`auxiliary_verification.json`、`logs/matlab_runs.json`、`ssUniformCompressionA200mm/*`（9 文件）、`ccUniformCompressionL3000mmM123/*`（9 文件）
- `tests/Animusphere.Cufsm.Tests/CR/`：`ClosedBoxClusterSupplementTests.cs`
- `docs/tasks/CR/`：`acceptance.md`

---

## 7. 遗留问题与后续交接

1. **待任务 N2 独立复核（NotRun）**：`benchmarks/supplements/CR-v1/` 当前明确标记为 `CandidatePendingN2Review`，须由独立于 C-R 的任务 N2 复核谱完整簇、主夹角、矩阵残差与跨平台一致性后，再决定是否晋升为正式预期。
2. **Linux x64 / macOS ARM64 跨平台托管测试（NotRun）**：本任务仅做本地提交、未推送远端 CI；合并后需在三平台运行 `ClosedBoxClusterSupplementTests`（无需 MATLAB）验证无平台漂移。
3. **闭口纯弯 `ssPureBending1kNmL3000mmM123` 不在本任务补充范围**：该例在任务 N 中为求解器弱方向/谱认证问题（无跨 `k=6` 重根簇截断），按任务书交由 G2 与 N2 专项处理，本任务未修改其冻结基准。
4. **`pyCUFSM` `7e5a25a` 多项形状广播缺陷（只读上游已知现象）**：在 `m=[1,2,3]` 时 `pyCUFSM` 上游 `fsm.py:472` 抛出广播异常，已如实记录，未修改只读上游仓库；`ssUniformCompressionA200mm` 单项交叉对照完全通过（最大相对差 `9.48e-14`）。
