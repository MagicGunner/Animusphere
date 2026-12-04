# 模态约束、分类与三维重建

## 两种入口的文件副作用

[examples/batchcufsm5.m 204–205](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5.m#L204-L205) 会保存结果，可能覆盖同目录原有 MAT。[examples/batchcufsm5_fcFSM.m 21–34](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5_fcFSM.m#L21-L34) 连续赋值，仅最后一个含节点约束的例生效。[examples/batchcufsm5_fcFSM.m 47–96](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5_fcFSM.m#L47-L96) 改变目录，读取 modelData，启用向量化，向例目录写四份结果。C 必须使用完整隔离副本，原件只读。保留路径与输出位置补丁，逐例登记实际配置。不得直接对参考仓库运行批处理脚本。

## 传统 cFSM

| 入口 | 实际操作 | 输出边界 |
|---|---|---|
| 受约束求解 | [analysis/stripmain.m 283–313](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/stripmain.m#L283-L313) → [analysis/cFSM/base_column.m 42–52](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/cFSM/base_column.m#L42-L52) → base_properties、mode_constr、base_vectors → base_update → mode_select → R | 选定模态基约束自由空间，改变特征问题。与普通解取不同工况 ID |
| 普通解后分类 | [analysis/cFSM/classify.m 43–50](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/cFSM/classify.m#L43-L50) → base_column、base_update → [analysis/cFSM/mode_class.m 33–84](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/cFSM/mode_class.m#L33-L84) | 按耦合设置分解基系数，用组范数占比给 G/D/L/O。保存基底、归一化和耦合选项，不能把占比解释为能量 |
| 截面限制 | [analysis/cFSM/base_vectors.m 7](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/cFSM/base_vectors.m#L7)、[interface/cfsm_cb.m 416–417](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/interface/cfsm_cb.m#L416-L417) | 排除闭口及含闭合部分的截面。两入口共用基向量，后分类也不能绕过此限制 |

GBTcon 在此是模态基设置。先用适用的开口槽钢检查贡献、掩码和独立解。对混合、秩不足或近重根允许未分类，不按曲线极小值命名。

## 基于力的 fcFSM

1. [analysis/fcFSM/stripmain_fcFSM.m 118–134](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/stripmain_fcFSM.m#L118-L134) 关闭传统 cFSM，缺省角区为空。[analysis/fcFSM/SecAnal_fcFSM.m 36–76](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/SecAnal_fcFSM.m#L36-L76) 识别平板，圆角条带单独处理。保留网格到角区的稳定映射。圆管例 [examples/fcFSM_examples/CircularTube_D100X1/modelData.m 35](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/fcFSM_examples/CircularTube_D100X1/modelData.m#L35) 角区为空。圆角槽钢 [examples/fcFSM_examples/C_120X80X15X1_CurvedConer/modelData.m 7–11](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/fcFSM_examples/C_120X80X15X1_CurvedConer/modelData.m#L7-L11) 会切换到另一同名函数所在目录，第 66 行显式标角区。两例都不能代替 ST170。
2. [analysis/fcFSM/stripmain_fcFSM.m 346–387](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/stripmain_fcFSM.m#L346-L387) 按纵向项扩展截面矩阵，再引入约束与弹性刚度，使用 null、orth 与线性求解生成 L、D、G 基。核对各空间维数、秩、正交性、约束残差和退化情形。
3. [analysis/fcFSM/stripmain_fcFSM.m 394–427](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/stripmain_fcFSM.m#L394-L427) 分别求三个约束问题，逐组取正根。各组候选数与普通求解不同。保留原排序，另查漏根及空子空间。[analysis/fcFSM/stripmain_fcFSM.m 439–441](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/stripmain_fcFSM.m#L439-L441) 和第 477 行的普通求解与筛根同样需要复核。
4. [analysis/fcFSM/stripmain_fcFSM.m 517–530](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/fcFSM/stripmain_fcFSM.m#L517-L530) 对还原的普通模态求分量，按 K 的二次型算能量百分比。第四列为 100 减三组百分比之和，可能带符号。记录总能量、分量重构残差和占比偏差。不得称为 Other 或把受约束曲线当普通解的分类结果。

[原作者方法论文](https://files.ssrcweb.org/proceedings/2024/Jin_et_al_SSRC_2024.pdf)作为方法背景。ST170 需对三种边界、角区加密、纵向项和近重根逐项验证。还需独立壳模型或经审定的方法核对临界量及形态。缺证据保留“未分类”和原因，界面、项目文件与 Excel 一致。不得自动送入规范验算。

## 三维重构的数值入口

[plotters/dispshp2.m 85–85](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshp2.m#L85-L85) 将列向量按每项 4n 个自由度重排。[plotters/dispshp2.m 118–155](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshp2.m#L118-L155) 提取 U,V,W,R，旋到条带局部坐标。切向与纵向线性插值，法向用含宽度乘端部转角的 Hermite 插值。返回 x、y、z 三分量，转角只参与插值，不是第四个位移。

令 ξ=y/L，[plotters/dispshp2.m 158–165](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshp2.m#L158-L165) 的三个分支可写成下表。横向位移与转角用 Y，纵向用对 ξ 的导数 Y′ 除以 mπ。导数若针对 y，需相应引入 L。量纲与项号分别核查。

| 端部 | Y | 必查位置 |
|---|---|---|
| S-S | sin(mπξ) | m=1 时纵向跨中为零，两端异号 |
| C-C | sin(mπξ) sin(πξ) | 两端 Y 和 Y′ 为零 |
| S-C | sin((m+1)πξ) + (m+1) sin(mπξ)/m | 两端 Y 为零，ξ=1 为固端。反向显示需要坐标及矢量分量一起映射 |

[analysis/Ym_at_ys.m 10–15](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/analysis/Ym_at_ys.m#L10-L15) 共用 S-C 与 C-S 表达式。[plotters/dispshp2.m 349–365](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshp2.m#L349-L365)、[plotters/dispshp2.m 477–479](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshp2.m#L477-L479) 将纵向分量加到 y。[plotters/dispshp2_fine.m 207](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/plotters/dispshp2_fine.m#L207) 的纵坐标处理不同，不能作全位移基准。

F、K、N 应在放大前核对两端、四分点、跨中和非对称内点，以纯 V、纯 R、斜条带、反向编号、闭环和多项展开作为独立试验。沿 +x 的条带，正 R 对应局部法向朝 +z 的正斜率。不能直接套用绕全局 +y 的右手转角。渲染交互试验 V 单独验收，不代替数值验证。
