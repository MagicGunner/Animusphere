# B2 第一项签署 · 双轴加载

2026-12-06，B2 审定 **可开工，仅限 A-01-R 内部试验**。总控独立审查本项并书面签发 B-L 完整集成 SHA 后方可启动。B2 未签发 B-L。公开计算保持 UnverifiedPendingA01，原守护测试保留。依据 [A01 数学研究 §1、§4](../A01/verification-report.md) 与 [A-01-R 任务书](../../agents/A-01-R.md)。

## 冻结接口

|位置|语义|
|---|---|
|[CentroidalLoadingInput](../../../src/Animusphere.Cufsm/Contracts/SectionAndLoadingContracts.cs)|FromGeometricAxes(N, Mx, Mz) 和 FromPrincipalAxes(N, M11, M22) 均返回旧类型，沿用 FromCentroidalResultants。按 AxisConvention 解读两槽，只有主轴输入槽借用旧名。严禁无标签消费或混入节点应力。|
|SectionPropertiesResult.TryGetPrincipalAxisAngle(out AngleRad)|只读既有 rad 属性，强轴 1，从 +x 向 +z，范围 (−π/2, π/2]。显式不可用、单位错误、乱序、等惯性或相对差 ≤ 1e-10 都返回 false。false 时不得读取 out 值。保留原 UnavailableReason，禁止补零。显示层自行换算度。|
|ReferenceStressResult|所有参考、回算和残差弯矩均为形心几何轴。N 共用。原位置构造、解构、属性与两个 1.0.0 版本保留。|
|[PrincipalAxisResultants](../../../src/Animusphere.Cufsm/Contracts/PrincipalAxisResultants.cs)|内部只读伴随记录，保存同一 Geometric 结果、InputAxes、AngleRad 和 M11/M22 的参考、回算、带符号残差。无记录表示没有主轴结果。旧结果无新增序列化字段。|

## A-01-R 对接约束

在 Loading 内部采用 OperationResult&lt;PrincipalAxisResultants&gt;。先核对网格、截面、加载和属性来源。两个空哈希相等不能证明同源，只允许在同一次受控计算中使用同一网格。角度读取与伴随记录都不证明惯性张量有效。校验面积、各惯性和角度与同网格张量一致。退化判据沿用 E 的 det ≤ 1e-12 × max(I1², 1e-30)，并拒绝非有限与非正惯性。非唯一主轴含方管/ST170，主轴请求失败且无结果，给 LOAD_PRINCIPAL_AXIS_NON_UNIQUE 和改用几何轴的提示。合法几何轴计算仍可单独返回旧结果。不得把主轴请求自动改为几何轴重试。

压为正，形心相对坐标 x、z，Ixz = ∫xz dA。取 c = cos θ，s = sin θ，R 的两行为 (c,s)、(−s,c)。坐标与弯矩都用 R 从几何轴投影到主轴。主轴输入时保留原始参考 M11/M22，几何轴参考为 (c M11 − s M22, s M11 + c M22)。几何轴输入时反向生成主轴参考。+M11 压 +z₂，+M22 拉 +x₁。禁止除以 cos θ 或忽略 Ixz。

分别积分 N = ∫σ dA、Mx = ∫σz dA、Mz = −∫σx dA、M11 = ∫σz₂ dA、M22 = −∫σx₁ dA，单位 N、N·mm、MPa。各残差为同系回算减参考。旋转回算用于交叉核对，不能用参考量生成回算值。下游须覆盖 6 截面 × 12 工况、+37°、等价加载、非唯一及退化，尺度化闭环 ≤ 1e-11，零量预先单列有单位的绝对容差。未通过独立复核和 B/工程签署不得调整公开锁。

## 验证范围

起点 aaf7ec3584cbba1ca1074bc106249eced41533ae。Windows x64，SDK 10.0.115。锁定还原、Release 构建及全套测试退出码均为 0，0 警告、0 错误、274 通过、0 跳过。[四项新增断言](../../../tests/Animusphere.Cufsm.Tests/B/DualAxisContractTests.cs)覆盖旧输入 JSON 双向兼容、两种分析及两个应力入口锁定、角度边界、合成 +90° 异号残差与旧输出字段数量。工程包实际往返、A-01-R 积分和独立验收均 NotRun。
