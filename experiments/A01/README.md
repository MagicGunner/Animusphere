# A-01 专项数值验证独立试验目录

本目录存放 Animusphere A-01（弯矩符号、主轴角度及参考应力）独立数学与数值验证脚本及实测输出，**不触碰任何生产项目文件、公共契约或冻结基准**。

## 文件清单

- `verify_a01_matlab.m`：在授权 MATLAB R2026b 中直接调用只读 `D:/00-Code/cufsm-git` 的 `helpers/` 与 `analysis/` 同名函数（`stresgen.m`、`yieldMP.m`、`cutwp_prop2.m`、`grosprop.m`、`MxxtoM11.m`、`stress_to_action.m`），核查路径遮蔽、文件 SHA-256 哈希、6 组截面 × 12 组工况及 5 点 Gauss–Legendre 积分回算，输出 `results_matlab.json`。
- `verify_a01_independent.py`：零外部依赖 Python 3.11 独立解析推导与数值积分脚本（1D 中线解析、5 点 Gauss–Legendre 中线积分、5×5 2D 实体薄板积分、`pyCUFSM` 三项缺陷量化、$+37^\circ$ 刚体旋转不变性、与 MATLAB 实算及任务 C 冻结 `a01_report.json` 交叉断言），输出 `results_independent.json`。
- `results_matlab.json`：MATLAB R2026b 实测完整 JSON 证据。
- `results_independent.json`：独立解析与交叉验证汇总 JSON 证据。

完整推导、证据表格、契约审查与后续 C# 修复方案见 [verification-report.md](../../docs/tasks/A01/verification-report.md)。
