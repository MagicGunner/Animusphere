# Animusphere · fcFSM 闭口及通用截面模态分类验证方案（FC-B 候选草案）

- **文档状态**：Draft / Candidate（依赖任务 FC 通过 Codex 独立审查、正式任务书 `docs/agents/FC-B.md` 签发及任务 B 契约审定后方可冻结生效）
- **适用边界**：
  - 仅针对**普通无约束 FSM 已通过谱认证的模态 $(\lambda, \phi)$** 的 fcFSM 能量后分解（Modal Identification）；
  - **严禁**以受约束纯模态曲线（`curveL/D/G`）替代普通解临界荷载或充当自动分类依据；
  - **ST170×170 R40 生产强制保持 `Unclassified`**，且 `IsEligibleForDesignCodeInput = false`，直至 L0–L4 全层级签署完成。

---

## 1. 治理前置条件与候选基准晋升流程

在任何生产分类代码合入 `src/Animusphere.Cufsm/Classification/` 之前，必须按顺序满足以下 5 道硬门禁（缺一即停止于候选态）：

1. **Gate P1 · 任务 FC 独立审查**：由独立于 FC 作者的 Codex 审查者核验 `D:/00-Code/Animusphere-fc` 的数学推导、公式映射、反例及适用范围结论并签字。
2. **Gate P2 · 正式任务书与契约审定**：项目集成人签发正式 `docs/agents/FC-B.md`，并由任务 B 审核 `ModeClassificationResult` 扩展诊断字段（不破坏 schema 1.0.0 兼容性）及本验证方案中的冻结容差。
3. **Gate P3 · 候选基准 `FC-B-v0` 独立复核与冻结**：独立复核者使用 `benchmarks/matlab/FC-B/run_fcb_export.ps1` 在授权环境复现 `manifest.json` 的 59 个 SHA-256 哈希，核验 71 份旧冻结基准零改动后，才可晋升至正式分类基准目录。
4. **Gate P4 · 普通 FSM 求解器与组装前置验收**：任务 J、G2、N2、K 完成后，分类器仅消费已通过谱认证（归一化残差 $\le 10^{-8}$、无漏根、完整簇）的自由空间刚度矩阵 $K_{ff}$ 与模态集合。
5. **Gate P5 · ST170 独立三维壳模型复核（仅针对 ST170 解锁）**：完成 L3 独立三维壳有限元对标与全量 969 工况验证并由工程负责人签署，方可评估解除 ST170 的 `Unclassified` 标记；即使解锁，接入任何规范承载力验算仍须额外通过 L4 人工工程审定。

---

## 2. L0–L4 分层验收门禁与候选冻结容差

### 2.1 L0 · 基准数据完整性与复现门禁（本轮已就绪）

| 检查项 | 判据 | 本轮实测状态 |
|---|---|---|
| 上游 `cufsm-git` 锁定提交只读性 | `HEAD = ab449cef8d05bb489df591d2e5b4e74571a793f5`，导出前后 `git status` 为空 | **Passed** |
| 既有 71 份冻结基准保护 | `benchmarks/fixtures/manifest.json` SHA-256 及 71 文件零差异 | **Passed (71/71)** |
| 隔离双轮导出确定性 | Run 1 vs Run 2 全部确定性 JSON 与二进制文件逐字节 SHA-256 一致 | **Passed (56/56)** |
| 跨语言独立算法复算 | 纯 Python Cholesky 复算 8 份二进制夹具相对 MATLAB 占比差 $\le 10^{-7}\%$ | **Passed (`2.21e-9%`)** |

### 2.2 L1 · 数学代数不变性与退化安全测试（未来 C# 无 MATLAB 依赖 CI 必跑）

所有测试直接消费 `benchmarks/candidates/FC-B-v0/binaries/`（冻结后为正式夹具）及内存合成网格：

| 测试编号 | 测试内容 | 候选冻结判据 | 对应候选夹具 |
|---|---|---|---|
| **L1-01** | 空间维数守恒与 $K_B$-正交性 | $\dim L + \dim D + \dim G = n_{\text{free}}$；$\|Q_D^T Q_G\|_F \le 10^{-11}$ | 全部 8 份二进制夹具 |
| **L1-02** | 能量闭合误差与物理重构残差 | 白化路径 $\|\delta_E\| \le 10^{-8}\%$；欧氏重构残差 $r_{\text{rec}} \le 10^{-10}$；符号含义说明必须显式区分闭合误差与 cFSM `Other` | `G8_energy_projection_and_closure.json`（含 `L=30000/60000 mm` 高条件数） |
| **L1-03** | 节点/条带乱序、反向与非连续外部 ID 不变性 | 节点重排、条带反向、非连续外部 ID（如 `10, 25, 40...`）下 $(p_G, p_D, p_L)$ 差 $\le 10^{-6}\%$ | `G1_open_section_ldg.json`（`permutation_invariance_probe`） |
| **L1-04** | 刚体平移/旋转与参考荷载缩放不变性 | 截面平移/旋转及参考应力乘以 $c > 0$ 时 $(p_G, p_D, p_L)$ 不变（$\le 10^{-8}\%$） | 合成测试 + `G1`/`G2`/`G3` |
| **L1-05** | 退化几何安全分支 | 三角管 $n_{\text{plate}}=3 \Rightarrow \dim D = 0$ 不崩溃；纯圆管 $\rho_c=100\%$ 或 $n_{\text{plate}}=0$ 强制返回 `Unclassified`（`GeometryNotApplicable`） | `G2`（`triangular_dimD_zero`）、`G4`（`CircularTube_D100X1`） |
| **L1-06** | 非正定 $K_B$ 拒绝测试 | 人工构造负特征值或奇异 $K_B$ 时 Cholesky 失败，明确返回 `Failed` 诊断，严禁静默降级 | 合成负定测试 |
| **L1-07** | 重根簇旋转子空间不变性门禁 | 同类二重根（`G7_cluster_GG`）旋转摆动 $\le 10^{-6}\%$ 且通过门禁；跨类 3D 交叉簇（`G7_cluster_crossing`, `a*=1229.5586 mm`）在任意 $O(3)$ 旋转下 $M_X$ 谱漂移 $\le 10^{-10}\%$ 且 `maxSpread > 5%` 强制输出 `Unclassified (ClusterBasisAmbiguous)` | `G7_ST170_t4_4x4_cluster_GG_L6000`、`G7_ST170_t4_4x4_cluster_LG_crossing` |

### 2.3 L2 · 同网格 MATLAB fcFSM 交叉对标（C# vs 冻结候选基准）

| 算例类别 | 覆盖范围 | 候选对标判据 |
|---|---|---|
| **开口截面（G1）** | 官方 `C_120X80X15X1`、官方圆角槽钢、规范单位派生直/圆角槽钢 | 孤立模态 $(p_G, p_D, p_L)$ 绝对百分点差 $\le 0.01\%$；圆角排除与未排除差异精确复现 |
| **直角闭口（G2）** | `SHS 170×170×4`、`RHS 100×200×4`（轴压、纯弯、压弯） | 孤立模态占比差 $\le 0.01\%$；纯弯中长波一致识别 `Mixed (G+D)` |
| **ST170 R40（G3/G5/G6）** | $t=2,4,6\text{ mm}$；轴压/纯弯/$r=0.5,1,2$；S-S/C-C/S-C 多项与稀疏项 | 同网格孤立模态占比差 $\le 0.01\%$；高条件数长构件以 Cholesky 白化值为真值证书（不复现上游反斜杠 `G>100%` 缺陷） |
| **非平凡约束 $R$（G8）** | 官方 `A5`（节点固支 + 主从方程，多纵向项） | `nFree = 330`、$\dim(L,D,G)=(305,10,15)$ 及各阶占比差 $\le 0.01\%$ |
| **反例必测集（CE-1～CE-6）** | 1. 漏传 `cornerStrips` 拒绝/告警；2. $\rho_c > 45\%$ 拒标（如 $R=50\text{–}80\text{ mm}$）；3. 跨类重根簇 `a*=1229.5586 mm` 强制 `Unclassified`；4. C-C/S-C 截断项集未收敛阻断（如 `L=3000 m=1:3`、`L=6000 m=1:6` 纯弯）；5. 传统 cFSM 闭口硬拦截；6. 闭合误差不得标为 `Other` | 全部反例必须按预期触发拒绝、`Mixed` 或 `Unclassified`，零误标 |

### 2.4 L3 · 独立三维壳有限元模型复核（ST170 解除 `Unclassified` 的硬性必要条件）

鉴于普通 FSM 与 fcFSM 均建立在薄壁中线条带理论之上，ST170×170 R40（$\rho_c \approx 40\%$）解除 `Unclassified` 必须经由**独立三维壳有限元软件**（如 Abaqus S4R/S8R5、ANSYS SHELL181/281 或经审定开源壳求解器）交叉验证：

1. **代表性验证矩阵（至少 27 组先导 + 3 组特征工况）**：
   - 厚度：$t \in \{2.0, 4.0, 6.0\}\text{ mm}$；
   - 实长：$L \in \{3000, 6000, 9000\}\text{ mm}$；
   - 端部：S-S、C-C、S-C（严格核对端部平面保持、翘曲约束及加载方式与 FSM 纵向基函数等价性）；
   - 荷载：纯轴压、纯弯 $+1\text{ kN}\cdot\text{m}$、压弯 $r=1.0$；另补 $L=1000\text{ mm}$ 轴压纯畸变（`D=99.9%`）及 $L=3000\text{ mm}$ `t=2/4 mm` 纯弯菱形错动对比。
2. **定量形态对标指标（不止比临界荷载，必须比真实三维变形机理）**：
   - 临界荷载系数偏差记录与离散收敛确认；
   - 纯弯 Mixed G+D 模态：提取壳模型跨中横截面顶/底平直段侧移比 $U_{\text{bot}}/U_{\text{top}}$ 与两条 $45^\circ$ 对角线长度变化量 $(\Delta d_1, \Delta d_2)$，与 `G5_mixed_gd_modes.json` 中的 fcFSM 位移分解结果逐项对照；
   - 局部/整体切换临界长度核对（尤其验证 C-C/S-C `L=6000 mm` 纯弯下局部屈曲是否确实先于 G+D 侧向-畸变屈曲发生）。
3. **未通过时的处理**：任何无法合理解释的机理偏差或边界差异均阻止 ST170 解除 `Unclassified`，但不得阻塞已验收的普通 FSM 荷载系数与真实三维振型展示。

### 2.5 L4 · 规范承载力接口人工工程审定

即使 L0–L3 全部通过，`ModeClassificationResult.IsEligibleForDesignCodeInput` 仍保持默认锁定（`false`）。任何将分类临界荷载送入 AISI S100 DSM、GB 50018 或 EN 1993-1-3 的规则均须另行提交工程审定报告，重点裁定：
- 闭口方管纯弯 `Mixed (G+D)` 耦合模态（如 `G=60.6%, D=39.1%`）在规范中应归属整体弯扭、畸变抑或拒绝自动代入；
- 多纵向项 C-C/S-C 构件在局部短波先于整体失稳时的模式提取与规范折减映射规则。

---

## 3. 候选运行时五级状态机与契约字段对齐建议（供任务 B 审定，本轮不改契约）

### 3.1 五级串联门禁（按 FC 研究报告并结合 FC-B 精细扫掠结果修订）

| 门禁顺序 | 检查量 | FC-B 候选试验阈值（待冻结） | 不满足时输出状态与原因码 |
|---|---|---|---|
| **1. 几何与圆角元数据** | 存在有效平板（$n_{\text{plate}} \ge 1$）；若含圆角必须显式提供 `CornerStripIds`；圆角周长占比 $\rho_c$ | 严禁空 `CornerStripIds` 处理圆角截面；**$\rho_c \le 45\%$**（G4 实测 $R=45\text{ mm}, \rho_c=45.74\%$ 为 `0.00%` 泄漏，$R=50\text{ mm}, \rho_c=51.82\%$ 突跃至 `13.13%`） | `Unclassified`（`MissingCornerMetadata` / `CornerPerimeterFractionExceeded`） |
| **2. 求解与投影数值质量** | $K_B \succ 0$（Cholesky 成功）、普通模态归一化残差、$\|Q_D^T Q_G\|_F$、闭合误差 $\|\delta_E\|$、重构残差 $r_{\text{rec}}$ | 模态残差 $\le 10^{-8}$；$\|Q_D^T Q_G\|_F \le 10^{-10}$；$\|\delta_E\| \le 10^{-6}\%$；$r_{\text{rec}} \le 10^{-6}$ | `Failed` / `Unclassified`（`ProjectionNumericalQualityFailed`） |
| **3. 离散收敛门禁** | 网格与纵向项收敛状态（特别是 C-C / S-C 实长多纵向项） | 未完成纵向项收敛检查或存在截断反转风险时，禁止输出确定性主导标签 | `Unclassified`（`LongitudinalExpansionNotConverged`） |
| **4. 重根簇不变性门禁** | 对同簇 $d \ge 2$ 计算 $M_X = \tilde{U}^T Q_X Q_X^T \tilde{U}$ 极值特征值差 $\Delta_X = \sigma_{\max}(M_X) - \sigma_{\min}(M_X)$ | $\max_{X \in \{G,D,L\}} \Delta_X \le 5\%$ | `Unclassified`（`ClusterBasisAmbiguous`，保留簇级区间 $[\sigma_{\min}, \sigma_{\max}]$ 与迹均值 $\bar{p}_X$） |
| **5. 主导与混合判定** | $p_{\max} = \max(p_G, p_D, p_L)$、次主导 $p_{\text{2nd}}$ | $p_{\max} \ge 80\%$ 且 $p_{\text{2nd}} \le 15\%$ $\Rightarrow$ `Classified`；否则 $\Rightarrow$ **`Mixed`**（保留三元组占比） | 任何 `Mixed` / `Unclassified` 均锁定 `IsEligibleForDesignCodeInput = false` |

### 3.2 与 `AnalysisContracts.cs` 现有契约的零破坏扩展建议

现有 `ModeClassificationResult`（基线 `725b1e3`）已具备 `Status`、`Method = ForceBasedFcFsm`、`Global/Distortional/LocalContribution`、`OtherOrEnergyDeviationContribution`、`ResidualMeaningNote`、`BasisDescription`、`UnclassifiedReason` 与硬锁定 `IsEligibleForDesignCodeInput = false`。待任务 B 启动正式契约审定时，建议仅以**向后兼容的可选诊断属性**补充：
- `FcFsmDiagnostics`（可选）：`PlateCount`、`CornerPerimeterFraction`、`SubspaceDimL/D/G`、`OrthogonalityErrorDG`、`ReconstructionRelativeError`、`SignedClosureErrorPercent`、`ConditionNumberEstimateKB`；
- `ClusterClassificationEnvelope`（可选，仅 $d \ge 2$ 簇填充）：`ClusterDimension`、`GlobalMinMaxPercent`、`DistortionalMinMaxPercent`、`LocalMinMaxPercent`、`TraceMeanGDLPercent`、`MaxBasisSpreadPercent`。
