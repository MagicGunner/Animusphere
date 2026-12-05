# 普通 FSM 的调用链与移植检查点

本页只描述锁定提交。行号指向上游 Git 对象。输入与维数来自静态推导，尚未在 MATLAB 运行。只映射到既定领域操作，不改变接口。

## 官方批处理的实际输入

1. [examples/batchcufsm5.m 17–33](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5.m#L17-L33) 硬编码作者机器目录，依次添加 analysis 和 helpers 等。[addpath 默认前置](https://www.mathworks.com/help/matlab/ref/addpath.html)，因此推测后加的 helpers 优先。当前目录等因素也可能影响解析。C 应在干净会话、隔离副本仅替换位置，留存补丁、工作目录、path、which -all、实际文件哈希和工具箱版本。不得运行有未知同名脚本的目录。
2. [examples/batchcufsm5.m 56–87](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5.m#L56-L87) 定义材料 100，Ex=Ey=29500、νx=νy=0.30、G=11346.15，10 个节点、9 个厚度 0.1 的单元。[helpers/doubler.m 18–34](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/helpers/doubler.m#L18-L34) 插中点，链状原例推得 19 节点、18 条带。两份 doubler 仅分号不同。保留原例 G 的舍入，禁止按默认钢材重算。
3. [examples/batchcufsm5.m 96–108](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5.m#L96-L108) 取 fy=50、unsymmetric=0，经 [helpers/yieldMP.m 10](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/helpers/yieldMP.m#L10) 和 [helpers/stresgen.m 5–36](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/helpers/stresgen.m#L5-L36) 得到均匀压应力。原 demo 中正负变化的初始值被覆盖。C 应断言求解前第 8 列接近 +50，不能把它当作纯弯。fy 在这里设置参考荷载，不构成屈服或承载力验算。
4. [examples/batchcufsm5.m 118–185](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5.m#L118-L185) 取 100 个对数间隔半波长 1 至 1000、S-S、每点 m=1、无弹簧和附加约束、分类掩码全零，求 10 阶。省略 ifVec，走标量路径。[interface/commandbar_cb.m 574–590](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/interface/commandbar_cb.m#L574-L590) 可选向量路径，另立对照。原例单点矩阵预期为 76×76。
5. 脚本未显式声明完整单位。从量级推测为 in、kip、ksi，须由 C 找到佐证后才换算。先复现原数值并标注单位假设，另做等价单位试验。不能直接把 29500 当成默认钢材的 MPa 值。目录附带的 MAT 文件未证实是本提交输出，不能替代重跑。

## 截面与加载差异

| 上游位置 | 发现 | 对 E、C 的影响 |
|---|---|---|
| [helpers/cutwp_prop2.m 109–193](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/helpers/cutwp_prop2.m#L109-L193)、[analysis/cutwp_prop2.m 159–189](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/cutwp_prop2.m#L159-L189) | helpers 有闭口重排，按中线条带积分。两份在闭口返回 J，剪心及 Cw 等为 NaN。文件头注释与 J 的实现不完全一致 | 单闭环、反向编号、乱序边和变厚度分别核查。区分面积、惯性矩与实体精确值。不可用项保留原因 |
| [helpers/cutwp_prop2.m 163–168](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/helpers/cutwp_prop2.m#L163-L168)、[interface/loading.m 57–58](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/interface/loading.m#L57-L58)、[helpers/yieldMP.m 37](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/helpers/yieldMP.m#L37) | theta 以弧度返回，界面转成度。批处理第 97 行已转度。plasticbuild.m 第 73、80 行遗漏转换，plasticbuild_cb.m 第 94、147 行均已转度（P1 勘误） | 保存原始和换算后的角度。用 Ixz 非零且主轴角非零的截面独立旋转校核。原例轴压不能检出此差异 |
| [analysis/stresgen.m 5–13](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stresgen.m#L5-L13)、[helpers/stresgen.m 5–36](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/helpers/stresgen.m#L5-L36) | M11 项在 analysis 取负，在 helpers 取正。helpers 还会将含 NaN 的应力增量置零。unsymm=0 时忽略 Ixz | 禁止混用。形心轴与主轴入口分别建例，记录受压侧、反号和内力回算。退化截面报错。主轴弯曲未核实前不得声称通过 |

默认截面 x、z，纵向 y。上游属性函数第二坐标名 y 在入口映射为 z。压应力为正。Ixz=0 时正 Mxx 压 +z 侧，正 Mzz 拉 +x 侧。对正方管等主值固定几何轴，不能依赖不唯一的主轴方向。

## 核心数据流

| 既定操作 | 证据与转换 | 导出与验收 |
|---|---|---|
| 输入校验 | [analysis/stripmain.m 82–106](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L82-L106) 调用 msort、constr_BCFlag、elemprop。[analysis/msort.m 13–15](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/msort.m#L13-L15) 整理项集，[analysis/elemprop.m 23](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/elemprop.m#L23) 用 atan2 定向 | node 的 ID、x、z、四个自由标志、纵向应力，elem 的 ID、两端、厚度、材料 ID。外部编号先映射到行号。输出宽度、角与清理后的项号 |
| 纵向展开 | [analysis/stripmain.m 134–136](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L134-L136) 逐长度取 a、m_a。[analysis/BC_I1_5.m 13–99](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/BC_I1_5.m#L13-L99) 返回五个积分 | 单独标记半波长或实长。每对实际项号导出 I1–I5，检查顺序与非对角耦合 |
| 单元 | [analysis/stripmain.m 165–187](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L165-L187) 按材料编号取参数，Ty 为节点应力乘厚度。[analysis/klocal.m 21–98](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/klocal.m#L21-L98)、[analysis/kglocal.m 28–72](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/kglocal.m#L28-L72) 组装膜与板弯曲块 | Ty 单位 N/mm，保留压拉符号与端点梯度。p 项得到 8p×8p，单项按 u1,v1,u2,v2,w1,θ1,w2,θ2 |
| 变换与组装 | [analysis/trans.m 21–25](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/trans.m#L21-L25) 对两个矩阵做同一合同变换，[analysis/assemble.m 1–15](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/assemble.m#L1-L15) 散布并累加 | n 节点总阶数 4np。每项先交替 U,V，再交替 W,R。检验水平、倾斜、反向条带及多项节点置换 |
| 约化 | [analysis/stripmain.m 273–320](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L273-L320) 将用户约束与模态基合成 R，得 RᵀKR 和 RᵀKgR | 首版普通无约束取单位基。未知约束显式拒绝。不同零空间基先对齐或比较投影，不逐元素硬比 |
| 求解与输出 | [analysis/stripmain.m 326–328](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L326-L328)、[analysis/stripmain.m 361–402](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L361-L402) 求最小模根，筛选、排序、还原并归一化 | 保留原始根、筛选原因、有效数、成对特征向量、归一化前后尺度。curve 的预分配零行不是有效根 |

## 纵向耦合与解谱

传统 Signature Curve 只用 S-S、m=1，横轴半波长。实长分析对每个 L 保存项集。对纵向基 Y，五项积分依次为 YmYn、Ym″Yn、YmYn″、Ym″Yn″、Ym′Yn′ 沿长度积分，量纲依次为 mm、mm⁻¹、mm⁻¹、mm⁻³、mm⁻¹。导数按实际长度求取。独立数值积分核对两种项序。

- S-S 异项为零，同项可用 L/m 的单项谱复核。
- C-C 首项对角特殊，项号差 ±2 有耦合。S-C 差 ±1 有耦合。用连续项和跳号项验证，不能把列表下标当作项号，也不能用等效短柱长度替换。
- 上游请求约两倍目标数的最小模根，纯弯的负根可能占据候选。第 364 行先取绝对值再取虚部，不能可靠排除复根。第 384–390 行用最大绝对分量的首个位置归一化。在重根或并列位置，逐分量差异不足以判断错误。
- 延续[求解方案](../03-port.md)。先验对称性与 Kff 正定，再考虑倒数谱。禁止假定 Kgff 正定。检验原根虚部、有限性、原方程残差、有效正根和缺根，以小例 QZ 全谱复核。保留上游差异，禁止静默截断或擅改基准。成簇根比较根集与子空间。

先对标标量路径，再对照 [analysis/stripmain.m 192–210](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L192-L210) 的向量化散布。弹簧、用户约束、塑性、振动和规范验算均不进入首批移植。
