# Animusphere V1.0.1 Windows x64 候选验收

最新修订见 [计算失败时的本地矩阵日志](failure-log.md)。上版见 [手动修改截面失效排查与通用弯曲验证](generality.md)。前次修订见 [圆角 C 型钢纯弯与精简菜单](channel.md)。

后续修订见 [12 月 14 日 ST170 纯弯、压弯与界面验收](bending.md)。以下为上一候选的历史记录。

2026-12-12 · 仅限已验算范围内的普通 FSM 线弹性屈曲分析。**A、B 均在 180 秒内完整完成，独立同模型对照通过。ST170 的网格收敛未通过，工程适用性待人工审定。** 原工程、IDE 内 Run 和未验证的平台保留各自的状态。

[运行说明](../../../tools/Reliability/START.md) · [启动入口与 Rider](startup.md) · [独立复算与误差](reference/README.md) · [扫描表](benchmark.csv) · [逐点表](stations.csv) · [修改文件](changes.txt) · [分阶段提交（不含报告自身）](commits.txt)

## 交付身份

- 工作目录 `D:/00-Code/Animusphere-Worktrees/v1.0.1-reliability/Animusphere`。任务书的 Spark 路径不存在，已核实实际主库 `D:/00-Code/Animusphere` 的远程为 `git@github.com:MagicGunner/Animusphere.git`。主库原有 master `725b1e3fdd36cf8fd63d088f6ca36f177f9287b3` 是 P2 预览。为符合仅在 D 盘开发的要求，使用本地独立克隆及分支 `codex/v1.0.1-reliability`，没有在 C 盘创建工作树。未改 master、正式标签和其他任务检出，未推送、合并。
- 基点 `v1.0.0-win-x64` 解引用到 `04c9841c09adbdff8e1a82e10620352938a66aad`，与 V1.0 归档 SOURCE、EXE、DLL 同源。原 ZIP SHA-256 为 `c9789699a2babb4950f8ec4fc71d94af110d29ece8b03b07468bb95380d39f1c`。本地远程跟踪的发布分支 `0cbadd1190707750a49515402c55ebed74c9f1c2` 仅多两份文档变更。
- 候选包 `artifacts/release/Animusphere-V1.0.1-Windows-x64.zip`，80,233,054 字节。SHA-256 为 `c8b7f64ab85d9f8277a245c78de1d822c144eb291b26b292b2670b7d97756f23`。构建提交 `cb40ccbfb1e4f441c851911836df9a6bbe5b8b82` 与包内 SOURCE 和 EXE 的 ProductVersion 一致。后续提交仅增加复验工具、测试和证据。CRC、清单中 348 个文件及清单自身的解压回读全部匹配。
- 解压后直接运行 `Editor/Animusphere.Desktop.exe`。带 .NET 和冻结后端，保留同目录资源、许可与数据。需有 VC++ x64 运行库。用工具栏「计算」执行已准入的分析。通用公开服务仍锁定。

## 扫描与认证

先对发布基点实测，再修改求解器。下表选用同一套计数探针复测基点及最后一次内核变更 `9bfc023b64a149afbecd22d21fd5f87ca03b8e1f`。各配置单独冷进程，串行执行。计时从准备好网格、荷载与波长后开始，含打开求解会话、组装、认证、进程通信和加密，排除启动计时器前的工作和最终测量文件写盘。均为实测单次耗时，受 JIT 和系统负载影响。

- A 为尖角卷边 C121×81×15.5×1，每板 4 段，21 节点。A2 为尖角 C200×100×20×3，亦为 84 阶。B 为闭口 ST170×170×4 外 R40，直段 4、圆角 8，48 节点。R 与 B 同一网格，扫描上限改为 6000 mm。B6 将分段改为 6/6。均用默认钢、+1 MPa 纯压、S–S、m=1。除单点和特别指明外，半波长 40～10000 mm 对数取点，k=10。
- A 的 60 点是初始点。服务另算 32 点，未发现重复波长。B 的 48 点均为提交的真实点。首 k 个有效正根在跨界时补齐整簇，故总模态数可超过 10 倍点数。计数包含同一点因解法升级而增加的原生调用。
- 包内两份可编辑工程默认无结果。在解压 EXE 内打开、实算、发布、选点和解析特征对。A 用时 **6.539 s**，R 用时 **12.740 s**。共 140 点、1419 模态，与扫描表和独立驱动的网格哈希、长度、根、发布残差和簇号逐项相同。

|算例与初始点数|V1.0 秒|V1.0.1 秒|候选实算点 / 模态|候选求解 / 原生调用|
|---|---:|---:|---:|---:|
|A · 8|5.017|4.016|45 / 450|45 / 46|
|A · 20|6.162|4.895|60 / 600|60 / 61|
|A · 48|8.185|6.367|82 / 820|82 / 85|
|A · 60|10.007|7.273|92 / 920|92 / 95|
|B · 8|58.446|3.313|8 / 83|8 / 8|
|B · 20|118.875|8.459|20 / 207|20 / 20|
|B · 48|180.080 超时，已算 44 点|13.698|48 / 497|48 / 48|
|R · 48|180.064 超时，已算 47 点|13.415|48 / 499|48 / 48|
|B6 · 48|NotRun|36.519|48 / 497|48 / 50|
|A2 · 60|NotRun|6.954|94 / 940|94 / 94|

V1.0 的 B 在 180.080 秒中断，开始第 45 点，完成 44 点，触发 52 次原生调用。457 个已算模态仅用于故障诊断，未发布整条曲线。首次基线另测 A 为 9.065 秒，B 在 180.052 秒完成 43 点后超时。相同条件下未复现 A 历史超时。候选 A 的主对比耗时下降约 27.3%。B 的基点未完成，无法给出完整扫描加速比。B6 在 8891.602 mm 首次残差超限，经历 DGGEVX 和 Ball288，后者耗时 22.580 秒。该组超过 30 秒目标，仍满足 180 秒预算。

### 代表性阶段耗时

单位为 ms，以下均为累计实测。单点在 303.219 mm，走固定点诊断路径，包含冷启动开销。A 的单点本次变慢，批量摊销后的点耗时中位数从 97.80 降至 69.02 ms。B 候选中位数为 260.45 ms。

|配置|总计|组装|原生特征求解|正根筛选|双侧残差含宿主|边界补簇|区间包围|惯性|全基秩 / 发布簇核验|求解认证往返|
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|A 单点 V1.0|616.01|27.31|2.85|0.91|12.70|4.25|27.60|31.52|26.88 / 7.37|338.26|
|A 单点 V1.0.1|698.55|23.80|2.25|0.91|21.39|5.79|27.54|25.51|10.15 / 9.47|350.17|
|B 单点 V1.0|1329.55|25.73|16.17|0.86|21.63|4.27|129.51|192.18|310.74 / 10.91|1030.25|
|B 单点 V1.0.1|897.01|32.85|12.36|0.97|25.47|5.19|61.36|82.75|88.73 / 12.19|614.40|
|A 整扫 V1.0|10007.00|55.70|169.30|5.90|171.25|28.20|877.33|1671.52|1961.68 / 121.72|9414.45|
|A 整扫 V1.0.1|7272.61|53.23|171.44|5.01|161.40|24.02|551.05|757.68|647.65 / 148.96|6698.61|
|B 整扫 V1.0 超时|180079.52|93.67|720.78|3.62|497.05|27.10|4056.23|9834.85|16455.36 / 271.95|167470.30|
|B 整扫 V1.0.1|13698.48|77.87|525.48|3.77|325.22|28.45|2137.29|3403.77|3829.92 / 250.42|13236.77|

往返覆盖求解、工作进程认证和通信。区间、惯性、残差、秩检查属于内部计时，部分嵌套，不能再与往返或 Ball288 直接求和。超时行的总计含在途点，其余阶段与工作进程峰值仅统计已回传点。D 在准入前没有组装矩阵，阶数为拓扑推算值，其余逐点表记录实际约化维数。扫描表按字节列出宿主和工作进程各自的工作集峰值及后者的 Job 提交峰值。A 候选为 75.1、75.6、173.1 MiB，B 为 75.2、95.2、192.7 MiB，峰值时刻可能不同。

[扫描表](benchmark.csv)还列出单点与固定 8 点的 k=1、3、5、10。单点、k<10、`fixed` 和 `off` 经过底层组装与认证，但绕开桌面服务准入和自动加密，统一为 DiagnosticOnly。`off` 仅在隔离副本中关闭边界后续近根链的向前扩展，保留重叠不可拆簇。固定 8 点开启 / 关闭分别为 A 1.138 / 1.333 秒和 B 2.806 / 3.160 秒，模态数各为 80 和 83。没有据此推断关掉补簇可加速。单点 B 的第 10、11 根在该诊断开关下仍属同一不可拆簇，所有正式结果均完整补簇。

## 关键问题、证据和边界

### 1. 84 / 192 阶及超时

B 的基点在约 3473.921 mm 起频繁遇到双精度区间无法判定根簇边界。已完成的 44 点中，6 次 Ball288 就占 131.848 秒，原生调用合计仅 0.721 秒。A 的主要可减成本来自全基秩检验和稠密认证。未找到 A 历史输入，不能将 B 的原因套给 A。

1. 每个新波长均需变化的 K、Kg。单纯压缩每点一次组装，预载和可变载分开组装时核对 K 一致。几何、连接及应力可在输入不变时复用，组装占比很小，未引入跨工况矩阵缓存。去掉散列逐元素小块写入，分块 SIMD 保持各元素求和次序，Jacobi SVD 改为连续列，仅在左右基为同一数组时复用结果。
2. 保留全谱。实际检查矩阵尺寸、有限性、对称性和正定证据，严格对称、K 正定时求 Kgφ=μKφ，按 λ=1/μ 还原。没有直接求逆 Kg。保留 DGGEVX、原坐标左右残差、惯性、列秩、计数守恒及精确区间边界审查。仅求部分谱无法沿用这些完整性证明。
3. 仅在严格对称一级路径出现边界歧义时，用同一全基和 TwoSum、FMA 余项重新包围三重积一次。要求重数、列类别、边界和发布值区间归属均符合原要求，仍不确定就升级高精度。B 重包围 10 次，无 Ball288。G3-R 托管认证器版本 2.0.1，原生 DLL 与 V1.0 一致。未调低阈值，独立 QZ 属于离线对照。
4. 同次扫描按波长去重，每点均实算并认证。手工加密会为新回执重算既有点。旧版短开口扫描没有统一服从桌面截止时间，现统一限制在 180 秒内，并服从更短测试时限。超时及取消记录已完成数与在途波长，不发布本次不完整结果。未做断点续跑。

### 2. 无正根和状态

派生 T 采用闭口 ST170、t4、直段 1、圆角 2、48 阶、N=−30000 N、Mx=1000 N·mm 等比例加载。压正拉负。48 个点各自的全部 48 根均为负，0 个正根，0 个可选模态，**不应生成屈曲曲线**。无证据表明此例有有效正根被滤掉或因残差、根簇审查被拒。此前服务只给出 Completed，容易误读。

- 比例路径由 λ 同时放大 N、M。固定轴力路径先认证预载在倍率 1 的稳定性，再解 (K−Kg固定)φ=λKg可变φ，N 保持初值。初始稳定性不能判明时不进入后续放大求解。
- 结果按执行状态、点状态、收敛和分类分别表达。Completed 表示流程结束，部分点有模态时给出 K2.Partial，全无正根给出 K2.NoPositiveRoot，区分 InitialCritical、InitialUnstable、InitialIndeterminate、Uncertified 和混合无认证结果。未评估收敛保留 NotEvaluated，外部网格对照不通过单列。容量拒绝、K2.BatchTimeout、K2.Cancelled 与 cFSM NotSupported 分别处理。
- 有全谱时，K2.RejectedColumns 按预载或可变载、半波长、run、原始列区间追溯负值、非有限、零阈值附近或正根前缀不足。没有可信全谱时，K2.SpectrumRefused 只给矩阵块、解法、重试和拒绝原因。未认证的数值不回填到曲线。原 48 点工程缺失，该历史个案根因仍为 Blocked / NotRun。

### 3. 1222.15 MPa

在重建的 B 模型精确输入 303.219 mm，第一模态 λ=1222.15044633745，冻结 CUFSM 为 1222.15044633749，相对差 3.75×10⁻¹⁴，右残差 7.93×10⁻¹⁸，MAC 约 1。参考压应力为 1 MPa，弹性临界应力等于 λ×1 MPa，未将 fy 加入刚度或修正根值。

R 的第 20 点 303.21903255 mm 是内部离散谷。加密后谷点约 308.532 mm、1221.932 MPa，103.291 mm 还有约 1205.529 MPa 的更低谷，右端仍下降。不能拿所选点代表控制值。192 阶相对外部 672 阶在 303.219 mm 高 1.790%，网格收敛未通过。详见[独立复算](reference/README.md)的几何积分、单位、902 组候选搜索、逐根与网格记录。原始文件缺失，重建无法证明原工程身份。

### 4. 容量与网格

原固定分段没有按开闭口拓扑和纵向项数约束。现在显示实时阶数及上限，预设按每节点 4 自由度和项数推荐，提示粗细网格的风险。D 为 C200×100×20×3 R6，8/8 对应 5×8+4×8+1=73 节点，292 阶。两次候选拒绝均在组装前，0 次调用。点击标准方案可改为 5/5、184 阶。保留逐区自定义，不自动降密。闭口 ST170 的标准按钮为 6/6，和示例 4/8 的阶数相同，网格不同。

生产保持 **240 阶**。按已有[容量验收](../../tasks/K/V1-Integration/ACCEPTANCE.md)，隔离托管 G1 在 600 mm、512 阶曾用 31.96 秒及峰值提交 204.3 MiB，9000 mm 的 384、512 阶均达 120 秒截止。冻结原生后端尚无 240 阶以上的签署，不能据此扩容。本轮新 512 阶试验 NotRun。

### 5. cFSM 与模态

旧界面可能先报预算而掩盖圆角不支持。现在优先显示几何与拓扑原因，普通 FSM、普通振型、人工标注仍可用。圆角和闭口保持未分类。已验 cFSM 分解为等翼缘尖角卷边 C 预设，h=100～180、b=50～100、d=12～25、t=0.8～2 mm，b/h=0.30～0.85、d/b=0.12～0.35，五块板各 3～6 等分，全自由节点，默认各向同性钢 E=210000 MPa、ν=0.3，S–S、m=1，半波长 40～10000 mm，最多 108 点，归一化纯压或正 Mx 纯弯、无预载。还须通过[网格身份](../../../src/Animusphere.Cufsm/Analysis/K2VerificationDomain.cs)与完整簇等检查。L/D/G 参与度仅描述已选普通模态。独立约束子空间临界值未实现，NotRun。

### 桌面入口

骨架提示可追至历史提交，现场进程的精确路径未留存。解决方案的唯一 WinExe 为正式 Desktop，已提供共享运行配置和原生后端准备脚本。新建工程使用闭口 ST170、4/8、7 个半波长的可算纯压起点，保留旧工程和批处理模板。新建窗口已显示 192/240 与准入通过。Rider 2026.3.1 已打开专项解决方案、识别 3 个项目和 SDK。激活 Run 时窗口失败，随后系统锁屏，IDE 直接运行 **Blocked / NotRun**。未据此推定用户已有会话的默认项已改。详见[入口核查](startup.md)。

## 复验和遗留项

2026-12-12，Windows x64 10.0.26300，.NET SDK 10.0.116，PowerShell 7.6.9，Python 3.11.2，Git 2.52.0.windows.1，MATLAB R2025b。N2 原生 ABI v1 DLL 的 SHA-256 为 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。

|检查|结果与证据|
|---|---|
|锁定还原、Release、xUnit、win-x64 自包含发布|各退出 0。0 警告，0 错误，425/425，跳过 0。发布另核对原锁文件的依赖散列和 N2 清单。见 `artifacts/release/evidence/commands.jsonl`、`B-Windows.trx`|
|数学内核、网格和圆角 cFSM|3 个脚本退出 0。精确有理数检查 2520 项包围界，8940 个乘法结果逐位一致，26 个 SHA 检查。92 种网格选项，圆角已保存的 60 点及模态、未分类原因和人工入口通过|
|解压 EXE|下列 5 个验证入口均退出 0。桌面实际渲染、冻结数据流 1000 特征对 / 76000 自由度、两份输入工程、选点绑定与后端检查通过|
|加载与错误恢复|11 组覆盖纯压、正负弯、固定 N 零值及压弯拉弯、比例 N/M 两种轴力符号、混合有效性、初态不确定和全拉。另验精确临界、旧结果失效、超时、取消、预算拒绝、保存重开。自适应 80 点，手工加密后 82 点|
|独立 CUFSM / QZ|退出 0。冻结 `ab449cef8d05bb489df591d2e5b4e74571a793f5` 只读归档。189 次实算、1927 模态、246 二重簇。最大相对差依次为 8.542×10⁻⁷、3.966×10⁻⁷，最大左右残差 6.246×10⁻¹⁵，最小 MAC 0.999999999998925。原版另验 157 点、1607 模态。独立对照未覆盖 A2、B6 和全部加载组合|
|原项目与平台|开口 ST170 算例 C、历史 84 阶超时、历史 48 点无根、历史 1222 读数对应原工程均缺失，Blocked / NotRun。保留既有失败和冻结证据。干净离线 Windows、macOS、Linux、工程设计适用性均 NotRun|

### 重跑命令

在专项根目录用 PowerShell 7 运行。运行名须为新目录。基准仅向隔离源码副本注入计时探针，服务失败与进程退出码分开判断。下列 `before`、`final` 为已有证据目录名，重跑时换用新名称。正式标签源和内核复验源均固定到提交。单测一个配置时可将 candidate 改为 `B-48-10-on`。独立 MATLAB 复算见[参考命令](reference/README.md)。

```powershell
$env:DOTNET_ROOT = 'D:/00-Code/Animusphere-Toolchain/dotnet'
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$native = 'D:/00-Code/Animusphere-Evidence/releases/Animusphere-V1.0-Windows-x64/Editor/native/win-x64'
python tools/Reliability/build.py before $native v1.0.0-win-x64
python tools/Reliability/run.py before baseline
python tools/Reliability/build.py final $native 9bfc023b64a149afbecd22d21fd5f87ca03b8e1f
python tools/Reliability/run.py final candidate
python tools/Reliability/summarize.py artifacts/before artifacts/final artifacts/summary
```

以下发布流程使用新的 `artifacts/recheck`。本次实测输出为 `artifacts/release`。复测依赖本机 N2 归档和圆角试验文件。脚本打包内容包含两份工程与使用说明，ZIP 时间戳等元数据可能影响重建散列。

```powershell
$base = Join-Path $PWD 'artifacts/recheck'
$env:TEMP = $env:TMP = (New-Item -ItemType Directory -Path "$base/temp").FullName
$out = "$base/Animusphere-V1.0.1-Windows-x64"
$ev = "$base/evidence"
pwsh -NoProfile -File scripts/Publish-BProductionWin64.ps1 -Output $out -Evidence $ev -Revision cb40ccbfb1e4f441c851911836df9a6bbe5b8b82
pwsh -NoProfile -File tools/Reliability/Startup/Make-Examples.ps1 -DesktopDirectory "$out/Editor" -Destination "$out/examples"
pwsh -NoProfile -File tests/Reliability/MeshPresets.ps1 -DesktopDirectory "$out/Editor"
pwsh -NoProfile -File tests/Reliability/VerificationMath.ps1 -DesktopDirectory "$out/Editor"
pwsh -NoProfile -File tests/Reliability/RoundedCfsm.ps1 -DesktopDirectory "$out/Editor" -Project 'D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/example/trial.animusphere'
python tools/Reliability/package.py $base
$unpacked = "$base/readback"
foreach ($check in 'v101-examples','k2-r3-integration','k2-r3-adaptive','b-production','product') {
    $params = @("--verify-$check")
    if ($check -eq 'v101-examples') { $params += "`"$unpacked/examples`"" }
    $params += "`"$ev/unpacked-$check`""
    $job = Start-Process -FilePath "$unpacked/Editor/Animusphere.Desktop.exe" -WorkingDirectory $unpacked -ArgumentList $params -WindowStyle Hidden -Wait -PassThru
    if ($job.ExitCode) { throw "$check exit $($job.ExitCode)" }
}
python tools/Reliability/summarize.py artifacts/before artifacts/final artifacts/summary "$ev/unpacked-v101-examples"
python tools/Reliability/Reference/compare_scan.py artifacts/reference/final artifacts/final
git diff --check v1.0.0-win-x64 HEAD
git status --short --branch
```
