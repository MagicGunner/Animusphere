# Animusphere G3-R · N2 失败项定点修复报告

- **日期**：2026-12-07
- **工作树 / 分支**：`D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r` · `codex/g3-r`
- **定点修复起点核验**：
  - `g3-r-base`：`d8f8ef602e5e1f96e194240f9c55e3b7224788e0`（保留不变）
  - 既有 G3-R 提交（受 N2 审查）：`0b531c45e33d4340edb3570821decb69a8460b7f`
  - N2 独立验收报告提交：`codex/n2` @ `4859d3609b09facf7f35e4304a1ebdd3221b54d9`（基点 `p3-b-n` = `c615d537c5dba1efe34360f2db133b3f573c1ce8`）
  - P3 总控签发提交：`codex/integration-p3` @ `d3ec2a803c2ca44118a3572a6847d0e716918dac` / `b94daec9fd1ee2a6ba9772b0004449a23e1f5a82`
- **实测平台**：
  - `win-x64`：**Run & Pass**（.NET SDK `10.0.115`、OpenBLAS `0.3.30` + LAPACK `3.12.0`、三函数 C ABI v1 零改动、`animusphere_g3_abi_v1.dll` SHA-256 `3ae9916fbc5a97f6402967d11adb40b02a601e2051b41420ccdcfab676b44115`）
  - `linux-x64` / `osx-arm64`：**Blocked / NotRun**（本机无 Linux/WSL 与 macOS ARM64 实机）
- **外部复现大证据目录**：`D:/00-Code/Animusphere-Evidence/G3-R-n2fix`（完整 179 份 G2 包络、11 份 Task J 包络、2 份 C-R 包络、N2 独立观察器 `probes`/`resources`/`192-pair` 对照；历史失败证据与 `D:/00-Code/Animusphere-Evidence/N2/c615d53-win-x64-c13f5c76` 完整保留）。

---

## 1. 五类 N2 失败见证：复现、根因与定点修复

| # | 失败类与历史见证（`0b531c4` 实测复现） | 定位代码路径与根因 | 定点修复机制 | 修复后实测（含 320-bit FLINT / N2 `compare.py` 独立复核） |
|---|---|---|---|---|
| 1 | `raw_ssPureBending1kNmL3000mmM123` 与 `average_ssPureBending1kNmL3000mmM123`：升序第 89 根（$\lambda \approx 6.95429\times 10^{24}$）右 MAC = `0.00258188`，无穷根左空间与精确 $\ker(K_g^T)$ 最大主角 = `1.4449 rad` | `HighPrecisionCertifier.cs`：全矩阵 `BiorthonormalizeUInPlace` 将 $U_{\text{fin}}$ 混入精确左零空间 $U_{\text{null}}$；Sylvester 步跳过 `isExactNull` 未剔除弱有限模态中的 $\ker(K_g)$ 污染；`tinyFloor=1e-18` 过粗；`CertifyGershgorinFrom288` 仅凭 `ScaledRow` 认证根值，未对最终左右特征向量与精确核做后验认证 | 1) 精确核仅在零空间内部双正交化（保持 $U_{\text{null}} \subset \ker(K_g^T)$ 达 288 bit）；2) 在 288-bit 精度下将全部有限列投影至 $(U_{\text{null}}^T K)^\perp$ 与 $(V_{\text{null}}^T K^T)^\perp$ 并按块对角双正交化；3) `tinyFloor` 收紧至 $10^{-65}$；4) 在 `CertifyGershgorinFrom288` 增加 `VerifyAllEigenvectorsAndKernels288`，对每个孤立模态及 $10^{-6}$ 簇做严格 M-矩阵/Neumann 左右 $\sin\theta \le 10^{-6}$ 界与精确核残差/主角校验 | 两例均通过 96 阶全谱独立复核：`fullR minMAC = 1.000000000000000`（第 89 根右/左 MAC 均为 `1.000000000000000`），`fullL minMAC = 0.999999999999999`，精确右/左核主角 **`5.83e-16` / `2.29e-15 rad`**，原式全谱右/左残差 **`2.29e-18` / `3.43e-18`**，全谱秩 `96/96` |
| 2 | `J_Official_len_100` 第 70 根（`662783412.3227866`，第 7 列）：最终返回左列原式残差 **`1.1887e-7` > `1e-8`**，信封却沿用变换前 `1.9645e-16` | `OnlineCertifier.cs`：Tier 2 在 `Biorthonormalize`（$U \leftarrow U M_{\text{all}}^{-T}$ 跨根混合）之前计算 `rLeft`/`rRight`，随后返回 `uBio`/`vBio` 却未重算全谱最终列原式残差，且全局仅校验发布前缀 | 1) Tier 2 在 `Biorthonormalize` 后对实际返回的 `(uBio, vBio)` 重算左右残差与全块/簇秩；若超限则验证未混合 `(vl, vr)` 的残差与全秩，均不通过即升级 Tier 3；2) 在全局提交前对**全部 $n$ 列最终返回左右向量**在原始未修改 $(K, K_g)$ 上强制重算归一化齐次残差（$\le 10^{-8}$）与全谱左右秩比（$> 10^{-12}$），直接绑定至 `MaxOriginalRightResidual` / `MaxOriginalLeftResidual` | 320-bit FLINT 复核 76 阶全谱：`maxR = 3.3856e-16`，**`maxL = 1.9608e-16`**（与信封声称 `1.9645e-16` 一致），`fullR/fullL minMAC >= 0.9999999999987`，簇主角 `<= 4.06e-13 rad`，全谱秩 `76/76` |
| 3 | $2\times 2$ 反例（$d=999999999999$，相对间隔 $> 10^{-6}$）：请求 1 得 `[1]`，请求 2 误合并为 `[2]` | `OnlineCertifier.cs`：`CheckExactBoundaryCertification` 仅校验截断处及之后的间隙，忽略前缀内部相邻对；`PartitionPublishedClustersExact` 将 `ambiguous` 静默归并至同簇 | 1) `CheckExactBoundaryCertification` 新增 `VerifyPrefixInternalRelations`，对发布前缀内每一多根组验证 `GroupInternallyClustered`，对每一相邻对验证非 `ambiguous`，未决即返回 `AmbiguousBoundary` 触发 288-bit/精确有理升级或显式拒绝；2) `PartitionPublishedClustersExact` 遇到 `ambiguous` 直接失败拒绝，不再静默合并；3) `AuditPublishedClustersExact` 同步校验左/右簇秩 | `outside` 请求 1 $\to$ `pub=1, dims=[1]`；请求 2 $\to$ **`pub=2, dims=[1, 1]`**；精确等号与内部边界请求 1、2 均保持 `pub=2, dims=[2]` |
| 4 | 128×128 配 64 B 预算分配 `1,051,552 B`；2×1 配 2×2 抛 `IndexOutOfRangeException`；托管认证未受 512 MiB Win32 Job 硬上限与 `BatchTimeoutMs` 约束 | `OnlineCertifier.cs` 在 Stage 0B 前即拷贝 4 份矩阵并做对称审计；`WorkerProcessHost.cs` 仅将原生 LAPACK 放入 Job，托管认证在父进程执行；`Program.cs` 未传递 `BatchTimeoutMs` 截止时间 | 1) 将预取消、对/批截止时间、形状、阶数、防溢出 `stageEstBytes` 与 `MaxWorkerTreePeakBytes` 护栏移至任何拷贝/分配之前；2) `DenseVerificationMath` 新增零拷贝流式 SHA-256；3) `WorkerProcessHost.cs` 新增 `CmdCertify` 将 $n\ge 2$ 完整认证（原生 LAPACK + 288-bit/精确/簇认证）纳入同一 Win32 Job（`JOB_OBJECT_LIMIT_JOB_MEMORY` = 512 MiB）并配托管内存预检与 OOM 结构化拒绝；4) `Certify` 新增 `batchDeadlineUtc` 重载（保持原 12 参签名 ABI/源码兼容），`Program.cs` 全批强制 `BatchTimeoutMs` | `tall-invalid-shape` $\to$ 结构化 `RefusedGuard(InvalidInput)`，`pub=0`（零异常）；`128x128 @ 64 B` $\to$ `RefusedResourceBudget`，仅分配 **`1,032 B`**；`raw_ssPureBending` 父进程峰值工作集降至 `35.3 MiB`，Job 峰值提交 **`166.3 MiB`**（$\ll 512\text{ MiB}$）；`MaxWorkerTreePeakBytes` 与过期 `BatchTimeout` 均结构化拒绝且 `pub=0` |
| 5 | 9,120 个精确有理端点字符串因超过 80 字符被 `...` 截断而无法还原 | `ExactMath.cs`：`ExactRational.ToString()` 对超过 80 字符的字符串截断为 `36...20` | 新增无截断 `ExactRational.ToExactString()` 与 `TryParseExact()`，`ToString()` 直接返回完整分子/分母字符串；`OnlineCertifier.cs` 持久化完整有理数；`audit_g3r.py` 对全量包络逐端点用 `Fraction` 校验无截断与向外包围 | `audit_g3r.py` 校验 **`44,164` 个精确有理端点，`0` 截断**；N2 `compare.py` 全量 192 对 `miss=0, uncertain=0, clipped=0` |

---

## 2. 完整回归验证与资源消耗

### 2.1 一键复现与回归命令及退出码

| 步骤 | 命令 | 退出码 | 结果摘要 |
|---|---|---:|---|
| 生产方案锁定还原 / 构建 / 测试 | `dotnet restore Animusphere.slnx --locked-mode` / `dotnet build Animusphere.slnx -c Release --no-restore` / `dotnet test Animusphere.slnx -c Release --no-build` | `0` / `0` / `0` | `0` 警告，`0` 错误，**`292 / 292`** 通过（生产 `src/` 与 `tests/` 零改动，安全锁保持） |
| G3-R 原型构建与原生探测 | `dotnet build experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release` / `probe` | `0` / `0` | `0` 警告，`0` 错误，ABI `0x00010000`、`StrictManifestVerified=true` |
| 33 项 ABI / 故障 / 崩溃 / 取消回归 | `verify-abi --native-dir ... --fault-dll ...` | `0` | **`33 / 33`** 通过，`0` 失败 |
| 16 项原语 / 边界 / N2 定点修复 + 9 缺口 | `verify-g3r --native-dir ... --repo-root ... --g2-archive ...` | `0` | **`16 / 16`**（原 11 项 + `N2FIX_01..05`）通过，9 缺口 + `sym_J_Box_CC` 全通过 |
| 全量 179 G2 + 10+1 Task J + 2 C-R | `certify-all --native-dir ... --repo-root ... --g2-archive ...` | `0` | G2：`167` 认证 / `7` 不足 / `5` 护栏 / `0` 假阳性（总耗时 **`103.5 s`**）；Task J：**`10 / 10`** 原对 + `1` 对照；C-R：**`2 / 2`** |
| 独立 Python 盲选与全量端点审计 | `experiments/G3-R/audit_g3r.py` | `0` | `5/5` 盲选静态审计通过，**`44,164`** 精确有理端点 **`0`** 截断 |
| 独立 N2 全谱 192 对交叉复核（只读） | `N2/capture.ps1` + `N2/compare.py`（针对 N2 独立参考谱） | `0` | **`192 pairs; 0 with issues`**，`miss=0, uncertain=0, clipped=0`，全谱 `maxRel=6.627e-7`、`maxResR/L=3.752e-12`、`minMacR/L >= 0.9999999999973`、`maxAngR/L <= 7.875e-9 rad` |

### 2.2 实测资源消耗（`win-x64`）
- **G2 全 179 对批耗时**：`103.55 s`（B2 批上限 `7,200 s`）
- **隔离认证+原生工作进程峰值工作集（`WorkerPeakWorkingSetBytes`）**：`125,251,584 B`（`119.4 MiB`）
- **Win32 Job 内核峰值提交（`WorkerPeakJobCommitBytes`，覆盖原生库 + 托管 288-bit/精确认证）**：`228,823,040 B`（`218.2 MiB` $\ll$ `512 MiB` 硬上限）
- **`raw_ssPureBending1kNmL3000mmM123` 单例资源观测**：总耗时 `13.91 s`，父进程峰值工作集 `37,044,224 B`（`35.3 MiB`），父进程峰值分页 `12,845,056 B`，工作进程峰值工作集 `68,923,392 B`，Job 峰值提交 `174,358,528 B`（`166.3 MiB`）。
