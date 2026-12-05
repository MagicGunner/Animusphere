# Animusphere · 任务 D（几何与中线网格）验收报告

- **交付日期**：2026-12-05
- **执行工作树**：`D:\00-Code\Animusphere-d`（沿用既有工作树，未重建）
- **执行分支**：`codex/d`（仅本地分阶段提交，未推送、未合并）
- **基点提交**：`cd8294a`（`docs: record independent P0 review, platform gates and next task briefs`）
- **契约与方法版本**：`ContractSchemaVersion = 1.0.0`（未修改公共契约），`Geometry MethodVersion = 1.0.0`
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`

---

## 1. 验收结论摘要

| 验收项 | 状态 | 实测证据摘要 |
|---|---|---|
| 四类预设截面有向中线网格与直段/圆角分组 | **Passed** | `Channel`、`LippedChannel`、`RectangularTube`、`RoundedCornerSquareTube` 尖角与圆角均通过确定性、尺寸、对称性、切点连续与分组断言 |
| ST170 全部 41 档壁厚与外 R40 同心偏置 | **Passed** | `thicknessTenthsMm = 20..60`（2.0–6.0 mm）41 档全量验证中线边长 `170-t`、中线圆角 `40-t/2`、圆心 `(±45, ±45)`、平直段 90 mm、解析面积恒等式及四重对称 |
| 闭环接缝、重编号、乱序与方向反转 | **Passed** | 闭环单共享接缝节点无重边、逆时针有向面积为正；支持任意非连续 ID、乱序保留/规范化、ST170 随机置换重编号等价性、整环反转及单条带反向警告 |
| 直段与圆角独立网格加密 | **Passed** | 四类预设均验证直段与圆角独立加密；ST170 角区细分数 2→4→8→16→32 呈 $O(1/n_c^2)$ 单调收敛（误差比 3.8–4.2） |
| 通用手工节点与单元输入 | **Passed** | `CustomSectionDefinition` 通过同一 `BuildMesh` 入口，支持开口、单闭环、分支（I 型）、多室（双室箱）及自定义自由度标志，与冻结 `DofMap` 兼容 |
| 非法几何与拓扑缺陷拒绝 | **Passed** | 拒绝无效内外/中线半径、平直段非正、缺圆角细分、超限壁厚、卷边干涉、零长条带、未焊接重合接缝、断环、重边、孤立节点、非连通、交叉/T 接、共线折返重叠、拓扑错配及取消令牌 |
| 范围与白名单约束 | **Passed** | 严格限定在 `src/Animusphere.Cufsm/Geometry`、`tests/Animusphere.Cufsm.Tests/D`、`docs/tasks/D`；未修改公共契约与项目文件，未开发自定义编辑器 |
| 本机 Windows x64 构建、测试与桌面自检 | **Passed** | `.NET SDK 10.0.115` 锁定还原通过；Release 构建 0 警告 0 错误；xUnit 62/62 通过（含 D 27/27、B 35/35）；桌面 `--smoke-test` 退出码 `0` |
| Linux x64 / macOS ARM64 跨平台验证 | **Blocked** | 本机仅 Windows x64，且本任务不推送远程 CI；跨平台核心与 CI 复验待推送并触发三平台工作流后补齐 |
| ST170 真实工程图纸核对（E1） | **Blocked** | 当前采用外包 170×170、外 R40、等厚、同心、忽略焊缝的标准化算法假设；正式工程验收待 E1 图纸到位后确认 |

---

## 2. 分阶段本地提交与白名单核查

基于 `cd8294a` 在本地 `codex/d` 分支的分阶段提交：

1. `26d8acf` — `feat(d): implement four preset midline generators, custom mesh builder, validator and transforms`
   - `src/Animusphere.Cufsm/Geometry/GeometryDiagnosticCodes.cs`
   - `src/Animusphere.Cufsm/Geometry/SectionMeshGrouping.cs`
   - `src/Animusphere.Cufsm/Geometry/SectionGeometryValidator.cs`
   - `src/Animusphere.Cufsm/Geometry/PresetSectionMeshGenerator.cs`
   - `src/Animusphere.Cufsm/Geometry/SectionMeshBuilder.cs`
   - `src/Animusphere.Cufsm/Geometry/SectionMeshTransforms.cs`
2. `a29694e` — `test(d): add preset, ST170 41-thickness, custom mesh, transform and invalid geometry tests`
   - `tests/Animusphere.Cufsm.Tests/D/PresetSectionGeometryTests.cs`
   - `tests/Animusphere.Cufsm.Tests/D/CustomMeshAndTransformTests.cs`
   - `tests/Animusphere.Cufsm.Tests/D/InvalidGeometryAndValidationTests.cs`
3. 文档提交（本次）— `docs(d): add geometry method card and task D acceptance report`
   - `docs/tasks/D/method-card.md`
   - `docs/tasks/D/acceptance.md`

全部改动严格位于 `docs/agents/D.md` 白名单内；未触碰 `Contracts`、`Engineering`、`Desktop`、项目文件、`packages.lock.json` 或 CI 配置。

---

## 3. 本机实测命令与结果

- **运行环境**：`Microsoft Windows 10.0.26300`，架构 `X64`，`.NET SDK 10.0.115`（运行时 `.NET 10.0.15`，VSTest `18.0.2`，xUnit Adapter `v4.0.2`）

| 命令 | 退出码 | 结果摘要 |
|---|---|---|
| `dotnet --version` | `0` | `10.0.115` |
| `dotnet restore Animusphere.slnx --locked-mode` | `0` | 全部三项目包锁校验通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 个警告，0 个错误` |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal` | `0` | `测试总数: 62，通过数: 62，失败数: 0，跳过数: 0`（含 `ArchitectureDependencyTests` 公开 API 隔离复验通过） |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| `dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode` & `dotnet build ... -c Release --no-restore` | `0` | 无界面测试子集 `0 个警告，0 个错误` |
| `dotnet test ... --filter "FullyQualifiedName~Animusphere.Cufsm.Tests.D"` | `0` | 任务 D 专项测试 `27/27` 全部通过（62 ms） |

---

## 4. 未执行项、阻塞项与后续依赖

1. **Blocked — 跨平台验证（`linux-x64` / `osx-arm64`）**：本机无 Linux / macOS 实机，且按指令未推送分支到远程 CI；待集成人授权推送后由 `.github/workflows/ci.yml` 补齐三平台证据。
2. **Blocked — ST170 工程图纸核对（E1）**：外包尺寸、圆角壁厚分布与焊缝忽略假设仅覆盖算法验证范围，工程放行前须由 E1 复核实际图纸。
3. **NotRun — 非任务 D 范围项**：
   - MATLAB 官方与派生算例对标、截面属性/参考应力回算、弹性屈曲特征值网格收敛（待任务 C/E/F/G/J/K/N）。
   - 桌面端预设截面参数编辑界面（任务 H，任务 D 明确不开发编辑器）。
4. **后续依赖交接**：
   - 任务 E（属性与应力）、任务 F（纵向函数与采样）、任务 J（单元组装）、任务 K（FSM 编排）、任务 L（模态分类 `CornerStripIds` / `SectionMeshGrouping`）和任务 H（桌面预设输入）均已可直接消费 `SectionMeshBuilder.BuildMesh` 与 `SectionGeometryValidator` 输出。
