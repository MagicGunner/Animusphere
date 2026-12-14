# 计算失败时的本地矩阵日志

2026-12-14 · Windows x64 · [运行说明](../../../tools/Reliability/START.md) · [上版复测](generality.md) · [日志回读脚本](../../../tests/Reliability/check_failure_logs.py)

## 使用

在「视图 → 打开计算日志文件夹」查看 `%LOCALAPPDATA%\Animusphere\log`。与解决方案中的最近工程列表共用本机用户数据根目录。每次失败生成一个带 UTC 时间和随机标识的 ZIP。多次运行和同名工况不会相互覆盖。计算诊断的 K2.FailureLog 给出文件名，K2.FailureLogUnavailable 表示写入失败。未自动上传或清理。包内含几何、载荷、材料、标识与求解诊断，外发前请核查。

单次计算、加密及批量工况共用同一个求解服务。半波长与实长分开记录。全部认证成功或主动取消不生成日志。编辑器校验和准入预览未发起求解时不生成日志。若已进入服务但无可用矩阵，记录运行信息和冻结输入。进程被强制终止、断电、内存耗尽等情形不能保证留档。日志写入在计算定时器与求解槽释放后进行，先写临时文件，完整关闭后在同一目录更名。常规写入失败保留原状态与错误。

## 数据说明

- run.json 包括构建、系统、后端、输入摘要、时限、耗时、执行诊断、已完成长度及待查点目录。input.json 采用工程冻结输入格式。长度与内力沿用 mm、N、N·mm，材料应力单位 MPa。
- 仅为中断或无认证模态的点输出矩阵。若在两点之间或后处理时失败且没有问题点，最后一个成功点标记为 LastCertifiedContextOnly。初态失稳、无正根等状态保留原意，不能一概当作算法出错。
- point.json 含点状态、阶段、方法、矩阵阶数、对称性、缩放量、求解诊断和从零起算的自由度映射。CSV 无表头，按实际行列顺序写出双精度往返值。约束消元后可变荷载矩阵为 Kg，弹性刚度为 K。固定轴力路径先检查 K 和 KgFixed，进入可变荷载步骤才保存实际使用的 Keff = K − KgFixed。未重新组装或修改求解矩阵。
- 每次运行保留未认证点与最近一个完成点的只读缓冲引用。多点同时失败会增加内存与归档开销。结果发布、认证门槛及原有超时策略未调整。

## 验收

基点 `89b61bdbb2bf1a6c653df49df781aba73c386264`，功能 `9b02ac3e2799fd8d28b1e07f5fd487b3d6ab7089`，测试与构建 `a63167c60bfb8b84ca88c4416c8bed5e96ef4e9e`。分支 `codex/v1.0.1-reliability`。证据位于独立开发目录的 `artifacts/log-rc`。

1. SDK 10.0.116，`pwsh -NoProfile -File scripts/Publish-BProductionWin64.ps1 -Output <新包目录> -Evidence <证据目录> -Revision a63167c`。锁定还原、Release 构建、测试、自包含发布、后端及产品界面检查均退出 0。构建 0 错误及警告，431/431 测试通过，无跳过。中英文日志菜单绑定通过，系统文件管理器实际打开动作未手工验收。
2. `Make-Examples.ps1` 和 `python tools/Reliability/package.py artifacts/log-rc` 退出 0，351 项校验、解压回读一致。Animusphere-V1.0.1-Windows-x64-Log.zip 为 80286775 字节，SHA-256 为 `3ae831ef789ac9a2bc80ae3d47163b69c623187f5ffe9cd3cf89cf7b06de759a`。
3. 解压程序执行 `--verify-k2-r3-integration <全新目录>`，再执行 `python tests/Reliability/check_failure_logs.py <同一目录>`，均退出 0。实测 7 份日志，含 1 ms 早期超时、第二点 375 mm 组装后超时、固定轴力严容差残差拒绝、混合扫描、临界附近不确定、两点无正根、600 mm 实长初态失稳。19 个 CSV 转回列主序小端双精度后 SHA-256 与求解记录全匹配，中断点按同输入已完成扫描比对。逐项验证 Keff。成功和取消无文件，写入受阻时原失败状态保留。
4. 解压程序对桌面“失效算例”目录三份原件分别执行 `--verify-saved-scan <工程> <全新目录>`，退出均为 0。方管 48 点 480 模态，10.942 s。两份 C 型钢实际均为 132 阶，各 80 点 800 模态，分别 33.456 s 和 27.829 s。三次均另存并重开，原件 SHA-256 未变，副本 input.json 与原件相同，recomputed.json 与上版逐字节一致，隔离用户目录无失败日志。此处用于验证日志改动未影响数值输出，未新增工程适用范围或重新进行独立工程验收。

## 变更文件

- `src/Animusphere.Desktop/Bootstrap/InternalFsmAnalysisService.Member.cs`
- `src/Animusphere.Desktop/Bootstrap/InternalFsmAnalysisService.cs`
- `src/Animusphere.Desktop/Bootstrap/K2CertifiedPoint.cs`
- `src/Animusphere.Desktop/Bootstrap/K2R3IntegrationCheck.cs`
- `src/Animusphere.Desktop/Bootstrap/ProductCheck.cs`
- `src/Animusphere.Desktop/Shell/ShellViewModel.cs`
- `src/Animusphere.Desktop/Shell/Views/ShellWorkspaceView.axaml`
- `src/Animusphere.Desktop/Shell/Views/ShellWorkspaceView.axaml.cs`
- `src/Animusphere.Desktop/Storage/AnalysisFailureLog.cs`
- `src/Animusphere.Desktop/Storage/ProjectStorageOptions.cs`
- `tests/Reliability/check_failure_logs.py`
- `tools/Reliability/START.md`
- `tools/Reliability/package.py`
- `docs/reviews/v1.0.1/README.md`
- `docs/reviews/v1.0.1/failure-log.md`
