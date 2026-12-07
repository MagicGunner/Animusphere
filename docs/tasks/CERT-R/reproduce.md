# CERT-R 独立复现与验证命令

## 1. 基点与环境
- **工作树 / 分支**：`D:/00-Code/Animusphere-cert-r` / `codex/cert-r`
- **签发基点**：`alpha2-b-g` = `d8d649ef9ac256ab18e4cff994fe0268e0683a58`
- **只读外部依赖**：
  - G2 证据归档：`D:/00-Code/Animusphere-Evidence/G2/8ce38ef`
  - Python 环境：`$env:TEMP/Animusphere-G2-725b1e3/env/Scripts/python.exe`（Python 3.11.9, NumPy 2.4.6, SciPy 1.17.1, python-flint 0.9.0, psutil 7.2.2, threadpoolctl 3.8.0）
  - `.NET SDK`：`10.0.115`

## 2. 复现步骤（PowerShell 7）

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location D:/00-Code/Animusphere-cert-r

# 1. 核对分支、基点与白名单
git status --short --branch
git rev-parse HEAD alpha2-b-g
git diff --name-only alpha2-b-g HEAD

$py = Join-Path $env:TEMP 'Animusphere-G2-725b1e3/env/Scripts/python.exe'
$env:OPENBLAS_NUM_THREADS = '1'
$env:OMP_NUM_THREADS = '1'
$env:PYTHONDONTWRITEBYTECODE = '1'
$env:PYTHONUTF8 = '1'

# 2. 复现历史 CERT 在 boundary.py 上的失败（预期退出码 1，输出 Certified 1）
& $py docs/reviews/alpha2/boundary.py

# 3. 使用 CERT-R 重放 boundary.py（预期退出码 0，输出 Certified 2）
& $py experiments/CERT-R/replay_boundary.py

# 4. 运行 48 项 CERT-R 边界/阈值/等号/顺序/尺度/链式簇/显式拒绝/历史反例套件
& $py experiments/CERT-R/test_cert_r.py

# 5. 构建主方案并导出 10 组实际 Task J 原始字节矩阵至外部临时目录
$work = Join-Path $env:TEMP 'Animusphere-CERT-R-recheck'
$jdir = Join-Path $work 'j_inputs'
$out  = Join-Path $work 'run_r'
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet build experiments/CERT/JExporter/JExporter.csproj -c Release
dotnet run --project experiments/CERT/JExporter/JExporter.csproj -c Release --no-build -- (Get-Location).Path $jdir

# 6. 运行 CERT-R 全量盲测（48 测试 + 179 对 G2 + 10 组 Task J 原始字节）
& $py experiments/CERT-R/run_cert_r.py `
    --archive D:/00-Code/Animusphere-Evidence/G2/8ce38ef `
    --j-dir $jdir `
    --out $out `
    --workers 3

# 7. 运行独立事后审计（5 模块 AST 盲选审计 + 179 对对照 + 10/10 Task J 原始字节复核）
& $py experiments/CERT-R/verify_blind_r.py `
    --repo (Get-Location).Path `
    --archive D:/00-Code/Animusphere-Evidence/G2/8ce38ef `
    --j-dir $jdir `
    --out $out
```

## 3. 预期退出码与验收断言

| 步骤 | 命令 | 预期退出码 | 验收断言 |
|---|---|---:|---|
| 原始 `boundary.py` 复现 | `& $py docs/reviews/alpha2/boundary.py` | `1` | `1000000/1000000000001 Certified 1`（历史截断缺陷） |
| CERT-R 重放 `boundary.py` | `& $py experiments/CERT-R/replay_boundary.py` | `0` | `Certified`，`published_count = 2`，完整 2 维簇 SVD 秩比 `> 0.999999` |
| CERT-R 专项与反例套件 | `& $py experiments/CERT-R/test_cert_r.py` | `0` | `48/48` 通过，覆盖 `<`/`=`/`>` 阈值、顺序、共同尺度、链式簇、显式拒绝与 22 项历史反例 |
| 全量盲测运行 | `& $py experiments/CERT-R/run_cert_r.py ...` | `0` | 179 对（167/7/5），10/10 Task J 原始字节全部 `Certified`（含 `J_Box_CC_UniformComp_L3000` 96/0/0、`pub=7`），严格 RFC-8259 JSON |
| 独立盲选审计 | `& $py experiments/CERT-R/verify_blind_r.py ...` | `0` | 5 核心模块 AST 零 I/O 与零算例名通过；179/179 零假阳性/假阴性；10/10 Task J 原始字节残差与簇秩通过 |
