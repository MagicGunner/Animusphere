# K2-R3.1 Windows x64 阶段接受记录

2026-12-08，P3 接受 **K2-R3.1 Windows x64 限定内部试用版**。接受依据为用户的阶段收尾指示、本机专项验收、独立 CUFSM 数值对照和本轮交付复核。用户反馈原文为「K2-R3.1 Windows x64 候选包已进入人工试用阶段。」当前收到的是试用启动状态，用户逐项操作结论待补录。

## 固定交付

| 项目 | 记录 |
| --- | --- |
| 发布版本 | K2-R3.1 Signature Curve Verification 5139ca8 |
| 发布包受测源码、本地发布标签 `k2-r3.1-win-x64` | `5139ca81df267c8c530366705888aa32e2ae2f06` |
| 已接受的集成基线 | `81c20dc9e258cfc3b4bab4a54fc5a0bb27e0dfd6`，`codex/k2-r3-integration` |
| 集成工作树 | `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r3-integration` |
| ZIP SHA-256 | `58117c07a14a544fd82826d6a9bd2aa5924308af67f6c94d9dc838d63678fd3b` |
| 原始证据清单 SHA-256 | `22b0ccb3144ad95666638f122584e8b4a100f8133aa7570532b0ea2421b348e7` |

受测源码和最终基线的 Git 差异仅为三个文本文件的末尾空行。核对 ZIP 的完整文件集合、包内外清单内容和发布目录。354 个载荷文件逐个验 SHA-256，另核清单自身和整包 SHA；原证据清单覆盖的 304 个文件逐个验 SHA。以 TRX 复核 Release 345/345（0 失败），以 CSV 和结构化报告复核 852 个独立数值对照点，其中六条完整曲线 482 点。本次使用已有构建、测试和实机证据完成复核。

[原始专项验收](D:/00-Code/Animusphere-Evidence/K2-R3.1/5139ca8-win-x64/ACCEPTANCE.md) · [冻结 Windows x64 ZIP](D:/00-Code/Animusphere-Evidence/releases/K2-R3.1-5139ca8-win-x64.zip) · [交付文件清单](D:/00-Code/Animusphere-Evidence/releases/K2-R3.1-5139ca8-win-x64/SHA256SUMS) · [原始证据清单](D:/00-Code/Animusphere-Evidence/K2-R3.1/5139ca8-win-x64/EVIDENCE-SHA256) · [Release TRX](D:/00-Code/Animusphere-Evidence/K2-R3.1/5139ca8-win-x64/K1-Win64.trx) · [独立对照 CSV](D:/00-Code/Animusphere-Evidence/K2-R3.1/5139ca8-win-x64/comparison-points.csv)

## 已接受范围

内部入口限尖角、等翼缘、等卷边、均匀厚度的预设开口 C 型，使用 R3 既有几何及网格准入。材料为等向弹性钢，E=210000 MPa、ν=0.30、G 由 E 和 ν 确定。端部简支 S–S，单纵向项 m=1。半波长范围 40–10000 mm，初始输入 2–60 点、自动加密后每次运行最多 108 点。48 点是本次完整对照的初始设置。全曲线对照模型为外包 H/B/D=100/60/12 mm、t=0.8 mm，六条证据曲线每板 3 等分。纯弯另完成每板 3–6 等分的网格对照。

| 工况 | 接受的加载路径 |
| --- | --- |
| 纯压 | 归一化参考压应力，计算临界轴力和压应力。 |
| 纯弯 | 既有形心几何轴与方向，按参考弯曲应力求临界弯矩。R3.1 完整对照为正 Mx。 |
| 压弯、拉弯 · 固定轴力 | 压正拉负，Ncr=N0；变量为弯矩。完整对照使用 N0=±500 N。 |
| 压弯、拉弯 · 同比例 | 轴力和弯矩按同一 λ 放大并保留符号；完整对照使用 Nref=±500 N、Mx,ref=+100000 N·mm。 |

曲线、二维截面正投影、三维、导出和计算结果工程重开已在既有内部通路验证。10000 mm 长波端仍下降，当前只确认扫描范围内的最低值。cFSM 分类仍为未分类；闭口、主轴公开分析及其他域外配置继续按原准入处理。干净断网 Windows 客户机、Linux x64 及 macOS ARM64 为 NotRun。B 完整生产准入尚未签署，普通生产计算仍由 `LockedFsmAnalysisService` 锁定。
