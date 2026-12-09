# ST170 数值 Core 修复交接

产品提交 `11983a6f5857d846a2e03b4fdd2ddef79e1ecdf1`，分支 `codex/k2-st170-core`。开工时指定工作树干净，基线 `d4a9dc4e41a27ef4841a4c8df1005f21f95f47db`。三个最小见证先提交为 `6c21b5c`。Windows x64，SDK 10.0.116，MATLAB R2025b，Python 3.11.2，Git 2.52.0.windows.1，PowerShell 7.6.9。[定位记录](RELIABILITY.md) · [新计算目录](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1)

## 原始见证与修复

沿用几何中线、积分、载荷符号和约化映射。对原 61 个纯压拒绝、32 个预载拒绝及两个固定轴力通过对照，逐条重建条带局部块、旋转块、整体与自由矩阵，历史 K 和对应 G/F 均逐元素匹配。95 个点的所有未旋转局部块均逐项互易。48 阶、4 mm、40 mm 见证中，纯压 K/G 相对不对称为 1.509097e−18 / 7.149015e−20。前两次 FP64 判别被二重根重叠圆盘阻断。Ball288 在原对上得到负的二阶判别式 −3.106e−41，误差界 2.307e−88。历史全谱和原始复 QZ 各自保留。[逐阶段矩阵](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/historical-traces) · [条件数、虚部与原向量](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/historical-qz)

单项条带弹性能与初应力二次型均给出对称双线性形式。令 Γ 为局部到整体的正交变换，第 i、j 个试验/虚位移的相互作用为 Γᵢ A Γⱼᵀ。在 ST170 单项组装路径逐项检查局部 A 的互易性，对无序自由度对仅求一次双线性系数，在整体组装前同时写入两个对应位置。各条带按同一顺序累加。求解和残差认证使用组装后原对。原 G3-R 和 DLL、非 ST170 默认变换及生产锁延用原签署。组装方法版本为 1.1.0-st170。

固定荷载保持 N=N₀、Mx=λMx,ref。原 4 mm 网格的 N₀=±23706.86107511898 N。在 a=40 mm，历史两点由 (K,F) 全谱认证拒绝；移位求解未进入。在 a≈56.484754 mm 两符号均先认证预载再认证 (K−F,G)。修复后 40 mm 正预载的最低正乘子区间为 [281.63634630960735,281.6363463101016]，t=2/4/6 的正负固定路径分别按 17 个半波长核对临界内力。全拉无正根、初态失稳、解析恰临界、3 倍可变弯矩和区间跨 1 均单列。耦合解析试件首根恰为 1，本机包络 [0.9999999999999966,1.0000000000000036]，返回 InitialIndeterminate 和零模态。分阶段耗时和资源为保存矩阵上的独立回放，整点和整扫耗时来自连续曲线实跑。[预载与移位](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/stage-vectors) · [边界试件](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/boundaries)

## 网格与半波长

| t (mm) | 纯弯 2/4→3/6 | 3/6→4/8 | 4/8→5/10 | 5/10 最低样点 a (mm) |
|---|---:|---:|---:|---:|
| 2 | 5.898% | 1.795% | 0.785% | 79.7632 |
| 4 | 4.726% | 1.511% | 0.678% | 112.6351 |
| 6 | 3.713% | 1.202% | 0.542% | 112.6351 |

以上是独立 CUFSM 的 17 点最低分支比较，变化以较细级为分母。对照直板与圆角的单因素加密，4 mm 在 2/4 的纯弯 λ=1318.467，仅增加直板到 3/4 时为 1304.066，仅增加圆角到 2/6 时为 1271.296，联合 3/6 为 1258.964。三厚度的曲线、完整最低子空间维数及共同场比较见表。纯压的独立网格最低样点 λ 连续两级变化小于 0.5%，均位于 10000 mm 端点；这仅说明该端点离散量趋稳。三档厚度的纯弯在阶数上限内均未达到网格要求。5/10 的纯弯 5/9/17 点扫描也均未得到连续两次 ≤0.5%。每个试验网格的实际约化阶数依次 48、96、144、192、240；6/12 和 8/8 的桌面拒绝分别为 288、256 阶。[网格和完整最低空间](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/final/meshes.csv) · [单因素研究](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/final/allocation.csv) · [独立扫长](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/final/sampling.csv)

## Windows 产品与复算

锁定还原、Release 构建、394/394 测试、win-x64 自包含发布、EXE 的 --verify-b-production 与 --verify-product 均退出 0。发布脚本对 RID 专用还原逐项核对原包锁中的内容哈希。EXE 实窗 4 mm 正 Mx 重算 17 点。在长度索引 2、模态 1 得到 λ=1888.22、Mx,cr=224.269 kN·m，三维 12 节点、12 条带、1920 三角形。另存工程、退出并用新进程重开恢复同一运行。改厚至 4.1 mm 后转为 Stale、清除选点。桌面服务另行验证中途取消、缩短时限和空结果。ZIP 含实算工程，读回校验 347 个清单条目及清单文件。79450821 字节，SHA-256 `9716ec07f8623bc9b623b3c13f5f461b88c940b45d639b30098a18193a70173d`。[ZIP](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/K2-ST170-RELIABILITY-11983a6-win-x64.zip) · [发布命令与退出码](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/package-checks/commands.jsonl) · [窗口实测](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/editor/exe-mode.txt)

在交付文档提交上执行 `./docs/tasks/K/ST170/Verify-Reliability.ps1 -OutputDirectory D:/00-Code/Animusphere-Evidence/K2-ST170/replay-reliability-new`。产品复建使用 `./scripts/Publish-BProductionWin64.ps1 -Revision 11983a6f5857d846a2e03b4fdd2ddef79e1ecdf1 -Output <D盘新目录> -Evidence <另一新目录>`。历史证据保持只读。桌面 ST170 准入仍为原签署的 1/2 网格正 Mx 子域。新域由 P3 独立签署，工程适用性由 E1 审定，闭口未分类。

## 独立验收结果与资源

原 61/61 个纯压拒绝和 32/32 个固定轴力拒绝均在新的成对组装原矩阵上取得完整认证，原 51/51 个纯弯通过点继续通过。连同正负固定轴力各自 i=1 的通过对照，146 行独立对标的最大相对根差 4.89e−9。第一次发生不对称的条带、原终止阶段与 Ball288 诊断、原矩阵与新矩阵指纹、条件数、QZ 虚部、整簇和残差按点登记。[历史逐项对照](reliability/historical-review.csv)

717 个计划点中有 648 点通过独立数值门槛，共 6567 个模态。17 点核实无正根。0.8 倍独立临界预载返回稳定初态并完成后续求解，1.2 倍返回 InitialUnstable，取本机 CUFSM 临界值 954229.511157243 N 的舍入近临界点返回 InitialIndeterminate。其首个正乘子区间为 [0.9999999999993875,1.0000000000006126]。6 点在途取消，44 点因扫描截止未执行。原阈值下所有有效点的最大相对根差 2.01e−8、最大原矩阵残差 1.53e−9、最小孤立 MAC 0.999999999999871、完整簇最大主角 2.49e−10 rad。固定轴力三厚度、两符号合计 102/102 点通过。针对历史回归样本及固定荷载路径，282 组发布前缀用保存的原左右向量独立回算，左右最大归一化残差各 1.49e−13 以内。[逐点](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/final/points.csv) · [逐根](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/final/roots.csv) · [左右残差](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/final/replayed-residuals.csv)

192 阶纯压三条扫描均为 17/17。该阶纯弯三个厚度均认证了 i=0、8，i=16 在途取消，各有 14 个后续索引未执行。在 2 mm、40 mm 的见证中，FP64 圆盘含零且无零空间证明，第二层报告 LargeBlockNearZeroBeta，Ball288 用时 65.8 s 才认证。240 阶三条纯弯为 17/17，三条纯压分别为 15/17、16/17、15/17。资源触发后的点与已完成点按真实状态存档。带缺点的扫描仅供逐点研究。[每条扫描](reliability/sweep-status.csv)

单点墙钟最长 86.115 s，最大 LAPACK 工作区 939072 B、Job commit 峰值 340738048 B、工作集峰值 236281856 B。超时扫描的最后一次返回在 180.086 s 以内，含取消返回时间。扫描计时从后端会话开启后开始；单点计时含组装与其认证阶段。32 MiB 显式 FP64 为冻结分配账本上限。末次认证的逐次尝试与预载、移位回放分别保存。[尝试与资源](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/final/attempts.csv) · [固定荷载阶段记录](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/stage-vectors)

同一桌面服务保存、退出、重开后，CSV 与 JSON 的 170 行临界量逐项一致。桌面时限测试与在途取消均未返回部分曲线。实窗新进程重开时同一运行 g3r-89e85798cf85、长度索引 2 和模态 1 恢复；4.1 mm 编辑失效和空选点见记录。开发侧 Windows 实测已完成，P3 独立签署、干净机及工程验收另列。[重开与失效](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/editor/exe-reopen-stale.txt)

192 阶纯弯另做三次独立定点运行，各自使用原单对时限。t=2/4/6 mm 的最低样点分别位于 79.7632/112.6351/112.6351 mm，均取得 Ball288 认证，十根均通过独立对照。单点耗时分别为 69.25/60.85/60.32 s。原扫描的截止及缺点记录保持独立。[最低样点单独复核](reliability/isolated-mesh-minima.csv)

批计算启动时的数值代码与发布提交一致。提交产品时补充了组装方法版本字段；批计算主机与发布源码的两处差异仅涉及该版本元数据。实际 EXE 写入的样例记录产品完整 SHA 与方法版本 1.1.0-st170。逐个读回 170 个荷载因子及二进制向量，与验证主机最大相对根差 2.81e−10、最小 MAC 0.9999999999999989。[EXE 逐根比较](D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1/editor/exe-point-comparison.csv)
