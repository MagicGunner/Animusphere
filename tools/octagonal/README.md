# 八角管同模型数值复核

2026-12-22 在 Windows x64、SDK 10.0.116、MATLAB R2025b 运行。按 [K2 R32](../../docs/tasks/K/K2Core/R32/README.md) 的独立检查入口方式构建 [Check.cs](Check.cs)，复用桌面准入、组装、G3-R 和根簇认证。复核入口不随产品编译。下列复建命令在仓库根目录执行，输出目录须为新目录，原生库目录须含冻结的清单及 DLL。

```powershell
pwsh -NoProfile -File tools/octagonal/Verify.ps1 -OutputDirectory D:/00-Code/Animusphere-Evidence/releases/octagon-recheck -NativeDirectory D:/00-Code/Animusphere-Evidence/releases/Animusphere-V1.0.1-Windows-x64/Editor/native/win-x64
```

本次分两批运行脚本内的步骤。Release 验证入口构建两次、第一批 28 组扫描、第二批 D_fixed / E_fixed / F_prop / F107 四组扫描、最终 MATLAB 对照均退出 0。两批 Core DLL 的 SHA-256 均为 `732cb2bd50ee9cf06f668cfe710a5fcfbefcb341f36fb7b3a2eaaca77ffad6a7`。六项 [xUnit](../../tests/Animusphere.Cufsm.Tests/K2Core/OctagonalAssemblyTests.cs) 全通过，包含 40 和 10000 mm 斜板装配的精确对称性及与逐项变换的 Frobenius 相对差 ≤ 10⁻¹⁴。脚本整合后的单命令重跑为 NotRun。

## 对照范围

[MATLAB 脚本](verify_octagonal.m) 使用只读仓库的 git archive 副本，CUFSM 提交 `ab449cef8d05bb489df591d2e5b4e74571a793f5`。由输入尺寸独立求偏移直线交点、离散圆弧，按两点高斯积分重算惯性张量和应力。检查产品坐标、单元、壁厚和节点应力。材料 E = 210000 MPa，ν = 0.3，S-S 单项 m = 1。固定轴力在局部弹性刚度中扣除预载几何刚度。同比例路径将带符号轴力和弯矩共同计入变量应力。两条参考求解路径共享独立 CUFSM 组装的矩阵。

32 组、138 点、1417 个模态全部通过。广义 QZ 最大相对差 3.163×10⁻⁷，对称倒数法 2.473×10⁻⁷，上限 0.1%。独立右残差最大 2.959×10⁻¹⁵。每点请求 10 阶，边界根簇完整输出。按相邻根相对间距 10⁻⁶ 分簇，比较全部特征值和临界内力。单根 MAC 与重根子空间最小典型相关系数平方均 ≥ 0.999999999985。F 的 40 mm 前两根相对间距约 0.0506%，可分辨。B 在 40 至 120 mm 的四个采样点均补足至 11 阶。

正八角管纯压旋转 22.5° 的共同点全模态相对差 ≤ 1.433×10⁻⁸，循环重编号 ≤ 6.93×10⁻¹²。F 纯弯截面和荷载同转 90° 相对差 ≤ 4.32×10⁻⁹。F 拉弯从 17° 同转至 107° 相对差 ≤ 3.41×10⁻¹¹。另以 MATLAB 单独验证 17° 同转的双轴弯矩表示。固定 Mx 仅将 F 截面旋转 90° 时，80 mm 首根临界弯矩从 40.483 增至 54.656 kN·m。

## 网格与短波覆盖

纯压按 40、60、80、120、600、6000 mm 的六点扫描，均有效且均返回 64 个模态。下表差异为相同半波长首根相对右列加密网格的最大值。耗时含单次服务调用开销。

|算例|直板 / 圆角|阶数|秒|对照网格|最大差异|
|---|---|---:|---:|---|---:|
|A|3 / 0|96|0.840|4 / 0|0.14877%|
|A|4 / 0|128|2.485|6 / 0|0.10311%|
|A|6 / 0|192|1.967|—|—|
|B|3 / 2|160|1.425|4 / 2|0.11975%|
|B|4 / 2|192|2.172|4 / 3 与 5 / 2|0.02023% 与 0.05414%|
|B|4 / 3|224|2.743|—|—|
|B|5 / 2|224|2.803|—|—|

B 默认 4 / 2 保留作为起始网格。圆角弦段带来的属性误差和网格敏感性独立于同模型求解误差。A 在 600 mm 仍有约 0.103% 网格变化。上述抽样不能证明全曲线网格收敛。

另以 MATLAB 单独复核 A、B、D、E、F 纯压及 A、B 纯弯的 20 至 120 mm 共 14 个采样位置，首根采样最小值位于 60 至 80 mm。D = 72 mm、t = 1 mm、Ro = 3 mm 的 4 / 2 正八角管纯压在 30 mm 得到 876.18 MPa，低于 40 mm 的 961.26 MPa。正式区间下边界可能漏掉短波谷值，保持产品下限 40 mm。各点均为有限条弹性计算，未认定工程适用性或自动分类。

本地复核证据在 `D:/00-Code/Animusphere-Evidence/releases/v1.1-octagonal-qz/verification`。逐点见 octagonal.csv，独立短波见 short-matlab-only.csv，原始模态见 observations，命令结果见 matlab.log 和 observations/progress.txt。
