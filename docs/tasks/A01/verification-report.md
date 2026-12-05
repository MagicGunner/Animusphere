# Animusphere · A-01 弯矩符号、主轴角度及参考应力专项数值验证报告（交 Codex 审查）

## 0. 执行基线与环境摘要

| 项目 | 实际记录 |
|---|---|
| 任务范围 | A-01 弯矩符号、主轴角度及参考应力专项数学验证、独立试验脚本与后续 C# 修复方案（**不修改公共契约，不解除生产 A-01 锁定**） |
| 已有 A-01 资产核查 | 主库 `D:/00-Code/Animusphere` 中无正式 A-01 任务书、无 `codex/a01` 分支、无 `Animusphere-a01` 工作树；按规范基于当前 `master` 新建独立工作树 |
| 主仓库与开发基线 | `D:/00-Code/Animusphere`，`master` = `725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`（`docs: close P2 review and assign numerical validation`） |
| 独立工作树与分支 | `D:/00-Code/Animusphere-a01`，分支 `codex/a01`（仅本地提交，未推送、未合并，未触碰 G2/J 及其他工作树） |
| 只读上游参考 1 | `D:/00-Code/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（只读核验干净） |
| 只读上游参考 2 | `D:/00-Code/pyCUFSM` @ `7e5a25aedff60ea23d76cd64f3d82bede43131fe`（只读核验干净） |
| MATLAB 实测环境 | 授权 MATLAB `26.2.0.3386108 (R2026b)` `win64` |
| 独立数值验算环境 | Python `3.11`（纯标准库双精度 IEEE-754，零外部依赖） + 5 点 Gauss–Legendre 1D 中线积分 + 5×5 2D 实体薄板积分 |
| C# 基线回归 | `.NET 10.0`（`tests/Animusphere.Cufsm.Tests` E 组 + `IntegrationGuardTests` `25/25` 通过） |
| 试验脚本与原始证据 | `experiments/A01/verify_a01_matlab.m`、`experiments/A01/verify_a01_independent.py`、`experiments/A01/results_matlab.json`、`experiments/A01/results_independent.json` |

---

## 1. 第一性原理数学推导（独立于任何上游源码）

### 1.1 右手坐标系与弯矩矢量正负号定义

取截面平面为 $(x, z)$、构件纵向为 $+y$。沿 $-y \to +y$ 观察截面时，$+x$ 向右、$+z$ 向上、$+y$ 指向纸内：
$$\hat{e}_x = (1,0,0), \quad \hat{e}_y = (0,1,0), \quad \hat{e}_z = (0,0,1), \qquad \hat{e}_x \times \hat{e}_y = \hat{e}_z$$
故 $(x, y, z)$ 为严格右手直角坐标系。

采用 CUFSM / Animusphere 的**压应力为正**约定（$\sigma > 0$ 为压应力）：在法向为 $+\hat{e}_y$ 的正截面微元 $dA$ 上，微内力为 $d\mathbf{F} = -\sigma\,\hat{e}_y\,dA$。设相对形心的位矢为 $\mathbf{r} = \bar{x}\hat{e}_x + \bar{z}\hat{e}_z$（$\bar{x} = x - x_c,\; \bar{z} = z - z_c$），则截面合力与合力矩矢量为：
$$N = \int_A \sigma\,dA$$
$$\mathbf{M} = \int_A \mathbf{r} \times (-\sigma\,\hat{e}_y)\,dA = \left(+\int_A \sigma\bar{z}\,dA\right)\hat{e}_x + \left(-\int_A \sigma\bar{x}\,dA\right)\hat{e}_z$$
因为 $\hat{e}_z \times (-\hat{e}_y) = +\hat{e}_x$、$\hat{e}_x \times (-\hat{e}_y) = -\hat{e}_z$，由此唯一确定两个形心几何轴弯矩分量：
$$M_{xx} \equiv \mathbf{M}\cdot\hat{e}_x = +\int_A \sigma\bar{z}\,dA, \qquad M_{zz} \equiv \mathbf{M}\cdot\hat{e}_z = -\int_A \sigma\bar{x}\,dA$$
- $M_{xx} > 0$：右手拇指沿 $+x$，在对称（$I_{xz}=0$）截面上压 $+z$ 侧、拉 $-z$ 侧；
- $M_{zz} > 0$：右手拇指沿 $+z$，在对称（$I_{xz}=0$）截面上拉 $+x$ 侧、压 $-x$ 侧。

对任意一般平面应力场 $\sigma(\bar{x}, \bar{z}) = \frac{N}{A} + c_x \bar{x} + c_z \bar{z}$，代入平衡方程并利用 $I_{xx}=\int \bar{z}^2 dA$、$I_{zz}=\int \bar{x}^2 dA$、$I_{xz}=\int \bar{x}\bar{z}\,dA$：
$$\begin{bmatrix} I_{xz} & I_{xx} \\ -I_{zz} & -I_{xz} \end{bmatrix} \begin{bmatrix} c_x \\ c_z \end{bmatrix} = \begin{bmatrix} M_{xx} \\ M_{zz} \end{bmatrix}
\implies \begin{bmatrix} c_x \\ c_z \end{bmatrix} = \frac{1}{I_{xx}I_{zz}-I_{xz}^2} \begin{bmatrix} -(M_{zz} I_{xx} + M_{xx} I_{xz}) \\ +(M_{zz} I_{xz} + M_{xx} I_{zz}) \end{bmatrix}$$
得到非约束弯曲（完整保留 $I_{xz}$）的唯一精确应力公式：
$$\sigma(\bar{x}, \bar{z}) = \frac{N}{A} - \frac{(M_{zz} I_{xx} + M_{xx} I_{xz})\bar{x} - (M_{zz} I_{xz} + M_{xx} I_{zz})\bar{z}}{I_{xx} I_{zz} - I_{xz}^2} \tag{1}$$

若强行令 $I_{xz}=0$（上游 `unsymm = 0` 受约束弯曲），则应力退化为 $\sigma_{\text{res}} = \frac{N}{A} + \frac{M_{xx}}{I_{xx}}\bar{z} - \frac{M_{zz}}{I_{zz}}\bar{x}$，对其在真实截面上回算内力必产生闭式**寄生交叉弯矩**：
$$M_{zz,\text{parasitic}} = -\int_A \frac{M_{xx}}{I_{xx}}\bar{z}\bar{x}\,dA = -M_{xx}\frac{I_{xz}}{I_{xx}}, \qquad
M_{xx,\text{parasitic}} = -\int_A \frac{M_{zz}}{I_{zz}}\bar{x}\bar{z}\,dA = -M_{zz}\frac{I_{xz}}{I_{zz}} \tag{2}$$

### 1.2 截面坐标旋转、主轴角 $\theta$ 与四象限完备性

在 $(x, z)$ 平面内将基向量逆时针旋转角度 $\theta$（由 $+x$ 转向 $+z$）：
$$\hat{e}_1 = \cos\theta\,\hat{e}_x + \sin\theta\,\hat{e}_z, \qquad \hat{e}_2 = -\sin\theta\,\hat{e}_x + \cos\theta\,\hat{e}_z$$
检验右手性：$\hat{e}_1 \times \hat{e}_y = \cos\theta\,\hat{e}_z - \sin\theta\,\hat{e}_x = \hat{e}_2$，故 $(\hat{e}_1, \hat{e}_y, \hat{e}_2)$ 保持严格右手正交性（$\det R(\theta) = +1$）。

同一点在主轴系中的坐标 $(x_1, z_2)$ 为：
$$\begin{bmatrix} x_1 \\ z_2 \end{bmatrix} = R(\theta)\begin{bmatrix} \bar{x} \\ \bar{z} \end{bmatrix} = \begin{bmatrix} \cos\theta & \sin\theta \\ -\sin\theta & \cos\theta \end{bmatrix}\begin{bmatrix} \bar{x} \\ \bar{z} \end{bmatrix} = \begin{bmatrix} \cos\theta & -\sin\theta \\ \sin\theta & \cos\theta \end{bmatrix}^{-1}\begin{bmatrix} \bar{x} \\ \bar{z} \end{bmatrix} \tag{3}$$

主轴惯性矩与惯性积变换为：
$$I_{11} = \int_A z_2^2\,dA = I_{\text{avg}} + \frac{I_{xx}-I_{zz}}{2}\cos 2\theta - I_{xz}\sin 2\theta$$
$$I_{22} = \int_A x_1^2\,dA = I_{\text{avg}} - \frac{I_{xx}-I_{zz}}{2}\cos 2\theta + I_{xz}\sin 2\theta$$
$$I_{12} = \int_A x_1 z_2\,dA = \frac{I_{xx}-I_{zz}}{2}\sin 2\theta + I_{xz}\cos 2\theta$$
其中 $I_{\text{avg}} = \frac{I_{xx}+I_{zz}}{2}$，$R = \sqrt{\left(\frac{I_{xx}-I_{zz}}{2}\right)^2 + I_{xz}^2}$。

要求解耦（$I_{12}=0$）且固定 $1$-轴为**强主轴**（$I_{11} \ge I_{22}$），唯一主值角为：
$$\theta = \frac{1}{2}\operatorname{atan2}(-2 I_{xz},\; I_{xx} - I_{zz}) = \frac{1}{2}\arg\big((I_{xx}-I_{zz}) - 2 i I_{xz}\big) \in \left(-\frac{\pi}{2},\, \frac{\pi}{2}\right] \quad [\text{rad}] \tag{4}$$
代入验证：
- $I_{12} \equiv 0$；
- $I_{11} - I_{22} = 2R \ge 0 \implies I_{11} = I_{\text{avg}} + R \ge I_{\text{avg}} - R = I_{22}$ 在四象限（含 $I_{xx} < I_{zz}$、$I_{xz} < 0$ 及 $I_{xz}=0, I_{xx} < I_{zz} \Rightarrow \theta = +\pi/2$）恒成立。
- **IEEE-754 `-0.0` 边界**：当 $I_{xx} < I_{zz}$ 且 $I_{xz} = 0$ 时，`-2*Ixz` 若产生 `-0.0`，`atan2(-0.0, neg)` 会跳至 $-\pi/2$ 而 `+0.0` 给 $+\pi/2$；须先将零虚部归一为 `+0.0`（`SectionPropertiesCalculator.cs:184` 已正确处理）。
- **等主惯性矩退化（$I_1 = I_2 \iff R = 0$）**：如正方形闭口管、ST170 圆角方管，任意 $\theta$ 均满足 $I_{12}=0$，主轴方向不唯一；1-ULP 舍入即可令 `atan2` 在 $0^\circ$ 与 $90^\circ$ 间跳变。

### 1.3 主轴弯矩分量定义与应力变换唯一性证明

将同一物理弯矩矢量 $\mathbf{M} = M_{xx}\hat{e}_x + M_{zz}\hat{e}_z$ 投影至右手主轴基 $(\hat{e}_1, \hat{e}_2)$：
$$\begin{bmatrix} M_{11} \\ M_{22} \end{bmatrix} = R(\theta)\begin{bmatrix} M_{xx} \\ M_{zz} \end{bmatrix} = \begin{bmatrix} \cos\theta & \sin\theta \\ -\sin\theta & \cos\theta \end{bmatrix}\begin{bmatrix} M_{xx} \\ M_{zz} \end{bmatrix}, \qquad
\begin{bmatrix} M_{xx} \\ M_{zz} \end{bmatrix} = R(\theta)^T\begin{bmatrix} M_{11} \\ M_{22} \end{bmatrix} = \begin{bmatrix} \cos\theta & -\sin\theta \\ \sin\theta & \cos\theta \end{bmatrix}\begin{bmatrix} M_{11} \\ M_{22} \end{bmatrix} \tag{5}$$
由右手系叉积定义直接得：
$$M_{11} = \mathbf{M}\cdot\hat{e}_1 = +\int_A \sigma z_2\,dA, \qquad M_{22} = \mathbf{M}\cdot\hat{e}_2 = -\int_A \sigma x_1\,dA \tag{6}$$
因 $I_{12}=0$，对线性应力 $\sigma = a + b z_2 + c x_1$ 积分立得 $a = N/A$、$b = +M_{11}/I_{11}$、$c = -M_{22}/I_{22}$，即**唯一与 (1)、(3)、(5)、(6) 全面自洽的主轴应力公式**：
$$\boxed{\sigma(x_1, z_2) = \frac{N}{A} + \frac{M_{11}\,z_2}{I_{11}} - \frac{M_{22}\,x_1}{I_{22}}} \tag{7}$$

检验连续性与不变性：
1. **$\theta = 0$ 退化连续性**：当 $I_{xz}=0, I_{xx} > I_{zz}$ 时，$x_1 = \bar{x}, z_2 = \bar{z}, M_{11}=M_{xx}, M_{22}=M_{zz}$，式 (7) 与式 (1) 逐项恒等；若 $M_{11}$ 项取负号，则即便在 $\theta = 0$ 对称截面上也与 $M_{xx}$ 矛盾！
2. **刚体旋转不变性**：将截面绕原点逆时针刚体旋转 $\phi$，则 $\theta' \equiv \theta + \phi \pmod{\pi}$，$I_1' = I_1$、$I_2' = I_2$，$(x_1', z_2') = (x_1, z_2)$，施加相同 $(N, M_{11}, M_{22})$ 时逐节点应力严格不变。

---

## 2. 上游源码全量审计与差异数学根因（`cufsm-git` + `pyCUFSM`）

### 2.1 两份上游 `stresgen.m` 差异的数学与历史根因

| 对比维度 | `cufsm-git/helpers/stresgen.m`（SHA-256 前 12 位 `7d70f76f0674`） | `cufsm-git/analysis/stresgen.m`（SHA-256 前 12 位 `ccd8d359f7bf`） |
|---|---|---|
| 官方运行解析状态 | `batchcufsm5.m:27,30` 与 `cufsm5.m` 先加 `analysis` 后加 `helpers`（默认前置），`which -all stresgen` 首选 **`helpers/stresgen.m`** | 被 `helpers/` 遮蔽；仅当误用字母序 `addpath(genpath(...))` 时触发 |
| `Mxx / Mzz` 项 | 第 15 行：与式 (1) 完全一致 | 第 9 行：与式 (1) 完全一致 |
| **`M11` 项符号** | **第 24 行：`+ M11 * prin_coord(2,:)' / I11`（符合式 (7)）** | **第 12 行：`- M11 * prin_coord(2,:)' / I11`（与式 (7) 完全反号）** |
| `M22` 项符号 | 第 30 行：`- M22 * prin_coord(1,:)' / I22`（符合式 (7)） | 第 13 行：`- M22 * prin_coord(1,:)' / I22`（符合式 (7)） |
| `NaN` 退化处理 | 第 10–12、16–18、25–27、31–33 行将 `NaN` 静默置零（**危险缺陷**） | 保留 `NaN` |
| 与 `MxxtoM11.m` / `stress_to_action.m` 兼容性 | 与 `MxxtoM11.m:40-41`（非约束）、`31-38`（受约束）及 `stress_to_action.m:15`（`+z2/I11`）**100% 自洽** | 往返破坏全部力矩平衡，且与 `stress_to_action.m` 反号 |

**数学根因总结**：
1. `analysis/stresgen.m` 源自 1998 年早期代码（头注释 `%BWS 1998`），其第 9 行在几何轴弯矩外层写了负号 `-((Mzz*Ixx+Mxx*Ixz)*x - (Mzz*Ixz+Mxx*Izz)*z)/det`（展开后 $M_{xx}\bar{z}$ 项实为**正号**），但第 12 行编写主轴 $M_{11}$ 时误沿用了拉为正教材或相邻 `M22` 行的负号 `-M11*z2/I11`，导致正 $M_{11}$ 压 $-z_2$ 侧、破坏 $(\hat{e}_1, \hat{e}_y, \hat{e}_2)$ 右手矩矢量旋转一致性。
2. 2015–2019 年 CUFSM 4/5 完善 PMM 加载体系（新增 `helpers/MxxtoM11.m`、`helpers/stress_to_action.m`、`interface/loading.m`）时，在 `helpers/stresgen.m` 中修正为 `+M11*prin_coord(2,:)'/I11` 并靠 `addpath` 遮蔽旧文件，却未删除 `analysis/stresgen.m` 历史残留。
3. **次生隐患**：`helpers/MxxtoM11.m:31-35` 在受约束分支使用了 `(sin(th)^2/cos(th)+cos(th))^-1`（代数上即 $\cos\theta$），在精确 $\cos\theta = 0$（$\theta = \pm 90^\circ$）时会除以零产生 `NaN` 并被第 43–48 行静默置零（MATLAB 中仅因 `cos(pi/2)=6.12e-17` 侥幸避免 `NaN` 却残留 `1.75e-10` 漂移）。

### 2.2 `theta` 单位传递全链审计（`cufsm-git`）

| 文件与行号 | `theta` 来源/期望单位 | 实测结论 |
|---|---|---|
| `helpers/cutwp_prop2.m:163` / `analysis/cutwp_prop2.m:159` | 返回 `angle(Ix-Iy-2*Ixy*1i)/2`（**弧度 rad**） | 弧度 |
| `helpers/grosprop.m:50` | 返回 `180/pi*0.5*atan2(-2*Ixz,Ixx-Izz)`（**度 deg**）；另注第 31–32 行斜单元 $I_{xz}$ 的 $t^2$ 项为 `+` 号而非正确 `-` 号 | 度 |
| `helpers/stresgen.m:21` / `analysis/stresgen.m:10` | 期望输入为**度**（内部 `th = thetap*pi/180`） | 裸 `double` 无类型 |
| `helpers/yieldMP.m:37` / `analysis/yieldMP.m:30` / `helpers/yieldMP_extfiber.m:61` | 期望输入为**度**（内部 `th = thetap*pi/180`） | 两者对 `M11_y/M22_y` 取 `max(abs(stress))`，故 `M11` 符号不影响幅值，但对角度单位高度敏感 |
| `examples/batchcufsm5.m:96-97` | 第 97 行已显式 `thetap=thetap*180/pi` | **正确** |
| `interface/loading.m:57-58`、`helpers/firstyield.m:15-16` | 均已显式 `thetap=thetap*180/pi` | **正确** |
| `interface/plasticbuild_cb.m:94,147` | 调用 `PMM_Plastic` 与 `yieldMP` 均显式传 `thetap*180/pi` | **正确** |
| **`interface/plasticbuild.m:72-80`** | **第 72 行调 `cutwp_prop2` 得弧度，第 73/80 行未乘 `180/pi` 直接传入 `stress_to_action` 与 `yieldMP`** | **上游真实缺陷（弧度误当度）** |

### 2.3 `pyCUFSM`（`7e5a25ae`）三项独立缺陷审计

实读 `D:/00-Code/pyCUFSM/pycufsm/pre/cutwp.py`、`pre/stresses.py` 与 `fsm.py:685-733` 发现，不能将 `pyCUFSM` 作为 A-01 参考真值，因其同时存在三项缺陷：
1. **缺陷 A（`stresses.py:37-38`，`yield_mp` 反逻辑并原地篡改字典）**：`if restrained is False: sect_props["Ixy"] = 0`——将“非约束（`restrained=False`）”误作清零 `Ixy`，不仅使 `Mxx_y/Myy_y` 算成受约束值（偏差最高 **`+142.65%`**），还在 `strip_new` 中原地清零 `sect_props["Ixy"]` 污染后续 `stress_gen`！
2. **缺陷 B（`stresses.py:134`，弧度二次转弧度）**：`cutwp.prop2` 返回 `sect_props["phi"]` 为**弧度**（`cutwp.py:160,364`），`yield_mp:65` 直接按弧度使用，而 `stress_gen:134` 却执行 `phi = sect_props["phi"] * np.pi / 180` 将弧度再次按度缩放！
3. **缺陷 C（`stresses.py:140`，沿用 `analysis/stresgen.m` 的反号 `M11`）**：`stress = stress - forces["M11"] * prin_coord[:, 1] / sect_props["I11"]`，直接复刻了被遮蔽的 `-M11` 缺陷。

---

## 3. 实测数值验证证据（MATLAB R2026b + 独立解析 + Gauss 数值积分）

在 6 组代表性截面（非对称 C、非对称 Z、横置浅 Z [$I_{xx}<I_{zz}, I_{xz}<0$]、闭口方管、旋转 $+30^\circ$ 闭口矩形管、$+37^\circ$ 刚体旋转非对称 C）上，对 12 组荷载工况（轴压、纯弯 $M_{xx}/M_{zz}$ 非约束与受约束、主轴纯弯 $M_{11}/M_{22}$、弧度误当度、双向弯曲及主轴等价、压弯组合及主轴等价）执行 MATLAB R2026b 实算、独立解析验算、精确中线积分、5 点 Gauss–Legendre 1D 中线积分与 5×5 2D 实体薄板积分。全部断言通过（与任务 C 冻结 `a01_report.json` 逐节点最大偏差 **`0.0 MPa`**）。

### 3.1 六组截面属性与主轴角核验

| 截面 | 拓扑 | $A$ ($\text{mm}^2$) | $I_{xx}$ ($\text{mm}^4$) | $I_{zz}$ ($\text{mm}^4$) | $I_{xz}$ ($\text{mm}^4$) | $\theta$ ($^\circ$) | $I_{11}$ ($\text{mm}^4$) | $I_{22}$ ($\text{mm}^4$) | $|I_{12,\text{rot}}|/I_{11}$ | 主轴唯一 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `AsymmetricC_200x90x50x2` | Open | 770.00 | `4.690134e6` | `7.326061e5` | `+6.455909e5` | `-9.034707` | `4.792787e6` | `6.299536e5` | `9.11e-18` | 是 |
| `AsymmetricZ_200x80x60x2` | Open | 770.00 | `4.814472e6` | `9.241905e5` | `+1.538714e6` | `-19.172976` | `5.349496e6` | `3.891671e5` | `6.26e-17` | 是 |
| `ShallowAsymmetricZ_80x160x100x2` | Open | 750.00 | `9.532492e5` | `4.240000e6` | `-1.586200e6` | `+68.007121` | `4.880637e6` | `3.126121e5` | `9.99e-17` | 是 |
| `ClosedSquareTube_166x166x4` | Closed | 2656.00 | `1.219812e7` | `1.219812e7` | `0.0` | `+90.000000`* | `1.219812e7` | `1.219812e7` | `0.0` | **否（病态）** |
| `ClosedRectTube_200x100x4_Rot30deg` | Closed | 2400.00 | `1.116667e7` | `6.833333e6` | `-3.752777e6` | `+30.000000` | `1.333333e7` | `4.666667e6` | `3.49e-17` | 是 |
| `AsymmetricC_200x90x50x2_Rot37deg` | Open | 770.00 | `3.877373e6` | `1.545367e6` | `-1.724161e6` | `+27.965293` | `4.792787e6` | `6.299536e5` | `2.73e-17` | 是 |

*\*注：`ClosedSquareTube_166x166x4` 中 `Ixx = 12198122.666666666`、`Izz = 12198122.666666668`（仅 1 ULP 浮点求和次序差），MATLAB `cutwp_prop2` 输出 $\theta = +90^\circ$；仅对 $z$ 坐标加 `+1e-12 mm` 扰动，$\theta$ 即从 `+90°` 阶跃跳变至 `0°`。*

### 3.2 `helpers/stresgen.m` vs `analysis/stresgen.m`、双向/压弯往返闭合、寄生弯矩与角度/pyCUFSM 误差量化

（参考弯矩：$M_{11} = +10^6\text{ N}\cdot\text{mm}$；双向弯矩：$M_{xx}=+1.2\times 10^6,\; M_{zz}=-0.5\times 10^6\text{ N}\cdot\text{mm}$；压弯组合叠加 $N=+8\times 10^4\text{ N}$）

| 截面 | $M_{11}$ 最大差 `H vs A` (MPa) | 回算 $M_{11}$ `H / A` ($\text{N}\cdot\text{mm}$) | 双向/压弯往返误差 `H` (MPa) | 双向/压弯往返误差 `A` (MPa) | `unsymm=0` 施 $M_{xx}=10^6$ 寄生 $M_{zz}$ ($\text{N}\cdot\text{mm}$) | `rad` 误当 `deg` 回算 $M_{11}$ 误差 / 伪 $M_{22}$ | `pyCUFSM` `yield_mp` $M_{xx,y}$ 误差 / `stress_gen` $M_{11}$ 最大差 |
|---|---:|---|---:|---:|---:|---|---|
| `AsymmetricC_200x90x50x2` | **48.2271** | `+1e6 / -1e6` | `7.11e-15` / `2.84e-14` | **60.9411** | `-137,648.70` | `-1.20%` / `+20,283` | `+37.92%` / **47.7889 MPa** |
| `AsymmetricZ_200x80x60x2` | **45.5716** | `+1e6 / -1e6` | `2.84e-14` / `2.84e-14` | **59.1359** | `-319,601.87` | `-5.36%` / `+23,490` | `+107.91%` / **42.7098 MPa** |
| `ShallowAsymmetricZ_80x160x100x2` | **56.2786** | `+1e6 / -1e6` | `5.68e-14` / `4.26e-14` | **0.8006** | `+1,663,993.06` | `-60.64%` / `-58,881` | `+142.65%` / **37.4926 MPa** |
| `ClosedSquareTube_166x166x4` | **13.6087** | `+1e6 / -1e6` | `0.0` / `3.55e-15` | **6.8043** | `0.00` | `-97.26%` / `-999,624` | `0.00%` / **13.7926 MPa** |
| `ClosedRectTube_200x100x4_Rot30deg` | **15.0000** | `+1e6 / -1e6` | `5.33e-15` / `7.11e-15` | **11.8385** | `+336,069.56` | `-12.94%` / `-172,223` | `+18.59%` / **15.8744 MPa** |
| `AsymmetricC_200x90x50x2_Rot37deg` | **48.2271** | `+1e6 / -1e6` | `5.68e-14` / `5.68e-14` | **39.8071** | `+444,672.48` | `-11.28%` / `-60,645` | `+101.72%` / **45.9533 MPa** |

补充验证要点：
- **精确反号证明**：全部 6 组截面的纯 $M_{11}$ 工况上，$\max_k |\sigma_{\text{helpers},k} + \sigma_{\text{analysis},k}| = 0.0\text{ MPa}$；`helpers/stress_to_action.m` 对开口截面 `helpers` 应力反解得 $+10^6\text{ N}\cdot\text{mm}$，对 `analysis` 反解得 $-10^6\text{ N}\cdot\text{mm}$。
- **刚体旋转不变性**：`AsymmetricC_200x90x50x2` 逆时针旋转 $+37^\circ$ 后，$\theta$ 由 `-9.034707°` 精确移至 `+27.965293°`（差 `0.0°`），$I_{11}, I_{22}$ 相对差 $\le 3.70\times 10^{-16}$，纯 $M_{11}$ 与纯 $M_{22}$ 逐节点应力最大差分别为 `7.11e-15 MPa` 与 `4.26e-14 MPa`；`ClosedRectTube_200x100x4_Rot30deg` 主轴角实测 `29.999999999999993°`（与解析 $30^\circ$ 差 `7.11e-15°`）。
- **应力积分回算**：全部截面及轴压/纯弯/双向弯曲/压弯组合工况中，**中线解析积分**、**5 点 Gauss–Legendre 1D 中线积分**与 **MATLAB Gauss-5 积分**三者一致到 $< 10^{-8}\text{ N}\cdot\text{mm}$，对 `helpers` 与独立解析应力回算相对误差 $< 10^{-14}$。5×5 2D 实体薄板积分与薄壁中线 $I_{xx}$ 差异在 `0.0019%–0.0182%`（源自被薄壁理论忽略的 $O(t^3/12)$ 穿厚自惯性矩），属模型假设差异而非符号/积分误差。
- **受约束寄生弯矩解析闭环**：全部 6 组截面在 `unsymm = 0` 下的回算寄生弯矩与式 (2) 闭式解 $-M_{xx}I_{xz}/I_{xx}$、$-M_{zz}I_{xz}/I_{zz}$ 吻合至 $< 10^{-7}\text{ N}\cdot\text{mm}$。

---

## 4. Animusphere 现有加载契约审查结论

对当前主线 `CoordinateConvention.cs`、`SectionAndLoadingContracts.cs`、`AnalysisContracts.cs`、`SectionPropertiesCalculator.cs`、`ReferenceStressBuilder.cs` 及 `Units.cs` 的逐项审查结论如下：

| 审查项 | 当前实现状态 | 结论与发现 |
|---|---|---|
| 1. 形心几何轴符号与公式 | `CoordinateSystemConvention.CanonicalCufsm` + `ReferenceStressBuilder.cs:311-329` | **完全正确**。与式 (1)、右手系 $\mathbf{M} = \int \mathbf{r}\times(-\sigma\hat{e}_y)\,dA$ 及上游形心轴分支精确一致；默认保留 $I_{xz}$（非约束弯曲），不静默清零 `NaN`（优于 `helpers/stresgen.m`）。 |
| 2. 主轴角计算与病态保护 | `SectionPropertiesCalculator.cs:172-245` | **完全正确**。采用 `0.5 * Atan2(ixz == 0 ? 0 : -2*ixz, Ixx - Izz)`（防 `-0.0` 跳变，返回弧度 `rad`）；当 `2R/I_avg <= 1e-10` 时显式标记 `PrincipalAxisAngleRad = Unavailable`，成功屏蔽了正方形闭口管 1-ULP 伪 $90^\circ$ 缺陷。 |
| 3. A-01 生产锁定护栏 | `AnalysisContracts.cs:284-285`、`ReferenceStressBuilder.cs:40-44,78-82,274-277`、`CoordinateConvention.cs:75` | **有效且完好**。生产路径双重拒绝 `PrincipalAxes`（`NotSupportedException` / `LOAD_PRINCIPAL_AXIS_LOCKED_A01`）。 |
| 4. **`CentroidalLoadingInput` 字段命名歧义（契约缺口 #1）** | `SectionAndLoadingContracts.cs:43-61` | **需改进**。属性名固定为 `MomentXMxNmm` / `MomentZMzNmm`，当 `AxisConvention == PrincipalAxes` 时被迫复用为 `(M11, M22)`，缺少清晰语义工厂方法或显式主轴输入类型，易诱发调用方误传。 |
| 5. **`ReferenceStressResult` 回算残差坐标系陷阱（契约缺口 #2，关键！）** | `SectionAndLoadingContracts.cs:167-180` | **解禁前必须规范语义**。`ReferenceStressResult` 仅含 `ReferenceMomentXMxNmm/ZMzNmm` 与 `BackCalculatedMomentXMxNmm/ZMzNmm` 及其残差。若将来开放 `PrincipalAxes` 时误把 `M11/M22` 直接填入 `ReferenceMomentXMxNmm/ZMzNmm`，与几何轴回算值相减将产生虚假巨大残差 $M_{11}(\cos\theta - 1)$！必须将主轴输入经式 (5) 反旋转 $R(\theta)^T$ 填入几何轴参考字段，同时扩展主轴参考/回算/残差字段。 |
| 6. 角度强类型边界（契约缺口 #3） | `SectionAndLoadingContracts.cs:23` | `PrincipalAxisAngleRad` 当前为 `ComputedProperty<double>`（带 `"rad"` 单位字符串），虽已比无单位 `double` 安全，但在核心加载/变换接口中应强制封装使用已有的强类型 `AngleRad`（`Units.cs:142`），彻底阻断弧度/度混用。 |
| 7. 规范文案精确度（小缺陷 #4） | `CoordinateConvention.cs:66-67` | 现有文案仅描述了 $I_{xz}=0$ 下的受压/受拉侧，建议同时补齐对任意截面普适的矢量积分定义（$M_x = +\int\sigma\bar{z}\,dA,\; M_z = -\int\sigma\bar{x}\,dA,\; M_{11} = +\int\sigma z_2\,dA,\; M_{22} = -\int\sigma x_1\,dA$），避免在非对称截面上误解“$+z$ 侧必全受压”。 |

---

## 5. 推荐符号约定与后续 C# 修复方案（待 Codex 审查及任务 B/E 排期落地）

### 5.1 建议冻结的 A-01 符号与角度规范

1. **采纳 `helpers/stresgen.m` 符号约定并由第一性原理冻结**：
   $$\sigma(x_1, z_2) = \frac{N}{A} + \frac{M_{11}\,z_2}{I_{11}} - \frac{M_{22}\,x_1}{I_{22}}, \qquad \begin{bmatrix} x_1 \\ z_2 \end{bmatrix} = \begin{bmatrix} \cos\theta & \sin\theta \\ -\sin\theta & \cos\theta \end{bmatrix}\begin{bmatrix} x - x_c \\ z - z_c \end{bmatrix}$$
   $$\theta = \frac{1}{2}\operatorname{atan2}(-2 I_{xz},\, I_{xx}-I_{zz}) \in \left(-\frac{\pi}{2},\, \frac{\pi}{2}\right]\text{ rad}, \quad I_{11} \ge I_{22}$$
   显式将 `analysis/stresgen.m:12`、`interface/plasticbuild.m:73,80` 与 `pyCUFSM/pycufsm/pre/stresses.py:37-38,134,140` 记为上游缺陷，**绝不提供“兼容反号开关”**。
2. **等主惯性矩强制拒绝主轴加载**：无论 A-01 是否解锁，凡 `PrincipalAxisAngleRad.IsAvailable == false`（如正方形闭口管、ST170 圆角方管，$(I_1-I_2)/I_{\text{avg}} \le 10^{-10}$），一律拒绝 `MomentAxisConvention.PrincipalAxes` 并引导改用 `CentroidalGeometricAxes`。
3. **默认非约束弯曲**：保持保留 $I_{xz}$ 的真实弯矩平衡为默认；若未来确需引入受约束弯曲（`unsymm = 0`），必须使用独立显式枚举，并在结果中输出式 (2) 对应的寄生反弯矩，禁止静默清零 `Ixz`。

### 5.2 分层 C# 修复与解锁实施清单（本轮均未修改）

| 阶段 / 归属 | 目标文件 | 建议变更内容 |
|---|---|---|
| 1. 契约与规范（任务 B / 集成人） | `src/Animusphere.Cufsm/Engineering/CoordinateConvention.cs` | 审查签署后，将 `PrincipalAxisMomentStatus` 置为 `Verified`；补充普适积分定义及主轴正号规则（`+M11` 压 `+z2`、`+M22` 拉 `+x1`）。 |
| 2. 契约与加载输入（任务 B） | `src/Animusphere.Cufsm/Contracts/SectionAndLoadingContracts.cs` | ① 为 `CentroidalLoadingInput` 增加无歧义工厂方法 `FromGeometricAxes(N, Mx, Mz)` 与 `FromPrincipalAxes(N, M11, M22)`（兼容既有构造函数）；② 在 `ReferenceStressResult`（或伴随可选属性 `PrincipalAxisResultants`）中清晰区分几何轴与主轴的参考/回算/残差，并约定主轴输入时 `ReferenceMomentXMxNmm/ZMzNmm` 存 $R(\theta)^T[M_{11}, M_{22}]^T$ 以保证几何轴残差严格归零；③ 提供 `SectionPropertiesResult.TryGetPrincipalAxisAngle(out AngleRad angle)`。 |
| 3. 解除契约硬拒绝（任务 B） | `src/Animusphere.Cufsm/Contracts/AnalysisContracts.cs` | 移除 `ValidateCommon:284-285` 对 `PrincipalAxes` 的无条件 `NotSupportedException`，转由 `ReferenceStressBuilder` 依据 `PrincipalAxisAngleRad.IsAvailable` 与退化惯性矩校验放行或报错。 |
| 4. 算法实现（任务 E） | `src/Animusphere.Cufsm/Loading/ReferenceStressBuilder.cs`、`LoadingDiagnosticCodes.cs` | ① 新增诊断码 `LOAD_PRINCIPAL_AXIS_NON_UNIQUE`；② 实现 `BuildFromPrincipalAxes`：校验 `PrincipalAxisAngleRad.IsAvailable`、用强类型 `AngleRad` 旋转坐标、按式 (7) 计算节点应力、按式 (5) 计算等价几何轴参考弯矩并同时回算 $(N, M_x, M_z)$ 与 $(M_{11}, M_{22})$；③ 校验退化 $I_{11}$ 或 $I_{22}$ 时报错而非静默置零；④ 提供独立的 `MomentAxisTransformer`（使用精确 $\cos\theta, \sin\theta$，避免 `MxxtoM11.m:31-35` 的 `1/cos` 奇异性）。 |
| 5. 守护与对标测试（任务 B / E / N2） | `tests/Animusphere.Cufsm.Tests/B/IntegrationGuardTests.cs`、`tests/Animusphere.Cufsm.Tests/E/` | 将原 A-01 锁定守护测试升级为：① 等主惯性矩（方管/ST170）拒绝 `PrincipalAxes`；② 覆盖本报告全部 6 组截面（非对称 C、非对称 Z、横置浅 Z、旋转闭口矩形管、$+37^\circ$ 刚体旋转不变性）的纯弯/双向/压弯组合与双坐标系回算闭环（残差 $\le 10^{-11}$）。 |
| 6. 决策记录（集成人） | `docs/adr/ADR-xxxx-a01-principal-axis-convention.md` | 归档本验证报告、MATLAB/独立脚本证据、Codex 审查签字及版本升级记录。 |

---

## 6. 复现命令与只读保护核验

在 `D:/00-Code/Animusphere-a01` 下可完整复现本轮全部 MATLAB 与独立数值验证：

```powershell
& 'D:\Program Files\MATLAB\R2026b\bin\matlab.exe' -batch "run('D:/00-Code/Animusphere-a01/experiments/A01/verify_a01_matlab.m')"
python D:/00-Code/Animusphere-a01/experiments/A01/verify_a01_independent.py
dotnet test D:/00-Code/Animusphere-a01/tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --filter "FullyQualifiedName~Animusphere.Cufsm.Tests.E|FullyQualifiedName~IntegrationGuardTests" --verbosity minimal
```
