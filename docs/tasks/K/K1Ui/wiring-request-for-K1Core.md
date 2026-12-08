# K1-UI -> K1-Core 接口兼容性与接线需求说明

- **提交方**：Antigravity · Gemini Neon High（K1-UI）
- **分支与工作树**：`codex/k1-ui` (`C:/Users/MissBlue/.codex/worktrees/animusphere-k1-ui/Animusphere`)
- **开工基线**：`p3-k1-development-base` = `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`
- **代码提交**：`233075047756b7b1540f3423744d76d53a9d5226`

## 1. 当前已直连的真实核心契约（零重复实现）

K1-UI 未重复开发任何几何引擎、网格离散算法或核心数据模型。所有实时截面构建、拓扑检查、薄壁属性与参考应力预览均通过 `src/Animusphere.Desktop/Editor/K1SectionModelingContracts.cs` 中的 `IK1SectionModelingPort` 委托给既有 `Animusphere.Cufsm`：

- `SectionMeshBuilder.BuildMesh(SectionDefinition, CancellationToken)`（支持 `PresetTemplate` 与 `CustomManualMesh`）
- `SectionGeometryValidator.Analyze(IReadOnlyList<SectionNode>, IReadOnlyList<SectionStrip>, SectionTopologyKind)`
- `SectionPropertiesCalculator.ComputeProperties(SectionMesh)`
- `ReferenceStressBuilder.BuildReferenceStress(SectionMesh, LoadingDefinition, SectionPropertiesResult)`
- 核心 DTO：`SectionDefinition`、`CustomSectionDefinition`、`SectionNode`、`SectionStrip`、`NodeDofFlags`、`SectionMesh`、`SectionMeshTopologyReport`、`MaterialDefinition`、`LoadingDefinition`、`AnalysisInput`。

## 2. 显式标记为 MOCK 的占位区（等待 K1-Core 正式 DTO 与接口）

| UI 位置 | 当前实现 | 替换方式 |
|---|---|---|
| 右侧 `质量与诊断` 页签中的 **K1 网格质量面板** | `CoreBackedK1SectionModelingPort.BuildMockQualityPreview(...)` 返回 `K1MockMeshQualityPreview`（`IsMock = true`，界面显著展示 `MOCK 模拟预览 · 待接 K1-Core 接口` 徽章与免责声明，所有行前缀 `[MOCK]`） | K1-Core 发布正式网格质量 DTO 与公共服务接口后，由集成人在 `EditorServiceCollectionExtensions.AddDesktopEditor` 中注入 K1-Core 实现替换 `IK1SectionModelingPort` 即可，无需改动 XAML 布局与画布。 |

## 3. 需由 K1-Core / 集成人处理的白名单外缺口

以下目录位于 K1-UI 白名单之外（由 K1-Core / Codex 集成人独占），K1-UI 未触碰这些路径，现提交接线建议：

1. **自定义截面草稿的工程重开往返（`src/Animusphere.Desktop/Workspace/EditorDraftSnapshot.cs` & `Storage/`）**
   - 现状：预设截面（开口/闭口）已通过 `EditorDraftSnapshot` + `ProjectPackageWriter/Reader` 完整实现 `.animusphere` 新建、保存与无损重开；自定义截面在保存时已将冻结 `SectionMesh`（`SourceKind = CustomManualMesh`）写入 `FrozenAnalysisInput`，但 `EditorDraftSnapshot` 尚无 `ActiveSectionMode` 及 `CustomSectionNodes` / `CustomSectionStrips` 字段，因此重开自定义截面草稿目前回退到预设草稿字段。
   - 建议：K1-Core / 集成人在 `EditorDraftSnapshot` 与 `ProjectPackageDtos` 中以向后兼容方式扩展自定义截面草稿字段，并在 `EditorDraftSnapshot.Capture` / `ApplyTo` 中对接 `DesktopEditorViewModel.ActiveSectionMode` 与 `DesktopEditorViewModel.CustomSection`。
2. **核心正式网格质量与模板扩展 DTO（`src/Animusphere.Cufsm/Contracts/` & `Geometry/`）**
   - 现状：当前 `PresetSectionKind` 包含 4 类基础预设（`Channel`、`LippedChannel`、`RectangularTube`、`RoundedCornerSquareTube`）。K1-UI 在自定义模式提供了开口 Z 形、开口几字形（Hat/Omega）等坐标样例直连 `SectionDefinition.FromCustomMesh`。
   - 建议：若 K1-Core 在 `PresetSectionKind` 新增 Z 形、几字形或圆角控制增强 DTO，以及正式的 `SectionMeshQualityReport` DTO，请固定提交 SHA 后通知 K1-UI 接入 `IK1SectionModelingPort`。
3. **脏状态追踪直连（`src/Animusphere.Desktop/Workspace/ActiveProjectWorkspace.cs`）**
   - 现状：因 `ActiveProjectWorkspace` 位于白名单外，K1-UI 通过 `PresetSectionEditorViewModel.NotifyExternalSectionDraftModified` 桥接自定义编辑事件以触发工作区脏标记与结果失效。
   - 建议：集成人可在 `ActiveProjectWorkspace` 构造函数中直接订阅 `_editor.CustomSection.InputChanged` 并移除该桥接调用。
4. **Task H 静态守卫兼容（`tests/Animusphere.Cufsm.Tests/H/DesktopEditorStaticGuardTests.cs`）**
   - 现状：K1-UI 将自定义截面编辑完整隔离在 `CustomSectionEditorViewModel.cs` 与 `K1SectionModelingContracts.cs`，保持 `PresetSectionEditorViewModel.cs` 100% 通过 Task H 既有静态守卫（全部 297/297 测试通过，含 Task H 与 Task B 全部既有测试）。

## 4. 安全锁与范围确认

- **K2 普通 FSM 求解锁**：保持锁定（`IsSolverExecutionUnlocked => false`），未引入任何 K2 组装/求解代码。
- **A-01 主轴弯矩锁**：保持锁定（仅开放形心几何轴 `Mx`、`Mz`）。
- **G3-R 冻结基线与 K1-Core 工作树**：完全只读，零修改。
