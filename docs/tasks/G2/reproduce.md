# G2 独立复核入口

Windows 10.0.26300 x64，i7-12700，PowerShell 7.6.9，Git 2.51.2，SDK 10.0.115，.NET 10.0.15。Python 3.11.9，NumPy 2.4.6，SciPy 1.17.1，LAPACK 3.12.0，python-flint 0.9.0 / FLINT 3.6.0，psutil 7.2.2，threadpoolctl 3.8.0。MATLAB 26.2.0.3386108 R2026b，MKL 2025.3，LAPACK 3.12.1。见[库哈希](libs.json)。未使用环境中额外安装的 mpmath 1.4.1。

## 优先复核现有证据

从 G2 根启动 PowerShell。仓库外原始文件在本次用户的临时目录，非永久归档。总计 1037 个文件、734992472 字节。[文件清单](files.csv) 是本次字节摘要，MAT 时间戳、计时和分配量不要求异机一致。CSV 中 K、G、node、elem 为行主序 little-endian binary64 的数值 SHA-256。不要重新覆盖原始数据。不要使用 Python `-O` 或设置 `PYTHONOPTIMIZE`，复核使用断言。

```powershell
Set-Location D:/00-Code/Animusphere-g2
git status -sb
git rev-parse HEAD
git diff --check 725b1e3 HEAD
$p = Join-Path $env:TEMP 'Animusphere-G2-725b1e3'
$py = "$p/env/Scripts/python.exe"
$g = 'experiments/G2'
$env:OPENBLAS_NUM_THREADS = '1'
$env:OMP_NUM_THREADS = '1'
$env:DOTNET_PROCESSOR_COUNT = '1'
$env:PYTHONDONTWRITEBYTECODE = '1'
$env:PYTHONUTF8 = '1'
$ErrorActionPreference = 'Stop'
foreach ($r in Import-Csv docs/tasks/G2/files.csv) {
    $path = Join-Path $p $r.path
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $r.sha256) { throw $r.path }
}
& $py "$g/audit.py" "$p"
& $py "$g/explain.py" "$p"
& $py "$g/audit.py" "$p" --strict-reference
```

每步检查 `$LASTEXITCODE`。前两项退出 0，严格入口退出 **1**，保留 4 个 R40 八根流程向量秩失败。非严格入口也明确打印它们，允许对同一输入另一条 MATLAB 全谱路径做分层诊断。`audit.py` 验输入、解析例、全部可完成谱的逐根区间、簇间隔和发布序列。它调用 N 的独立插值程序核对原箱形所有区间。`explain.py` 只分析保存的向量及变换。

N2 可复制原始文件至另一个仓库外目录，只运行 `report.py` 重建逐对检查，再运行 `archive.py`、`audit.py` 和 `explain.py`。另应自己从原始 K/G、左右列复算，不以 G2 输出当作预期。C-R 的新候选尚未作为预期读入。两项闭口 ID 沿用 C 命名，附 raw/integral 来源，直角箱形 R=I 已在 N 导出器中断言。保留六根、八根、全谱、完整边界簇及同一 DOF 次序，便于按原 ID、网格、单位、矩阵数值哈希与 C-R 对齐。

## 无本次缓存时从头独立生成

只在全新的仓库外目录执行，沿用上述单线程设置，核对只读两树哈希与状态。原 MATLAB 固定 `ab449cef8d05bb489df591d2e5b4e74571a793f5`，pyCUFSM 固定 `7e5a25aedff60ea23d76cd64f3d82bede43131fe`。下列命令只在临时归档编译基线及输出现有求解器的测试适配器，不新增 .NET 原型项目。外部数值包只进临时环境。默认脚本面向本机 Windows wheel 和 Windows MATLAB 的 memory 接口。

```powershell
git -C D:/00-Code/cufsm-git rev-parse HEAD
git -C D:/00-Code/pyCUFSM rev-parse HEAD
$PSNativeCommandUseErrorActionPreference = $true
$p = Join-Path $env:TEMP ("Animusphere-G2-" + [guid]::NewGuid())
New-Item -ItemType Directory "$p/base"
python -m venv "$p/env"
$py = "$p/env/Scripts/python.exe"
& $py -m pip install --only-binary=:all: numpy==2.4.6 scipy==1.17.1 python-flint==0.9.0 psutil==7.2.2 threadpoolctl==3.8.0
git archive --format=tar -o "$p/base.tar" 725b1e3fdd36cf8fd63d088f6ca36f177f9287b3
tar -xf "$p/base.tar" -C "$p/base"
Push-Location "$p/base"
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build
dotnet test Animusphere.slnx -c Release --no-build --filter 'FullyQualifiedName~ReciprocalTests.ConstructedPencil' --logger 'console;verbosity=detailed' > "$p/cases.log"
Pop-Location
& ./benchmarks/matlab/run_export.ps1 -OutputDir "$p/export" -WorkDir "$p/copy" -KeepWorkDir
matlab -batch "restoredefaultpath; addpath(fullfile(pwd,'tests','Animusphere.Cufsm.Tests','N')); observe_box('$p')"
matlab -singleCompThread -batch "restoredefaultpath; addpath('$g'); samples('$p')"
```

C 的隔离观察副本加载 analysis 和 helpers，验证 stripmain 的实际路径。直角闭口和 R40 用 twister 种子 0。R40 不调用存在主轴符号歧义的应力入口。运行前后两参考树干净。`samples.m` 的首次试跑单元列缺材料列，退出 1，已修正为 ID、起终节点、厚度、材料号五列。修正后 136 份 MAT 全部落盘，但 MATLAB 批处理长期未退出。核对 PID、命令行、完整文件和读回结果后只终止本次进程，**退出 1 / 0xffffffff**，不记为正常退出。原因未确定。保留日志与文件，未重新生成。输入准备首次过早启动，被样本数断言阻止，旧部分输出留在临时目录。成功的准备读取全部文件，后续逐项校验 K/G、R、项集、圆角及应力积分。

```powershell
& $py "$g/inputs.py" "$p"
& "./$g/managed.ps1" "$p"
matlab -singleCompThread -batch "restoredefaultpath; addpath('$g'); matpaths('$p')"
& $py "$g/drivers.py" "$p" D:/00-Code/pyCUFSM
& $py "$g/reference.py" "$p"
& $py "$g/report.py" "$p"
& $py "$g/archive.py" "$p"
& $py "$g/checks.py" "$p"
& $py "$g/explain.py" "$p"
& $py "$g/audit.py" "$p"
& $py "$g/audit.py" "$p" --strict-reference
```

锁定还原、Release 构建（零警告/错误）、基线测试（220 通过、零跳过）、构造例导出、C 隔离导出、N 三项观察、两后端适配器测试（1 通过）均退出 0。两托管实现逐输入预取消检查。全谱 MATLAB 批处理、原生驱动、准备完成后的比较和诊断均退出 0，最后的严格入口按当前失败退出 1。以前一版认证器只有两项积分轴压未能逐根隔离，恢复后仅补算这两项，失败信息留在 cert 的 errors 和原 cert.log。初版对称化变化小于 10⁻³⁰ 的猜测被断言否定，初测退出 1，复核仍打印 Failed。统一工程门槛没有变化。工作树初始受沙箱限制，获准执行后核对干净且 HEAD 与基点一致。

## 文件与字段

代码在 [experiments/G2](../../../experiments/G2/)。所有输出只写指定的外部工作目录。报告内另外保存 [原始文件哈希](files.csv)、[验收记录](checked.txt)、[诊断测试](checks.txt) 和 [变换记录](explain.txt)。

|外部文件|内容|
|---|---|
|samples、三个顶层 MAT、in|原始矩阵、样本节点/应力/单元/材料/项集、MATLAB 输出及统一行列。in 的 count 为相同请求数。原构造例从测试日志只取输入，预期另取解析谱。|
|managed.jsonl|358 条历史后端实际发布、检查池、处置、向量、残差和诊断。历史实现未公开 α/β、左列、部分拒绝列和逐步变换。原样保留缺失。|
|matlab/*.mat|强制 QZ 的根和左右列、SM 的原始根及右列、保留索引、收敛标志。MATLAB 此接口不提供齐次量。|
|drivers/*.npz|按方法前缀存原始 α、β 和左右列，VX 的 ILO/IHI、LSCALE/RSCALE、平衡范数、RCONDE/V。VX 内部恢复原坐标。DSYGVD 存共同指数和对角尺度，α=1、β=μ。py 路径存普通商、原始列、布尔筛选和实际选中列。|
|cert/*.npz|原坐标左右列、根、含重数的区间、方法、失败尝试、进程峰值。mu 为倒数根，lam 为荷载因子。区间取外包围的可打印精度。|
|scored/*.npz|逐根类别、残差、筛后序列、全谱排序、参考簇切片和研究发布的值/向量。未通过输入不含 published。|

- `scores.csv` 中 pos、neg、floor、inf、complex、invalid 为原始池计数，inf 只是候选。pool 是满足相应正根筛选的数量，ret 是实际前缀数。G1 的未决候选保留原报告商，不能据此判断核。MATsm 的 pool 按统一正根口径，实际输出看 ret。全谱先排序，实际发布顺序逐项检查。低根通过单独不授权发布。full/low 中只有完整字符串 Pass 算通过。空白表示无数据或不适用，未提供的条件估计、左列等不填零。
- 原式残差用向量 2-范数和矩阵 Frobenius 范数，分母 `(‖K‖F+|λ|‖G‖F)‖φ‖₂`。共同幅值缩放后用等价齐次式，左列检查转置共轭，核检查 Gφ。G 全零的无穷残差未定义。门槛 10⁻⁸，相对根差 ≤0.001，正根 >10⁻¹²。官方平移以 1 in、闭口以 1 mm、转角 1 rad 为单位，其余同输入单位基。官方保留原 kip/in/ksi、半波长和原材料。闭口 S-S 200 mm 为半波长，三项例为实长。构造例无量纲。
- 成簇间隔 ≤10⁻⁶ 倍较大模值。孤立 MAC≥0.999，loss=1−MAC。簇列归一后 SVD 验秩，最小/最大奇异值比须高于 10⁻¹²。两正交基 A、B 的最大主角按 `asin(‖B−AA*B‖₂)` 求，门槛 10⁻⁶ rad。对齐由排序和参考簇决定，不靠删除难配列。`inventory.csv` 的 Enclosed 是计数和研究求解状态，mat/pub/qz 分列参考对标。
- pyCUFSM 只执行 hash 锁定的 `fsm.py` 第 390–443 行，注入相同约化 K/G，保留两矩阵平均、SciPy eig、放宽规则及原截断。MATsm 同样隔离求解环节。未复跑 Python 组装或 Cython，不提交其源代码。见[源代码对照](../../reviews/p2/sources.md)。
