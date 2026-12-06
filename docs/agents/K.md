# Animusphere · K 分析编排

等待集成人签署准入并下发新的集成 SHA。G1、GR1 均为受限试验。依赖或证据不足即停止，见[最新分配](../NEXT_TASKS.md)。

Antigravity / Gemini Pro，推理等级 High，分支 `codex/k`。模型建议可按可用性替换，验收标准不变。

- 前置依赖为D、E、F、已验收的 J、G3 后端准入与 N2 独立复核。
- 输入 D、E、F、已验收的 J、G3 后端准入与 N2 独立复核。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 交付单工况和曲线、模态还原。
- 只允许修改 src/Animusphere.Cufsm/Analysis、tests/Animusphere.Cufsm.Tests/K、docs/tasks/K。其他路径只读。
- 验收要求为P1 官方例、三端部、重构和取消测试通过，缺根不静默。缺少依赖或平台的部分必须报告受阻。

## 当前独立会话指令

```text
仅执行 Animusphere K。打开 D:/00-Code/Animusphere-k，应为 codex/k。等待 D/E/F、J、A-01-R 与 N2 通过，B 与总控完成后端生产准入及接线 和总控签发的新集成 SHA，缺任何一项即停止。
核对工作树、分支、起点及未提交文件。缺目录、基点不符或有他人修改即停止。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/adr/ADR-0007-alpha.md、docs/reviews/alpha1/README.md 和 docs/agents/K.md。
按 K.md 实现普通 FSM 编排、两种长度语义、三端部、多项、自由到全空间振型、基础扫描、取消和结果来源。仅对准入输入输出真实曲线/模态。复核 S-S 多项并集、官方算例及 ST170 代表工况，准备 27 组先导与后续 969 组。未分类禁止规范输入。
仅改 src/Animusphere.Cufsm/Analysis/、tests/Animusphere.Cufsm.Tests/K/、docs/tasks/K/。遵守统一数值门槛与 B 独占规则。冻结文件、其他树和参考源只读，保留失败，禁用未准入计算。锁定还原、Release 构建、测试及实跑适用程序。记录基点/提交、文件、平台、命令/退出码、误差、截图或可复核输出、未运行与阻塞项。只在本分支本地提交，不推送、不合并、不启动其他任务。
```
