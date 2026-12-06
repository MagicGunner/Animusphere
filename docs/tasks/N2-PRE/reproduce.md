# N2-PRE 复跑记录

## 范围和环境

工作树 `D:/00-Code/Animusphere-n2-pre`，分支 `codex/n2-pre`，父提交 T 为 `aaf7ec3584cbba1ca1074bc106249eced41533ae`。开工核对工作树登记、分支、标签和 HEAD，含未跟踪文件的状态为空。交付为 T 上单个本地提交。检出交付版本后用 `git log -1 --format=%H -- docs/tasks/N2-PRE/README.md` 取得完整提交号。未合并或推送。

Windows x64 10.0.26300，PowerShell 7.6.9，Git 2.51.2.windows.1，.NET SDK 10.0.115，VSTest 18.0.2。MATLAB R2026b 26.2.0.3386108。沿用已有隔离环境 Python 3.11.9、NumPy 2.4.6、SciPy 1.17.1、python-flint 0.9.0。研究库详见 [G2 版本记录](../G2/libs.json)。不安装新库，不添加生产依赖。区间计算与 G2 共用 FLINT，双精度分解与 SciPy 共用 LAPACK 系列，独立性来自原始导出重放、另写的检查和交叉方法。没有验证其它发行库或平台。

## 实跑命令

在工作树根运行。Python 路径可替换为具有上述版本的独立解释器。需要本机 MATLAB、锁定的只读 CUFSM 检出、G2 归档和已备齐的 NuGet 包。复跑会保留新的临时资料，不写候选目录。不要使用 Python 优化模式。

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
git worktree list
git branch --show-current
git rev-parse HEAD 'refs/tags/alpha2-plan-base^{commit}'
git --no-optional-locks status --porcelain=v1 -b -uall
$py = Join-Path $env:TEMP 'Animusphere-G2-725b1e3/env/Scripts/python.exe'
$checks = 'tests/Animusphere.Cufsm.Tests/N2-PRE'
pwsh -NoProfile -File "$checks/replay.ps1" -Python $py
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build
git diff --check
git diff --cached --check
```

[复跑脚本](../../../tests/Animusphere.Cufsm.Tests/N2-PRE/replay.ps1) 打印新目录。子命令失败即停止。完整重导出与最终独立检查各退出 0。重导出省略 C-R 作者的辅助 SciPy 脚本，避免使用其数值判定。两轮导出脚本各退出 0。隔离观测补丁 SHA-256 为 `f5649638f076029cb0ce3e97e536c2441c7bbd01785f8bb74dd96d23ad92973a`，与冻结清单相同。J 探针在 T 的 git archive 内运行，专项测试 1/1，退出 0。主解决方案锁定还原、Release 构建和测试各退出 0，构建无警告或错误，270 通过、0 失败、0 跳过。Python 检查独立运行，不计入这 270 项。

如临时输入仍在，可独立重新计算五份文本证据。将 $work 设为脚本打印的目录，输出选全新目录。

```powershell
$archive = 'D:/00-Code/Animusphere-Evidence/G2/8ce38ef'
$env:OPENBLAS_NUM_THREADS = '1'
$env:PYTHONUTF8 = '1'
$out = Join-Path $work ([guid]::NewGuid().ToString())
foreach ($name in 'common','compression','r40','bending','classification') {
    & $py -B "$checks/$name.py" $work $archive $out
}
```

各项退出 0 表示预审完成，包括复现预期失败。矩阵摘要为列主序 little-endian binary64，与 G2 inventory 的行主序摘要分别使用。JSON 根序号从 1 起，矩阵行列从 0 起。区间字符串保留半径，普通浮点字段用于便捷比对。脚本只接受本版输入，禁止充当运行时算法或通用认证器。

## 交付文件

|白名单目录|本次新增文件|
|---|---|
|[预审文档](./)|README.md、classification.md、reproduce.md|
|[文本证据](../../../benchmarks/reports/N2-PRE/)|sources.json、compression.json、r40.json、bending.json、classification.json|
|[复跑与独立检查](../../../tests/Animusphere.Cufsm.Tests/N2-PRE/)|replay.ps1、capture.m、n2_endpoints.m.in、rotation.m、common.py、compression.py、r40.py、bending.py、classification.py|

`capture.m` 只在新临时目录生成观测脚本。端部模板附加 FC-B 提供的几何、应力和矩阵函数，未调用其模态解算与投影。旋转试验仅在另一个临时路径覆盖函数解析。上游和共享项目只读。原始复列及临时矩阵保存在复跑目录。Git 内仅保存争议共轭向量和可复算的文本诊断。

## 异常、阻塞和未执行项

- 首次沙箱 Git 状态查询失败，改用指定目录的本机 Git 复查，确认干净后才开始。系统 Python 无 NumPy，使用已有 G2 环境。
- 开发检查时 MATLAB 的 Java 路径转换、函数路径优先级检查、Python 对稀疏矩阵取字节、把六根失秩样本数限定为九的断言各退出 1。改用原生路径、显式指定隔离函数、先展开稀疏矩阵，并分开统计失秩和截簇。最终脚本在全新临时目录复跑，五份 JSON 与提交证据逐字节一致。未改门槛或参考列。
- 正式 N2 缺签署基点 B-N，生产后端和工程准入 Blocked。J-R、CERT、G3、双轴、J 全链逐层取证、179 对全驱动重跑、969 组、Linux/macOS、界面及端到端 NotRun。分类的物理和规范验证另行审定。此次不启动后续任务。
