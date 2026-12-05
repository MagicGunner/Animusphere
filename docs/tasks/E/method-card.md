# Animusphere · 任务 E（属性与加载）方法卡

- **模块与命名空间**：
  - `Animusphere.Cufsm.Section`（`src/Animusphere.Cufsm/Section/`）
  - `Animusphere.Cufsm.Loading`（`src/Animusphere.Cufsm/Loading/`）
- **方法名称与版本**：
  - 截面属性：`Animusphere.Cufsm.Section.MidlineThinWalledProperties` / `1.0.0`
  - 参考应力与回算：`Animusphere.Cufsm.Loading.CentroidalReferenceStressAndBackCalculation` / `1.0.0`
- **输入与输出单位**：严格遵循 `CanonicalUnits`（坐标与厚度 `mm`，面积 `mm^2`，惯性矩与扭转常数 $J$ 为 `mm^4`，翘曲常数 $C_w$ 为 `mm^6`，轴力 `N`，弯矩 `N*mm`，纵向应力 `MPa`，条带端力 $T_y$ 为 `N/mm`，主轴角 `rad`）。所有公式在长度/力维度上齐次；用于上游原始单位（如 `in, kip, ksi, kip*in`）对标时，输出结果对应输入单位的相应幂次，不与默认钢材（$E = 210000\text{ MPa}, \nu = 0.3$）混用。
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）
  - 截面属性：`helpers/cutwp_prop2.m`（实际运行时由 `batchcufsm5.m` / `cufsm5.m` 解析）与 `analysis/cutwp_prop2.m`（已核对差异）
  - 节点应力：`helpers/stresgen.m` 与 `analysis/stresgen.m`（形心几何轴分支一致；主轴 `M11` 符号冲突见 [a01-contract-proposal.md](a01-contract-proposal.md)）
  - 条带端力：`analysis/stripmain.m:165-187`（$T_y = \sigma \cdot t$）

---

## 1. 坐标系、符号与上游映射

- 截面平面为 $(x, z)$，构件纵向为 $+y$；从 $-y$ 看向 $+y$ 时，$+x$ 向右、$+z$ 向上（右手系）。
- 上游 `cutwp_prop2.m` 的第二截面坐标 `y` 显式映射为 Animusphere 的 `z`（`Iy → Izz`，`Ixy → Ixz`，`ys → Zs`）。
- 应力与内力符号遵循 `CoordinateSystemConvention.CanonicalCufsm`：
  - 压应力为正，轴压力 $N > 0$ 为正。
  - 对称截面（$I_{xz} = 0$）下，正 $M_x$（对应 MATLAB `Mxx`）使 $+z$ 侧受压，正 $M_z$（对应 MATLAB `Mzz`）使 $+x$ 侧受拉。
  - 惯性积定义为同网格中线面积积分 $I_{xz} = \int (x - x_c)(z - z_c)\,dA$。
- **主轴弯曲锁定（A-01）**：`ReferenceStressBuilder` 严格锁定 `MomentAxisConvention.PrincipalAxes`（`M11`/`M22`），传入即返回失败诊断 `LOAD_PRINCIPAL_AXIS_LOCKED_A01`；任何主轴公式比较仅在测试试验中进行，审定前不开放生产入口。

---

## 2. 同网格薄壁中线截面属性（`SectionPropertiesCalculator`）

设离散网格含节点 $(x_k, z_k)$ 与有向条带 $i = (u_i \to v_i)$、厚度 $t_i > 0$，条带几何量为：
$$\Delta x_i = x_{v_i} - x_{u_i}, \quad \Delta z_i = z_{v_i} - z_{u_i}, \quad L_i = \sqrt{\Delta x_i^2 + \Delta z_i^2}, \quad A_i = L_i t_i$$
$$x_{m,i} = \frac{x_{u_i} + x_{v_i}}{2}, \qquad z_{m,i} = \frac{z_{u_i} + z_{v_i}}{2}$$

### 2.1 面积、形心、惯性矩与主值

- **面积与形心**：
  $$A = \sum_i A_i, \qquad x_c = \frac{1}{A}\sum_i A_i x_{m,i}, \qquad z_c = \frac{1}{A}\sum_i A_i z_{m,i}$$
  与 `cutwp_prop2.m:146-151` 一致，当 $|x_c|/\sqrt{A} < 10^{-12}$ 或 $|z_c|/\sqrt{A} < 10^{-12}$ 时归零。
- **中线薄壁形心惯性矩与惯性积**：
  $$I_{xx} = \sum_i \left(\frac{\Delta z_i^2}{12} + (z_{m,i} - z_c)^2\right) A_i, \quad I_{zz} = \sum_i \left(\frac{\Delta x_i^2}{12} + (x_{m,i} - x_c)^2\right) A_i, \quad I_{xz} = \sum_i \left(\frac{\Delta x_i \Delta z_i}{12} + (x_{m,i} - x_c)(z_{m,i} - z_c)\right) A_i$$
  当 $|I_{xz}|/A^2 < 10^{-12}$ 时归零。该公式略去 $O(t^3)$ 穿厚自惯性矩，与 `cutwp_prop2.m` 及同网格线性应力回算完全自洽；与连续实体外轮廓精确值的差异（含圆角多边形弦长误差与 $O(t^3)$ 项）须区分记录，不可混用。
- **主惯性矩与主轴角 $\theta$**：
  $$I_{\text{avg}} = \frac{I_{xx} + I_{zz}}{2}, \qquad R = \sqrt{\left(\frac{I_{xx} - I_{zz}}{2}\right)^2 + I_{xz}^2}, \qquad \text{spread} = \frac{2R}{I_{\text{avg}}}$$
  - 当 $\text{spread} > 10^{-10}$ 时，主轴方向唯一：
    $$\theta = \frac{1}{2}\operatorname{atan2}(-2 I_{xz},\, I_{xx} - I_{zz}) \in \left(-\frac{\pi}{2}, \frac{\pi}{2}\right]\text{ rad}$$
    绕形心按 $[x_1; z_2] = \begin{bmatrix}\cos\theta & \sin\theta \\ -\sin\theta & \cos\theta\end{bmatrix}\begin{bmatrix}x - x_c \\ z - z_c\end{bmatrix}$ 旋转后求得 $I_1 \ge I_2$（与 `cutwp_prop2.m:163-184` 一致）。
  - 当 $\text{spread} \le 10^{-10}$（如正方形闭口箱、ST170 圆角方管等 $I_1 \approx I_2$ 截面）时，$I_1 = I_{\text{avg}} + R$、$I_2 = \max(0, I_{\text{avg}} - R)$，而 `PrincipalAxisAngleRad` 显式标记为 `ComputedProperty<double>.Unavailable`（`Value = null`）并附 `SEC_PRINCIPAL_AXIS_NON_UNIQUE` 诊断，防止 1-ULP 舍入产生伪 $90^\circ$ 主轴角（如上游 `closed_box.json` 中 `Ixx - Izz = -1.86e-9` 导致 `theta = 90°`）。

### 2.2 拓扑相关扭转与翘曲属性（可用性边界）

先经 `SectionGeometryValidator.Analyze(mesh)` 校验连通性、重合节点、重边、自交与断环（含错误即失败返回；仅非一致条带方向产生警告但不阻断计算）：

| 检测拓扑 | 扭转常数 $J$ | 剪心 $(X_s, Z_s)$ 与翘曲常数 $C_w$ | 算法与说明 |
|---|---|---|---|
| `Open` 或无环树状 `Branched`（`ConnectedComponentCount == 1`, `CycleRank == 0`） | **Available**：$J = \frac{1}{3}\sum_i L_i t_i^3$ | **Available**：无向生成树 BFS 求扇性坐标 $\omega, \omega_0, \omega_n$，回代求 $(X_s, Z_s)$ 与 $C_w = \sum_i \frac{\omega_{n,u}^2 + \omega_{n,u}\omega_{n,v} + \omega_{n,v}^2}{3} A_i$ | 与条带顺序、编号、单条带反向完全无关；退化共线截面对 $I_{xx}I_{zz}-I_{xz}^2 \le 10^{-12} I_1^2$ 取 $(X_s, Z_s)=(x_c, z_c)$、$C_w=0$ 并记 `SEC_DEGENERATE_COLLINEAR_SECTION` |
| `ClosedSingleLoop`（单闭环，`CycleRank == 1`） | **Available**：一致环路遍历求闭合中线面积 $A_e = \frac{1}{2}\left|\sum_{\text{loop}} (\bar{x}_u \bar{z}_v - \bar{x}_v \bar{z}_u)\right|$，Bredt–Batho 公式 $J = \frac{4 A_e^2}{\sum_i L_i / t_i}$ | **Unavailable**（`Value = null`，非零非 `NaN`），记 `SEC_CLOSED_WARPING_AND_SHEAR_CENTER_UNAVAILABLE` | 对齐 `cutwp_prop2.m:186-193`（注：上游第 71 行文件头注释称闭口不计 $J$，但第 192 行实际按 Bredt 公式计算 $J$，仅将 `xs, ys, Cw, B1, B2, wn` 置 `NaN`）；无向闭环遍历保证乱序/混合反向边与整环反向均不变 |
| `MultiCell`（`CycleRank >= 2`）或含环 `Branched`（`CycleRank >= 1`） | **Unavailable** | **Unavailable**，记 `SEC_UNSUPPORTED_TORSION_WARPING_TOPOLOGY` | 单室 Bredt 与开口树 Vlasov 公式均不适用，拒绝静默套用 `helpers/cutwp_prop2.m` 的 `'arbitrary'` 暴力回退 |

---

## 3. 参考荷载到节点应力、内力反算与条带端力（`ReferenceStressBuilder`）

### 3.1 互斥输入路径

- **`LoadingInputKind.CentroidalResultants`**（仅允许 `CentroidalGeometricAxes`）：
  保留惯性积 $I_{xz}$（非约束弯曲，对应上游 `unsymm = 1`），设 $\Delta = I_{xx} I_{zz} - I_{xz}^2$：
  $$\sigma(x_k, z_k) = \frac{N}{A} - \frac{(M_z I_{xx} + M_x I_{xz})(x_k - x_c) - (M_z I_{xz} + M_x I_{zz})(z_k - z_c)}{\Delta}$$
  - 当 $M_x = M_z = 0$（纯轴压/纯轴拉）时跳过弯曲项除法，支持共线平板纯轴压。
  - 当 $M_x \ne 0$ 或 $M_z \ne 0$ 且 $\Delta \le 10^{-12}\max(I_1^2, 10^{-30})$ 时，显式返回失败 `LOAD_DEGENERATE_BENDING_INERTIA`，绝不复刻 `helpers/stresgen.m:16-18` 将 `NaN` 静默置零的缺陷。
  - 零应力发出警告 `LOAD_ZERO_REFERENCE_STRESS`；全拉截面发出提示 `LOAD_ALL_TENSION_STRESS`。
- **`LoadingInputKind.NodalLongitudinalStress`**：按外部 `NodeId` 精确一对一匹配（缺节点报 `LOAD_MISSING_NODE_STRESS`，未知节点报 `LOAD_UNKNOWN_NODE_STRESS`），按 `mesh.Nodes` 顺序输出并通过同网格中线积分反算 $(N, M_x, M_z)$。

### 3.2 同网格中线精确内力反算与条带端力

设条带 $i = (u \to v)$ 上应力线性插值 $\sigma(\xi) = (1-\xi)\sigma_u + \xi\sigma_v$，相对形心坐标 $\bar{x} = x - x_c, \bar{z} = z - z_c$：
$$N_{\text{back}} = \sum_i \frac{\sigma_u + \sigma_v}{2} A_i$$
$$M_{x,\text{back}} = \sum_i \left(\frac{\sigma_u \bar{z}_u + \sigma_v \bar{z}_v}{3} + \frac{\sigma_u \bar{z}_v + \sigma_v \bar{z}_u}{6}\right) A_i$$
$$M_{z,\text{back}} = -\sum_i \left(\frac{\sigma_u \bar{x}_u + \sigma_v \bar{x}_v}{3} + \frac{\sigma_u \bar{x}_v + \sigma_v \bar{x}_u}{6}\right) A_i$$
对线性被积核而言该解析式与 2 点 / 3 点 Gauss–Legendre 数值积分代数等价；对形心轴输入，回算残差 `BackCalculated - Reference` 仅由双精度舍入主导（相对量级 $\sim 10^{-15}$）。

条带端力（供任务 J 几何刚度矩阵 `kglocal` 消费）：
$$T_{y,1}^{(i)} = \sigma_{u_i} t_i, \qquad T_{y,2}^{(i)} = \sigma_{v_i} t_i \quad [\text{N/mm}]$$

---

## 4. 标准化加载工装（`StandardizedLoadingFactory`）与工程边界

遵循 `docs/06-validation.md` 与 ADR06：
1. **纯弯**：默认 $+M_x = 1\text{ kN}\cdot\text{m} = 10^6\text{ N}\cdot\text{mm}$，$N = M_z = 0$。
2. **纯轴压**：默认均匀压应力 $1\text{ MPa}$，同网格轴力 $N = 1.0 \cdot A_{\text{mesh}}$。
3. **三档标准化压弯**：在同网格上先算纯弯参考弯矩节点应力，取最大正压应力 $s = \max_k \sigma_{\text{bend},k} > 0$，叠加均匀压应力 $\sigma_a = r \cdot s$（对应同网格轴力 $N = r \cdot s \cdot A_{\text{mesh}}$），取 $r \in \{0.5, 1.0, 2.0\}$（即 $1\!:\!2$、$1\!:\!1$、$2\!:\!1$）。对双轴对称 ST170，分别对应：
   - $r = 0.5$：`MixedTensionCompression`（拉压共存，$\sigma \in [-0.5s, +1.5s]$）
   - $r = 1.0$：`ZeroStressAtMinimumFiber`（受拉极值侧应力为零，$\sigma \in [0, +2.0s]$）
   - $r = 2.0$：`FullCompression`（全截面受压，$\sigma \in [+1.0s, +3.0s]$）

**工程适用范围声明**：上述标准化加载仅用于算法与离散验证；真实工程内力、ST170 成型图纸与焊缝/壁厚细节仍属 **E1（Blocked / 待工程验收）**，不得以标准化压弯替代正式工程设计结论。
