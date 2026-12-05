# Animusphere · A-01 非对称截面核查专报（交 Codex 与任务 E 审查）

- **关联风险项**：任务 A `A-01`（`helpers/stresgen.m` vs `analysis/stresgen.m` 的 `M11` 符号冲突，以及 `theta` 弧度/度单位传递不一致）
- **实测环境**：授权 MATLAB `26.2.0.3386108 (R2026b)` `win64`，隔离副本自只读锁定提交 `ab449cef8d05bb489df591d2e5b4e74571a793f5`
- **原始冻结数据**：[a01_report.json](../../../benchmarks/fixtures/derived_asymmetric_z_a01/a01_report.json)
- **当前状态**：`DiscrepancyPreservedForReview`（全部上游差异原样保留，未静默修正；`CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus` 维持 `UnverifiedPendingA01`）

---

## 1. 试件截面与几何属性

为彻底排除对称退化（原官方 `batchcufsm5` 为轴压且关于水平轴对称、`Ixz = 0`、`theta = 0`），构造非对称不等肢卷边 Z 形截面 `AsymmetricUnequalLippedZ_200x80x60x2`（SI 单位 `mm, N, MPa`；腹板高 `200 mm`、上翼缘 `+80 mm` 带 `25 mm` 向下卷边、下翼缘 `-60 mm` 带 `20 mm` 向上卷边、壁厚 `t = 2 mm`，经 `doubler` 细分至 11 节点 10 条带）：

| 属性 | `helpers/cutwp_prop2.m` | `analysis/cutwp_prop2.m` | 说明 |
|---|---|---|---|
| `A` (`mm²`) | `770.0` | `770.0` | 两者一致 |
| `xcg`, `zcg` (`mm`) | `5.714286`, `106.201299` | 一致 | 形心 |
| `Ixx`, `Izz` (`mm⁴`) | `4.814472e6`, `9.241905e5` | 一致 | 形心几何轴 |
| `Ixz` (`mm⁴`) | **`+1.538714e6`** | 一致 | 显著非零 |
| `theta`（原始返回值） | **`-0.334631556 rad`** | 一致 | **返回弧度** |
| `theta × 180 / π` | **`-19.172976°`** | 一致 | 远离 `0° / ±45° / ±90°` |
| `I11`, `I22` (`mm⁴`) | `5.349496e6`, `3.891671e5` | 一致 | 主轴惯性矩 |

---

## 2. 上游运行时解析路径与调用方全量审计

### 2.1 搜索路径遮蔽事实

- 在官方 `examples/batchcufsm5.m:25-33` 与主界面 `cufsm5.m:35-48` 中，均先 `addpath(analysis)` 后 `addpath(helpers)`（默认前置），因此 `which -all stresgen` 与 `which -all yieldMP` 在官方运行时均解析到 **`helpers/stresgen.m`** 与 **`helpers/yieldMP.m`**，`analysis/` 同名文件被遮蔽。
- 相反，若错误使用 `addpath(genpath(...))`（按字母序遍历），`analysis/` 会遮蔽 `helpers/`，触发 `analysis/stresgen.m` 的反号 `M11` 实现。

### 2.2 `theta` 单位传递全量调用方核查（含对 `docs/upstream/fsm.md` 的事实勘误）

| 上游文件与行号 | `theta` 来源与处理 | 传给下游时的单位 | 是否与下游 `th = thetap*pi/180` 匹配 |
|---|---|---|---|
| `helpers/cutwp_prop2.m:163` / `analysis/cutwp_prop2.m:159` | `angle(Ix-Iy-2*Ixy*1i)/2` | **弧度 (rad)** | 返回值本身为弧度 |
| `helpers/grosprop.m:50` | `180/pi * 0.5 * atan2(-2*Ixz, Ixx-Izz)` | **度 (deg)** | 匹配 |
| `examples/batchcufsm5.m:96-97` | **第 97 行已显式执行 `thetap=thetap*180/pi; %degrees...`** | **度 (deg)** | **匹配**（注：`docs/upstream/fsm.md:18` 静态审读误写为“批处理第 96–108 行直接传值”，建议审查后勘误） |
| `interface/loading.m:57-58` | 第 58 行执行 `thetap=thetap*180/pi` | **度 (deg)** | 匹配 |
| `helpers/firstyield.m:15-16` | 第 16 行执行 `thetap=thetap*180/pi` | **度 (deg)** | 匹配 |
| **`interface/plasticbuild.m:72-80`** | **第 72 行调 `cutwp_prop2` 后未乘 `180/pi`，第 73/80 行直接传入 `stress_to_action` 与 `yieldMP`** | **原始弧度 (rad)** | **不匹配（上游真实缺陷）** |
| **`interface/plasticbuild_cb.m:146-147`** | **第 146 行调 `cutwp_prop2` 后未乘 `180/pi`，第 147 行直接传入 `yieldMP`** | **原始弧度 (rad)** | **不匹配（上游真实缺陷）** |

---

## 3. MATLAB 实测应力对比与中线精确内力回算

参考弯矩统一取 `M_ref = +1.0×10⁶ N·mm`（`1 kN·m`），压应力为正。每组应力均采用与 `cutwp_prop2` 完全一致的薄壁中线线性应力精确积分回算 `(P, Mxx, Mzz, M11, M22)`：

- `Mxx_back = ∫ σ (z - zcg) dA`（正 `Mxx` 压 `+z` 侧）
- `Mzz_back = -∫ σ (x - xcg) dA`（正 `Mzz` 拉 `+x` 侧）
- `[x₁; z₂] = [cos θ, sin θ; -sin θ, cos θ] [x - xcg; z - zcg]`
- `M11_back = ∫ σ z₂ dA`，`M22_back = -∫ σ x₁ dA`

### 3.1 逐工况实测结果表

| 场景 ID | 实现文件 | 传入 `thetap` | 施加荷载 (`N·mm`) | 最大压应力 / 节点 (`x,z`) | 最小应力 / 节点 (`x,z`) | 回算 `Mxx` (`N·mm`) | 回算 `Mzz` (`N·mm`) | 回算 `M11` (`N·mm`) | 回算 `M22` (`N·mm`) |
|---|---|---|---|---|---|---|---|---|---|
| `centroidal_Mxx_unrestrained_helpers` | `helpers/stresgen.m` | `-19.173°` | `Mxx=+1e6, unsymm=1` | `+45.863 MPa` / N7 `(0,200)` | `-42.922 MPa` / N5 `(0,0)` | **`+1.000000e6`** | `5.09e-11` | `+944,531.38` | `+328,421.19` |
| `centroidal_Mxx_unrestrained_analysis` | `analysis/stresgen.m` | `-19.173°` | `Mxx=+1e6, unsymm=1` | `+45.863 MPa` / N7 `(0,200)` | `-42.922 MPa` / N5 `(0,0)` | **`+1.000000e6`** | `5.09e-11` | `+944,531.38` | `+328,421.19` |
| `centroidal_Mxx_restrained_helpers` | `helpers/stresgen.m` | `-19.173°` | `Mxx=+1e6, unsymm=0` | `+19.483 MPa` / N7 `(0,200)` | `-22.059 MPa` / N3 `(-60,0)` | `+1.000000e6` | `-319,601.87` | `+1.049495e6` | `+26,547.19` |
| `centroidal_Mzz_unrestrained_helpers` | `helpers/stresgen.m` | `-19.173°` | `Mzz=+1e6, unsymm=1` | `+88.258 MPa` / N1 `(-60,20)` | `-120.943 MPa` / N11 `(80,175)` | `5.82e-10` | **`+1.000000e6`** | `-328,421.19` | `+944,531.38` |
| **`principal_M11_deg_helpers`** | **`helpers/stresgen.m`** | `-19.173°` | **`M11=+1e6`** | **`+21.122 MPa` / N9 `(80,200)`** | **`-22.786 MPa` / N3 `(-60,0)`** | `+944,531.38` | `-328,421.19` | **`+1.000000e6`**（误 `1.16e-16`） | `6.55e-11` |
| **`principal_M11_deg_analysis`** | **`analysis/stresgen.m`** | `-19.173°` | **`M11=+1e6`** | **`+22.786 MPa` / N3 `(-60,0)`** | **`-21.122 MPa` / N9 `(80,200)`** | `-944,531.38` | `+328,421.19` | **`-1.000000e6`**（**反号，误 200%**） | `-6.55e-11` |
| `principal_M22_deg_helpers` | `helpers/stresgen.m` | `-19.173°` | `M22=+1e6` | `+93.026 MPa` / N7 `(0,200)` | `-122.236 MPa` / N11 `(80,175)` | `+328,421.19` | `+944,531.38` | `9.31e-10` | **`+1.000000e6`** |
| `principal_M22_deg_analysis` | `analysis/stresgen.m` | `-19.173°` | `M22=+1e6` | `+93.026 MPa` / N7 `(0,200)` | `-122.236 MPa` / N11 `(80,175)` | `+328,421.19` | `+944,531.38` | `9.31e-10` | **`+1.000000e6`** |
| **`principal_M11_rawRad_helpers`** | `helpers/stresgen.m` | **`-0.3346` (误作度)** | `M11=+1e6` | `+17.615 MPa` / N9 `(80,200)` | `-19.924 MPa` / N3 `(-60,0)` | `+901,650.76` | `-288,641.36` | **`+946,433.38`**（**-5.36% 偏差**） | **`+23,490.39`**（伪耦合） |
| **`mxxToM11_roundtrip_helpers`** | **`helpers/stresgen.m`** | `-19.173°` | `M11=944531, M22=328421` | `+45.863 MPa` / N7 `(0,200)` | `-42.922 MPa` / N5 `(0,0)` | **`+1.000000e6`** | `-1.09e-10` | `+944,531.38` | `+328,421.19` |
| **`mxxToM11_roundtrip_analysis`** | **`analysis/stresgen.m`** | `-19.173°` | `M11=944531, M22=328421` | `+46.676 MPa` / N1 `(-60,20)` | `-55.926 MPa` / N11 `(80,175)` | **`-784,279.05`** | **`+620,408.23`** | **`-944,531.38`** | `+328,421.19` |

### 3.2 关键差异量化证据

1. **`M11` 符号完全相反**：
   - `helpers/stresgen.m`（第 24 行：`+M11 * prin_coord(2,:)' / I11`）与 `analysis/stresgen.m`（第 12 行：`-M11 * prin_coord(2,:)' / I11`）逐节点比值精确为 **`-1.0`**，`max(|s_h + s_a|) = 0`，最大节点应力差 **`45.5716 MPa`**，受压极值节点由 N9 `(80,200)` 翻转至 N3 `(-60,0)`。
   - **往返闭合验证**：将形心弯矩 `Mxx = +1e6, Mzz = 0`（`unsymm=1`）经 `helpers/MxxtoM11(..., restrained=0)` 映射为 `(M11, M22) = (944531.38, 328421.19)` 后回代：
     - `helpers/stresgen.m` 与形心轴应力逐节点最大偏差 **`2.84e-14 MPa`**（精确等价）；
     - `analysis/stresgen.m` 最大偏差高达 **`43.0438 MPa`**，内力回算变成 `Mxx = -784,279 N·mm`、`Mzz = +620,408 N·mm`，力矩平衡彻底破坏！
   - `helpers/stress_to_action.m` 对 `helpers/stresgen.m` 应力反解得 `M11 = +1.000000e6`，对 `analysis/stresgen.m` 反解得 `M11 = -1.000000e6`。
2. **`theta` 弧度误当度传入的数值影响**：
   - 将 `cutwp_prop2` 的原始弧度 `-0.33463` 直接传入按度解析的 `helpers/stresgen.m` 时，实际旋转角仅 `-0.33463°`（而非 `-19.173°`），节点应力最大误差 **`3.7664 MPa`**，回算 `M11` 损失 `5.36%` 并产生 `23,490 N·mm` 的伪 `M22`；
   - 同步传入 `helpers/yieldMP.m` 时，`M11_y` 由 `1.5141e7` 偏移至 `1.7316e7 N·mm`（**`+14.36%`**），`M22_y` 由 `2.8224e6` 偏移至 `1.8172e6 N·mm`（**`-35.61%`**）。

---

## 4. 供 Codex 与任务 E 审查的处置建议

1. **规范选型建议**：以官方 `batchcufsm5.m` 与 `cufsm5.m` 实际生效且与 `MxxtoM11`、`stress_to_action` 及中线平衡积分全部自洽的 **`helpers/stresgen.m` 符号约定**（`σ = P/A + M11·z₂/I11 - M22·x₁/I22`）作为主轴弯曲参考公式；显式将 `analysis/stresgen.m` 第 12 行登记为上游历史负号缺陷，不做兼容式复制。
2. **角度强类型防错**：Animusphere 内部统一使用强类型 `AngleRad`（弧度），禁止在内部算法接口以裸 `double` 传递角度，彻底杜绝类似 `interface/plasticbuild.m` 的弧度/度混用缺陷。
3. **当前放行边界**：在 Codex 审定并由集成人/任务 E 落地变更单之前，保持 v1 契约 `PrincipalAxisMomentStatus = UnverifiedPendingA01` 且主轴弯曲入口继续拒绝求解；同时建议集成人同步修正 `docs/upstream/fsm.md:18` 对 `batchcufsm5.m:97` 的描述。
