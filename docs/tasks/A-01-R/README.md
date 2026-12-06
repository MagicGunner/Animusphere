# A-01-R · 受控主轴应力与双系回算内部试验交付记录

2026-12-06，分支 `codex/a-01-r`，工作树 `D:/00-Code/Animusphere-a-01-r`。开工基点为总控书面签发的本地固定标签 `alpha2-b-l` = `0a8afda22e00dc294ea249cb67e44fcadeb69ae7`（B2 双轴契约伴随记录集成基点）。开工前核对 `git worktree list`、分支、完整 `HEAD` 及 `git status` 均完全一致且干净。

本次仅在 `Animusphere.Cufsm.Loading` 内部实现受控主轴应力试验入口、角度强类型变换与两系独立积分回算，**未改动任何公开锁、共享契约、项目文件、包锁、CI、冻结基准或上游参考**。`CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus` 保持 `UnverifiedPendingA01`，公开 `ReferenceStressBuilder.BuildReferenceStress` 与 `AnalysisInput` 继续拒绝 `MomentAxisConvention.PrincipalAxes`。

## 1. 变更文件清单（白名单内）

| 目录 | 文件 | 变更性质与职责 |
|---|---|---|
| `src/Animusphere.Cufsm/Loading/` | [LoadingDiagnosticCodes.cs](../../../src/Animusphere.Cufsm/Loading/LoadingDiagnosticCodes.cs) | 修改：新增诊断码 `LOAD_PRINCIPAL_AXIS_NON_UNIQUE`、`LOAD_INVALID_SECTION_PROPERTIES` 及内部试验方法/一致性容差常量。 |
| `src/Animusphere.Cufsm/Loading/` | [MomentAxisTransformer.cs](../../../src/Animusphere.Cufsm/Loading/MomentAxisTransformer.cs) | 新增（`internal`）：仅接受强类型 `AngleRad` 的正交坐标与弯矩变换（`R(θ)` 与 `R(θ)^T`），绝不接受裸 `double` 角度、绝不除以 `cos θ`。 |
| `src/Animusphere.Cufsm/Loading/` | [PrincipalAxisReferenceStressBuilder.cs](../../../src/Animusphere.Cufsm/Loading/PrincipalAxisReferenceStressBuilder.cs) | 新增（`internal`）：返回 `OperationResult<PrincipalAxisResultants>` 的受控试验入口；校验非空匹配哈希来源、同网格惯性张量与主轴角一致性、退化判据 `det ≤ 1e-12 × max(I1², 1e-30)`、非有限/非正惯性及等惯性非唯一主轴拒绝；独立执行两系五项中线积分回算。 |
| `tests/Animusphere.Cufsm.Tests/E/` | [A01RPrincipalAxisClosureTests.cs](../../../tests/Animusphere.Cufsm.Tests/E/A01RPrincipalAxisClosureTests.cs) | 新增（阶段 1 积分闭环）：覆盖 A01 全部 6 截面 × 12 工况、尺度化闭环残差 ≤ 1e-11、零量绝对容差、5 点 Gauss–Legendre 独立交叉核对、旋转回算交叉核对、主轴与形心等价、保留 `Ixz`（含伪造 `Ixz=0` 拒绝）及 `AngleRad` 单位/篡改拒绝。 |
| `tests/Animusphere.Cufsm.Tests/E/` | [A01RPrincipalAxisDegeneracyAndRotationTests.cs](../../../tests/Animusphere.Cufsm.Tests/E/A01RPrincipalAxisDegeneracyAndRotationTests.cs) | 新增（阶段 2 退化/旋转/护栏）：覆盖 +37° 刚体旋转不变性与几何轴协变性、+30° 闭口矩形管、+90° 零余弦边界（宽扁方管）、方管及 ±1e-12 mm 扰动与 ST170 全 41 厚度等惯性拒绝、共线/近共线与伪造属性拒绝、双空哈希来源拒绝、取消及公开 A-01 锁守护。 |
| `docs/tasks/A-01-R/` | [README.md](README.md) | 新增：本任务交付、数值证据、命令日志与阻塞记录。 |

已保留既有 `ReferenceStressBuilder.cs` 原样不动，确保已验收形心几何轴加载路径及公开 `LOAD_PRINCIPAL_AXIS_LOCKED_A01` 锁零回归风险。

## 2. 数学约定与预声明容差

依据 [A01 验证报告 §1、§4](../A01/verification-report.md) 与 [B2 双轴契约](../B2/loading.md)：

- **单位与符号**：长度 mm、面积 mm²、惯性矩 mm⁴、角度 rad（强类型 `AngleRad`，范围 `(-π/2, π/2]`）、力 N、弯矩 N·mm、应力 MPa（压为正）。
- **变换矩阵**：`R(θ) = [[cos θ, sin θ], [-sin θ, cos θ]]`，`[x₁, z₂]ᵀ = R(θ)[x - x_c, z - z_c]ᵀ`，`[M₁₁, M₂₂]ᵀ = R(θ)[M_x, M_z]ᵀ`，`[M_x, M_z]ᵀ = R(θ)ᵀ[M₁₁, M₂₂]ᵀ`。
- **主轴应力**：`σ(x₁, z₂) = N/A + M₁₁ z₂ / I₁ - M₂₂ x₁ / I₂`（`+M₁₁` 压 `+z₂`，`+M₂₂` 拉 `+x₁`）；几何轴默认保留 `I_xz`（非约束弯曲）。
- **两系独立积分回算**：由同一节点应力分别直接沿中线条带精确积分 `N = ∫σ dA`、`M_x = ∫σ(z-z_c) dA`、`M_z = -∫σ(x-x_c) dA`、`M₁₁ = ∫σ z₂ dA`、`M₂₂ = -∫σ x₁ dA`；绝不用参考量生成回算值，亦不通过旋转 `M_x/M_z` 回算值替代 `M₁₁/M₂₂` 直接积分。`R(θ)[M_x,back, M_z,back]ᵀ` 仅用于测试交叉核对。
- **预先单列的验收容差**：
  - 非零内力尺度化闭环残差：`|Q_back - Q_ref| / |Q_ref| ≤ 1e-11`（且弯矩同时满足 `|M_i,back - M_i,ref| / ||M|| ≤ 1e-11`）。
  - 零轴力绝对容差（`N_ref = 0`）：`|N_back - N_ref| ≤ 1e-8 N`。
  - 零弯矩分量绝对容差（`||M|| = 0` 或 `|M_i,ref| ≤ 1e-12 · ||M||`）：`|M_i,back - M_i,ref| ≤ 1e-6 N·mm`。
  - 主轴与形心等价加载逐节点应力差：`≤ 1e-11 MPa`。
  - 独立 5 点 Gauss–Legendre 积分与旋转回算交叉核对相对差：`≤ 1e-12`。
  - 退化判据：`I_xx I_zz - I_xz² ≤ 1e-12 · max(I₁², 1e-30)`（同时拒绝非有限、非正惯性与乱序 `I₁ < I₂`）。
  - 等惯性/非唯一主轴判据：沿用 `SectionPropertiesResult.TryGetPrincipalAxisAngle`（相对差 `(I₁ - I₂) / I_avg ≤ 1e-10`），返回 `LOAD_PRINCIPAL_AXIS_NON_UNIQUE` 与改用 `CentroidalGeometricAxes` 提示，不自动回退。

## 3. 验收证据摘要

### 3.1 阶段 1 · A01 6 截面 × 12 工况积分闭环实测结果

由 `dotnet test ... --filter 'FullyQualifiedName~Animusphere.Cufsm.Tests.E.' --logger 'console;verbosity=detailed'` 实测输出复现（全部 6 截面 × 12 工况 + 5 点 Gauss–Legendre + 旋转交叉核对 + A01 MATLAB `helpersStress` 对标均通过）：

| 截面 | 实测 `θ` (°) | 最大尺度化闭环残差 (≤1e-11) | 零轴力最大残差 (≤1e-8 N) | 零弯矩最大残差 (≤1e-6 N·mm) | 主轴/形心等价最大应力差 (≤1e-11 MPa) | 与 A01 MATLAB `helpersStress` 最大差 (MPa) | 状态 |
|---|---:|---:|---:|---:|---:|---:|---|
| `AsymmetricC_200x90x50x2` | `-9.034707` | `9.27e-16` | `3.18e-12 N` | `1.22e-09 N·mm` | `1.42e-14 MPa` | `2.84e-14 MPa` | 通过 |
| `AsymmetricZ_200x80x60x2` | `-19.172976` | `3.72e-15` | `2.27e-12 N` | `1.16e-09 N·mm` | `5.68e-14 MPa` | `4.26e-14 MPa` | 通过 |
| `ShallowAsymmetricZ_80x160x100x2` | `+68.007121` | `1.62e-13` | `1.41e-11 N` | `1.78e-09 N·mm` | `4.26e-14 MPa` | `3.55e-14 MPa` | 通过 |
| `ClosedSquareTube_166x166x4` | 不可用（等惯性） | 主轴拒绝；几何轴闭环通过 | 几何轴满足 | 几何轴满足 | N/A（主轴禁用） | 几何轴匹配 | 主轴按规拒绝 (`LOAD_PRINCIPAL_AXIS_NON_UNIQUE`)；形心几何轴通过 |
| `ClosedRectTube_200x100x4_Rot30deg` | `+30.000000` | `8.15e-16` | `1.82e-12 N` | `1.46e-10 N·mm` | `7.11e-15 MPa` | `7.11e-15 MPa` | 通过 |
| `AsymmetricC_200x90x50x2_Rot37deg` | `+27.965293` | `1.51e-15` | `2.27e-12 N` | `8.73e-10 N·mm` | `5.68e-14 MPa` | `2.84e-14 MPa` | 通过 |

说明：针对 A01 12 工况中的 3 个异常/缺陷对照工况（`geom_Mxx_restrained`、`geom_Mzz_restrained`、`prin_M11_rawRadBug`）：
- `Ixz` 保持默认非约束；伪造 `Ixz = 0` 的预计算属性被 `LOAD_MESH_PROPERTIES_MISMATCH` 拒绝，同时核对 MATLAB 受约束寄生弯矩与闭式解 `-M_xx I_xz/I_xx`、`-M_zz I_xz/I_zz` 一致（相对差 ≤ 1e-11）。
- 角度强类型 `AngleRad` 与 `TryGetPrincipalAxisAngle` 拒绝 `"deg"` 单位、越界值及伪造的 `rad-as-deg` 预计算属性（返回 `LOAD_MESH_PROPERTIES_MISMATCH`）。
- 兼容线协议核验：`ReferenceStressResult` JSON 序列化仍保持精确 13 字段，无新增持久化字段。

### 3.2 阶段 2 · 退化、非唯一、旋转、来源与公开锁核验

| 验证项 | 覆盖对象 | 结果 |
|---|---|---|
| +37° 刚体旋转不变性与几何轴协变性 | `AsymmetricC` vs `AsymmetricC_Rot37deg`（纯 `M11`/`M22`、双向、压弯及旋转几何轴）；+30° 闭口矩形管；`AsymmetricZ` 条带反转与跨步重编号 | 通过（角移误差 < 1e-12°，节点应力差 ≤ 1e-11 MPa） |
| +90° 零余弦边界（禁除以 `cos θ`） | 宽扁闭口箱 `200×100×4`（`Ixx < Izz, Ixz = 0, θ = +π/2`），验证 `M11↔Mz`、`M22↔-Mx` 及组合等价 | 通过（无奇异性，双系闭环与等价 ≤ 1e-11） |
| 等惯性 / 非唯一主轴拒绝 | 方管原几何及 `±1e-12 mm` 单向扰动、方管伪造 `Angle=0` 属性、ST170 全部 41 档壁厚（2.0–6.0 mm） | 全部返回 `Failed` + `LOAD_PRINCIPAL_AXIS_NON_UNIQUE`（含改用 `CentroidalGeometricAxes` 提示，无结果、无自动重试）；既有几何轴全部保持通过 |
| 退化与非法/伪造属性拒绝 | 0° 与 45° 共线平板、30° 近共线薄带（`det/I1² ≤ 1e-12`）、非有限/非正 `Area/Centroid/Ixx/Izz/Ixz/I1/I2`、篡改面积/形心/惯性/反号角度 | 分别按规返回 `LOAD_DEGENERATE_BENDING_INERTIA`、`LOAD_INVALID_SECTION_PROPERTIES`、`LOAD_MESH_PROPERTIES_MISMATCH`；既有几何轴纯轴压平板仍通过 |
| 来源与双空哈希拒绝 | 同 ID 双 `null` 哈希经预计算重载拒绝 (`LOAD_MESH_PROPERTIES_MISMATCH`)；同网格单次受控重载通过；`NodalLongitudinalStress` 返回 `LOAD_UNSUPPORTED_INPUT_KIND`；取消令牌返回 `Cancelled` | 通过 |
| 公开 A-01 锁与可见性守护 | 6 截面公开 `ReferenceStressBuilder.BuildReferenceStress` 均返回 `LOAD_PRINCIPAL_AXIS_LOCKED_A01`；`AnalysisInput` 抛 `NotSupportedException`；反射验证 `PrincipalAxisReferenceStressBuilder` 与 `MomentAxisTransformer` 均非 `public` | 通过（公开锁完整保留） |

## 4. 平台、命令日志与失败保留

- **执行平台**：`Microsoft Windows NT 10.0.26300.0` (`X64`)
- **工具版本**：.NET SDK `10.0.115`（受仓库 `global.json` 锁定）、.NET Runtime `10.0.15`、VSTest `18.0.2 (x64)`、Git `2.51.2.windows.1`、PowerShell `7.6.10`

| 阶段 / 命令（均在 `D:/00-Code/Animusphere-a-01-r` 根执行，除标注项） | 退出码 | 结果与失败/差异保留 |
|---|---:|---|
| 沙箱内 `git -C D:/00-Code/Animusphere-a-01-r worktree list ...`（首试） | 1 | 沙箱跨目录 `Permission denied`；随后按规在工作树目录外提权重试退出 0，确认 `codex/a-01-r`、`0a8afda22e00dc294ea249cb67e44fcadeb69ae7` 且干净。 |
| `git -C D:/00-Code/Animusphere-a-01-r log -n 8 ...; git rev-parse --verify alpha2-b-l^{commit}` | 1 | `git log` 与 `show --stat HEAD` 成功确认 `alpha2-b-l` 标签；PowerShell 未给 `alpha2-b-l^{commit}` 加引号导致 `{commit}` 解析为 ScriptBlock。 |
| 基线 `dotnet restore / build / test`（未 `Set-Location`，沿用宿主默认 SDK `11.0.100`） | 0 | 基线 282/282 通过；发现未切入仓库根时未读取 `global.json`，后续所有命令统一先 `Set-Location D:/00-Code/Animusphere-a-01-r` 使用锁定 SDK `10.0.115`。 |
| 阶段 1 首跑 `A01RPrincipalAxisClosureTests`（SDK `10.0.115`） | 1 | 构建 0 警告 0 错误，测试 1/2 通过、1/2 失败：`AsymmetricC_200x90x50x2/axial_N_geom Gauss5 Mx mismatch`。原因：测试辅助函数 `AssertGauss5DualFrameCrossCheck` 对纯轴压零弯矩用例仅以 `max(1.0, ||M||)` 作尺度，忽略了 `σ_max · A · r_max ≈ 1e7 N·mm` 的被积项量级（实际差 `~2e-9 N·mm`，为双精度截断）；修正为物理被积项尺度后重跑 2/2 通过（不降低任何闭环验收标准）。 |
| 阶段 2 `A01RPrincipalAxisDegeneracyAndRotationTests`（SDK `10.0.115`） | 0 | 构建 0 警告 0 错误，5/5 通过。 |
| 补充 `ITestOutputHelper` 日志后首跑（缺 `using Xunit.Abstractions;`） | 0（子命令失败未中断） | `dotnet build` 报 `CS0246`（2 错误）且未设 `$PSNativeCommandUseErrorActionPreference=$true`；补齐 `using Xunit.Abstractions;` 并启用严格错误中断后全量重跑。 |
| `dotnet restore Animusphere.slnx --locked-mode` | 0 | 三项目锁文件无变更。 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | 0 | 0 警告、0 错误。 |
| `dotnet test Animusphere.slnx -c Release --no-build` | 0 | 289/289 通过、0 失败、0 跳过（较基线 282 新增 7 项 A-01-R 测试）。 |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~Animusphere.Cufsm.Tests.B.'` | 0 | 41/41 通过（含 `DualAxisContractTests`、`ArchitectureDependencyTests`、`IntegrationGuardTests`）。 |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~Animusphere.Cufsm.Tests.E.' --logger 'console;verbosity=detailed'` | 0 | 24/24 通过，完整输出 §3.1 实测残差表。 |

## 5. 未执行项（NotRun）、阻塞（Blocked）与后续依赖

- **桌面 UI / 界面实跑与截图（`NotRun`）**：A-01-R 为纯核心 `Loading` 内部试验任务，未接线桌面 UI、无界面改动，白名单不包含 `src/Animusphere.Desktop/`。
- **跨平台实机验证（`Blocked`）**：macOS ARM64 与 Linux x64 实机验证在当前 Windows x64 环境不可执行，记 `Blocked`。
- **公开主轴解锁、契约切换与独立验收（`NotRun` / 阻塞于下游审查）**：
  - 公开 `ReferenceStressBuilder.BuildReferenceStress`、`AnalysisInput` 与 `CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus` 均保持锁定（`UnverifiedPendingA01`）。
  - 须待 B 与独立复核（N2 / 工程签署）审查本分支提交与证据后，方可在后续任务中决定是否开放公开入口或调整契约锁。
- **工作流约束核对**：本任务仅在 `D:/00-Code/Animusphere-a-01-r` 的 `codex/a-01-r` 做本地提交，未合并、未推送、未移动任何标签、未触碰其他工作树或只读目录、未启动任何后续任务。
