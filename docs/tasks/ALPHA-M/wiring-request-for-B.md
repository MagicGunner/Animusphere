# Animusphere · ALPHA-M 向 B（集成人）与 Shell 提交的接线说明与跨界缺口单

- **提交来源**：`ALPHA-M`（分支 `codex/alpha-m`，基点 `alpha2-product-a1` = `c6516a971ad00937c5781f06a108c6ade80aaafa`）
- **目标对象**：B 职能集成人（独占 `src/Animusphere.Desktop/Bootstrap/`）与 `ALPHA-SHELL` 维护人（独占 `src/Animusphere.Desktop/Shell/`）

---

## 1. `Bootstrap/DesktopCompositionRoot.cs` 最小接线步骤

`src/Animusphere.Desktop/Modes/ModesServiceCollectionExtensions.cs` 已提供独立注册扩展 `AddDesktopModes()`：

```csharp
using Animusphere.Desktop.Modes;

// 在 services.AddDesktopLocalization(); 之后、BuildServiceProvider() 之前调用：
services.AddDesktopModes();
```

说明：
1. `AddDesktopModes()` 自动向 `ALPHA-I18N` 注册 `ModesCatalog.Create()`（前缀 `modes`，已通过 `ILocalizationService.Audit().IsClean` 与 `common`/`shell` 联合审计，共 330 键 0 问题）。
2. 自动注册 `Mode3DViewModel`、`Mode3DWorkspaceView` 与 `IShellModuleViewProvider`（`Mode3DModuleViewProvider`，挂载 `ShellModuleSlot.Mode3D`）。
3. 组合根通过 `ValidateScopes = true, ValidateOnBuild = true` 严格校验，不引入任何新 NuGet 依赖或 `unsafe` 代码。
4. 产品路径 `src/Animusphere.Desktop/Modes/` 仅消费 `IWorkspaceResultAccessor`（与 `ILocalizationService`），不读取参考文件、不夹取索引、不回退合成数据；数据校验与 76 DOF 解码由 `ALPHA-REF` 负责。

---

## 2. 跨界缺口建议（供 `ALPHA-SHELL` / B 修复，不在 ALPHA-M 白名单内）

在检查 `src/Animusphere.Desktop/Shell/` 宿主接线时，发现一处会影响只读参考三维交互的跨界问题：

- **位置**：
  - `src/Animusphere.Desktop/Shell/Views/ShellWorkspaceView.axaml` 第 198 行：`<ContentControl ... IsEnabled="{Binding IsEditorInteractive}" Content="{Binding ActiveHostedControl}" />`
  - `src/Animusphere.Desktop/Shell/ShellViewModel.cs` 第 238 行：`public bool IsEditorInteractive => !_workspace.IsReadOnlyReference;`
- **现象**：当工作区加载只读参考数据（`IsReadOnlyReference == true`）后，整个中央宿主 `ContentControl` 会被置为 `IsEnabled = false`。这会导致用户在切换到 `ShellModuleSlot.Mode3D`（以及 `BucklingCurve`、`ReferenceInspector`）查看只读参考算例时，无法进行三维旋转、缩放、动画或 PNG 导出交互。
- **建议修复**（由 Shell 所有者或集成人 B 实施）：
  - 将 `ContentControl.IsEnabled` 改为仅在编辑器槽位禁用，例如：
    ```csharp
    public bool IsHostedControlInteractive => !IsEditorSlotActive || !_workspace.IsReadOnlyReference;
    ```
    并在 `ActiveSlot` 切换及 `WorkspaceChanged` 时通知 `IsHostedControlInteractive` 变更。
  - 这样只读参考下编辑器仍保持只读保护，同时 `Mode3D` / `BucklingCurve` / `ReferenceInspector` 可正常交互浏览。

---

## 3. 端口依赖汇总

| 消费端口 | 来源模块 | 用途 |
| --- | --- | --- |
| `IWorkspaceResultAccessor` | `ALPHA-SHELL` (A1) | 订阅 `WorkspaceChanged` / `SelectionChanged`，读取 `ActiveResult` / `ActiveSelection` / `HasCurrentUsableResult` / `IsSyntheticDevelopmentModeEnabled`，调用 `TryResolveEigenpair(ModeSelectionKey)` |
| `ILocalizationService` | `ALPHA-I18N` (A1) | 注册 `ModesCatalog`（`modes.*`），订阅 `LanguageChanged` 就地刷新双语界面而不重置相机与场景 |
| `IShellModuleViewProvider` | `ALPHA-SHELL` (A1) | 向 `ShellModuleSlot.Mode3D` 提供 `Mode3DWorkspaceView` |
| `ModeShapeSampler` | `Task F` (`Animusphere.Cufsm`) | 复用核心 Hermite 三维模态重构与 `S-C` 反向显示映射 |
