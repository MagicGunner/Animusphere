# Animusphere · FC-B 分类基准前置准备导出工具

本目录包含 **FC-B 分类基准前置准备** 的可复现隔离导出脚本、独立纯 Python 校验脚本与一键运行入口。

## 治理与范围声明

1. **前置条件状态**：截至生成日，正式任务书 `docs/agents/FC-B.md` 尚未发布，且上游研究任务 FC（`D:/00-Code/Animusphere-fc` @ `72267e76a9d9963efde9f77daab6a39bd73636db`）尚未完成 Codex 独立审查。
2. **本轮许可范围**：仅产出候选基准数据、可复现 MATLAB/Python 脚本、SHA-256 校验清单与分类验证方案；**不批准任何生产分类算法，不修改生产源码或冻结基准**。
3. **ST170 强制约束**：所有 ST170 R40 候选条目均显式标记 `productionClassificationPolicy = "Unclassified"`、`isEligibleForDesignCodeInput = false`，严禁接入规范承载力验算。
4. **只读保护**：
   - `D:/00-Code/cufsm-git`（锁定 `ab449cef8d05bb489df591d2e5b4e74571a793f5`）全程只读，脚本通过 `git archive` 在仓库外临时目录生成两份独立隔离副本（Run 1 与 Run 2）后执行。
   - `benchmarks/fixtures/` 既有 71 份冻结基准及 `manifest.json`（SHA-256 `ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94`）绝对不修改，并由校验脚本逐文件复核。

## 目录内容

| 文件 | 作用 |
|---|---|
| `run_fcb_export.ps1` | 一键隔离两轮导出（Run 1 / Run 2）与 SHA-256 校验入口 |
| `export_fcb_candidates.m` | 确定性 MATLAB 试验与候选数据导出核心（覆盖 8 大专题组 + 7 份无损双精度二进制夹具） |
| `finalize_fcb_manifest.py` | 纯 Python 标准库（零第三方依赖）：冻结基准完整性校验、Run 1 vs Run 2 逐字节复现核验、纯 Python Cholesky 白化独立复算二进制夹具，并生成 `manifest.json` |

## 复现命令

默认导出至仓库外临时目录（安全复验）：

```powershell
pwsh -NoProfile -File benchmarks/matlab/FC-B/run_fcb_export.ps1 `
    -CufsmRoot "D:\00-Code\cufsm-git"
```

更新本分支候选基准目录 `benchmarks/candidates/FC-B-v0/`：

```powershell
pwsh -NoProfile -File benchmarks/matlab/FC-B/run_fcb_export.ps1 `
    -CufsmRoot "D:\00-Code\cufsm-git" `
    -OutputDir "D:\00-Code\Animusphere-fc-b\benchmarks\candidates\FC-B-v0" `
    -AllowRepoOutput
```
