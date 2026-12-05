# Animusphere · 任务 J（有限条带单元矩阵与整体矩阵组装）验收报告

- **交付日期**：2026-12-06
- **执行工作树**：`D:\00-Code\Animusphere-j`（复用既有工作树）
- **执行分支**：`codex/j`（仅本地阶段提交，未推送、未合并、未修改其他工作树）
- **开发基线**：`725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`（`docs: close P2 review and assign numerical validation`）
- **方法版本**：`1.0.0`（详见 [方法卡](method-card.md)）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）
- **只读外部核对**：`pyCUFSM` @ `7e5a25a`（未移植任何 LGPL 代码）

---

## 1. 验收状态总览

| 验收维度 | 状态 | 实测证据或说明 |
|---|---|---|
| 局部单元矩阵 $k_l$、$k_{g,l}$ 与独立 2D Gauss-Legendre 数值积分验证 | **Passed** | 覆盖 S-S / C-C / S-C 全部 12 组耦合与零耦合项对、正交各向异性材料与拉压线性变化端力，误差全部 $\le 10^{-11}$ 相对量级；验证 $t$/$t^3$ 厚度缩放及 kip·in $\leftrightarrow$ N·mm 严格量纲缩放 |
| 局部-整体坐标变换 $\Gamma$ 与符号一致性 | **Passed** | 8 个代表倾角（$0^\circ, 30^\circ, 45^\circ, 90^\circ, 135^\circ, 180^\circ, -90^\circ, -150^\circ$）验证 $\Gamma^T\Gamma = \Gamma\Gamma^T = I$、块对角变换与稠密 $\Gamma k_l \Gamma^T$ 相对 Frobenius 误差 $< 10^{-13}$、单条带反向等价 |
| 任务 C 冻结 MATLAB 逐层矩阵对标（单元局部/变换/整体/多项稀疏/纯弯不定） | **Passed** | 全部 **58 张冻结二进制双精度矩阵**（20 张局部 + 20 张全局变换 + 10 张官方 76×76 + 4 张稀疏多项 120×120 + 4 张纯弯不定 40×40）相对 Frobenius 误差全部 $\le 2.51 \times 10^{-16}$（远优于 $10^{-9}$ 目标）；全部冻结振型归一化残差 $\le 4.80 \times 10^{-16}$ |
| 开口、单闭环闭口（方管 / ST170 R40）与多室分支拓扑 | **Passed** | 验证官方开口卷边槽钢、倾斜非对称 Z、8 节点闭口方管（`closed_box.json` 均匀 1 MPa 与 +1 kN·m 纯弯）、ST170×170 R40（$t=4.0\text{ mm}$）及两室含内腹板分支闭口截面 |
| 节点重编号、非连续 ID 与条带反向不变性 | **Passed** | 非连续外部节点 ID 重标记比特级一致；任意节点排列置换满足 $K' = P K P^T, K_g' = P K_g P^T$（相对 Frobenius 误差 $< 10^{-13}$）；开口、闭口及多室截面部分/全部条带反向后全局 $K, K_g$ 误差 $< 10^{-13}$ |
| 首版节点约束约化与越界保护（A-01 / 越界约束 / 无求解器耦合） | **Passed** | 验证 $R^T R = I$、$K_{ff} = R^T K R$、$K_{gff} = R^T K_g R$ 与向量还原往返；确认 A-01 主轴弯矩锁定、弹簧/主从/模态/未识别约束与全固定零自由度均显式拒绝；反射校验零试验求解器引用 |
| 架构依赖、公开 API 隔离与白名单合规 | **Passed** | `ArchitectureDependencyTests` 全部通过（无 `MathNet.*` 泄漏）；改动严格限定于任务 J 四目录白名单；冻结基准与公共契约零改动 |
| 本机 Windows x64 构建、全量测试与桌面冒烟 | **Passed** | `.NET SDK 10.0.115`、`Release` 构建 `0 警告 / 0 错误`、全量 `266 / 266` 测试通过（含任务 J 新增 `46` 项）、无界面子集构建通过、桌面 `--smoke-test` 退出码 `0` |
| **Linux x64 / macOS ARM64 跨平台复测** | **NotRun / Blocked** | 本轮仅执行本地提交、禁止推送触发托管 CI，本机为 Windows x64，跨平台复测留待集成人合入后于三平台 CI 完成 |
| **Codex 独立逐块复核** | **Pending Review** | 已提供完整复核命令与只读检查清单（见第 5 节），交 Codex 独立复核 |

---

## 2. 任务 C 冻结 MATLAB 基准逐层矩阵误差报告

所有对比均在双精度 `float64` 列主序下逐元素执行，误差定义：
- **MaxAbs**：$\max_{i,j} |M^{\text{CS}}_{ij} - M^{\text{MAT}}_{ij}|$
- **RelFro**：$\|M^{\text{CS}} - M^{\text{MAT}}\|_F / \|M^{\text{MAT}}\|_F$（候选验收目标 $\le 10^{-9}$，实际测试门限收紧至 $10^{-12}$）
- **SymRel**：$\|M^{\text{CS}} - (M^{\text{CS}})^T\|_F / \|M^{\text{CS}}\|_F$
- **残差**：$\|K \phi - \lambda \frac{K_g + K_g^T}{2} \phi\|_2 / ((\|K\|_F + |\lambda| \|K_g\|_F) \|\phi\|_2)$

### 2.1 官方算例 `official_batchcufsm5`：Layer 1 局部单元矩阵 & Layer 2 变换后单元矩阵（8×8，共 40 张矩阵）

| 探针（半波长 $a$，in） | 条带 | $k_l$ RelFro | $k_l$ MaxAbs | $k_{g,l}$ RelFro | $k_{g,l}$ MaxAbs | $k_{\text{global}}$ RelFro | $k_{\text{global}}$ MaxAbs | $k_{g,\text{global}}$ RelFro | $k_{g,\text{global}}$ MaxAbs |
|---|---|---|---|---|---|---|---|---|---|
| `len_001` ($a=1$) | elem 1 ($\alpha=-\frac{\pi}{2}$) | `2.989E-17` | `1.990E-13` | `1.222E-16` | `8.882E-16` | `7.113E-17` | `2.423E-13` | `1.224E-16` | `8.882E-16` |
| `len_001` ($a=1$) | elem 9 ($\alpha=+\frac{\pi}{2}$) | `1.995E-16` | `1.819E-12` | `1.789E-16` | `3.553E-15` | `2.025E-16` | `1.819E-12` | `1.795E-16` | `3.553E-15` |
| `len_020` ($a=3.76494$) | elem 1 | `6.911E-17` | `9.095E-13` | `0.000E+00` | `0.000E+00` | `1.040E-16` | `9.095E-13` | `8.131E-18` | `7.644E-18` |
| `len_020` ($a=3.76494$) | elem 9 | `1.853E-16` | `1.364E-12` | `1.506E-16` | `8.882E-16` | `1.992E-16` | `1.364E-12` | `1.513E-16` | `8.882E-16` |
| `len_029` ($a=7.0548$) | elem 1 | `5.911E-17` | `1.819E-12` | `2.155E-16` | `2.220E-16` | `9.804E-17` | `1.819E-12` | `2.156E-16` | `2.220E-16` |
| `len_029` ($a=7.0548$) | elem 9 | `6.624E-19` | `7.105E-15` | `2.117E-16` | `6.661E-16` | `7.945E-17` | `4.888E-13` | `2.121E-16` | `6.661E-16` |
| `len_055` ($a=43.2876$) | elem 1 | `6.488E-18` | `9.095E-13` | `8.263E-17` | `1.388E-17` | `7.867E-17` | `8.250E-12` | `8.303E-17` | `1.388E-17` |
| `len_055` ($a=43.2876$) | elem 9 | `7.015E-19` | `2.842E-14` | `0.000E+00` | `0.000E+00` | `8.133E-17` | `2.855E-12` | `1.369E-17` | `4.114E-18` |
| `len_100` ($a=1000$) | elem 1 | `4.791E-17` | `2.328E-10` | `1.193E-16` | `8.674E-19` | `9.188E-17` | `2.328E-10` | `1.196E-16` | `8.674E-19` |
| `len_100` ($a=1000$) | elem 9 | `4.865E-19` | `4.547E-13` | `7.815E-17` | `1.735E-18` | `8.137E-17` | `6.587E-11` | `7.934E-17` | `1.735E-18` |

### 2.2 官方算例 `official_batchcufsm5`：Layer 3 整体组装矩阵（76×76，共 10 张矩阵）及 10 阶冻结振型残差

| 探针 | 阶数 | $K$ RelFro | $K$ MaxAbs | $K$ SymRel | $K_g$ RelFro | $K_g$ MaxAbs | $K_g$ SymRel | 10 阶最大归一化残差 |
|---|---|---|---|---|---|---|---|---|
| `probes/len_001` | 76×76 | `2.510E-16` | `5.457E-12` | `0.000E+00` | `1.517E-16` | `7.105E-15` | `0.000E+00` | `3.333E-17` |
| `probes/len_020` | 76×76 | `1.362E-16` | `2.728E-12` | `0.000E+00` | `1.319E-16` | `1.776E-15` | `0.000E+00` | `1.408E-17` |
| `probes/len_029` | 76×76 | `1.085E-16` | `3.638E-12` | `0.000E+00` | `1.731E-16` | `1.332E-15` | `0.000E+00` | `3.430E-17` |
| `probes/len_055` | 76×76 | `9.671E-17` | `1.650E-11` | `0.000E+00` | `1.395E-16` | `1.665E-16` | `0.000E+00` | `4.800E-16` |
| `probes/len_100` | 76×76 | `9.860E-17` | `4.657E-10` | `0.000E+00` | `9.078E-17` | `3.469E-18` | `0.000E+00` | `1.963E-16` |

### 2.3 派生小基准套件（`derived_small_suite`：多项耦合、稀疏项与纯弯不定 $K_g$）

| 工况 | 端部与项集 | 阶数 | $K$ RelFro | $K$ MaxAbs | $K_g$ RelFro | $K_g$ MaxAbs | 冻结 1 阶残差 / 说明 |
|---|---|---|---|---|---|---|---|
| `bc_cc_135` | `C-C`, `[1,3,5]`（含 $\|m-n\|=2$ 耦合） | 120×120 | `1.014E-16` | `8.000E-12` | `1.418E-16` | `3.553E-15` | `8.699E-18` |
| `bc_sc_135` | `S-C`, `[1,3,5]`（零非对角块） | 120×120 | `1.049E-16` | `5.335E-11` | `2.367E-16` | `2.842E-14` | `6.361E-18` |
| `bc_ss_123` | `S-S`, `[1,2,3]` | 120×120 | —（无 `.bin`） | — | — | — | `1.440E-17`；且逐项验证 $K_{\text{blk}}(L,m) = m K(L/m,1)$ |
| `bc_ss_135` | `S-S`, `[1,3,5]` | 120×120 | —（无 `.bin`） | — | — | — | `6.565E-18`；且逐项验证 $K_{\text{blk}}(L,m) = m K(L/m,1)$ |
| `bc_cc_123` | `C-C`, `[1,2,3]`（含 `(1,3)` 耦合） | 120×120 | —（无 `.bin`） | — | — | — | `4.836E-17`；非耦合块 `(1,2),(2,3)` 严格为 `0.0` |
| `bc_sc_123` | `S-C`, `[1,2,3]`（含 `(1,2),(2,3)` 耦合） | 120×120 | —（无 `.bin`） | — | — | — | `2.029E-17`；非耦合块 `(1,3)` 严格为 `0.0` |
| `pb_a5` | `S-S`, `[1]`, $a=5$（纯弯不定） | 40×40 | `7.972E-17` | `1.024E-12` | `1.127E-16` | `1.776E-15` | 压区对角 $>0$，拉区对角 $<0$ |
| `pb_a30` | `S-S`, `[1]`, $a=30$（纯弯不定） | 40×40 | `9.912E-17` | `5.349E-12` | `1.740E-16` | `4.441E-16` | 压区对角 $>0$，拉区对角 $<0$ |
| `closed_box` | 闭口 170×170×4 mm（均压 + 纯弯 +1 kN·m） | 32×32 / 96×96 | SymRel `< 1e-14` | — | SymRel `< 1e-14` | — | 经任务 E 回算节点应力与 `closed_box.json` 12 位一致；闭合边 `8->1` 非零耦合、纯弯上下翼缘反号对称 |

---

## 3. 分阶段本地提交记录（基点 `725b1e3` 之上）

1. `dd57217` — `feat(j): implement finite strip local K/Kg matrices and coordinate transforms`
   - `src/Animusphere.Cufsm/Elements/DenseMatrixBuffer.cs`
   - `src/Animusphere.Cufsm/Elements/ElementDiagnosticCodes.cs`
   - `src/Animusphere.Cufsm/Elements/StripCoordinateTransform.cs`
   - `src/Animusphere.Cufsm/Elements/StripElementModels.cs`
   - `src/Animusphere.Cufsm/Elements/StripLocalStiffnessCalculator.cs`
2. `dd1e8f5` — `feat(j): implement global matrix assembly and v1 nodal fixity reduction`
   - `src/Animusphere.Cufsm/Assembly/AssembledSystemMatrices.cs`
   - `src/Animusphere.Cufsm/Assembly/AssemblyConstraintSpec.cs`
   - `src/Animusphere.Cufsm/Assembly/AssemblyDiagnosticCodes.cs`
   - `src/Animusphere.Cufsm/Assembly/DofReductionMap.cs`
   - `src/Animusphere.Cufsm/Assembly/GlobalMatrixAssembler.cs`
3. `b33c098` — `test(j): add layered quadrature, invariant, guardrail and MATLAB benchmark tests`
   - `tests/Animusphere.Cufsm.Tests/J/AssemblyInvariantsConstraintsAndTopologyTests.cs`
   - `tests/Animusphere.Cufsm.Tests/J/ElementMatricesAndTransformTests.cs`
   - `tests/Animusphere.Cufsm.Tests/J/FrozenMatlabBenchmarkTests.cs`
4. 本文档提交 — `docs(j): add task J method card and acceptance report`
   - `docs/tasks/J/method-card.md`
   - `docs/tasks/J/acceptance.md`

---

## 4. 本机实测环境、命令与退出状态

- **环境**：Windows x64、`.NET SDK 10.0.115`（运行时 `.NET 10.0.15`）、`VSTest 18.0.2 (x64)`、`xUnit VSTest Adapter v4.0.2`

| 命令 | 退出码 | 结果摘要 |
|---|---|---|
| `dotnet --version` | `0` | `10.0.115` |
| `dotnet restore Animusphere.slnx --locked-mode` | `0` | 三项目包锁校验通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 个警告，0 个错误` |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~Animusphere.Cufsm.Tests.J" --logger "console;verbosity=normal"` | `0` | `测试总数: 46，通过数: 46，失败数: 0` |
| `dotnet test Animusphere.slnx -c Release --no-build --logger "console;verbosity=minimal"` | `0` | `总计: 266，通过: 266，失败: 0，跳过: 0` |
| `dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode` & `dotnet build tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-restore` | `0` | 无界面测试子集构建 `0 个警告，0 个错误` |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |

---

## 5. 供 Codex 独立复核的命令

```powershell
# 1. 核对分支、基点提交与文件修改白名单（仅允许 Elements/Assembly/Tests/J/docs/tasks/J）
git -C D:/00-Code/Animusphere-j status --short --branch
git -C D:/00-Code/Animusphere-j log --oneline 725b1e3..HEAD
git -C D:/00-Code/Animusphere-j diff --name-only 725b1e3..HEAD
git -C D:/00-Code/Animusphere-j diff --check 725b1e3..HEAD

# 2. 核对锁定 SDK、包锁还原与 Release 零警告构建
Set-Location D:/00-Code/Animusphere-j
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore

# 3. 逐层运行任务 J 全部 46 项测试并输出逐张矩阵误差明细
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~Animusphere.Cufsm.Tests.J" --logger "console;verbosity=detailed"

# 4. 运行全量 266 项回归、架构隔离与冻结基准哈希校验测试
dotnet test Animusphere.slnx -c Release --no-build --logger "console;verbosity=minimal"

# 5. 核对未触碰其他工作树及只读参考仓库
git -C D:/00-Code/cufsm-git status --short
git -C D:/00-Code/pyCUFSM status --short
```
