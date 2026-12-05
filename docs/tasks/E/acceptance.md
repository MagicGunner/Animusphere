# Animusphere · 任务 E（属性与加载）验收报告

- **交付日期**：2026-12-05
- **执行工作树**：`D:\00-Code\Animusphere-e`（唯一工作目录，未触碰其他工作树）
- **执行分支**：`codex/e`（仅本地分阶段提交，未推送、未合并、未启动其他任务）
- **基点提交**：`e90179d04f676d357ffa3c2ba14c904392f8a7ed`（`docs: close P1 review and assign independent solver repair and verification`，已核验含代码检查点 `74ff975`）
- **实际执行模型**：Antigravity · Gemini 4 Neon (High)（按 `docs/NEXT_TASKS.md` 记录实际可用同等级模型，验收标准不变）
- **契约与方法版本**：`ContractSchemaVersion = 1.0.0`（公共契约只读未改），Section & Loading `MethodVersion = 1.0.0`（见 [方法卡](method-card.md)）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）

---

## 1. 验收结论总览

| 验收项 | 状态 | 实测证据或阻塞说明 |
|---|---|---|
| 同网格截面属性对标（官方例、派生纯弯、闭口箱、非对称 Z） | **Passed** | 对齐冻结 MATLAB `cutwp_prop2`：`official_batchcufsm5`（19 节点 18 条带，原始 `in/kip/ksi` 与 SI `mm/N/MPa` 量纲换算）、`derived_closed_box`、`derived_asymmetric_z_a01` 全部非零属性相对误差 $\le 10^{-12}$，近零量绝对误差 $\le 10^{-12}$；另通过独立 3 点 Gauss–Legendre 数值积分核对 |
| 闭口与退化不可用项显式表达 | **Passed** | 单闭环（闭口箱、ST170 全 41 档）按 Bredt–Batho 精确计算 $J$，并将 `Cw`、`Xs`、`Zs` 标为 `ComputedProperty<double>.Unavailable`（`Value = null` 且附原因与 `SEC_CLOSED_WARPING_AND_SHEAR_CENTER_UNAVAILABLE`）；正方形/ST170 等主惯性矩截面将 `PrincipalAxisAngleRad` 标为 `Unavailable` 并附 `SEC_PRINCIPAL_AXIS_NON_UNIQUE`；多室（双室箱）与含环分支将 `J/Cw/Xs/Zs` 全部标为 `Unavailable` |
| 拓扑不变性、变厚度与开口分支树 | **Passed** | 验证单闭环变厚度 + 乱序边 + 单条带反向 + 整环反向 + 步长重编号不变性；开口非对称 Z 验证反向、重编号、刚体平移与刚体旋转不变性；开口分支树（双对称 I 形）验证 Vlasov 解析 $C_w = I_{zz} h^2 / 4$ 与剪心 $(0, 0)$ |
| 参考荷载转节点应力、反号与同网格内力反算 | **Passed** | 对称槽钢与非对称 Z 验证正负 `Mx/Mz/N` 受压侧与精确反号、`Ixz` 保留、逐节点对标 `official_batchcufsm5` / `pure_bending_indefinite` / `closed_box` / `a01_report`（$\le 10^{-11}\text{ MPa}$）；同网格中线精确回算 $(N, M_x, M_z)$ 相对残差 $\le 10^{-12}$ 并通过 3 点 Gauss 数值积分交叉核对；验证 `Ty = sigma * t`（N/mm）、乱序外部 `NodeId` 匹配、缺/错节点报错、零应力警告、纯拉提示及退化截面拒绝对 `NaN` 静默置零 |
| ST170 全 41 档同网格属性与三档标准化压弯 | **Passed** | 覆盖 `thicknessTenthsMm = 20..60`（2.0–6.0 mm）全部 41 档：核查同网格薄壁属性与连续外轮廓解析极限差异及角区加密 $2\to 32$ 单调收敛；全 41 档生成纯弯 `+1 kN·m`、纯轴压 `1 MPa` 及三档标准化压弯（`r = 0.5 [1:2]` 拉压共存、`r = 1.0 [1:1]` 一侧应力为零、`r = 2.0 [2:1]` 全截面受压），逐档验证精确内力回算、条带端力与比例加载线性不变性 |
| 两份 `stresgen` 复核、A-01 契约建议与 `M11/M22` 保持锁定 | **Passed** | 生产入口 `ReferenceStressBuilder` 两个重载均严格拒绝 `MomentAxisConvention.PrincipalAxes`（返回 `LOAD_PRINCIPAL_AXIS_LOCKED_A01`），`CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus` 维持 `UnverifiedPendingA01`；仅在测试试验中完整复现 `helpers/stresgen.m` vs `analysis/stresgen.m` 符号冲突（最大差 `45.571558 MPa`）、`MxxtoM11` 往返闭合、`rad` 误作 `deg` 缺陷与 `unsymm=0` 寄生 `Mz`，并交付 [A-01 契约变更建议](a01-contract-proposal.md) |
| 架构隔离与白名单合规 | **Passed** | `ArchitectureDependencyTests` 通过（核心零禁用引用、公共 API 无第三方类型泄漏）；全部修改严格位于 `src/Animusphere.Cufsm/Section`、`src/Animusphere.Cufsm/Loading`、`tests/Animusphere.Cufsm.Tests/E`、`docs/tasks/E`，未触碰公共契约、冻结基准、上游快照、桌面、项目文件或包锁 |
| 本机 Windows x64 锁定还原、Release 构建、全测与桌面自检 | **Passed** | `.NET SDK 10.0.115` 锁定还原通过；Release 零警告零错误；xUnit 全测 `159/159` 通过（原 143 + 新增 E 16，0 失败 0 跳过）；无界面测试子集构建通过；桌面 `--smoke-test` 退出码 `0` |
| **A-01 主轴弯曲正式解锁** | **Blocked** | 待任务 N 独立复核与工程负责人审定 [a01-contract-proposal.md](a01-contract-proposal.md) 后由集成人/任务 B 更新公共契约，现保持锁定 |
| **E1 真实工程图纸与内力验收** | **Blocked** | ST170 外包 170×170、外 R40、等厚同心及三档标准化压弯仅用于算法验证；真实图纸、壁厚/焊缝细节与实际组合内力待 E1 补齐 |
| **Linux x64 / macOS ARM64 跨平台 CI 复测** | **Blocked** | 本机为 Windows x64，且本任务仅做本地提交、不推送远端 CI；待集成审核并推送后由三平台工作流补齐 |
| **下游端到端对标（J / K / N / 969 组）** | **NotRun** | 单元组装（J）、求解编排（K）与独立比较器端到端验收（N）属后续阶段，非任务 E 范围 |

---

## 2. 分阶段本地提交与白名单核查

基于 `e90179d04f676d357ffa3c2ba14c904392f8a7ed` 在 `codex/e` 上的本地分阶段提交：

1. `cc4f80e` — `feat(e): implement midline section properties calculator and centroidal reference stress loading`
   - `src/Animusphere.Cufsm/Section/SectionDiagnosticCodes.cs`
   - `src/Animusphere.Cufsm/Section/SectionPropertiesCalculator.cs`
   - `src/Animusphere.Cufsm/Loading/LoadingDiagnosticCodes.cs`
   - `src/Animusphere.Cufsm/Loading/StripEndTraction.cs`
   - `src/Animusphere.Cufsm/Loading/ReferenceStressBuilder.cs`
   - `src/Animusphere.Cufsm/Loading/StandardizedLoadingFactory.cs`
2. `7c1dc53` — `test(e): add frozen benchmark, topology invariance, ST170 41-thickness and A-01 tests`
   - `tests/Animusphere.Cufsm.Tests/E/FrozenFixtureBenchmarkTests.cs`
   - `tests/Animusphere.Cufsm.Tests/E/SectionPropertiesInvarianceAndTopologyTests.cs`
   - `tests/Animusphere.Cufsm.Tests/E/ReferenceStressAndStandardizedLoadingTests.cs`
   - `tests/Animusphere.Cufsm.Tests/E/A01PrincipalAxisExperimentTests.cs`
3. 本文档提交 — `docs(e): add method card, A-01 contract proposal and Task E acceptance report`
   - `docs/tasks/E/method-card.md`
   - `docs/tasks/E/a01-contract-proposal.md`
   - `docs/tasks/E/acceptance.md`

---

## 3. 本机实测命令与结果

- **运行环境**：`Microsoft Windows NT 10.0.26300.0`，架构 `X64`，工作目录内锁定 `.NET SDK 10.0.115`（运行时 `.NET 10.0.15`，`VSTest 18.0.2 (x64)`，`xUnit.net VSTest Adapter v4.0.2`；主机全局默认 SDK 为 `11.0.100`，`global.json` 锁定生效）

| 命令 | 退出码 | 结果摘要 |
|---|---|---|
| `git rev-parse HEAD`（开工核对） | `0` | `e90179d04f676d357ffa3c2ba14c904392f8a7ed` |
| `git merge-base --is-ancestor 74ff975 e90179d04f676d357ffa3c2ba14c904392f8a7ed` | `0` | 基点确认包含代码检查点 `74ff975` |
| `dotnet --version`（于 `D:\00-Code\Animusphere-e`） | `0` | `10.0.115` |
| `dotnet restore Animusphere.slnx --locked-mode` | `0` | 三项目包锁校验通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | `0` | `0 个警告，0 个错误` |
| `dotnet test Animusphere.slnx -c Release --no-build --verbosity minimal` | `0` | `失败: 0，通过: 159，已跳过: 0，总计: 159`（452 ms；含 `ArchitectureDependencyTests`、`ContractInvariantTests`、`IntegrationGuardTests`、`BenchmarkFixturesTests`、`IntegrationP1` 等全部回归通过） |
| `dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~Animusphere.Cufsm.Tests.E" --verbosity normal` | `0` | 任务 E 专项测试 `16/16` 全部通过（0.66 s） |
| `dotnet restore tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj --locked-mode` & `dotnet build ... -c Release --no-restore` | `0` | 无界面测试子集 `0 个警告，0 个错误` |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | `0` | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |

---

## 4. 关键专项对标与测试覆盖明细（`tests/Animusphere.Cufsm.Tests/E`，16 条用例）

1. **`FrozenFixtureBenchmarkTests`（4 条）**：
   - `official_batchcufsm5`：核对原始 `(in, kip, ksi)` 与 SI `(mm, N, MPa)` 两套单位下的 `A, xcg, zcg, Ixx, Izz, Ixz, thetaRad, I11, I22, J, Xs, Zs, Cw` 及 `P = 105 kip → 50 ksi` 均匀压应力与 `nodeAfterDoublerBeforeStresgen` 初始应力回算，同时验证 `MaterialDefinition.CreateUpstreamPreserved`（`Ex = 29500, G = 11346.15`）与 `MaterialDefinition.CreateDefaultSteel`（`E = 210000`）隔离。
   - `derived_pure_bending_indefinite`：核对 `MxxApplied = 328.2407407407407 kip·in` 逐节点应力与回算，以及 SI 换算一致性。
   - `derived_closed_box`：核对 `A = 2656 mm²`、`Ixx = Izz = 1.2198122666666666e7 mm⁴`、`J = 1.8297184e7 mm⁴`，验证 `Cw/Xs/Zs/PrincipalAxisAngleRad` 均显式不可用，核对 `1 MPa` 轴压与 `+1 kN·m` 纯弯（`±6.8043257366816672 MPa`）及回算。
   - `derived_asymmetric_z_a01`：核对全部 13 项截面属性（含 `Ixz = +1.538714e6 mm⁴`、`theta = -0.33463156 rad`、`Xs/Zs/Cw`）及非约束形心 `Mxx = +1e6`、`Mzz = +1e6` 全部 11 节点应力与极值节点位置。
2. **`SectionPropertiesInvarianceAndTopologyTests`（6 条）**：
   - 变厚度单闭环（乱序 + 单条带反向 + 任意非连续 ID）Bredt $J$ 解析与 3 点 Gauss 复核；
   - ST170 单闭环整环反向（CCW→CW）+ 步长重编号不变性；
   - 双对称 I 形开口分支树 Vlasov 解析 $C_w$ 与剪心复核；
   - 双室多闭环与含环分支拓扑显式标 `J/Cw/Xs/Zs` 不可用；
   - 非对称开口 Z 的反向、步长重编号、刚体平移与 $+37^\circ$ 刚体旋转不变性；
   - $45^\circ$ 倾斜共线退化截面、非连通网格失败与 `CancellationToken` 取消。
3. **`ReferenceStressAndStandardizedLoadingTests`（4 条）**：
   - 对称槽钢与非对称 Z 的正负 `Mx/Mz/N` 受压侧、精确反号、比例加载缩放与 3 点 Gauss 回算复核；
   - ST170 全 41 档壁厚（2.0–6.0 mm）同网格属性、连续外轮廓面积上限、纯弯、纯轴压、三档标准化压弯（`r = 0.5 / 1.0 / 2.0` 三种应力状态）、条带端力 `Ty = sigma * t` 与 2.5 倍比例放大不变性；
   - ST170 角区细分数 $2 \to 4 \to 8 \to 16 \to 32$ 面积单调收敛及薄壁中线 $I_{xx}$ 与连续外减内实体 $I$ 差异核查；
   - 乱序 `NodeId` 逐节点应力输入、缺/错节点报错、零应力警告、纯拉提示、退化平直板纯轴压通过而纯弯拒绝（不将 `NaN` 静默置零）、预计算属性不匹配拒绝与非法应力比拒绝。
4. **`A01PrincipalAxisExperimentTests`（2 条）**：
   - 生产锁核查：确认 `PrincipalAxisMomentStatus == UnverifiedPendingA01`、`ReferenceStressBuilder` 两重载均返回 `LOAD_PRINCIPAL_AXIS_LOCKED_A01`、`AnalysisInput` 继续抛 `NotSupportedException`；
   - 仅限测试的 A-01 对照试验：完整复现 `a01_report.json` 全部场景，量化证实 `helpers/stresgen.m` 自洽、`analysis/stresgen.m` 反号破平衡、`rad` 误当 `deg` 产生 `-5.36%` 偏差与伪 `M22`、`unsymm=0` 诱发寄生 `Mz`。

---

## 5. 阻塞项、未执行项与后续依赖交接

1. **Blocked — A-01 工程审定**：主轴弯曲（`M11/M22`）保持锁定，等待任务 N 独立复核与工程负责人审定 [a01-contract-proposal.md](a01-contract-proposal.md) 后由任务 B 实施契约更新。
2. **Blocked — E1 真实工程验收**：ST170 图纸确认、成型角区/焊缝细节及真实组合内力待补，禁止将标准化压弯视为工程设计验收。
3. **Blocked — 跨平台 CI（Linux x64 / macOS ARM64）**：仅做本地提交未推送远端，待集成人审定推送后经 `.github/workflows/ci.yml` 补齐三平台证据。
4. **后续依赖交接**：
   - **任务 J（单元与组装）**：可直接消费 `ReferenceStressBuilder.BuildReferenceStress` 与 `ReferenceStressBuilder.ComputeStripEndTractions`（提供逐条带 `Ty1, Ty2 [N/mm]`），但仍须按 `docs/NEXT_TASKS.md` 等待本任务 E 审查合入 `master`。
   - **任务 K（分析编排）与任务 H（桌面输入）**：可直接消费 `SectionPropertiesCalculator.ComputeProperties`、`ReferenceStressBuilder` 与 `StandardizedLoadingFactory`。
   - **任务 N（独立比较器）**：可按 [a01-contract-proposal.md](a01-contract-proposal.md) 独立复核主轴公式建议及同网格属性/应力回算容差。
