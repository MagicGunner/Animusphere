# K · P2 算法任务书

Antigravity / Gemini Pro · High。基点 B-K，等待 D/E/F、J、双轴、N2、B 与总控的后端生产准入及接线。遵守[统一分配](../NEXT_TASKS.md)、[桌面决策](../adr/ADR-0008-dual-track.md)与[数值门槛](../research/p2-route.md)。

## 沿用的分项要求

- 输入 D、E、F、已验收的 J、G3 后端准入与 N2 独立复核。依据[架构](../02-architecture.md)、[移植](../03-port.md)、[三维](../04-visualization.md)、[契约](../05-contracts.md)、[验收](../06-validation.md)与[风险](../08-risks.md)。
- 验收要求为P1 官方例、三端部、重构和取消测试通过，缺根不静默。缺少依赖或平台的部分必须报告受阻。

## Alpha 3 首包接线交付

K 按 B-K 签署范围提供桌面所需的真实普通 FSM 编排、进度和状态、结构化失败，以及可追溯的特征值、长度、曲线点、对应振型及结果来源。优先验证官方基准覆盖的开口轴压，并支持已签域内由编辑器生成的网格和输入。桌面自定义编辑、保存重开、曲线与三维联动及打包由相应模块和总控实施。遵守现有白名单和计算锁，交付拟接线契约及回归证据，由总控在另签的产品 SHA 上完成[端到端桌面验收](ALPHA3-DELIVERY.md)。

## 可复制执行指令

```text
只执行 Animusphere K。打开 D:/00-Code/Animusphere-k，分支 codex/k。等待 D/E/F、J、双轴、N2、B 与总控的后端生产准入及接线。只使用总控为 B-K 书面签发的完整集成 SHA，缺项即停止。
核对 git worktree list、分支、起点及 git status。目录缺失、依赖不全、基点不符或有他人改动即停。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/K.md 及所引规则。
实现普通 FSM 编排、两种长度语义、三端部、多项、自由到全空间振型、基础扫描、取消和结果来源。仅对准入输入输出真实曲线/模态。复核 S-S 多项并集及已准入的官方算例。ST170 代表工况、27 组先导及后续 969 组按各自签署阶段执行。未分类禁止规范输入。
先验单工况，再验扫描与三维还原。缺完整认证、超预算或取消不得发布结果。未获独立端到端签署时保持桌面锁，继续交付参考浏览。
仅改 src/Animusphere.Cufsm/Analysis/、tests/Animusphere.Cufsm.Tests/K/、docs/tasks/K/。其他目录、生产项目文件、包锁、CI、冻结数据、上游及其他工作树只读。保留失败，不降低验收标准，不提前解锁。锁定还原、Release 构建、测试，交付可复核证据。界面任务实跑并截图，未接线的部分标 NotRun。记录文件、完整基点/提交、命令与退出码、平台、差异和阻塞。仅本地提交，不合并、不推送、不启动后续任务。
```
