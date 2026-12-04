# ADR-0002：公共工程单位、坐标系、自由度映射与 v1.0.0 契约

- **状态**：已接受（任务 B 冻结 `ContractSchemaVersion = 1.0.0`）
- **日期**：2026-12-05
- **依据**：`docs/03-port.md`、`docs/04-visualization.md`、`docs/05-contracts.md`、`docs/06-validation.md`、`docs/upstream/fsm.md`、`docs/upstream/modes.md`、`docs/upstream/acceptance.md`

## 决策

1. **内部单位与显式换算**：
   - 内部计算统一采用 `mm`、`N`、`MPa (N/mm²)`、`N·mm`、`rad`、面积 `mm²`、惯性矩/扭转常数 `mm⁴`、翘曲常数 `mm⁶`、条带端力 `N/mm`、无量纲荷载系数 `λ`。
   - 界面与持久化边界经 `UnitConverter` 及带单位轻量值类型（`LengthMm`、`ForceN`、`MomentNmm`、`StressMpa`、`AngleRad`）显式换算，其中 `1 kN·m = 10⁶ N·mm`、`1 kN = 10³ N`。
   - 钢材默认各向同性参数 `E = 210000 MPa`、`ν = 0.3`，推导 `G = E / (2(1 + ν))`；对标原例通过 `MaterialDefinition.CreateUpstreamPreserved` 原样保留上游 `(Ex, Ey, νx, νy, G)`（如 `batchcufsm5.m` 的 `G = 11346.15`），禁止静默改写。

2. **坐标系、符号与任务 A 遗留项 A-01 保留**：
   - 截面平面为 `(x, z)`，构件纵向为 `y`；截面视图从 `-y` 看向 `+y`，`+x` 向右、`+z` 向上（右手系）。上游 `cutwp_prop2`/`stresgen` 第二截面坐标 `y` 显式映射为 `z`。
   - 压应力为正，轴压力为正；对称截面（`Ixz = 0`）下正 `Mx`（对应 MATLAB `Mxx`）使 `+z` 侧受压，正 `Mz`（对应 MATLAB `Mzz`）使 `+x` 侧受拉；惯性积定义为 `Ixz = ∫(x - xc)(z - zc) dA`。
   - `S-C` 端部条件固定 `y = 0 (ξ = 0)` 为简支（S）、`y = L (ξ = 1)` 为固定（C）；反向显示须同步变换坐标与矢量分量。
   - **保留 A-01 为未验证状态**：`CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus` 显式标记为 `UnverifiedPendingA01`，反映上游 `analysis/stresgen.m` 与 `helpers/stresgen.m` 在 `M11` 符号及 `theta` 弧度/角度换算上的冲突，在任务 C、E 实测消解前不得认证主轴弯曲入口。

3. **自由度映射（`DofMap`）**：
   - 严格对齐上游 `analysis/assemble.m` 与 `plotters/dispshp2.m`：对 `n` 个有序节点、`p` 个严格递增正整数纵向项，总自由度数为 `4np`。
   - 每个项槽位 `t ∈ [0, p-1]` 偏移 `4nt`，前半块 `[0 .. 2n-1]` 依次排列 `U_0, V_0, ..., U_{n-1}, V_{n-1}`，后半块 `[2n .. 4n-1]` 依次排列 `W_0, R_0, ..., W_{n-1}, R_{n-1}`。
   - 稀疏项号（如 `[1, 3, 7]`）仅通过槽位下标 `t` 定位，禁止把项号直接当作数组下标；任意外部节点 ID 通过稳定字典双向映射到内部行号。
   - `R` 明确标注为条带局部法向插值斜率，不盲目等同于绕全局 `+y` 的右手转角。

4. **两类分析、荷载与自定义截面扩展能力**：
   - `AnalysisInput` 通过工厂方法强制互斥区分 `SignatureCurve`（固定 `S-S`、`m = [1]`、`LengthParameterKind.HalfWavelength`）与 `GeneralBoundaryMember`（实长 `LengthParameterKind.PhysicalMemberLength`、`S-S`/`C-C`/`S-C`、有序正整数项集），禁止混用半波长与构件实长。
   - `LoadingDefinition` 强制互斥区分 `CentroidalResultants` 与 `NodalLongitudinalStress`，防止重复叠加。
   - `SectionDefinition` 同时支持四类首版预设模板（含 ST170×170 R40 整数十分位壁厚索引 `20..60`）与 `CustomSectionDefinition` 通用手工节点/条带网格，并保留圆角分区标签（`SectionRegionKind.Corner`）和原始顺序，满足后续自定义截面编辑器与 `fcFSM` 扩展需求。

5. **不可用属性、状态分离与三维屈曲模态采样契约**：
   - `ComputedProperty<T>` 要求不可用属性（如闭口截面 `Cw`、剪心、正方形等主惯性矩时的唯一主轴角）必须以 `IsAvailable = false`、`Value = null` 与非空 `UnavailableReason` 表示，禁止用 `0` 或 `NaN` 伪装。
   - `AnalysisResult` 分离记录 `ExecutionStatus`、`ConvergenceStatus`、`AlgorithmBenchmarkStatus`、`EngineeringAcceptanceStatus` 与逐模态 `ModeClassificationStatus`。未分类模态的 `IsEligibleForDesignCodeInput` 恒为 `false`；`RunManifest.DesignCodeStandardApplicability` 默认标为 `NotApplicable`。
   - `ModeSamplingRequest` 与 `SampledModeMesh` 定义渲染后端无关的三维屈曲模态未放大位移采样（参考位置、三分量位移、三角形连通索引、横截面切片与相对振型声明），为任务 F 数值重构及任务 V/M（CPU 深度缓冲或 GPU 后端）预留稳定契约而不引入任何图形依赖。
   - `IGeneralizedEigenSolver` 仅作为多种特征求解后端（如托管 Cholesky 对称倒数谱与独立 LAPACK QZ）的求解接口，输入输出全部采用普通 `ReadOnlyMemory<double>`，不对外暴露第三方矩阵类型。
