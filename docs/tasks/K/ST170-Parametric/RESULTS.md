# K2-ST170-PARAMETRIC · Windows x64 开发侧交付

**建议 P3 审定六条路径的同网格内部试算。240 阶支持本次逐点数值对照，但尚不足以签署整个参数域的网格收敛。** 默认发布域、冻结 G3-R、240 阶护栏及生产锁沿用先前签署。仅 P3 审查包通过 `Review.targets` 启用候选域。闭口结果标记未分类，工程应用待人工验收。

工作树分支 `codex/k2-st170-parametric`，起点 `0b35011fa707699d6e430f3645825388deb4856f`，P3 任务书取自 `f35bda59baf3fca41ec6e6721ffa44c634ec9d16`。先提交[准入条件与矩阵](PLAN.md)（`2d8088e`），再执行纯载、固定轴力及同比例试验。产品与逐点宿主提交 `1594c4bf2da45a9d8d9c57bef8166dc39b0c37e5`，审查包源码 `a8aa6da7c7f320fb4b72d18b9261945f2e714c7c`，完整服务负例与双阶段重放工具 `c14d20c7968fe31e42f95c8c8c560d12320e19eb`。初次 289 点探索运行在开发工作副本，完整重放逐项比对原对及根。冻结修复提交 `11983a6` 的单项互易装配保持原实现。原 61 个纯压和 32 个固定预载拒绝的修复沿用[逐点历史对照](../ST170/reliability/historical-review.csv)。

## 同网格数值一致性

标准外 170 × 170 mm、外 R40、默认钢、S–S、m=1。以实际 double 厚度及八区段数重建网格，复核节点顺序、条带、自由度、区域、哈希与输入指纹。2～6 mm 包含端点、近边界与非十分之一毫米样本。区间内采用 2～60 个严格递增的 40～10000 mm 半波长。

| 工况 | 主矩阵 | 极端分段 | 同网格通过 |
|---|---:|---:|---:|
| 纯压 | 48 | 3 | 51 |
| 正 Mx 纯弯 | 49 | 3 | 52 |
| 压弯／拉弯，固定 N | 48 + 48 | 3 + 3 | 102 |
| 压弯／拉弯，同比例 | 48 + 48 | 3 + 3 | 102 |

锁定 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 在隔离副本内从名义参数独立建中线，积分偏心与惯性耦合，再独立组装 K/F/G 和求谱。307/307 点、3075 根通过。最大相对根差 4.04×10⁻⁹，综合原矩阵残差上界 6.69×10⁻¹¹，末次原对左右向量直接重算均 ≤9.23×10⁻¹²，最小孤立 MAC 0.999999999999758，完整簇同维、最大主角 1.91×10⁻¹¹ rad。八区各一段、非对称分段、将剩余 52 段集中于单板或单角均包含实算。逐点文件名中的 t 数字为样本索引，实际厚度取 qualified-points.csv 的 t 列；两组 id 分别在自己的目录内唯一。[主矩阵](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/final/qualified-points.csv) · [边界矩阵](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/boundary/final/qualified-points.csv) · [逐根记录](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/final/roots.csv)

## 网格与扫长收敛

独立参考共计算 8941 个网格／长度／路径记录，覆盖 2、3.14159、4、4.625、6 mm。比较每区共同坐标的完整最低位移子空间，同一波长计算粗细级根差。每板／每角的联合加密 3/8→4/9→5/10 对应 176→208→240 阶。下表为局部细扫得到的纯弯谷附近相同半波长的两次变化，分母为较细级根。

| t (mm) | 176→208 | 208→240 |
|---:|---:|---:|
| 2 | 0.668% | 0.403% |
| 3.14159 | 0.558% | 0.331% |
| 4 | 0.543% | 0.317% |
| 4.625 | 0.541% | 0.312% |
| 6 | 0.521% | 0.297% |

五种厚度纯弯与两符号固定路径均缺连续两次 ≤0.5%。同比例拉弯仅 6 mm 在该联合序列的最低样点满足两次目标。单独提高弦段或直段可以连续落入目标，如 3.14159 mm、约 94.78 mm，固定每板 4 段、每角 8→9→10 的两次变化为 0.335%、0.238%。这些结论受加密路径限制。纯压及本次同比例压弯的五个厚度均取 10000 mm 端点最低。其端点网格值连续稳定，内部谷保持未认定。[共同位移场和定长变化](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/paths/mesh.csv) · [单因素及各区段](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/convergence/mesh.csv)

扫长单独在 5/10 网格验收。在 33 点全长扫描的内部最低样点两侧取邻点作对数局部复扫。20 个内部谷组合中，12 个在前两轮局部复扫后满足根值及谷位连续两次 ≤0.5%，余下 8 个在追加一轮后满足。另 10 个端点组合分别记录。上述扫长收敛只适用于给定网格、工况及相应谷。[扫描历史](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/paths/scan.csv) · [追加复扫](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/length-followup/scan.csv)

## 求解认证与资源

固定 N 路径先认证 (K,F) 全谱和初态，再解 (K−F,G)；同比例路径同时缩放 N 和 Mx。102 固定点保存两阶段包络、耗时与工作区；拉力预载可无正乘子。服务入口 12 条真扫检查 N₀=0 退化、同比例参考值乘 3、全拉无正根、近临界判定。3.14159 mm、40 mm 的 0.8/1.0/1.2 倍独立临界预载分别返回有效模态、InitialIndeterminate、InitialUnstable。解析恰临界证据沿用[可靠性边界试件](../ST170/RELIABILITY-RESULTS.md)。取消与截止均返回空结果。11 个扫长、签名和符号负例，及单测的邻界厚度、拓扑篡改和 244 阶拒绝均通过。[服务实算](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/service) · [固定两阶段](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/final/all-stages.csv) · [边界两阶段](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/boundary/final/all-stages.csv)

32～240 阶对照中最大单点耗时 2.683 s，LAPACK 工作区峰值 938048 B，Worker Job commit 最高 205287424 B。按冻结 ResourceGuard、240 阶 DSYGVD 和实际查询工作区重算显式 FP64 账本为 19414256 B。保留 16 MiB、32 MiB、512 MiB、单次 FP64 10 s、单对 120 s、整扫 180 s 和取消宽限 1000 ms。56 阶实际编辑工程的 60 点整扫 4.222 s。244 阶在矩阵分配前拒绝。历史较细网格确有 180 s 截止，本次耗时不能保证任意 240 阶密扫都在预算内完成。未提出提高上限；若要签署更细网格，须另案提供对应上限的稳定性、资源护栏和性能实证。[账本](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/final/240-fp64-ledger.json) · [扫描墙钟](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/example/scan.json)

## 构建、复现与交付

Windows x64 build 26300、.NET SDK 10.0.116、MATLAB R2025b、Python 3.11.2、Git 2.52.0.windows.1、PowerShell 7.6.9。锁定还原、Release 构建（零警告）、411/411 测试、B 自包含发布与 EXE 的 backend/product 验证退出 0。默认构建从独立源码归档还原，另跑 411/411 并核对默认与审查 DLL 身份。各数值阶段分步执行，复算命令汇总在 [Replay.ps1](Replay.ps1)，参数 `-Evidence` 指向新目录。发布用 `CustomAfterMicrosoftCommonTargets` 指向 [Review.targets](Review.targets)，从包源码提交调用 `scripts/Publish-BProductionWin64.ps1`。生产签署、P3 独立接受及 E1 工程适用签署待办，干净机、Linux 和 macOS 本任务 NotRun。[构建记录](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/default-build.log) · [发布命令及退出码](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/package-checks/commands.jsonl)

从已发布 EXE 的正常窗口重开 3.14159 mm 独立分段工程，重新求解 60/60 点并在曲线选择模态。原始索引 8、模态 1、半波长约 84.57 mm、λ=973.476、Mx,cr=91.6037 kN·m，三维显示 14 节点、14 条带、2240 个三角形。窗口同时显示生产锁、未分类及禁止规范输入。早期窗口样例沿用了预设标识 T40，交付 ZIP 的样例已以实际厚度重新命名、实算和重开；核对重开前后 600 行模式数据和 JSON series 相同。[发布窗口](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/editor/published-mode.png)

ZIP 共 349 个条目，79707255 字节，SHA-256 `90692538a316b4d5887436d09c2a2361dd38444fee3b1a703b547471441f5c41`。已读回并核对发布文件清单及工程字节。[独立审查包](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/K2-ST170-PARAMETRIC-a8aa6da-win-x64.zip) · [证据清单](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/run-01/evidence-sha256.csv)

变更范围包括 Core 的 `Analysis/St170ParametricMesh.cs`、桌面 `Bootstrap/InternalFsmAnalysisService.cs` 闭口准入、`K2Core/St170ParametricMeshTests.cs` 及本任务目录内的计划、样本、验证宿主、MATLAB 与 Python 审计、复算脚本、审查构建选项和本报告。精确文件列表可用 `git diff --name-only 0b35011fa707699d6e430f3645825388deb4856f HEAD` 获取。
