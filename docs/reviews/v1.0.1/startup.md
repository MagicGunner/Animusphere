# Windows x64 桌面入口

## 便携程序

完整解压候选 ZIP，再运行 `Editor/Animusphere.Desktop.exe`。保留同目录的 `native/win-x64`、`cfsm` 与随包数据。可用 PowerShell 查看 `(Get-Item ./Editor/Animusphere.Desktop.exe).VersionInfo.ProductVersion`，将其中的提交号与包内 `SOURCE.txt` 核对。便携程序无需开发工具链。

## Rider 调试

打开专项检出的 [Animusphere.slnx](../../../Animusphere.slnx)。本次使用 `D:/00-Code/Animusphere-Worktrees/v1.0.1-reliability/Animusphere` 中的 `codex/v1.0.1-reliability`。首次准备可在该目录的 PowerShell 7 执行

```powershell
git status --short --branch
./tools/Reliability/Startup/Prepare-Desktop.ps1 -RiderPath 'D:/Program Files/JetBrains/Rider/bin/rider64.exe'
```

[准备脚本](../../../tools/Reliability/Startup/Prepare-Desktop.ps1)默认使用本机 D 盘 SDK 与 N2 归档。可用 `-DotnetRoot` 和 `-NativeDirectory` 指定工具链目录及包含冻结 DLL 和清单的目录。脚本按锁还原、构建选择的配置，校验两文件的 SHA-256 后补齐 EXE 同级的 `native/win-x64`，遇到内容不符的目标文件会停止。清理输出目录后需要重新准备。直接 `dotnet build` 不会部署原生后端。

Rider 中选择 [Animusphere.Desktop](../../../.run/Animusphere.Desktop.run.xml) 并点击运行。[共享配置](https://www.jetbrains.com/help/rider/Run_Debug_Configuration.html)采用 [.NET Project](https://www.jetbrains.com/help/rider/Run_Debug_Configuration_dotNet_Project.html)，跟踪活动构建配置的项目输出，不固定到历史 EXE。已有 IDE 会话可能保留自己的上次选择或工具链。本机安装在系统路径的 SDK 仅有 8 和 11，需确认解决方案使用 [D 盘 SDK 10.0.116](../../DEV_ENVIRONMENT.md)。若选择 Release，先执行

```powershell
./tools/Reliability/Startup/Prepare-Desktop.ps1 -Configuration Release -Verify
```

## 旧界面来源与核验

- `Task B skeleton active` 与 `Cross-Platform Structural Engineering · CUFSM Elastic Buckling MVP` 同时见于历史提交 `86b5085c640fd8665b27e2cc02cd5012701fcbde`。本地 `master` 的 `725b1e3` 为锁定求解的 P2 输入预览。没有现场旧进程的路径与版本，无法指定原误启动的确切二进制。
- 正式 V1.0 EXE 与 DLL 的 ProductVersion 均为 `1.0.0+04c9841c09adbdff8e1a82e10620352938a66aad`。同名 Bootstrap 沿用启动职责。[Program.Main](../../../src/Animusphere.Desktop/Bootstrap/Program.cs) 无参数时启动 Avalonia，[App](../../../src/Animusphere.Desktop/Bootstrap/App.axaml.cs) 从依赖注入容器取得 [MainWindow](../../../src/Animusphere.Desktop/Bootstrap/MainWindow.axaml.cs)，承载正式 ShellWorkspaceView。无需删除旧工程或重写入口。
- 对解决方案三个项目执行 `dotnet msbuild <项目路径> -getProperty:OutputType,StartupObject,AssemblyName,IsTestProject`。Desktop 为唯一 WinExe，入口 `Animusphere.Desktop.Bootstrap.Program`，核心与 xUnit 项目均为 Library。发布脚本 [Publish-BProductionWin64.ps1](../../../scripts/Publish-BProductionWin64.ps1) 也指向 Desktop。
- 2026-12-12，Windows x64 26300，.NET SDK 10.0.116。使用提交 `963e66b0bbb1cf8c4922ab180ddc6c2e39375107` 的隔离源码和本阶段脚本，在 `artifacts/startup-release` 运行上述 Release 命令。还原、构建、`--verify-b-production`、`--verify-product` 退出码均为 0。原生后端验证通过，真实窗口渲染出工具栏、网格编辑、曲线和三维视图，冻结参考数据流核对 1,000 个特征对和 76,000 个自由度。证据位于该隔离目录的 `artifacts/startup/Release-734054dd345d4b259b0c2a2a58291e7b`。
- 专项开发目录 Debug 准备及 Rider 2026.3.1 启动命令退出 0。Rider 实际打开了上述解决方案，显示 3 个项目与 .NET 运行项，后端发现 10.0.116 的 MSBuild。点击 Run 时窗口激活失败，重试时 Windows 已锁屏。IDE 内一键启动为 Blocked，端到端核验为 NotRun。Release 独立验证与该项分开记录。
