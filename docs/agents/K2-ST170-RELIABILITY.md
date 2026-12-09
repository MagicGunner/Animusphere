# K2-ST170-RELIABILITY · ST170 数值可靠性修复

P3 于 2026-12-09 签发给数值 Core。复用 `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-st170-core` 的 `codex/k2-st170-core`，开工 HEAD `d4a9dc4e41a27ef4841a4c8df1005f21f95f47db`，原候选源码 `22e7c8dbb3d93f9e6756fe4d240ce47a148500a9`。Core 使用 GPT-6.2 Astra / High，复杂数学按需升级 Extra High。总控和 UI 使用 Sol / High。新增验证使用[新机工具链](../DEV_ENVIRONMENT.md)。

## 首批见证与修复范围

| 项目 | 定点执行与验收 |
| --- | --- |
| 61 个纯压 ComplexSpectrum | 先复现 `axial-t4-s1-i0`，t=4 mm、直段 1 段/每角 2 弦、S–S、m=1、a=40 mm、48 阶。归档 K/Kg 相对 Frobenius 不对称量约 1.51e−18 / 7.15e−20，Ball288 的 2×2 判别式约 −3.106e−41。由单元积分、坐标变换、装配和约化逐层定位首处分歧。如需修改成对装配项，提交物理和代数依据以及新旧矩阵指纹。未经认证的点继续拒绝并保留零发布模态。禁止入口静默平均、删根或拆丢重根。 |
| 32 个固定轴力 InitialIndeterminate | 先复现 `fixed1-t4-s1-i0` 与 `fixed-1-t4-s1-i0`，同网格同长度，N₀=±23706.861075119 N。历史 32 点均在预载全谱阶段为 `Block0Failed(ComplexSpectrum)`。对照正负载各自唯一通过的 i=1（a≈56.484754 mm）。分别保留 `(K, Kg_fixed)` 与 `(K−Kg_fixed, Kg_variable)` 的矩阵、诊断和资源信封。回归稳定、初态失稳、恰临界、跨 1、无正根、N₀ 固定及可变参考尺度。独立实谱和 Cholesky 仅作定位证据。 |
| 大圆角截面网格收敛 | R40、t=2/4/6 mm 从 1/2、2/4、3/6 开始。原纯弯 2/4→3/6 的最低系数仍变动 5.90%/4.73%/3.71%，轴压各档最低采样点在 10000 mm 长波端。筛查 4/8、5/10，名义 192、240 阶，以实际约化阶数为准。核对最低分支、完整最低子空间和共同弦上位移。网格与半波长采样分别验证，网格连续两次 ≤0.5% 方可记为收敛。端点、缺根、预算中止据实记录。 |
| 阶数及预算 | 保持 240 阶、LAPACK 工作区 16 MiB、显式 FP64 32 MiB、Worker 树 512 MiB、单次 FP64 10 s、单对 120 s、扫描 3 min、取消宽限 1 s。测试 240 阶边界、6/12 名义 288 阶和默认 8/8 实际 256 阶在大矩阵分配前拒绝。逐阶段记录耗时、工作区、Worker/Job 峰值及整点/整扫墙钟时间。验证在途取消和超时无部分发布。禁止静默降网格或调高冻结上限。 |

## 责任与交付

- 沿用 [Core 白名单](K2-ST170-CORE.md)。写入限相关 Analysis、复现定位后的 Geometry/Loading/MatrixAssembly、`Desktop/Bootstrap/InternalFsmAnalysisService.cs` 的闭口准入和调用、任务专名测试与 `docs/tasks/K/ST170`。如果证据指向冻结 G3-R 缺陷，提交最小原对另案审定。冻结 ABI、生产 DLL、共享契约、基准和生产锁沿用原签署。
- 原始见证和矩阵位于 [首包证据](D:/00-Code/Animusphere-Evidence/K2-ST170/3ab1fd7-core-run1) 的 `actual`、`raw-qz`、`final`。新证据写 D 盘新目录。使用冻结 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 隔离副本逐点独立对照。同网格有效根相对差 ≤0.1%，原矩阵左右残差 ≤1e−8，孤立 MAC ≥0.999，完整簇同维且最大主角 ≤1e−6 rad。
- 先提交三见证定位与可复现命令，再逐条核对原 61+32 个拒绝和原 51 个纯弯通过样例。交付基点与修复 SHA、原始输入和矩阵哈希、每点真实状态、原向量、收敛证据、资源记录、锁定 Release 回归。扩大候选范围由 P3 从实际 Windows EXE 另行独立验收。闭口继续标记 Unclassified。
