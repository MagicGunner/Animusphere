# Animusphere · 任务 F（纵向展开与未放大三维模态采样）验收报告

- **交付日期**：2026-12-05
- **执行工作树**：`D:\00-Code\Animusphere-f`（复用现有工作树，未重建）
- **执行分支**：`codex/f`（仅本地阶段提交，未推送、未合并、未启动其他任务）
- **基点提交**：`cd8294a`（`docs: record independent P0 review, platform gates and next task briefs`）
- **方法版本**：`1.0.0`（详见 [方法卡](method-card.md)）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）

---

## 1. 验收状态总览

| 验收维度 | 状态 | 实测证据或阻塞说明 |
|---|---|---|
| 三种端部纵向基函数（S-S、C-C、S-C）及导数 | **Passed** | 端点值、斜率、二阶导数及 $G_m(\xi)$ 全部通过 4 阶中心有限差分独立核验，S-S $m=1$ 跨中 $G_1=0$ 且两端异号，S-C 确认 $\xi=0$ 简支、$\xi=1$ 固端 |
| 五项纵向积分（$I_1 \dots I_5$）与独立数值积分 | **Passed** | 独立 16 点复合 Gauss-Legendre 数值积分（32 子区间）遍历 S-S/C-C/S-C 全部 $(m,n) \in \{1..7\}^2$ 两种项序，相对 Cauchy-Schwarz 包络误差均 $\le 10^{-12}$；验证 $I_2=I_3=-I_5$、转置对称、量纲缩放与高项号 $m=500$ 无溢出 |
| 项间耦合与稀疏项号槽位索引 | **Passed** | 稀疏项集 `[1, 3, 6, 7, 9]` 验证 S-S 仅对角、C-C 对角（$m=1$ 为 $3a/8$、$m\ge 2$ 为 $a/4$）及差 $\pm 2$ 耦合、S-C 对角及差 $\pm 1$ 耦合，其余严格为零，且按槽位下标而非项号直接索引 |
| 半波长与构件实长严格区分 | **Passed** | `LongitudinalExpansionSpec` 与 `ModeShapeSampler` 拒绝非 S-S 或非 `[1]` 的 `HalfWavelength` 请求；同长度 S-S $m=[1]$ 时两入口积分与采样完全等价 |
| 全自由度插值与未放大三分量模态采样 | **Passed** | 覆盖纯 $V$、单节点纯 $R$（证实沿 $+x$ 条带正 $R$ 对应 $+z$ 正斜率而非绕 $+y$ 右手转角）、倾斜与反向条带物理不变性、闭环接缝连续性、稀疏多项叠加与上游 `dispshp2.m` 公式逐项比对、未放大线性、S-C 反向显示映射（坐标+$dY$+绕序同步变换）与取消令牌 |
| 架构隔离与白名单合规 | **Passed** | `ArchitectureDependencyTests` 全部通过（核心无禁用依赖、公共 API 无第三方类型泄漏）；`git diff --name-only cd8294a..HEAD` 严格位于 `docs/agents/F.md` 白名单四目录内 |
| 本机 Windows x64 构建、测试与桌面自检 | **Passed** | `.NET SDK 10.0.115`、`dotnet restore --locked-mode`、`Release` 构建 0 警告 0 错误、`xUnit` 74/74 通过（原 B 35 项 + 新增 F 39 项）、无界面测试子集构建通过、`Animusphere.Desktop --smoke-test` 退出码 `0` |
| **MATLAB 官方基准正式对标** | **Blocked / NotRun** | **依赖任务 C 的冻结 MATLAB 基准数据尚未到位；C 基准到位前，明确保持 `Blocked / NotRun`，未标记为通过** |
| **Linux x64 / macOS ARM64 跨平台复测** | **Blocked / NotRun** | 本轮仅允许本地提交、禁止推送触发远端 CI，本机为 Windows x64，缺 Linux/macOS 实机执行记录 |

---

## 2. 分阶段本地提交记录（基点 `cd8294a` 之上）

1. `e605387` — `feat(f): implement S-S, C-C and S-C longitudinal basis functions and five-term integrals`
   - `src/Animusphere.Cufsm/Longitudinal/LongitudinalExpansionSpec.cs`
   - `src/Animusphere.Cufsm/Longitudinal/LongitudinalBasisFunctions.cs`
   - `src/Animusphere.Cufsm/Longitudinal/LongitudinalIntegralCalculator.cs`
2. `1ce7590` — `feat(f): implement full-DOF transverse interpolation and unscaled 3D mode shape sampling`
   - `src/Animusphere.Cufsm/Reconstruction/StripLocalFrame.cs`
   - `src/Animusphere.Cufsm/Reconstruction/SampledStripPoint.cs`
   - `src/Animusphere.Cufsm/Reconstruction/ModeShapeSampler.cs`
3. `4780a8e` — `test(f): add independent Gauss-Legendre quadrature, boundary and 3D mode sampling tests`
   - `tests/Animusphere.Cufsm.Tests/F/LongitudinalBasisFunctionsTests.cs`
   - `tests/Animusphere.Cufsm.Tests/F/LongitudinalIntegralsTests.cs`
   - `tests/Animusphere.Cufsm.Tests/F/ModeShapeSamplerTests.cs`
4. 本文档提交 — `docs(f): add task F method card and acceptance report`
   - `docs/tasks/F/method-card.md`
   - `docs/tasks/F/acceptance.md`

---

## 3. 本机实测命令与结果（Windows x64）

- **环境**：Windows x64、`.NET SDK 10.0.115`（运行时 `.NET 10.0.15`）、`VSTest 18.0.2 (x64)`、`xUnit VSTest Adapter v4.0.2`

| 命令 | 退出码 | 结果摘要 |
|---|---|---|
| `dotnet --version` | `0` | `10.0.115` |
| `dotnet restore Animusphere.slnx --locked-mode` | `0` | 三项目包锁校验通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 个警告，0 个错误` |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal` | `0` | `测试总数: 74，通过数: 74，失败数: 0，跳过数: 0`（B: 35 项，F: 39 项） |
| `dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode` & `dotnet build tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-restore` | `0` | 无界面核心与测试子集构建 `0 个警告，0 个错误` |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| `git diff --name-only cd8294a..HEAD` & `git diff --check cd8294a..HEAD` | `0` | 11 个新增文件全部严格落在白名单 4 个目录内，无空白格式错误 |

---

## 4. 新增测试覆盖明细（`tests/Animusphere.Cufsm.Tests/F`，共 39 条用例）

1. **`LongitudinalBasisFunctionsTests`（20 条用例）**：
   - S-S、C-C、S-C 在多组项号与构件长度下的端点位移、一阶/二阶导数与 $G_m$ 边界条件检验；
   - S-S $m=1$ 跨中 $G_1(0.5)=0$、四分点与两端异号检验；
   - S-C 固端方向检验（$\xi=0$ 简支自由斜率与零曲率、$\xi=1$ 固端零位移零斜率零 $G_m$）；
   - 独立 4 阶中心有限差分核查三种边界 $Y_m'(y)$、$Y_m''(y)$ 与 $G_m(\xi)$；
   - 物理坐标 $y$ 求值与越界拒绝；
   - `LongitudinalExpansionSpec` 半波长/实长严格分离与 `CanonicalizeLikeUpstreamMsort` 清理/拒负测试。
2. **`LongitudinalIntegralsTests`（6 条用例）**：
   - 独立 16 点复合 Gauss-Legendre 数值积分遍历三种边界 $(m,n) \in \{1..7\}^2$ 全部 49 对组合与 5 项积分，同时核验 $I_2=I_3=-I_5$ 与 $(m,n)/(n,m)$ 转置对称；
   - 稀疏项集 `[1, 3, 6, 7, 9]` 检验槽位索引、C-C 首项 $3a/8$ 与差 $\pm 2$ 耦合、S-C 差 $\pm 1$ 耦合、S-S 纯对角及未耦合零项；
   - 半波长与实长在 S-S $m=[1]$ 下的积分等价性；
   - 长度量纲缩放律（$a, a^{-1}, a^{-3}$）与高项号 $m=500$ 防整型溢出检验。
3. **`ModeShapeSamplerTests`（13 条用例）**：
   - 三种边界下纯 $V$（含斜条带、端点、四分点、跨中与非对称点 $\xi \in \{0, 0.17, 0.25, 0.5, 0.75, 0.83, 1\}$）；
   - 单节点纯 $R$ 检验（沿 $+x$ 条带正 $R$ 产生 $+z$ 正斜率 $dW/dX = +R$，结合有限差分斜率复核，明确区别于全局 $+y$ 右手转角）；
   - 倾斜与反向编号条带在同一物理点输出完全一致的全局三分量位移；
   - 闭环 4 节点 4 条带（含接缝节点）在三种边界、全自由度多项叠加下的节点连续性；
   - 稀疏多项 `[1, 3, 6]` 完整 `SampleMode` 网格：顶点/三角形数、未放大线性缩放、精确解析截面切片、三角形法向与 $+\mathbf{e}_w$ 一致性；
   - 三种边界在倾斜条带非对称内点 $(\xi=0.37, \eta=0.29)$ 与上游 `dispshp2.m` 原始公式直接逐项核对；
   - S-C 反向显示映射 `ReverseLongitudinalDisplay`（坐标 $y \to L-y$、纵向位移 $dY \to -dY$ 与三角形绕序同步变换）；
   - 半波长与实长单向等价、非法半波长组合拒绝与 `CancellationToken` 取消测试。

---

## 5. 阻塞项、未执行项与后续依赖

1. **MATLAB 官方基准对标（Blocked / NotRun）**：
   - 依赖任务 C 导出锁定提交 `ab449cef8d05bb489df591d2e5b4e74571a793f5` 的冻结 `BC_I1_5` 积分表与 `dispshp2` 未放大采样对照数据，并由任务 N 独立复核。在 C 基准到位并完成独立比对前，本报告及系统状态均**不得**将 MATLAB 对标标记为通过。
2. **Linux x64 / macOS ARM64 跨平台复测（Blocked / NotRun）**：
   - 按指令本轮仅做本地提交、未推送远端，需集成人在合入或授权推送后通过三平台 CI 补齐 `linux-x64` 与 `osx-arm64` 验证记录。
3. **跨模块集成与三维渲染（非任务 F 范围，NotRun）**：
   - 单元刚度/几何刚度组装依赖任务 J 消费 `LongitudinalIntegralCalculator`；
   - 完整普通 FSM 求解与振型恢复依赖任务 K；
   - 桌面生产三维渲染与交互依赖任务 M 消费 `ModeShapeSampler.SampleMode` 输出（不使用任务 V 的合成网格作为数值基准）。
4. **公式/符号冲突仲裁状态**：
   - 静态复核与独立数值积分/有限差分验证均未发现 S-S/C-C/S-C 范围内的上游公式或符号冲突，无待 Codex 仲裁的冲突项。
