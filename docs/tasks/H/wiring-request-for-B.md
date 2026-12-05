# Animusphere · 任务 H 向任务 B 与集成人的接线变更申请

- **申请来源**：任务 H（桌面输入），分支 `codex/h`，基点提交 `e90179d04f676d357ffa3c2ba14c904392f8a7ed`
- **日期**：2026-12-05
- **申请对象**：任务 B（组合根 / 桌面启动 / 项目文件与测试工程独占维护者）与集成人
- **原因**：`docs/agents/H.md` 白名单严格限定任务 H 仅可编辑 `src/Animusphere.Desktop/Editor`、`tests/Animusphere.Cufsm.Tests/H`、`docs/tasks/H`。以下接线文件位于 B 独占路径，任务 H 保持只读未改，特提交精确最小变更说明供审定并由 B 执行。

---

## 1. 桌面组合根接线（`src/Animusphere.Desktop/Bootstrap/DesktopCompositionRoot.cs`）

`EditorServiceCollectionExtensions.AddDesktopEditor(this IServiceCollection services)` 已在 `src/Animusphere.Desktop/Editor/EditorServiceCollectionExtensions.cs` 就绪并通过 `ValidateScopes = true`、`ValidateOnBuild = true` 验证。

建议 B 在 `DesktopCompositionRoot.ConfigureServices` 中补充：

```csharp
using Animusphere.Desktop.Editor;
...
services.AddDesktopEditor();
```

注册清单（均无第三方 DI 之外的新增依赖）：
- Singleton：`EditorResultStateTracker`、`MaterialEditorViewModel`、`PresetSectionEditorViewModel`、`LoadingEditorViewModel`、`AnalysisModeEditorViewModel`、`DesktopEditorViewModel`
- Transient：`EditorWorkspaceView`

---

## 2. 主窗口承载接线（`src/Animusphere.Desktop/Bootstrap/MainWindow.*`）

当前 `MainWindow.axaml` 仅展示骨架契约信息。建议 B 在确认桌面壳层布局后将 `EditorWorkspaceView` 注入主窗口：

1. 在 `MainWindowViewModel` 中注入 `DesktopEditorViewModel Editor { get; }`（或由 `MainWindow` 构造函数注入 `EditorWorkspaceView`）。
2. 在 `MainWindow.axaml` 中引入 `xmlns:editorViews="using:Animusphere.Desktop.Editor.Views"`，将 `<editorViews:EditorWorkspaceView DataContext="{Binding Editor}" />` 置于主内容区，并适当放宽默认窗口尺寸（如 `Width="1040" Height="760"`）。
3. 保持主窗口内对未验证求解入口与 A-01 主轴弯矩的锁定提示不变。

---

## 3. 桌面自检扩展建议（`src/Animusphere.Desktop/Bootstrap/Program.cs`）

建议在 `Program.RunStartupSmokeTest()` 中增加解析 `DesktopEditorViewModel` 并核对：
- `editor.IsInputValid == true`
- `editor.IsSolverExecutionUnlocked == false`
- `editor.IsPrincipalAxisLocked == true`
- `editor.ValidateAndFreeze().IsValid == true`

从而使 Windows x64 / macOS ARM64 CI 的 `--smoke-test` 能够持续验证桌面编辑器的 DI 解析、默认 ST170 冻结与安全锁定。

---

## 4. 桌面自动化测试缺口与长期接线申请

- **当前缺口**：`tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj` 受 `ArchitectureDependencyTests.SolutionAndProjects_MustSatisfyThreeProjectUnidirectionalDependencyGraph` 约束，仅允许引用 `Animusphere.Cufsm`（以保障 `linux-x64` 无界面核心 CI 零桌面依赖）。因此任务 H 无法在 `Animusphere.Cufsm.Tests` 中直接引用 `Animusphere.Desktop.Editor` 类型进行编译期联测。
- **本轮缓解**：
  1. 在 `tests/Animusphere.Cufsm.Tests/H` 补充 17 项核心契约边界测试与源码静态守卫测试（已随 `Animusphere.Cufsm.Tests` 全量通过）。
  2. 在本机 Windows x64 上通过隔离临时验证程序（不入库）直接加载 `Animusphere.Desktop.dll` 执行 50 项桌面 Editor 运行时断言，全部通过（详见证据报告 `docs/tasks/H/acceptance.md`）。
- **建议 B 评估的长期方案**：
  - 按 `docs/02-architecture.md` 第 13 行“确有需要再建桌面测试项目”的约定，在任务 H/I/M 集成阶段由 B 决定是否新增 `tests/Animusphere.Desktop.Tests`（仅在 `desktop-and-core` 的 `win-x64` 与 `osx-arm64` CI 任务运行，`linux-headless-core` 继续仅测 `Animusphere.Cufsm.Tests`），并将本轮 50 项动态验证迁移为常驻 CI 用例。
