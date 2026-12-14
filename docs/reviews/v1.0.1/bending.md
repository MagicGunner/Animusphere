# V1.0.1 弯曲修订版验收

2026-12-14 · Windows x64 · 普通 FSM 线弹性屈曲。参阅[上一候选验收](README.md)和[便携包说明](../../../tools/Reliability/START.md)。

## 复现与修复

闭口 ST170×4，外 R40，E = 210000 MPa，ν = 0.3，S–S，m = 1。原工程为正 Mx 纯弯，直段 4、圆角 8，192 阶。原工程附带的 7 个点对应旧输入，状态为过期。按现有草稿重算，旧版在 180.052 s 超时，只完成 2 点，中断于半波长 50.5941 mm。诊断见本机 artifacts/bend/before/steps.txt。

弯曲应力换号，少数倒数特征值非常接近零，全谱认证反复进入昂贵的高精度计算。现仅对该子空间做 288 位精化，连同交叉项重新构造全谱包络，以区间 LDL 校验零点惯性。长半波的 QZ 候选增加补偿投影和高精度 Rayleigh 回算，复查左右残差。无法证明时仍回退或拒绝发布。未截零、放松容差、延长 180 s 限时或提高 240 阶上限。

右上角「关于软件」集中显示适用范围、分类、来源、工程状态详情与哈希。主界面保留结果状态、未保存标志和操作错误。原工程只读，重算副本的输入快照摘要与原件一致，保存后关闭、重开，结果为 Current，选中模态可解析。包内另有独立生成的示例，不含用户文件。

## 桌面实测

每行均为正 Mx，半波长 40～10000 mm 的 48 个对数点，每点 10 模态，共 480 个。192 阶纯弯直接读取原草稿，其余为派生验证。240 阶改为直段 7、圆角 8。耗时为桌面计算命令单次计时，部分任务并行，不能用来比较两种网格的速度。

| 工况 | 阶数 | 耗时 s | 最低采样点半波长 mm | 临界轴力 kN | 临界弯矩 kN·m |
| --- | ---: | ---: | ---: | ---: | ---: |
| 纯弯 | 192 | 25.538 | 102.381 | 0 | 149.022 |
| 纯弯 | 240 | 20.188 | 102.381 | 0 | 148.693 |
| 等比例压弯 | 192 | 16.735 | 10000 | 209.148 | 20.915 |
| 等比例压弯 | 240 | 21.790 | 10000 | 209.106 | 20.911 |
| 固定轴力压弯 | 192 | 43.011 | 102.381 | 10 | 148.511 |
| 固定轴力压弯 | 240 | 43.700 | 102.381 | 10 | 148.182 |

纯弯参考应力最大绝对值为 1 MPa。原网格参考弯矩为 122051.9513 N·mm，最低点 λ = 1220.972527。固定轴力只放大弯矩，等比例路径同时放大 10 kN 和 1 kN·m，其最低点在扫描右端，不能据此认定内部谷值。两套网格纯弯最低读数相差约 0.22%，跨网格差异与同模型数值误差分开评价。网格收敛和设计承载力均未认定。

192 阶另测 −Mx、+Mz、−Mz 三个方向，每个方向测上述三种工况，半波长 40、303.219、1000、10000 mm，全部通过。新增方向限匹配 ST170 圆角模型的单轴弯曲。未扩大 cFSM 适用域，方管仍未分类。其他轴力比、全部网格与阶数组合、双轴弯矩、其他平台及干净离线机为 NotRun。开口 ST170 和历史 84 阶超时、48 点无根原工程仍为 Blocked。

## 数值对照与回归

- MATLAB R2025b 在隔离的 CUFSM ab449cef8d05bb489df591d2e5b4e74571a793f5 副本中按名义尺寸重建截面，独立组装 K 和 G。固定轴力先扣除预载几何刚度。全谱对称倒数解与广义 QZ 分别核对根、末端根簇、模态子空间和内力方向。324 点、3240 模态全部通过。最大相对误差分别为 1.134×10⁻⁷ 和 1.109×10⁻⁷，低于 0.1% 上限。外部复算最大右残差 4.251×10⁻¹⁵ 以内，最低子空间 MAC 0.999999986。左残差由程序内部检查。本机明细位于 artifacts/bending-release/checks/bending.csv。
- SDK 10.0.116 锁定还原、Release 编译、测试、发布、后端和截图检查退出 0。无警告或错误，428/428 通过，跳过 0。补偿积 2520 项、标量 8940 项、摘要 26 项、网格 92 项及圆角 60 点检查通过。解压回读的 product、b-production、k2-r3-integration、k2-r3-adaptive 和弯曲三组检查通过。日志见本机 artifacts/bending-release/evidence 与 checks。
- 两份纯压示例复测，84 阶 92 点 920 个模态 7.441 s，192 阶 48 点 499 个模态 12.735 s。逐根比对上次独立 CUFSM 与 QZ 参考表，最大相对误差分别为 1.002×10⁻⁶ 和 5.603×10⁻⁹ 以内，根簇一致。

## 复现入口

在源码根目录准备新的输出目录，并将上述 CUFSM 只读快照解到 artifacts/reference/final/upstream。以下使用示例复跑，原工程过期状态只在原件上验证。

```powershell
$root = Join-Path $PWD 'artifacts/recheck-bending'
$app = "$root/Animusphere-V1.0.1-Windows-x64"
pwsh -NoProfile -File scripts/Publish-BProductionWin64.ps1 -Output $app -Evidence "$root/evidence" -Revision 600010f744838f9e97fa7954aa13606fca9461e2
pwsh -NoProfile -File tools/Reliability/Startup/Make-Examples.ps1 -DesktopDirectory "$app/Editor" -Destination "$app/examples"
python -X utf8 tools/Reliability/package.py $root
foreach ($suite in 'main','limit','directions') {
    $params = @('--verify-st170-bending',"`"$root/readback/examples/ST170_纯弯.animusphere`"",$suite,"`"$root/checks/$suite`"")
    $process = Start-Process "$root/readback/Editor/Animusphere.Desktop.exe" -ArgumentList $params -Wait -PassThru -WindowStyle Hidden
    if ($process.ExitCode) { throw $suite }
}
matlab -wait -singleCompThread -batch "addpath(fullfile(pwd,'tools','Reliability','Reference'));verify_bending(fullfile(pwd,'artifacts','recheck-bending','checks'),fullfile(pwd,'artifacts','reference','final','upstream'))"
```

基点 06e46406d24655578925ca8cdbd2d5df13b00559，数值修复 9c44878b3b9ed52c8a0d8dc8c9a22c01f806d339，桌面与发布源码 600010f744838f9e97fa7954aa13606fca9461e2。另提交对照脚本、示例生成、打包和验收记录。[变更文件清单](bending-files.txt)。

Animusphere-V1.0.1-Windows-x64-Bending.zip 共 80264839 字节，SHA-256 为 `b60ec96a3b813ac4f64184d539f6f1b48a014bc4e0338a64292f659cd755fb56`，CRC 和回读的 350 项清单均通过。
