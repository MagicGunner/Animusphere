# 任务 FC · 数学公式与原始源码逐行映射表

- **锁定上游基线**：
  - `cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（MIT 许可，只读）
  - `pyCUFSM` @ `7e5a25aedff60ea23d76cd64f3d82bede43131fe`（LGPL-3.0 许可，只读；已核查全库仅含传统 `pycufsm/solve/cfsm.py`，无 `fcFSM`）
- **关键上游文件 SHA-256（实测于 2026-12-06）**：
  - `analysis/fcFSM/stripmain_fcFSM.m`：`c1299b1b133e3a6f73b3590807b1a027abec06d3b29dbf03f02bf97004c698e8`
  - `analysis/fcFSM/SecAnal_fcFSM.m`：`62a2ca5190c2230514113f8430cefd359950572230e8f7d5c3220455f7eb5b4b`
  - `analysis/cFSM/base_column.m`：`ca515f87660abd8845676e3c59fe09f2fbceb8b0cd666c0802d20a2b469c24b5`
  - `analysis/cFSM/classify.m`：`320f4a9d8f1422cebc0e88aaa6e522b87a2f51b7f896ab1608c33139761b31d2`
  - `analysis/cFSM/mode_class.m`：`8816cd29830d4a7461a4885874a4d675d1bdd4382c090485e520a29a09030d80`

---

## 1. fcFSM 核心公式与 `SecAnal_fcFSM.m` / `stripmain_fcFSM.m` 逐行映射

| 编号 | 数学对象与公式 | 原始源码位置（文件与行号） | 关键实现细节与边界说明 |
|---|---|---|---|
| **F1** | 条带宽度与方向余弦：$b_e = \sqrt{(x_j-x_i)^2 + (z_j-z_i)^2}$，$\cos\alpha_e = \frac{x_j-x_i}{b_e}$，$\sin\alpha_e = \frac{z_j-z_i}{b_e}$ | `analysis/fcFSM/SecAnal_fcFSM.m` L28–34 | 刻意避免反三角函数以防 $\pm\pi$ 跳变误差；**隐含假设 `elem(:,2:3)` 直接为 `node` 行号 `1..nNd`** |
| **F2** | 圆角条带排除与共线平板聚类：相邻共享节点条带若满足 $\|\cos\alpha_1 \mp \cos\alpha_2\|<10^{-4}$ 且 $\|\sin\alpha_1 \mp \sin\alpha_2\|<10^{-4}$，经传递闭包归入同一平板 $\mathcal{P}_k$ | `SecAnal_fcFSM.m` L54–90 | L54 `ndStrip(cornerStrips,:)=0` 与 L76 `ismember(iStrip,cornerStrips)` 排除圆角条带；平板方向 $(\cos\alpha_k,\sin\alpha_k)$ 取该平板首条带方向（L101–102），支持平板内反向编号条带；平板截面积 $A_k = \sum_{e\in\mathcal{P}_k} b_e t_e$（L104） |
| **F3** | 单纵向项 GD 等效力映射矩阵 $J_{GD}^{(1)} \in \mathbb{R}^{4n \times n_{\text{plate}}}$：每条带按 $b_e t_e / 2$ 等分至两端点 $U$（行 $2i-1$）与 $W$（行 $2n+2i-1$）自由度，$V, R$ 行为零 | `SecAnal_fcFSM.m` L114–128 | 自由度顺序严格对齐 CUFSM `[u1 v1 ... un vn w1 r1 ... wn rn]`；与 Animusphere `DofMap` 一致，但原代码未通过外部节点 ID 映射表索引 |
| **F4** | 单纵向项 L 约束矩阵：$C_L^{(1)} = \operatorname{null}\!\big((J_{GD}^{(1)})^T\big)$ | `SecAnal_fcFSM.m` L136 | 注意：在 `stripmain_fcFSM.m` L349/353/357 中被注释掉，实际改在自由空间由 `C_B_L = null(J_B_GD')` 重算（L380），以兼容节点边界约束 `R` |
| **F5** | 单纵向项自平衡畸变面力基 $J_D^{(1)} = \operatorname{null}(E_{\text{eq}})$，其中 $E_{\text{eq}} = \begin{bmatrix} \cos\alpha_k \\ \sin\alpha_k \\ x_{p_k}\sin\alpha_k - z_{p_k}\cos\alpha_k \end{bmatrix}_{k=1}^{n_{\text{plate}}} \operatorname{diag}(A)$ | `SecAnal_fcFSM.m` L144 | 强制 $F_x=0, F_z=0, T_O=0$。对 $n_{\text{plate}}=4$ 矩形/方形闭口截面，$\operatorname{rank}(E_{\text{eq}})=3 \Rightarrow \dim(J_D^{(1)})=1$（唯一菱形剪切畸变）；对 $n_{\text{plate}}\le 3$（如三角管、角钢），$\dim(J_D^{(1)})=0$ |
| **F6** | 入口隔离：默认 `cornerStrips = []` 并强制关闭传统 cFSM（`cFSM_analysis = 0`） | `analysis/fcFSM/stripmain_fcFSM.m` L119–134 | `SecAnal_fcFSM` 在长度循环之前调用一次，仅依赖截面几何与圆角集合 |
| **F7** | 多纵向项块对角扩张：$J_{GD} = I_p \otimes J_{GD}^{(1)}$，$J_D = I_p \otimes J_D^{(1)}$ | `stripmain_fcFSM.m` L346–360 | 稠密 `zeros(...)` 块对角拼接，未利用稀疏结构；保证每个纵向项分量在任意截面上满足平衡 |
| **F8** | 纳入边界/约束与弹性刚度的三子空间构造：$K_B = R^T K R$，$J_{B,GD} = R^T J_{GD}$，$J_{B,D} = J_{B,GD} J_D$，$C_{B,L} = \operatorname{null}(J_{B,GD}^T)$，$C_{B,GD} = K_B^{-1}\operatorname{orth}(J_{B,GD})$，$C_{B,D} = K_B^{-1}\operatorname{orth}(J_{B,D})$，$C_{GD,G} = \operatorname{null}(J_{B,D}^T C_{B,GD})$，$C_D = R C_{B,D}$，$C_G = R C_{B,GD} C_{GD,G}$，$C_L = R C_{B,L}$ | `stripmain_fcFSM.m` L375–387 | 构造精确 $K_B$-正交且维数之和等于 $n_{\text{free}}$ 的完备直和 $\mathcal{S}_L \oplus_{K_B} \mathcal{S}_D \oplus_{K_B} \mathcal{S}_G$；同时注释保留了不计支承约束的简化版本（L365–368） |
| **F9** | 受约束纯模态特征值求解（L/D/G 分别求解）：$(C_X^T K C_X)\psi = \lambda_X (C_X^T K_g C_X)\psi$ | `stripmain_fcFSM.m` L394–427 | 直接调用 `eigs(..., 'SM')`，**缺少对称化、缺少复数虚部过滤、缺少升序排序、缺少 `dim=0` / 奇异 $C_X^T K_g C_X$ 保护**（见 §3 缺陷清单） |
| **F10** | 普通无约束 FSM 特征值求解与全空间振型还原：$K_{ff}\phi_f = \lambda \frac{K_{gff}+K_{gff}^T}{2}\phi_f$，$\phi = R\phi_f$，按最大绝对分量归一化 | `stripmain_fcFSM.m` L431–515 | L441 调用 `eigs(..., N, 'SM')`；L477 存在历史缺陷 `imag(abs(lf)) < 0.00001`（恒为真） |
| **F11** | 普通模态能量后分解：$\varphi = [C_L, C_D, C_G] \backslash \phi$，$\phi_X = C_X \varphi_X$，$U_{\text{all}} = \frac{1}{2}\phi^T K \phi$，$p_X = \frac{\frac{1}{2}\phi_X^T K \phi_X}{U_{\text{all}}}\times 100\%$，第四列 $\delta_E = 100 - (p_G + p_D + p_L)$ | `stripmain_fcFSM.m` L519–530 | L530 注释明确说明 *“the 4th column is not for 'Other' mode class, but just the calculation errors”*；反斜杠求解在长构件高条件数下引入不必要数值误差，且需显式构造巨型 $C_L$ |

---

## 2. 传统 cFSM（kcFSM）关键源码与闭口/曲线失效点映射

| 模块 / 文件 | 关键行号 | 作用 | 对闭口与曲线/大圆角截面的失效根源 |
|---|---|---|---|
| `interface/cfsm_cb.m` | L415–417 | GUI 开关检查 | `if length(elem(:,1)) >= length(node(:,1))` 直接拒绝闭口截面 |
| `analysis/cutwp_prop2.m` | L182–190 | 闭口截面薄壁属性 | 仅算 `J = 4*Ae^2 / sum(L/t)`，其余 `xs, ys, Cw, wn` 全部返回标量 `NaN` |
| `analysis/cFSM/meta_elems.m` | L8, L41–64 | 主节点与主元提取 | L8 声明仅限开口；L59 `abs(a1-a2) < 1e-7` 将圆角离散的每个圆弧节点判为折角主节点，导致主节点数随圆角加密爆炸 |
| `analysis/cFSM/mode_nr.m` | L16–28 | 计算 `ndm, nlm` | `ndm = nmno - 4 - sum(max(deg-2,0))`：对 4 折角闭口方管给出 `ndm = 0`（漏掉菱形畸变），对 8 细分 R40 圆角方管给出虚假的高维 `ndm` |
| `analysis/cFSM/constr_xz_y.m` | L11, L59–113 | 由主节点纵向位移 $v$ 反推横向 $(x,z)$ 位移 | 基于 Vlasov 零剪应变 $\gamma_{xy}=0$，在闭口单环上与 Bredt-Batho 扭转剪力流及闭环协调方程冲突 |
| `analysis/cFSM/yDOFs.m` | L9, L27, L46 | 生成 G（4 维）与 D 纵向位移基 | L27 调 `cutwp_prop2` 得 `w = NaN`（1×1 标量），L46 `dy(i,4) = w(m_node(i,4))` 在闭口截面上直接触发 `MATLAB:badsubscript` 硬崩溃（探针 `E2` 实证） |
| `analysis/cFSM/base_vectors.m` | L7, L51–201 | 组装 G/D/L/O 自然基 | L7 显式排除闭口；L180–201 用 `2*nel` 个局部剪切与横向伸长向量填补 O 空间（不与 G/D/L $K$-正交） |
| `analysis/cFSM/base_update.m` | L51–362 | 子空间内正交化与归一化 | 仅在 G、D、L、O 各自内部求解特征值正交化，**组间仍不 $K$-正交**；注意 L248–269 的 `couple==2` 分支存在 `ospace==3/4/5` 索引错位（注释为 `1/2/3/4`） |
| `analysis/cFSM/classify.m` & `mode_class.m` | `classify.m` L43–50；`mode_class.m` L35–85 | 普通解后分类 | 复用 `base_column` 故无法绕过闭口限制；`mode_class.m` 按 $c = B^{-1}\phi$ 的分组 $L_2$ 范数比输出百分比，**不是真实应变能占比**（试验 `A1` 显示纯欧拉整体屈曲下 `norm=2` 仍有 21.1% 虚假 O 占比） |
| `examples/batchcufsm5_fcFSM.m` | L21–34, L57–97 | 批处理入口 | 连续覆盖 `nameExample` 仅最后一行生效；执行 `cd` 并在示例目录直接写回 4 份 `.mat` 文件，具有文件覆盖副作用 |
| `pyCUFSM/pycufsm/solve/cfsm.py` | L1–2169 | Python 移植版 cFSM | 仅对应传统开截面 cFSM（LGPL-3.0 许可），无 `fcFSM` 模块 |

---

## 3. 上游 `stripmain_fcFSM.m` 实测缺陷与工程隐患清单

通过静态源码审计与 MATLAB R2026b 数值复现（`run_fc_experiments.m` 共捕获 **35 个异常数据点**），确认原始 `stripmain_fcFSM.m` 存在以下 6 项在未来 C# 移植中**必须根除**的缺陷：

| 缺陷编号 | 位置 | 缺陷描述 | 本轮实测证据 | C# 移植对策 |
|---|---|---|---|---|
| **BUG-FC-1** | `stripmain_fcFSM.m` L394–427 | 受约束 `curveL/D/G` 求解未对 $C_X^T K C_X$ 和 $C_X^T K_g C_X$ 对称化，未过滤复数特征值（MATLAB 中 `(a+bi) > 0` 仅判实部），也未做升序 `sort` | 实测在 `A4`、`B1`、`C1`、`D_CC/SC`、`E4` 等处直接向 `curveL/D/G` 写入带非零虚部的复数值（首次导致 `jsonencode` 报错退出），如 `C1_ST170_t4_axial L=6000` 的 `curveG(1)` 虚部 $1.17\times 10^{-7}$ | 严格对称化；复用 G2/N2 获批广义特征求解器与齐次复根过滤、排序、残差认证 |
| **BUG-FC-2** | `stripmain_fcFSM.m` L406 | 对对称闭口截面的纯弯工况，$C_D^T K_g C_D = 0$（数学恒零），`eigs` 在舍入噪声上返回 $10^{12}\text{–}10^{17}$ 虚假有限正根 | 实测所有对称闭口纯弯例（`B1_bend`, `B2_bend`, `C1_bend`, `C3_t2/t6_bend`, `D_*_bend`）均在 `curveD` 输出 $10^{12}\text{–}10^{17}$ 伪根且与精确 `eig` 相差数倍 | 纯后分类不依赖受约束 `curveD`；若将来提供受约束解，必须先检验 $\|C_X^T K_g C_X\| / (\|K_g\|\|C_X\|^2)$ 及奇异核 |
| **BUG-FC-3** | `stripmain_fcFSM.m` L406（及 L418） | 当 $n_{\text{plate}} \le 3$（如三角管 `E3`、角钢、T 形截面）时 $\dim(C_D) = 0$，直接以空矩阵调用 `eigs` 依赖 MATLAB 版本容错 | `E3` 在 R2026b 返回空未崩，但在 C#/LAPACK 中 `dim=0` 会直接参数越界 | 显式判断 `dim == 0` 直接返回空子空间结果，不调用特征求解器 |
| **BUG-FC-4** | `stripmain_fcFSM.m` L477 | 继承自 `stripmain.m` 的 `imag(abs(lf)) < 0.00001` 缺陷（`abs(lf)` 恒为实数，虚部恒为 0，永远无法过滤复根） | 静态审计确证 | C# 生产求解器严格按 `abs(imag(lambda))` 与齐次 $(\alpha_r, \alpha_i, \beta)$ 判定 |
| **BUG-FC-5** | `stripmain_fcFSM.m` L380–387, L522 | 显式计算 $O(n_{\text{free}}^3)$ 稠密 `null(J_B_GD')` 并用列尺度悬殊的 `[C_L, C_D, C_G] \ modes` 求解坐标，长构件高条件数下产生 $>100\%$ 能量占比 | `verify_cholesky_and_racking.m` 在 $L=30000\text{ mm}$ 实测 MATLAB 给出 `G = 100.0000062%`、`err = -3.50×10⁻⁵%`，而 Cholesky 白化法为 `99.9999712%`、`err = -7.11×10⁻¹⁴%` | 采用 Cholesky 白化 $O(n_{\text{free}} r_{GD}^2)$ 正交投影，彻底避免构造 $C_L$ 与反斜杠求逆 |
| **BUG-FC-6** | `SecAnal_fcFSM.m` L24–34, L123–126 | 直接用 `elem(:,2:3)` 作为 `node` 数组下标，不支持非连续外部节点 ID；且无重根簇内换基不变性检测 | 静态审计 + 探针 `E1` 实证异类簇旋转致 G/L 占比摆动超 56 个百分点 | C# 版严格通过 `DofMap` 索引外部 ID，并内建重根簇不变谱检验 |
