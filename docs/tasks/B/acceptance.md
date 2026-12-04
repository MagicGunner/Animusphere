# Animusphere · 任务 B（最小项目骨架与公共契约）验收报告

- **交付日期**：2026-12-05
- **执行工作树**：`D:\00-Code\Animusphere-b`
- **执行分支**：`codex/b`（已推送至 `origin/codex/b`，未合并至 `master`）
- **基点提交**：`ff9b43e`（包含任务 A `54d2b07` 与任务 C0 `ff9b43e` 全部成果）
- **契约版本**：`ContractSchemaVersion = 1.0.0`、`ProjectPackageSchemaVersion = 1.0.0`
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）

---

## 1. 验收结论摘要

| 验收项 | 状态 | 实测证据摘要 |
|---|---|---|
| `Animusphere.slnx` 与三项目结构 | **Passed** | 仅含 `Animusphere.Cufsm`、`Animusphere.Desktop`、`Animusphere.Cufsm.Tests`，程序集与根命名空间同名且使用 `Animusphere` 前缀 |
| `.NET 10` SDK 锁定（`global.json`） | **Passed** | `version: 10.0.115`、`rollForward: latestFeature`、`allowPrerelease: false`；本机在并存 `11.0.100` 时精确激活 `10.0.115`；CI 激活 `10.0.404` |
| 核心隔离与单向依赖断言 | **Passed** | `ArchitectureDependencyTests` 断言 `Animusphere.Cufsm` 无项目引用、无 Avalonia/DI/OpenXML/DB/网络引用，公共 API 不暴露 `MathNet.*` 等第三方类型 |
| 公共工程约定与契约模型（v1.0.0） | **Passed** | 冻结单位、右手系与符号规则（保留 A-01 `UnverifiedPendingA01`）、`4np` 自由度映射、材料模型、预设+自定义截面、三维模态未放大采样、特征求解接口、批算与存储清单 |
| 本机 `win-x64` 构建、测试与桌面自检 | **Passed** | `dotnet restore --locked-mode`、`Release` 构建 0 警告 0 错误、`xUnit` 27/27 通过、`Animusphere.Desktop --smoke-test` 退出码 `0` |
| GitHub Actions `linux-x64` 无界面核心 CI | **Passed** | Run `47393943844` / Job `145254335686`（14s）：SDK `10.0.404`、`x86_64`、锁定还原、Release 0 警告 0 错误、27/27 通过 |
| GitHub Actions `win-x64` 完整 CI | **Passed** | Run `47393943844` / Job `145254336385`（2m40s）：SDK `10.0.404`、`X64`、锁定还原、Release 0 警告 0 错误、27/27 通过、桌面 `--smoke-test` 通过 |
| GitHub Actions `osx-arm64` CI | **Blocked** | Run `47393943844` / Job `145254336633` 等待 15m1s 后因 GitHub 托管 macOS ARM64 运行器容量受限未能分配实例（`The job was not acquired by Runner of type hosted even after multiple attempts`），非代码或配置错误；需待托管容量恢复后重跑或由 macOS ARM64 实机补测 |
| 任务范围边界（非提前实现项） | **Passed** | 未实现任何 CUFSM 数值算法（任务 D–L），未实现任务 V 三维渲染器，未修改白名单外任何文件 |

---

## 2. 阶段提交与白名单核查

### 2.1 分阶段提交记录（基点 `ff9b43e` 之上）

1. `86b5085` — `build(b): create Animusphere.slnx, .NET 10 SDK lock, three projects and desktop bootstrap`
2. `22ee48a` — `feat(b): implement engineering foundations and CUFSM v1 public contracts`
3. `6dbf580` — `test(b): add architecture dependency assertions and contract invariant tests`
4. `75ddf7f` — `ci(b): add three-platform GitHub Actions workflow and ADRs`
5. 本验收文档提交（`docs/tasks/B/acceptance.md`）

### 2.2 白名单合规检查

执行 `git diff --name-only ff9b43e..HEAD` 与 `git diff --check ff9b43e..HEAD`（退出码 `0`，无空白错误），全部变更严格落在 `docs/agents/B.md` 白名单内：

- 根目录：`Animusphere.slnx`、`global.json`、`Directory.Build.props`、`Directory.Packages.props`、`NuGet.Config`、`.gitattributes`
- 项目文件与包锁：`src/Animusphere.Cufsm/Animusphere.Cufsm.csproj` + `packages.lock.json`、`src/Animusphere.Desktop/Animusphere.Desktop.csproj` + `packages.lock.json`、`tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj` + `packages.lock.json`
- 核心工程与契约：`src/Animusphere.Cufsm/Engineering/*`（7 个文件）、`src/Animusphere.Cufsm/Contracts/*`（6 个文件）
- 桌面最小启动：`src/Animusphere.Desktop/Bootstrap/*`（8 个文件）
- 自动化测试：`tests/Animusphere.Cufsm.Tests/B/*`（4 个文件）
- CI 与架构决策：`.github/workflows/ci.yml`、`docs/adr/*`（4 个文件）、`docs/tasks/B/acceptance.md`

---

## 3. 公布的锁定配置与下游标准命令

### 3.1 锁定 SDK 与直接依赖（详见 `docs/adr/ADR-0003-dependencies-and-licenses.md`）

- **.NET SDK**：`global.json` 锁定 `10.0.115`（`rollForward: latestFeature`、`allowPrerelease: false`）
- **核心库 `Animusphere.Cufsm`**：`MathNet.Numerics 5.0.0`（MIT）
- **桌面端 `Animusphere.Desktop`**：`Avalonia 12.2.1`、`Avalonia.Desktop 12.2.1`、`Avalonia.Themes.Fluent 12.2.1`、`Avalonia.Fonts.Inter 12.2.1`、`Microsoft.Extensions.DependencyInjection 10.0.15`、`DocumentFormat.OpenXml 3.5.1`（均为 MIT）
- **测试项目 `Animusphere.Cufsm.Tests`**：`Microsoft.NET.Test.Sdk 18.12.0`（MIT）、`xunit 2.9.3`（Apache-2.0）、`xunit.runner.visualstudio 4.0.2`（Apache-2.0）

### 3.2 下游任务统一验证命令

```powershell
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal
dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test
```

Linux x64 无界面核心验证命令：

```bash
dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode
dotnet build tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-restore
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal
```

---

## 4. 逐项实测验收证据

### 4.1 本机 Windows x64（`Microsoft Windows 10.0.26300`, `X64`, `.NET SDK 10.0.115`）

| 执行命令 | 退出码 | 关键结果 |
|---|---|---|
| `dotnet --version` | `0` | `10.0.115`（确认未被本机 `11.0.100` 覆盖） |
| `dotnet clean Animusphere.slnx -c Release` | `0` | 清理完成 |
| `dotnet restore Animusphere.slnx --locked-mode` | `0` | 三个项目包锁校验通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 个警告，0 个错误`（4.30s） |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal` | `0` | `测试总数: 27，通过数: 27`（xUnit VSTest Adapter `v4.0.2`，`.NET 10.0.15`） |
| `dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode` & `dotnet build ... -c Release --no-restore` | `0` | 无界面子集命令核对通过（`0 个警告，0 个错误`） |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |

### 4.2 GitHub Actions 三平台 CI（Run `47393943844`，提交 `75ddf7f`）

- 链接：`https://github.com/MagicGunner/Animusphere/actions/runs/47393943844`
- **`Headless Core & Tests (linux-x64)`（Job `145254335686`）**：**Passed**（14s）
  - `Active SDK: 10.0.404 | Arch: x86_64 | TargetRID: linux-x64`
  - Release 构建 `0 Warning(s), 0 Error(s)`；`Total tests: 27` 全部通过。
- **`Build & Test (win-x64)`（Job `145254336385`）**：**Passed**（2m40s）
  - `Active SDK: 10.0.404 | ProcessArchitecture: X64 | OS: Microsoft Windows 10.0.26100 | TargetRID: win-x64`
  - Release 构建 `0 Warning(s), 0 Error(s)`；`Total tests: 27` 全部通过；桌面自检输出 `Animusphere.Desktop smoke-test OK`。
- **`Build & Test (osx-arm64)`（Job `145254336633`）**：**Blocked**（15m1s）
  - 原因：GitHub 托管 macOS ARM64 运行器容量受限导致未能分配执行机（`The job was not acquired by Runner of type hosted even after multiple attempts`）。

---

## 5. 遗留问题、阻塞项与未执行项

1. **`osx-arm64` 平台验证（Blocked）**：
   - 本机为 Windows x64 且 GitHub Actions `macos-latest` 本次因托管容量受限超时未获分配；推送本验收报告后将自动触发新一轮 CI，或在后续容量恢复时通过 `workflow_dispatch` / 实机补测闭环 `osx-arm64` 证据。
2. **任务 A 遗留项 A-01（主轴弯曲符号与转角单位）**：
   - 契约 `CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus` 已显式保持为 `UnverifiedPendingA01`，待任务 C（MATLAB 基准）与任务 E（属性与加载）实测消解后方可通过变更单解除限制。
3. **本机 SSH 端口 22 代理提示**：
   - 本机默认 `github.com:22` 存在代理中断（与任务 C0 报告一致），推送时通过 `git -c core.sshCommand="ssh -o HostName=ssh.github.com -p 443" push` 使用 GitHub 官方 SSH 443 端口稳定完成，未改动仓库远程配置或系统设置。
4. **GitHub Actions Node.js 20 弃用提示（非阻塞警告）**：
   - CI 日志提示 `actions/checkout@v4` 与 `actions/setup-dotnet@v4` 目标运行于 Node.js 20（当前由 runner 自动映射至 Node.js 24 正常运行）；后续可在稳定新版发布后统一升级。
5. **本机单次 MSBuild 并发节点复用抖动（已复核）**：
   - 本机连续无停顿调用多轮构建时曾出现一次瞬态 `MSB4166` 子节点退出；执行 `dotnet build-server shutdown` + 干净 Release 重建后完全通过且 CI 无复现。
6. **未执行项（NotRun，非任务 B 范围）**：
   - MATLAB 基准导出与对标（任务 C/N）：`NotRun`
   - CUFSM 数值求解与离散收敛验证（任务 D–L）：`NotRun`
   - 桌面图形窗口交互与三维渲染性能验收（任务 V/H/M）：`NotRun`

---

## 6. 后续任务启动条件判断

基于 `origin/codex/b`，以下并行任务均已满足架构与契约前置条件（须等待审阅或按规划指示启动）：
- **任务 C（基准维护）**：已具备 A + C0 + B 的契约与映射基线。
- **任务 D（几何）、E（属性与加载）、F（纵向函数与三维采样）、G（数值后端）、H（桌面输入）、I（项目包存储与 Excel 导出）**：均可直接基于冻结的 `Animusphere.Cufsm` 契约与 `Directory.Packages.props` 锁定依赖并行实施。
