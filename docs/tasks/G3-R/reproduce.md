# Animusphere G3-R · N2 独立复现与验证命令

## 1. 锁定前置条件

- **工作树 / 分支**：`D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r` / `codex/g3-r`
- **签署基线**：`d8f8ef602e5e1f96e194240f9c55e3b7224788e0`
- **锁定工具链（Windows x64）**：
  - `.NET SDK 10.0.115`（匹配仓库根 `global.json`）
  - G3 原生库目录：`$env:TEMP/Animusphere-G3-build/native-out/win-x64`（若未缓存，按 [G3 复现文档](../G3/reproduce.md) 先运行 `experiments/G3/native/build-win-x64.ps1 -WorkDir $env:TEMP\Animusphere-G3-build -BuildFaultFixture`）
  - G2 只读归档：`D:/00-Code/Animusphere-Evidence/G2/8ce38ef`
  - 独立 Python 事后审计环境：`$env:TEMP/Animusphere-G2-725b1e3/env/Scripts/python.exe`（仅用于离线事后核对，G3-R 运行期零依赖 Python/FLINT/MATLAB）

---

## 2. 一键完整复现（PowerShell 7）

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r

# 核验工作树、分支与相对基线白名单
git status --short --branch
git rev-parse HEAD
git diff --name-only d8f8ef602e5e1f96e194240f9c55e3b7224788e0 HEAD

# 执行全量复现（生产主方案构建+292测试、G3-R构建、ABI探针、33项ABI/故障回归、
# 11项原语/边界/显式拒绝+9缺口盲跑、全量179 G2+11 Task J+2 C-R、独立Python盲选与事后审计）
pwsh -NoProfile -File experiments/G3-R/run_g3r_reproduce.ps1 `
    -WorkDir (Join-Path $env:TEMP 'Animusphere-G3-R-n2-recheck') `
    -NativeDir (Join-Path $env:TEMP 'Animusphere-G3-build/native-out/win-x64') `
    -FaultDll (Join-Path $env:TEMP 'Animusphere-G3-build/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll') `
    -RepoRoot (Get-Location).Path `
    -G2Archive 'D:/00-Code/Animusphere-Evidence/G2/8ce38ef' `
    -PythonExe (Join-Path $env:TEMP 'Animusphere-G2-725b1e3/env/Scripts/python.exe')
```

---

## 3. 分步验收命令与预期断言

| 步骤 | 命令 | 预期退出码 | 关键断言 |
|---|---|---:|---|
| 1. 主方案回归 | `dotnet restore Animusphere.slnx --locked-mode; dotnet build Animusphere.slnx -c Release --no-restore; dotnet test Animusphere.slnx -c Release --no-build` | `0` | `0 警告，0 错误`，`292/292` 测试通过，生产代码与锁文件零改动 |
| 2. G3-R 构建与探针 | `dotnet build experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release` 及 `probe --native-dir ...` | `0` | `0 警告，0 错误`，ABI `0x00010000`、SHA-256 与 Win32 Job Object 探针通过 |
| 3. 33 项 ABI/故障回归 | `dotnet run --project ... -- verify-abi --native-dir ... --fault-dll ... --out $work/abi` | `0` | `33/33` 通过，`0` 失败（含离线防抢占、崩溃恢复、`<1s` 强杀取消、`boundary.py` 与 CERT 反例） |
| 4. 原语/边界与 9 缺口 | `dotnet run --project ... -- verify-g3r --native-dir ... --repo-root . --g2-archive ... --out $work/gaps` | `0` | `11/11` 原语/边界/等号/尺度/链式簇/显式拒绝通过；9/9 缺口全部 `CertifiedFullSpectrum`（原 `J_Box_CC` `96/0/0` `pub=7` 全谱秩 `96/96`） |
| 5. 全量盲测认证 | `dotnet run --project ... -- certify-all --native-dir ... --repo-root . --g2-archive ... --out $work/full_run` | `0` | Task J `10/10` 原对 + `1` 对称对照通过；C-R `2/2`（`pub=7`）通过；G2 `179` 对 `167/7/5`（`0` 剩余拒绝） |
| 6. 独立盲选与事后审计 | `& $py experiments/G3-R/audit_g3r.py --repo . --archive ... --full-run ... --gaps-run ... --abi-json ...` | `0` | 5 核心 C# 文件静态零 I/O 零算例名；`179/179` SHA 吻合、`0` 假阳性、`0` 计数差；全部 167 项 `rel <= 1e-3`、`MAC >= 0.999`、`angle <= 1e-6 rad`、`res <= 1e-8` |
