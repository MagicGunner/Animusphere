# K2-BATCH Windows x64 候选验证

工作分支为 `codex/k2-batch`，基点为 `a0c72d145d3d56950fcfbe69e3a2e93fc025b0f8`。构件实长验收使用 P3 快照 `92897126f0855ea8923cede058de9b66d9b0cbd8` 加本分支批算与测试文件。快照来自 `git archive`，存放在任务树的忽略目录下。P3 分支的产品入口由集成人接线。

## 接线

- `BatchInputRange.LinearMillimeters` 给出含端点的等距厚度或实长范围。`BatchInputRange.Members` 在调用线程同步展开截面/厚度与实长组合，每一项通过调用方的编辑器冻结函数生成唯一 `AnalysisInput`。使用独立编辑器实例冻结预设变体。函数应为每个组合重建几何和加载，保留端部、纵向项、加载路径和输入指纹。
- `InternalBatchRunner.RunAsync` 只调用现有 `IInternalFsmAnalysisService.RunSingleAnalysisAsync`。候选按提交顺序串行执行，避免在服务内排队消耗单项时限。单算服务继续管理原生求解线程和 240 阶上限。进度报告保留当前项、阶段和累计数。结果按 CaseId 排序，混合失败与取消保留已完成项、响应和每项诊断。
- `InternalBatchRun.Curves` 给出每个已完成批项的站点、真实端部和最低认证正模态。没有认证模态的站点保留为空值。物理构件和半波长系各自携带长度类型。
- `BatchResultExporter.ExportAsync` 生成 UTF-8 CSV 或无 COM 的 Open XML XLSX。两种格式使用相同的逐模态长表，拒绝、取消和无模态站点也有行。独立实长、半波长列保留单位。输入与网格指纹、实际参考加载、根和分类状态、求解证据身份及诊断随行输出。现有原子写入组件负责提交文件。

## 复跑

Windows x64，版本 26H2，构建 26300。PowerShell 7.6.9，Git 2.52.0.windows.1，.NET SDK 10.0.116，DocumentFormat.OpenXml 3.5.1。G3-R ABI v1 的 DLL SHA-256 为 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。准备已验收部署的 DLL 和 `native-manifest.json`。

在仓库根运行锁定回归。

```powershell
$dotnet = 'D:/00-Code/Animusphere-Toolchain/dotnet/dotnet.exe'
& $dotnet restore Animusphere.slnx --locked-mode
& $dotnet build Animusphere.slnx -c Release --no-restore
& $dotnet test Animusphere.slnx -c Release --no-build
git diff --check
```

在含有 P3 同契约构件服务与批算文件的源码树根运行受控宿主。输出目录每次使用新路径。

```powershell
$native = 'D:/00-Code/Animusphere-Evidence/K2-BOUNDARY-CORE/kickoff-delivery-2/host/native/win-x64'
& tests/K2-Batch/Invoke-BatchVerification.ps1 -NativeDirectory $native -OutputDirectory artifacts/k2-batch/candidate -RequireMembers
```

基点服务验证调用同一脚本，省略 `-RequireMembers`。脚本使用临时 MSBuild 配置为本次验证指向专用入口，原生子进程仍进入桌面应用原有 worker 入口。

## 本机验收

| 检查 | 实测 |
| --- | --- |
| 锁定还原、Release 构建、Release 测试 | 退出码均为 0，构建零警告，421 通过，0 失败，0 跳过 |
| 基点受控服务 | 退出码 0。两种厚度的开口 C 型半波长认证通过。6 项构件实长由基点服务明确拒绝 |
| P3 受控服务 | 退出码 0。开口 C 型 t=1、1.25 mm 的两条半波长曲线共 6 个认证站点。开口 C 型 t=1 mm、闭口 ST170 R40 t=4 mm 各有 L=600 和 1800 mm 认证结果，S–C，m=1/2/3。两种截面的 L=1200 mm 均因当前采样域限制返回 K2.NotSupported |
| 指纹、曲线和分项结果 | 8 个冻结输入指纹互异。6 个完成项与输入及网格身份一致，10 个站点保留原证书，导出保留未分类原因、实际加载、实长/半波长和诊断。公开批量准入仍锁定 |
| 取消与恢复 | 第 1 项已完成，第 2 项进入真实求解阶段后取消，第 3 项未进入服务。结果为 1 完成、2 取消。同一服务随后重跑通过 |
| Excel / CSV | 混合批次和取消批次均导出。OpenXmlValidator 零错误，CSV 与 XLSX 逐字段一致，模态数值单元格可按数字读取，导出没有公式 |
| 干净客户机 | NotRun。本机有 Excel 安装。验证宿主仅使用 Open XML，无 Office 进程或 COM 调用。干净、断网、无 Office Windows x64 的部署验证待 P3，Linux 与 macOS 未运行 |

本机原始证据目录为 `artifacts/k2-batch/baseline-2/results` 和 `artifacts/k2-batch/p3-run/results`。各含 `evidence.json`、`mixed.csv`、`mixed.xlsx`、`cancelled.csv` 和 `cancelled.xlsx`。P3 快照的 `evidence.json` SHA-256 为 `79049d8520a2561e325dd52fc98778b60e30d9aa949be3cd3de40309aeff9567`。本轮验收覆盖批算传递和结果保存，沿用受控服务的数值证据及适用范围。
