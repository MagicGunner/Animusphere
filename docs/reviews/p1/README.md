# 第二轮独立审查记录 · 2026-12-05

本轮称为 P1 集成。路线图的“普通 FSM 单项”验收尚未通过。接受 C 候选基准和 D、F 的分层实现。G1 仅保留为内部实验及反例。参见[决策](../../adr/ADR-0005-p1.md)、[状态与提交](../../PROJECT_STATUS.md)。

## C · 复现通过，N 独立确认待办

Windows x64，MATLAB 26.2.0.3386108 R2026b。只读 Git HEAD ab449cef8d05bb489df591d2e5b4e74571a793f5，前后干净。先复制导出工具至临时目录运行，修复路径保护后再从工作树运行。两次均使用新的隔离目录，均退出 0。原算例副本只改作者路径，另建观测副本。默认种子与 42、原路径修正版与观测版曲线差均为 0，最小 MAC 均为 1。单位换算后曲线最大相对差 4.32e-7，位移和转角分别处理后最小 MAC > 0.99999999999。未缩放的最小 MAC 仅 0.351。

与[清单](../../../benchmarks/fixtures/manifest.json)核对，71 个文件两次均同字节，清单仅 generatedUtc 不同。对 25 个已解析文件逐个取 git show 的原始 blob 验 SHA-256。一并复核 which -all 和原版/观测版路径顺序。doubler、cutwp_prop2、yieldMP、stresgen、shapef 取 helpers，assemble 取 analysis。不能依赖当前目录或 genpath 的偶然顺序。

Windows 检出曾把两份补丁转为 CRLF，导致补丁字节哈希不一致。Git 中的补丁原件为 LF。锁定补丁 LF 和 .bin 二进制并新增字节校验，未修改任何预期文件。导出默认使用仓库外新目录，补丁写入隔离目录。实测拒绝已有目录和原始仓库内的输出，避免覆盖或递归清理既有内容。

### A-01 勘误

锁定版本 [batchcufsm5 第 97 行](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/examples/batchcufsm5.m#L97) 已将弧度转度。[plasticbuild 第 73、80 行](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/interface/plasticbuild.m#L72-L80) 漏转。[plasticbuild_cb 第 94、147 行](https://github.com/thinwalled/cufsm-git/blob/ab449cef8d05bb489df591d2e5b4e74571a793f5/interface/plasticbuild_cb.m#L86-L147) 两处均已转换。此前 A 对批处理、C 对回调的归因均已纠正。本次核查源码调用位置，没有运行塑性界面。

非对称 Z 的 θ = −0.33463156 rad = −19.172976°。M11 项在 helpers/stresgen 为正、analysis/stresgen 为负，节点应力最大差 45.57156 MPa。以 C 暂定的主轴和正号，用独立二点 Gauss 中线积分回算分别得 +10⁶、−10⁶ N·mm。故意把 rad 当度传给 helpers，M11 = 946433.38，M22 = 23490.39 N·mm。官方均匀轴压无法识别这个错误。待 E 提交契约、N 复核及工程负责人审定前保持 A-01。

## D · 几何层通过

27 项覆盖 C、卷边 C、矩形管、大圆角方管。圆角按外半径或中面半径输入，内半径为派生值。同心等厚假定下 ST170 的中面边长 170−t，Rm=40−t/2，Ri=40−t，平直段 90 mm。41 档逐一验证坐标、连接、条带与区域、闭缝和几何量。拒绝非正内半径、直段消失、卷边干涉、重合、交叉、断连和错误拓扑。尖角单独处理。任意 ID、换序和反向有变换测试。

直段和角区分别加密，角区 2→32 分段检查弦长误差的二阶收敛。未证明荷载系数或模态收敛。网格校验含成对相交检查，大网格须限制资源并实测。E1 尚需图纸确认半径、壁厚、中面和焊缝理想化。

## F · 纵向积分和未放大采样通过

39 项包括端部、四阶差分导数、独立 Gauss-Legendre 积分、倾斜/反向、闭口连续性和稀疏项。S-S 单项半波长与构件实长分开，S-C 的 ξ=0 简支、ξ=1 固定。U/W/R 用 Y，V 用 (dY/dξ)/(mπ)。实长一、二阶导数分别含 1/L、1/L²。项号不等于存储槽位。S-S 对角、C-C 相差 2、S-C 相差 1 的非对角耦合必须保留。

[新增测试](../../../tests/Animusphere.Cufsm.Tests/IntegrationP1/FrozenProbeTests.cs) 用官方 5 点和派生 3 端部 × {123,135}，比较所有有序项对 I1～I5 共 295 个值。按长度幂 1、−1、−1、−3、−1 换算。按项读取 UV 交错后 WR 交错，英寸平移转 mm，R 不变。各条带两端和中点、5 个纵向位置逐一比较首模态未放大 XYZ，回到原单位绝对差 ≤ 1e−12 max(1,|参考值|)。这是对给定振型的重构测试。没有验证自组装矩阵、自动分类或 Mac 现场交互。

## G · 正式求解失败

[试验记录](../../tasks/G/README.md)的 14 例用 SciPy 1.17.1、NumPy 2.4.6、LAPACK 3.12.0 重跑。9 例谱分类吻合，含请求不足情形，4 例 K 被拒，TinyMu 漏 1 个有限正根。17 个配对根最大相对差 1.62e−14，不能抵消缺根。重根、近重根跨截断边界时比较完整子空间，构造例最大正弦约 1.37e−15。QZ 脚本退出 0 代表反例复现。

G1 分别缩放 K、Kg，对正定 K 做 Cholesky 和对称倒数谱，全谱恢复原尺度残差。允许 Kg 不定或奇异，不求 Kg 的逆。最小缩放主元平方 ≤1e−12 就拒绝，但主元检查不能保证良态。|μ|≤64nε max|μ| 只能说明倒数不可分辨。TinyMu 的 QZ α=1、β=1e−16，λ=10¹⁶，G1 排除它。Singular 的 β=0 则被倒数估成约 2.81e15。不能通过降低阈值或屏蔽大根解决。

### 冻结矩阵复核

原始单位，未重组装，little-endian 列主序。独立 QZ 使用齐次 (α,β)，下表为与 MATLAB 冻结正根的最大相对差。官方每点 10 根，耦合每点 6 根，派生纯弯前 10 正根。官方 50 对另从 shapes.bin 重算 ‖Kφ−λKgφ‖₂ / ((‖K‖+|λ|‖Kg‖)‖φ‖₂)，矩阵用 2 范数和 Frobenius 范数时最大分别为 9.54e−16 和 4.84e−16。

|探针|cond₂(K)|QZ 正/负|QZ 相对差|G1 相对差或状态|
|---|---:|---:|---:|---:|
|001|5045|76/0|3.66e−14|1.55e−15|
|020|1.52e4|76/0|1.33e−13|5.33e−15|
|029|4.46e4|76/0|2.45e−13|9.16e−14|
|055|2.02e6|76/0|7.50e−11|1.26e−11|
|100|1.71e10|76/0|4.01e−7|**Failed，0/10**|
|C-C 135|4.52e5|120/0|1.12e−11|7.82e−12|
|S-C 135|3.76e5|120/0|1.63e−11|2.17e−11|
|纯弯 5|5260|20/20|4.32e−14|1.93e−13|
|纯弯 30|1.45e5|20/20|6.56e−12|6.19e−12|

9 对矩阵均可 Cholesky，QZ 未见无穷根。Windows len_100 的三个高阶根残差 1.19e−8、2.01e−8、3.02e−8，超过默认 1e−8。G1 拒绝整组。前十个原始候选最大相对差 7.81e−7 仅供诊断。普通测试验证拒绝时零输出、缺口、超限原因和前十候选。严格测试要求整组成功，实跑退出 1，13 通过、1 失败。G-R 必须解决两类失败。配对的根值及采样检查不能替代 N 的逐根、模态及子空间复核。

## 重跑命令

在主目录用 Windows PowerShell，预装 .NET SDK 10.0.115、MATLAB 和带 SciPy 的 Python。下列命令除最后一项严格测试外均退出 0。原始 129 项 = 35 + C4 + D27 + F39 + G24。新增 14 项，共 143，无跳过。V 独立 14 项。Release 零警告零错误，桌面自检通过。

```powershell
dotnet restore Animusphere.slnx --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet run --project src/Animusphere.Desktop -c Release --no-build -- --smoke-test
Push-Location experiments/V
dotnet restore --locked-mode
dotnet test -c Release --no-restore
Pop-Location
$out = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
.\benchmarks\matlab\run_export.ps1 -OutputDir $out -KeepWorkDir -MatlabExe "D:\Program Files\MATLAB\R2026b\bin\matlab.exe"
python -B docs/reviews/p1/check_frozen.py $out
python -B tests/Animusphere.Cufsm.Tests/G/compare_qz.py
$env:ANIMUSPHERE_REQUIRE_G_SUCCESS = '1'
try { dotnet test -c Release --no-build --filter FullyQualifiedName~IntegrationP1 } finally { Remove-Item Env:ANIMUSPHERE_REQUIRE_G_SUCCESS }
```

正式数值门槛未变。独立诊断脚本只读，不随产品分发。Math.NET Numerics 5.0.0 托管 MIT，未引入新运行时包。CUFSM MIT 声明继续保留。NumPy、SciPy、OpenBLAS 的二进制附带许可未审定，不可直接打包为产品依赖。三平台 CI 验证托管测试，不含 MATLAB、外部 QZ、严格求解验收或实机渲染。
