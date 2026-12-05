# Animusphere · 任务 F 方法卡（纵向基函数、五项积分与未放大三维模态采样）

- **方法版本**：`1.0.0`（`LongitudinalBasisFunctions.MethodVersion`、`LongitudinalIntegralCalculator.MethodVersion`、`ModeShapeSampler.MethodVersion`）
- **锁定上游参考**：`https://github.com/thinwalled/cufsm-git` @ `ab449cef8d05bb489df591d2e5b4e74571a793f5`（`v5.70-13-gab449ce`）
- **适用范围（首版 v1）**：仅覆盖三种端部条件 `S-S`（简支-简支）、`C-C`（固支-固支）、`S-C`（起端简支、末端固支）；不含 `C-F`、`C-G`、弹簧、附加约束、塑性、振动或规范承载力验算。
- **内部单位与坐标**：长度 `mm`、转角 `rad`、无量纲归一化坐标 $\xi = y/L \in [0, 1]$ 与 $\eta = s/b \in [0, 1]$。截面坐标 $(x, z)$，纵向 $y$（右手系，截面从 $-y$ 看向 $+y$，$+x$ 向右，$+z$ 向上）。

---

## 1. 半波长与构件实长的严格区分

| 分析类型 | 契约标识 | 允许端部 | 允许项集 | C# 入口 |
|---|---|---|---|---|
| Signature Curve | `LengthParameterKind.HalfWavelength` | 仅 `SimplySupported`（S-S） | 固定单项 `[1]` | `LongitudinalExpansionSpec.ForHalfWavelength(a)`、`LongitudinalIntegralCalculator.ComputeForHalfWavelength(a)` |
| General Boundary Conditions | `LengthParameterKind.PhysicalMemberLength` | `SimplySupported`、`ClampedClamped`、`SimplySupportedClamped` | 任意严格递增正整数项集（支持稀疏跳号） | `LongitudinalExpansionSpec.ForPhysicalMember(L, bc, terms)`、`LongitudinalIntegralCalculator.ComputeForPhysicalMember(L, bc, terms)` |

- 禁止将半波长 $a$ 直接当作给定实长 $L$ 构件的最小荷载系数，也禁止对固定端采用等效长度替换。
- 当 `LengthKind == HalfWavelength` 且端部不是 `SimplySupported` 或项集不是 `[1]` 时，`LongitudinalExpansionSpec.Create`、`ModeSamplingRequest` 和 `ModeShapeSampler.EvaluateStripPoint` 均显式抛出 `ArgumentException`。
- 上游 `analysis/msort.m`（去零、去重、升序）由 `LongitudinalExpansionSpec.CanonicalizeLikeUpstreamMsort` 独立提供并拒绝负数项号；`LongitudinalIntegralTable` 与 `DofMap` 均按槽位下标 `0..TermCount-1` 索引，绝不把稀疏项号直接当作数组下标。

---

## 2. 三种端部条件的纵向基函数与导数

令 $L > 0$（mm）为半波长 $a$ 或构件实长 $L$，$\xi = y / L \in [0, 1]$，$m \ge 1$ 为正整数项号。

- 横向位移 $U, W$ 与局部转角 $R$ 乘以 $Y_m(\xi)$（无量纲）。
- 纵向位移 $V$ 乘以无量纲纵向位移因子：
  $$G_m(\xi) = \frac{1}{m\pi} \frac{dY_m}{d\xi} = \frac{L}{m\pi} Y_m'(y)$$
  此因子与上游 `analysis/klocal.m`（`c1 = m*pi/a`）、`analysis/kglocal.m`（`um = m*pi`）及 `plotters/dispshp2.m` 第 157–165 行逐项一致。
- 对物理坐标 $y$ 的导数为 $Y_m'(y) = \frac{1}{L}\frac{dY_m}{d\xi}$（$\text{mm}^{-1}$）、$Y_m''(y) = \frac{1}{L^2}\frac{d^2Y_m}{d\xi^2}$（$\text{mm}^{-2}$）。实现中采用 `.NET 10` 的 `double.SinPi` / `double.CosPi`，确保端点与四分点/跨中精确归零。

| 端部 | $Y_m(\xi)$ | $G_m(\xi) = \frac{1}{m\pi}\frac{dY_m}{d\xi}$ | 端部条件与方向核验 | 上游出处 |
|---|---|---|---|---|
| `SimplySupported` (S-S) | $\sin(m\pi\xi)$ | $\cos(m\pi\xi)$ | $Y_m(0)=Y_m(1)=0$，$Y_m''(0)=Y_m''(1)=0$；$m=1$ 时 $G_1(0.5)=0$ 且 $G_1(0)=+1, G_1(1)=-1$ | `analysis/Ym_at_ys.m:8-9`, `plotters/dispshp2.m:157-159` |
| `ClampedClamped` (C-C) | $\sin(m\pi\xi)\sin(\pi\xi)$ | $\cos(m\pi\xi)\sin(\pi\xi) + \frac{1}{m}\sin(m\pi\xi)\cos(\pi\xi)$ | 两端均满足 $Y_m=0, Y_m'=0, G_m=0$ | `analysis/Ym_at_ys.m:10-11`, `plotters/dispshp2.m:160-162` |
| `SimplySupportedClamped` (S-C) | $\sin((m+1)\pi\xi) + \frac{m+1}{m}\sin(m\pi\xi)$ | $\frac{m+1}{m}\left[\cos((m+1)\pi\xi) + \cos(m\pi\xi)\right]$ | $\xi=0$（$y=0$）为简支端：$Y_m(0)=0, Y_m''(0)=0, Y_m'(0)=\frac{2(m+1)\pi}{L} \neq 0, G_m(0)=2\frac{m+1}{m}$；$\xi=1$（$y=L$）为固端：$Y_m(1)=0, Y_m'(1)=0, G_m(1)=0$ | `analysis/Ym_at_ys.m:12-13`, `plotters/dispshp2.m:163-165` |

---

## 3. 五项纵向积分 $I_1 \dots I_5$

对应上游 `analysis/BC_I1_5.m` 第 20–98 行（其中 MATLAB 参数 `kk` 对应行项号 $m$，`nn` 对应列项号 $n$，`a` 对应长度 $L$ mm）：

| 积分 | 数学定义 | 物理量纲 | 对称性与分部积分关系（S-S / C-C / S-C） |
|---|---|---|---|
| `I1Mm` ($I_1$) | $\int_0^a Y_m(y) Y_n(y)\,dy$ | `mm` | $I_1(m,n) = I_1(n,m)$ |
| `I2PerMm` ($I_2$) | $\int_0^a Y_m''(y) Y_n(y)\,dy$ | `mm^-1` | $I_2(m,n) = I_3(n,m) = -I_5(m,n)$（因两端 $Y(0)=Y(a)=0$） |
| `I3PerMm` ($I_3$) | $\int_0^a Y_m(y) Y_n''(y)\,dy$ | `mm^-1` | $I_3(m,n) = I_2(n,m) = -I_5(m,n)$ |
| `I4PerMm3` ($I_4$) | $\int_0^a Y_m''(y) Y_n''(y)\,dy$ | `mm^-3` | $I_4(m,n) = I_4(n,m)$ |
| `I5PerMm` ($I_5$) | $\int_0^a Y_m'(y) Y_n'(y)\,dy$ | `mm^-1` | $I_5(m,n) = I_5(n,m)$ |

项间耦合规则（由 `LongitudinalIntegralCalculator.IsCoupledPair` 与 `ComputePair` 实现）：
- **S-S**：仅 $m = n$ 非零；异项全零。
- **C-C**：$m = n$ 与 $|m - n| = 2$ 非零，其余全零；其中 $m = n = 1$ 对角项 $I_1 = 3a/8$，$m = n \ge 2$ 对角项 $I_1 = a/4$；$|m - n| = 2$ 时 $I_1 = -a/8$。
- **S-C**：$m = n$ 与 $|m - n| = 1$ 非零，其余全零。
- 所有项号幂次均先转为 `double` 计算，避免高项号（如 $m = 500$）在 $m^4$ 处发生 32 位整数溢出。

---

## 4. 全自由度横向插值与未放大三维模态采样

对应上游 `analysis/elemprop.m`、`analysis/trans.m`、`analysis/assemble.m`、`analysis/shapef.m`、`plotters/dispshap.m` 与 `plotters/dispshp2.m` 第 85–165、345–351、446–457 行。

1. **条带局部坐标系**（`StripLocalFrame`）：
   - 由起节点 $(x_1, z_1)$ 指向止节点 $(x_2, z_2)$，宽度 $b = \sqrt{(x_2-x_1)^2 + (z_2-z_1)^2}$，$\cos\alpha = (x_2-x_1)/b$，$\sin\alpha = (z_2-z_1)/b$。
   - 局部切向单位矢 $\mathbf{e}_s = (\cos\alpha, 0, \sin\alpha)$，局部法向单位矢 $\mathbf{e}_w = (-\sin\alpha, 0, \cos\alpha)$。
   - 整体到局部：$u = U\cos\alpha + W\sin\alpha$，$w = -U\sin\alpha + W\cos\alpha$，$v = V$，$r = R$。
   - 局部到整体：$U = u\cos\alpha - w\sin\alpha$，$W = u\sin\alpha + w\cos\alpha$，$V = v$。
2. **横向插值**（$\eta = s/b \in [0, 1]$）：
   - 切向与纵向线性插值：$u(\eta) = (1-\eta)u_1 + \eta u_2$，$v(\eta) = (1-\eta)v_1 + \eta v_2$。
   - 法向三次 Hermite 插值：
     $$w(\eta) = (1 - 3\eta^2 + 2\eta^3)w_1 + b(\eta^3 - 2\eta^2 + \eta)r_1 + (3\eta^2 - 2\eta^3)w_2 + b(\eta^3 - \eta^2)r_2$$
   - **转角符号约定**：对于沿 $+x$ 方向的水平条带（$\alpha = 0$），$\mathbf{e}_s = +x$，$\mathbf{e}_w = +z$，正转角 $R$ 对应局部法向斜率 $\frac{\partial w}{\partial s} = \frac{\partial W}{\partial x} = +R > 0$，**不是**绕全局 $+y$ 轴的右手转角（后者对应 $\frac{\partial W}{\partial x} < 0$）。反转条带起止节点顺序时 $\mathbf{e}_s$ 与 $\mathbf{e}_w$ 同时反号，$\frac{\partial (-w)}{\partial (-s)} = +\frac{\partial w}{\partial s}$，因此同一物理节点的全局位移和转角符号在条带反向后完全不变。
3. **纵向叠加与采样网格**（`ModeShapeSampler`）：
   - 对 `DofMap.LongitudinalTerms` 中每一槽位 $t$（真实项号 $m_t$）逐项累加：
     $$\Delta X = \sum_t U_{x,t}(\eta) Y_{m_t}(\xi), \quad \Delta Y = \sum_t U_{y,t}(\eta) G_{m_t}(\xi), \quad \Delta Z = \sum_t U_{z,t}(\eta) Y_{m_t}(\xi)$$
   - 核心仅输出**未放大**的三分量物理相对振型位移，绝不修改 `BucklingMode.RawEigenvector`，也不施加视觉放大倍数或颜色映射；`SampledModeMesh.RelativeModeShapeDisclaimer` 固定携带相对振型免责声明。
   - 纵向采样段数按最高谐波半波数乘以 `LongitudinalSegmentsPerHalfWave` 确定（S-S 为 $m_{\max}$，C-C/S-C 为 $m_{\max}+1$），保证最高频率每半波不少于设定段数（默认 12 段），不因某项模长较小而静默跳过高频项。
   - 截面切片（`CrossSectionSlices`）在用户指定的任意 $\xi \in [0, 1]$ 处直接做解析纵向求值，不依赖网格线性插值。
   - 表面三角形按 `(v00, v01, v11)` 与 `(v00, v11, v10)` 绕序，使未变形参考法向与 $\mathbf{e}_s \times \mathbf{e}_y = +\mathbf{e}_w$ 保持一致。
4. **S-C 反向显示映射**（`ModeShapeSampler.ReverseLongitudinalDisplay`）：
   - 按 `CoordinateSystemConvention.CanonicalCufsm.EndOrientation.ReversedDisplayRequirement`，同步执行 $\xi_{\text{rev}} = 1 - \xi$、$y_{\text{rev}} = L - y$、$(\Delta X_{\text{rev}}, \Delta Y_{\text{rev}}, \Delta Z_{\text{rev}}) = (\Delta X, -\Delta Y, \Delta Z)$ 并翻转三角形绕序 `(v0, v1, v2) -> (v0, v2, v1)`，同时附加信息诊断 `MODE_LONGITUDINAL_DISPLAY_REVERSED`。

---

## 5. 上游公式与符号一致性审计结论

已逐行复核只读参考仓库 `D:\00-Code\cufsm-git`（`ab449cef8d05bb489df591d2e5b4e74571a793f5`）中的 `analysis/BC_I1_5.m`、`analysis/Ym_at_ys.m`、`analysis/msort.m`、`analysis/klocal.m`、`analysis/kglocal.m`、`analysis/elemprop.m`、`analysis/trans.m`、`analysis/assemble.m`、`analysis/shapef.m`、`plotters/dispshap.m`、`plotters/dispshp2.m`：
- 在首版三种端部条件（S-S、C-C、S-C）范围内，**未发现公式或符号冲突**（`BC_I1_5.m` 五项解析积分、`klocal.m`/`kglocal.m` 的 $c_1 = m\pi/a$ 缩放、`trans.m`/`gammait.m`/`dispshp2.m` 的局部-整体旋转矩阵与 Hermite 形函数及 `funcV` 完全自洽）。
- 因此本任务无需因公式/符号冲突升级至 Codex 仲裁；如后续任务 C 导出 MATLAB 冻结基准后发现实测偏差，将按验收规则另立差异单复审。
