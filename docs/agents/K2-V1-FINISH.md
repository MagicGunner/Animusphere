# Animusphere V1.0 · 集成并行收尾任务

共同签发点为本地 `k2-v1-integration-work` 标签。本轮接收三条任务的已测源码及原证据，统一在 `codex/integration-p3` 接线和验收。半波长先交付受控候选。现机试算、干净客户端生产准入及正式发布分别签署。

| 任务 | 工作树 | 分支 | 模型 |
| --- | --- | --- | --- |
| K2-MATRIX-CAPACITY | D:/00-Code/Animusphere-Worktrees/k2-matrix-capacity/Animusphere | codex/k2-matrix-capacity | GPT-6.2 Astra High |
| K2-BATCH | D:/00-Code/Animusphere-Worktrees/k2-batch/Animusphere | codex/k2-batch | GPT-6.2 Sol High |
| K2-PRODUCT-UI 收尾 | D:/00-Code/Animusphere-Worktrees/k2-product-ui-finish/Animusphere | codex/k2-product-ui-finish | GPT-6.2 Sol High |

## K2-MATRIX-CAPACITY

复用 Boundary Core 独立参考和代码，从 600 mm 开口 C 型 S–C 纯压 192→256 阶、首根下降 19.33% 的见证开始。重点覆盖 3000～9000 mm、三种边界、常用开口／单室闭口。使用独立 CUFSM 固定物理网格和载荷，分别细化横向网格和纵向项，记录全阶及自由阶、收敛差和子空间。先查 240 及首个越界级，再按证据决定后续有限级别。分别检查普通、固定 N 预载和移位对，谱稳定性、原对左右残差、完整簇、内存/工作区、耗时、取消超时与隔离。保留冻结生产路径和 240 阶。若需实验版，只做隔离，提交失败见证和风险评估给 P3；任何冻结版本/生产上限替换另行审定。交付最小可复跑测试、Windows 隔离验证、SHA 与容量建议。白名单为 `experiments/K2-Matrix-Capacity/`、`docs/tasks/K/Matrix-Capacity/` 及独立 D 盘证据。通用域的共性资源/离散调查由本任务复用材料，不另按截面派发。

## K2-BATCH

沿用 `AnalysisInput`、`BatchAnalysisRequest`、`BatchProgressReport`、`BatchAnalysisResult`、`AnalysisExecutionResponse` 和 `IInternalFsmAnalysisService` 的冻结输入及真实单算入口。复用导出组件和现有 Open XML 依赖。在 `src/Animusphere.Desktop/Batch/`、新增批算专名导出文件和同名测试内实现分配、输入范围参数化、逐项认证/失败隔离、进度取消、结果聚合、Excel/CSV 与多曲线数据。保留构件 L 与半波长分别标识、输入指纹、实际加载、端部和诊断。实际调用只通过 P3 已提供的内部单算服务；在公共入口保持冻结时可完成执行组件与集成宿主。P3 保留公共服务、DI、工程 schema 写入权。通过多个真实截面、厚度与 L 批项、混合成功和拒绝、取消、Office 无安装的 Excel 验证，交付可复跑 Windows 候选证据。

## K2-PRODUCT-UI 收尾

复用已接受候选及 124 阶窗口取消与重启证据。优先修复 R3.2 长波工程重开时导出 cFSM 选择内瞬态工程版本导致 CSV 不稳定。保留实际工程版本、正根/原始模态身份、分类信息及导出字段含义；验证 CSV 和 JSON 重开。补齐必要中英文和半波长/实长诊断。真实通用及构件执行由 P3 集成，本任务接收已验服务结果并补受影响的二维/三维、取消、保存重开、诊断和导出验收。允许修改桌面 Curves/Editor/Shell/Modes、R3.2 验证宿主相应导出断言和专名测试，公共服务与生产锁仍由 P3 保管。完成独立可运行的界面验收证据。
