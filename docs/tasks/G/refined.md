# G-R · 广义特征值试验后端 GR1

2026-12-05 · Windows x64 · `codex/g-r` · 基点 `e90179d04f676d357ffa3c2ba14c904392f8a7ed`

**结论限于所测矩阵。** TinyMu 两个有限正根均保留。官方 len_100 返回 10/10，全部 76 对通过原式残差检查。9 对冻结矩阵全谱与 DGGEV 一致。补充非正交极小根例的原坐标 DGGEV 相对解析值偏离 27.28%，该对标项 **Failed**。Linux x64 与 macOS ARM64 **Blocked**。N 尚未复核，禁止 K 正式接入。无生产注册、公共契约或依赖变更。

## 范围与复现入口

依照[修复任务](repair.md)、[P1 独立报告](../../reviews/p1/README.md)和[验收定义](../../06-validation.md)。[G1 实现](../../../src/Animusphere.Cufsm/Numerics/ReciprocalEigenSolver.cs)、[G1 原报告](README.md)、[逐根证据](observations.txt)与 [G1 QZ 比较器](../../../tests/Animusphere.Cufsm.Tests/G/compare_qz.py)保留。主要变更如下。

| 本地提交 | 文件与用途 |
|---|---|
| `e0e321d` | [RefinedEigenSolver](../../../src/Animusphere.Cufsm/Numerics/RefinedEigenSolver.cs)、[ExactInertia](../../../src/Animusphere.Cufsm/Numerics/ExactInertia.cs)、[RefinedTests](../../../tests/Animusphere.Cufsm.Tests/G/RefinedTests.cs)。[ReciprocalTests](../../../tests/Animusphere.Cufsm.Tests/G/ReciprocalTests.cs)仅抽出共用输入与原预期，G1 断言不变。 |
| `9a3cc59` | [RefinedFrozenTests](../../../tests/Animusphere.Cufsm.Tests/G/RefinedFrozenTests.cs)、[verify_refined.py](../../../tests/Animusphere.Cufsm.Tests/G/verify_refined.py) |
| `65b7ea6` | 补充几何能量符号检查、数值边界反例及[资源测试](../../../tests/Animusphere.Cufsm.Tests/G/ResourceTests.cs) |
| `154f59e` | 扩展模态核对、原坐标 QZ 失败和精确合同变换复核，保存[逐例结果](refined-results.txt) |
| 本文 | `docs/tasks/G/refined.md`，交付提交见分支日志 |

在指定工作树根执行。外部比较需要含 NumPy、SciPy 的 Python 环境，可仅为该进程设置 PYTHONPATH。普通 xUnit 不依赖外部库。

```powershell
Set-Location D:/00-Code/Animusphere-g-r
git status -sb
git log --oneline e90179d..HEAD
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build
dotnet test tests/Animusphere.Cufsm.Tests -c Release --no-build --filter 'FullyQualifiedName~G.Refined'
$env:OPENBLAS_NUM_THREADS = '1'
$env:OMP_NUM_THREADS = '1'
$env:DOTNET_PROCESSOR_COUNT = '1'
python -B tests/Animusphere.Cufsm.Tests/G/compare_qz.py
python -B tests/Animusphere.Cufsm.Tests/G/verify_refined.py --raw
git diff --check e90179d HEAD
```

Windows 上锁定还原与 Release 构建退出 0，零警告零错误。常规 185 项通过、零失败零跳过，保留基线 143 项，新增 30 项构造及边界、9 项冻结、3 项资源。新旧 G 合计 66 项。上述两个 Python 入口退出 0。旧脚本核实已知漏根。新脚本严格要求常规 14+9 例的指定状态、分类与数值，另报告压力例原坐标 QZ 的实际状态。以下两条负向检查在本机均退出 1。

```powershell
python -B tests/Animusphere.Cufsm.Tests/G/verify_refined.py --require-raw-stress
$env:ANIMUSPHERE_REQUIRE_G_SUCCESS = '1'
try {
    dotnet test -c Release --no-build --filter FullyQualifiedName~IntegrationP1.FrozenProbeTests.OfficialHalfWave
} finally { Remove-Item Env:ANIMUSPHERE_REQUIRE_G_SUCCESS }
```

第二条仅复现 G1 官方 5 点，4 通过、len_100 失败。[P1 测试](../../../tests/Animusphere.Cufsm.Tests/IntegrationP1/FrozenProbeTests.cs)仍调用旧版。建议集成人在 N 认可后将严格分支切到 `new RefinedEigenSolver()`，要求 Completed、完整全谱、零缺口及前 k 根，严禁进入 G1 候选回退分支。保留原 G1 反例为独立诊断。新冻结测试无须环境开关即强制成功。

N 可直接调用 internal `RefinedEigenSolver.Solve(GeneralizedEigenProblem, CancellationToken)`，也可设置 `ANIMUSPHERE_GR_EXPORT=1` 并用详细控制台日志运行 `G.RefinedFrozenTests`，读取每行 FROZEN JSON。构造例为 PENCIL JSON。脚本 `--raw` 额外逐项输出 DGGEV 的 α、β、右向量及原式残差。大日志未提交。N 应独立读取[冻结清单](../../../benchmarks/fixtures/manifest.json)、重算原式与配对，并用解析谱或高精度独立方法复核极小根。当前脚本复用 G1 的独立 DGGEV 和子空间检查，不能代替 N 的比较器。

## 数学根因与修复

目标为已约化实对称矩阵对 Kφ=λKgφ，K 必须正定。λ 为无量纲参考荷载倍率，φ 按输入自由度顺序恢复到原坐标并归一为欧氏单位向量。平移、转角、荷载正号和边界由上游约定。后端不换算长度、不重组装、不分类。冻结数据保持原单位 in、kip、ksi。比较时平移除以 1 in，转角以 rad 计，构造例单位权重。两侧同序同尺度。

### 倒数与秩

令 A=K/2ᵃ、G=Kg/2ᵇ，a、b 取相应最大绝对项的二进制指数。缩放往返不能还原输入则拒绝。对称性按相对最大转置差检查，超过 min(用户限值,64ε) 即失败，ε=2⁻⁵²。仅对工作副本平均舍入偏差。D 为近似 Aᵢᵢ⁻¹ᐟ² 的二进制对角缩放，同用于两张矩阵。令 DAD=HHᵀ，顺序三角求解得到 HBHᵀ=DGD。Bz=μz 给出 x=DH⁻ᵀz，λ=2ᵃ⁻ᵇ/μ。没有形成 Kg 或 K 的逆。

G1 用 |μ|≤64nε max|μ| 排除候选。这是范数误差尺度，无法判断 μ 是否严格为零。TinyMu 的 β=10⁻¹⁶ 对应 λ=10¹⁶。Singular 的 β=0，G1 却给出约 2.81×10¹⁵ 的估计。GR1 保留同一阈值作为诊断触发条件，并检查 |μⱼ|≤64nε‖G‖F‖xⱼ‖²。后一项来自 |xᵀΔGx|≤‖ΔG‖₂‖x‖²，可发现 K 归一化放大的弱几何方向。

- 同时对角时，齐次对就是输入 (Kᵢᵢ,Kgᵢᵢ)，零分母与极小非零分母直接可分。全零 Kg 只有无穷根，齐次残差分母为零，最终 Failed。
- 其他倒数存疑时，先精化，再要求原输入严格对称。n≤16 时将每个二进制数精确写成整数乘二的幂。对 G−tA 作整数 Bareiss 对称消元，零主元用可逆基变换或计入零空间。相邻非零主子式之比给出 LDLᵀ 主元符号。由合同惯性不变性，负惯性数等于 μ<t 的根数，零惯性数等于 μ=t 的重数。
- t=0 给出无穷根数以及正负分界。对每个排序后的有限 μⱼ，取半径 10⁻⁸|μⱼ|，检查下端严格小于的根数 ≤ j，上端小于等于的根数 > j（从 0 计）。重复根逐秩计数。零根还须估值落在倒数诊断范围内并通过原式核向量残差。该证据针对输入的 binary64 数值，不能还原上游舍入前的秩，也不单独证明向量精度。
- k 已满足仍记录 UnresolvedReciprocal 与验证结果。大阶非对角存疑、区间不成立或原输入存在非对称偏差时拒绝。16 阶是限制整数运算成本的试验选择。超出可表示范围的有限根不会改报无穷。

### 长波高阶根与子空间精化

len_100 原 K 的 κ₂≈1.71×10¹⁰，连续对角均衡后仍约 1.08×10¹⁰。λ 从约 0.02083 到 2.82×10⁹。对称 EVD 的绝对误差在小 μ 上放大为倒数相对误差，恢复振型的三角求解进一步放大方向误差。高阶相邻根尤其敏感。小残差也不能单独保证根值精度。

当 min|μ|≤10⁻⁶ max|μ| 或符号存疑时，将完整初始基 X 按 |μ| 升序排列。用 FMA 乘积误差和 TwoSum 求和误差补偿，重算 C=XᵀAX、F=XᵀGX。先计算 G 作用于较小 |μ| 的方向。对 C 再作 Cholesky 和三角约化，以循环 Jacobi 旋转求解 Fv=μCv，恢复 Xv。局部停止条件 |bᵢⱼ|≤ε√|bᵢᵢ|√|bⱼⱼ|，32 轮未收敛即失败。完整基变换保持谱及重数，三角约化将较小方向放在前面，减少大对角项对小块的污染。没有对重根逐列执行奇异移位求解。

K 的原尺度主元平方门槛仍为 10⁻¹² max|Aᵢⱼ|。另用 Gershgorin 下界，必要时检查 A−10⁻¹²‖A‖∞I 的 Cholesky。该浮点检查可拒绝各主元过关但整体病态的反例，不能充当严格区间条件数证明。变换偏斜上限仍为 64nε。

所有有限正负候选均在未经平均的输入上计算 ‖Kφ−λKgφ‖₂ / [(‖K‖F+|λ|‖Kg‖F)‖φ‖₂]。实现按二进制指数缩放齐次权重，避免大 λ 平方溢出。无穷根检查 ‖Kgφ‖₂/(‖Kg‖F‖φ‖₂)。任一残差超过默认 10⁻⁸ 仍拒绝整组。通过全谱检查后，正根需高于默认 10⁻¹²，下限附近非对角根无法可靠分类则拒绝。升序、相邻相对间隔 ≤10⁻⁶ 同簇，默认跨 k 补齐。请求不足为 Failed，部分根仅供诊断。

QZ 可直接给出齐次 α、β 和复根，适于独立复核。压力例显示极小 β 的相对精度仍需额外证据。产品侧保持托管，不自动转入原生 QZ。另在 SciPy 用 Kg 作正定度量试算 len_100，原式最大残差约 5.25×10⁻¹⁶。该变换不适用于一般不定或奇异 Kg，因此未用作通用路径。

## 对标结果

[逐例结果](refined-results.txt)含状态、有效正根、返回数、请求缺口、漏根、额外根、原式残差、相对误差、MAC、主角及耗时与分配。有效数按候选处置计，失败时均不可发布。漏根与额外根按正根排序、类别和 0.1% 容差逐秩匹配。相对差按比值列出，0.1% 对应 0.001。MAC 以 1−MAC 输出便于读出微小差异，末位可能因舍入略小于零。

### 14 个构造例

- 适用的 10 个谱中，G1 匹配 17 个正根、漏 1、额外 0。GR1 匹配全部 18 个、漏 0、额外 0。Mixed、Singular、Repeated、Near、Truncation、TinyMu 完成。Short、Tension、Unloaded、Floor 因正根不足或没有有效正根仍 Failed。Zero、Complex、IndefiniteK、SmallPivot 拒绝 K，仅记录 QZ 诊断。
- TinyMu 从返回 1/2 变为 2/2，λ=1、10¹⁶，与 QZ 相对差及残差均为 0。Singular 有 2 正、1 负、1 真无穷，有限根最大相对差 5.55×10⁻¹⁶。全构造例配对有限根相对差上限由 1.62×10⁻¹⁴ 变为 6.66×10⁻¹⁵。逐例旧数值见 G1 原报告。
- Repeated、Near 均 k=2 返回 3，跨界簇维数 2/2。最大主角分别从 1.02×10⁻¹⁵、1.37×10⁻¹⁵ 变为 1.10×10⁻¹⁵、1.53×10⁻¹⁵ rad。比较器允许簇内旋转，检查列秩，拒绝漏列、重复列和簇外方向。单根 MAC≥0.999，簇主角≤10⁻⁶ rad。

### 冻结 MATLAB 与独立 DGGEV

原始列主序矩阵共 700 根，其中 660 正、40 负，无复根或无穷根。G1 有效正候选 657，因 3 对超限整组不可发布，共返回 72/82。GR1 有效 660，返回 82/82，漏 0、额外 0。脚本核对所读冻结文件的清单 SHA-256 和字节数。MATLAB 列覆盖官方 50、耦合 12、纯弯全 QZ 前 20 正根。参考振型仅官方 50 个和耦合首根 2 个有冻结数据。全谱模态（含负根）另与 DGGEV 比较。

表中顺序为 G1 → GR1。len_100 的旧误差仅用原始候选。旧版 3 个超限向量未保留，其残差采用 G1 记录。其他残差均取后端与独立复算的较大值。

| 探针 | 有效正候选 | 返回 | 全谱最大相对差对 QZ | 最大原式残差 | 前 k 最大相对差对 MATLAB |
|---|---:|---:|---:|---:|---:|
| len_001 | 76 → 76 | 10 → 10 | 8.15e-14 → 8.28e-14 | 1.97e-16 → 2.80e-16 | 1.55e-15 → 1.33e-15 |
| len_020 | 76 → 76 | 10 → 10 | 3.51e-13 → 3.32e-12 | 9.48e-16 → 9.19e-15 | 5.33e-15 → 4.55e-15 |
| len_029 | 76 → 76 | 10 → 10 | 2.47e-12 → 3.77e-12 | 1.77e-14 → 1.83e-14 | 9.16e-14 → 2.36e-14 |
| len_055 | 76 → 76 | 10 → 10 | 6.25e-11 → 1.08e-11 | 1.91e-13 → 2.10e-17 | 1.26e-11 → 6.46e-11 |
| len_100 | 73 → 76 | 0 → 10 | 1.26e-5 → 2.11e-7 | 3.02e-8 → 3.00e-17 | 7.81e-7 → 2.89e-7 |
| cc_135 | 120 → 120 | 6 → 6 | 6.28e-12 → 1.20e-11 | 4.07e-14 → 2.03e-17 | 7.82e-12 → 7.82e-13 |
| sc_135 | 120 → 120 | 6 → 6 | 1.17e-11 → 5.34e-12 | 5.14e-14 → 2.50e-17 | 2.17e-11 → 2.09e-11 |
| bend_5 | 20 → 20 | 10 → 10 | 1.16e-12 → 9.45e-13 | 1.23e-14 → 9.80e-15 | 1.93e-13 → 1.94e-13 |
| bend_30 | 20 → 20 | 10 → 10 | 2.82e-11 → 8.09e-11 | 2.95e-13 → 8.23e-13 | 6.19e-12 → 2.16e-11 |

GR1 冻结谱最大原式残差 8.23×10⁻¹³（bend_30）。孤立根对 QZ 最大 1−MAC 为 8.64×10⁻¹⁴，完整簇最大主角 1.05×10⁻¹¹ rad。对可用 MATLAB 向量最大 1−MAC 为 1.13×10⁻¹⁴。QZ 对冻结 MATLAB 正根最大相对差 4.01×10⁻⁷。各项均满足现有门槛，部分算例误差较 G1 略大。

| len_100 升序位次 | G1 残差 | GR1 残差 | GR1 λ |
|---:|---:|---:|---:|
| 69 | 3.01788e-8 | 4.40518e-18 | 662783379.595 |
| 73 | 2.01090e-8 | 8.65351e-19 | 2541098735.34 |
| 75 | 1.18793e-8 | 9.08066e-19 | 2821214018.97 |

### 压力例与真实差异

T 的两行为 (1,1)、(1,−2)。K=TTᵀ、Kg=T diag(1,δ) Tᵀ。δ=2⁻⁵² 时全部条目可精确表示。共同缩放 2⁻⁷⁰⁰、1、2⁷⁰⁰ 后，GR1 均返回 1、2⁵²，验证大根的解析方向 (1,−1)。k=1 时仍检查全谱并记录诊断。

原坐标 DGGEV 在未缩放例给出 α≈4.74341649、β≈8.27511384×10⁻¹⁶，残差 2.15×10⁻¹⁶，但 λ≈5.73215×10¹⁵，对解析根相对差 0.2727922，**Failed**。以整数矩阵 3T⁻¹ 对实际输入作精确有理数合同变换后，矩阵为 9I 和 9 diag(1,δ)，DGGEV 相对差为 0。δ=2⁻⁵⁸ 时输入四项都已舍入为 1，秩降为 1。两种 DGGEV 都给出 β=0，GR1 查明零空间维数 1，请求两根时 Failed。

另测混合极小重根与无穷根、弹性缩放放大的弱几何方向、非对角 17 阶证据不足、行列式为 −2⁻¹²⁰⁰ 的下溢反例、缩放丢失条目、载荷下限、非有限项、非对称、严格原式残差、取消及重入。未将拒绝算作求解完成。

## 资源与平台

Windows 10.0.26300 x64，i7-12700，SDK 10.0.115，.NET 10.0.15，Math.NET Numerics 5.0.0 托管 MIT。外部验证使用 Python 3.11.9、NumPy 2.4.6、SciPy 1.17.1、LAPACK 3.12.0，不随产品分发。无新增包或原生 ABI。

冻结探针同一进程对相同输入预热再测一次，记录当前线程托管分配。len_100 从 5.26 ms、251368 B（Failed）到 10.83 ms、693048 B。全基精化增加投影、三角求解和旋转，空间 O(n²)，每轮 O(n³)。精确惯性每个区间端点需一次整数消元，成本还取决于整数位长。

资源例 K=3I−A、Kg=A，A 为路径图邻接矩阵。以解析正弦谱核对全部根，正根 n/2，取前 10。分进程、单线程上限，预热 24 阶，各测一次。GC 指进程累计托管分配增量。峰值工作集含宿主、输入和 JIT。时间仅为单次观测，不能据此推断稳定加速。

| n | G1 → GR1 毫秒 | GC 分配 B | 进程峰值工作集 B | 最大相对误差 | 最大残差 |
|---:|---:|---:|---:|---:|---:|
| 64 | 8.98 → 9.03 | 184016 → 253456 | 78188544 → 77852672 | 2.91e-14 → 6.88e-15 | 2.87e-16 → 2.54e-16 |
| 192 | 91.77 → 86.18 | 1531416 → 2132312 | 79851520 → 80158720 | 5.33e-14 → 1.44e-13 | 2.63e-16 → 2.75e-16 |
| 384 | 575.27 → 518.16 | 6012024 → 8393264 | 86355968 → 88829952 | 1.01e-13 → 6.22e-14 | 2.48e-16 → 2.29e-16 |

```powershell
$env:DOTNET_PROCESSOR_COUNT='1'
foreach ($n in 64,192,384) {
    foreach ($method in "Order$n","RefinedOrder$n") {
        $lines = dotnet test tests/Animusphere.Cufsm.Tests -c Release --no-build --filter "FullyQualifiedName~G.ResourceTests.$method" --logger "console;verbosity=detailed"
        if ($LASTEXITCODE) { throw "Test failed $method" }
        $line = $lines | Select-String 'RESOURCE n='
        if (!$line) { throw "Missing $method" }
        "$method $($line.Line.Trim())"
    }
}
```

6 次均退出 0。此资源谱不触发精化。普通路径保留连续的原式行数据，严格对称时复用缓冲区。预取消返回 Cancelled，后续标量求解成功。库内分解不可抢占，进行中取消延迟、最大工程阶数、大阶精化成本及批量预算 NotRun。

本机无 Linux 或 macOS 执行环境，未推送触发 CI。移植依赖 .NET 10、System.Numerics.BigInteger、Math.FusedMultiplyAdd 和已锁定托管库。跨架构舍入、性能与 QZ 库差异须实跑。一般密集谱的误差、符号与下限检查属于数值判据，未给任意病态矩阵全谱保证。MATLAB 重新导出、全模型组装、工程收敛、分类与正式工程验收 NotRun。

初始沙箱内 `git status` 报 `fatal: this operation must be run in a work tree`。获准访问指定工作树与共享 Git 元数据后复核干净，独占创建并自动关闭删除的探针确认可写。早期标量精确断言暴露 Cholesky 舍入，改用一般对角齐次对后复跑。未修改基准或参考源码，未合并、推送或启动其他任务。
