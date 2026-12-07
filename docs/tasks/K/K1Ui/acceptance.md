# Animusphere K1-UI 桌面界面交付与验收报告

## 1. 任务身份与治理核验

| 项目 | 实测值 |
|---|---|
| 执行任务 | K1 桌面 UI（仅负责截面编辑与网格可视化界面，不负责核心几何算法） |
| 独立工作树 | `C:/Users/MissBlue/.codex/worktrees/animusphere-k1-ui/Animusphere` |
| 分支 | `codex/k1-ui` |
| 开工基线 | `p3-k1-development-base` = `eaac2ac0b20640b577f1b6b241d65942c9dfca5c` |
| 代码与测试提交 | `233075047756b7b1540f3423744d76d53a9d5226` |
| 仅改白名单路径 | `src/Animusphere.Desktop/Editor/`、`tests/Animusphere.Cufsm.Tests/K1Ui/`、`docs/tasks/K/K1Ui/` |
| K1-Core 工作树核验 | 干净只读（`codex/k1-core` 零修改） |
| G3-R 冻结基线核验 | 干净只读（`codex/g3-r` HEAD = `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`） |
| K2 FSM 求解入口 | 永久保持锁定（`IsSolverExecutionUnlocked => false`），未启动 K2 计算 |
| 实测平台 | Windows x64（`.NET SDK 10.0.115`）；Linux x64 / macOS ARM64 为 `NotRun` |

## 2. 九项界面需求逐项实现与架构解耦

1. **截面编辑器主界面**：在 `EditorWorkspaceView.axaml` 构建三栏工程工作台（左：属性面板；中：2D 交互截面与网格画布；右：节点/板件/质量与诊断检查器），顶部集成模式切换与工程快捷栏，风格与 Animusphere 现有桌面端（Fluent + 高对比深色视口 + 双语 `zh-CN`/`en`）完全一致。
2. **开口截面与闭口截面编辑**：提供 **开口预设截面**（`Channel`、`LippedChannel`）与 **闭口预设截面**（`RectangularTube`、`RoundedCornerSquareTube` / ST170）独立切换，并同步更新几何参数与细分控制。
3. **自定义截面绘制与编辑**：独立实现 `CustomSectionEditorViewModel` 与交互画布工具（选择/拖动节点、点击绘制节点、依次点击连接板件、删除图元、网格捕捉、单板细分、闭合首尾环、统一壁厚、快速样例及“复制当前预设至自定义”）。
4. **材料、厚度与边界条件录入**：材料属性（E、ν、推导/显式 G、MPa/GPa 单位换算）、预设统一壁厚与自定义逐板厚度 `t`、构件端部边界条件（S-S / C-C / S-C，半波长 `a` 与实际构件长度 `L` 严格分离）及自定义截面逐节点自由度约束（`u, v, w, r`）。
5. **板件网格可视化**：`SectionCanvasControl` 渲染毫米网格坐标轴、板厚色带、按区域着色的板件中线、方向箭头、形心十字与包络尺寸标注，支持滚轮缩放、右键/中键平移与自适应复位。
6. **节点和板件编号显示**：画布工具栏默认开启并可切换 `节点编号 (N#)`、`板件编号 (S#)`、`板厚`、`网格坐标`、`形心与尺寸`、`节点约束`，画布与右侧节点/板件表双向选中联动。
7. **网格质量及几何错误诊断**：
   - **真实核心拓扑与几何诊断 `[CORE · SectionGeometryValidator]`**：自相交（`GEOM_STRIP_INTERSECTION`）、闭合断环（`GEOM_BROKEN_CLOSED_LOOP`）、重合节点、孤立节点、非连通网格等均直连既有核心并在画布以红色虚线与红圈高亮。
   - **K1 网格质量面板 `[MOCK · 等待 K1-Core 正式 DTO]`**：通过解耦接口 `IK1SectionModelingPort` 隔离，所有 UI 预览项明确标记 `[MOCK]` 徽章与免责声明，绝不伪装成真实核心验收或 K2 计算结果。
8. **属性修改后的实时预览**：修改几何、壁厚、材料、荷载或自定义节点/板件时，2D 网格、拓扑摘要与核心静态属性（`A`、形心、`Ixx`、`Izz`、参考节点应力 `σ`）实时刷新，无需等待冻结即可反馈。
9. **工程新建、保存与重新打开界面**：编辑器顶部提供工程快捷栏（新建/打开/保存/另存为），直连 Shell / `ActiveProjectWorkspace` 与 Task I `.animusphere` 存储端口；预设截面已实测通过完整新建、保存与无损重开。自定义截面草稿重开的跨目录缺口已登记于 [wiring-request-for-K1Core.md](wiring-request-for-K1Core.md)。

## 3. 修改与新增文件清单

- `src/Animusphere.Desktop/Editor/K1SectionModelingContracts.cs`（新增：解耦 `IK1SectionModelingPort`、真实核心委托适配器及显式 `[MOCK]` 质量预览 DTO）
- `src/Animusphere.Desktop/Editor/CustomSectionEditorViewModel.cs`（新增：自定义截面节点/板件/自由度约束 ViewModel 与样例）
- `src/Animusphere.Desktop/Editor/Views/SectionCanvasControl.cs`（新增：交互式 2D 截面与板件网格画布控件）
- `src/Animusphere.Desktop/Editor/DesktopEditorViewModel.cs`（升级：三模式编排、实时预览、双向选点、核心拓扑与 Mock 质量面板绑定，保持求解锁）
- `src/Animusphere.Desktop/Editor/PresetSectionEditorViewModel.cs`（新增开口/闭口预设分组与外部草稿脏通知钩子，保持 Task H 守卫兼容）
- `src/Animusphere.Desktop/Editor/EditorCatalog.cs` & `EditorLabels.cs`（补齐 K1-UI 全部 `zh-CN`/`en` 双语词条）
- `src/Animusphere.Desktop/Editor/EditorServiceCollectionExtensions.cs`（注册 `IK1SectionModelingPort` 与 `CustomSectionEditorViewModel`）
- `src/Animusphere.Desktop/Editor/Views/EditorWorkspaceView.axaml` & `.axaml.cs`（升级为三栏工程界面并接线画布与工程快捷操作）
- `tests/Animusphere.Cufsm.Tests/K1Ui/K1UiStaticGuardAndContractTests.cs`（新增：静态架构守卫、双语齐备校验、核心开/闭口/自定义与错误诊断回归）
- `docs/tasks/K/K1Ui/acceptance.md`、`wiring-request-for-K1Core.md`、`win-x64-verification.json`（交付与兼容性报告）

## 4. 构建、自动化测试与实机 EXE 验收记录

| 阶段 | 命令 / 检查 | 退出码 | 结果摘要 |
|---|---|---:|---|
| 锁定还原 | `dotnet restore Animusphere.slnx --locked-mode` | 0 | Pass（SDK 10.0.115） |
| Release 构建 | `dotnet build Animusphere.slnx -c Release --no-restore` | 0 | Pass（0 警告，0 错误） |
| 全部 xUnit 测试 | `dotnet test Animusphere.slnx -c Release --no-build` | 0 | **297 / 297 通过**（含既有 292 项 + K1-UI 5 项，0 跳过） |
| Win-x64 发布 | `dotnet publish src/Animusphere.Desktop -c Release -r win-x64 --self-contained true`（临时干净副本） | 0 | Lockfile contentHash 校验 PASS，生成 355 个文件 |
| 打包 EXE 启动冒烟 | `Animusphere.Desktop.exe --smoke-test` | 0 | `Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| 打包 EXE Shell 验收 | `Animusphere.Desktop.exe --verify-shell` | 0 | 双语审计干净、语言切换草稿/脏状态/哈希保护通过 |
| 打包 EXE Product 验收 | `Animusphere.Desktop.exe --verify-product` | 0 | ST170、工程保存/新建/重开、1000 对参考曲线与三维联动、求解锁全通过 |
| 打包 EXE 直接图形启动 | 从包目录直接启动 `Editor\Animusphere.Desktop.exe` | 0* | 主窗口句柄 `1049912`，实载自包含 `Editor\coreclr.dll`；窗口句柄核验后由测试脚本结束进程 |
| K1-UI 9 场景实跑验证 | `K1UiLiveVerifier` 直载发布目录 `Editor\Animusphere.Desktop.dll` | 0 | **20 / 20 断言全部通过**（含开/闭口、自定义绘制/约束、自相交报错、Mock 徽章、材料壁厚实时预览、边界条件与 `.animusphere` 往返） |

## 5. Windows x64 可运行交付物、截图与 SHA-256

- **完整运行目录**：`D:/00-Code/Animusphere-Evidence/releases/K1-UI-2330750-win-x64`（共 355 个文件，含 `Editor.cmd`、`Editor/Animusphere.Desktop.exe`、`README.txt`、`SOURCE.txt`、`notices/`、`benchmarks/fixtures/official_batchcufsm5/`、`screenshots/`、`test-report/`、`SHA256SUMS`）
- **发布压缩包**：`D:/00-Code/Animusphere-Evidence/releases/K1-UI-2330750-win-x64.zip`

| 交付文件 | SHA-256 |
|---|---|
| `Editor/Animusphere.Desktop.exe` | `fcc7c66bf95d7df75d8451b35132fc7deeea5261e9b313c5984691369627741a` |
| `SHA256SUMS`（355 文件逐项清单） | `9675545505d5fe93f34a1f65e638a73dde893591f0b0a299cfc14ef2cd298658` |
| `K1-UI-2330750-win-x64.zip` | `f6f5451b33a79527fa40a1a92cecbf1c203abb5277230f93f56ff58d65db83d1` |

### 实机运行截图清单（位于发布目录 `screenshots/k1-ui/`，另附 `screenshots/product/` 与 `screenshots/shell/`）

| 截图 | 覆盖场景 | 字节数 | SHA-256 |
|---|---|---:|---|
| `01-closed-st170-zh.png` | 闭口预设 ST170 主界面、节点/板件编号、壁厚色带、形心尺寸、实时属性与节点表 | 252,788 | `fa21fe96f276d184f7e4af07dc5ed00f2b1b2842d4ed33b3433681a1b5a1527c` |
| `02-open-lipped-channel-zh.png` | 开口卷边槽钢 `LippedChannel` 编辑、板件列表与实时网格 | 231,551 | `1a6d1085c4ea1013364f077bda32bc45d464fd37977bc2fd430591e4fa5f965f` |
| `03-custom-z-section-edit-zh.png` | 自定义开口 Z 形绘制（新增节点/板件）与节点自由度约束 `u,w` 可视化 | 239,241 | `c309de34e47d9d4a1c92937fd4972fb2fb9e4ed5041397a703ea4b285e63b03f` |
| `04-custom-error-diagnostics-mock-quality-zh.png` | 自相交/断环几何错误红线高亮、`SectionGeometryValidator` 诊断与显式 `[MOCK]` 质量面板 | 242,976 | `9b18eb84a9531f52b32d4311452d132a5551bdd4620e56f3127ba2dcfa7fb746` |
| `05-material-thickness-live-preview-en.png` | 英文界面、材料 `E` 与壁厚 `t=6 mm` 实时属性更新及 `[MOCK]` 质量预览项 | 322,836 | `5560f6bdf6e1b3a2b3fd0350f722648b7e4a1db7006106d5c6bcd47cd4fb0208` |
| `06-boundary-case-lock-zh.png` | 一般边界条件（S-C、纵向项 `m`）、半波长/实长分离及 K2 求解锁定 | 276,324 | `cc9a1deba05f0762a2deadb68bbd6005888e233e6ebea0e632c5b90306458cee` |
