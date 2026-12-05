# Animusphere · Task C-R 闭口截面重根簇补充导出工具

本目录包含任务 C-R 的可复现隔离导出、重复性比对与辅助验证脚本，用于补充任务 N 在两项闭口轴压基准中发现的“第 6/7 根重根簇被 `neigs = 6` 截断”问题：

- `ssUniformCompressionA200mm`（`S-S`，半波长 `a = 200 mm`，`m = [1]`，32 DOF）
- `ccUniformCompressionL3000mmM123`（`C-C`，实长 `L = 3000 mm`，`m = [1, 2, 3]`，96 DOF）

## 原则与边界

1. 原始参考仓库 `D:\00-Code\cufsm-git`（锁定提交 `ab449cef8d05bb489df591d2e5b4e74571a793f5`）和 `D:\00-Code\pyCUFSM`（`7e5a25aedff60ea23d76cd64f3d82bede43131fe`）全程保持只读。
2. 既有 71 份冻结基准及 `benchmarks/fixtures/manifest.json`（SHA-256 `ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94`）绝对不修改。
3. 每次运行均在仓库外的临时目录通过 `git archive` 生成两轮完全独立的隔离副本（Run 1、Run 2），分别验证无补丁原版（`orig_copy`）与只读观测副本（`obs_copy`）完全一致，并对比两轮重复导出的字节与数值差异。
4. 产出的 `benchmarks/supplements/CR-v1/` 明确标记为 `CandidatePendingN2Review`（候选补充基准），等待任务 N2 独立复核后再决定是否晋升。

## 目录内容

- `run_cr_export.ps1`：一键隔离导出与两轮重复性核验入口。
- `export_cr_supplement.m`：MATLAB `-batch` 导出核心。读取冻结 `closed_box.json` 原输入，先重放 `neigs = 6`，再递增至 `7, 8, 9` 跨越并核定第 6/7 根重根簇，并执行 MATLAB 全谱 `eig(..., 'chol')` / `eig(..., 'qz')`、原矩阵残差、$D_4$ 90° 旋转对称性证明与子空间主角计算。
- `verify_cr_auxiliary.py`：使用独立 SciPy `eigh` / 原始 QZ 诊断、$D_4$ 群对称性检验及只读 `pyCUFSM` 交叉核查（不将 `pyCUFSM` 作为真值）。
- `finalize_cr_manifest.py`：纯 Python 标准库清单生成器，核验旧 71 文件哈希、对比 Run 1 vs Run 2、建立新旧 ID 一对多映射并写入候选 `manifest.json`。

## 复现命令

导出到仓库外全新临时目录进行独立验证（默认安全模式）：

```powershell
pwsh -NoProfile -File benchmarks/matlab/CR/run_cr_export.ps1 `
    -CufsmRoot "D:\00-Code\cufsm-git" `
    -PyCufsmRoot "D:\00-Code\pyCUFSM" `
    -PythonPathExtra "$env:TEMP\animusphere-cr-pylibs"
```

更新候选补充目录 `benchmarks/supplements/CR-v1/`（仅允许写入该白名单路径）：

```powershell
pwsh -NoProfile -File benchmarks/matlab/CR/run_cr_export.ps1 `
    -CufsmRoot "D:\00-Code\cufsm-git" `
    -PyCufsmRoot "D:\00-Code\pyCUFSM" `
    -OutputDir "D:\00-Code\Animusphere-c-r\benchmarks\supplements\CR-v1" `
    -AllowRepoOutput `
    -PythonPathExtra "$env:TEMP\animusphere-cr-pylibs"
```

若本机未安装 SciPy，可附加 `-SkipAuxiliarySciPy` 仅运行隔离 MATLAB 与标准库清单校验。
