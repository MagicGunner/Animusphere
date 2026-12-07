# G3-R Resource Guard · 定点修复任务书

## 签发配置

- 执行方 Antigravity / Gemini Pro High。后续由原 Codex N2 会话独立验收。
- 复用工作树 `D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r`，分支 `codex/g3-r`。
- 唯一签发基线 `g3-r-resource-guard-base` = `b4ecf61192b071c847106e5798c4dfd0948f48c8`。开工前核对注册路径、分支、工作区干净状态、HEAD 及标签解引用。发现差异先报告并保留现场。
- N2 第二轮独立报告固定在 `7b12819afa4c88a3d68f79f6c8f660a61004e361`，受测基点 `p3-b-n-r2` = `22d32ce0021a1462f170935a72e0c7558c6afb66`。从该报告提交只读取得 `docs/tasks/N2/round-2/{README,reproduce}.md`、`benchmarks/reports/N2/round-2/{budget,decision,archive}.json` 及独立探针 `tests/Animusphere.Cufsm.Tests/N2/round-2/`。例如 `git show 7b12819afa4c88a3d68f79f6c8f660a61004e361:docs/tasks/N2/round-2/README.md`。
- 原始第二轮归档 `D:/00-Code/Animusphere-Evidence/N2/22d32ce-round-2-win-x64-9874e19c` 只读。总控复核 1,137 个载荷文件，`all-files.csv` SHA-256 为 `9032987f5fc8ab32e42024dd530bd6904d57332ea116401f913156aae3e93d92`。首轮报告及归档同时保留。

## 四项失败见证与验收

先以原样输入、原预算、相同故障模式重放失败，再在修复提交上对照。继续执行 [B2 原预算与 ABI 约定](../tasks/B2/abi.md)及 [G3-R 原回归标准](G3-R.md)。

| 原始见证 | 通过条件 |
|---|---|
| 标量 `K=Kg=[1]`，请求一根，显式阶段与进程上限均为 **120 B** | 进程预算须覆盖实际执行路径，包含标量。无法保障上限时在认证前结构化拒绝，复验 119 B 对照及 120/120 B 见证。见证不得因在父进程执行而发布一根。单独核算显式浮点活跃缓冲、托管累计分配及进程峰值。 |
| **8 阶**，K 为对角 4、副对角 1 的对称三对角，Kg=I，请求一根，显式阶段 **5,200 B** | 将同时存活的原始输入、矩阵变换、ABI/shim 副本、输入输出、IPC 与 LAPACK 工作区纳入逐项预算。记录查询值 1,664 B 和原有显式有效载荷至少 6,048 B 的证据。在首次超额分配前拒绝，探针须证明该见证未进入 LAPACK 工作区分配或执行，发布数为零。 |
| 同一 8 阶输入，进程上限 **32,768 B**，旧启动峰值 **442,368 B** | 在工作进程运行前建立有效限制，无法保障连启动在内的上限时须在拉起前拒绝。记录启动时间线和进程是否创建，校验内核读回的 JobMemoryLimit，单列算法工作区、原生内存、worker 工作集峰值和 Job 提交峰值。失败后零发布，预算不得由较宽的缓存 worker 继承。 |
| 同一 8 阶输入，fault mode 31，原生单次 **100 ms**、整对 **18 s** | 单次截止触发立即作废并终止当前调用，按超时返回结构化失败且发布数为零。记录调用发起、截止、终止与回收时刻及调用次数，证明未进入随后的 DGGEVX-N、对合或其他降级路径。验证资源释放、后续健康调用和既有取消语义。 |

逐项验证托管分配、原生分配、工作进程峰值及 OS Job 实际限额，注明各指标的单位、测量区间和适用对象。检查创建、绑定、预取消、运行中取消、单次与批次截止、终止、等待回收和资源释放。任何超额、超时或无法证实资源边界的调用均零发布。禁止提高阈值、用遥测代替实际限额、靠算例名触发保护。通过的四类数学修复保留，特征值求解算法、向量认证判据、簇和端点判据维持原状。

## 文件白名单

- `experiments/G3/src/Animusphere.Experiments.G3/` 内的 `WorkerProcessHost.cs`、`OnlineCertifier.cs`、`NativeAbiV1.cs`、`DenseVerificationMath.cs`、`Program.cs`、`AbiAndCounterexampleSuite.cs`，限资源预记账、进程监督、状态传递及验证调用点。可新增同目录下专用于资源监督的 `ResourceGuard.cs`。
- `experiments/G3/native/as_g3_abi_v1.c` 仅可在直接解决预算见证所需时修正内部内存核算或分配时点。保持三函数接口、头文件、导出表、结构布局、版本及调用约定。若有原生实现变更，按锁定供应链重建 DLL 并复验证据。
- 仅新增 `experiments/G3-R/resource-guard/` 和 `docs/tasks/G3-R/resource-guard/` 内的复现器、专项测试和交付证据。其他路径只读，包括历史报告、冻结基准、独立观察器、生产求解器、公共 ABI、项目文件、CI 及其他任务工作树。

## 回归、交付与停止点

四项资源专项测试通过后，在修复 SHA 上实跑锁定还原及 **292/292 Release、33/33 ABI/故障、16/16 边界**。复用独立 N2 参考做 **192/192** 原始矩阵交叉复核，覆盖 179 个 G2、10 个 J 原对、1 个对称对照及 2 个 C-R，并核对 **44,164** 个完整有理端点、逐个解析、往返及二进制外包围。维持原矩阵 SHA、谱计数、最低正根、最终左右列残差、完整簇和空间门槛。Linux x64 与 macOS ARM64 按实测记状态。

在新临时目录复现，验证实际加载的 Native DLL、Fault DLL、Python 环境及源文件的版本和 SHA-256。交付四个原始失败对照、修复结果、资源测量与强制限制证据、完整命令和退出码、环境与 RID、新提交的完整 Git SHA 及逐文件 SHA-256 清单。大证据存新的仓库外目录，保留原归档。仅在 `codex/g3-r` 本地提交后停止，等总控签发新受测 SHA 给原 N2 会话；N2 通过后方可安排 B 生产准入。禁止启动 K、合并 master、解除安全锁或做生产接线。
