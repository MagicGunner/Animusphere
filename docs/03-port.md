# Animusphere · CUFSM 算法移植与求解器

建议先逐层复现普通有限条带法，再验证模态分类。以下为源码审查与拟议路线，尚未执行 MATLAB 算例或测试求解器。

## 基线与审计

本地参考目录为 `D:\00-Code\cufsm-git`。[官方仓库](https://github.com/thinwalled/cufsm-git)对应提交 `ab449cef8d05bb489df591d2e5b4e74571a793f5`，本地标签描述为 `v5.70-13-gab449ce`。252 个受版本管理的 .m 和 LICENSE 文件按 Git 内容核对，允许换行符差异，均一致。此检查不含 .mat 和未跟踪文件。锁定此提交，不随 main 自动更新。

1. 实施时保留完整只读源码快照、LICENSE、Citation.cff、数据清单及 SHA-256。升级上游另开基准版本，保留旧结果。

2. 建立函数清单，记录路径、参数形状、索引顺序、单位、方法出处、适用范围、对应 C# 入口和测试编号。查明 MATLAB 版本、工具箱、搜索路径和隐式默认值。用 which -all 排查 analysis 与 helpers 下同名 stresgen、yieldMP，保存实际解析路径。

3. 由有许可的 MATLAB 环境运行原版。需要内部变量时在独立副本插入只读导出点，记录补丁和哈希，并复核副本最终输出与原版一致。公开算例、派生算例及工程算例使用不同编号。

## 按数据流移植

| 层次 | 源码与审查重点 | 对标产物 |
|---|---|---|
| 输入与属性 | [batchcufsm5](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5.m)、[cutwp_prop2](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/cutwp_prop2.m)、[stresgen](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stresgen.m) | 实际节点、条带、属性、参考应力、条带端力 |
| 纵向展开 | msort、[BC_I1_5](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/BC_I1_5.m)、[dispshap](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshap.m) | 有序项号、每对纵向项的五个积分、端部位移与斜率 |
| 单元与组装 | [stripmain](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L165) 中 klocal、kglocal、trans、assemble | 局部矩阵、变换矩阵、总体 K 和 Kg、自由度映射 |
| 约化与求解 | [约化及求解段](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L318) | 约化基 R、Kff、Kgff、原始谱、筛选记录、还原振型 |
| 分类与显示 | classify、base_column、stripmain_fcFSM、dispshap | 普通解、分类贡献、受约束解分别保存 |

起步使用 ifVec=false 的标量路径，记录所有开关、纵向项与请求模态数。关闭弹簧、附加约束和模态约束。矩阵逐层通过后再评估向量化、缓存与稀疏求解。外部节点 ID、MATLAB 从 1 开始的行号和 C# 从 0 开始的下标分别映射，每节点每纵向项保留四个自由度。用单元方向反转与节点重编号检验等价性。

## 两类分析的长度与基函数

| 分析 | 横轴和纵向项 | 结果解释 |
|---|---|---|
| Signature Curve | 半波长 a，仅 S-S，m=1 | 横轴标为半波长。不能直接当作给定构件长度的最小荷载系数。 |
| General Boundary Conditions | 实际长度 L，指定端部条件和正整数项集，每个 L 单独保存 | 按所选项组装。S-S 各项对应 L/m。C-C 和 S-C 需保留项间耦合。 |

依据 [dispshap 的横向位移重构](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshap.m#L85)，令 ξ 为从起端量起的归一化纵向位置。S-S 使用 sin(mπξ)，C-C 使用 sin(mπξ) sin(πξ)，S-C 使用 sin((m+1)πξ) + ((m+1)/m) sin(mπξ)。S-C 起端简支、末端固定，反向显示须反转位置。纵向位移及导数缩放按单元函数另核，不把横向函数套用到全部自由度。

逐项核对端部条件，用独立数值积分复核解析积分。用相同网格验证 S-S、m=1、L=a 时两入口一致，再对照多项结果与各 L/m 处单项谱的并集。固定端不采用等效长度替换。

## 广义特征值求解建议

原问题为 Kff φ = λ Kgff φ。纯弯截面同时有拉区和压区，Kgff 可能不定或奇异。禁止直接求逆或默认 Kgff 正定。先检查矩阵的有限性、对称偏差和尺度。只有舍入量级的偏差可按记录的规则对称化。

| 路线 | 用途与代价 |
|---|---|
| 托管 Math.NET Numerics，Cholesky 与对称特征分解 | 首选小规模对标。仅当 Kff 经检验正定时使用，易于离线部署。稠密全谱内存随阶数平方增长，时间约按立方增长。 |
| LAPACK DGGEV 广义 Schur／QZ 路线 | 小规模独立复核。处理一般矩阵对并检查 α、β、病态与无穷根。原生库需逐平台打包。 |
| 稀疏迭代或分块求解 | 由最大工程网格的内存、耗时和漏根检查决定是否需要。S-S 分块先与完整组装对标，不能无条件推广至固定端。 |

当 Kff = H Hᵀ，使用三角求解形成 H⁻¹ Kgff H⁻ᵀ，求其对称特征对 μ、z。取合格正 μ 的倒数 λ，按 λ 递增排序，以 Hᵀ φ = z 恢复振型，再用 R 还原全自由度。此变换由原方程代入推得。近零 μ 单列诊断。Kff 非正定时先查机构、约束与尺度，QZ 只作诊断，不自动发布结果。[DSYGV 对第二矩阵的要求](https://www.netlib.org/lapack/double/dsygv.f)与 [DGGEV 接口](https://www.netlib.org/lapack/double/dggev.f)

上游请求少量最小模根后筛正根，且使用 imag(abs(lf)) 检查虚部，该写法不能检出复根。C# 应检查原根虚部、有限性、原方程残差和有效根数，必要时扩大候选集。发现差异时以独立全谱核查漏根，保留上游原始结果和差异单，不为匹配而复制缺陷。

## 模态识别的适用范围

[传统 cFSM](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/cFSM/base_vectors.m#L7)排除闭口截面。先验证适用的开口 C 型和卷边 C 型，保存整体、畸变、局部及其他贡献、基底与归一化设置。允许混合或未分类，不能按曲线极小值直接命名。

闭口候选为[基于力的 fcFSM](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/stripmain_fcFSM.m#L517)。[截面处理](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/SecAnal_fcFSM.m#L42)需要圆角条带标识。其识别结果第四列为能量占比之和相对 100% 的偏差，不能映射为传统分类的 Other。普通模态的能量分解与分别约束求得的 G/D/L 模态须分别对标。[方法论文](https://files.ssrcweb.org/proceedings/2024/Jin_et_al_SSRC_2024.pdf)

仓库的圆管和圆角开口槽钢示例不能替代 ST170 直接验证。分别验证三种边界、多项展开、近重根和角区划分。独立壳模型可复核临界值与形态，分类贡献仍须按定义复核。ST170 自动分类未验证时，保留已通过验收的普通 FSM 解，标记“未分类”并说明原因。分类专项可继续验证，不阻塞首版发布。
