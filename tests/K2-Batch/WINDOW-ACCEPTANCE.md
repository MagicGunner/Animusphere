# K2-BATCH 受控窗口验收

2026-12-10，Windows x64 26H2，构建 26300。工作树为 `D:/00-Code/Animusphere-Worktrees/k2-batch/Animusphere`，分支 `codex/k2-batch`。P3 基点 `f1a57aa2cce08382b4de01d2f8959f2c4af6d628`，受测程序源码 `c2ae8c4dc17e9cf40a971336672d07f6d950a49f`。

从包内 `Editor/Animusphere.Desktop.exe` 启动，工具栏选「内部受控批算」。窗口可从可编辑工程捕获构件预设和加载等设置，输入板厚与构件实长的等距范围。每个范围先验证组合数再生成冻结输入。单点的起点或终点可以留空，按当前工程值或已输入的起点取值。窗口每批最多 24 项，以约束冻结输入及保留的模态结果占用。求解与认证仍由已注册的内部服务串行运行，公开批量入口保持锁定。

## 实机结果

| 检查 | 结果 |
| --- | --- |
| 编辑器冻结与加载 | 打开随包的 `Member-SC-Fixed-Z.animusphere`，单点字段留空后点「添加当前预设」。冻结项为 t=1 mm、L=1200 mm、S–C、m=1/2。导出记录实际固定 N₀=1000 N 与可变参考 Mz=5493.333333333332 N·mm，首根 λ=1006.6048000861352。原工程维持已保存状态。 |
| 多截面、板厚与实长 | 再点一次「添加验证示例」，形成 10 项。C 型 t=1/1.25 mm 与 ST170 R40 t=4 mm 的候选实长为 600/1200/1800 mm。共 5 项认证、5 项 `K2.NotSupported`。结果含逐项证据、指纹和诊断，普通模态显示未分类。 |
| 资源拒绝 | 队列有 19 项时再次请求 9 项，窗口在展开与冻结前显示 24 项的内存控制上限、请求点数及剩余 5 项。队列仍为 19 项。紧凑布局可通过横向滚动查看长标签。 |
| 取消和重跑 | 从实际 `EigenSolve` 进度使用「取消运行」，保留 6 项完成、6 项拒绝和 7 项取消。取消批次 CSV 可导出。同一窗口再次运行，19 项返回 9 项完成和 10 项预期拒绝，取消为 0。 |
| CSV 和 Excel | 在最终包的窗口分别打开系统保存对话框并导出。无 Office 进程调用。独立读取 CSV 与 XLSX，21 数据行逐字段一致，包括 16 条有效模态输出。拒绝行无根，实长与半波长字段分开，十项输入指纹互异。 |
| 公开锁与 240 阶 | 窗口工具栏现机可见独立受控入口及公开批量锁。批算 UI 调用注册的内部服务。G3-R 冻结 DLL SHA-256 为 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`，沿用服务 240 阶校验与独立数值证据。 |
| 独立客户端 | 干净、断网、未安装 Office 的 Windows 客户端为 `NotRun`。Linux 和 macOS 为 `NotRun`。 |

## 复跑

PowerShell 7.6.9，Git 2.52.0.windows.1，.NET SDK 10.0.116、自包含运行时 10.0.16，Python 3.11.2。从工作树根运行。锁定还原、Release 构建与 421 项回归退出 0，零跳过。框架依赖使用版本库包锁。首次 RID 还原需要在各项目的忽略目录 `obj` 生成专用锁，再使用同一文件执行锁定 RID 还原。包内复用 P3 `package-f1a57aa` 的原生部署、许可和固定力样例。

```powershell
$dotnet = 'D:/00-Code/Animusphere-Toolchain/dotnet/dotnet.exe'
& $dotnet restore Animusphere.slnx --locked-mode
& $dotnet build Animusphere.slnx -c Release --no-restore
& $dotnet test Animusphere.slnx -c Release --no-build
$desktop = 'src/Animusphere.Desktop/Animusphere.Desktop.csproj'
$ridLock = '-p:NuGetLockFilePath=obj/k2-batch-win-x64.lock.json'
& $dotnet restore $desktop -r win-x64 -p:SelfContained=true $ridLock
& $dotnet restore $desktop --locked-mode -r win-x64 -p:SelfContained=true $ridLock
& $dotnet publish $desktop -c Release -r win-x64 --self-contained true --no-restore -o artifacts/k2-batch/window-final/Editor
git diff --check
```

复跑窗口时先加载固定力样例、添加当前预设，再添加一组验证示例并运行，导出 CSV 和 XLSX 到同一新目录。随后添加一组验证示例并取消运行，将取消结果的 CSV 保存到该目录下的 `cancelled`。保留保存对话框提供的文件名。以下验证脚本在本机退出 0。

```powershell
python tests/K2-Batch/verify_window_exports.py artifacts/k2-batch/window-final-evidence
```

已注册服务的受控宿主也以 `-RequireMembers` 复验，退出 0。6 项认证、2 项拒绝，取消与重跑通过，OpenXmlValidator 零错误。原始记录在 `artifacts/k2-batch/window-final-evidence/registered-host/results`。

## 包与证据

- [Windows x64 自包含候选 ZIP](../../artifacts/k2-batch/Animusphere-K2-Batch-c2ae8c4-win-x64.zip)，81,127,571 字节，SHA-256 `788d4d0b89f08dc81c32d7b52abbac8589f0d19dd11e347ee41043c77f9e309c`。压缩后校验 288 个承载文件的 SHA-256 及 ZIP CRC。
- [独立导出核对结果](../../artifacts/k2-batch/window-final-evidence/export-check.json) 包含两种导出及取消 CSV 的 SHA-256。[混合 CSV](../../artifacts/k2-batch/window-final-evidence/Animusphere-batch.csv) · [混合 XLSX](../../artifacts/k2-batch/window-final-evidence/Animusphere-batch.xlsx) · [取消 CSV](../../artifacts/k2-batch/window-final-evidence/cancelled/Animusphere-batch.csv)
