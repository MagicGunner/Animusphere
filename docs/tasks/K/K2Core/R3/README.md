# K2-R3-Core · Windows x64 内部试算

工作树 `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r3-core`，分支 `codex/k2-r3-core`。开工时分支无已修改或未跟踪文件，基点 `1a881a9472803f22c3de1ab5f12223af18b968e7`。受测源码 `2d72954e0702179d648a97a4c3db7570682a4316`，每个真实扫描的 Manifest.CoreCommit 均与此值一致。

## 接口与求解

已注入的内部分析服务实现 `IInternalFsmLoadingPreviewService`。向 PrepareLoading 传入当次实际网格和使用 N、N·mm 的请求。用返回的 VariableLoading、FixedAxialForceN 同时计算冻结输入和摘要。固定路径含两份按节点 ID 对齐的应力，零预载也有 FixedStress。旧纯压冻结输入沿原摘要验证。截面改变时，保留物理轴力 N0，重新计算面积、参考弯矩和两份应力。

- 纯压取 Nref=A×1 MPa，Ncr=λNref，σcr=Ncr/A。纯弯、固定轴弯按形心几何轴和方向选择带符号参考弯矩，将全网格最大绝对应力归一化为 1 MPa。沿用含 Ixz 的应力构造，压正、拉负，正 Mx 压 +z 侧，正 Mz 拉 +x 侧（对称轴）。
- 固定轴力逐半波独立组装 K、Kg(N0)、Kg(Mref)。对实际预载矩阵对 (K,Kg(N0)) 审查正定证据、整谱计数和首正根的有向包围。载荷乘数 1 在首根区间下方为稳定，上方为已失稳，单点区间 [1,1] 为已临界，其余接触或交叠为未确定。完整计数排除正根时预载路径可继续。稳定点将 K−Kg(N0) 的新缓冲区与 Kg(Mref) 送证。Ncr=N0，Mcr=λMref。
- 同比例以完整可变应力一次装配，Ncr=λNref、Mcr=λMref。临界总应力为 σfixed+λσvariable。点诊断保留矩阵摘要、证书运行 ID 和原坐标左右残差。数值拒绝保留空点及原下标，整批资源、超时、取消和技术失败沿用原执行状态。全谱计数排除正根且无阈值根时才报告 NoPositiveRoot。

## 实测

Windows x64 10.0.26300，SDK 10.0.115，G3-R 0.2.0-g3r-abi-v1，单线程，DLL SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。MATLAB R2026b 使用锁定 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 的临时归档。独立模型用 H/B/D/t=100/60/12/0.8 mm、每板三等分、S–S、m=1、a=40/375 mm。参考端独立生成坐标与荷载，用两点高斯积分构造惯性张量和应力，调用 CUFSM klocal/kglocal/trans/assemble 组装，使用原自由度的广义 QZ。

| 检查 | 实测 |
|---|---|
| 锁定还原、Release、xUnit | 退出码均为 0，构建 0 警告，343 项通过、跳过 0 项 |
| 正常桌面入口回归 | B 生产门禁、资源拒绝及回收，K2-R1 整簇，R2 参数化、取消、旧轴力和工程往返均退出 0 |
| R3 独立物理对照 | 15 组、30 点，24 点发布 240 根，3 点初始已失稳，1 点初态未确定，2 点无有效正根 |
| 同模型全部发布根相对误差 | 最大 8.369×10⁻¹⁰，门槛 10⁻³ |
| 原矩阵右／左归一化残差 | 最大各 3.120×10⁻¹⁵，独立矩阵回代最大 3.121×10⁻¹⁵，门槛 10⁻⁸ |
| 孤立模态、完整簇 | 228 个孤立模态 MAC 最小值按 CSV 精度为 1；其余 12 个模态按簇复核秩与子空间，最大主角 6.332×10⁻¹³ rad，门槛 10⁻⁶ rad |
| 矩阵、临界应力积分 | K、Kg_fixed、Kg_variable 最大尺度化 Frobenius 差分别为 1.316×10⁻¹⁶、1.343×10⁻¹⁷、6.243×10⁻¹⁶。每根以 A×max\|σcr\| 为轴力尺度，乘中线高度或宽度为弯矩尺度，三分量误差门槛均为 10⁻¹² |
| 荷载与边界 | 两轴正反向、零预载退化、固定 N0 单独放大 Mref 三倍、同比例参考 N/M 同增三倍、改厚度及 −0.5 kN 单位换算通过。全拉起点可随弯矩增量出现正根；全拉同比例算例计数排除正根 |
| 初态与根数 | 25 kN 固定压力在 40 mm 初始已失稳、375 mm 可发布模态。约 20.843 kN 在 40 mm 的首根包围含 1，保留 InitialIndeterminate。可精确认证的解析对角矩阵覆盖 InitialCritical；仅一正根而请求十根时为 Uncertified |

逐点状态及矩阵差见[点表](evidence/points.csv)，各阶带符号 N/M、λ、MAC、主角及残差见[根表](evidence/roots.csv)。[原始观测](evidence/observations.zip)含实测 JSON、30 个独立 MAT、解析边界检查、资源回归及测试 TRX，51 个条目逐项核验。[文件大小及 SHA-256 清单](evidence/manifest.csv)。压缩包 SHA-256 为 `8c725ada0af303e367b330d4aebcf327010ee81aee6700bf08a54f00dfcdb0b2`。

## 重放与交接

从指定工作树运行下列 PowerShell 命令，输出目录须为新目录。脚本构建独立的检查宿主，子进程沿用桌面 Worker 和部署校验。普通桌面入口的三项回归先于 R3 检查宿主运行。[最终逐条命令及退出码](evidence/commands.jsonl)共 12 条，全部为 0。

~~~powershell
./docs/tasks/K/K2Core/R3/Verify-R3.ps1 `
    -OutputDirectory (Join-Path $env:TEMP ("K2-R3-" + [guid]::NewGuid())) `
    -NativeDirectory 'D:/00-Code/Animusphere-Worktrees/Animusphere-k2-r2-core/src/Animusphere.Desktop/bin/Release/net10.0/native/win-x64'
~~~

实现文件为 `Loading/K2LoadingPreparation.cs`、`Bootstrap/InternalFsmAnalysisService.cs`、`Bootstrap/K2CertifiedPoint.cs`，单元测试为 `K2Core/K2LoadingTests.cs`。此目录的 Check.cs、Check.targets、compare_r3.m、Verify-R3.ps1 负责采集、独立组装与重放。开发期间的首轮检查宿主因缺依赖退出，首版孤立 MAC 比较器也在遇到物理重根时停止；最终宿主构建完整依赖，比较器按实际簇使用主角。完整重放时同时修正了验证宿主中间目录的项目引用。

本次给出内部 Core 数值证据。R3 四工况工程保存重开、编辑后失效及曲线／三维实机联动由 P3/UI 在最终集成 SHA 验收，本次 NotRun。R3 其它平台、工程适用性与发布签署为 NotRun；本次物理对照取上述一个网格和两个半波长。
