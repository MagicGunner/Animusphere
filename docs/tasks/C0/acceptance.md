# Animusphere · 任务 C0 环境核验与验收报告

- **核验日期**: 2026-12-05
- **执行分支**: `codex/c0`（基于 `origin/codex/a` `54d2b071ae29beb496fc4faa17e036ac1abbdd80`）
- **工作树路径**: `D:\00-Code\Animusphere-c0`
- **执行环境**: Windows 11 Pro (Build `26300`, RID `win-x64`)
- **任务结论**: **Windows x64 本地开发与 MATLAB 数值对标环境已就绪**；`Linux x64` 与 `macOS ARM64` 实机交互测试在当前主机不可用（其中 `macOS ARM64` 实机交互项为 `Blocked`，无界面构建与测试待 `B` 建立 CI 后在 GitHub Actions 运行）。

> [!NOTE]
> 本报告仅记录真实执行的命令输出与本机状态，未安装任何软件、未修改系统配置、未修改原始 CUFSM 源码、未运行上游批处理写文件脚本，亦未记录任何许可证密钥或凭据。

---

## 1. 核验摘要

| 核验项 | 状态 | 实测结果 | 对后续任务的影响 |
|---|---|---|---|
| .NET 10 SDK | **Passed** | 已安装 `10.0.115`（另有 `8.0.319`、`11.0.100`）；默认 `dotnet --info` 指向 `11.0.100` | 满足 **B**、**V** 启动条件；**B** 须通过 `global.json` 锁定 `10.0.115`（10.x） |
| MATLAB 路径与版本 | **Passed** | `D:\Program Files\MATLAB\R2026b\bin\matlab.exe`（`26.2.0.3386108 (R2026b)`, `win64`）在 `PATH` 中可用；`R2025b` 目录无可执行入口 | 满足 **C** 启动条件 |
| MATLAB Batch 模式 | **Passed** | `matlab -batch "..."` 正常执行并返回退出码 `0` | 支持 **C** 自动化基准导出 |
| MATLAB 授权与计算 | **Passed** | `license('test','MATLAB') == 1`；`eig([4 1; 1 3])` 返回精确特征值 `[2.38196601125 4.61803398875]`；`ver` 含完整工具箱 | 可执行官方算例复现与数值对标 |
| CUFSM 原始源码 | **Passed** | `D:\00-Code\cufsm-git` 位于锁定提交 `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`），工作区干净，`audit.py` 全量哈希一致 | 原版只读基线完整，无需重新下载 |
| `CUFSM_ROOT` 环境变量 | **NotSet** | 当前环境变量未设置 | 不阻塞本机；后续脚本或跨机协作建议按 `docs/handoff.md` 配置或显式传参 |
| Linux x64 本地环境 | **NotInstalled** | `wsl --list --quiet` 无已安装发行版 | 不阻塞 **B**；由 **B** 建立 GitHub Actions CI（`ubuntu-latest`）覆盖核心无界面测试 |
| macOS ARM64 实机 | **Blocked** | 当前主机为 Windows x64，无可用 macOS ARM64 实机 | **V** 的双平台实机三维性能/交互验收在 macOS 端受阻，Windows 端可先行启动 |

---

## 2. 逐项核验命令与实测证据

### 2.1 .NET 10 SDK 与运行时

执行命令：

```powershell
dotnet --list-sdks
dotnet --list-runtimes
dotnet --info | Select-Object -First 35
```

实测输出摘要（退出码 `0`）：

- **已安装 SDK**：
  - `8.0.319 [C:\Program Files\dotnet\sdk]`
  - `10.0.115 [C:\Program Files\dotnet\sdk]`
  - `11.0.100 [C:\Program Files\dotnet\sdk]`
- **已安装 .NET 10 运行时**：
  - `Microsoft.AspNetCore.App 10.0.15 [C:\Program Files\dotnet\shared\Microsoft.AspNetCore.App]`
  - `Microsoft.NETCore.App 10.0.15 [C:\Program Files\dotnet\shared\Microsoft.NETCore.App]`
  - `Microsoft.WindowsDesktop.App 10.0.15 [C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App]`
- **当前默认激活 SDK**：`11.0.100`（`OS Name: Windows`, `OS Version: 10.0.26300`, `RID: win-x64`）。
- **结论**：.NET 10.0.115 SDK 与运行时已完整就绪。因本机同时存在 `11.0.100`，任务 **B** 初始化解决方案时必须创建 `global.json` 锁定 10.x SDK，避免构建与 CI 漂移至 .NET 11。

### 2.2 MATLAB 安装路径、Batch 模式与授权计算能力

执行命令：

```powershell
Get-Command matlab -ErrorAction SilentlyContinue | Format-List
Test-Path "D:\Program Files\MATLAB\R2025b\bin\matlab.exe"
Test-Path "D:\Program Files\MATLAB\R2025b\bin\win64\MATLAB.exe"
matlab -batch "disp(['MATLAB_VERSION=' version]); disp(['ARCH=' computer('arch')]); disp(['HAS_LICENSE=' num2str(license('test','MATLAB'))]); A=[4 1; 1 3]; d=eig(A); disp(['EIG=' mat2str(d', 12)]); addpath(genpath('D:\00-Code\cufsm-git')); disp('---WHICH_STRESGEN---'); which('-all','stresgen'); disp('---WHICH_YIELDMP---'); which('-all','yieldMP'); disp('---WHICH_STRIPMAIN---'); which('-all','stripmain');"
matlab -batch "ver"
```

实测输出摘要（退出码均为 `0`）：

- `matlab.exe` 路径：`D:\Program Files\MATLAB\R2026b\bin\matlab.exe`（文件版本 `26.2.0.3301694`）。
- 旧残留目录 `D:\Program Files\MATLAB\R2025b` 下 `bin\matlab.exe` 与 `bin\win64\MATLAB.exe` 均返回 `False`（仍为不完整目录）。
- `R2026b` Batch 模式输出：
  - `MATLAB_VERSION=26.2.0.3386108 (R2026b)`
  - `ARCH=win64`
  - `HAS_LICENSE=1`（授权有效，可正常启动并运行；按安全规则不记录具体许可编号或密钥）
  - `EIG=[2.38196601125 4.61803398875]`（矩阵 `[4 1; 1 3]` 特征值计算正确）
- `ver` 输出确认当前运行于 `Microsoft Windows 11` (`Build 26300`)，`Java is not loaded`（`-batch` 无界面模式），已安装 `MATLAB 26.2` 及 `Optimization Toolbox`、`Symbolic Math Toolbox`、`Parallel Computing Toolbox` 等完整工具箱。

### 2.3 CUFSM 原始源码位置、版本一致性与路径遮蔽核验

执行命令：

```powershell
[Environment]::GetEnvironmentVariable("CUFSM_ROOT")
git -C D:\00-Code\cufsm-git rev-parse HEAD
git -C D:\00-Code\cufsm-git describe --tags --always
git -C D:\00-Code\cufsm-git status --short
python D:\00-Code\Animusphere-c0\reference\manifests\audit.py "D:\00-Code\cufsm-git"
```

实测输出摘要（退出码 `0`）：

- **位置**：`D:\00-Code\cufsm-git`（环境变量 `CUFSM_ROOT` 当前为空，建议后续显式设置）。
- **Git 提交**：`ab449cef8d05bb489df591d2e5b4e74571a793f5`（标签描述 `v5.70-13-gab449ce`），与 `AGENTS.md` 和 `docs/03-port.md` 锁定提交完全一致。
- **工作区状态**：`git status --short` 输出为空（保持只读干净）。
- **任务 A 审计脚本复核**：
  - `snapshot 438 29c4ac57b870e18c8b704802b8195763fdabc1a5393778b0af47ea88f908ab55`
  - `functions 338 c0db6321a431224627aea0b768478da07e024ede5e91e8072b096420e36a2d4f`
  - `duplicates 23 307991a67a2f72368a2028ee0bc353090a5860dda733b506e0cd1913df5c2b4f`
  - `{'crlf_only': 263, 'exact': 175} m_files 251 duplicate_groups 6`
- **MATLAB 运行时路径解析（`addpath(genpath('D:\00-Code\cufsm-git'))`）**：
  - `stresgen`：`D:\00-Code\cufsm-git\analysis\stresgen.m` 生效，`helpers\stresgen.m` 被遮蔽（Shadowed）。
  - `yieldMP`：`D:\00-Code\cufsm-git\analysis\yieldMP.m` 生效，`helpers\yieldMP.m` 被遮蔽（Shadowed）。
  - `stripmain`：`D:\00-Code\cufsm-git\analysis\stripmain.m` 生效。

### 2.4 多平台运行条件核查

执行命令：

```powershell
wsl --list --quiet
```

实测结果：

- **Windows x64**：本机已就绪，可运行 .NET 10 构建、桌面 Avalonia 界面及 MATLAB R2026b 基准导出。
- **Linux x64**：本机未安装 WSL 发行版；无界面核心测试将依赖任务 **B** 建立的 GitHub Actions `ubuntu-latest` 工作流。
- **macOS ARM64**：本机无 macOS 硬件；可由 GitHub Actions `macos-latest` 覆盖编译与无界面测试，但 **V** 要求的 macOS ARM64 实机三维交互、DPI 与帧率验收在当前主机上为 **Blocked**。

---

## 3. 遗留问题与后续启动条件判断

1. **是否满足任务 B（架构集成）启动条件**：**满足**。
   - 前置依赖：任务 A 已在 `origin/codex/a` (`54d2b07`) 完成；本机 `.NET 10.0.115` SDK 已就绪。
   - 注意事项：**B** 须添加 `global.json` 锁定 10.x SDK（防止本机默认使用 `11.0.100`），并配置三平台 GitHub Actions CI。
2. **是否满足任务 V（三维技术试验）启动条件**：**部分满足（Windows x64 就绪，macOS ARM64 受阻）**。
   - 本机可立即在 Windows x64 上基于 `.NET 10.0.115` 开展 Avalonia 合成网格三维交互与性能试验。
   - **V** 的 macOS ARM64 实机验收项须记录为 `Blocked`（或后续在 macOS ARM64 设备上补测），不得在缺乏实机证据时标为双平台通过。
3. **是否满足任务 C（基准维护）启动条件**：**待 B 完成后即完全满足**。
   - 本机 MATLAB R2026b Batch 模式、授权、计算能力及只读 `CUFSM` 源码 (`ab449ce`) 均已验证通过；按任务依赖，**C** 需在 **A、B、C0** 均就位后在隔离工作副本中执行基准导出，严禁直接修改 `D:\00-Code\cufsm-git`。
4. **网络与环境变量备注**：
   - 本次执行期间 `git fetch origin` 曾出现一次 SSH 端口 22 连接关闭（`Connection closed by 198.18.0.14 port 22`），本地 `remotes/origin/codex/a` 已为最新已知提交 `54d2b07`；推送 `codex/c0` 前需确保网络代理/SSH 通道畅通。
   - 建议后续在系统或运行脚本中配置 `CUFSM_ROOT=D:\00-Code\cufsm-git`。
