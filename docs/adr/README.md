# Animusphere · 架构决策记录（ADR）索引

[ADR-0009 普通 FSM 受限交付](ADR-0009-delivery.md)规定当前准入和停止条件。

[ADR-0008 双线并行、单窗与同源联动](ADR-0008-dual-track.md) 决定当前架构与版本边界。

数值准入依据为 [ADR-0007 普通 FSM 后端与阶段试用](ADR-0007-alpha.md)。原 [ADR-0006](ADR-0006-p2.md) 数值门槛继续有效。

[ADR-0005 · P1 分层验收及 G1 隔离](ADR-0005-p1.md)

本目录记录任务 B（架构集成）冻结的工程结构、依赖边界、契约约定与第三方依赖决策。共享契约（`ContractSchemaVersion = 1.0.0`）变更前须先提变更单并更新对应 ADR，再由集成人更新版本并重跑受影响测试。

## ADR 清单

- [ADR-0006 · P2 数值后端准入](ADR-0006-p2.md)
- [ADR-0005 · P1 分层验收](ADR-0005-p1.md)

- [ADR-0001：解决方案、三项目边界、SDK 锁定与目标平台](ADR-0001-solution-and-project-boundaries.md)
- [ADR-0002：公共工程单位、坐标系、自由度映射与 v1.0.0 契约](ADR-0002-units-coordinates-dof-and-contracts.md)
- [ADR-0004：集成边界与三维渲染决策](ADR-0004-integration.md)
- [ADR-0003：锁定依赖包、许可证与核心隔离约束](ADR-0003-dependencies-and-licenses.md)

## 面向后续任务的标准构建与测试命令

所有后续任务（C–O）须在锁定 `.NET 10` SDK（`global.json` 指向 `10.0.115`、`rollForward: latestPatch`）下执行以下命令：

```powershell
# 1. 核对当前激活 SDK 为 10.0.x（禁止漂移至 11.x）
dotnet --version

# 2. 完整解决方案锁定模式还原（Windows x64 / macOS ARM64）
dotnet restore Animusphere.slnx --locked-mode

# 3. 完整解决方案 Release 构建
dotnet build Animusphere.slnx -c Release --no-restore

# 4. 核心与契约自动化测试（Release）
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal

# 5. 桌面组合根与启动自检（无窗口驻留）
dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test
```

Linux x64 无界面核心验证命令：

```bash
dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode
dotnet build tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-restore
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal
```
