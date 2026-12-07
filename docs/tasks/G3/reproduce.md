# Animusphere G3 · 独立复现与离线验证指南

## 1. 锁定前置条件

- **工作树与分支**：`D:/00-Code/Animusphere-g3`，分支 `codex/g3`
- **锁定基点**：`alpha2-b-g = d8d649ef9ac256ab18e4cff994fe0268e0683a58`
- **本机已验工具链（Windows x64 `10.0.26300`）**：
  - `.NET SDK 10.0.115`（由仓库根 `global.json` 锁定；运行时 `.NET 10.0.15`）
  - Visual Studio Community 2026 `18.12.1`（MSVC `19.52.37029.0` x64、CMake `4.3.1-msvc1`、Ninja `1.13.2`）
  - 锁定上游源码：`OpenBLAS-0.3.30.tar.gz`（`24,699,801` 字节，SHA-256 `27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d`）
  - 只读 G2 归档（仅用于 179 对批量离线测试与事后核对）：`D:/00-Code/Animusphere-Evidence/G2/8ce38ef`
- **离线运行保证**：`Animusphere.Experiments.G3` 仅依赖 `.NET 10` BCL、已构建的锁定 `Animusphere.Cufsm.dll` 及本地自建 `animusphere_g3_abi_v1.dll`，**运行期完全不需要网络、Python、MATLAB、SciPy 或 FLINT**。

---

## 2. 一键复现（Windows x64）

所有大型中间编译产物与输出均写入仓库外临时目录 `$work`，保持工作树干净：

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location D:/00-Code/Animusphere-g3

# 1. 下载锁定 OpenBLAS v0.3.30 归档到仓库外目录并校验 SHA-256（离线复用已有缓存可跳过下载）
$work = Join-Path $env:TEMP 'Animusphere-G3-recheck'
New-Item -ItemType Directory -Force $work | Out-Null
$tar = Join-Path $work 'OpenBLAS-0.3.30.tar.gz'
if (-not (Test-Path -LiteralPath $tar)) {
    curl.exe -fSL -o $tar https://codeload.github.com/OpenMathLib/OpenBLAS/tar.gz/refs/tags/v0.3.30
}
if ((Get-FileHash -LiteralPath $tar -Algorithm SHA256).Hash.ToLowerInvariant() -ne '27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d') {
    throw 'OpenBLAS tarball SHA-256 mismatch'
}

# 2. 执行完整基线构建/测试 + 原生编译 + G3 隔离构建 + ABI/故障/取消/离线验证 + 三算法对比 + 全量盲测认证
pwsh -NoProfile -File experiments/G3/scripts/run_g3_reproduce.ps1 `
    -WorkDir $work `
    -RepoRoot (Get-Location).Path `
    -G2Archive D:/00-Code/Animusphere-Evidence/G2/8ce38ef `
    -PythonExe "$env:TEMP/Animusphere-G2-725b1e3/env/Scripts/python.exe"
```

---

## 3. 分步 CLI 命令说明（三 RID 通用）

在对应 RID 完成原生库自建后（Windows 用 `build-win-x64.ps1`，Linux 用 `build-linux-x64.sh`，macOS ARM64 用 `build-osx-arm64.sh`），使用同一 `.NET 10` CLI 执行：

```powershell
# 1. 探测供应链清单、SHA-256、离线固定加载与 ABI 版本 0x00010000
dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- `
    probe --native-dir "$work/native-out/win-x64"

# 2. 运行全部 33 项 ABI/故障/取消/崩溃恢复/离线防抢占/小矩阵/boundary.py/CERT 反例验证
dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- `
    verify-abi --native-dir "$work/native-out/win-x64" --fault-dll "$work/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll" --out "$work/results"

# 3. 对比 DSYGVD (op=1)、DGGEVX-N (op=2)、DGGEV (op=3) 耗时（冷启动 + 预热 3 次中位数）、工作区、峰值与残差
dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- `
    compare --native-dir "$work/native-out/win-x64" --repo-root (Get-Location).Path --g2-archive D:/00-Code/Animusphere-Evidence/G2/8ce38ef --out "$work/results"

# 4. 对 Task J 实际组装输入（11 项）、C-R 候选闭口簇（2 项）及 G2 179 对执行盲选在线认证
dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- `
    certify-all --native-dir "$work/native-out/win-x64" --repo-root (Get-Location).Path --g2-archive D:/00-Code/Animusphere-Evidence/G2/8ce38ef --out "$work/results"
```
