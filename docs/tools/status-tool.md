# Animusphere 状态检查工具

`scripts/Get-AnimusphereStatus.ps1` 读取指定仓库的主仓库及其全部已注册 Git
Worktree，生成 Markdown 或 JSON 状态报告。工具不会读取 Git 凭据、远程 URL 或账号配置。

## 要求

- PowerShell 7
- Git
- 可选检查需要 .NET SDK；项目期望版本由 `global.json` 指定

## 常用命令

从任意已注册 Worktree 运行，默认生成 Markdown：

```powershell
pwsh -NoProfile -File .\scripts\Get-AnimusphereStatus.ps1 `
  -Repository . `
  -Baseline 725b1e3
```

生成 JSON：

```powershell
pwsh -NoProfile -File .\scripts\Get-AnimusphereStatus.ps1 `
  -Repository . `
  -Baseline 725b1e3 `
  -Format Json
```

按任务编号或工作树筛选。普通字符串按包含关系匹配，也可使用 PowerShell 通配符：

```powershell
pwsh -NoProfile -File .\scripts\Get-AnimusphereStatus.ps1 `
  -Repository . `
  -Baseline 725b1e3 `
  -Task G2 `
  -Worktree "D:\00-Code\Animusphere-g2"
```

显式启用 Release 构建和测试：

```powershell
pwsh -NoProfile -File .\scripts\Get-AnimusphereStatus.ps1 `
  -Repository . `
  -Baseline 725b1e3 `
  -RunBuild `
  -RunTests
```

只指定 `-RunTests` 时，脚本会直接执行测试命令，不先构建。`-RunBuild`
与 `-RunTests` 同时指定时，测试命令使用 `--no-build`。

## 参数

| 参数 | 说明 |
|---|---|
| `-Repository` | 任意已注册 Worktree 或仓库根，默认当前目录 |
| `-Baseline` | 基线 ref；报告输出相对基线的 ahead/behind 和新增、删除、修改文件数 |
| `-Format` | `Markdown`（默认）或 `Json` |
| `-OutputPath` | 自定义报告路径；省略时写入系统临时目录 |
| `-Task` | 一个或多个任务筛选值，匹配工作树路径和分支 |
| `-Worktree` | 一个或多个筛选值，匹配工作树路径、分支或 HEAD |
| `-RunBuild` | 执行 Release 构建，默认关闭 |
| `-RunTests` | 执行 Release 测试，默认关闭 |

`-Task` 和 `-Worktree` 在各自参数内使用“任一匹配”，两个过滤器之间使用“同时匹配”。

## 安全边界

默认运行只读取仓库状态和本地工具版本，并将报告写入操作系统临时目录。
脚本不会执行 `reset`、`clean`、`checkout`、`merge`、`push`、`pull` 或
`worktree remove`。只有显式传入 `-RunBuild` 或 `-RunTests` 时才允许 .NET
在选中的工作树生成构建产物。

## 自动化测试

测试会在系统临时目录创建隔离 Git 仓库和 Worktree，不修改当前仓库：

```powershell
pwsh -NoProfile -File .\scripts\Tests\Get-AnimusphereStatus.Tests.ps1
```
