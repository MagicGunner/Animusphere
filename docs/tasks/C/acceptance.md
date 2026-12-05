# Animusphere · 任务 C（MATLAB 官方基准维护）验收报告

- **交付日期**：2026-12-05
- **执行工作树**：`D:\00-Code\Animusphere-c`（既有工作树，未重建）
- **执行分支**：`codex/c`（仅本地分阶段提交，未推送、未合并）
- **基点提交**：`cd8294ae7abdca1ad2c825544b24412f3857106d`
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（树 `9c786d418b4cd577215898c043a4c9737062db7b`，标签描述 `v5.70-13-gab449ce`）
- **授权 MATLAB 环境**：`26.2.0.3386108 (R2026b)`，`win64`，`-batch` 干净会话（`restoredefaultpath`），`maxNumCompThreads = 12`，默认 RNG `twister / seed 0`，95 个已安装工具箱（未记录任何许可编号或凭据）
- **本地 .NET 验证环境**：Windows x64，`.NET SDK 10.0.115`（锁定），`xUnit VSTest Adapter v4.0.2`

> [!NOTE]
> 原始参考仓库 `D:\00-Code\cufsm-git` 全程保持只读；所有 MATLAB 执行均在仓库外的临时目录通过 `git archive` 生成的两份独立隔离副本（`orig_copy` 与 `obs_copy`）中完成。本任务未修改白名单外任何文件，未更改公共契约，未将任何 C# 或第三方求解器输出作为真值。

---

## 1. 验收结论摘要

| 验收项 | 状态 | 实测证据摘要 |
|---|---|---|
| 原件只读保护与锁定提交核验 | **Passed** | `D:\00-Code\cufsm-git` 执行前后均为 `ab449cef8d05bb489df591d2e5b4e74571a793f5`，`git status --porcelain --untracked-files=no` 为空，`reference/manifests/audit.py` 全量通过（438 文件匹配） |
| 实际搜索路径、`which -all` 与函数哈希 | **Passed** | 在 `batchcufsm5.m` 原 `addpath` 顺序下，`helpers/` 遮蔽 `analysis/`（`doubler`、`cutwp_prop2`、`yieldMP`、`stresgen`、`shapef`）；24 个解析文件 Git blob SHA-256 与 `reference/manifests/snapshot.tsv` 逐字节一致 |
| 单位依据与 SI 等价性验证 | **Passed** | 从上游 `template.m`、`templatecalc.m`、`loading.m`、`batchcufsm5.m` 确证原例为 `in / kip / ksi`（保留舍入值 `G = 11346.15`）；换算至 `mm / N / MPa` 后 100×10 无量纲荷载系数最大相对差 `4.32e-7`，量纲缩放后振型最小 `MAC = 0.999999999998` |
| 官方 `batchcufsm5` 原版 vs 观测副本一致 | **Passed** | 100 半波长 × 10 阶模态：`maxCurveRelDiff = 0`、`maxShapeAbsDiffAligned = 0`、`minMac = 1.0`；`rng(42)` 重复性差为 `0`；标量 vs 向量路径最大相对差 `2.86e-7`（最小 `MAC = 0.99999999999978`） |
| 求解前应力与分层中间数据导出 | **Passed** | 断言 `stripmain` 前 19 个节点应力严格等于 `+50.0 ksi`（偏差 `0`）；5 个代表半波长（含局部与畸变极小值）导出双精度小端 `K/Kg`、单元矩阵、`BC_I1_5`、原始与筛选特征值、3D 未放大采样点，C# 独立复核 50 个特征对归一化残差均 `≤ 1e-12` |
| 派生小基准套件（多边界/纯弯/闭口） | **Passed** | 导出 `derived_bc_multiterm`（`S-S`、`C-C`、`S-C` 连续 `[1,2,3]` 与跳号 `[1,3,5]`）、`derived_pure_bending_indefinite`（不定 `Kg` 正负各 20 根，对照 QZ 全谱 `relDiff = 0`）、`derived_closed_box`（`170×170×4 mm` 精确 `J = 18,297,184 mm⁴` 且 `Xs/Ys/Cw/B1/B2/w = NaN`） |
| A-01 非对称截面核查（`M11` 符号与 `theta` 单位） | **DiscrepancyPreservedForReview** | 用 `200×80×60×2 mm` 非对称不等肢卷边 Z 形钢实证 `helpers/stresgen.m` 与 `analysis/stresgen.m` 的 `M11` 严格反号（比值 `-1.0`），并厘清上游各调用方 `theta` 弧度/度转换差异；保留全部原始差异供 Codex 与 E 审查，契约继续维持 `UnverifiedPendingA01` |
| 可重跑脚本、冻结清单与 C# 自动化验证 | **Passed** | `benchmarks/matlab/run_export.ps1` 连续两轮完整重跑退出码 `0`；71 个基准文件（总计 `1.84 MB`）全部登记 SHA-256 于 `benchmarks/fixtures/manifest.json`；本机 `.NET 10.0.115` 锁定还原、Release 0 警告 0 错误、`xUnit` 39/39 通过（含 4 项新增 C 测试）、桌面自检通过 |
| 跨平台 CI（`linux-x64` / `osx-arm64`）与 N 独立复核 | **NotRun** | 本任务仅本地提交、不推送，远端 GitHub Actions 与任务 N 独立复核待合并/交接后执行 |

---

## 2. 搜索路径、`which -all` 与函数哈希实测

### 2.1 `batchcufsm5.m` 实际搜索路径顺序

在干净 `-batch` 会话执行 `restoredefaultpath` 后运行仅替换第 24 行路径的隔离副本 `examples/batchcufsm5.m`，因 MATLAB `addpath` 默认前置（`-begin`），实际解析优先级自高到低为：

1. `<ISOLATED_CUFSM_ROOT>/plotters`
2. `<ISOLATED_CUFSM_ROOT>/interface`
3. `<ISOLATED_CUFSM_ROOT>/helpers`（**优先于 `analysis`**）
4. `<ISOLATED_CUFSM_ROOT>/cutwp`
5. `<ISOLATED_CUFSM_ROOT>/analysis/cFSM`
6. `<ISOLATED_CUFSM_ROOT>/analysis`
7. `<ISOLATED_CUFSM_ROOT>/`
8. `<ISOLATED_CUFSM_ROOT>/examples`（由隔离运行器以 `-end` 追加，避免 `run()` 改变 `pwd` 污染 `examples/`）

> [!NOTE]
> 实测记录：`batchcufsm5.m` 第 26 行（`abaqusmaker`）与第 31 行（`holehelper`）在锁定提交 `ab449ce` 中不存在对应目录，MATLAB 发出两条非致命路径警告，不影响后续求解。

### 2.2 `which -all` 遮蔽解析结果与 Git Blob SHA-256

全部 24 个解析/被遮蔽上游文件的完整 SHA-256 见 [manifest.json](../../../benchmarks/fixtures/manifest.json)（`searchPathAndResolution` 节），且均已由 C# 自动化测试逐项核对与 `reference/manifests/snapshot.tsv` 一致。关键同名与核心求解文件摘要如下：

| 函数名 | 实际生效路径 | 被遮蔽路径 | 生效文件 Git Blob SHA-256（前 16 位） |
|---|---|---|---|
| `doubler` | `helpers/doubler.m` | `analysis/doubler.m` | `d10a03654737a5b7...` |
| `cutwp_prop2` | `helpers/cutwp_prop2.m` | `analysis/cutwp_prop2.m` | `7306a86fa7d82a05...` |
| `yieldMP` | `helpers/yieldMP.m` | `analysis/yieldMP.m` | `a65faeb59a0cbcbb...` |
| `stresgen` | `helpers/stresgen.m` | `analysis/stresgen.m` | `68a34a36ea73c5e9...` |
| `shapef` | `helpers/shapef.m` | `analysis/shapef.m` | `d5bf114d7abacb52...` |
| `assemble` | `analysis/assemble.m` | `<MATLAB_OR_EXTERNAL>`（工具箱同名函数） | `92c41da7f8830073...` |
| `stripmain` | `analysis/stripmain.m` | 无 | `94a3cef0c4200db7...` |
| `BC_I1_5` | `analysis/BC_I1_5.m` | 无 | `b020328adedc92ab...` |
| `klocal` | `analysis/klocal.m` | 无 | `a416a964fad6dceb...` |
| `kglocal` | `analysis/kglocal.m` | 无 | `d1fb7dd0df399ffe...` |
| `trans` | `analysis/trans.m` | 无 | `775e74d39ab61e06...` |

> [!IMPORTANT]
> 对比任务 C0 使用 `addpath(genpath(...))` 时 `analysis/` 优先于 `helpers/`，官方 `batchcufsm5.m` 与主界面 `cufsm5.m` 均先加 `analysis` 后加 `helpers`，因此实际运行时始终由 **`helpers/` 生效**。同时发现 MATLAB 已安装工具箱中存在同名 `assemble`，依赖 CUFSM 前置路径才由 `analysis/assemble.m` 接管。

---

## 3. 单位依据与 SI 等价性检验

### 3.1 官方 `batchcufsm5.m` 单位佐证

经核查锁定提交 `ab449ce` 源码，确认 `batchcufsm5.m` 数值体系为美制 **`in`（长度）、`kip`（力）、`ksi`（应力/模量）、`kip·in`（弯矩）**：

1. `interface/template.m:60-61,164-182`：明确提供 `kip&in.`（`kipin=1`）与 `N&mm`（`Nmm=0`）两套钢材单位选项。
2. `helpers/templatecalc.m:176-180`：`kipin==1` 时取 `E = 29500`（ksi），否则（`N&mm`）取 `E = 203000`（MPa）。
3. `interface/loading.m:48-55`：`E < 30000` 缺省 `fy = 50`（ksi），`E > 199000` 缺省 `fy = 345`（MPa）。
4. `examples/batchcufsm5.m:56,101`：取 `prop = [100 29500.00 29500.00 0.30 0.30 11346.15]`、`fy = 50`，截面腹板高 `9 in`、翼缘 `5 in`、卷边 `1 in`、厚 `0.1 in`。其中 `G = 11346.15` 为 `29500/(2×1.3) = 11346.153846...` 舍入至两位小数，基准严格保留该上游原值，不按默认钢材重算。

### 3.2 精确 SI 换算与振型量纲缩放发现

采用精确定义 `1 in = 25.4 mm`、`1 kip = 4448.2216152605 N`、`1 ksi = 6.894757293168361 MPa`（保持 `G_SI = 11346.15 × 6.894757293168361`）重跑全 100 半波长 × 10 阶模态：

- **无量纲荷载系数 `λ` 严格不变**：1000 个特征值最大相对偏差 **`4.3186e-7`**（远小于 `0.1%` 对标上限）。
- **关键量纲发现（供 F / K / N 特别注意）**：CUFSM 自由度向量中 `U, V, W` 具有长度量纲 `[L]`，而转角自由度 `R = ∂w/∂x` 为无量纲斜率。`stripmain.m:386-389` 对整条向量按最大绝对分量归一化，当长度单位缩放 `L_scale = 25.4` 时，物理振型中 `(U, V, W)` 相对 `R` 放大 `25.4` 倍：
  - 未做量纲缩放直接比对原始特征向量时，最小 `MAC` 降至 **`0.3511`**；
  - 将美制特征向量按 `[L_scale·U, L_scale·V, L_scale·W, 1·R]` 缩放后再计算，全部 1000 个模态最小 `MAC` 恢复至 **`0.99999999999829`**！

---

## 4. 官方 `batchcufsm5` 复现与一致性核对

### 4.1 求解前输入核实

- 经 `helpers/doubler.m` 加密后为 **19 节点、18 条带**，单点总自由度 `4 × 19 × 1 = 76`。
- `helpers/cutwp_prop2.m` 截面属性：`A = 2.1 in²`、`xcg = 1.666667 in`、`zcg = 4.5 in`、`Ixx = 29.541667 in⁴`、`Izz = 7.5 in⁴`、`Ixz = 0`、`thetap = 0`、`J = 0.007 in⁴`、`Xs = -2.387870 in`、`Cw = 125.722320 in⁶`。
- `helpers/yieldMP.m`（`fy = 50`、`unsymmetric = 0`）得 `P = 105.0 kip`，经 `helpers/stresgen.m` 覆盖初始弯曲应力后，**全部 19 节点第 8 列应力严格为 `+50.0 ksi`**（`max(|stress - 50|) = 0`）。
- 签名曲线极小值（标量路径 `ifVec = false`，`S-S`，`m = 1`，`neigs = 10`）：
  - 局部屈曲极小值：索引 `29`，`a = 7.054802 in`，`λ₁ = 0.35270871`
  - 畸变屈曲极小值：索引 `55`，`a = 43.287613 in`，`λ₁ = 0.53728374`

### 4.2 原版副本、观测副本、重复性与向量路径对照

| 对照组合 | 比较规模 | 最大荷载系数相对差 | 对齐后最大振型绝对差 | 最小 MAC |
|---|---|---|---|---|
| `orig_copy`（原版，仅改第 24 行路径）vs `obs_copy`（含只读观测补丁） | 100 × 10 | **`0`** | **`0`** | **`1.0`** |
| `orig_copy`（默认种子 0）vs `orig_copy`（`rng(42)`） | 100 × 10 | **`0`** | **`0`** | **`1.0`** |
| 标量路径（`ifVec = false`）vs 向量化路径（`ifVec = true`） | 100 × 10 | `2.8610e-7`（位于 `l=96, mode 1`） | `5.3593e-7`（213 次符号翻转） | `0.99999999999978` |
| 美制 `in/kip/ksi` vs SI `mm/N/MPa`（量纲缩放后） | 100 × 10 | `4.3186e-7` | — | `0.99999999999829` |

### 4.3 代表半波长分层探针与残差

在 5 个代表半波长导出了完整 76×76 双精度小端 `K.bin`/`Kg.bin`、1 号与 9 号单元局部/整体 8×8 矩阵、`BC_I1_5` 积分、原始 20 根 `eigs` 谱、筛选后 10 阶正根、归一化枢轴位置及 `xi = [0, 0.25, 0.5, 0.75, 1.0]` 未放大三维位移采样点：

| 探针目录 | 半波长序号 | 半波长 `a` (in) | 一阶 `λ₁` | MATLAB 2-范数最大归一化残差 | MATLAB Fro-范数最大归一化残差 | C# 独立复核 10 阶 Fro 残差 |
|---|---|---|---|---|---|---|
| `probes/len_001` | 1 | `1.000000` | `5.47268548404684` | `1.00e-16` | `3.33e-17` | 全部 `≤ 1e-12`（Pass） |
| `probes/len_020` | 20 | `3.764936` | `0.55009118974149` | `2.79e-17` | `1.30e-17` | 全部 `≤ 1e-12`（Pass） |
| `probes/len_029` | 29（局部极小） | `7.054802` | `0.35270870985545` | `6.61e-17` | `3.28e-17` | 全部 `≤ 1e-12`（Pass） |
| `probes/len_055` | 55（畸变极小） | `43.287613` | `0.53728374474296` | `9.53e-16` | `4.83e-16` | 全部 `≤ 1e-12`（Pass） |
| `probes/len_100` | 100 | `1000.000000` | `0.02082925894215` | `3.86e-16` | `1.96e-16` | 全部 `≤ 1e-12`（Pass） |

---

## 5. 派生小基准套件与 A-01 非对称截面核查

### 5.1 派生小基准（`benchmarks/fixtures/derived_small_suite/`）

1. **`derived_bc_multiterm`（多边界与稀疏项耦合）**：10 节点开口槽钢在实长 `L = 60 in` 下分别计算 `S-S`、`C-C`、`S-C` 的连续 `[1,2,3]` 与跳号 `[1,3,5]` 项集（120 自由度）：
   - `S-S` 多项 `[1,2,3]` 谱与单阶 `L/1, L/2, L/3` 并集最大相对偏差 `3.03e-12`；
   - `C-C` 验证了 `|m-n| = 2` 非对角耦合（如 `I1(1,3) = -L/8 = -7.5`）；`S-C` 验证了 `[1,2,3]` 的 `|m-n| = 1` 耦合及 `[1,3,5]` 零耦合；
   - 导出 `bc_cc_135_K.bin`/`Kg.bin` 与 `bc_sc_135_K.bin`/`Kg.bin`，经 C# 独立验证残差 `≤ 1e-12`。
2. **`derived_pure_bending_indefinite`（纯弯不定 `Kg`）**：10 节点开口槽钢纯 `Mxx` 弯曲（压拉对称 `±50 ksi`），在 `a = 5, 30 in` 下对比上游 `eigs(..., 20, 'SM')` 与全谱 QZ `eig(Kff, Kgff)`：
   - QZ 全谱检出精确 **20 个有限正根与 20 个有限负根**，且 `eigs` 筛选出的前 10 正根与 QZ 全谱最大相对差 `0`，最大 2-范数残差 `≤ 1.19e-15`。
3. **`derived_closed_box`（闭口矩形盒 `170×170×4 mm`，SI）**：中线 `166×166 mm`、8 节点 8 条带、`E = 210000 MPa`、`ν = 0.3`：
   - `helpers/cutwp_prop2.m` 与 `analysis/cutwp_prop2.m` 均返回精确布雷特公式扭转常数 `J = 18,297,184.0 mm⁴`，并将 `Xs, Ys, Cw, B1, B2, w` 显式置 `NaN`；
   - 实证正方形截面因 1-ULP 舍入差（`Ixx = 1.2198122666666666e7` vs `Izz = 1.2198122666666668e7`）导致 `cutwp_prop2` 输出 `theta = 90°`，以及 `S-S`/`C-C` 出现精确重根对（如 `726.301879` 重根对），印证正方形纯弯须固定几何轴、重根须按子空间比较。

### 5.2 A-01 非对称截面核查摘要

完整实测数据、回算表、上游调用方审计与审查建议详见专项交接文档：[a01-asymmetric-review.md](a01-asymmetric-review.md) 与原始冻结数据 [a01_report.json](../../../benchmarks/fixtures/derived_asymmetric_z_a01/a01_report.json)。核心结论：

- **`M11` 符号**：`helpers/stresgen.m` 与 `analysis/stresgen.m` 在 `+M11` 下节点应力严格反号（比值 `-1.0`，最大差 `45.57 MPa`）。中线精确积分回算、`helpers/MxxtoM11.m` 往返核对及 `helpers/stress_to_action.m` 均与 `helpers/stresgen.m`（`+M11·z₂/I₁₁`）一致（相对误差 `1.16e-16` / `2.84e-14 MPa`），而 `analysis/stresgen.m` 回算得 `-M11`（相对误差 `200%`）。
- **`theta` 单位**：`cutwp_prop2` 返回弧度，下游 `stresgen`/`yieldMP`/`MxxtoM11`/`stress_to_action` 按度解析。更正 `docs/upstream/fsm.md:18` 的静态误判：`examples/batchcufsm5.m:97` **已执行** `thetap = thetap * 180 / pi`；真正遗漏转换的是 `interface/plasticbuild.m:72-80` 。P1 复核确认 `interface/plasticbuild_cb.m:94,147` 均已转换。
- **差异保留**：所有上游差异均原样冻结在基准中，未静默修改，公共契约保持 `PrincipalAxisMomentStatus = UnverifiedPendingA01`，交 Codex 与任务 E 审查定案。

---

## 6. 执行命令、验证结果与阶段提交

### 6.1 全部实测命令记录

| 命令 | 平台 / 工具版本 | 退出码 | 关键结果 |
|---|---|---|---|
| `git -C D:\00-Code\Animusphere-c status -sb; rev-parse HEAD; branch --show-current` | Git / Windows x64 | `0` | 分支 `codex/c`，起点 `cd8294ae7abdca1ad2c825544b24412f3857106d`，初始干净 |
| `python reference/manifests/audit.py "D:\00-Code\cufsm-git"` | Python 3 / Windows x64 | `0` | 锁定提交 `ab449ce`，438 文件全量匹配，导出前后均只读干净 |
| `pwsh -NoProfile -File benchmarks/matlab/run_export.ps1 -CufsmRoot D:\00-Code\cufsm-git`（两轮完整重跑） | MATLAB `26.2.0.3386108 (R2026b)` `win64` | `0` | 原版 vs 观测一致（差 `0`），71 基准文件写入并哈希至 `manifest.json`，临时目录自动清理 |
| `dotnet --version` | `.NET SDK 10.0.115` | `0` | `10.0.115`（精确锁定，未漂移至本机 `11.0.100`） |
| `dotnet restore Animusphere.slnx --locked-mode` | `.NET SDK 10.0.115` | `0` | 三个项目包锁校验通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `.NET SDK 10.0.115` | `0` | `0 个警告，0 个错误` |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal` | `.NET 10.0.15` / xUnit `v4.0.2` | `0` | `测试总数: 39，通过数: 39`（原 35 项 + 新增 4 项任务 C 测试） |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `.NET 10.0.15` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |

### 6.2 白名单合规与交付清单

仅修改 `docs/agents/C.md` 白名单内目录：
- `benchmarks/matlab/`：`run_export.ps1`、`apply_observer_patch.py`、`capture_orig_env.m`、`export_benchmarks.m`、`finalize_manifest.py`、`README.md`、`patches/batchcufsm5_location_only.patch`、`patches/stripmain_observer.patch`
- `benchmarks/fixtures/`：`manifest.json`、`official_batchcufsm5/*`、`derived_asymmetric_z_a01/a01_report.json`、`derived_small_suite/*`（共 72 文件，`1.84 MB`）
- `tests/Animusphere.Cufsm.Tests/C/`：`BenchmarkFixturesTests.cs`
- `docs/tasks/C/`：`acceptance.md`、`a01-asymmetric-review.md`

---

## 7. 未执行项、阻塞项与后续依赖

1. **A-01 决策待 Codex / E 审定（阻塞主轴弯曲放行）**：
   - 本任务已完成非对称截面实证并建议以 `helpers/stresgen.m` + 显式弧度内部接口为规范，但按协作规则未擅自修改 `src/Animusphere.Cufsm/` 或 `docs/upstream/fsm.md`（白名单外）；需 Codex 审查后由集成人/任务 E 落地并更新 `fsm.md` 第 18 行勘误。
2. **任务 N 独立复核（NotRun）**：
   - 本任务冻结基准须由独立于 C 的任务 N 编写独立比较器复核，方可作为下游正式对标通过依据。
3. **跨平台 CI（`linux-x64` / `osx-arm64`）（NotRun）**：
   - 本次按指令仅作本地提交、不推送、不合并；推送后由 GitHub Actions 在三平台自动运行全部 39 项测试（无需 MATLAB 依赖）。
4. **ST170 969 组全量基准与 fcFSM 分类基准（不在任务 C 首批范围，NotRun）**：
   - 本批交付聚焦官方 `batchcufsm5`、派生小基准（多边界/纯弯/闭口）与 A-01 非对称核查，供 D/E/F/G/J/K/N 立即起步；ST170 969 组及真实工程验收仍待 D/E/F/G/J/K 与工程内力到位后按 `docs/06-validation.md` 执行。本基准不构成正式工程设计放行。
