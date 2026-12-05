# Animusphere 任务 FC · 基于力的约束有限条带法（fcFSM）及闭口截面模态分类研究报告

- **任务编号**：FC（闭口 fcFSM 分类研究，仅研究数学、源码与技术可行性，不实现生产求解器或分类器）
- **仓库分支与基线**：`codex/fc` · 基线提交 `725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`（P2 审查收尾提交）
- **只读上游参考**：
  - MATLAB CUFSM：`D:/00-Code/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（MIT 许可）
  - pyCUFSM：`D:/00-Code/pyCUFSM` @ `7e5a25aedff60ea23d76cd64f3d82bede43131fe`（LGPL-3.0 许可，仅只读对照，禁止未经审查移植或打包；已核实该版本不含 `fcFSM` 实现）
- **日期与试验平台**：2026-12-06 · Windows x64（PCWIN64）· MATLAB 26.2.0.3386108 (R2026b)，单线程（`maxNumCompThreads(1)`）、固定随机种子 `rng(0,'twister')`
- **架构边界声明**：
  1. **严格分离两类问题**：闭口截面的**普通 FSM 弹性屈曲求解**（广义特征值 $K_{ff}\phi = \lambda K_{gff}\phi$ 的谱认证与荷载系数/三维振型计算）与**自动模态分类**（G/D/L 空间分解与标签判定）在数学、工程验收和发布门禁上完全解耦。FC 无求解器发布权，也不阻塞普通 FSM、半波长特征曲线或真实三维模态显示（见 [ADR-0006](../../adr/ADR-0006-p2.md)、[06-validation.md](../../06-validation.md)）。
  2. **严格区分三层能力**：本文所有结论均显式区分**（A）理论适用性**、**（B）原始 MATLAB 实现能力**与**（C）实际通过独立验证的能力**；凡未经完整验证或存在机理/簇旋转/边界歧义的工况，一律保持“**未分类（Unclassified）**”或“**混合态（Mixed）**”，并禁止自动送入规范承载力验算（`IsEligibleForDesignCodeInput = false`）。

---

## 1. 普通 FSM、传统 cFSM（kcFSM）与基于力的 fcFSM 的数学原理及区别

### 1.1 普通有限条带法（Conventional FSM）

对于由 $n$ 个节点、$e$ 条平板条带离散的薄壁构件，选取纵向位移插值基函数集合 $\mathcal{M} = \{m_1, \dots, m_p\}$（有序正整数项，$p = |\mathcal{M}|$），全空间自由度数为 $N = 4np$。单条带内采用横向线性插值（面内切向 $u$、纵向 $v$）与三次 Hermite 插值（法向 $w$ 及局部法向斜率 $r = \theta$），纵向位移场形式为：

$$u(x,y) = \sum_{m \in \mathcal{M}} u_m(x)\,Y_m(\xi), \quad w(x,y) = \sum_{m \in \mathcal{M}} w_m(x)\,Y_m(\xi), \quad v(x,y) = \sum_{m \in \mathcal{M}} v_m(x)\,G_m(\xi)$$

其中 $\xi = y/L \in [0,1]$，$G_m(\xi) = \frac{1}{m\pi}\frac{\mathrm{d}Y_m}{\mathrm{d}\xi}$。组装总体弹性刚度矩阵 $K \in \mathbb{R}^{N\times N}$ 与总体几何刚度矩阵 $K_g \in \mathbb{R}^{N\times N}$，引入节点边界固定与主从约束矩阵 $R \in \mathbb{R}^{N \times n_{\text{free}}}$（无节点约束时 $R = I_N$），约化至自由空间 $K_{ff} = R^T K R$、$K_{gff} = R^T K_g R$，求解广义特征值问题：

$$K_{ff}\phi_f = \lambda K_{gff}\phi_f, \qquad \phi = R\phi_f$$

普通 FSM 不对截面变形施加任何模态假设，因此**在几何拓扑上天然同时适用于开口、单室闭口、多室闭口及圆弧离散截面**（其瓶颈是广义特征值谱认证与数值后端，而非理论适用性）。普通 FSM 直接输出荷载系数 $\lambda$ 与全空间屈曲模态 $\phi$，但**不自带 G/D/L 模态标签**。

### 1.2 传统位移约束有限条带法（Traditional cFSM / kcFSM）

传统 cFSM（Ádány & Schafer 2006a, 2006b, 2008；Li & Schafer 2010, 2013）基于广义梁理论（GBT）式的**运动学（位移）假设**，将单个纵向项的 $4n$ 维位移空间划分为四个子空间——整体（G）、畸变（D）、局部（L）与其他（O，即剪切与横向面内伸长 ST）：

1. **核心运动学准则**：
   - **准则 #1（G+D+L 共有）**：薄膜零剪应变 $\gamma_{xy} = 0$、薄膜零横向正应变 $\varepsilon_x = 0$、纵向位移沿单个主元（meta-element）线性分布（对应忽略横截面薄膜剪切与横向伸长）；
   - **准则 #2（区分 G+D 与 L）**：无纯板弯（L 模态固定折角/主节点面内平动，允许节点转角、自由边及细分节点法向位移，并设 $v = 0$）；
   - **准则 #3（区分 G 与 D）**：横截面平面内刚体运动（G 模态的纵向位移 $v$ 仅由均匀轴向、绕两主轴弯曲及 Vlasov 扇性翘曲坐标 $\omega$ 共 4 个模式张成；D 模态要求 $v$ 与 G 空间面积加权正交，同时满足无平面内变形约束外的翘曲协调）。
2. **两类运行模式**：
   - **受约束屈曲求解（Modal Decomposition）**：在 `stripmain.m` 中以选定基向量子集 $R_{\text{mode}}$ 约束自由空间，求解 $(R_{\text{mode}}^T K R_{\text{mode}})\psi = \lambda (R_{\text{mode}}^T K_g R_{\text{mode}})\psi$，这会**改变特征问题本身**；
   - **普通解后分类（Modal Identification）**：在 `classify.m` → `mode_class.m` 中，对普通 FSM 模态 $\phi$ 求解线性展开 $c = B^{-1}\phi$（$B = [B_G, B_D, B_L, B_O]$），再对各组系数的 $L_2$ 范数（`norm(c_X)`）按总和归一化得到百分比。
3. **关键数学特征**：
   - $B_G, B_D, B_L, B_O$ 彼此**不满足 $K$-正交**（仅在子空间内部通过 `base_update.m` 对角化）；
   - 即使启用 `GBTcon.norm = 2`（应变能归一化基向量），`mode_class.m` 输出的仍是**展开系数的 $L_2$ 范数占比，而不是真实弹性应变能占比**（试验 `A1` 已实证：在开口槽钢 `C_120X80X15X1` 的 $a = 6000\text{ mm}$ 纯欧拉整体屈曲下，cFSM `norm=2` 给出 `G=76.28%, O=21.11%`，产生高达 21% 的虚假 O 模态占比，原因是泊松效应导致的横向伸长耦合被归入非正交的 O 空间）。

### 1.3 基于力的约束有限条带法（fcFSM）

基于力的 cFSM（Jin et al. 2018, 2021a, 2024, 2025；实现于 `cufsm-git/analysis/fcFSM/SecAnal_fcFSM.m` 与 `stripmain_fcFSM.m`）彻底放弃“按位移场零应变条件手工构造基向量”的路线，改为**从外力荷载模式与弹性刚度矩阵 $K$ 的正交完备性出发**直接定义 G、D、L 三个变形子空间：

- 以各平板壁内沿横截面中线方向均匀分布的平面内面力向量 $q \in \mathbb{R}^{n_{\text{plate}}}$ 为驱动力，映射为等效节点荷载 $P = J_{GD}\,q$；
- 由真实弹性刚度矩阵 $K_B = R^T K R$（自动包含弹性本构、泊松效应、薄膜剪切、横向伸长、端部边界条件、弹簧及节点约束）求出对应变形空间 $\mathcal{S}_{GD} = \operatorname{range}(K_B^{-1} J_{B,GD})$；
- 在 $q$ 中施加横截面平面内三平衡方程（$F_x = 0, F_z = 0, T = 0$）得到自平衡面力空间 $\mathcal{S}_D$；
- 利用 **$K_B$-正交补** 唯一定义 $\mathcal{S}_L = \mathcal{S}_{GD}^{\perp_{K_B}}$ 与 $\mathcal{S}_G = \mathcal{S}_{GD} \cap \mathcal{S}_D^{\perp_{K_B}}$。

### 1.4 三类方法核心对比

| 维度 | 普通 FSM | 传统 cFSM（kcFSM，CUFSM 5 实现） | 基于力的 fcFSM（CUFSM 5 实现） |
|---|---|---|---|
| **理论基础** | 最小势能原理（无模态约束） | 运动学假设（$\gamma_{xy}=0,\varepsilon_x=0$、Vlasov 翘曲） | 平面内平板均布力 + $K$-正交完备分解 |
| **子空间构成** | 全自由空间 $\mathbb{R}^{n_{\text{free}}}$ | G + D + L + O（ST 剪切/横向伸长） | **仅 G + D + L**（无 O 子空间，三空间直和完备） |
| **子空间 $K$-正交性** | 不适用 | 组间**不 $K$-正交** | **精确 $K_B$-正交**（实测最大偏差 $\le 8.38\times 10^{-9}$） |
| **分类度量物理含义** | 无分类 | 基系数 $L_2$ 范数占比（非真实能量） | **真实弹性应变能占比** $U_X / U_{\text{all}}$（精确满足勾股定理） |
| **第四列含义** | 无 | `O`（剪切/横向伸长等其他模态占比） | **数值闭合误差** $100\% - (G\%+D\%+L\%)$，**绝非 Other 模态** |
| **闭口截面支持** | 完全支持（需谱认证） | **不支持**（`cfsm_cb.m` 拒绝，`base_column` 崩溃） | **数学与源码支持**（但受平板数、圆角处理与物理混合态约束） |
| **圆角/曲线截面** | 完全支持 | 节点爆炸、虚假畸变模态泛滥 | 通过 `cornerStrips` 排除圆角条带可稳健支持至中等/大圆角，但接近纯圆管时退化 |
| **端部边界/弹簧/约束** | 原生支持 | 需额外处理非简支耦合与约束相容 | 通过 $K_B = R^T K R$ **自动一致纳入** |
| **单项全局基维数** | $4n$ | $n_G \le 4$（含纯轴向），$n_D = n_{\text{main}}-4-\dots$ | **$n_G \le 3$**（两向弯曲+扭转，无纯轴向），$n_D = \max(0, n_{\text{plate}}-3)$ |

---

## 2. 传统 cFSM 对闭口及曲线截面的适用限制

必须严格区分**理论文献进展**与**CUFSM 5 / pyCUFSM 实际代码实现**两个层面：

### 2.1 理论层面的根本障碍

1. **零剪应变假设（$\gamma_{xy}=0$）与闭口扭转机理冲突**：单室或多室闭口截面在圣维南扭转下存在非零的 Bredt-Batho 闭环剪力流 $q_s = T / (2 A_e) \neq 0$，导致壁板中面剪应变 $\gamma_{xy} = q_s / (G t) \neq 0$。传统开截面 cFSM（Ádány & Schafer 2006/2008）基于 Vlasov 零剪应变假设由纵向位移 $v$ 积分求横向位移（`constr_xz_y.m`），在闭口单环上无法满足闭环位移协调条件 $\oint \mathrm{d}u = 0$，也无法产生闭口圣维南扭转刚度 $G J = 4 G A_e^2 / \oint \frac{\mathrm{d}s}{t}$。
2. **理论推广的复杂度**：Ádány & Schafer（2014a, 2014b）在 *Thin-Walled Structures* Vol. 84 中通过引入多自由度闭口翘曲与独立扭转/剪切基本模式，在理论上将 kcFSM 推广至任意闭口和分支截面（Generalized cFSM），但其主/次模态基构造需要专门的图论割环（cut-cell）、闭环协调方程与额外剪切空间分解，工程实现高度复杂，且仍未解决光滑圆弧截面的“折角主节点”歧义问题。
3. **曲线与大圆角截面的几何折角悖论**：传统 cFSM 的 `meta_elems` 将任何相邻两条带夹角非零的公共节点判定为**折角主节点（corner main node）**。当圆弧或大圆角（如 ST170 的 R40）由 $n_c$ 段直条带离散时，每个圆角产生 $n_c - 1$ 个“折角主节点”，导致畸变模态数 $n_D = n_{\text{main}} - 4$ 随网格加密线性发散，将本属局部壳/板弯曲的圆角变形错误拆分为大量虚假畸变模态，完全丧失网格收敛性。

### 2.2 上游参考源码（CUFSM 5 & pyCUFSM）的实际限制

源码逐行审计（详见 [formula-source-map.md](formula-source-map.md)）与实测探针 `E2` 证实：

1. **GUI 入口硬拒绝闭口截面**：`cufsm-git/interface/cfsm_cb.m` 第 415–417 行以 `if length(elem(:,1)) >= length(node(:,1))` 直接弹窗禁用 cFSM；`base_vectors.m` 第 7 行、`mode_constr.m` 第 8 行、`yDOFs.m` 第 9 行、`meta_elems.m` 第 8 行均显式声明 *“the cross-section must not be closed and must not contain closed parts”*。
2. **后台直接调用产生硬崩溃（实测探针 `E2`）**：在直角方管 `170×170×4`（16 节点、16 条带）上直接调用传统 cFSM：
   - `cutwp_prop2.m` 第 182–189 行进入闭口分支，返回 `xs = NaN, ys = NaN, Cw = NaN, wn = NaN`（标量 `NaN`）；
   - `base_properties.m` 未拦截闭口，静默返回 `nmno = 4, ncno = 4, nsno = 12, ndm = 0, nlm = 28`（**将闭口 4 边箱唯一的菱形剪切畸变模态错算为 `ndm = 0`**！）；
   - `base_column.m` 调用 `yDOFs.m` 第 46 行 `dy(i,4) = w(m_node(i,4))` 时，因 `w` 是标量 `NaN` 而 `m_node(i,4) > 1`，直接抛出 `MATLAB:badsubscript` 崩溃。
3. **无法绕过限制**：普通解后分类入口 `classify.m` 第 43 行同样调用 `base_column.m`，因此**后分类同样不能用于闭口截面**。
4. **pyCUFSM 同步核查**：`D:/00-Code/pyCUFSM/pycufsm/solve/cfsm.py` 仅移植了传统开截面 cFSM（且为 LGPL-3.0 许可），**完全不含 fcFSM 实现**，对闭口截面同样无效。

---

## 3. fcFSM 的力学基础、约束空间及模态分解方法

### 3.1 平板识别与圆角排除（`SecAnal_fcFSM.m`）

fcFSM 将横截面视为若干**平板壁（flat plates）**与（可选的）**圆角过渡区（`cornerStrips`）**的集合：

1. 排除所有属于 `cornerStrips` 的条带（`ndStrip(cornerStrips,:) = 0`）；
2. 对剩余条带，凡共享节点且方向余弦满足 $|\cos\alpha_1 \mp \cos\alpha_2| < 10^{-4}$ 且 $|\sin\alpha_1 \mp \sin\alpha_2| < 10^{-4}$ 的相邻条带合并为同一平板，经传递闭包聚类得到 $n_{\text{plate}}$ 块平板；
3. 第 $k$ 块平板的统一方向取其首条带单位矢量 $(\cos\alpha_k, \sin\alpha_k)$，截面积为 $A_k = \sum_{e \in \mathcal{P}_k} b_e t_e$。

### 3.2 力约束矩阵 $J_{GD}$ 与自平衡畸变力基 $J_D$

1. **GD 类力映射矩阵 $J_{GD}^{(1)} \in \mathbb{R}^{4n \times n_{\text{plate}}}$**（单纵向项）：
   在每块平板 $\mathcal{P}_k$ 上施加沿其横截面中线方向的均匀体力 $q_k$（量纲为力/体积，或等价的单位长度均布线荷载除以面积），按节点等分集中至条带两端点的 $U$（索引 $2i-1$）与 $W$（索引 $2n + 2i - 1$）自由度（$V$ 与 $R$ 方向不施力）：

   $$J_{GD}^{(1)}(2i-1,\,k) \mathrel{+}= \frac{1}{2} b_e t_e \cos\alpha_k, \qquad J_{GD}^{(1)}(2n+2i-1,\,k) \mathrel{+}= \frac{1}{2} b_e t_e \sin\alpha_k$$

   对单块平板所有节点力求和，其合力恰好等于 $A_k q_k (\cos\alpha_k, \sin\alpha_k)^T$。多纵向项 $p = |\mathcal{M}|$ 时，采用块对角扩张：

   $$J_{GD} = I_p \otimes J_{GD}^{(1)} \in \mathbb{R}^{4np \times (p\cdot n_{\text{plate}})}$$

2. **D 类自平衡面力基 $J_D^{(1)} \in \mathbb{R}^{n_{\text{plate}} \times d_0}$**：
   定义引起截面畸变（而非整体刚体受力）的面力 $q_D$ 为横截面平面内**自平衡**的平板均布力，满足三平衡方程 $F_x = 0, F_z = 0, T_O = 0$：

   $$E_{\text{eq}}\, q_D = \begin{bmatrix} \cos\alpha_1 & \cdots & \cos\alpha_{n_{\text{plate}}} \\ \sin\alpha_1 & \cdots & \sin\alpha_{n_{\text{plate}}} \\ x_{p_1}\sin\alpha_1 - z_{p_1}\cos\alpha_1 & \cdots & x_{p_{n_{\text{plate}}}}\sin\alpha_{n_{\text{plate}}} - z_{p_{n_{\text{plate}}}}\cos\alpha_{n_{\text{plate}}} \end{bmatrix} \operatorname{diag}(A_1,\dots,A_{n_{\text{plate}}})\, q_D = \mathbf{0}$$

   其中 $(x_{p_k}, z_{p_k})$ 为第 $k$ 块平板上任意一点（因沿平板移动 $s(\cos\alpha_k, \sin\alpha_k)$ 不改变力臂 $x\sin\alpha_k - z\cos\alpha_k$）。取 $J_D^{(1)} = \operatorname{null}(E_{\text{eq}})$，多纵向项扩张为 $J_D = I_p \otimes J_D^{(1)}$。

   - **闭口矩形/方形截面的关键推论**：当 $n_{\text{plate}} = 4$（上、下、左、右四块平板）时，$\operatorname{rank}(E_{\text{eq}}) = 3$，因此 **$\dim(J_D^{(1)}) = 4 - 3 = 1$**。该唯一自平衡面力模式为上下壁反号水平力偶与左右壁反号竖向力偶相互抵消（$M_h + M_v = 0$），物理上正是**闭口箱型截面的菱形剪切畸变（lozenging / racking distortion）**！

### 3.3 纳入边界与约束的 $K_B$-正交子空间构造（`stripmain_fcFSM.m` L375–387）

记约化自由空间刚度矩阵 $K_B = R^T K R \in \mathbb{R}^{n_{\text{free}} \times n_{\text{free}}}$（对称正定），并设 $J_{B,GD} = R^T J_{GD}$、$J_{B,D} = J_{B,GD} J_D$。三个位移约束子空间矩阵定义如下：

$$C_{B,L} = \operatorname{null}(J_{B,GD}^T), \qquad C_{B,GD} = K_B^{-1}\operatorname{orth}(J_{B,GD}), \qquad C_{B,D} = K_B^{-1}\operatorname{orth}(J_{B,D})$$

$$C_{GD,G} = \operatorname{null}\!\left(J_{B,D}^T\, C_{B,GD}\right), \qquad C_{B,G} = C_{B,GD}\, C_{GD,G}$$

还原至全空间：$C_L = R C_{B,L}$，$C_D = R C_{B,D}$，$C_G = R C_{B,G}$。

### 3.4 完备性与 $K_B$-正交性的严格证明

设 $K_B \succ 0$，记 $r_{GD} = \operatorname{rank}(J_{B,GD})$、$r_D = \operatorname{rank}(J_{B,D}) \le r_{GD}$：

1. **精确 $K_B$-正交性**：
   - $C_{B,L}^T K_B C_{B,D} = C_{B,L}^T \operatorname{orth}(J_{B,D}) = 0$（因 $\operatorname{range}(J_{B,D}) \subseteq \operatorname{range}(J_{B,GD})$ 且 $J_{B,GD}^T C_{B,L} = 0$）；
   - $C_{B,L}^T K_B C_{B,G} = C_{B,L}^T \operatorname{orth}(J_{B,GD}) C_{GD,G} = 0$；
   - $C_{B,D}^T K_B C_{B,G} = \operatorname{orth}(J_{B,D})^T C_{B,GD} C_{GD,G} = 0$（因 $J_{B,D}^T C_{B,GD} C_{GD,G} = 0$）。
2. **维数守恒与空间完备性**：
   $$\dim(C_{B,L}) = n_{\text{free}} - r_{GD}, \quad \dim(C_{B,D}) = r_D, \quad \dim(C_{B,G}) = r_{GD} - r_D$$
   $$\dim(C_{B,L}) + \dim(C_{B,D}) + \dim(C_{B,G}) = n_{\text{free}} \implies \mathbb{R}^{n_{\text{free}}} = \mathcal{S}_L \oplus_{K_B} \mathcal{S}_D \oplus_{K_B} \mathcal{S}_G$$
3. **应变能精确守恒（无“Other”子空间）**：
   任意自由空间位移 $\phi_f = \phi_{f,L} + \phi_{f,D} + \phi_{f,G}$ 满足精确 $K_B$-勾股定理：
   $$U_{\text{all}} = \frac{1}{2}\phi_f^T K_B \phi_f = U_L + U_D + U_G, \qquad U_X = \frac{1}{2}\phi_{f,X}^T K_B \phi_{f,X} \ge 0 \quad (X \in \{G, D, L\})$$
   因此 **fcFSM 中不存在传统 cFSM 意义下的 Other（O）模态空间**。薄膜剪切与横向伸长变形凡与平板均布力一致者自然包含在 $\mathcal{S}_G, \mathcal{S}_D$ 中，凡与平板均布力做功为零者自然包含在 $\mathcal{S}_L$ 中。`stripmain_fcFSM.m` 第 530 行第四列 `100 - (G% + D% + L%)` 仅为**数值计算闭合误差**（可带正负号），**严禁标注或解释为 Other 模态占比**。

### 3.5 更优数值等价形式：Cholesky 白化 $K$-正交投影（为后续 C# 移植提出）

原始 MATLAB `stripmain_fcFSM.m` 第 380–387、522 行先显式求 $n_{\text{free}} \times (n_{\text{free}} - r_{GD})$ 稠密零空间 $C_{B,L} = \operatorname{null}(J_{B,GD}^T)$（$O(n_{\text{free}}^3)$），再用列尺度悬殊的 $[C_L, C_D, C_G] \backslash \phi$ 反解坐标。在长构件（如 `E4` 中 $L = 30000\text{ mm}, \kappa(K_B) = 4.88\times 10^{11}$）上，MATLAB 反斜杠给出不物理的 `G = 100.000006%`、`err = -3.50×10⁻⁵%`。

利用对称正定 Cholesky 分解 $K_B = L_K L_K^T$（$\kappa(L_K) = \sqrt{\kappa(K_B)}$），定义白化变换 $\tilde{v} = L_K^T v$，则 $v^T K_B v = \|\tilde{v}\|_2^2$，三子空间化为**普通欧氏正交补**：

$$\tilde{J}_{GD} = L_K^{-1} J_{B,GD}, \qquad \tilde{J}_D = \tilde{J}_{GD} J_D$$
$$Q_D = \operatorname{orth}(\tilde{J}_D), \qquad Q_G = \operatorname{orth}\!\big((I - Q_D Q_D^T)\tilde{J}_{GD}\big)$$
$$\tilde{\phi}_D = Q_D(Q_D^T \tilde{\phi}_f), \qquad \tilde{\phi}_G = Q_G(Q_G^T \tilde{\phi}_f), \qquad \tilde{\phi}_L = \tilde{\phi}_f - \tilde{\phi}_D - \tilde{\phi}_G$$
$$p_X = \frac{\|\tilde{\phi}_X\|_2^2}{\|\tilde{\phi}_f\|_2^2} \times 100\% \quad (X \in \{G, D, L\})$$

该形式在**完全不构造巨型矩阵 $C_{B,L}$** 的前提下，将后分类复杂度由 $O(n_{\text{free}}^3)$ 降至一次 Cholesky 分解加 $O(n_{\text{free}} r_{GD}^2)$ 薄 SVD，并可按需回解物理分量 $\phi_{f,X} = L_K^{-T}\tilde{\phi}_X$ 用于三维分解可视化。在 `verify_cholesky_and_racking.m` 实测中（$L = 30000\text{ mm}$），能量闭合误差从 $-3.50\times 10^{-5}\%$ 降至 **$-7.11\times 10^{-14}\%$**（精度提升 9 个数量级），重构误差达 $2.04\times 10^{-24}$，速度提升 3.4–6.1 倍（大网格多纵向项下可达百倍级）。

---

## 4. 局部、畸变、整体及其他模态的识别方法

### 4.1 两类 fcFSM 输出的本质区分

必须严格区分 fcFSM 的两种不同输出，禁止混淆：

1. **普通 FSM 模态的 fcFSM 能量后分解（Modal Identification）**：输入为**普通无约束 FSM 特征解** $(\lambda, \phi)$，输出各模态的真实应变能占比 $(p_G, p_D, p_L)$、闭合误差 $\delta_E = 100\% - (p_G + p_D + p_L)$ 与位移重构残差 $r_{\text{rec}} = \|\phi - (\phi_G + \phi_D + \phi_L)\|_2 / \|\phi\|_2$。它**不改变普通 FSM 的临界荷载系数 $\lambda$**。
2. **受约束纯模态特征值求解（Modal Decomposition）**：分别在 $\mathcal{S}_L, \mathcal{S}_D, \mathcal{S}_G$ 内求解三个独立约束特征问题 $(C_X^T K C_X)\psi = \lambda_X (C_X^T K_g C_X)\psi$，得到 `curveL, curveD, curveG`。
   - **关键警示**：受约束曲线 $\lambda_L, \lambda_D, \lambda_G$ 始终满足瑞利商上界（$\lambda_X \ge \lambda_1$），**绝不能替代普通解的临界荷载，也不能把受约束曲线当作普通解的分类结果**。实测证实：在 ST170 纯弯（$L = 3000\text{ mm}$）下，受约束 $\lambda_G = 1857.93$ 是真实屈曲荷载 $\lambda_1 = 855.97$ 的 **2.17 倍**，而受约束 $\lambda_D$ 因 $C_D^T K_g C_D = 0$ 退化为无穷大（原始代码输出 $10^{12}\text{–}10^{17}$ 伪根）！

### 4.2 重根与近重根簇内的换基不变性（实测探针 `E1`）

当广义特征值问题存在重根或近重根簇 $\mathcal{E}_\lambda = \operatorname{span}\{u_1, \dots, u_d\}$（如双对称方管轴压下绕 $x, z$ 轴弯曲的二重整体屈曲，或 $L$/$G$ 分支交叉点）时，任意特征求解器返回的簇内特征向量在 $K$-正交旋转 $U \mapsto U Q$（$Q^T Q = I_d$）下不唯一。实测探针 `E1` 量化了两种截然不同的情形：

1. **同类对称重根簇**（ST170 轴压 $L = 6000\text{ mm}$，$\lambda_1 = 241.2509057, \lambda_2 = 241.2509062$，相对间距 $2.04\times 10^{-9}$）：对特征向量施以 $\theta \in \{0, \pi/6, \pi/4, \pi/3\}$ 旋转，`G%` 恒为 `99.982553%`，最大波动仅 **$8.07\times 10^{-8}\%$**（旋转不变）。
2. **异类交叉重根/近重根簇**（G 主导与 L 主导等能量模式在簇内旋转）：旋转角变化使 **`G%` 从 `75.82%` 剧烈摆动至 `18.96%`**，**`L%` 从 `24.18%` 摆动至 `81.04%`**！

**数学判据（簇不变谱检验）**：对任意 $d$ 维簇（$d \ge 2$），取 $K_B$-标准正交基 $U \in \mathbb{R}^{n_{\text{free}} \times d}$，对每类 $X \in \{G, D, L\}$ 构造 $d \times d$ 对称半正定能量投影矩阵 $M_X = U^T K_B P_X U$（在白化空间即为 $\tilde{U}^T Q_X Q_X^T \tilde{U}$）。其最小/最大特征值 $[\sigma_{\min}(M_X), \sigma_{\max}(M_X)]$ 给出簇内**任意旋转组合所能达到的 $p_X$ 精确下界与上界**，而 $\bar{p}_X = \frac{1}{d}\operatorname{tr}(M_X)$ 为严格旋转不变量。当 $\max_X (\sigma_{\max}(M_X) - \sigma_{\min}(M_X)) > \tau_{\text{cluster}}$（建议初拟 $\tau_{\text{cluster}} = 5\%$）时，单个特征向量的 $(p_G, p_D, p_L)$ **无数学唯一性**，必须强制标记为 `Unclassified`（原因：`ClusterBasisAmbiguous`）或输出簇级区间而非单一模态标签。

### 4.3 分类判定状态机与阈值依据（试验建议值，须工程负责人冻结）

依据 [06-validation.md](../../06-validation.md) 与 [AnalysisContracts.cs](../../../src/Animusphere.Cufsm/Contracts/AnalysisContracts.cs) 的状态语义，fcFSM 后分类应严格执行**数值质量门禁 → 簇不变性门禁 → 物理主导/混合判定**三级过滤：

| 门禁层级 | 检查量 | 建议试验阈值 | 不满足时的强制输出 |
|---|---|---|---|
| **1. 几何/基底门禁** | 有效平板数 $n_{\text{plate}}$、圆角标识完备性、角区周长占比 $\rho_c$ | 闭口圆角须显式标定 `CornerStripIds`；$\rho_c \le 45\%$（见 §5.2 实测） | `Unclassified`（注明几何/圆角超限） |
| **2. 数值质量门禁** | 正定性 $K_B \succ 0$、闭合误差 $|\delta_E|$、重构残差 $r_{\text{rec}}$、$K$-正交误差 | $|\delta_E| \le 10^{-3}\%$（白化路径目标 $10^{-8}\%$），$r_{\text{rec}} \le 10^{-6}$ | `Failed` / `Unclassified`（严禁将 $\delta_E$ 标为 Other） |
| **3. 簇不变性门禁** | 簇内 $\Delta_X = \sigma_{\max}(M_X) - \sigma_{\min}(M_X)$（$d \ge 2$） | $\max_X \Delta_X \le 5\%$ | `Unclassified`（`ClusterBasisAmbiguous`） |
| **4. 纵向截断门禁** | 非 S-S 或实长多纵向项离散收敛状态 | 未收敛或仅低阶项截断时禁止宣称最终主导模态 | `Unclassified`（`LongitudinalNotConverged`） |
| **5. 主导/混合标签** | 主导占比 $p_{\max} = \max(p_G, p_D, p_L)$、次主导占比 $p_{\text{2nd}}$ | $p_{\max} \ge 80\%$ 且 $p_{\text{2nd}} \le 15\%$ → `Classified`（纯 G/D/L）；否则 → **`Mixed`**（保留三元组占比） | 任何 `Mixed`/`Unclassified` 均禁止入规范 |

> **说明**：$80\% / 15\%$ 主导门槛与 $5\%$ 簇变差门槛目前均为**研究期试验阈值**，参考了冷弯型钢直接强度法（DSM）工程实践中对主导模式纯度的常规要求及本轮 ST170 纯弯 G+D 耦合占比分布（`G=53%–85%, D=14%–47%`），须在后续独立壳模型复核后由工程负责人正式审定冻结。

---

## 5. 矩形闭口截面及大圆角闭口截面的适用性

### 5.1 直角矩形/方形闭口截面（SHS / RHS，实测组 `B1`, `B2`）

对直角方管 `170×170×4`（`B1`）与直角矩形管 `100×200×4`（`B2`），4 块平板给出 $n_{\text{plate}} = 4$，单项空间维数恒为 $\dim(G)=3, \dim(D)=1, \dim(L)=4n-4$：

1. **轴压工况**：
   - 短波局部屈曲（$a = 50\text{–}600\text{ mm}$）：`L = 100.0000%`、`D = 0.0000%`、`G = 0.0000%`，完美分离；
   - 长波整体欧拉屈曲（$a = 3000\text{–}9000\text{ mm}$）：`G = 99.57%–99.996%`，几乎无误差；
   - 过渡波段（$a = 1500\text{ mm}$）：`G = 92.97%–94.80%`、`L = 5.20%–7.03%`，真实反映剪切/板弯微小参与。
2. **纯弯工况（关键物理发现！）**：
   - 短波受压翼缘局部屈曲（$a = 50\text{–}300\text{ mm}$）：`L = 99.30%–99.98%`，识别清晰；
   - **中长波弯扭屈曲（$a = 1500\text{–}9000\text{ mm}$）**：直角方管 `170×170×4` 首阶模态出现显著 **G+D 耦合**——$a=1500\text{ mm}$ 时 `G=53.14%, D=46.34%`；$a=3000\text{ mm}$ 时 `G=58.48%, D=41.33%`；$a=6000\text{ mm}$ 时 `G=72.14%, D=27.74%`；$a=9000\text{ mm}$ 时 `G=82.05%, D=17.88%`。矩形管 `100×200×4` 在 $a=600\text{–}9000\text{ mm}$ 同样呈现 `G=43.5%–88.7%, D=44.3%–11.2%`。
   - **物理验证**：这并非算法伪影，而是闭口箱梁绕强轴/对称轴纯弯时的真实**侧向-剪切畸变屈曲（lateral-distortional racking buckling）**——因闭口截面抗扭刚度 $GJ$ 极高，受压翼缘侧向失稳时受拉翼缘滞后，截面发生明显菱形错动畸变，同时释放大量能量使临界弯矩降至纯刚体侧向弯扭（受约束 `curveG`）的一半以下。

### 5.2 大圆角闭口截面的适用边界与 `cornerStrips` 决定性作用（实测探针 `E5`）

在 `170×170×4` mm 闭口方管上连续扫掠外圆角半径 $R \in \{0, 10, 20, 40, 60, 80\}\text{ mm}$（直段与圆角各 8 细分），量化揭示了两条根本规律：

| 外圆角 $R$ (mm) | 平直段宽 $b_f$ (mm) | 圆角周长占比 $\rho_c$ | 排除圆角（`cornerStrips`）：$a=170$ 轴压 | 排除圆角：$a=6000$ 轴压 | **不排除圆角（`[]`）**：$a=170$ 轴压 | **不排除圆角**：$a=6000$ 轴压 |
|---:|---:|---:|---|---|---|---|
| 0 | 170.0 | 0.00% | L=100.00% | G=99.972% | L=100.00% ($\dim D=1$) | G=99.972% |
| 10 | 150.0 | 7.72% | L=100.00% | G=99.974% | **D=61.92%**, L=38.08% ($\dim D=33$) | G=92.02%, D=7.97% |
| 20 | 130.0 | 17.84% | L=100.00% | G=99.976% | **D=68.77%**, L=31.23% ($\dim D=33$) | G=93.09%, D=6.91% |
| **40 (ST170)** | **90.0** | **39.84%** | **L=100.00%** | **G=99.982%** | **D=66.60%**, L=33.40% ($\dim D=33$) | G=95.21%, D=4.79% |
| 60 | 50.0 | 64.53% | **G=18.78%**, L=81.22% | G=99.989% | **D=78.77%**, L=20.05% | G=97.48%, D=2.52% |
| 80 | 10.0 | 92.44% | **G=44.40%**, L=55.60% | G=99.996% | **D=95.26%**, L=4.66% | G=99.68%, D=0.32% |

**关键结论**：

1. **必须显式传递 `cornerStrips`**：若将圆角条带留在平板识别中（`cornerStrips = []`），哪怕极小圆角（$R=10\text{ mm}$）也会使每段圆弧条带变成独立“平板”，$\dim(D)$ 暴涨至 $33$，将 $a=170\text{ mm}$ 纯局部屈曲严重误判为 `61.9%–68.8% D`，且占比随网格加密（`4×4→8×8→12×12`）持续漂移（`59.31% → 66.60% → 69.67%`），**完全丧失网格无关性**。
2. **纯圆管 / 极大型圆角（$\rho_c > 50\%\text{–}60\%$）的理论退化**：当 $R \ge 60\text{ mm}$（圆角周长占比 $\ge 64.5\%$）时，平直段缩窄至 $50\text{ mm}$ 以下，即便排除圆角，短波柱壳屈曲也出现显著的虚假 `G` 泄漏（$R=60$ 达 `18.78%`，$R=80$ 达 `44.40%`）；而对于完全无平直段的纯圆管（官方算例 `A4_CircularTube_D100X1`，`cornerStrips=[]`），$n_{\text{plate}}=32, \dim(D)=29$，导致 $a=100\text{–}500\text{ mm}$ 柱壳局部屈曲/椭圆化全部被归入 `D = 98.0%–99.95%`。**故 fcFSM 并不直接适用于纯圆管或圆角主导型（$\rho_c > 50\%$）闭口截面**，须单独研究连续壳/傅里叶周向谐波分解方案。

---

## 6. ST170×170 R40 大圆角方管的模态分类可行性

ST170×170 外 R40 mm（$t = 2.0\text{–}6.0\text{ mm}$）的几何参数为：平直段宽度 $90\text{ mm}$，圆角中线弧长占总周长的 **39.84%**（$t=4\text{ mm}$），恰好处于 `cornerStrips` 排除策略**仍然稳健有效**的临界安全窗口内（$\rho_c < 45\%$）。基于与 Animusphere `PresetSectionMeshGenerator.CreateStandardSt170` 完全同构的中线网格（试验组 `C1`、`C2`、`C3`、`D` 及 `verify_cholesky_and_racking.m`），给出分工况可行性评估：

### 6.1 可行性与优势（轴压、短波局部、长波整体、网格无关性）

1. **网格加密严格不变性（`C3`：`4×4` vs `8×8` vs `12×12`，排除圆角）**：
   - $a = 170\text{ mm}$（轴压局部）：三套网格下 `L%` 均为 **`100.0000%`**；
   - $a = 3000\text{ mm}$（轴压整体）：`G%` 分别为 `99.7262%`、`99.7196%`、`99.7184%`（变化 $< 0.01\%$）；
   - $a = 9000\text{ mm}$（轴压整体）：`G%` 分别为 `99.9965%`、`99.9965%`、`99.9964%`。
   证明虽然 40% 周长的 R40 圆角在 $J_{GD}$ 中不受力，但通过真实弹性刚度矩阵的柔度响应 $K_B^{-1} J_{B,GD}$，整体弯曲与短波局部模态的应变能分解高度稳健且网格无关。
2. **轴压全波段清晰分离（`C1_ST170_t4_cornersExcl_axial`）**：
   - $a = 50\text{–}600\text{ mm}$：`L = 100.00%`（纯局部板弯）；
   - $a = 1000\text{ mm}$：$\lambda_1 = 4255.71$，**`D = 99.90%, L = 0.10%`**（纯粹的闭口菱形剪切畸变，但临界应力高达 4256 MPa，远高于局部屈曲极小值 1201 MPa，在工程多半波实长中不会控制设计）；
   - $a = 2000\text{–}9000\text{ mm}$：`G = 98.61%–99.997%`（纯欧拉整体屈曲，二重对称簇内旋转不变，波动 $\le 8.1\times 10^{-8}\%$）。
3. **压弯组合（$r = 1.0$，`C1_ST170_t4_cornersExcl_comb`）**：
   - 短波（$a = 50\text{–}600\text{ mm}$）：`L = 95.6%–99.98%`；
   - 长波（$a = 2000\text{–}9000\text{ mm}$）：由于轴压占比主导，$\lambda_1$ 下降且模式转向整体压弯失稳，`G = 90.92%–99.98%`（仅 $a = 2000\text{ mm}$ 有 `D = 7.96%` 伴随）。

### 6.2 核心挑战、混合态与工程边界（纯弯及薄壁中长构件）

1. **纯弯中长波的真实 G+D 混合模态（`C1_bend`, `C3_t2/t6_bend`, `verify_cholesky_and_racking`）**：
   - 在 $M_x = +1\text{ kN}\cdot\text{m}$ 纯弯下，$t = 4\text{ mm}$、S-S $m=1$ 时：
     - $a = 50\text{–}600\text{ mm}$：`L = 95.2%–99.98%`（清晰的受压翼缘局部屈曲）；
     - $a = 1000\text{ mm}$：`L = 80.34%, G = 19.66%`（混合过渡）；
     - $a = 2000, 3000, 6000, 9000\text{ mm}$：**`G = 55.46% / 60.61% / 75.92% / 85.40%`** 与 **`D = 44.22% / 39.12% / 23.91% / 14.50%`**！
   - 厚度越薄，框式剪切畸变越显著（$a=3000\text{ mm}$ 时，$t=2\text{ mm}$：`G=52.98%, D=46.69%`；$t=4\text{ mm}$：`G=60.61%, D=39.12%`；$t=6\text{ mm}$：`G=69.38%, D=30.41%`）。
   - 位移场实测（`fc_cholesky_and_racking.json`）证实：$L=3000\text{ mm}$ 时受压顶板侧移 $U_{\text{top}} = +0.9976$、受拉底板 $U_{\text{bot}} = +0.6628$（比值 0.664），其中 D 分量恰好为 $U_{D,\text{top}} = +0.1282, U_{D,\text{bot}} = -0.1282, W_{D,\text{right}} = +0.1282, W_{D,\text{left}} = -0.1282$ 的精确闭口菱形错动。
   - **工程结论**：对 ST170 纯弯 $L = 3000\text{–}9000\text{ mm}$ 工况，fcFSM 能够**物理真实地揭示 G+D 侧向-畸变耦合占比**，但**绝不能强行赋予单一的“纯整体 G”或“纯畸变 D”标签**；按 §4.3 门槛，大部分此类工况应明确标记为 **`Mixed (G+D)`**，并保留三元组能量占比，供工程师审定而非自动代入规范公式。
2. **当前验收状态结论**：ST170×170 R40 的 fcFSM 模态分类在**研究与技术可行性层面可行（条件：必须显式排除 R40 圆角条带、采用 Cholesky 白化 $K$-正交投影、执行簇不变性检验、允许 `Mixed (G+D)` 状态）**，但**尚未完成独立三维壳有限元模型（如 Abaqus/ANSYS/开源壳单元）交叉验证及全量 969 工况验证**，因此当前生产状态必须维持**“未分类（Unclassified）”**且 **`IsEligibleForDesignCodeInput = false`**。

---

## 7. S-S、C-C、S-C 三种端部边界条件的适用范围

### 7.1 数学机制与纵向耦合分析

fcFSM 对三种端部边界条件的处理完全通过刚度矩阵 $K_B = R^T K R$ 实现，力约束矩阵采用块对角构造 $J_{GD} = I_p \otimes J_{GD}^{(1)}$、$J_D = I_p \otimes J_D^{(1)}$：

- **S-S（简支-简支）**：$Y_m(\xi) = \sin(m\pi\xi)$。无耦合弹簧/约束时，$K$ 按纵向项 $m$ 严格块对角解耦，故 $C_{B,L}, C_{B,D}, C_{B,G}$ 也按 $m$ 严格解耦；单项（$m=1$）与多项（如 $m=1\text{:}6$）在各自独立谐波上的能量分解完全一致（实测 `D_ST170_t4_SS_axial_m1_6` 与 `C3_ST170_t4_mesh4x4_excl` 在 $L=3000, 9000\text{ mm}$ 精确吻合至 6 位有效数字）。
- **C-C（固支-固支）与 S-C（简支-固支）**：$Y_m(\xi) = \sin(m\pi\xi)\sin(\pi\xi)$（C-C）与 $\sin((m+1)\pi\xi) + \frac{m+1}{m}\sin(m\pi\xi)$（S-C），不同纵向项 $m_1 \neq m_2$ 在 $K_B$ 中非零耦合。
  - **关键优势**：由于 $C_{B,GD} = K_B^{-1}\operatorname{orth}(J_{B,GD})$ 对完整耦合刚度矩阵 $K_B$ 求逆，生成的 G、D 基向量**自动携带正确的跨项纵向耦合分量**，且在 C-C、S-C 下严格保持 $\dim(G) = 3p, \dim(D) = (n_{\text{plate}}-3)p, \dim(L) = n_{\text{free}} - n_{\text{plate}}p$ 与精确 $K_B$-正交性（实测组 `D` 中，ST170 $m=1\text{:}6$ 及 $m=1\text{:}10$ 下，S-S/C-C/S-C 的归一化 $K_B$-正交误差均 $< 10^{-9}$，闭合误差 $|\delta_E| \le 1.87\times 10^{-7}\%$）。
  - 平衡条件物理意义：$J_D = I_p \otimes J_D^{(1)}$ 保证每个纵向基函数分量 $q_{k,m}$ 均自平衡，从而叠加后的沿梁分布力 $q_k(y) = \sum_m q_{k,m} Y_m(y)$ 在**任意截面 $y \in [0,L]$ 处严格满足平面内自平衡**。

### 7.2 实测行为与适用边界（试验组 `A3`, `D`）

| 端部边界 | 理论适用性 | 实测 ST170 ($t=4, m=1\text{:}6$) 表现 | 关键限制与风险 |
|---|---|---|---|
| **S-S** | 完全适用（单/多项严格解耦） | 轴压 $3000/6000/9000\text{ mm}$：`G = 99.73% / 99.98% / 99.997%`；纯弯 $3000\text{ mm}$：`L = 99.99%`（因 $m=6$ 捕捉到短波局部模态 $\lambda=403.90$！），$6000/9000\text{ mm}$：`G=76.1%/85.5%, D=23.8%/14.4%` | 1. 项集不足会漏掉短波局部模态；2. 须先对普通解通过谱认证（注意 P2 中 96 阶闭口纯弯普通解尚未认证） |
| **C-C** | 完全适用（通过耦合 $K_B$ 自动处理） | 轴压 $3000\text{ mm}$：$m=1\text{:}6$ 为 `L=100%`（$\lambda=1504.8$），$6000/9000\text{ mm}$ 为 `G=99.79%/99.96%`；纯弯 $3000\text{ mm}$：`L=99.81%`，纯弯 $6000/9000\text{ mm}$：`G=59.0%/67.7%, D=40.7%/32.0%` | **纵向项截断致分类反转（反例）**：$L=3000\text{ mm}$ 轴压在 $m=1\text{:}3$ 下错得 $\lambda_1=3549.5$（**`G=96.57%`**），在 $m=1\text{:}6$ 翻转为 `L=100%`（1504.8），$m=1\text{:}10$ 仍降至 1293.8（尚需 $m \ge 20\text{–}30$ 方能收敛至 ~1201 MPa 局部极小值）！ |
| **S-C** | 完全适用（通过耦合 $K_B$ 自动处理） | 轴压 $3000\text{ mm}$：`L=100%`（$m=1\text{:}6 \to 1454.5$，$m=1\text{:}10 \to 1285.5$），$6000/9000\text{ mm}$：`G=99.93%/99.99%`；纯弯 $3000\text{ mm}$：`L=99.82%`，纯弯 $6000/9000\text{ mm}$：`G=66.0%/76.6%, D=33.8%/23.2%` | 1. 同 C-C，存在严重低阶项截断风险；2. `cond_C_raw` 显著高于 S-S/C-C（`m=1:10` 达 $5.15\times 10^6$），更应采用 Cholesky 白化投影；3. 须遵守 `ξ=0(S), ξ=1(C)` 规范方向（反向显示 C-S 时同步镜像） |
| **C-F / C-G** | 理论框架兼容（$K_B$ 纳入） | **未测试（NotRun）**，超出 Animusphere v1 首版三端部范围 | 暂列 `NotSupported` / `Blocked` |

**重要工程规律**：在 $L = 3000\text{–}9000\text{ mm}$ 实长构件上，ST170 的局部屈曲半波长约 $100\text{–}170\text{ mm}$，对应 C-C/S-C 需高达 $m \approx L / a_{\text{loc}} \approx 18\text{–}90$ 阶纵向项才能收敛短波局部屈曲！因此**严禁在未完成纵向项收敛检查的截断模型上发布“整体/局部主导”的分类结论**。

---

## 8. fcFSM 与现有 Animusphere 数据契约、矩阵组装及模态重建模块之间的关系

对照 `src/Animusphere.Cufsm/` 现有 v1.0.0 源码（基线 `725b1e3`），逐模块梳理对接关系与契约缺口：

### 8.1 已高度就绪的复用接口

1. **几何与圆角分组模块（`Geometry/`、`Contracts/GeometryContracts.cs`）**：
   - `SectionMesh` 已原生携带 `CornerStripIds`、`SectionStrip.RegionKind == SectionRegionKind.Corner`、`SectionTopologyKind`（含 `ClosedSingleLoop`）及 `ExternalNodeIdToIndex` / `ExternalStripIdToIndex` 双向映射；
   - `SectionMeshGrouping.FromMesh(mesh)` 已提供确定性的 `StraightGroups`、`CornerGroups`、`TotalStraightLengthMm`、`TotalCornerChordLengthMm`，可直接计算圆角周长占比 $\rho_c$ 并向 fcFSM 提供 `cornerStrips` 排除集；
   - `RoundedCornerSquareTubeParameters.CreateStandardSt170` 已以 CCW 封闭单环生成精确平直段与圆角分段标签。
2. **自由度映射与稀疏项（`Engineering/DofMap.cs`）**：
   - `DofMap` 严格对齐 CUFSM 块排列 `[U0,V0,...,Un-1,Vn-1, W0,R0,...,Wn-1,Rn-1]`，且支持**任意非连续外部节点 ID** 和**稀疏有序纵向项集合**（如 `[1, 3, 5]`）。未来 C# 版 `SecAnal` 必须通过 `DofMap.GetIndexBySlot(slotIndex, nodeIndex, DofKind.U / DofKind.W)` 定位行号，消除原 MATLAB 假设 `node(:,1) == 1..nNd` 的隐患。
3. **单元矩阵、组装与约化模块（任务 J 范围：`Elements/`、`Assembly/`）**：
   - fcFSM 后分类**不要求任何新的单元矩阵公式**，直接消费任务 J 生成的约化自由空间刚度矩阵 $K_{ff}$（即 $K_B = R^T K R$）以及约束矩阵 $R$（在 v1 无主从约束时即为节点自由度掩码投影矩阵）；
   - **关键耦合点**：任务 J 与任务 K（`Analysis/`）编排层在完成普通 FSM 广义特征求解后，可将 $K_{ff}$ 的 Cholesky 因子 $L_K$（若 G2/N2 路线或验证阶段已分解）或 $K_{ff}$ 只读视图直接提供给独立的 `ModeClassification` 模块，避免重复组装。
4. **三维模态重建模块（`Reconstruction/ModeShapeSampler.cs`）**：
   - `ModeShapeSampler.SampleMode` 输入为 `SectionMesh`、`BucklingMode.RawEigenvector`（长度 $4np$，按 `DofMap` 排列）、`EndConditionKind` 与 `LengthParameterKind`；
   - fcFSM 后分类还原的全空间分量向量 $\phi_G, \phi_D, \phi_L \in \mathbb{R}^{4np}$ 与原始振型 $\phi$ 具有**完全相同的 `DofMap` 布局**，因此可直接复用 `ModeShapeSampler` 生成 G/D/L 分量三维变形网格与横截面切片，零改动支持后续三维可视化对照。
5. **分类契约预留（`Contracts/AnalysisContracts.cs` L296–436）**：
   - `ModeClassificationMethod.ForceBasedFcFsm = 2` 已预留；
   - `ModeClassificationResult` 已明确区分 `OtherOrEnergyDeviationContribution`、`ResidualMeaningNote`、`BasisDescription`、`UnclassifiedReason`，且硬编码 `IsEligibleForDesignCodeInput = false`（L420–421 强制禁止在 v1 仅凭分类放行规范输入）。

### 8.2 识别出的 v1.0.0 契约缺口（后续需向任务 B 提交变更评审，本任务不修改契约）

| 缺口项 | 当前 v1.0.0 现状 | 后续移植 fcFSM 时的建议扩展（须任务 B 审核） |
|---|---|---|
| **分类诊断明细** | `ModeClassificationResult` 仅有 G/D/L/偏差四数与文本说明 | 增补可选只读诊断记录：`PlateCount`、`CornerPerimeterFraction`、`SubspaceDims(L,D,G)`、`BasisOrthogonalityError`、`ReconstructionRelativeError`、`ConditionNumberKB`、`ClusterBasisSpread` |
| **簇级不变区间** | 仅有单模态占比与 `BucklingMode.ClusterId` | 对 $d \ge 2$ 重根簇记录 `[MinShare, MaxShare]` 与簇均值，防止单个旋转基向量误导 |
| **受约束模态曲线** | `AnalysisResult` 仅承载普通 FSM 模态 | 若未来开放受约束纯 G/D/L 曲线（`curveL/D/G`），须作为独立 `ConstrainedModalCurves` 工况结果存储，严禁混入普通 `AnalysisResult.Points` |
| **弹簧与主从约束** | `AnalysisInput` 仅有 `NodeDofFlags`（节点固支），尚无 `Springs` 与主从方程 `Constraints` | 如需对标官方算例 `A5` 或弹性地基/拉条弹簧，需在 v1.1+ 契约中规范引入 |
| **多平板/非平面几何校验** | `SectionMesh` 仅校验拓扑与零长条带 | 分类前增加平板共线容差、圆角占比与非退化检查（$n_{\text{plate}} = 0$ 或 $n_{\text{plate}} \le 3 \Rightarrow \dim(D) = 0$ 安全分支） |

---

## 9. 后续移植至 C# 的技术路线、算法依赖、开发任务及独立验证方案

### 9.1 C# 核心算法路线（纯后分类优先，受约束曲线延后）

推荐采用**分两阶段、基于 Cholesky 白化的纯后分类优先路线**（不急于实现受约束 `curveL/D/G` 求解，以免在闭口纯弯上触发 $C_D^T K_g C_D = 0$ 伪根和 2 倍高估误用）：

1. **阶段 1（截面力基构造器 `FcFsmSectionForceBuilder`）**：
   - 输入：`SectionMesh`、`SectionMeshGrouping`、`DofMap`、共线容差（默认 `1e-4`）；
   - 处理逻辑：按 `SectionStrip.RegionKind == SectionRegionKind.Corner` 自动排除圆角条带（支持自定义覆盖）；使用并查集（Union-Find）将相邻且平行/反平行的非圆角条带聚为平板；按 `DofMap` 映射到精确行号组装稀疏/紧凑 $J_{GD}^{(1)}$；对 $3 \times n_{\text{plate}}$ 平衡矩阵 $E_{\text{eq}}$ 做 SVD 提取精确零空间 $J_D^{(1)}$（当 $n_{\text{plate}} \le 3$ 时安全返回空列矩阵 $\dim D = 0$）；
   - 校验：输出 `PlateCount`、`CornerPerimeterFraction`、零板告警（如纯圆管或全圆角）。
2. **阶段 2（Cholesky 白化 $K$-正交分类器 `FcFsmModeClassifier`）**：
   - 输入：已通过普通 FSM 谱认证的 $(K_{ff}, R, \text{Modes}, \text{Clusters})$ 与阶段 1 的 $(J_{GD}^{(1)}, J_D^{(1)})$；
   - 算法步骤：
     1. 对对称化 $K_B = \frac{1}{2}(K_{ff} + K_{ff}^T)$ 执行 Cholesky 分解 $K_B = L_K L_K^T$（失败则立即返回 `Failed` 诊断，不强算）；
     2. 仅对 $r_{\text{raw}} = p \cdot n_{\text{plate}}$ 列右端项前代求解 $\tilde{J}_{GD} = L_K^{-1} (R^T J_{GD})$（利用 $J_{GD}$ 稀疏结构，避免显式生成稠密大矩阵；当 $K_B$ 块对角如 S-S 时可按项槽位并行分块求解！）；
     3. 构造 $\tilde{J}_D = \tilde{J}_{GD} J_D$，用数值截断阈值（如 $\sigma_{\max} \cdot \max(m,n)\cdot\epsilon_{\text{mach}}$）的薄 SVD 提取正交基 $Q_D = \operatorname{orth}(\tilde{J}_D)$；
     4. 计算正交余量 $\tilde{J}_{G,\text{rem}} = \tilde{J}_{GD} - Q_D (Q_D^T \tilde{J}_{GD})$，再用薄 SVD（加一次再正交化以消除舍入漂移）提取 $Q_G = \operatorname{orth}(\tilde{J}_{G,\text{rem}})$；
     5. 对每个已认证特征向量 $\phi_f$ 计算 $\tilde{\phi} = L_K^T \phi_f$、$E_{\text{all}} = \|\tilde{\phi}\|_2^2$、$E_D = \|Q_D^T \tilde{\phi}\|_2^2$、$E_G = \|Q_G^T \tilde{\phi}\|_2^2$、$\tilde{\phi}_L = \tilde{\phi} - Q_D(Q_D^T\tilde{\phi}) - Q_G(Q_G^T\tilde{\phi})$、$E_L = \|\tilde{\phi}_L\|_2^2$；
     6. 独立校验闭合误差 $\delta_E = 100\% - (p_G + p_D + p_L)$、正交性 $\|Q_D^T Q_G\|_F$ 与可选物理分量回解 $\phi_{f,X} = L_K^{-T}\tilde{\phi}_X$；
     7. 对 `ClusterId` 相同且维数 $d \ge 2$ 的重根簇，计算 $M_G, M_D, M_L \in \mathbb{R}^{d\times d}$ 的极值特征值 $[\sigma_{\min}, \sigma_{\max}]$，执行 §4.3 状态机判定。
3. **阶段 3（可选扩展：受约束纯模态求解）**：仅在明确工程需求且完成奇异 $C_D^T K_g C_D$ 与复根/未排序修复后，才复用 G2/N2 获批广义特征值后端（严禁使用无过滤的 `eigs(..., 'SM')`）实现受约束求解，且与普通解严格分表存储。

### 9.2 算法依赖与商用许可合规

- **首选零新增原生依赖方案（复用 G2 获批后端或现有 MIT 库）**：
  - 稠密/分块 Cholesky（`DPOTRF`）、三角求解（`DTRSM`）与薄 SVD（`DGESDD` / `DGESVD`）在规模 $n_{\text{free}} \le 2000$ 时，**既可复用 G2 最终获批的 BSD 许可原生 LAPACK/OpenBLAS 封装，也可在中小规模下直接使用现有已批准的 MIT 许可 `MathNet.Numerics 5.0.0`**（无额外许可审查风险）；
  - 当 $n_{\text{free}} > 3000$（如 ST170 高阶多纵向项 C-C/S-C 耦合矩阵）时，建议结合稀疏/带状 Cholesky 或直接复用 G2 获批的原生 BLAS/LAPACK，单次分类耗时可控制在数十毫秒内，远低于广义特征值求解本身；
  - **严禁引入 LGPL-3.0 的 `pyCUFSM` 代码或未审定的 GPL/专有库**；保留 `cufsm-git`（MIT）版权与许可声明于 `reference/licenses/CUFSM-MIT.txt`。

### 9.3 后续开发任务拆分（建议挂接在 K 与 N2 之后，不阻塞首版普通 FSM）

| 建议任务 | 前置依赖 | 范围与交付 |
|---|---|---|
| **FC-B（契约审定）** | B 审核、FC 报告审定 | 审定 `ModeClassificationResult` 诊断扩展字段与簇级区间结构（不破坏 v1.0.0 兼容） |
| **FC-1（核心分类实现）** | J、K、G2/N2 普通解验收通过、FC-B | 在 `Animusphere.Cufsm/Classification/` 实现 `FcFsmSectionForceBuilder` 与 Cholesky 白化 `FcFsmModeClassifier`（仅后分类，不含规范放行） |
| **FC-2（独立对标与壳模型复核）** | FC-1、独立复核者（非实现者） | 对标冻结 MATLAB fcFSM 基准 + **独立三维壳有限元模型**验证 ST170（S-S/C-C/S-C、轴压/纯弯/压弯），冻结工程阈值并决定 ST170 是否解除“未分类” |
| **FC-3（桌面展示与导出接线）** | FC-2 签署通过 | 在桌面 UI、项目包与 Excel 中展示 G/D/L 占比、闭合误差、`Mixed`/`Unclassified` 状态及三维分量分解预览 |

### 9.4 独立验证方案（不得以实现者自测或单一 MATLAB 输出代替独立验证）

1. **L1 · 数学与代数不变性测试（无外部软件依赖）**：
   - 节点/条带乱序与非连续 ID 置换不变性；截面刚体平移/旋转不变性；参考荷载幅值缩放不变性；
   - $K_B$-正交性误差 $\le 10^{-10}$、能量闭合误差 $|\delta_E| \le 10^{-8}\%$、重构残差 $\le 10^{-10}$；
   - 退化例安全覆盖：$n_{\text{plate}} = 3$（三角闭口管，$\dim D = 0$）、纯圆管（$\rho_c = 100\%$ 强制 `Unclassified`）、重根同类/异类簇旋转测试、非正定 $K_B$ 拒绝测试。
2. **L2 · 同网格 MATLAB fcFSM 交叉对标**：
   - 覆盖官方开口（`C_120X80X15X1`、圆角槽钢、`S-C` 多项、含节点约束）、直角箱 `170×170×4` & `100×200×4`、ST170×170 R40（$t=2,4,6\text{ mm}$，S-S/C-C/S-C，轴压/纯弯/压弯）；
   - 目标容差：孤立稳定模态的 $(p_G, p_D, p_L)$ 相对 MATLAB 误差 $\le 0.01\%$（绝对百分点差），且在病态长构件上以高精度/Cholesky 方案作为参考证书。
3. **L3 · 独立三维壳有限元模型复核（ST170 解除“未分类”的必要条件）**：
   - 选取 ST170 代表厚度（$t = 2, 4, 6\text{ mm}$）、代表长度（$L = 3000, 6000, 9000\text{ mm}$）、三种端部（S-S/C-C/S-C）及三类荷载（轴压、纯弯、压弯），使用独立壳单元有限元软件建立同中线/实体壳模型；
   - 逐项核对临界荷载系数、三维变形形态（特别是纯弯下 G+D 侧向-菱形错动模态的顶底翼缘侧移比 $U_{\text{bot}}/U_{\text{top}}$ 及截面对角线长度变化量），确认 fcFSM 给出的主导/混合分类与真实三维壳体屈曲形态一致。
4. **L4 · 规范对接人工工程审定**：
   - 即使 L1–L3 全部通过，**将 fcFSM 分类结果对接至任何冷弯/钢结构规范（如 AISI S100 DSM、GB 50018、EN 1993-1-3）的临界荷载输入前，仍须完成专项工程审定**——尤其针对闭口方管纯弯 `Mixed (G+D)` 模态在现行规范中是否应按整体弯扭、畸变抑或专门耦合折减曲线验算。

---

## 10. 文献、源码与许可核查记录

| 编号 | 文献 / 源码来源 | 已核实出版信息 / 版本提交 | 许可 / 用途说明 |
|---|---|---|---|
| [1] | Ádány, S., & Schafer, B. W. (2006a). *Buckling mode decomposition of single-branched open cross-section members via finite strip method: Derivation*. | *Thin-Walled Structures*, 44(5), 563–584 | 传统开截面 kcFSM 理论推导基准 |
| [2] | Ádány, S., & Schafer, B. W. (2006b). *Buckling mode decomposition of single-branched open cross-section members via finite strip method: Application and examples*. | *Thin-Walled Structures*, 44(5), 585–600 | 传统开截面 kcFSM 算例 |
| [3] | Ádány, S., & Schafer, B. W. (2008). *A full modal decomposition of thin-walled, single-branched open cross-section members via the constrained finite strip method*. | *Journal of Constructional Steel Research*, 64(1), 12–29 | ST/O 空间与完备基分解 |
| [4] | Li, Z., & Schafer, B. W. (2010 / 2013). *Buckling Analysis of Cold-formed Steel Members with General Boundary Conditions Using CUFSM...* / *Constrained Finite Strip Method for Thin-Walled Members with General End Boundary Conditions*. | 20th ISCCFSS (2010) / SSRC 2010 / *J. Eng. Mech.* (2013)（页码未离线核查，不编造） | 一般端部边界（S-S/C-C/S-C）FSM 与 cFSM |
| [5] | Ádány, S., & Schafer, B. W. (2014a, 2014b). *Generalized constrained finite strip method for thin-walled members with arbitrary cross-section: Primary modes / Secondary modes, orthogonality, examples*. | *Thin-Walled Structures*, Vol. 84, pp. 150–169 (`10.1016/j.tws.2014.06.001`) & pp. 123–133 (`10.1016/j.tws.2014.06.002`) | 广义闭口/分支 kcFSM 理论（未实现于 CUFSM 5） |
| [6] | Jin, S., Gan, D., Chen, H., Cheng, R., & Zhou, X. (2018). *A force-based method for identifying the deformation modes of thin-walled members*. | *Thin-Walled Structures*, Vol. 130, pp. 301–314 | 基于力的模态识别早期力学基础 |
| [7] | Jin, S., Li, Z., Tang, Q., & Huang, H. (2021a). *A combined force/displacement-based constrained finite strip method for modal stability analysis of thin-walled members*. | *Thin-Walled Structures*, Vol. 159, 107322 | 力-位移混合 cFSM（fFSM） |
| [8] | Jin, S., Li, Z., Gao, T., & Cheng, R. (2021b). *Constrained shell finite element method of modal buckling analysis for thin-walled members with curved cross-sections*. | *Engineering Structures*, Vol. 241, 112419 | 曲线截面壳单元力约束分解 |
| [9] | Jin, S., Ádány, S., & Schafer, B. W. (2024). *Constrained Finite Strip Method: Kinematic- and Force-Based Approaches*. | SSRC Annual Stability Conference 2024（`Jin_et_al_SSRC_2024.pdf`，页码未离线核查） | kcFSM 与 fcFSM 系统对比 |
| [10] | Jin, S., Ádány, S., Li, Z., & Schafer, B. W. (2025). *From kinematics to forces: A novel constrained finite strip method for thin-walled member modal analysis*. | *Journal of Constructional Steel Research* (2025)（卷期页码未离线核查，不编造） | 纯力约束 fcFSM 对应期刊主论文 |
| [11] | MATLAB CUFSM 5 (`cufsm-git`) | Commit `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`stripmain_fcFSM.m` 标注日期 2024-02-08 / 2024-06-07 / 2026-03-31；`SecAnal_fcFSM.m` 2024-02-11） | **MIT 许可**（只读研究，MATLAB 本体不随产品分发） |
| [12] | pyCUFSM (`pyCUFSM`) | Commit `7e5a25aedff60ea23d76cd64f3d82bede43131fe` | **LGPL-3.0 许可**（仅只读核查，确认无 fcFSM 实现，严禁未经审查移植） |
