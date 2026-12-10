# G3-R Resource Guard 第三轮定点修复

工作树为 `D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r`，分支为 `codex/g3-r`，审查基线为 `cd0f5b2d056e97c63ade258f709d9a055961ba7e`。本次 Windows x64 交付供原 N2 会话独立验收。Linux x64、macOS ARM64 为 NotRun。

## 十项修复与见证

|优先级|控制点|实测或检查|
|---|---|---|
|P1-1|ResourceGuard 按原矩阵及块阶数累计原对、缩放对、分块、转置、列主序及原生副本、双输出、IPC、辅助数组与查询工作区。外层预检及 Worker 实际查询后各检查一次。|同一 8 阶三对角对在 9,823、9,824、10,771 B 均零尝试、零发布。保守账本边界 23,663 B 拒绝，23,664 B 发布 1 根。|
|P1-2|直接 Run 在启动前核验 ABI 阶数、ld、两路实际 span 长度，按实际元素数量计费。接收端在读取输入载荷前校验数量，返回端在分配前校验输出长度。|65 和 63 个元素的两路输入合计仍为 128，逐路检查返回 rc=3，未创建 Worker。|
|P1-3|Tier 1、Tier 2、Tier 3I 两条原生调用路径分别将 rc=3/4 映射到资源拒绝。|隔离 C 固件在 Query 内请求无法满足的分配，得到 NULL，返回 rc=4。认证保留一次失败及返回码，零发布。|
|P1-4|同一阶段计时自 Query 前开始，覆盖查询、输出准备、Solve。单独 Query 也检查截止、取消及原生查询临时缓冲。|固件 Query 和 Solve 分别阻塞 5 s，100 ms 监督均终止 Worker。独立查询需 1,088 B，1,024 B 上限在启动前拒绝。|
|P1-5|创建后持有 OS 进程句柄；回收时等待退出，检查退出证据，无法确认时隔离客户端。父端与 Worker 自报超时都进入清理。|独立进程句柄证实阻塞查询的 Worker 已退出。故障注入拒绝确认退出时，WorkerReaped=false，回收时间为空，下一次请求零发布。|
|P2-1|整对或批次取较早的绝对截止；IPC 传递同一截止 ticks，父端在启动后、发布前校验。单次调用时长另用 Stopwatch。|0 ms、1 ms、运行中取消、批截止和后续健康请求通过。|
|P2-2|GC 与进程统计在同一受保护读取中获取；读数不可用时停止认证。|GC 观察器抛出异常后，预算检查返回 ProcessMemoryStatisticsUnavailable。|
|P2-3|STARTUPINFOEX 用 PROC_THREAD_ATTRIBUTE_HANDLE_LIST 只继承该次启动的标准句柄，在恢复前绑定并读回 Job 限额。|同时启动两个 Worker，父端关闭独立可继承测试管道的本地写端，两 Worker 均存活时读端即收到 EOF。|
|P2-4|专项预检两份必需输入，核对预登记的 28 个用例 ID，缺失或重复使验收失败。|缺档案对照返回 Blocked 和退出码 2。正式运行与另三次重复均 28/28。|
|P3|启动预筛估算、内核读回限额、Job 提交峰值、工作集分别记录。|32,768 B 冷、热用例均在创建前拒绝；16 MiB 对照的拒绝原因是工作集峰值超限。|

## 资源与生命周期

8 阶 DSYGVD 固定预留 22,000 B，查询得到工作区 1,664 B，合计 23,664 B。该值包含保守预留。专项逐项列出账本分量。5,200 B 拒绝路径的父端线程累计分配为 1,584 B。256 MiB 对照的内核读回为 268,435,456 B，Job 提交峰值 148,799,488 B，工作集峰值 41,246,720 B。16 MiB 对照的 Job 提交峰值为 11,931,648 B，工作集峰值为 37,908,480 B。

查询阻塞见证的 PID 为 48044。父端从进入调用起计，80.064 ms 收到阶段开始，名义截止为 180.064 ms，188.030 ms 触发超时，214.014 ms 终止函数返回，218.982 ms 完成退出确认。一次 Begin 对应一个 Query/Solve 阶段。回收失败见证注入的是退出确认失败；独立句柄另行观察到实际进程退出。

开发期间第一次专项 23/25，运行中取消后误隔离客户端。保留失败日志于本轮证据目录的 special.log。修复在启动时持有 OS 进程句柄，并在异常清理时等待正在运行的取消回调完成；修复后的正式与重复结果见 resource_guard_suite.json 及 repeat-1 至 repeat-3 日志。

## 可复核入口

Windows x64，.NET SDK 10.0.115，Git 2.51.2.windows.1，CPython 3.11.9，故障固件由 MSVC 19.52.37029.0 构建。在指定工作树执行，使用新的输出目录保存重放结果。

```powershell
$evidence = 'D:/00-Code/Animusphere-Evidence/G3-R-resource-guard-r3'
pwsh -NoProfile -File experiments/G3-R/resource-guard/run_resource_guard_verify.ps1 -OutDir "$evidence/acceptance"
pwsh -NoProfile -File experiments/G3-R/run_g3r_reproduce.ps1 -RepoRoot (Get-Location).Path -WorkDir "$evidence/release"
python -B experiments/G3-R/resource-guard/compare_endpoints.py "$evidence/release/full_run" D:/00-Code/Animusphere-Evidence/G3-R-resource-guard/n2_indep_crosscheck/endpoints.json
```

专项脚本构建隔离故障固件与 G3 Release 程序集。全量脚本依次运行 locked restore、Release build、dotnet test、原生探测、verify-abi、verify-g3r、certify-all、audit_g3r.py。端点脚本对本轮 192 个包络复算规范有理数字符串、向外舍入及完整有序流摘要，再与留存的 N2 独立证据比较。

## 验收结果与退出码

|命令或检查|结果|退出码|
|---|---|---|
|locked restore、Release build、dotnet test|292/292，零跳过，Release 构建零错误及警告|逐项 0|
|run_resource_guard_verify.ps1|28/28，另三次同二进制重复各 28/28|各 0|
|verify-resource-guard 指向缺失 G2 档案|Blocked，缺少 len_100.mat|2，预期拒绝|
|verify-abi、verify-g3r|33/33 ABI/故障；16/16 边界及原语；9 个原缺口回归通过|各 0|
|certify-all、audit_g3r.py|179 个 G2 输入哈希吻合，167 认证、7 正根不足、5 护栏拒绝，零假阳性；J 原对 10/10 加对照 1/1；两组 C-R 各发布 7 根|各 0|
|compare_endpoints.py|192 个包络，44,164 个有理端点逐序一致，9,120 个超过 80 字符|0|

G2 批次最高工作集 127,586,304 B，最高 Job 提交 228,413,440 B，独立原式残差最大 3.533e-15 以下。实际 J_Box_CC 原对全谱秩 96。端点 SHA-256 为 71350004a2c85c470a5dda57a802bd30c8f3528ce03582373439b8b9c6ae0298。

本目录中的 resource_guard_suite.json、mathematical_audit.json、endpoints.json 为本轮实跑摘要。sha256.csv 收录源码、摘要、日志和运行二进制的字节数及 SHA-256，仓库内源码按 Git 行结束符规范化前的本次工作树字节计算。外部清单 acceptance-files.csv 覆盖完整数学包络和专项证据，目录位于 D:/00-Code/Animusphere-Evidence/G3-R-resource-guard-r3。历史证据和冻结输入继续由原归档管理。
