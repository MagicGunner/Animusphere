# Animusphere · 任务 J 方法卡（有限条带单元矩阵与整体矩阵组装）

- **方法版本**：`1.0.0`（`StripLocalStiffnessCalculator.MethodVersion`、`StripCoordinateTransform.MethodVersion`、`GlobalMatrixAssembler.MethodVersion`）
- **锁定上游主参考（MIT）**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`，只读本地快照 `D:\00-Code\cufsm-git`）
- **只读外部核对参考（LGPL-3.0）**：`pyCUFSM` @ `7e5a25a`（仅只读公式核对，严格遵守 ADR-0006，未直接移植任何 LGPL 源码）
- **适用范围（首版 v1）**：
  - 仅实现单元弹性刚度矩阵 $k_l$、几何刚度矩阵 $k_{g,l}$、局部-整体坐标变换 $\Gamma$、整体散加组装 $(K, K_g)$ 及首版节点内部约束约化 $(K_{ff}, K_{gff})$。
  - 纵向端部条件仅覆盖 `S-S`、`C-C`、`S-C`；拒绝静默忽略弹簧、主从多点约束、模态约束（cFSM/fcFSM）或任何未识别约束。
  - 保留 **A-01 未解决锁定**：拒绝 `MomentAxisConvention.PrincipalAxes`（$M_{11}/M_{22}$），仅接受形心几何轴内力（`CentroidalGeometricAxes`）或直接节点纵向应力（`NodalLongitudinalStress`）。
  - **不接入**任何试验或生产广义特征值求解器（不引用 `ReciprocalEigenSolver`、`RefinedEigenSolver`、`IGeneralizedEigenSolver`）。

---

## 1. 数学公式来源与控制方程

### 1.1 本构参数（`analysis/klocal.m:27-32`）

对厚度为 $t$、正交各向异性/各向同性材料 $(E_x, E_y, \nu_x, \nu_y, G)$ 的薄壁有限条带（满足 $1 - \nu_x\nu_y > 0$）：

$$E_1 = \frac{E_x}{1 - \nu_x\nu_y}, \quad E_2 = \frac{E_y}{1 - \nu_x\nu_y}$$

$$D_x = \frac{E_x t^3}{12(1 - \nu_x\nu_y)}, \quad D_y = \frac{E_y t^3}{12(1 - \nu_x\nu_y)}, \quad D_1 = \frac{\nu_x E_y t^3}{12(1 - \nu_x\nu_y)}, \quad D_{xy} = \frac{G t^3}{12}$$

各向同性钢材默认 $E_x = E_y = 210000\text{ MPa}$、$\nu_x = \nu_y = 0.3$、$G = \frac{E}{2(1+\nu)}$；对标上游原例时通过 `MaterialDefinition.CreateUpstreamPreserved` 原样保留 $(E_x, E_y, \nu_x, \nu_y, G)$（如 `batchcufsm5` 的 $G = 11346.15$），不静默改写。

### 1.2 单元位移场与纵向积分（`analysis/BC_I1_5.m:20-98`、`analysis/klocal.m`、`analysis/kglocal.m`）

对宽度为 $b$、横向归一化坐标 $\eta = s/b \in [0,1]$、纵向长度 $a$（Signature Curve 为半波长，General BC 为构件实长）的条带，单项局部自由度排序为：

$$\mathbf{d}_{l,m} = \begin{bmatrix} u_1 & v_1 & u_2 & v_2 & w_1 & r_1 & w_2 & r_2 \end{bmatrix}_m^T$$

- 膜位移横向线性插值：$u(\eta, y) = \sum_m [(1-\eta)u_{1m} + \eta u_{2m}] Y_m(y)$，$v(\eta, y) = \sum_m [(1-\eta)v_{1m} + \eta v_{2m}] \frac{a}{m\pi} Y_m'(y)$。
- 弯曲挠度横向三次 Hermite 插值：$w(\eta, y) = \sum_m [H_1 w_{1m} + H_2 r_{1m} + H_3 w_{2m} + H_4 r_{2m}] Y_m(y)$，其中正 $r$ 为局部法向斜率 $\partial w/\partial s$。
- 对任意有序正整数项对 $(m, p)$，令 $u_m = m\pi$、$u_p = p\pi$、$c_1 = u_m/a$、$c_2 = u_p/a$，五项纵向积分 $(I_1, I_2, I_3, I_4, I_5)$ 直接消费任务 F 的 `LongitudinalIntegralCalculator.ComputeTable`：
  - `S-S`：仅 $m = p$ 耦合；
  - `C-C`：仅 $|m - p| \in \{0, 2\}$ 耦合；
  - `S-C`：仅 $|m - p| \in \{0, 1\}$ 耦合。

### 1.3 局部弹性刚度子块 $k_{mp}$（`analysis/klocal.m:51-98`）

局部坐标系下膜刚度 $k_{m,mp}$（$4\times 4$）与弯曲刚度 $k_{f,mp}$（$4\times 4$）完全解耦：

$$k_{l,mp} = \begin{bmatrix} k_{m,mp} & \mathbf{0} \\ \mathbf{0} & k_{f,mp} \end{bmatrix}$$

- $k_{m,mp}$ 逐项按 `klocal.m:51-70` 计算并乘以厚度 $t$（随 $t$ 线性缩放）。
- $k_{f,mp}$ 逐项按 `klocal.m:74-92` 计算并除以 $420 b^3$（随 $t^3$ 立方缩放）。保留 $I_2$ 与 $I_3$ 区分，满足 $k_{f,mp}^T = k_{f,pm}$，从而整体 $8p \times 8p$ 矩阵 $k_l$ 严格对称。

### 1.4 局部几何刚度子块 $k_{g,mp}$（`analysis/kglocal.m:42-73`）

节点纵向压应力为正，条带两端线荷载 $T_{y1} = \sigma_1 t$、$T_{y2} = \sigma_2 t$（单位 `N/mm`），沿宽度线性分布 $T_y(\eta) = (1-\eta)T_{y1} + \eta T_{y2}$：

$$k_{gl,mp} = \begin{bmatrix} g_{m,mp} & \mathbf{0} \\ \mathbf{0} & g_{f,mp} \end{bmatrix}$$

- 膜稳定块 $g_{m,mp}$ 含 $u$ 项（因子 $b I_5 / 12$）与 $v$ 项（因子 $b a^2 I_4 / (12 u_m u_p)$），严格按 `kglocal.m:42-49` 实现。
- 弯曲稳定块 $g_{f,mp}$ 严格按 `kglocal.m:52-67` 实现（三次 Hermite 一致稳定矩阵，线荷载线性加权）。

### 1.5 局部-整体正交坐标变换（`analysis/elemprop.m`、`analysis/trans.m`）

对从节点 $i(x_1, z_1)$ 指向节点 $j(x_2, z_2)$ 的有向条带：

$$b = \sqrt{(x_2-x_1)^2 + (z_2-z_1)^2}, \quad \cos\alpha = \frac{x_2-x_1}{b}, \quad \sin\alpha = \frac{z_2-z_1}{b}, \quad \alpha = \operatorname{atan2}(z_2-z_1, x_2-x_1)$$

单纵向项 $8\times 8$ 正交旋转块 $\gamma$（$\gamma^T\gamma = I_8$，$\det\gamma = +1$）满足 $\mathbf{d}_{\text{global}} = \Gamma \mathbf{d}_{\text{local}}$（$U = c u - s w$，$W = s u + c w$，$V = v$，$R = r$），多纵向项 $\Gamma = \operatorname{blkdiag}(\gamma, \dots, \gamma)$：

$$k_{\text{global}} = \Gamma k_l \Gamma^T, \qquad k_{g,\text{global}} = \Gamma k_{g,l} \Gamma^T$$

实现利用 $\Gamma$ 的块对角正交结构逐耦合块计算 $\gamma k_{l,mp} \gamma^T$，同时提供显式 `BuildSingleTermRotationMatrix` / `BuildMultiTermRotationMatrix` 用于核验。

### 1.6 自由度排列、散加组装与开/闭口拓扑（`analysis/assemble.m`、`DofMap`）

对 $n$ 个有序节点（允许任意非连续外部节点 ID）与 $p$ 个严格递增正整数项（允许稀疏跳号如 `[1, 3, 5]`），总自由度数 $N = 4np$。项槽位 $t \in [0, p-1]$ 偏移 $4nt$：
- 前半块 `[0..2n-1]`：`U_0, V_0, ..., U_{n-1}, V_{n-1}`；
- 后半块 `[2n..4n-1]`：`W_0, R_0, ..., W_{n-1}, R_{n-1}`。

条带 $(u, v)$ 的 8 维单元整体自由度 `[U1, V1, U2, V2, W1, R1, W2, R2]` 通过 `DofMap.GetIndexBySlot` 精确映射并散加至全局 $K, K_g$。该散加对开口、单闭环闭口（如方管/ST170 R40）、多室及分支截面完全通用。

### 1.7 首版约束约化（`analysis/constr_BCFlag.m`、`analysis/cFSM/constr_user.m`、`analysis/stripmain.m:267-320`）

依据每个节点的 `SectionNode.DofFlags`（`FreeU`, `FreeV`, `FreeW`, `FreeR`），在所有纵向项槽位上一致消去固定自由度，构造规范列选择正交基 $R \in \mathbb{R}^{N \times N_{\text{free}}}$（$R^T R = I_{N_{\text{free}}}$）：

$$K_{ff} = R^T K R, \qquad K_{gff} = R^T K_g R, \qquad \mathbf{d}_{\text{full}} = R \mathbf{d}_{\text{free}}$$

无固定自由度时 $R = I$，零拷贝复用不可变全局矩阵；全部自由度固定时返回 `ASM_NO_FREE_DOFS` 错误。

---

## 2. 物理量纲与对称性约定

在规范单位（`N`、`mm`、`MPa = N/mm²`、`rad`）下，刚度矩阵与几何刚度矩阵均为混合量纲矩阵（不得给整张矩阵标单一单位）：

| 行/列自由度组合 | $K$ 与 $K_g$ 元素量纲 | 虚功贡献 $d_i M_{ij} d_j$ 量纲 |
|---|---|---|
| 平移-平移（$U, V, W \times U, V, W$） | `N/mm`（`F/L`） | `N·mm`（`F·L`） |
| 平移-转角（$U, V, W \times R$ 或反向） | `N`（`F`） | `N·mm`（`F·L`） |
| 转角-转角（$R \times R$） | `N·mm`（`F·L`） | `N·mm`（`F·L`） |
| 荷载系数 $\lambda = \frac{\mathbf{d}^T K \mathbf{d}}{\mathbf{d}^T K_g \mathbf{d}}$ | 无量纲 | — |

组装过程**不静默对称化**原始矩阵，而是直接计算并输出 `MatrixSymmetryMetrics`（`MaxAbsAsymmetry`、`RelativeFrobeniusAsymmetry`、`FrobeniusNorm`、`MaxAbsEntry`）；显式对称化仅作为独立可选方法 `DenseMatrixBuffer.CreateSymmetrizedCopy()` 提供。

---

## 3. 源码映射表

| 上游 MATLAB 源码（`cufsm-git @ ab449ce`） | pyCUFSM 只读核对位置（未移植） | Animusphere C# 实现 | 说明与命名空间注记 |
|---|---|---|---|
| `analysis/klocal.m:27-32` | `analysis_p.py:222-227` | `src/Animusphere.Cufsm/Elements/StripElementModels.cs` (`StripConstitutiveConstants`) | 膜/弯本构常数与有效性校验 |
| `analysis/klocal.m:34-100` | `analysis_p.py:450-650` | `src/Animusphere.Cufsm/Elements/StripLocalStiffnessCalculator.cs` (`ComputeLocalElasticBlock` / `ComputeLocalElasticStiffness`) | 标量路径局部弹性刚度，消费任务 F 积分表 |
| `analysis/kglocal.m:27-74` | `analysis_p.py:660-760` | `src/Animusphere.Cufsm/Elements/StripLocalStiffnessCalculator.cs` (`ComputeLocalGeometricBlock` / `ComputeLocalGeometricStiffness`) | 标量路径局部几何刚度，支持线性变化端力 |
| `analysis/elemprop.m:13-25` | `analysis_p.py:57-80` | `src/Animusphere.Cufsm/Elements/StripElementModels.cs` (`StripElementGeometry`) | 复用任务 F `StripLocalFrame` 保证方向角与符号统一 |
| `analysis/trans.m:7-25` | `analysis_p.py:153-155` | `src/Animusphere.Cufsm/Elements/StripCoordinateTransform.cs` (`BuildSingleTermRotationMatrix` / `BuildMultiTermRotationMatrix` / `TransformLocalToGlobal`) | 正交旋转矩阵 $\Gamma$ 与块对角高效变换 |
| `analysis/assemble.m:16-100`、`analysis/stripmain.m:164-213` | `analysis_p.py:83-169` | `src/Animusphere.Cufsm/Assembly/GlobalMatrixAssembler.cs` (`Assemble`) | 通用开/闭口散加组装、任务 E 应力衔接与调试快照回调 |
| `analysis/constr_BCFlag.m`、`analysis/cFSM/constr_user.m`、`analysis/stripmain.m:267-320` | `analysis_p.py:30-54` | `src/Animusphere.Cufsm/Assembly/DofReductionMap.cs`、`GlobalMatrixAssembler.Reduce`、`AssemblyConstraintSpec.cs` | 首版节点约束约化 $K_{ff}, K_{gff}$ 与越界约束显式拒绝 |
| 无第三方矩阵类型契约 | — | `src/Animusphere.Cufsm/Elements/DenseMatrixBuffer.cs` | 公共 API 仅暴露纯托管 `ReadOnlyMemory<double>` 与 `MatrixStorageOrder`，零 `MathNet.*` 泄漏 |

> **命名空间注记**：`src/Animusphere.Cufsm/Assembly/` 目录下所有类型使用命名空间 `Animusphere.Cufsm.MatrixAssembly`（而非 `Animusphere.Cufsm.Assembly`），以避免在 `Animusphere.Cufsm.Tests` 的不可修改测试文件（如 `ArchitectureDependencyTests.cs`）中遮蔽 `System.Reflection.Assembly`。
