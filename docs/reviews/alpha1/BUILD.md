# 主要版本交付与重建

使用 `D:/00-Code/Animusphere-Evidence/releases/<version>-<rid>`。每次用全新目录，旧版只读。禁止提交 ZIP、运行库、真实工程输入和临时构建物。交付包含源码与 SHA、命令及退出码、测试/启动证据、截图、演示输入与预期、来源和验证范围、禁用项/缺陷、试用表、下一版计划、校验清单。研究阶段可交独立 CLI 并实跑。每次均需人工反馈与总控签署后才可认定产品验收完成。

## 本次复现

从本地 `alpha1-review-base` 的干净检出根运行。PowerShell 7，Microsoft .NET SDK 10.0.115，Python 3.11 用于审计，NuGet 缓存齐备或具备还原访问权。算法与 UI 在此标签和 `0050a71` 相同。脚本在独立的临时 git archive 中补 RID 并复核原锁的包内容哈希，不改仓库锁。运行和截图需要交互桌面。第一次构建可联网，还原不属于用户启动步骤。

```powershell
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$dest = 'D:/00-Code/Animusphere-Evidence/releases/Alpha1-recheck-win-x64'
foreach ($s in 'Animusphere.slnx','experiments/L-Preview/Animusphere.BucklingCurve.Prototype.slnx','experiments/M-Preview/Animusphere.ModePreview3D.slnx') {
    dotnet restore $s --locked-mode
    dotnet build $s -c Release --no-restore
    dotnet test $s -c Release --no-build
}
pwsh -NoProfile -File scripts/Tests/Get-AnimusphereStatus.Tests.ps1
pwsh -NoProfile -File scripts/Publish-Alpha1.ps1 -Out $dest -Revision 0050a71b8ab01657a7ef9dfafd1b00dc2eba5deb
pwsh -NoProfile -File scripts/Test-Alpha1.ps1 -Root $dest
pwsh -NoProfile -File docs/reviews/alpha1/Capture.ps1 -Package $dest
pwsh -NoProfile -File scripts/Pack-Alpha1.ps1 -Root $dest
python docs/reviews/alpha1/check_package.py $dest
```

软件压缩包按功能复现。时间戳、截图、构建路径和运行指标可变，不保证不同机器 ZIP 哈希相同。Test-Alpha1 使用隔离环境变量运行三个打包入口。另在包根直接启动 EXE，检查响应、进程加载的 coreclr.dll 路径与正常关闭。按 TRIAL.md 手动复验 UI 和导出。

## 数学复核

在集成树运行 `python docs/reviews/alpha1/check_g2.py`，需原始临时目录与永久归档均存在。原复制源不可用时使用 `pwsh -NoProfile -File D:/00-Code/Animusphere-Evidence/G2/8ce38ef/_archive/Verify-Archive.ps1`，并明确无法复查原复制源。J 探针临时改写测试文件并还原，只在 Publish 打印的临时源码副本内运行，禁止使用工作树。

```powershell
# 在集成树记录脚本路径
$probe = (Resolve-Path docs/reviews/alpha1/check_j.py).Path
# 切到 Publish 打印的 Build copy 根目录后执行
python -X utf8 $probe
Set-Location experiments/A01
matlab -batch "verify_a01_matlab"
python -X utf8 verify_a01_independent.py
```

A-01 重跑需原位置的只读 MATLAB 和 Python 参考源及有效 MATLAB 授权。临时脚本只在副本生成结果。

## 后续平台

macOS ARM64 在 Apple Silicon 上按 osx-arm64 构建，检查 Mach-O 架构、原生路径、签名、公证、离线首次启动与 Retina/DPI、鼠标/触控板、动画、导出和内存。Linux x64 无显示器执行同输入核心与数值验收，核对 ABI 与服务退出码。各平台记录硬件、OS、库与文件哈希，根/向量用一致尺度比较，不要求向量符号或重根基逐列相同。
