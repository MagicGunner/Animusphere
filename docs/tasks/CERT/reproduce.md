# CERT 独立复核与复现指南

## 1. 环境与只读前置核对

- **仓库工作树**：`D:/00-Code/Animusphere-cert`，分支 `codex/cert`
- **锁定基点**：`refs/tags/alpha2-plan-base^{commit}` = `aaf7ec3584cbba1ca1074bc106249eced41533ae`
- **只读外部依赖**：
  - G2 永久证据归档：`D:/00-Code/Animusphere-Evidence/G2/8ce38ef`（只读，含 `in/*.mat`, `cert/*.npz`, `scored/*.npz`）
  - Python 独立虚拟环境：`$env:TEMP/Animusphere-G2-725b1e3/env/Scripts/python.exe`（Python 3.11.9, NumPy 2.4.6, SciPy 1.17.1, python-flint 0.9.0 / FLINT 3.6.0, psutil 7.2.2, threadpoolctl 3.8.0）
  - .NET SDK：`10.0.115`（由仓库根 `global.json` 锁定）

## 2. 一键复现命令（PowerShell 7）

所有大型中间输出均写入仓库外临时目录 `$work`，不污染 Git 工作树。

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location D:/00-Code/Animusphere-cert

# 1. 核对分支、基点与白名单
git status --short --branch
git rev-parse HEAD 'refs/tags/alpha2-plan-base^{commit}'
git diff --name-only alpha2-plan-base HEAD

# 2. 锁定还原、Release 零警告构建与全量基线测试（270/270）
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build --logger "console;verbosity=minimal"

# 3. 编译隔离 J-01 导出器并导出 10 组真实 Task J 组装矩阵至外部临时目录
$work = Join-Path $env:TEMP 'Animusphere-CERT-recheck'
$jdir = Join-Path $work 'j_inputs'
$out  = Join-Path $work 'run'
dotnet build experiments/CERT/JExporter/JExporter.csproj -c Release
dotnet run --project experiments/CERT/JExporter/JExporter.csproj -c Release --no-build -- (Get-Location).Path $jdir

# 4. 运行最小反例、179 对盲选认证、实际 J 输入及并行/预算/超时/取消压测
$py = Join-Path $env:TEMP 'Animusphere-G2-725b1e3/env/Scripts/python.exe'
$env:OPENBLAS_NUM_THREADS = '1'
$env:OMP_NUM_THREADS = '1'
$env:PYTHONDONTWRITEBYTECODE = '1'
$env:PYTHONUTF8 = '1'

& $py experiments/CERT/counterexamples.py
& $py experiments/CERT/run_benchmark.py `
    --archive D:/00-Code/Animusphere-Evidence/G2/8ce38ef `
    --j-dir $jdir `
    --out $out `
    --workers 3

# 5. 运行独立事后审计（AST 盲选隔离检查 + 179 对逐项对照 G2 离线证书 + J-01 独立有理秩复核）
& $py experiments/CERT/verify_blind.py `
    --repo (Get-Location).Path `
    --archive D:/00-Code/Animusphere-Evidence/G2/8ce38ef `
    --j-dir $jdir `
    --out $out
```

## 3. 预期退出码与关键断言

| 步骤 | 命令 | 预期退出码 | 关键断言 |
|---|---|---:|---|
| 基线构建与测试 | `dotnet restore/build/test Animusphere.slnx` | `0` | 0 警告 0 错误，270 通过 0 失败 0 跳过 |
| 隔离 J 导出器 | `dotnet build & run experiments/CERT/JExporter` | `0` | 0 警告 0 错误，导出 10 组矩阵及 `j_manifest.json` |
| 最小与假阳性反例 | `counterexamples.py` | `0` | 1360 项三矩阵乘积界零违例、6 项 $LDL^T$ 精确惯性一致、22/22 反例通过 |
| 盲测基准与压测 | `run_benchmark.py` | `0` | 179 对：167 `Certified` / 7 `InsufficientRoots` / 5 守卫拒绝；1/2/3 并发结果一致；超时/预算/进行中取消均零发布 |
| 独立事后审计 | `verify_blind.py` | `0` | AST 零文件 I/O 审计通过；179/179 状态与计数匹配、0 假阳性、0 假阴性；最差相对根误 $\le 10^{-3}$、残差 $\le 10^{-8}$、MAC $\ge 0.999$、主角 $\le 10^{-6}\text{ rad}$；J-01 精确块秩 `[28,28,28]` 与 42/42/12 计数获证 |
