# Animusphere · 任务 D（几何与中线网格）方法卡

- **模块与命名空间**：`Animusphere.Cufsm.Geometry`（`src/Animusphere.Cufsm/Geometry/`）
- **方法名称与版本**：`Animusphere.Cufsm.Geometry.SectionMeshBuilder` / `1.0.0`
- **输入与输出单位**：长度与坐标均为 `mm`，角度为 `rad`，面积为 `mm^2`（严格遵循 `CanonicalUnits`）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）
  - 截面模板偏置参考：`helpers/template_out_to_in.m`、`helpers/templatecalc.m`、`interface/template/template_build_model.m`
  - 圆角与平板分组参考：`analysis/fcFSM/SecAnal_fcFSM.m`（角区条带独立标识，不归入平板）

---

## 1. 坐标系、定向与容差

- 截面平面为 $(x, z)$，构件纵向为 $+y$；从 $-y$ 看向 $+y$ 时，$+x$ 向右、$+z$ 向上（右手系）。
- 几何空间重合及二维交点判定容差：`GeometryDiagnosticCodes.GeometricToleranceMm = 1e-9` mm；最小条带长度：`SectionMesh.MinimumStripLengthMm = 1e-12` mm。
- 所有生成节点对 `-0.0` 归一化为 `+0.0`，并以规范字节流计算确定性 SHA-256 `ContentHash`。

---

## 2. 四类预设截面的外包到中线偏置

### 2.1 圆角基准与有效范围

对等厚同心圆角（壁厚 $t > 0$）：

- `CornerRadiusBasis.OuterRadius`：$R_o = R$，$R_m = R_o - \frac{t}{2}$，$R_i = R_o - t$。
- `CornerRadiusBasis.MidlineRadius`：$R_m = R$，$R_o = R_m + \frac{t}{2}$，$R_i = R_m - \frac{t}{2}$。
- 当 $R = 0$ 时按尖角建模，不生成角区条带；若同时设置 `CornerSubdivisions > 0`，发出 `GEOM_CORNER_SUBDIVISIONS_IGNORED` 警告。
- 当 $R > 0$ 时必须满足 `CornerSubdivisions >= 1`、$R_m > 10^{-9}$ mm 且内圆角半径 $R_i > 10^{-9}$ mm（拒绝非正内外半径），并且每段角区弦长 $2 R_m \sin\!\left(\frac{\pi}{4 n_c}\right) > 10^{-12}$ mm。

### 2.2 四类模板几何参数与定向路径

| 预设类型 | 拓扑 | 中线尺寸 | 直段平直长度（圆角时） | 有向中线遍历顺序 | 区域分组（`RegionId` / `RegionKind`） |
|---|---|---|---|---|---|
| `Channel`（开口槽钢） | `Open` | $H_m = H - t$，$B_m = B - \frac{t}{2}$；腹板中线在 $x=0$，$z \in [-H_m/2, +H_m/2]$ | 腹板 $H - 2 R_o$，翼缘 $B - R_o$ | 下翼缘自由端 → 下腹角 → 腹板 → 上腹角 → 上翼缘自由端 | `flange-bottom`(`Flange`)、`corner-bottom-web`(`Corner`)、`web`(`Web`)、`corner-top-web`(`Corner`)、`flange-top`(`Flange`) |
| `LippedChannel`（卷边槽钢） | `Open` | $H_m = H - t$，$B_m = B - t$，$D_m = D - \frac{t}{2}$；要求 $D > t$ 且 $2D < H$ | 卷边 $D - R_o$，翼缘 $B - 2 R_o$，腹板 $H - 2 R_o$ | 下卷边端 → 下卷角 → 下翼缘 → 下腹角 → 腹板 → 上腹角 → 上翼缘 → 上卷角 → 上卷边端 | `lip-bottom`(`Lip`)、`corner-bottom-lip`(`Corner`)、`flange-bottom`(`Flange`)、`corner-bottom-web`(`Corner`)、`web`(`Web`)、`corner-top-web`(`Corner`)、`flange-top`(`Flange`)、`corner-top-lip`(`Corner`)、`lip-top`(`Lip`) |
| `RectangularTube`（矩形闭口管） | `ClosedSingleLoop` | $B_m = B - t$，$H_m = H - t$；中心在 $(0, 0)$ | 水平直段 $B - 2 R_o$，竖向直段 $H - 2 R_o$ | 逆时针（CCW，有向面积 $> 0$），起于左下平直切点并闭回 1 号节点 | `flat-bottom`、`flat-right`、`flat-top`、`flat-left`（`Flat`）；`corner-bottom-right`、`corner-top-right`、`corner-top-left`、`corner-bottom-left`（`Corner`） |
| `RoundedCornerSquareTube`（圆角方管 / ST170） | `ClosedSingleLoop` | $S_m = S - t$，四角同心中心 $(\pm(S/2 - R_o), \pm(S/2 - R_o))$ | 四边平直段均为 $S - 2 R_o$ | 同上，逆时针单闭环，无重复接缝节点与重边 | 同上（与同参数 `RectangularTube` 完全等价） |

### 2.3 ST170×170 R40 标准化假设与适用范围

- 采用整数十分之一毫米壁厚索引 `thicknessTenthsMm = 20..60`（41 档，$t = 2.0, 2.1, \dots, 6.0$ mm），避免浮点步长漂移。
- 标准化算法验证假设：外包 $170 \times 170$ mm、外圆角 $R_o = 40$ mm、等厚、四角同心、忽略焊缝。由此得中线边长 $S_m = 170 - t$、中线圆角半径 $R_m = 40 - t/2$、内圆角半径 $R_i = 40 - t \in [34, 38]$ mm、四边平直段恒为 $90$ mm、角区圆心恒为 $(\pm 45, \pm 45)$ mm。
- 离散中线总长度随圆角细分数 $n_c$ 以 $O(1/n_c^2)$ 从下方单调收敛至解析中线周长 $P_{\text{exact}}(t) = 360 + 2\pi(40 - t/2)$，且满足 $t \cdot P_{\text{exact}}(t) = A_{\text{outer}} - A_{\text{inner}}$。
- **工程适用边界**：本假设仅用于算法验证；真实工程验收（E1）前须依据实际图纸核对成型外包尺寸、角部减薄/增厚和焊缝细节。

---

## 3. 通用手工节点与单元输入、校验与变换

- `SectionMeshBuilder.BuildMesh` 统一支持 `PresetTemplate` 与 `CustomManualMesh`，支持 `CancellationToken`。
- 当 `CustomSectionDefinition.PreserveInputOrdering == true`（默认）时，严格保留外部节点/条带 ID、输入顺序、自由度标志、厚度、材料与区域标签，不静默改写；当为 `false` 时，对开口链与单闭环按有向中线规范化排序（单闭环取逆时针）。
- `SectionGeometryValidator.Analyze` 完整检查：基础拓扑（重复 ID、缺节点、零长与退化条带）、空间重合节点（`GEOM_COINCIDENT_NODES`）、重边（`GEOM_DUPLICATE_STRIP_EDGE`）、孤立节点（`GEOM_ISOLATED_NODE`）、非连通多分量（`GEOM_DISCONNECTED_MESH`）、二维交叉/T 接（`GEOM_STRIP_INTERSECTION`）、共线折返重叠（`GEOM_OVERLAPPING_STRIPS`）、断环与声明拓扑不匹配（`GEOM_BROKEN_CLOSED_LOOP` / `GEOM_TOPOLOGY_MISMATCH`）及定向一致性（手工混合方向发出 `GEOM_NON_UNIFORM_STRIP_ORIENTATION` 警告而不静默篡改）。
- `SectionMeshGrouping.FromMesh` 按 `RegionId` / `RegionKind` 提取直段与角区分组及长度统计；`SectionMeshTransforms` 提供确定性定向反转（`ReverseOrientation`）和任意置换/重编号（`RenumberAndReorder`、`RenumberWithStride`），供下游属性、组装与对标验证使用。
