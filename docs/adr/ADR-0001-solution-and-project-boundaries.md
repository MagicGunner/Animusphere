# ADR-0001：解决方案、三项目边界、SDK 锁定与目标平台

- **状态**：已接受（任务 B 冻结）
- **日期**：2026-12-05
- **依据**：`docs/02-architecture.md`、`docs/08-risks.md`、`docs/tasks/C0/acceptance.md`

## 决策

1. **统一解决方案**：根目录固定使用 `Animusphere.slnx`，仅包含三个项目，且项目名、程序集名（`AssemblyName`）与根命名空间（`RootNamespace`）保持同名并使用 `Animusphere` 前缀：
   - `src/Animusphere.Cufsm/Animusphere.Cufsm.csproj`
   - `src/Animusphere.Desktop/Animusphere.Desktop.csproj`
   - `tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj`
   暂不提前建立 `Animusphere.Core`、`Animusphere.Sections`、`Animusphere.Visualization3D` 等空项目。

2. **单向依赖方向**：
   - `Animusphere.Desktop` → `Animusphere.Cufsm`
   - `Animusphere.Cufsm.Tests` → `Animusphere.Cufsm`（不引用 `Animusphere.Desktop`，保障 Linux 无界面核心测试独立性）
   - `Animusphere.Cufsm` 不引用任何其他项目，不依赖 Avalonia、DI 容器、数据库、网络、Excel/文件 I/O、MATLAB 或 SAP2000。
   - 依赖方向由 `tests/Animusphere.Cufsm.Tests/B/ArchitectureDependencyTests.cs` 强制断言。

3. **.NET 10 SDK 与包锁**：
   - `global.json` 锁定 `"version": "10.0.115"`、`"rollForward": "latestFeature"`、`"allowPrerelease": false`，防止同时安装 `.NET 11.0.100` 的环境发生主版本漂移，并兼容 GitHub Actions 上的 `10.0.x` 功能更新。
   - `Directory.Build.props` 统一启用 `net10.0`、`Nullable=enable`、`TreatWarningsAsErrors=true`、`Deterministic=true`、`RestorePackagesWithLockFile=true`，并在 CI（`ContinuousIntegrationBuild=true`）强制 `RestoreLockedMode=true`。
   - `Directory.Packages.props` 启用中央包管理（CPM）和传递依赖固定（`CentralPackageTransitivePinningEnabled=true`）；`NuGet.Config` 仅允许官方 `nuget.org` v3 源并启用 `packageSourceMapping`。

4. **目标 RID 与跨平台验证矩阵**：
   - `win-x64`（GitHub Actions `windows-latest`）：完整解决方案构建、核心测试与桌面启动自检。
   - `osx-arm64`（GitHub Actions `macos-latest`）：完整解决方案构建、核心测试与桌面启动自检。
   - `linux-x64`（GitHub Actions `ubuntu-latest`）：仅还原、构建并测试 `Animusphere.Cufsm` 与 `Animusphere.Cufsm.Tests`，持续验证核心无界面独立性。
   - `packages.lock.json` 保持 RID 无关的 `net10.0` 依赖图，确保三平台 `--locked-mode` 还原一致；自包含发布时由发布命令显式传 `-r win-x64` 或 `-r osx-arm64`。

5. **桌面组合根边界**：
   - Avalonia 入口与 DI 容器（`Microsoft.Extensions.DependencyInjection`）集中于 `src/Animusphere.Desktop/Bootstrap/`，为任务 H（输入编辑）、任务 I（存储与导出）、任务 M（结果可视化与批算）预留注册扩展点。

## 重评条件

- 第二个独立业务模块（如支架建模或规范验算）实际需要复用工程单位、材料或通用截面几何时，再拆分 `Animusphere.Core` / `Animusphere.Sections`。
- 桌面端出现明确的独立自动化 UI/文件往返测试需求时，再评估新增桌面测试项目。
