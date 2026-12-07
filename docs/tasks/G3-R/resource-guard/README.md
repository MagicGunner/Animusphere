# Animusphere G3-R Resource Guard 定点修复交付报告

## 1. 基线与工作环境

- **工作树**：`D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r`
- **分支**：`codex/g3-r`
- **唯一签发基线**：`g3-r-resource-guard-base` = `b4ecf61192b071c847106e5798c4dfd0948f48c8`
- **对照 N2 第二轮报告**：`7b12819afa4c88a3d68f79f6c8f660a61004e361`（受测基点 `p3-b-n-r2` = `22d32ce0021a1462f170935a72e0c7558c6afb66`）
- **实测平台与 RID**：`win-x64`（.NET SDK `10.0.115` via `global.json` / 宿主 `11.0.100`，CPython `3.11.9`，NumPy `2.4.6`，SciPy `1.17.1`，python-flint `0.9.0`）
- **Linux x64 / macOS ARM64**：`Blocked / NotRun`（本机 `wsl.exe --list --quiet` 退出码 `1`，无 Linux/macOS 运行环境）
- **仓库外大证据目录**：`D:/00-Code/Animusphere-Evidence/G3-R-resource-guard`（新建独立目录，保留所有历史归档只读）

### 加载实物与版本 SHA-256 核验

| 实物 | 字节数 | 版本 / 说明 | SHA-256 |
|---|---:|---|---|
| Native ABI v1 DLL (`animusphere_g3_abi_v1.dll`) | 450,560 | win-x64, ABI `0x00010000`, OpenBLAS 0.3.30 + LAPACK 3.12.0（未修改 C 源码，原锁定二进制不变） | `3ae9916fbc5a97f6402967d11adb40b02a601e2051b41420ccdcfab676b44115` |
| Fault Fixture DLL (`animusphere_g3_abi_fault_fixture.dll`) | 11,776 | win-x64 故障注入固件（含 mode 31 5 s 阻塞调用） | `e93731be8dc9c1627858d0f6e646c3475227a8a9ca2718cf5279f846b843cf32` |
| G3 Release 程序集 (`Animusphere.Experiments.G3.dll`) | 471,552 | 修复后 Release 构建，0 警告 0 错误 | `388e2a042e9eaae7964987b6fa8544b884a6019502970b1e5f41a63df12b71fa` |
| Python 隔离环境解释器 (`env/Scripts/python.exe`) | 274,712 | CPython 3.11.9 venv | `21bb438c0d4a6f1f164b9a646f6ee000340185e5871180aec06db8d3f07c0082` |
| 基础 Python 解释器 (`C:/Python/3.11/python.exe`) | 103,192 | CPython 3.11.9 x64 | `5f7b89a612c9b8af1d6456cdfcd1dbe5ca630849e79aebced9bee9a6694952ec` |

---

## 2. 四项失败根因分析与最小修复方案

所有修复均限定在 C# 资源监督层（新增 `ResourceGuard.cs`，定点修改 `WorkerProcessHost.cs`、`OnlineCertifier.cs` 及 `Program.cs` 专项验证命令），**未修改任何生产求解器（`src/`）、公共契约、冻结基准、C ABI v1 源码/DLL 或已通过的五类数学算法实现**。

### R1：120 B 进程预算（标量 `K=Kg=[1]`，请求 1 根）
- **代码位置**：`OnlineCertifier.cs` Stage 0B（原 L188、L378、L789）
- **失败原因**：
  1. `n == 1` 标量路径在未受 Job 限制的父进程中直接运行（实测父进程 `PeakWorkingSet64 ≈ 37.4 MiB`），且 `Certify` 仅对 `n >= 2` 委托 worker，`CertifyInProcess` 中 `if (n >= 2 && !CheckManagedMemoryBudget(...))` 显式豁免了 `n == 1`；
  2. 认证发布前缺少终态进程内存检查，导致 `MaxExplicitFp64StageBytes = 120, MaxWorkerTreePeakBytes = 120` 仍发布 `PublishedCount = 1`。
- **原核算方式**：仅检查理论估算 `8*(6*1 + 7*1 + 2) = 120 <= 120`，完全忽略执行进程实际工作集/私有提交/托管堆。
- **最小修复**：
  - 在 `ResourceGuard.cs` 中建立 `ComputeScalarInProcessStageAccounting()`（120 B 逐项核算：原始输入 16 B + 缩放副本 16 B + 块与输出缓冲 88 B）与 `CheckCurrentProcessTreeBudget()`（实测 `WorkingSet64`、`PrivateMemorySize64`、`PeakWorkingSet64`、`GC.GetTotalMemory(false)` 最大值 + 计划阶段字节 <= `MaxWorkerTreePeakBytes`）；
  - 在 `OnlineCertifier.Certify` Stage 0B（进入认证前）对所有进程内路径（含 `n == 1`）强制执行进程预算检查；移除 `CertifyInProcess` 的 `n >= 2` 豁免，并在最终提交发布前（L794）再次校验进程内存预算。
- **对 ABI 与调用链影响**：零 ABI 变更；正常 `MaxWorkerTreePeakBytes = 512 MiB` 的标量及 `120 B` 阶段上限对照维持 `Certified`，`119 B` 阶段上限与 `120/120 B` 进程上限均在认证前零发布拒绝。

### R2：8 阶显式阶段 5,200 B 预算（对称三对角 `K`，`Kg=I`，请求 1 根）
- **代码位置**：`OnlineCertifier.cs` Stage 0B（原 L172、L190）与 `WorkerProcessHost.cs` `DirectInWorkerNativeAbiRunner.Run`（原 L1187）及 `IsolatedNativeWorkerClient.Run`（原 L453）
- **失败原因**：
  1. 旧公式 `8*(6*n^2 + 7*n + 2) = 3,536 B` 漏计了原生调用期间**同时存活**的 C shim 私有副本 `a_copy, b_copy`（`as_g3_abi_v1.c` L163–164）、C shim 临时输出 `out_tmp`（L165）、DSYGVD 特征值缓冲 `w_mu`（L233）、缩放变换矩阵与最小 LAPACK 工作区；
  2. 仅计入 N2 下界（调用方原始输入 + 固定 ABI 输入 + shim 副本 `6*8^2*8 = 3,072 B`，加调用方 `outArr` + shim `out_tmp` `2*1,488 = 2,976 B`）即已达 **6,048 B**，加上缩放变换（1,024 B）、`w_mu`（64 B）、IPC 传输（1,024 B）后固定预分配载荷达 **8,160 B**，再加上 DSYGVD 查询工作区 **1,664 B** 共 **9,824 B** >> 5,200 B；
  3. 此外 `OnlineCertifier.cs` 对 `NativeReturnCode.CapacityOrBudgetError (rc=3)` 原先执行了升级到 Tier 2/3，可能绕过阶段预算。
- **最小修复**：
  - 在 `ResourceGuard.ComputeNativeStageAccounting()` 中用 checked 整数逐项核算原始输入、缩放变换、ABI 固定输入、shim 副本（`a_copy, b_copy`）、调用方输出（`outArr`）、shim 临时输出（`out_tmp`）、shim 辅助缓冲（`w_mu`）、IPC 载荷及最小/实查 LAPACK 工作区；
  - 在 `OnlineCertifier.Certify` Stage 0B、`IsolatedNativeWorkerClient.Run`、`DirectInWorkerNativeAbiRunner.Run`（`QueryWorkspace` 之前与 `RunSolver` 分配之前双层拦截）及 `CmdRun` 中均实施分配前拦截；
  - `OnlineCertifier.cs` 遇到 `CapacityOrBudgetError` 立即返回 `RefusedResourceBudget`（禁止升级）。
- **对 ABI 与调用链影响**：零 C ABI/DLL 变更；`n=240` 时逐项核算总计 `7,418,080 B`（`7.07 MiB` << `32 MiB` 默认上限），192 对常规计算零回归；`n=8 @ 5,200 B` 在进入 worker / LAPACK 工作区分配前直接拒绝（`attempts=0`, `PublishedCount=0`）。

### R3：8 阶进程启动峰值（32,768 B 上限 vs 旧峰值 442,368 / 446,464 B）
- **代码位置**：`WorkerProcessHost.cs` `EnsureWorkerStarted`（原 L258–331）与 `WindowsJobObject`（原 L57–201）
- **失败原因**：
  1. 旧实现先调用 `Process.Start()` 拉起子进程，再事后调用 `AssignProcessToJobObject`，子进程在绑定 Job 前已执行并提交约 442–446 KiB 内存；
  2. 在 `MaxWorkerTreePeakBytes = 32,768 B` 连进程最小映像/运行时启动下限（冷启动镜像下限 `885,344 B`，空闲探针提交下限 `~9.5 MiB`）都无法满足的情况下，仍调用系统创建子进程，导致 `PeakJobMemoryUsed = 446,464 B > 32,768 B`。
- **最小修复**：
  - 在 `ResourceGuard.ComputePreLaunchWorkerCommitFloorBytes()` 中基于原生 DLL 文件尺寸、宿主进程镜像尺寸、OS 最小提交下限、实测空闲探针 `PeakJobMemoryUsed` 及计划显式阶段字节计算启动前不可回避提交下限；
  - 在 `EnsureWorkerStarted` 中：若请求上限低于启动下限，**先销毁任何更宽限额的缓存 worker**（杜绝宽限额继承），随后在调用 `CreateProcessW` **之前**结构化拒绝（`ProcessCreated=false`, `WorkerPeakJobCommitBytes=0 <= 32768`, `PublishedCount=0`）；
  - 当上限满足启动下限时，通过新增的 `WindowsSuspendedProcessLauncher` 以 `CreateProcessW(..., CREATE_SUSPENDED | CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT)` 创建挂起进程，在 **`ResumeThread` 之前**绑定 `WindowsJobObject`（`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | JOB_OBJECT_LIMIT_JOB_MEMORY`），并通过 `QueryInformationJobObject` 校验内核读回的 `LimitFlags=0x2200`、`JobMemoryLimit == requested` 及 `PreResumePeakJobCommitBytes <= requested` 后再恢复线程执行；保留 `_job` 与 `_handle` 内部字段签名兼容独立反射探针。
- **对 ABI 与调用链影响**：零 ABI 变更；`256 MiB` 对照通过且内核读回 `JobMemoryLimit = 268,435,456 B`；新增 `16 MiB` 中间上限实证内核硬限制生效（`PeakJobCommitBytes = 11.81 MiB <= 16 MiB` 且零发布）；`32,768 B` 见证（热缓存与冷启动）均在创建进程前拒绝且零提交。

### R4：100 ms 原生单次调用超时（fault mode 31，`SingleFp64TimeoutMs=100`, `FullPairTimeoutMs=18000`）
- **代码位置**：`WorkerProcessHost.cs` `DirectInWorkerNativeAbiRunner.Run`（原 L1176–1248）与 `TryCertifyInWorker`（原 L585–775）；`OnlineCertifier.cs` 4 处超时计算（原 L1270、L1401、L1866、L1902）
- **失败原因**：
  1. `DirectInWorkerNativeAbiRunner.Run` 完全忽略了 `timeoutMs` 参数；`TryCertifyInWorker` 仅监控 `FullPairTimeoutMs`（18 s），导致 fault mode 31 的 5 s 阻塞调用执行完毕后返回全零垃圾数据，进而触发 `DSYGVD (5.02 s) -> DGGEVX-N (5.01 s) -> ExactInvolution (5.05 s) -> Ball288 -> RefusedMathematical`（总耗时 15.21 s）；
  2. `OnlineCertifier.cs` 中 `Math.Max(100, ...)` 在剩余预算 <= 0 时错误兜底 100 ms，且 `SingleFp64TimeoutMs = 0 / 1` 未被执行。
- **最小修复**：
  - 在 `OnlineCertifier.cs` 新增 `ComputeNativeCallTimeoutMs()`，移除 `Math.Max(100, ...)`；`SingleFp64TimeoutMs <= 0` 或整对剩余 `<= 0` 时立即记录 `Timeout` 尝试并返回 `RefusedTimeout`（0 次原生调用，零升级）；
  - 在 `CmdCertify` 管道上引入帧协议（`CertFrameNativeStageBegin=10` / `CertFrameNativeStageEnd=11` / `CertFrameTimeout=3`）：遵循 B2 规则（不跨线程中断 Fortran/卸载 DLL），worker 在每次 `RunSolver` 前写入 `Begin(timeoutMs, op, n)` 并刷新；父进程据此挂起单次 `timeoutMs` 单调计时器，超时触发时立即调用 `TerminateJobObject` + `Kill(entireProcessTree: true)` + `WaitForExit` 终止并回收整个 worker 进程树与全部句柄，返回结构化 `RefusedTimeout`（`PublishedCount=0`）及单次 `Timeout` 尝试记录，彻底杜绝后续任何降级调用；
  - worker 侧在 `RunSolver` 返回后同步校验 `callElapsedMs > timeoutMs`，超时则丢弃输出并抛 `TimeoutException` 立即中止链条。
- **对 ABI 与调用链影响**：零 C ABI/DLL 变更；`fault mode 31 @ 100 ms` 从 15,211.5 ms 误判 `RefusedMathematical`（4 次尝试）修正为 ~220.9 ms 结构化 `RefusedTimeout`（1 次尝试、零升级、句柄全回收）；`SingleFp64TimeoutMs = 0 / 1`、预取消、运行中取消、批次截止及后续健康调用恢复全部通过。

---

## 3. 四项失败见证修复前后实测对照

| 见证项 | 修复前基线 (`b4ecf61`, `task-192.log`) | 修复后 (`budget.json` & `resource_guard_suite.json`) | 结论 |
|---|---|---|---|
| **R1** 标量 `120 B / 120 B` | `CertifiedFullSpectrum`, `pub=1`, `parentWS=37,429,248 B` | `RefusedResourceBudget`, `pub=0`, `attempts=0`, `alloc=4,752 B`, `observedParent=39,292,928 B > 120 B`（`119 B` 对照 `StageBytes:120>119` 零发布；默认树 `120 B` 阶段对照 `Certified pub=1`） | **PASS** |
| **R2** 8 阶阶段 `5,200 B` | `CertifiedFullSpectrum`, `pub=1`, `DSYGVD workBytes=1,664 B`, `alloc=1,339,272 B` | `RefusedResourceBudget`, `pub=0`, `attempts=0`, `alloc=1,464 B`, `elapsed=0.027 ms`, `StageBytes:9824>5200 (fixed=8160, minWork=1664; N2下界=6048)`（未进入 LAPACK 分配/执行） | **PASS** |
| **R3** 8 阶进程 `32,768 B` | `RefusedResourceBudget`, `pub=0`, **`WorkerPeakJobCommitBytes=446,464 B > 32,768 B`** (`44.8 ms`) | `RefusedResourceBudget`, `pub=0`, **`WorkerPeakJobCommitBytes=0 B <= 32,768 B`**, `ProcessCreated=false`, `RefusedPreLaunch=true`, 缓存宽限额 worker 已销毁 (`job=null`)；`256 MiB` 对照 `Certified pub=1`, `AssignedBeforeResume=true`, 内核读回 `JobMemoryLimit=268,435,456 B (flags=0x2200)`；`16 MiB` 中间上限内核强制 `peakJob=11,808,768 B <= 16,777,216 B` | **PASS** |
| **R4** 8 阶 fault mode 31 `100 ms` | **`RefusedMathematical`**, `pub=0`, **`attempts=4`**, **`wallMs=15,211.5 ms`** (`DSYGVD -> DGGEVX-N -> ExactInvolution -> Ball288`) | **`RefusedTimeout`**, `pub=0`, **`attempts=1` (`DSYGVD: Timeout`)**, **`wallMs=220.95 ms`**（`T0=0 ms -> T1_StageBegin=68.4 ms -> T2_Deadline=170.2 ms -> T3_Terminated=190.0 ms -> T4_Reaped=199.6 ms`, `NativeInvocationCount=1`, 零升级, `kernelJobAfterReap=null`） | **PASS** |

### 指标口径分层明细（单位：字节 / 毫秒）

| 指标类别 | 适用对象与测量区间 | R1 (`n=1`, 120/120B) | R2 (`n=8`, 5200B) | R3 (`n=8`, 256MiB 对照) | R3 (`n=8`, 32768B 见证) | 全批 192 对峰值 |
|---|---|---:|---:|---:|---:|---:|
| 算法 LAPACK 工作区 | 单次原生调用 `as_g3_query_v1` | `0 B` | 查询 `1,664 B`（未分配） | `1,664 B` | `0 B`（未拉起） | `<= 16 MiB` 限额内 |
| 显式 fp64 阶段总计 | 原始+变换+ABI+shim副本+双输出+辅助+IPC+工作区 | `120 B` | `9,824 B`（固定 `8,160 B`, N2下界 `6,048 B`） | `9,824 B` | `9,824 B` | `<= 7.42 MiB` (`n=240`) |
| 托管线程累计分配 | 单次 `Certify` 期间 `GC.GetAllocatedBytesForCurrentThread` 增量 | `4,752 B` | `1,464 B` | `197,496 B` | `2,864 B` | 按例记录于 `budget.json` |
| 原生映像静态下限 | Native DLL (`450,560 B`) + 宿主 EXE + OS 最小提交 | N/A | N/A | `875,520 B` | `875,520 B`（热下限 `9,483,872 B`） | `875,520 B` |
| Worker 工作集峰值 | `Process.PeakWorkingSet64`（子进程生命周期） | `0 B` | `0 B` | `41,394,176 B` (`39.48 MiB`) | `0 B`（未创建子进程） | `127,668,224 B` (`121.75 MiB`) |
| Win32 Job 提交峰值 | 内核 `QueryInformationJobObject.PeakJobMemoryUsed` | `0 B` | `0 B` | `148,721,664 B` (`141.83 MiB`) | `0 B`（未创建子进程） | `228,634,624 B` (`218.04 MiB`) |
| OS Job 实际限额 | 内核读回 `JobMemoryLimit` (`LimitFlags=0x2200`) | 父进程实测 `39.29 MiB > 120 B` 拒绝 | `536,870,912 B`（未入 worker） | `268,435,456 B` (`256 MiB`) | `null`（启动前拒绝，宽缓存已拆） | `536,870,912 B` (`512 MiB`) |

---

## 4. 完整回归验证与命令退出码

| # | 验证项 | 执行命令（摘要） | 退出码 | 结果 |
|---|---|---|---:|---|
| 1 | 锁定还原 + Release 构建 + 292 项单元测试 | `dotnet restore Animusphere.slnx --locked-mode` / `dotnet build -c Release --no-restore` / `dotnet test -c Release --no-build` | `0` | **292/292 通过**，0 警告 0 错误 |
| 2 | Resource Guard 17 项专项测试（R1–R4 + 取消 + 恢复） | `pwsh -NoProfile -ExecutionPolicy Bypass -File experiments/G3-R/resource-guard/run_resource_guard_verify.ps1 -OutDir D:/00-Code/Animusphere-Evidence/G3-R-resource-guard` | `0` | **17/17 通过**，0 失败 |
| 3 | G3-R 全量复现（33 ABI/故障 + 16 边界 + 179 G2 + 10+1 J + 2 C-R + 44,164 端点 + 5/5 盲测审计） | `pwsh -NoProfile -ExecutionPolicy Bypass -File experiments/G3-R/run_g3r_reproduce.ps1 -RepoRoot D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r -WorkDir D:/00-Code/Animusphere-Evidence/G3-R-resource-guard/g3r_regression -PythonExe <py>` | `0` | **全部通过**：33/33 ABI、16/16 边界、179/179 G2（167/7/5, 0 FP）、10+1 J、2/2 C-R、44,164/44,164 端点（0 截断）、5/5 静态盲测审计 |
| 4 | N2 第二轮独立交叉复核（`probes.ps1` + `verify.ps1` 192 对匿名捕获与独立对比 + `witness.py` + `endpoints.py` + `decision.py`） | 复用只读 N2 Round 2 独立观察器与冻结参考于 `D:/00-Code/Animusphere-Evidence/G3-R-resource-guard/n2_indep_crosscheck` | `0` | **`"windows": "Pass"`, `"failures": []`**；192/192 原矩阵匹配；`maxOriginalRL = [3.75e-12, 3.75e-12]`；`minFullMacRL = [0.9999999999973, 0.9999999999973]`；`maxFullAngleRL = [7.87e-9, 7.87e-9]`；`minFullClusterRankRatioRL = [0.6482, 0.6482]`；44,164 端点 `unmatched = 0`（含 9,120 个 >80 字符端点无损往返） |

---

## 5. 白名单与合规声明

- 仅修改白名单内文件：`ResourceGuard.cs`（新增）、`WorkerProcessHost.cs`、`OnlineCertifier.cs`、`Program.cs`、`experiments/G3-R/resource-guard/run_resource_guard_verify.ps1` 及 `docs/tasks/G3-R/resource-guard/` 交付证据。
- 未修改生产求解器（`src/`）、生产测试（`tests/`）、冻结基准（`benchmarks/`）、`.csproj`、依赖锁、CI、原生 C 源码/DLL 或历史报告/归档。
- 仅在 `codex/g3-r` 本地提交后停止，等待 Codex Astra 审查及 N2 第三轮独立验收；未推送、未合并 `master`、未解除安全锁、未启动 K。
