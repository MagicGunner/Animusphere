# P2 独立阶段审查 · 2026-12-06

**结论**　接受 E 的同网格形心几何轴加载及 H 的桌面输入预览。G-R 与 N 作为受限试验和独立证据集成。普通 FSM 工程求解验收 Failed，K 等待。J 可独立开始。此阶段未签署工程适用范围。

## 版本与复跑

原开发基点 e90179d04f676d357ffa3c2ba14c904392f8a7ed。初始 master f386379，fetch 后领先 origin/master 一条工作树规则提交。四个任务无本地修改，逐一核对从原基点到提交的写入白名单。在 codex/integration-p2 独立合入。

|任务|原始 HEAD|集成提交|边界|
|---|---|---|---|
|[E](../../tasks/E/acceptance.md)|c933bc8|82a256f|属性及加载，另修复 dc9ef38|
|[H](../../tasks/H/acceptance.md)|43a90c8|0b97c9e|桌面输入，另接线 cb92e1a|
|[G-R](../../tasks/G/refined.md)|9c20cb4|c9cceed|两个后端均 internal，无生产注册|
|[N](../../tasks/N/README.md)|4212a9d|484dbf5|独立比较器、负向例、失败输入与报告|

Windows x64，Git 2.51.2.windows.1，SDK 10.0.115，MATLAB R2026b，Python 3.11、NumPy 2.4.6、SciPy 1.17.1、LAPACK 3.12.0。按[锁定命令](../../adr/README.md)还原、Release 构建、全测、自检退出 0。484dbf5 通过 219 项，cb92e1a7d4737e4baa28be68f768d5a6607ac646 通过 220 项，无跳过，产品构建零警告。该[代码提交 CI](https://github.com/MagicGunner/Animusphere/actions/runs/47542914856) 的 Windows x64、macOS ARM64、Linux x64 各 220 项通过，两桌面另有 V 各 14 项。CI 含托管构造例与冻结矩阵断言。Linux/Mac 外部独立全谱、96 阶、MATLAB 及真实交互仍 Blocked。

依照 [N 复跑流程](../../tasks/N/reproduce.md)，以 484dbf5 同时包含 G-R、N 的集成树代替两棵原树。额外适配器仅在该提交的临时归档中编译。新建仓库外目录 `$p`，OPENBLAS_NUM_THREADS 和 OMP_NUM_THREADS 均为 1。

|入口|退出|本轮观察|
|---|---|---|
|test_compare.py、inventory.py|0、0|6 项比较器测试及 969 个 ID|
|run_export.ps1、frozen.py 新导出|0、1|71 个文件 SHA-256 与原清单一致，两个截簇失败|
|G.Refined 详细输出、backend.py|0、0|14 构造例、9 对冻结矩阵|
|observe_box、box_certificate.py|0、0|隔离 MATLAB 请求 6、8 根，原始 binary64 整数化证书|
|N.Probe 后 extra.py，含 --matlab|1、1（比较器）|大阶拒绝及原坐标 QZ 误判|
|compare_qz.py、verify_refined.py --require-raw-stress|0、1|G1 历史反例重现，压力例失败|
|`python -B docs/reviews/p2/check.py D:/00-Code/pyCUFSM $p`|0|独立 110 位计算、变换、矩阵及积分交叉检查|

## 谱与误差分层

1. **实际漏根**。G1 遗漏 TinyMu 的 10¹⁶，len_100 三个高阶候选残差超限。GR1 返回 TinyMu 的 1、10¹⁶。14 个构造例全符合指定成功/拒绝行为，其中 6 个 Completed，8 个 Failed，包括不安全 K、请求不足等。
2. **通过范围**。9 对矩阵 700 个有限根，660 正、40 负，最低正根请求 82/82，无缺失或额外根。对 MATLAB 前缀最大相对差 2.889×10⁻⁷，对 QZ 全谱最大 2.107×10⁻⁷。原式最大残差 **8.231×10⁻¹³**（bend_30）。len_100 返回 10/10，该例 76 对最大 **4.498×10⁻¹⁷**。最大 1−MAC <8.6×10⁻¹⁴，簇主角约 1.05×10⁻¹¹ rad，MATLAB 冻结向量只覆盖 52 列。参见[逐例报告](../../../benchmarks/reports/N/backend.txt)。
3. **适用范围与认证失败**。ExactInertia.MaxOrder=16 限制非对角歧义谱的精确检查。K=I 的零/弱方向块在 16 阶通过，17、64 阶即使最低根 1/n 明确仍整组拒绝。GR1 对原始及严格对称的 96 阶闭口纯弯返回 0/6（UncertifiedSpectrum）。这是可用性失败，没有发布可计算前向误差的错误根。该输入为直角箱 170×170×4 mm，S-S，L=3000 mm，项 1,2,3，Mx=+1 kN·m。R40 与其他端部须另验。
4. **参考算法误差**。上述 96 阶原 MAT 的非零十六进制条目哈希 `0306390ef5b1c6ddc836e29e6563a3a5e956bb463f6367067832a476ab2acd0e`。精确秩 K=96、G=90、链矩阵=186。按 S-S 三块验证特征多项式及隔离区间，共 48 正、42 负、6 无穷。双精度 QZ 为 42、42、12，漏计 6 个约 10²⁴～10²⁵ 的有限正根。MATLAB 前六约 830.48246、994.25832、1008.32672、1405.51931、1498.27361、1833.28555，位于证书区间。此计数对应实存矩阵的舍入细节，不能外推到理想积分矩阵。[原输入](../../../benchmarks/reports/N/box-input.json) · [证书](../../../benchmarks/reports/N/certificate.txt)
5. **冻结参考截断**。ssUniformCompressionA200mm 的第 6、7 根约 6650.488812，ccUniformCompressionL3000mmM123 约 6018.210370。重导请求 8 根后簇闭合，与 GR1 的完整簇主角分别约 2.64×10⁻¹³、1.95×10⁻¹⁰ rad。原文件只含六根。补充版本等 C-R、N2，历史文件及清单保留。

### 27.28% 反例

[独立脚本](check.py) 从 binary64 精确转十进制。K=[[2,−1],[−1,5]]，G=[[1+d,1−2d],[1−2d,1+4d]]，d=2⁻⁵²。det(K−λG)=9(1−λ)(1−dλ)。110 位二次式求解给出 4503599627370496。原坐标 DGGEV 的 α≈4.74341649，β≈8.27511384×10⁻¹⁶，商 5732146505273198，误差 27.2792206%，原式 Frobenius 残差仅 2.31×10⁻¹⁶。微小分母对与舍入同阶的扰动敏感。

取整数列基 T=[(2,1),(1,−1)]，精确核对 TᵀKT=9I、TᵀGT=9 diag(1,d)。求解后 φ=Tψ，误差及复算残差均为 0。此解析基底有针对性，不能推断自动平衡可修复任意矩阵。d=2⁻⁵⁸ 时存储已失秩。分清输入舍入、变换误差和算法漏根。G-R 的 384 阶路径图单次约 514 ms，累计托管分配 8.39 MB，进程峰值 87.1 MB，MathNet 线程上限 1。此例未触发大阶精化。

## E 与 H

E 同网格中线面积、惯性积、形心轴应力及内力回算通过。开口薄条 J=Σbt³/3，单室闭口 J=4Ae²/Σ(b/t)，闭口剪心与翘曲属性明确不可用。压正，Mx=∫zσdA、Mz=−∫xσdA（形心坐标），保留惯性积。相同 ID 的重新离散在缺哈希时可能误用旧属性，已改为重新积分并加回归。等主惯性矩无唯一角度。采用弧度储存、边界显式转度和 helpers 正号作为 A-01 待审提案。非对称 Z 的两路径最大差 45.571558 MPa，反算 ±10⁶ N·mm。公共主轴荷载继续锁定，工程负责人签署及 N2 复核待办。J 仅使用已核定的形心轴或直接节点应力。

H 原交付为 MVVM 表单和文字摘要。按[接线申请](../../tasks/H/wiring-request-for-B.md)在组合根注入真实编辑器，增加等比中线、条带和节点显示，按外部 ID 连线。Windows 实际打开主窗口，依次切换四预设，负厚度使输入失效且清空图，恢复后显示有效网格，求解请求被拒绝。无模拟结果。单位、输入契约和静态隔离由 H 测试覆盖。跨平台鼠标/键盘、DPI、3D 验收待办。

[窗口截图](editor.png) 为 Windows 实际窗口客户区 RenderTargetBitmap，1200×800，SHA-256 `8e9fa6b9d9ce6ed62e666214715c2b2fccec8977f5cf2527b0b9ec56ebb592ef`。复跑时在仓库外建立 net10.0 控制台，开启 ImplicitUsings，引用桌面项目，将 [Check.cs.in](Check.cs.in) 作为入口，传入 PNG 绝对路径。此临时程序有 Bitmap.Save 过时警告。日常预览用 `dotnet run --project src/Animusphere.Desktop -c Release`。

[源码交叉审查](sources.md) · [后端决策](../../adr/ADR-0006-p2.md) · [后续任务](../../NEXT_TASKS.md)
