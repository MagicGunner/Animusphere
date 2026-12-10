# K2-ST170-MESH-CONVERGENCE · P3 结案

2026-12-10 接受四个中波超差算例的定点修复，专项结案。开发提交 `62029f9a5590be505783f9ed3321c89bb4446c2a`，分支 `codex/k2-st170-mesh-convergence`，已合入本地 P3 证据集成 `f8762fe4c073f06065a9b25f71406cf2f3304f8f`。差异仅为七份任务证据、脚本和输入清单，Windows 已验收运行包沿用阶段原件。[开发手册与复算入口](../../tasks/K/ST170-Mesh-Convergence/README.md)

## 独立数值复核

P3 在 Windows x64、MATLAB R2025b 上以新的 D 盘目录重放四点。复核 SHA-256 固定的原物理载荷、锚点和 P3 驱动，使用只读 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 隔离副本。从共同半波长 632.455532033676 mm、S–S、m=1 和相同物理载荷构造每层网格。四块直板各 3 段、四圆角各 10→11→12 弦段，分别为 208→224→240 阶。各点两次相邻变化及末层对有限 672 阶参考偏差均 ≤0.5%，最低簇保持一维。

| 工况／t mm | 208→224 | 224→240 | 240 对 672 |
|---|---:|---:|---:|
| 纯压／2 | 0.1166% | 0.0886% | 0.4639% |
| 纯压／3.14159 | 0.0556% | 0.0422% | 0.2250% |
| 纯压／4 | 0.0347% | 0.0263% | 0.1435% |
| 同比例压弯／2 | 0.1020% | 0.0775% | 0.4101% |

[定长复算与原失败配置](D:/00-Code/Animusphere-Evidence/K2-ST170-MESH-CONVERGENCE/p3-four-points/points.csv) · [原 P3 失败证据](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/layout-anchors.csv)

P3 另从原 Windows Release 验证宿主实跑四个 240 阶点，复用冻结 G3-R 原生后端。4/4 点、40/40 根通过。在同网格载荷归一化下，最大相对根差 2.34×10⁻¹²，最大报告残差 1.96×10⁻¹²。工作区峰值 938,048 bytes，Worker Job 提交峰值 186,392,576 bytes，单点最长 1.664 s。两类复算均退出 0。本轮全套 Release 回归及全长重扫沿用上阶段记录，未重跑。保留历史失败以及 240 阶、冻结 G3-R、原资源保护和认证。[Release 四点及逐根证据](D:/00-Code/Animusphere-Evidence/K2-ST170-MESH-CONVERGENCE/p3-release/report/points.csv) · [逐根](D:/00-Code/Animusphere-Evidence/K2-ST170-MESH-CONVERGENCE/p3-release/report/roots.csv)

收敛签署仅覆盖表内四个点，旧工程网格、40～10000 mm 自定义半波长及单一网格扫长语义沿用原签署。保留长波边界最低采样标记。ST170 作为通用单室闭口计算的回归代表继续保留。[阶段 Windows x64 试用包](D:/00-Code/Animusphere-Evidence/releases/K2-ST170-PARAMETRIC-P3-a8aa6da-win-x64.zip)
