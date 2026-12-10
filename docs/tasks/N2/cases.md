# 强制用例逐项判定

同一矩阵只计入所属数据集一次。原 9 个缺口是 G2 与 J 的子集。表中“通过”指给定输入的独立数值核对。左/右簇及残差、每项精确 SHA、序列、预算和失败原因保存在 [pairs.json](../../../benchmarks/reports/N2/pairs.json) 及[失败见证](../../../benchmarks/reports/N2/witness.json)。

## 原九个缺口

| 原输入 | 正/负/无穷 | 最低正根 | 请求→交付 | 完整数值门槛 |
|---|---|---:|---:|---|
| R40_20_3000_S-C_P_2 | 144/0/0 | 1009.940739 | 6→6 | Passed |
| R40_20_6000_S-S_P_2 | 144/0/0 | 244.202101 | 6→6 | Passed |
| R40_40_6000_S-C_P_2 | 144/0/0 | 546.294198 | 6→6 | Passed |
| R40_60_9000_C-C_P_2 | 144/0/0 | 428.259329 | 6→6 | Passed |
| R40_60_9000_S-C_P_2 | 144/0/0 | 239.710574 | 6→6 | Passed |
| average_ssPureBending1kNmL3000mmM123 | 48/42/6 | 830.482461 | 6→6 | Failed，远根右 MAC 及无穷左空间 |
| integral_ssPureBending1kNmL3000mmM123 | 48/48/0 | 830.482461 | 6→6 | Passed |
| raw_ssPureBending1kNmL3000mmM123 | 48/42/6 | 830.482461 | 6→6 | Failed，远根右 MAC 及无穷左空间 |
| J_Box_CC_UniformComp_L3000 | 96/0/0 | 3575.686518 | 6→7 | Passed |

附加对照 `sym_J_Box_CC_UniformComp_L3000` 为 96/0/0，6→7，Passed。原对和平均化 K 的行主序 SHA 分别以 `af4907a0`、`ee1c1135` 开头。Kg 相同。对照独立列号，未纳入上述分母。

## G2 七个正根不足和五个护栏拒绝

原型对下列 12 例均实际交付 0 列。对不足用例核验全谱与精确请求数，对护栏输入核验理由及全体根仍为未决。

| 输入 | 请求 | 正/负/无穷/floor | 独立裁定 |
|---|---:|---|---|
| d-58s-700 | 2 | 1/0/1/0 | Passed，正根仅 1 |
| d-58s0 | 2 | 1/0/1/0 | Passed，正根仅 1 |
| d-58s700 | 2 | 1/0/1/0 | Passed，正根仅 1 |
| Floor | 1 | 0/0/0/2 | Passed，含十进制阈值等号 |
| Short | 2 | 1/1/0/0 | Passed，正根仅 1 |
| Tension | 1 | 0/2/0/0 | Passed，全负 |
| Unloaded | 1 | 0/0/2/0 | Passed，Kg 为零，两个核方向 |
| CommonNull | 1 | 未决 | Passed，叠置精确秩不足，公共核 |
| Complex | 1 | 未决 | Passed，K 正定前提失败 |
| IndefiniteK | 1 | 未决 | Passed，K 正定前提失败 |
| SmallPivot | 1 | 未决 | Passed，原 K 正定，规定尺度的移位正定检验失败 |
| Zero | 1 | 未决 | Passed，K 正定前提失败 |

## J 实际原对和 C-R

| J 原输入 | 正/负/无穷 | 最低正根 | 请求→交付 | 完整数值门槛 |
|---|---|---:|---:|---|
| J01_PB_Centroid | 42/42/12 | 830.482461 | 6→6 | Passed |
| J01_PB_FrozenStress | 42/42/12 | 830.482461 | 6→6 | Passed |
| J_Box_SS_UniformComp_a200 | 32/0/0 | 456.926187 | 6→7 | Passed |
| J_Box_CC_UniformComp_L3000 | 96/0/0 | 3575.686518 | 6→7 | Passed |
| J_Official_len_001 | 76/0/0 | 5.47268548 | 10→10 | Passed |
| J_Official_len_055 | 76/0/0 | 0.537283745 | 10→10 | Passed |
| J_Official_len_100 | 76/0/0 | 0.0208292550 | 10→10 | Failed，第 70 根的最终左列原式残差超限 |
| J_Derived_cc_135 | 120/0/0 | 0.434177652 | 6→6 | Passed |
| J_Derived_sc_123 | 120/0/0 | 0.643307285 | 6→6 | Passed |
| J_Derived_pb_a30 | 20/20/0 | 0.913872463 | 10→10 | Passed |

C-R 候选 `ssUniformCompressionA200mm` 和 `ccUniformCompressionL3000mmM123` 各有 32 和 96 个正根，均无负根或无穷根。两者完整七根的单独候选验收与前七列空间见[审查报告](README.md)。
