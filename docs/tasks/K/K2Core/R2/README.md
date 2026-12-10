# K2-R2 Core · Windows x64 内部轴压试算

工作树 `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r2-core`，分支 `codex/k2-r2-core`。开工时 `git status --short --branch` 只有分支行，HEAD 为 `df426b4fab5aa92f8695998e708ca51272ba62ee`。下列证据均取自本地实现提交 `4c4b9afaa247ff9a08aadbd4e7ef2d2e1ef4cd30` 的 Release 构建。

## 准入和执行

内部服务校验尖角等翼缘、等卷边、等厚的开口 C 型预设。外尺寸 H/B/D/t 的闭区间依次为 100–180、50–100、12–25、0.80–2.00 mm，B/H 为 0.30–0.85，D/B 为 0.12–0.35。每板等分 3–6 段，半波长 40–6000 mm，每次 2–16 点，须严格递增。每个半波按 S–S、m=1 组装。材料 E=210000 MPa、ν=0.30，G 由各向同性关系给定。作用于形心的 N 压正，Mx=Mz=0。以本次网格计算 A，要求 |N/A−1 MPa| ≤ 1e−12 MPa，过期轴力返回 `K2.NotSupported`。λ 无量纲，Ncr=λN。

网格按外部 ID 遍历唯一的有向开链，检查每条边的区域、端点、全自由标识、厚度及材料。从当前中线恢复外尺寸，长度及按长度表示的比例边界容差为 1e−12 mm，与预设生成的对应端点容差为 1e−10 mm。校验模板版本、网格 SHA 和冻结输入 SHA 后，直接用原输入节点和条带顺序组装。生产 / 内部服务分别注册，内部入口使用原单 Worker、整批时限、冻结认证、逐根左右回代及整簇发布。

## 同网格物理对标与数值认证

MATLAB 26.2.0.3386108 (R2026b) 在锁定 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 的隔离归档上运行普通 FSM。两组新截面的参考轴力分别为 192.64 N 和 824 N。MATLAB 独立从 H−t、B−t、D−t/2 构造中线并调用 `stripmain`，另用 CUFSM 单元函数组装 K/Kg。按物理坐标、定向条带、材料、荷载和自由度映射核对后再比较矩阵与特征对。新算例多取至第 16 根，用于核实请求十根时的边界。R2 每个发布根均检查相对误差 ≤ 0.1%，原矩阵左右残差各 ≤ 1e−8，孤立模态 MAC ≥ 0.999。矩阵 Frobenius 相对差上限为 1e−12。表中根差为相对值。

| 对照 | 长度点 / 发布根 | 最大最低根差 | 最大右 / 左残差 | 最小孤立 MAC |
|---|---:|---:|---:|---:|
| R1 上游及两种编辑器厚度，各七点 | 21 / 210 | 6.082e−8 | 7.3573e−15 / 7.3573e−15 | 0.999999999999999 |
| R2 两个截面，各三种网格、三个长度 | 18 / 180 | 6.6353e−8 | 6.7657e−15 / 6.7657e−15 | 0.99999999999984 |

R2 所有发布根的最大相对差为 6.6353e−8。K、Kg 的最大相对差分别为 1.9583e−16、3.3333e−16。R2 物理样本中的 180 根均为孤立模态。R1 解析重根回归请求两根、发布三根，二重簇维数 2，最大主角 0 rad。每点矩阵摘要与冻结认证信封核对，独立 MATLAB 矩阵上的右残差另列。见 [R1 逐点](evidence/r1-points.csv)、[R1 逐根](evidence/r1-roots.csv)、[整簇回归](evidence/r1-boundary-cluster.csv)、[R2 逐点](evidence/r2-points.csv)及 [R2 逐根](evidence/r2-roots.csv)。

## 网格加密

以 n=6 的最低模态为起点，依次在 n=4、n=3 的独立 CUFSM 前 16 个向量中取最高 MAC，并核对反向匹配。每块板取 48 个相同物理位置的中点，切向、纵向位移按线性插值，法向按含局部斜率的三次 Hermite 插值，以弧长加权。六个波长的 12 次匹配均双向一致，各网格均为模态 1，跨网格最小形状 MAC 为 0.9999448。表中差值以较细网格根为分母。[加密逐支记录](evidence/r2-refinement.csv)

| 外尺寸及厚度 mm | a (mm) | λ，n=3 | λ，n=4 | λ，n=6 | n=4 对 n=6 |
|---|---:|---:|---:|---:|---:|
| 100×60×12×0.80 | 40 | 108.19615 | 108.06428 | 107.99855 | +0.0609% |
| 同上 | 375 | 172.21400 | 171.83044 | 171.57034 | +0.1516% |
| 同上 | 4800 | 22.12882 | 22.06424 | 22.01809 | +0.2096% |
| 180×95×25×2.00 | 75 | 199.02807 | 198.77107 | 198.64475 | +0.0636% |
| 同上 | 950 | 236.52725 | 236.21573 | 235.99761 | +0.0924% |
| 同上 | 6000 | 45.81185 | 45.68734 | 45.59833 | +0.1952% |

这六个点中，n=3 的同支根比 n=6 高 0.1830%–0.5029%。初扫可用 n=3，关注控制值时建议用 n=6 并与 n=4 同支复核。两组长波点从 n=4 加到 n=6 仍相差约 0.20%。n=6 是本轮已测上限，连续体收敛精度待另行验证。

## 最大工作量与拒绝

180×95×25×2.00 mm，n=6，31 节点、30 条带、124 自由度。通过编辑器生成含 40 和 6000 mm 两端点的 16 个对数半波长。桌面内部服务从冻结输入完成 16/16 点、160 个模态，计时含准入、Worker 打开、组装、认证及返回，共 2993.38 ms，最大逐根残差 1.0385e−15。在第二点组装进度触发取消，仅返回 Cancelled，无可绑定结果；同服务随后完成最大扫描。沿用冻结 G3-R `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`、原生 SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。原阶数上限 240，Worker 树上限 512 MiB，单原生调用 / 矩阵对 / 批次时限为 10 / 120 / 7200 秒。[最大批次计时、逐点结果与运行清单](evidence/maximum-run.json) · [取消](evidence/cancel.json) · [过期轴力拒绝](evidence/stale-force.json) · [生产锁及预算](evidence/production-and-budget.json)

## 命令、退出码与文件

平台 Windows 10.0.26300 x64，SDK 10.0.115，VSTest 18.0.2。最终 12 条外部命令均退出 0。锁定还原、Release 构建（0 警告、0 错误）、全量测试（338 通过、0 失败、0 跳过）、生产锁核验、R1/R2 实际服务及 MATLAB 三个批次均通过。26 项域测试覆盖尺寸、比值、细分、波长、节点约束、条带方向、非均匀厚度、外部 ID 重排与错误摘要。开发中首次构建因自检进度属性名和命名空间错误退出 1，修正后从上述提交全量复跑。[完整命令及退出码](evidence/commands.jsonl)

从任务树根运行下列脚本。输出包含 TRX、服务观测、原矩阵、模态向量、独立 MAT、完整对照表和命令日志。归档收录 62 项，已读取解压数据并核对每项字节数及 SHA-256。[复跑脚本](Verify-R2.ps1) · [原始观测包](evidence/observations.zip) · [包内清单](evidence/observations-manifest.csv) · [证据文件摘要](evidence/files-sha256.csv)

~~~powershell
$out = Join-Path $env:TEMP ('Animusphere-K2R2-' + [guid]::NewGuid())
./docs/tasks/K/K2Core/R2/Verify-R2.ps1 -NativeDirectory 'D:/00-Code/Animusphere-Evidence/releases/K1-Integration-273dc71-win-x64/Editor/native/win-x64' -OutputDirectory $out
~~~

实现文件为 Analysis/K2VerificationDomain.cs，Bootstrap 下的 InternalFsmAnalysisService.cs、K2CertifiedPoint.cs、K2CoreCheck.cs、K2CoreCheck.Parameterized.cs、Program.cs，以及 K2Core/K2VerificationDomainTests.cs。独立导出、对照、加密、复跑脚本和新证据均在本目录。用 `git diff --name-status df426b4fab5aa92f8695998e708ca51272ba62ee HEAD` 可列出交付的全部文件。

本轮交给总控的是 Windows x64 Core 内部验收结果。最终交付 EXE 的手动录入、曲线与同源三维、保存重开及编辑失效验收由 UI 集成接续，本轮 NotRun。干净 Windows 客户机、Linux x64、macOS ARM64 为 NotRun。工程适用范围及 B/B-K 准入待签署。
