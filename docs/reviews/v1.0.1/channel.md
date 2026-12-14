# V1.0.1 圆角 C 型钢修订版验收

2026-12-14 · Windows x64 · [上一版 ST170 验收](bending.md) · [启动与菜单说明](../../../tools/Reliability/START.md)

## 原工程重现

卷边 C200×75×20×2.5 mm，外 R5，直段和圆角均为 4 等分，37 节点，148 阶。默认钢，S–S、m=1，正 Mx 纯弯按最大绝对参考应力 1 MPa 归一化。半波长 40～10000 mm，48 个输入点，10 个请求模态。原文件沿用的 ST170-T40-SS-Compression 是工况 ID，截面与荷载由输入快照确定。保持工况 ID 与输入快照不变。

基点 7e42ba88cee19c7e1202751a9645c668859cc238 的求解流程在 180.081 秒超时，完成 8 点，中断在 102.381147486 mm。原件的旧结果标记为过期。新包从只读原件计算并另存，重开后结果为 Current，选中模态可解析，原件与副本的输入摘要相同。

## 数值修复

该算例的几何刚度矩阵存在微量不对称，不能套用严格对称矩阵的重根判定。两个接近零的倒数候选无法直接确定为有限或无穷根，旧流程反复升级到整块高精度计算。

- 在原矩阵逐项校验带符号的反射置换 S，要求 SᵀGS = −G，包含零项。每个反射不变的奇数阶独立连通块由行列式关系给出至少一个核向量。本例为 111 与 37 阶两块。
- 仅当全谱区间认证得到的含零分量重数与上述下界及列号完全匹配时，才接受这些无穷根。长半波点用补偿投影和双侧高精度 Rayleigh 商复核 QZ 候选，保留原矩阵上的左右残差、秩、簇和边界检查。未改原矩阵、限时、阶数上限与精度要求。
- 固定轴力工况仍走完整初稳检查。部分预载点需要高精度认证。独立试验中比较过另一种装配方式，交付保留原装配。

## 成品复测

| 工况 | 输入 | 自适应后点数 | 模态数 | 桌面耗时 s |
| --- | --- | ---: | ---: | ---: |
| 原件纯弯 | N = 0 | 80 | 800 | 13.820 |
| 派生等比例压弯 | 10 kN 与 1 kN·m 同步放大 | 82 | 820 | 12.130 |
| 派生固定轴力压弯 | N 固定 10 kN，仅放大弯矩 | 80 | 800 | 59.606 |

计时取本机桌面命令单次运行，部分回归进程并行。纯弯两个内部采样谷值分别为 110.993 mm 处 49.362 kN·m 和 550.103 mm 处 31.923 kN·m。右端 10000 mm 仍下降，端点值不作内部谷值或实际构件承载力。圆角 C 型钢的 cFSM 保持未分类，未认定网格收敛和工程适用性。

MATLAB R2025b 在 CUFSM ab449cef8d05bb489df591d2e5b4e74571a793f5 的隔离副本上按名义尺寸重建中线，独立组装矩阵。242 点、2420 个模态的对称倒数解及原矩阵 QZ 对照均通过。最大相对误差分别为 5.396×10⁻⁶ 和 5.248×10⁻⁶ 以内，低于 0.1% 限值，最大右残差小于 2.116×10⁻¹⁴，最低子空间 MAC 高于 0.9999999998。另核对根簇与内力换算。双侧残差由桌面内核检查。

## 界面与回归

- 常用操作只留一行，打开、保存、输入编辑器、屈曲特征曲线、三维模态振型、计算。运行中显示取消计算。文件、视图、截面、分析、设置收纳其余操作，保留关于软件和计算错误。检查了中文输入与曲线截图、英文界面、菜单命令绑定和重复入口。所有菜单逐项人工点击为 NotRun。
- SDK 10.0.116 锁定还原、Release 构建和发布通过，无警告和错误，428 项测试通过，0 跳过。反射证据含单个浮点间距扰动和非零极小值反例。补偿积 2520 项、标量 8940 项、摘要 26 项、网格 92 项和圆角 cFSM 拒绝路径 60 点通过。
- ST170 纯弯回归 48 点、480 个模态。纯压示例、K2-R3 集成与自适应检查退出 0。其他任意截面、网格与轴力比例组合、干净离线机及其他平台为 NotRun。开口 ST170、历史 84 阶超时与 48 点无根原工程保持 Blocked。

## 交付和复现

数值提交 7c1e637ca23b22c849706e4eb031605c9f92a138，菜单与试验提交 4060181b38c5baf0bacabe1722c876ef770f9520，发布源码 ad94354506eae87498654e65c6570b345f153af8。变更文件可用 `git diff --name-only 7e42ba8 HEAD` 列出。

Animusphere-V1.0.1-Windows-x64-Channel.zip，80270923 字节，SHA-256 为 `cdd93e570f308b562f24abee161c07140424a74ec91622c24c7c911bf35b4e8c`。CRC 与回读清单 351 项通过，示例从空白工程生成。用户工程和重算副本均未打入 ZIP 或提交。

本机记录在 artifacts/channel/before 和 artifacts/channel-rc 下。复现构建沿用[前次方法](bending.md)，使用上述发布提交和新的输出目录。下面用包内派生示例复跑数值检查，原件的过期状态另行验证。

```powershell
$root = Join-Path $PWD 'artifacts/recheck-channel'
$exe = "$root/readback/Editor/Animusphere.Desktop.exe"
$example = "$root/readback/examples/圆角C200_纯弯.animusphere"
$argsList = @('--verify-channel-bending',"`"$example`"",'channel-loads',"`"$root/checks/channel`"")
$job = Start-Process $exe -ArgumentList $argsList -WindowStyle Hidden -Wait -PassThru
if ($job.ExitCode) { throw 'Desktop verification failed' }
matlab -wait -singleCompThread -batch "addpath(fullfile(pwd,'tools','Reliability','Reference'));verify_bending(fullfile(pwd,'artifacts','recheck-channel','checks'),fullfile(pwd,'artifacts','reference','final','upstream'),true)"
```
