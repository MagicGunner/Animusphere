# K2-R3.2-Core 数值交接

供 P3 决定 Windows x64 限定内部域。起始提交为 `d887c1cdaa2caba27f63f2b7e5311bdd489e15e4`，受测实现为 `c494e9594f652ef68ade91141cb12f45d5bb6f6c`，分支为 `codex/k2-r32-core`。最终签收由 P3 决定。

## 准入建议

仅对本次 C 型、网格、材料、端部和加载的长波采样提出以下建议。六条路径共有的连续通过样点前缀止于 **17562.521604 mm**。固定 +500 N 压弯在下一样点 18340.080864 mm 得到 `Uncertified / SmallPivot`。另外五条路径的连续通过样点止于 28284.271247 mm，下一样点 29536.522919 mm 开始出现拒绝。样点之间的任意输入仍须逐点认证。正式内部上限为 10000 mm，超长路径限本地专用宿主。本次证据不足以签署所有截面和工况统一开放 20000 或 40000 mm。

| 加载路径 | 最后连续通过样点 mm | 随后首个未认证样点 mm | 该点状态 |
| --- | ---: | ---: | --- |
| 纯压、正 Mx 纯弯、±500 N 与 +100000 N·mm 同比例 | 28284.271247 | 29536.522919 | Uncertified |
| 固定 −500 N 拉弯 | 28284.271247 | 29536.522919 | InitialIndeterminate |
| 固定 +500 N 压弯 | 17562.521604 | 18340.080864 | Uncertified |

固定正压在 20885.475649 mm 首次实测 `InitialUnstable`，其余点的判定见逐点 CSV。在固定正压的 8 个 `InitialUnstable` 与 8 个 `InitialIndeterminate` 点，冻结参考的初态矩阵 K−F 均未通过 Cholesky 正定性检查。较早的 4 个 `Uncertified` 记录（含跨段共用端点）则有正定初态。所有无认证模态的点保留诊断，临界弯矩和向量为空。固定拉力的首个拒绝源于冻结预载认证的 SmallPivot。

## 扫描、物理模型与模态身份

外包 H/B/D = 100/60/12 mm、t = 0.8 mm、各板 3 等分、16 节点 64 自由度。各向同性 E = 210000 MPa、ν = 0.3。正压、形心 +Mx，简支 S–S、单纵向项 m=1；表内 a 均为半波长。未输入工程构件实长或实际侧向支撑长度。解析比较仅令理想单半波简支构件的有效长度等于 a。

* R3.1 原始 25 点与本次 25 个点的长度、原索引、最低根及原向量逐一核对。10000 mm 的索引为 24，原模态号为 1，λ = 18.197182121779218，Mx = 122508.1824433809 N·mm。
* 正 Mx 纯弯的 10000–20000 mm（17 点）和 20000–28284.271247 mm（9 点）均逐点下降，公共端点同源。两段相邻同源位移 MAC 的最小值分别为 0.99975621、0.99974190；首末差分斜率分别为 −17.895 至 −3.062 N、−2.743 至 −1.311 N。两个上端的 Mx 分别为 46793.413386 和 31053.616968 N·mm。该结论是扫描边界最低。40000 mm 的失败端点保持空白，整段不发布替代端点。
* 54–58 mm 的纯弯见证用 25+2+2 个点。在 55.922632016 mm、原索引 14、模态 1 处得到 Mx = 1133589.997423 N·mm。邻点索引 13 与 15，区间 [55.881020699,55.964274319] mm。连续两轮物理值变化 ≤0.02%、谷位变化 ≤0.25%、宽度 ≤0.5%。
* 纯压在 14579.780520–14604.801840 mm 有 6 个两阶近根样点。使用完整的模态 1、2，在不同基底下用最大主角比较，跨越这段后原第 1/2 阶与对侧第 2/1 阶的 MAC 分别为 0.99999799、0.99999882。簇的起止和分支再入处在同次跟踪记录中标歧义。簇内各单阶的旋转与整体子空间分别记录。
* 14589.783900 mm 处，同序第二阶原双精度 QZ 与应用的单向量 MAC 为 0.98927651，保留原诊断。对冻结 CUFSM 二进制双精度矩阵以 60 位十进制做左右移位反迭代，得到 λ₁ = 4.89926716538137、λ₂ = 4.89961300480721；应用第二阶与精化向量的 MAC 为 0.99999999999995，原 QZ 第二阶为 0.98927646。精化针对已组装原矩阵，不重新定义输入精度。
* 分支匹配使用同一截面高斯站、相同相对纵向位置的三分量位移，按板条面积加权。相邻简单支 MAC 须 ≥0.99 且互为唯一；近根按相邻相对根距 ≤0.1% 或同认证簇成组。等秩组以最小典型相关平方判断连续性，并记录最大主角；截断、失秩或不唯一时分段。形状判读仅用于专项。
* 截面运动量以原模态位移做刚体平移/转角拟合，保留关于剪心的平移、转动 RMS、非仿射轴向翘曲及截面畸变。3000 mm 纯压原模态 2 表现为整体弯曲。原模态 1 的剪心平移/扭转 RMS = 0.10780，扭转主导，翘曲与扇性坐标的 MAC = 0.99779；仍可测到弯曲分量。正 Mx 在 20000 mm 的最低模态有平移 0.18690、扭转 RMS 0.13798、畸变相对幅值 0.0000462。保守形状标签要求畸变幅值 ≤5%，次分量幅值 ≤主分量的 10% 才给出单一行为。该 C 型在本次长波段未见可独立标为纯扭的连续分支；产品 cFSM 分类保留未分类。
* 冻结 CUFSM 的 A = 192.64 mm²、Ix = 333920.1536、Iz = 96643.9216、J = 41.09653 mm⁴、Cw = 1.99383888×10⁸ mm⁶。形心 x = 20.25781 mm、剪心 x = −28.60385 mm，z 均为 0。理想约束下比较 Euler 弱轴支与绕另一轴的弯扭耦合二次方程，均匀正 Mx 另与弹性侧扭屈曲式比较。20000 mm 的前三阶轴力与薄壁杆解析值相差 +0.311%、+0.285%、+0.047%，最低纯弯相差 +0.231%。这是不同模型的物理一致性检查；同网格严格验收使用 CUFSM 原矩阵。具体方程见 [physics_r32.m](physics_r32.m)。

## 复跑与证据

[复跑入口](Verify-R32.ps1)要求新的输出目录，核对原归档曲线、ABI v1 DLL 和原生清单的 SHA-256 后开始，所有原生调用使用冻结 G3-R 单线程和 Windows Job Object。单次应用期限 180 s，初始 ≤60 点、合计 ≤108 点、最多 5 轮自动加密。冻结预算为阶数 ≤240、FP64 工作区 16 MiB、显式阶段 32 MiB、进程树 512 MiB、单次 FP64 10 s、单对 120 s。实际样点为 64 阶。原始特征对、每点左右残差、拒绝原因、工作进程/Job 峰值、各段墙钟与停止状态均可复查。

```powershell
./docs/tasks/K/K2Core/R32/Verify-R32.ps1 -OutputDirectory 'D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-replay' -NativeDirectory 'D:/00-Code/Animusphere-Evidence/releases/K2-R3.1-5139ca8-win-x64/Editor/native/win-x64' -HistoricalLongBranch 'D:/00-Code/Animusphere-Evidence/K2-R3.1/5139ca8-win-x64/k2-r31/long-branch.json'
```

Windows 11 x64 10.0.26300、.NET SDK 10.0.115、MATLAB R2026b 26.2.0.3386108。锁定还原、Release 构建和 349/349 项 xUnit 均退出 0，构建 0 警告、0 错误。曾有一次开发构建与正在运行的旧版回归争用 DLL，退出 1；等待其退出后，从受测提交完成了干净的锁定工作流。专用服务对 40001 mm、调用者取消和 1 ms 试验期限分别返回 K2.NotSupported、K2.Cancelled 和 K2.BatchTimeout，均未发布结果。普通域内的自适应及 R3.1 桌面回归也已在本次开发会话分别以退出码 0 完成。

数值验收共 24 段、360 个按运行及原索引计的点，其中 300 个 CertifiedModes、36 个 Uncertified、8 个 InitialUnstable、16 个 InitialIndeterminate。相邻批次的公共端点各有自己的运行标识。3000 个已发布模态的 λ、轴力、弯矩和应力最大相对偏差 0.003392%，最大左右或独立原矩阵残差 9.214×10⁻¹²，孤立根最低 MAC 0.99993798。六个两阶近根样点对冻结参考的最大子空间角为 2.417×10⁻⁷ rad。原 QZ 与独立对称倒谱求解的最大根相对差 0.003294%。每批最多使用 33 个初始点和 33 个总点，最长 24.168 s（固定拉力 20000–40000 mm），工作进程工作集峰值 77533184 B、Job 提交峰值 180895744 B。

* [逐段资源、状态与最小值](NUMERICAL-SUMMARY.json) · [原始特征对及诊断](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/actual) · [逐点状态](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/audit/points.csv) · [逐模态独立对照](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/audit/roots.csv)
* [冻结 CUFSM 原矩阵及左右特征对](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/reference) · [近根簇](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/audit/clusters.csv) · [60 位精化特征对](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/audit/near-decimal.json) · [形状分量](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/audit/shapes.csv) · [解析比较](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/audit/analytical.csv)
* [受测源码](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/source-head.txt) · [数值命令和退出状态](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/numerical-commands.jsonl) · [349 项 TRX](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/R32.trx) · [保护试验](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/guards.json) · [旧域桌面回归命令](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/commands.jsonl)
* [数值证据 SHA-256 清单](D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64/P3-NUMERICAL-SHA256)覆盖 368 个文件、78656421 字节，清单 SHA-256 为 `263f84322347490b16ca4682aa59bc05012eb1416403fc4ab324c7330c8544f2`。在 PowerShell 7 运行下列命令可逐文件复核。清单外的编译宿主与完整上游展开目录可由固定源码和清单内上游归档重建。

```powershell
./docs/tasks/K/K2Core/R32/Verify-Evidence.ps1 -OutputDirectory 'D:/00-Code/Animusphere-Evidence/K2-R3.2/Core-c494e95-win-x64' -Numerical
```

## P3 接线事项

Core 在隔离宿主中输出同次 `SignatureScan.LongWavelength`、`EvidenceId`、原长度索引和实际模态号。公开服务仍检查既有上限。P3 需对非空元数据补齐共享发布校验、摘要绑定、工程读回和界面准入签署后，再验扩展域的 Windows EXE；普通域内的既有曲线/三维、工程重开、旧结果失效另有本次回归。扩展输入的最终产品操作和持久化验收、其他截面/网格的外推、Linux/macOS 与正式工程准入均未列为本次通过项。
