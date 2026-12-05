# Animusphere · A-01 主轴弯曲契约变更建议（交集成人 / 任务 B 与工程负责人审定）

- **提出任务**：任务 E（属性与加载），分支 `codex/e`
- **基点提交**：`e90179d04f676d357ffa3c2ba14c904392f8a7ed`（含代码检查点 `74ff975`）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`
- **当前状态**：**建议提交，尚未审定；生产代码中 `M11/M22` 保持严格锁定（`UnverifiedPendingA01`）**

---

## 1. 上游源码与实测差异完整复核

任务 E 结合冻结数据 [a01_report.json](../../../benchmarks/fixtures/derived_asymmetric_z_a01/a01_report.json)、只读上游源码及独立测试 [A01PrincipalAxisExperimentTests.cs](../../../tests/Animusphere.Cufsm.Tests/E/A01PrincipalAxisExperimentTests.cs) 对两份 `stresgen.m`、两份 `cutwp_prop2.m` 及主轴角度传递链完成了逐项核验：

### 1.1 两份 `stresgen.m` 逐行对比

| 项 | `helpers/stresgen.m`（官方运行时实际解析） | `analysis/stresgen.m`（被遮蔽文件） | 核验结论 |
|---|---|---|---|
| 形心轴 `P, Mxx, Mzz`（`unsymm=1`） | 第 9、15 行：`P/A - ((Mzz*Ixx+Mxx*Ixz)(x-xc) - (Mzz*Ixz+Mxx*Izz)(z-zc)) / (Izz*Ixx-Ixz^2)` | 第 8、9 行：完全相同 | **一致**，非对称 Z 上与 Animusphere 生产实现逐节点差 `< 1e-11 MPa`，回算 `Mxx/Mzz` 精确闭合 |
| `unsymm == 0` | 第 4–6 行置 `Ixz = 0`（受约束弯曲） | 第 4–6 行置 `Ixz = 0` | 在非对称 Z 施 `Mxx=+1e6` 时诱发寄生 `Mz = -319,601.87 N·mm`，不能充当自由弯矩平衡加载 |
| 主轴旋转 | 第 21–22 行：`th = thetap*pi/180`，`prin_coord = [cos(th) sin(th); -sin(th) cos(th)] * [x-xc; z-zc]` | 第 10–11 行：完全相同 | **一致**，但参数 `thetap` 以无类型裸 `double`（度）传递 |
| **`M11` 项符号** | **第 24 行：`+ M11 * prin_coord(2,:)' / I11`** | **第 12 行：`- M11 * prin_coord(2,:)' / I11`** | **完全反号！** 在非对称 Z（$M_{11}=+10^6\text{ N}\cdot\text{mm}$）上最大节点应力差 **`45.571558 MPa`**，回算 `M11` 分别为 `+1e6` 与 `-1e6 N·mm` |
| `M22` 项符号 | 第 30 行：`- M22 * prin_coord(1,:)' / I22` | 第 13 行：`- M22 * prin_coord(1,:)' / I22` | **一致**，回算 `M22 = +1e6 N·mm` |
| 退化截面 `NaN` 处理 | 第 10–12、16–18、25–27、31–33 行：`if max(isnan(stressinc)), stressinc=0` | 直接保留 `NaN` | `helpers` 会将退化截面产生的 `NaN` 静默置零，属隐蔽危险行为；Animusphere 显式报 `LOAD_DEGENERATE_BENDING_INERTIA` |

### 1.2 往返闭合与角度单位缺陷定量证据（非对称 Z：$\theta = -0.33463156\text{ rad} = -19.172976^\circ$）

1. **主轴符号自洽性（`MxxtoM11` 往返与 `stress_to_action` 检验）**：
   - 将形心弯矩 $M_{xx} = +10^6\text{ N}\cdot\text{mm}, M_{zz} = 0$（非约束）按 `helpers/MxxtoM11.m:40-41` 投影至主轴得 $(M_{11}, M_{22}) = (+944,531.38,\; +328,421.19)\text{ N}\cdot\text{mm}$。
   - 回代 `helpers/stresgen.m`（`+M11`）：与形心轴应力逐节点最大差 `< 10^{-12}\text{ MPa}`（冻结 MATLAB 为 `2.84e-14 MPa`），与 `helpers/stress_to_action.m:15`（`G(:,2) = prin_coord(2,:)' / I11`）及中线积分 $M_{11} = \int \sigma z_2\,dA$ 完全自洽。
   - 回代 `analysis/stresgen.m`（`-M11`）：与形心轴应力最大偏差高达 **`43.0438 MPa`**，回算形心弯矩沦为 `Mxx = -784,279.05 N·mm`、`Mzz = +620,408.23 N·mm`，力矩平衡彻底破坏。
2. **角度单位传递缺陷（`rad` 误作 `deg`）**：
   - 上游 `cutwp_prop2.m` 返回弧度；`examples/batchcufsm5.m:97`、`interface/loading.m:58`、`helpers/firstyield.m:16`、`interface/plasticbuild_cb.m:94,147` 均已显式乘 `180/pi`，唯独 **`interface/plasticbuild.m:72-80`** 漏转。
   - 将原始弧度 `-0.33463` 直接按度输入时，回算 `M11` 损失 `5.36%`（`946,433.38 N·mm`）并产生伪耦合 `M22 = +23,490.39 N·mm`；同步导致 `yieldMP` 误差达 `+14.36% / -35.61%`。
3. **等主惯性矩截面（方管 / ST170）主轴角病态**：
   - 冻结 `closed_box.json` 中 $I_{xx} = 1.2198122666666666\times 10^7$、$I_{zz} = 1.2198122666666668\times 10^7$，仅 1 ULP 差异就使 `cutwp_prop2` 输出 $\theta = 90^\circ$。对此类截面开放 `M11/M22` 会把任意数值噪声当成主轴方向。

---

## 2. 拟议契约变更方案（供任务 B / 集成人与工程负责人审定）

若经任务 N 独立数值复核与工程负责人书面批准解除 A-01，建议按以下最小、向后兼容的契约规则升级（不修改当前 `ContractSchemaVersion = 1.0.0` 下已验证的形心几何轴路径）：

1. **主轴弯曲规范公式（采纳 `helpers/stresgen.m` 符号，拒绝 `analysis/stresgen.m:12` 缺陷）**：
   - 设主轴坐标 $[x_1; z_2] = \begin{bmatrix}\cos\theta & \sin\theta \\ -\sin\theta & \cos\theta\end{bmatrix}\begin{bmatrix}x - x_c \\ z - z_c\end{bmatrix}$，其中 $\theta \in (-\frac{\pi}{2}, \frac{\pi}{2}]$ 为 `AngleRad` 强类型弧度，满足 $I_1 \ge I_2$。
   - 主轴弯曲应力公式冻结为：
     $$\sigma(x, z) = \frac{N}{A} + \frac{M_{11}\, z_2}{I_1} - \frac{M_{22}\, x_1}{I_2}$$
     正 $M_{11}$ 使 $+z_2$ 侧受压（与 $\theta = 0$ 时正 $M_x$ 压 $+z$ 侧连续衔接）；正 $M_{22}$ 使 $+x_1$ 侧受拉（与 $\theta = 0$ 时正 $M_z$ 拉 $+x$ 侧连续衔接）。
   - 显式将 `analysis/stresgen.m:12` 登记为上游历史负号缺陷，不做“兼容开关”复制。
2. **强类型角度约束**：
   - 核心算法内所有主轴角参数强制使用 `AngleRad`（弧度），禁止任何裸 `double` 角度重载；界面显示度仅通过 `AngleRad.ToDegrees()` / `AngleRad.FromDegrees()` 在桌面边界转换。
3. **等主惯性矩强制拒绝主轴荷载**：
   - 当 `SectionPropertiesResult.PrincipalAxisAngleRad.IsAvailable == false`（如正方形闭口管、ST170 圆角方管，$(I_1 - I_2)/I_{\text{avg}} \le 10^{-10}$）时，即使 A-01 解锁后也必须**拒绝** `MomentAxisConvention.PrincipalAxes` 并提示改用 `CentroidalGeometricAxes`。
4. **形心轴与主轴互不混用、保留 `Ixz` 为默认**：
   - `CentroidalLoadingInput` 继续禁止同时输入形心弯矩与主轴弯矩。
   - 默认保持非约束弯曲（保留 $I_{xz}$）；若未来确有工程需求引入受约束弯曲（对应上游 `unsymm = 0`），须作为显式独立枚举值（例如 `BendingRestraintMode.Unrestrained` vs `RestrainedAboutGeometricAxes`），并在 `ReferenceStressResult` 中单独记录诱发反弯矩，禁止静默清零 `Ixz`。
5. **参考结果扩展建议（如需同时输出主轴回算量）**：
   - 建议由任务 B 在下一契约修订中评估是否于 `ReferenceStressResult` 新增可选只读属性（或伴随记录）记录主轴坐标系回算弯矩 `(BackCalculatedMoment11Nmm, BackCalculatedMoment22Nmm)` 及所用的 `MomentAxisConvention`，避免破坏现有位置构造函数调用方。

---

## 3. 解锁所需变更清单（待审定后由集成人 / 任务 B 协调执行）

在独立复核（任务 N）与工程负责人批准前，**以下文件保持现状不改**：

| 目标文件（当前只读） | 审定通过后的拟议改动 |
|---|---|
| `src/Animusphere.Cufsm/Engineering/CoordinateConvention.cs` | 将 `PrincipalAxisMomentStatus` 由 `UnverifiedPendingA01` 更新为 `Verified`，并增补主轴正号规则说明 |
| `src/Animusphere.Cufsm/Contracts/AnalysisContracts.cs` | 移除 `ValidateCommon` 第 284–285 行对 `PrincipalAxes` 的硬拒绝，改为交由 `ReferenceStressBuilder` 在校验 `PrincipalAxisAngleRad.IsAvailable` 后处理 |
| `src/Animusphere.Cufsm/Loading/ReferenceStressBuilder.cs` | 开放 `MomentAxisConvention.PrincipalAxes` 分支（按 `helpers/stresgen.m` + `AngleRad`），同时保留对等主惯性矩截面与退化截面的硬拒绝 |
| `tests/Animusphere.Cufsm.Tests/B/IntegrationGuardTests.cs` | 将 `PrincipalAxisLoadingIsHeldUntilA01IsResolved` 更新为“等主惯性矩拒绝主轴荷载、非对称截面通过主轴闭环”的正式守护测试 |
| `docs/adr/` | 增补 ADR 记录 A-01 审定结论、证据引用与版本变更 |
| `docs/upstream/fsm.md` | 同步确认第 18 行勘误与本文一致 |
