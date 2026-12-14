# 手动修改截面后失效的排查与复测

2026-12-14 · Windows x64 · [上版验收](channel.md) · [运行说明](../../../tools/Reliability/START.md) · [变更清单](generality-files.txt)

## 结论

普通 FSM 扫描可处理通用开口路径、单闭环。旧版在几何和离散改变后不够稳健，具备准入资格仍可能在数值认证时超时。三个文件都能进入求解，共两套不同输入。两份 C 型钢的 input.json 和 editor-draft.json 完全相同，均为 33 节点、132 阶。已把文件名和实际网格分开记录。

| 原文件或派生输入 | 模型 | 旧版复现 | 新包计算时间 | 点数 / 模态数 |
| --- | --- | --- | ---: | ---: |
| 1 | 170×170×2 外 R4，4/4，128 阶，纯弯 | 180.082 s 超时，9 点完成 | 11.648 s | 48 / 480 |
| C 型钢 132 阶 | C210×100×50×2 外 R4，4/3，固定轴力压弯 | 180.094 s 超时，22 点完成 | 35.804 s | 80 / 800 |
| 文件名为 184 阶 | 同上，实际 132 阶 | 输入相同，旧版单独重跑 NotRun | 39.219 s | 80 / 800 |
| 派生 184 阶 | 同一 C 型钢，5/5，46 节点 | NotRun | 51.176 s | 80 / 800 |

原件仅打开，重算另存，原件 SHA-256 未变。所有副本均逐项比对输入 JSON，关闭重开后结果为 Current，可定位模态。另从文件名为 184 阶的原件执行标准网格命令、另存、重开，阶数 132 → 184 → 184，变更后与重开后输入摘要相同。与派生 184 阶相比只差标识、来源和摘要，几何、加载和求解输入一致。无法从存档还原原操作顺序。

旧版在 cd98cb511c262aac410d8d342ca30b996fb2a161 的求解与桌面流程上仅加保存工程复测入口。新包实测使用解压回读的桌面程序，部分进程并行，时间是本机一次命令耗时。原始 48 个半波长为 40～10000 mm，开口扫描自适应加密。132 与 184 阶模型的 80 个共同长度点首根相对差最大约 0.118%，这是网格变化，不能用同模型对标替代收敛验证。

## 根因与修复

- 方管几何刚度的反射轴随闭环起点改变，旧版仅检查固定顺序的近对称块。新方法对候选循环反射逐项核验 SᵀGS = −G。在每个不变连通分量利用正负子空间维数差证明核维数下界，再由含零圆盘总重数和列号匹配证明等号。该方管有四个无穷根。严格对称块还用区间 LDL 证明其余秩和惯性。
- 开口弯曲有倾斜圆角单元。分段改变会影响舍入及镜像关系。对此次 C 型钢，微小倒数根不能强制归零。单项弯曲和固定预载均在局部能量互易性检查后对每对自由度计算一次变换，原始全矩阵不做事后平均。三套网格的装配与逐项变换对照相对 Frobenius 偏差不超过 10⁻¹⁴。
- 长半波条件下采用补偿投影和 Jacobi 旋转修正试探基，按局部谱间隙选择小子空间精化。只改变候选生成，保留原矩阵左右残差、秩、重根簇、谱计数与超时控制。更改未按文件名或尺寸分支。240 阶 C 型钢六点扫描优化前后在开发与发布环境分别约 57 s 和 12 s，包含并发差异。

## 适用范围与证据

- 正 Mx，默认钢 E=210000 MPa、ν=0.3，S–S、单项 m=1，普通 FSM。上限 240 阶，初始 2～60 点，半波长 40～10000 mm。钢材改变、负向和换轴、边界条件与实长另有准入限制。圆角 C 型钢及方管保持未分类。软件不作设计承载力或合格判定。
- 三个原文件和 17 组派生验证共 20 次，19 套不同输入。除 184 阶全扫描外，16 组各测 40、120、300、750、2400、6000 mm。逐项改变高度、宽度、卷边、厚度、圆角、轴力、荷载路径、分段及方管边长。两种 240 阶均为六点验证，240 阶全区间和任意参数组合为 NotRun。
- MATLAB R2025b 使用只读 CUFSM ab449cef8d05bb489df591d2e5b4e74571a793f5 隔离副本，独立重建中线及组装，分别求解对称倒数问题与广义 QZ。384 个采样点、3840 模态全部通过，含重复文件。最大相对误差分别为 4.478×10⁻⁶ 和 3.060×10⁻⁶ 以内，右残差小于 7.2×10⁻¹⁶，最低子空间 MAC 大于 0.9999999999。另核对根簇和内力换算，左右残差由产品检查。
- .NET SDK 10.0.116 锁定还原、Release 构建、测试、发布、后端和截图检查退出 0，无警告或错误，431 项测试通过，跳过 0。反射扰动测试、补偿矩阵积 2520 项、标量 8940 项、摘要 26 项、网格选项 92 项、圆角分类拒绝检查 60 点通过。上一轮圆角 C200 三工况另测 242 点、2420 模态并独立对照通过。ST170 纯弯 48 点、纯压示例、K2-R3 集成与自适应回归退出 0。
- 干净断网 Windows 以及其他平台 NotRun。旧任务缺失的开口 ST170、历史 84 阶超时、历史 48 点无根原工程仍为 Blocked。

## 复现与交付

数值提交 463a2001af7f5bdbee429b321aaa8ab67fcf49b9，装配提交 b262b3b1d0fbe4adad71ef2f5476e21b25ab2e87，发布源码 5e003f6ab8bf32df219630ef8bb1923ccbacc66d。包 Animusphere-V1.0.1-Windows-x64-General.zip 共 80274810 字节，SHA-256 为 `ab50c2e2867be33c170f38c1125ff2735ebbfbdd088b0b3fdc3c6f973919816e`。CRC 和解压清单 351 项验证通过。用户工程、重算副本与逐点输出仅留本机。

原版复现记录位于 artifacts/generality-old，新版位于 artifacts/general-rc 的 evidence、checks 和 regression。复建使用[构建命令](bending.md)及本轮发布源码。以下命令在仓库根目录执行，$root 指向新的发布回读根，$originals 指向三份原件目录。对照脚本使用上述原始 CUFSM 快照。

```powershell
$bin = "$root/readback/Editor"
pwsh -NoProfile -File tools/Reliability/Startup/Make-Variations.ps1 -DesktopDirectory $bin -Destination "$root/derived"
$cases = @(Get-ChildItem -LiteralPath $originals -Filter '*.animusphere') + @(Get-ChildItem "$root/derived/*.animusphere")
foreach ($item in $cases) {
    $argv = @('--verify-saved-scan',"`"$($item.FullName)`"","`"$root/checks/$($item.BaseName)`"")
    $job = Start-Process "$bin/Animusphere.Desktop.exe" -ArgumentList $argv -Wait -PassThru -WindowStyle Hidden
    if ($job.ExitCode) { throw $item.Name }
}
matlab -wait -singleCompThread -batch "addpath(fullfile(pwd,'tools','Reliability','Reference'));verify_bending('$root/checks',fullfile(pwd,'artifacts','reference','final','upstream'),false,true)"
```
