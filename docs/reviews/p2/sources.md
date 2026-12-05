# MATLAB CUFSM 与 pyCUFSM 的锁定源码对照

本机两树均干净。MATLAB 参考为 [thinwalled/cufsm-git](https://github.com/thinwalled/cufsm-git/tree/ab449cef8d05bb489df591d2e5b4e74571a793f5)，只在隔离副本导出。辅助参考为 [brookshsmith/pyCUFSM](https://github.com/brookshsmith/pyCUFSM/tree/7e5a25aedff60ea23d76cd64f3d82bede43131fe)，master，git describe 为 v0.2.0-34-g7e5a25a。pyproject 标 0.2.0，Python ≥3.10，NumPy ≥1.23.5，SciPy ≥1.10，绘图可选 Matplotlib ≥3.2，构建有 Cython ≥3.0 等。LICENSE 为 LGPL v3。`solve/analysis.py` 优先载入 analysis_c，可能尝试 pyximport，再回退 analysis_p。此次直接载入只读 analysis_p，禁写字节码。没有测试 Cython 分支。

|层|MATLAB 相对入口|Python 相对 pycufsm 的入口及审查结论|
|---|---|---|
|局部 K|analysis/klocal.m|solve/analysis_p.py:172,425,492。按有序项对生成膜与板弯曲块，厚度分别为 t、t³/12，输入正交弹性常数。线性膜插值、横向弯曲 Hermite 位移与转角，不能用各向同性默认值覆盖官方材料。|
|局部 Kg|analysis/kglocal.m|同文件 :133,673,712。两端纵向应力乘厚度得 Ty，沿条带线性变化，保留反号及膜、弯曲几何块。纯弯的不定性属预期。|
|变换与组装|analysis/assemble.m、stripmain.m|同文件 :83,895,932。由边向量求角度，局部与总体变换后散加，按纵向项分块、每项先 UV 后 WR。Python 连通索引从 0 开始，外部 ID 须显式映射。以约束基 R 作 RᵀKR、RᵀKgR，恢复 Rφ。|
|纵向与广义端部|analysis/BC_I1_5.m|同文件 :753,1422,1456。ξ=y/L，S-S 为 sin(mπξ)，C-C 乘 sin(πξ)，S-C 为 sin((m+1)πξ)+(m+1)/m sin(mπξ)。V 用导数及 mπ 尺度。I1 至 I5 长度幂为 1、−1、−1、−3、−1。C-C、S-C 有非对角耦合。S-C 在 ξ=1 固定，反向端部须另核定。|
|属性及参考应力|helpers/cutwp_prop2.m、analysis 与 helpers 的 stresgen.m|pre/cutwp.py:113 强制 open，:160,364 将 rad 的 θ 存入 phi。pre/stresses.py:65 yield_mp 直接用 phi，:134 stress_gen 又乘 π/180，:140 M11 项取负。直接传递该属性时角单位不一致。MATLAB 两入口均接受度，analysis 的 M11 为负，helpers 为正。py 的第二横向坐标和 Myy 须映射到 z、Mz。闭口属性及主轴符号不能以此作真值。|
|广义谱|analysis/stripmain.m:326–328|MATLAB 取 N=max(min(2neigs,n),1)，eigs(Kff,sym(Kgff),N,'SM')。下面 eig 和反斜杠路径为注释。fsm.py:390–392 对两矩阵各自对称化再 scipy.linalg.eig，求全谱普通商。|
|筛选|stripmain.m:364–376|MATLAB 的 imag(abs(lf)) 无法检出复根虚部，随后取实部和最低 neigs。fsm.py:405–435 用虚部绝对值 <10⁻¹⁰、实部 >10⁻¹²、<10⁶。空集时放宽虚部和下限至 10⁻⁸、10⁻¹⁵，上限保留。TinyMu 有效大根必丢。两者都不能提供独立完整性证明。|
|振型|stripmain.m:381–388、helpers/shapef.m|fsm.py:452 对全空间列按最大绝对值归一。MATLAB 除以首个最大绝对分量的有符号值。post/helpers.py 的 shapef、gammait2 和 post/plotters.py 做条带插值及坐标变换。比较未放大位移、转角和重根子空间，图形尺度与列反号不影响物理判定。|
|分类|analysis/cFSM/mode_constr.m、analysis/fcFSM|solve/cfsm.py:675,728,865 的传统基底有开口前提。MATLAB SecAnal_fcFSM(node,elem,cornerStrips) 生成 C_L、J_D、J_GD，stripmain_fcFSM.m:377–390 投影并组装分解基，:522–530 按能量给出贡献。第 4 列是闭合误差，不能贴 Other 标签。角区划分、边界约束、基底秩和类间耦合待 FC 研究。|

[实跑脚本](check.py) 将同一 MATLAB 闭口输入减一映射节点与单元索引，材料 ID 和应力原样保留。2 个轴压及 1 个纯弯，K 相对 Frobenius 差全为 0，Kg 最大 5.06×10⁻³⁶。S-S、C-C、S-C 的 123 与 135 项集共 270 个积分，按 max(1,|参考值|) 缩放后的最大差为 0。仅证明这些输入的组装与积分。Python 完整筛选路径对照、逐层局部探针、分类及三维交互分别交 G2、J、FC 和 M。原始程序及历史冻结证据均只读。

研究入口为 [Jin 等 fcFSM](https://papers.ssrn.com/sol3/papers.cfm?abstract_id=5293256) 与 [力及位移联合约束方法](https://www.sciencedirect.com/science/article/abs/pii/S0263823120311885)。论文摘要提供研究范围，具体边界、数学证明与许可由 FC 查证全文。
