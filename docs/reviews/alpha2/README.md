# 第一批独立审查与 A1 内部交付 · 2026-12-06

本地分支 codex/integration-p3，起点 alpha2-plan-base = aaf7ec3584cbba1ca1074bc106249eced41533ae。六个任务检出均干净，提交均为起点后代，差异在任务范围内。分项合入保留父提交和原证据。产品 A1 c6516a971ad00937c5781f06a108c6ade80aaafa。算法 B-L 0a8afda22e00dc294ea249cb67e44fcadeb69ae7。B-G 见固定标签 alpha2-b-g。下发以[任务表](../../NEXT_TASKS.md)为准。

|任务 HEAD / 本地合入点|结论|
|---|---|
|[SHELL](../../tasks/ALPHA-SHELL/acceptance.md) 1d23194 / 01722cb|接受端口、单工程、锁定服务和窗口。作者独立临时程序 41 项、6 图，非持续集成测试。总控补 Bootstrap 接线、标题与关闭保护，嵌入真实 H。|
|[I18N](../../tasks/ALPHA-I18N/acceptance.md) 726dc4a / 1cccc58|独立回归 41 项通过。原壳混合大小写及跨模块键注册失败，现统一映射到 shell.ui 小写键，运行时审计通过。编辑器双语待 UI。|
|[J-R](../../tasks/J-R/README.md) d3f635a / 182358b|本算例根因定位通过，无生产补丁。首次差为节点应力 1 ULP，换入冻结应力不改变计数。轴对齐变换中 atan2 后再算三角函数产生非零分量，改变中性轴核。双向单因素及 N2-PRE 独立旋转证据相符。J 的 42/42/12 与解析模型一致，MATLAB 48/42/6，N 重建 48/48/0。J 最低六根相对 MATLAB 最大差 6.98e-15，原式残差 3.57e-18。常规组装保留，正式等价性由 N2 签。|
|[CERT](../../tasks/CERT/README.md) efaed17 / 75320d8|接受试验和证据，拒绝正式认证。作者 22 个反例通过。总控逐项核 179 个输入与 G2 哈希，167 个成功项正/负/无穷/交付数一致，7 个不足，5 个不适用。另有两项正确性/覆盖门槛，见下。|
|[B2](../../tasks/B2/README.md) 7a62b96、75e52ad / a786bd2|兼容双轴字段与原生审批分别签 B-L、B-G。双轴 4 项、架构 6 项专项复跑通过。主轴只做内部修复。原生限隔离源码，装载与分发条件另验。|
|[N2-PRE](../../tasks/N2-PRE/README.md) f74b468 / 5360aef|CR-v1 两项完整七根前缀具备有条件晋升资格，待正式 N2。S-S 第 30/31 根 QZ 虚部保留 Failed。四项 MATLAB 共轭列取实部失秩，另四项 QZ 尾谱失败，分别保留。FC-B 限研究投影与拒绝反例。|

## 必修项

[边界重放](boundary.py) 在原 CERT 环境退出 1。令 g=1000000000001，K=diag(g−1000000,g)，Kg=gI。请求一根，精确相对间隙 1000000/g < 10⁻⁶。实际返回 Certified 1，漏交第二列。标量认证将 Arb 上下界转最近 double，再做浮点分离，可能把簇拆开。应保留严格区间或精确比较至输出。此例最低值本身未见错误，违反完整簇要求。高精度过程若沿用同样出口也不能放行。

实际 J 的 C-C 轴压原对 UncertifiedSpectrum，0 根。对称化版返回 7 根只证明派生输入。属于安全拒绝后的覆盖缺口。两项交 CERT-R，分别按 [ADR-0009](../../adr/ADR-0009-delivery.md)处理。J 闭口纯弯已得 6 根，首根约 830.482461。停止额外尾根精度研究。性能优化延期，预算内允许慢认证。

## 构建、实跑和边界

Windows x64，SDK 10.0.115。主方案及 docs/tasks/ALPHA-I18N/tests/Animusphere.Desktop.Localization.Tests 分别 locked restore、Release build --no-restore、test --no-build，全部退出 0，构建零警告和错误。A1 为 270+41，算法合入后 282+41，零跳过。专项复跑计入总数。冻结 71、C-R 20、FC-B 59 个文件哈希通过。大型数学实验复用任务证据，未重跑全部。CERT 新反例失败另计。

A1 发行目录 D:/00-Code/Animusphere-Evidence/releases/Alpha2-A1-win-x64。ZIP 80182759 字节，SHA-256 `9b98acae47cb415c5ab0e9cc58bb8f5f2dad9f1606e1025ad30f02110bbc4569`。核对 278 文件与 ZIP 清单。移除 SDK 搜索路径后 EXE 加载包内 coreclr，正常打开响应窗口并关闭。包内 --verify-shell 实际显示窗口，检查语言、资源审计、哈希、dirty、草稿与求解锁，保存两张图。算法合入后源码同检查通过。干净机器、其他 RID 和人工试用待验。见[操作说明](TRIAL.md)。

## CI 交 B

现有 CI 包含核心测试及启动 smoke。自动审批拒绝总控写共享 CI，原因是 B 独占。下列专项在本地通过，远程 CI 尚未接入。请 B 在桌面作业添加前两步，在 Windows 增加第三步。最后一条为本地打包复现，使用全新目录。

```powershell
dotnet restore docs/tasks/ALPHA-I18N/tests/Animusphere.Desktop.Localization.Tests --locked-mode
dotnet test docs/tasks/ALPHA-I18N/tests/Animusphere.Desktop.Localization.Tests -c Release --no-restore
dotnet run --project src/Animusphere.Desktop -c Release --no-build -- --verify-shell "$env:TEMP/a1-check"
pwsh -File scripts/Publish-A1-Alpha2.ps1 -Revision alpha2-product-a1 -Out D:/00-Code/Animusphere-Evidence/releases/A1-recheck
```
