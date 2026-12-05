# Animusphere · FC-B 分类基准前置准备交付总览

- **工作性质**：研究与候选分类基准前置准备（`CandidatePreliminaryPendingFcReview`）
- **正式任务书与前置条件核查**：
  - 正式任务书 `docs/agents/FC-B.md`：**尚不存在**（已核查 `D:/00-Code/Animusphere/docs/agents/`）；
  - 上游研究任务 FC（`D:/00-Code/Animusphere-fc` @ `72267e76a9d9963efde9f77daab6a39bd73636db`）：**尚未经 Codex 独立审查**；
  - 因此本轮严格仅提交**可复现 MATLAB/Python 试验脚本、候选基准数据、SHA-256 校验清单、独立数值试验报告及分类验证方案**；**不批准任何生产分类算法，不修改生产源码（`src/`）、测试项目（`tests/`）、既有冻结基准（`benchmarks/fixtures/`）及其他任务工作树**。
- **独立工作树与分支**：`D:/00-Code/Animusphere-fc-b` · 分支 `codex/fc-b`
- **主仓库基点提交**：`725b1e3fdd36cf8fd63d088f6ca36f177f9287b3`（`docs: close P2 review and assign numerical validation`）
- **只读参考来源**：
  - FC 研究成果：`D:/00-Code/Animusphere-fc` @ `72267e76a9d9963efde9f77daab6a39bd73636db`（只读引用，零修改）
  - 上游 MATLAB CUFSM：`D:/00-Code/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（MIT 许可，全程只读，经 `git archive` 导出两份隔离临时副本运行）
- **试验与校验环境**：
  - OS：Windows 10/11 x64（`Windows-10-10.0.26300-SP0`）
  - MATLAB：`26.2.0.3386108 (R2026b)`，`PCWIN64`，单线程 `maxNumCompThreads(1)`，固定种子 `rng(0, 'twister')`
  - Python：`3.11.9`（纯标准库，零第三方数值包，独立完成双精度二进制夹具 Cholesky 白化复算）
- **ST170 生产状态与规范接口锁定**：
  - `st170ProductionStatus = "Unclassified"`
  - `st170IsEligibleForDesignCodeInput = false`
  - 严禁接入任何规范承载力验算。

---

## 一、核心校验与可复现证据摘要

| 核验项 | 结果 | 量化证据 |
|---|---|---|
| **既有 71 份冻结基准完整性** | **PASSED** | `benchmarks/fixtures/manifest.json` SHA-256 = `ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94`，71/71 零改动 |
| **上游 `cufsm-git` 只读核验** | **PASSED** | 运行前后 `HEAD = ab449cef8d05bb489df591d2e5b4e74571a793f5`，`git status --porcelain` 均为空 |
| **隔离两轮 MATLAB 导出复现** | **PASSED** | Pass 1（154.688 s，退出码 0）与 Pass 2（145.626 s，退出码 0），全部 **56 份确定性 JSON 与双精度二进制文件 100% 逐字节 SHA-256 一致** |
| **纯 Python 独立跨语言校验** | **PASSED** | 8 份无损 IEEE-754 双精度二进制夹具独立 Cholesky + 旋转重正交 MGS 复算，全部 8/8 通过；相对 MATLAB 最大占比差 **`2.209×10⁻⁹%`**，最大闭合误差 **`4.263×10⁻¹⁴%`**，最大正交误差 **`1.779×10⁻¹⁶`** |
| **SHA-256 候选清单覆盖率** | **PASSED** | `benchmarks/candidates/FC-B-v0/manifest.json` 共登记 **59 个文件**（8 组 JSON 算例 + 8 组共 48 份二进制/元数据夹具 + 独立校验报告 + 2 份运行/耗时日志） |

---

## 二、交付物清单与路径索引

### 1. 文档与方案（`docs/tasks/FC-B/`）

| 文件 | 内容说明 |
|---|---|
| [README.md](README.md) | 本交付总览、治理状态、复现命令与未执行/阻塞项 |
| [experiment-report.md](experiment-report.md) | 覆盖 8 大专题组的独立数值试验报告（含新增的精确圆角失效临界点、物理 3D 重根交叉簇、分离直段/圆角网格收敛、C-C/S-C 纯弯高阶反转与跨语言校验数据） |
| [classification-verification-plan.md](classification-verification-plan.md) | L0–L4 分层分类验证方案、容差体系、状态机门禁、反例必测集及候选基准晋升与 ST170 解锁前置条件 |

### 2. 可复现导出与独立校验脚本（`benchmarks/matlab/FC-B/`）

| 文件 | 内容说明 |
|---|---|
| [README.md](../../../benchmarks/matlab/FC-B/README.md) | 隔离两轮导出与安全复验说明 |
| [run_fcb_export.ps1](../../../benchmarks/matlab/FC-B/run_fcb_export.ps1) | PowerShell 隔离两轮执行入口（`git archive` 外部副本、两轮 MATLAB `-batch` 导出、触发 Python 校验） |
| [export_fcb_candidates.m](../../../benchmarks/matlab/FC-B/export_fcb_candidates.m) | 确定性 MATLAB 试验与候选导出核心（8 大专题组 + 8 份无损 IEEE-754 little-endian 双精度二进制夹具） |
| [finalize_fcb_manifest.py](../../../benchmarks/matlab/FC-B/finalize_fcb_manifest.py) | 纯 Python 标准库校验与清单生成器（冻结基准核查、双轮逐字节比对、纯 Python Cholesky 独立复算二进制夹具、写入 `manifest.json`） |

### 3. 候选基准数据集与 SHA-256 清单（`benchmarks/candidates/FC-B-v0/`）

| 路径 | 覆盖专题 |
|---|---|
| [manifest.json](../../../benchmarks/candidates/FC-B-v0/manifest.json) | 59 份候选文件 SHA-256 清单、治理声明、双轮一致性与跨语言核验汇总 |
| [independent_python_verification.json](../../../benchmarks/candidates/FC-B-v0/independent_python_verification.json) | 8 份二进制夹具的纯 Python 独立 Cholesky 白化投影与特征残差校验明细 |
| [cases/G1_open_section_ldg.json](../../../benchmarks/candidates/FC-B-v0/cases/G1_open_section_ldg.json) | 开口截面 L/D/G 模态（官方 `C_120X80X15X1`、圆角槽钢、Animusphere 规范单位派生例、节点/条带乱序反转不变性） |
| [cases/G2_sharp_closed_sections.json](../../../benchmarks/candidates/FC-B-v0/cases/G2_sharp_closed_sections.json) | 直角闭口截面（SHS `170×170×4`、RHS `100×200×4`、三角管 `dim(D)=0` 退化、传统 cFSM 崩溃反例） |
| [cases/G3_st170_r40.json](../../../benchmarks/candidates/FC-B-v0/cases/G3_st170_r40.json) | ST170×170 R40 大圆角闭口（`t=2,4,6 mm`，轴压、纯弯及三档标准化压弯 `r=0.5, 1.0, 2.0`，保持 `Unclassified`） |
| [cases/G4_corner_strip_identification.json](../../../benchmarks/candidates/FC-B-v0/cases/G4_corner_strip_identification.json) | 圆角条带识别（显式 `CornerStripIds` vs 漏传 vs 折角阈值启发式、`R=0..80 mm` 精细周长占比扫掠、官方纯圆管 `D100X1`） |
| [cases/G5_mixed_gd_modes.json](../../../benchmarks/candidates/FC-B-v0/cases/G5_mixed_gd_modes.json) | Mixed G+D 混合模态（ST170/SHS 纯弯菱形错动运动学验证、受约束 `curveG` 最高 4.085× 高估及 `curveD` 奇异零矩阵证据） |
| [cases/G6_mesh_and_term_convergence.json](../../../benchmarks/candidates/FC-B-v0/cases/G6_mesh_and_term_convergence.json) | 网格与纵向展开项收敛（直段/圆角分别 4 级加密、S-S/C-C/S-C `m=1:3..1:16` 项集收敛、稀疏项 `m=[1,3,5]`） |
| [cases/G7_cluster_rotation_invariance.json](../../../benchmarks/candidates/FC-B-v0/cases/G7_cluster_rotation_invariance.json) | 重根簇旋转子空间不变性（同类对称二重根 ST170 `L=6000` & SHS `a=200`；二分法定位物理 3D 跨类交叉簇 `a*=1229.5586 mm` 及随机 $O(3)$ 旋转试验） |
| [cases/G8_energy_projection_and_closure.json](../../../benchmarks/candidates/FC-B-v0/cases/G8_energy_projection_and_closure.json) | fcFSM 能量投影与数值闭合误差（`L=100..60000 mm` 8 个数量级条件数扫掠、多纵向项 C-C/S-C 及非平凡约束矩阵 `R` 官方 `A5`） |
| `binaries/<8 fixtures>/*.bin` + `meta.json` | 8 份无损小端 IEEE-754 `float64` 列主序矩阵夹具（`K_B`, `Kg_B`, `J_B_GD`, `J_B_D`, `modes_free`） |
| [logs/matlab_runs.json](../../../benchmarks/candidates/FC-B-v0/logs/matlab_runs.json) · [logs/timing_benchmark.json](../../../benchmarks/candidates/FC-B-v0/logs/timing_benchmark.json) | 双轮 MATLAB 执行记录与隔离耗时对标数据 |

---

## 三、复现命令

```powershell
pwsh -NoProfile -File D:\00-Code\Animusphere-fc-b\benchmarks\matlab\FC-B\run_fcb_export.ps1 `
    -CufsmRoot D:\00-Code\cufsm-git `
    -RepoRoot D:\00-Code\Animusphere-fc-b `
    -OutputDir D:\00-Code\Animusphere-fc-b\benchmarks\candidates\FC-B-v0 `
    -AllowRepoOutput
```

---

## 四、未执行项与阻塞项

- **Blocked（前置条件未满足，按规则停止于候选准备）**：
  1. **Codex 独立审查任务 FC**：尚未完成，因而本轮不批准任何生产分类算法，不晋升候选基准为冻结预期。
  2. **正式任务书 `docs/agents/FC-B.md` 与任务 B 契约审定**：尚未发布，本轮不修改 `src/Animusphere.Cufsm/Contracts/AnalysisContracts.cs` 或任何生产项目文件。
  3. **ST170 解除 `Unclassified` 与规范对接**：仍缺少独立三维壳有限元模型复核、全量 969 工况普通 FSM 验收及工程师人工审定，保持锁定。
- **NotRun（超出本轮范围）**：
  - C# 生产分类器实现与 xUnit 集成测试（留待 FC 审定、正式任务书签发及 K/N2 就绪后执行）；
  - 独立壳有限元软件（Abaqus/ANSYS/开源壳单元）建模复核（已纳入 [classification-verification-plan.md](classification-verification-plan.md) 的 L3 必过门禁）。
