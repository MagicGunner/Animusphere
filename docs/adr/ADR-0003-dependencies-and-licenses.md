# ADR-0003：锁定依赖包、许可证与核心隔离约束

P2 外部参考、候选库与商业分发审查见 [ADR-0006 第三方记录](ADR-0006-p2.md#第三方记录)。

- **状态**：已接受（任务 B 冻结）
- **日期**：2026-12-05
- **依据**：`AGENTS.md`、`docs/02-architecture.md`、`docs/08-risks.md`

## 锁定直接依赖清单

全部直接依赖通过 `Directory.Packages.props` 中央固定，并通过各项目 `packages.lock.json` 锁定完整传递依赖图（来源限定官方 `nuget.org`）。

| 包名 | 锁定版本 | 所属项目 | 许可证（SPDX） | 用途 |
|---|---|---|---|---|
| `MathNet.Numerics` | `5.0.0` | `Animusphere.Cufsm` | MIT | 核心数值计算基础库（任务 G 使用；严禁在公共 API 暴露） |
| `Avalonia` | `12.2.1` | `Animusphere.Desktop` | MIT | 跨平台桌面 UI 框架（支持 `net10.0`） |
| `Avalonia.Desktop` | `12.2.1` | `Animusphere.Desktop` | MIT | Windows / macOS / Linux 桌面宿主支持 |
| `Avalonia.Themes.Fluent` | `12.2.1` | `Animusphere.Desktop` | MIT | Fluent 基础主题 |
| `Avalonia.Fonts.Inter` | `12.2.1` | `Animusphere.Desktop` | MIT | 封装包 MIT，Inter 字体本体另受 SIL OFL 1.1 约束 |
| `Microsoft.Extensions.DependencyInjection` | `10.0.15` | `Animusphere.Desktop` | MIT | 桌面组合根依赖注入（与 .NET 10.0.15 运行时对齐） |
| `DocumentFormat.OpenXml` | `3.5.1` | `Animusphere.Desktop` | MIT | 无 Office 离线 `.xlsx` 导出（为任务 I 预留） |
| `Microsoft.NET.Test.Sdk` | `18.12.0` | `Animusphere.Cufsm.Tests` | MIT | VSTest 测试宿主 |
| `xunit` | `2.9.3` | `Animusphere.Cufsm.Tests` | Apache-2.0 | 单元测试框架 |
| `xunit.runner.visualstudio` | `4.0.2` | `Animusphere.Cufsm.Tests` | Apache-2.0 | `dotnet test` 测试适配器 |

## 核心隔离与合规约束

1. **核心禁止依赖**：`Animusphere.Cufsm` 仅允许依赖 .NET 10 基类库与 `MathNet.Numerics`，不得引入任何 UI、DI、数据库、网络、Excel、MATLAB 或 SAP2000 依赖。
2. **公共 API 封装**：`Animusphere.Cufsm` 对外只暴露原生 .NET 类型与本仓库契约记录，禁止在任何公开类型或成员签名中泄露 `MathNet.*`、`Avalonia.*`、`DocumentFormat.*` 或 `Microsoft.Extensions.*` 类型。
3. **商业可用与发布前审查**：当前全部直接依赖为 MIT 或 Apache-2.0 许可；正式对外分发前仍须由任务 O 生成完整传递依赖与第三方声明清单（含 Apache-2.0 NOTICE 与上游 CUFSM MIT 版权声明 `reference/licenses/CUFSM-MIT.txt`）。
4. **后续依赖变更流程**：其他任务如需新增或升级 NuGet 包（例如任务 G 评估原生 LAPACK/OpenBLAS 绑定），须提交变更说明并由集成人统一更新 `Directory.Packages.props`、`.csproj` 与 `packages.lock.json`。
