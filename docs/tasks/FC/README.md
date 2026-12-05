# Animusphere · 任务 FC（闭口 fcFSM 模态分类研究）交付总览

- **任务状态**：Completed（仅研究、源码审计、数值试验与后续技术/验证设计；未实现生产代码，未修改白名单外任何文件）
- **分支与工作树**：`codex/fc` · `D:/00-Code/Animusphere-fc`
- **基线提交**：`725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`（`docs: close P2 review and assign numerical validation`）
- **修改白名单**：仅 `docs/tasks/FC/`（严格遵守 [NEXT_TASKS.md](../../NEXT_TASKS.md) 与 [FC.md](../../agents/FC.md)）
- **只读上游源码**：
  - `D:/00-Code/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（MIT 许可，零改动）
  - `D:/00-Code/pyCUFSM` @ `7e5a25aedff60ea23d76cd64f3d82bede43131fe`（LGPL-3.0 许可，零改动，已确认不含 `fcFSM`）
- **试验环境**：Windows x64（`PCWIN64`），MATLAB `26.2.0.3386108 (R2026b)`，`maxNumCompThreads(1)`，`rng(0,'twister')`；执行工具模型：Gemini 4 Neon（High，替代文档所列 Astra high 的同等级可用模型）

---

## 核心结论速览

1. **普通 FSM 求解与自动模态分类严格解耦**：普通 FSM 在闭口截面上的数值瓶颈是广义特征值谱认证（见 P2 审查与 [ADR-0006](../../adr/ADR-0006-p2.md)），而非模态分类理论；FC 研究无求解器发布权，也不阻塞普通 FSM、特征曲线或真实三维振型显示。
2. **传统 cFSM 不可用于闭口及大圆角截面**：上游 `cufsm-git` 与 `pyCUFSM` 仅实现 2004–2010 年开截面运动学 cFSM，在闭口方管上 `cutwp_prop2` 返回 `wn = NaN`、`base_properties` 错给 `ndm = 0`、`base_column` 直接抛出 `MATLAB:badsubscript` 崩溃；且圆角离散会引发折角主节点爆炸。
3. **fcFSM 力学完备性及第四列真相**：fcFSM 通过平面内平板均布力 $J_{GD}$、自平衡畸变面力 $J_D$ 与真实刚度矩阵 $K_B = R^T K R$ 构造精确 $K_B$-正交的完备直和 $\mathcal{S}_L \oplus_{K_B} \mathcal{S}_D \oplus_{K_B} \mathcal{S}_G$，**不存在传统 cFSM 的 Other（O）子空间**。`stripmain_fcFSM.m` 第四列 `100 - (G%+D%+L%)` 仅为**数值闭合误差**，严禁标注或解释为 Other 模态。
4. **ST170×170 R40（$\rho_c = 39.84\%$）的可行性与工程边界**：
   - 显式传递 `CornerStripIds` 排除圆角条带后（$n_{\text{plate}}=4, \dim G=3, \dim D=1$），轴压工况下短波局部（`L=100%`）、唯一菱形剪切畸变（`D=99.9%`）与长波整体（`G=99.7%–99.997%`）分离清晰，且在 `4×4 / 8×8 / 12×12` 网格加密下严格收敛不变；
   - 若不排除圆角（`cornerStrips=[]`），局部屈曲被网格依赖地误判为 `59.3%–69.7% D`，**必须硬禁止**；
   - 在外圆角增大至 $R \ge 60\text{ mm}$（$\rho_c \ge 64.5\%$）及纯圆管上，fcFSM 平板力假设退化失效，不适用；
   - **纯弯中长构件（$L = 2000\text{–}9000\text{ mm}$）的 `G=53%–85% + D=14%–47%` 经位移场验证为真实的闭口侧向-菱形剪切畸变耦合（racking）模态**，同时受约束纯畸变 $C_D^T K_g C_D = 0$ 退化、受约束纯整体 `curveG` 高估临界弯矩达 2.17 倍——故必须支持 `Mixed (G+D)` 状态，严禁强行单标签化或用受约束曲线替代普通解；
   - 在未完成独立三维壳有限元模型复核及全量 969 工况验证前，ST170 生产输出必须保持**“未分类（Unclassified）”**且 `IsEligibleForDesignCodeInput = false`。
5. **S-S / C-C / S-C 与重根簇门禁**：fcFSM 经 $K_B$ 自动处理 C-C、S-C 纵向项耦合且保持精确 $K_B$-正交（最大误差 $\le 8.38\times 10^{-9}$），但 C-C/S-C 纵向项截断会令主导分类从 `G=96.6%` 直接反转至 `L=100%`；异类重根簇内旋转可使 G/L 占比摆动超 56 个百分点，C# 实现必须内建簇不变谱检验。
6. **后续 C# 移植推荐算法**：采用 **Cholesky 白化 $K$-正交投影（$K_B = L_K L_K^T$）**，无需构造 $O(n^3)$ 巨型 $C_L$ 矩阵、无反斜杠 ill-conditioning 问题，实测在 $L=30000\text{ mm}$（$\kappa(K_B)=4.88\times 10^{11}$）下将闭合误差从 $-3.50\times 10^{-5}\%$ 降至 **$-7.11\times 10^{-14}\%$**（提升 9 个数量级），并消除原 MATLAB 35 处复根与伪根缺陷。

---

## 交付文档与证据索引

| 文件 | 用途说明 |
|---|---|
| [research-report.md](research-report.md) | 主研究报告（系统覆盖 9 大研究议题、理论/实现/验证三层区分、C# 技术路线与独立验证方案、文献与许可记录） |
| [formula-source-map.md](formula-source-map.md) | 数学公式与 `SecAnal_fcFSM.m` / `stripmain_fcFSM.m` / `cFSM` / `pyCUFSM` 逐行源码映射及 6 项上游缺陷清单 |
| [evidence-and-counterexamples.md](evidence-and-counterexamples.md) | 数值试验完整配置、A–E 组量化结果表、5 类核心反例与三层能力适用范围矩阵 |
| [scripts/run_fc_experiments.m](scripts/run_fc_experiments.m) | 可复现 MATLAB 主试验脚本（只读访问 `cufsm-git`，覆盖 A–E 五组试验） |
| [scripts/verify_cholesky_and_racking.m](scripts/verify_cholesky_and_racking.m) | 可复现补充试验脚本（ST170 纯弯 G+D 菱形错动位移实证 + Cholesky 白化算法精度与速度对标） |
| [evidence/fc_experiments_results.json](evidence/fc_experiments_results.json) | 完整机器可读 JSON 数值证据（含元数据、上游哈希、35 处上游异常标记、全部模态数据与反例探针） |
| [evidence/fc_experiments_summary.tsv](evidence/fc_experiments_summary.tsv) | 158 行全工况首阶模态汇总表（TSV） |
| [evidence/fc_cholesky_and_racking.json](evidence/fc_cholesky_and_racking.json) | ST170 纯弯位移分解与 Cholesky 白化对标 JSON 证据 |

---

## 阻塞项与未执行项记录

- **NotRun（按任务书边界有意未执行）**：
  - 独立三维壳有限元软件（Abaqus/ANSYS/开源壳单元）交叉验证 ST170（留待独立验证任务 FC-2）；
  - C-F、C-G 端部边界（超出 Animusphere v1 三端部范围）；
  - C# 生产代码修改与契约扩展（不在 FC 修改白名单内，留待 FC-B 与 FC-1）。
- **Blocked（环境或上游依赖限制）**：
  - 规范承载力临界值对接规则（须待独立壳模型复核及工程师人工审定，当前保持锁定）；
  - MATLAB R2026b 无内置 OpenJDK，脚本 SHA-256 计算已改用 Windows 原生 `certutil -hashfile` 实现，无功能阻塞；
  - 文献 [4][9][10] 的具体卷期页码未离线获取，已在文献表中明确注明，不编造页码。
