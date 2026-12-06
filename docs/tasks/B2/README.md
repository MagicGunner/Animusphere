# B2 审定与交付记录

2026-12-06，仅本地 codex/b2，工作树 D:/00-Code/Animusphere-b2。起点 T = aaf7ec3584cbba1ca1074bc106249eced41533ae。开工时 HEAD、refs/tags/alpha2-plan-base 的提交及登记的工作树一致，无已跟踪或未跟踪改动。

|独立决定|签署范围|仍未授权|
|---|---|---|
|[双轴契约](loading.md)|可供总控签发 B-L，随后 A-01-R 仅内部试验|公开 PrincipalAxes、Verified、工程验收|
|[原生供应链](native.md) 与 [ABI/预算](abi.md)|可供总控签发 B-G，随后 G3 仅隔离源码原型|三个 RID 的现成二进制装载、分发、生产依赖、K|

[集成建议与类型对照](integration.md)给出试验侧伴随数据及拒绝条件。本次没有实现求解器、认证算法、主轴应力或界面。缺少原型和实际发行物，ABI 与预算为试验约束。三平台完整装载、预算、许可闭包与数值证据待 G3、N2 和生产审查。未启动下游、合并、推送或移动标签。

## 文件与提交

第一项提交 7a62b96fca8cc386db1dbce8b748b32684c39a5f。第二项为首次新增本文件的提交。用以下命令在本工作树读取两项完整提交与父提交，避免将分支后续 HEAD 误作签署版本。

```powershell
git log -1 --diff-filter=A --format='%H %P' -- docs/tasks/B2/README.md
git log -1 --diff-filter=A --format='%H %P' -- docs/tasks/B2/loading.md
```

|目录|第一项|第二项|
|---|---|---|
|src/Animusphere.Cufsm/Contracts|修改 SectionAndLoadingContracts.cs，新增 PrincipalAxisResultants.cs|无|
|tests/Animusphere.Cufsm.Tests/B|新增 DualAxisContractTests.cs|修改 ArchitectureDependencyTests.cs|
|docs/tasks/B2|新增 loading.md|新增 README.md、native.md、abi.md、integration.md|

工程单位、状态、求解契约、项目、包锁、CI、冻结基准均无改动。按独立父 SHA 串行集成并分别复验，不直接把两项任务提交当作里程碑 SHA。

## 验收日志

Windows 10.0.26300 x64，PowerShell 7.6.9，Git 2.51.2.windows.1，.NET SDK 10.0.115，运行时 10.0.15，VSTest 18.0.2。macOS ARM64、Linux x64 实机验证 Blocked。下列命令在本树根执行。

|命令|最终退出码|结果|
|---|---:|---|
|`git rev-parse --show-toplevel HEAD 'refs/tags/alpha2-plan-base^{commit}'`、`git worktree list`、`git status -sb -uall`|0|开工时路径、分支和完整起点相符，干净|
|`dotnet --version`|0|符合 global.json|
|`dotnet restore Animusphere.slnx --locked-mode`|0|三项目，锁文件不变|
|`dotnet build Animusphere.slnx -c Release --no-restore`|0|0 警告、0 错误|
|`dotnet test Animusphere.slnx -c Release --no-build`|0|第一项 274/274，第二项 276/276，均 0 失败、0 跳过|
|`dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~Animusphere.Cufsm.Tests.B.'`|0|41/41，含 4 项新增加载测试、2 项新增架构测试与既有守护|
|`python -`，见 native.md 复核脚本|0|归档和许可证摘要复核一致，未执行上游代码|
|`python -`，逐项检查本目录 Markdown 相对路径、锚点及 HTTPS HEAD|0|本地路径和锚点可解析，9 个外链 HTTP 200|
|`git diff --cached --check`、`git diff --check alpha2-plan-base HEAD`、`git diff --name-status alpha2-plan-base HEAD`|0|空白检查与本表白名单核对|

最初沙箱内 Git status 报工作树权限错误。获准在指定目录重查干净后才写入。原生报告首次写入因 PowerShell 嵌套文本定界失败，退出 1，未生成文件。改用独立 Python 代码块后写入并验证。没有构建或测试失败。桌面接线、实际工程包往返、主轴积分、原生试验、独立数值与工程验收均 NotRun。
