# 冻结传统 cFSM 源码审计与 Core 接线

参考为 CUFSM ab449cef8d05bb489df591d2e5b4e74571a793f5。参考执行目录来自该 Git 对象的独立 archive，原库只读。文件摘要见 [UPSTREAM-SHA256](UPSTREAM-SHA256)。此次导出是 L 的候选对照，冻结基准由 C 维护。

| 冻结路径 / 函数 | 核对结果 |
| --- | --- |
| analysis/cFSM/classify.m，约 38–54 行 | msort 清理项集，逐长调用 base_column、base_update，再逐模态调用 mode_class。导出直接调用同一数学入口，避开等待窗口。 |
| base_properties.m、meta_elems.m、node_class.m、mode_nr.m、DOF_ordering.m | 沿连通板链识别角点、边缘和板内节点，形成主节点、子节点和宏板。DOFperm 从约束构造顺序恢复普通 FSM 原行序。两种网格均 6 个主节点、4 个角点、2 个自由边。D 维数 6−4=2；L 维数为主节点数 + 两倍子节点数 + 自由边数。 |
| base_column.m 40–61、mode_constr.m、yDOFs.m | base_column 将基构造用应力置为单位轴压。constr_xz_y 将角点平面位移联系至纵向自由度，constr_planar_xz 补全平面自由度，constr_ys_ym 插值子节点纵移。constr_yd_yg 与 constr_yu_yd 定义主节点纵移的约束。yDOFs 由常数、主轴坐标及翘曲形成 G 候选，D 由带 Ryd 的补空间与约束交集构造。 |
| base_vectors.m 48–126 及文件末段 | G/D 的平面项带 1/(mπ/a)，因此基随半波长变化。L 保留节点转角和边/子节点板法向位移。ST Other 为逐条带膜剪与横向扩展列。G/D/L 最后经 DOFperm 回原顺序，Other 已在原坐标构造。 |
| base_update.m | ospace=1 为 ST，非耦合分支 2/3/4 对应 K、Kg、欧氏补空间。orth=1 自然基，2 为单位轴压模态正交，3 随当前荷载。norm=0/1/2/3 分别为无归一化、向量、应变能、功。couple=1/2 的代码路径与 Other 选项处理有差异。本次固定 1/1/1/1，避免在受拉/弯曲不定 Kg 下解释功范数。 |
| base_update_orth.m、mode_class2.m | 前者是另一个 coupled 更新函数；本次 classify 调用链进入 base_update。mode_class2 对绝对系数求和，WeightedFactor 固定为 0。比较脚本用 (3,4) 与 5 的系数构造两者结果不同的见证。 |
| mode_class.m 37–65、mode_select.m、analysis/stripmain.m 284–329 | mode_class 对完整基解系数，按组取二范数再按四组范数和归一化。stripmain 对勾选的列作约束降阶，内部强制 norm=0，求解 RᵀKR 与 RᵀKgR，再将特征向量映回原自由度。列缩放保持约束解空间。报告同时给出归一化基下的贡献、约束方程残差及原全空间不平衡。 |

**来源与许可**　上游 MIT 许可证署名 Copyright (c) 2023 Benjamin W. Schafer。传统 cFSM 函数头记录 S. Adany、B. Schafer、Z. Li 等。analysis/cutwp_prop2.m 头部记载 Andrew T. Sarawit 原作和 2004 年获准的 CUFSM 修改。隔离归档保留原文件、声明和许可。产品 Core 消费数值参考包。仓库已有[上游许可](../../../../reference/licenses/CUFSM-MIT.txt)。

| 既有实现 | 本次用途或边界 |
| --- | --- |
| DofMap、BucklingMode、K2VerificationDomain、ReferenceStressBuilder | 直接复用原向量、节点与项序、已验收网格身份，重算输入应力并与结果应力及站点参照逐节点核对。 |
| GlobalMatrixAssembler、K2CertifiedPoint、G3-R、RunManifest | 实际结果沿原有 Windows 认证通路取得。独立矩阵来自上游的 klocal、kglocal、trans、assemble。两条求解链只共享物理输入。 |
| SectionMeshGrouping、结果来源标识、ModeShapeSampler | 编辑板分组用于显示；基构造需要上游节点运动学。单根分量保留完整原始位移和尺度，UI 可按同一 DofMap 采样。Workspace 持有发布来源、当前版本、结果摘要和原选择，P3 接线时须走已有身份验证。 |
| ModeClassificationResult、公共分解契约 | 普通 FSM 分类维持既有状态。新增服务实现 ICfsmDecompositionService，输出 CfsmGroupContribution、重构残差、主角和诊断。 |
| 待补齐 | 工作站之外的任意几何/长度需基生成与独立证据。当前基来自锁定站点包，未验证自主构基。P3 持有正式注册与包内参考部署。闭口 fcFSM 的能量差有独立语义与准入，参见 [FC 研究](../../FC/README.md)。 |

同组的基列若经过一般非正交变换，系数二范数可能改变。比较须固定节点与自由度顺序、长度、材料/荷载、基构造路径、Other 定义、列归一化和组范数。单根符号与整体比例、簇内位移正交基的旋转均作了独立检查。[数值方法](METHOD.md)
