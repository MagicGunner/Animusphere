# N2-R3 退回的两个 P1

修复基线为 230baa09e08ce9558aecd161b09be7abccb692ea，分支为 codex/g3-r。复用 N2 的原观察器、8 阶输入、私有堆分配及阻塞固件。开发证据保存在 D:/00-Code/Animusphere-Evidence/G3-R-n2-r3-final，N2 原证据目录为 D:/00-Code/Animusphere-Evidence/N2/a882066-round-3-win-x64-7cbf4cdc。此次开发重放与第四轮独立验收分别记录。

## P1-5　隔离和显式恢复

旧版本对两个独立 Worker 实例重复产生相同序列：8 阶超时零发布，OS 句柄确认退出且客户端拒绝确认回收；随后同一认证器在隔离状态发布标量 λ=1，再拒绝 8 阶输入。见 baseline-replay.json。

现在所有认证请求，包括本进程标量，在执行前竞争同一 runner 的原子准入状态。执行中的请求独占发布资格，恢复与执行互斥。取消、超时或异常退出使认证器进入隔离；回收证据决定进程生命周期记录。旧请求和 watchdog 完成前，恢复调用返回 false。发布端重新检查取消、截止及客户端健康状态。原生输出、包络与数学结果缓冲归属单次请求，拒绝包络不携带根或向量。

同一 G3OnlineCertifier 通过 TryRecover(budget) 恢复。它拆除旧进程和 IPC，持保留的 OS 句柄重新确认先前未获确认的退出，验证句柄和流已释放、活跃 Job 限额已归零，再实查预算、清除缓存探测与上次调用记录。任何步骤失败都会继续隔离。历史启动峰值保留作后续启动预筛。通用自定义 runner 无法提供旧 Worker 的清理凭据时保持隔离。

8 次连续超时均使用同一认证器。4 次故障注入拒绝确认退出，另 4 次正常确认退出。每次在恢复前重试标量和矩阵均零发布，极低恢复预算也被拒绝，完成恢复后健康标量均发布 λ=1。另行实测切换 Job 限额时确认失败、空闲 Worker 异常退出、直接原生调用崩溃，以及并发标量提交与成功原生结果在取消后迟到。并发与迟到见证由两个事件控制顺序。详见 witnesses.json。

## P1-3　实际分配失败

|路径|复现时的缺陷|修复后的原生顺序|
|---|---|---|
|Tier 1|ABI 4 被报告为显式阶段超限|DSYGVD(8) 返回 4|
|Tier 2|ABI 4 被报告为显式阶段超限|DSYGVD(8) 返回 6，DGGEVX-N(8) 返回 4|
|Tier 3I|子块 ABI 和 INFO 丢失|DSYGVD(8)、DGGEVX-N(8) 各返回 6，子块 DSYGVD(4) 返回 4|

三条 Solve 路径均返回 RefusedNativeAllocation，保留 ABI 4、LAPACK INFO −2147483648、失败阶段、算子、块阶数、预算及查询工作区。该 INFO 为固件尚未调用 LAPACK 的哨兵。私有堆上限 65,536 B，固件实际请求 131,072 B，失败请求获配 0 B。ABI v1 不提供任意分配器的请求尺寸和先前累计分配量；诊断中的请求尺寸允许为空，固件外部见证提供本例的实值。容量或预算错误 3 继续走 RefusedResourceBudget。9 阶先成功一个标量块、后失败一个 8 阶块时，整对发布数为 0。

## 重放

在任务工作树中使用 Windows x64、.NET SDK 10.0.115、PowerShell 7 和已锁定的原生库。下面的输出目录应指向本次重放的独立位置。

~~~powershell
$n = 'D:/00-Code/Animusphere-Evidence/N2/a882066-round-3-win-x64-7cbf4cdc'
$r = 'D:/00-Code/Animusphere-Evidence/G3-R-n2-r3-final'
dotnet run --project experiments/G3-R/resource-guard/n2-final/Animusphere.Experiments.G3.ResourceRegression.csproj -c Release -- $n "$r/verified-witness"
pwsh -NoProfile -File experiments/G3-R/resource-guard/run_resource_guard_verify.ps1 -OutDir "$r/verified-guard"
pwsh -NoProfile -File experiments/G3-R/run_g3r_reproduce.ps1 -RepoRoot (Get-Location).Path -WorkDir "$r/verified-release"
dotnet test Animusphere.slnx -c Release --no-build --filter 'FullyQualifiedName~Tests.J.|FullyQualifiedName~J01ForensicTests|FullyQualifiedName~A01RPrincipalAxis' --logger 'trx;LogFileName=layers.trx' --results-directory "$r/verified-directed"
python -B experiments/G3-R/resource-guard/compare_endpoints.py "$r/verified-release/full_run" D:/00-Code/Animusphere-Evidence/G3-R-resource-guard/n2_indep_crosscheck/endpoints.json
~~~

历史 28 项的 0 ms、1 ms、预取消和批截止见证以及 33 项 ABI/故障套件中的独立失败请求之间，显式调用同一认证器的恢复入口。开发阶段首次整套回归因旧 CE_10 把取消请求紧接在超时后的隔离状态运行而返回 1，原日志为 full.log。原始拒绝、零发布及恢复断言保留，最终回归结果见 acceptance.json。

## Windows 验收结果

16/16 个退回项专项见证、28/28 个历史资源用例、292/292 Release、33/33 ABI/故障、16/16 边界、59/59 定向验收均通过。192/192 个原矩阵重新求解，G2 为 167 个认证、7 个正根不足和 5 个护栏拒绝；10 个 J 原对、1 个单列对照和两个 C-R 候选符合原判据。44,164 个有理端点的规范有序流与原 N2 参考摘要一致。以上最终命令退出码均为 0。开发提交留待原 N2 会话第四轮独立复核。Linux x64 与 macOS ARM64 本轮为 NotRun。
