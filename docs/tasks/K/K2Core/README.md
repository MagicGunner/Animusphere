# K2-Core Windows x64 内部扫描交接

分支 `codex/k2-core` 从干净的 `35b7a74fd2c9310b53936b38508b0263488be4f5` 开工。受测实现为 `a6aa90881e43eb86b81822adf282112b4e76058a`，其后一笔提交归档证据。工作树为 `D:/00-Code/Animusphere-Worktrees/Animusphere-k2-core`。复核平台为 Windows NT 10.0.26300 x64、.NET SDK 10.0.115、VSTest 18.0.2 和 MATLAB 26.2 R2026b。准确 MATLAB 构建号在每份 MAT 的 `matlabVersion`。CUFSM 为 `ab449cef8d05bb489df591d2e5b4e74571a793f5`，G3-R 为 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`，原生 DLL 的 SHA-256 为 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。

## 上游和编辑器对标

上游输入来自锁定示例 `C_120X80X15X1/modelData.m`。编辑器以外尺寸 121 × 81 × 15.5 mm、零圆角、每直板三等分建模。MATLAB 单独按 H−t、B−t、D−t/2 构造两个编辑器中线网格。三组均取 E=210000 MPa、ν=0.30、形心均匀压应力 1 MPa、S–S、m=1。使用各自的中线面积设置参考轴力，t=1.00 时为 310 N，t=1.25 时为 386.25 N。每组按 60、100、300、600、1200、3000、6000 mm 扫描，每点请求前十根。

|网格|节点 / 条带|最低根最大相对差|控制半波长 mm|最大右 / 左残差|
|---|---:|---:|---:|---:|
|上游原网格|17 / 16|4.06101e-9|6000|7.35728e-15 / 7.35728e-15|
|编辑器 t=1.00 mm|16 / 15|6.08198e-8|6000|4.60745e-15 / 4.60745e-15|
|编辑器 t=1.25 mm|16 / 15|2.18468e-9|3000|4.43084e-15 / 4.43084e-15|

21/21 点通过。按 x/z 坐标、定向条带、约束、材料、应力和膜/弯曲 DOF 对齐后，比对两个原矩阵的 Frobenius 相对差。K 最大 1.749e-16，Kg 最大 4.339e-16。每点包含 MATLAB 与 C# 矩阵各自按列、little-endian binary64 字节计算的 SHA-256；C# 矩阵 SHA 与冻结认证信封相符。上游历史 FC A1 的七个最低根作为单独交叉检查列。[逐点数据](evidence/points.csv)

210 个发布模态均为孤立根，最小 MAC 为 0.999999999999999。按每根左右向量分别对原 Kff/Kgff 回代，单值 `BucklingMode.NormalizedResidual` 取两侧较大值。表中 `independent_right` 由 MATLAB 以自身组装的矩阵和 C# 输出的全自由度向量计算。解析对角矩阵另行验证了截簇，预期谱以 1、2、2 开始，请求两根，实际发布三根。二重根簇维数 2，MATLAB 以解析坐标子空间测得最大主角 0 rad。[逐根数据](evidence/roots.csv) · [边界簇](evidence/boundary-cluster.csv)

两个厚度从同一个桌面编辑器经 ValidateAndFreeze 和 DI 内部服务完成真实七点扫描。100 mm 处的最低荷载因子分别为 68.7920559453 和 107.8645680043。运行见证覆盖了原序进度、取消、输入残差限值拒绝、域外自定义网格拒绝、同源选点与模态取回、编辑失效、旧操作和错误网格 hash 的发布拒绝。上游网格用非连续外部 ID 在验证入口直达同一组装和认证映射路径。原始观测含节点、条带、材料、应力、K/Kg、全向量和逐点诊断。[原始观测](evidence/observations.zip) · [压缩包逐项清单](evidence/observations-manifest.csv)

## 接线与复跑

UI 从 DI 取 `IInternalFsmAnalysisService`。冻结有效输入后，在工作区调用 `BeginAsyncOperation`，把 token 的 CancellationToken 传入服务。回到工作区/UI 线程后调用 `workspace.TryPublishInternalResult(token, input, response)`。该方法核对当前项目、编辑版本、操作代号、认证结果、输入及网格摘要，再绑定真实结果。曲线和模态采用原长度索引、1 起始模态号及簇 ID；簇 ID 是信封中从 0 起始的序号加 1。内部服务只接受任务规定的编辑器签名扫描。解算、物理对标、收敛、分类和工程验收分别记录。

在任务树根执行以下 PowerShell 命令。脚本打印本次独立输出目录，其中有完整 TRX、生产锁与 Worker 观测、实际扫描、对照表和进程退出码。

~~~powershell
./docs/tasks/K/K2Core/Verify-K2Core.ps1 -NativeDirectory 'D:/00-Code/Animusphere-Evidence/releases/K1-Integration-273dc71-win-x64/Editor/native/win-x64'
~~~

锁定还原、Release 构建、解算方案全测、`--verify-b-production`、`--verify-k2-core` 和 MATLAB 对照均退出 0。构建 0 警告、0 错误，测试 314 通过、0 失败、0 跳过。生产入口七处仍锁定，冻结 Worker 通过资源拒绝、取消、隔离、超时及显式恢复后重算检查。[最终命令与退出码](evidence/commands.jsonl) · [生产锁及原预算](evidence/production-and-budget.json)

独立基准导出使用以下命令序列，各项退出 0。复跑时向新目录写入，MAT 文件头含生成时间。Mat 文件包含全精度普通 FSM 根、向量和矩阵；普通解直接调用锁定 stripmain，K/Kg 单独调用同版 klocal、kglocal、trans 和 assemble。基准和实际观测压缩包的字节数及 SHA-256 见清单。[导出脚本](export_reference.m) · [二进制清单](evidence/binary-manifest.csv)

~~~powershell
$exportDir = Join-Path $env:TEMP ('K2-reference-' + [guid]::NewGuid())
New-Item -ItemType Directory "$exportDir/output" -Force | Out-Null
git -C D:/00-Code/cufsm-git archive --format=zip "--output=$exportDir/upstream.zip" ab449cef8d05bb489df591d2e5b4e74571a793f5
Expand-Archive -LiteralPath "$exportDir/upstream.zip" -DestinationPath "$exportDir/upstream"
$helpers = (Resolve-Path docs/tasks/K/K2Core).Path
matlab -batch "addpath('$helpers'); export_reference('$exportDir/upstream','$exportDir/output')"
~~~

早期执行记录：首次宿主检查退出 2，校验夹具沿用了编辑器默认构件实长模式，已显式选择半波长；首次矩阵摘要对照因 MATLAB 未安装 Java 退出 1，改用 Windows certutil；新增测试的首次编译因缺少 Xunit 导入退出 1；首次工作区发布因对带 ReadOnlySpan 构造参数的对象直接做 JSON 摘要退出 2，已改为按实际输入、网格、后端版本和有序特征对生成摘要。以上均已重跑通过。

## 集成范围

实现改动包括核心域检查、桌面内部服务/认证映射、DI/自检入口、Workspace 内部结果发布与簇一致性校验，以及 K2 专项测试。文件级清单用 `git diff --name-status 35b7a74fd2c9310b53936b38508b0263488be4f5 HEAD` 查看。独立验证数据仅归档在本目录。Linux x64、macOS ARM64、干净客户机及最终集成包的窗口交互为 NotRun。总控接收 Core 和 UI 后负责合入、窗口交互与最终包验收。工程适用范围和 B/B-K 生产准入仍待人工签署。
