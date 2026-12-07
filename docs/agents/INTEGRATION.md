# 双线总控 · 架构审查与集成

Codex / Astra · Extra High，复用现有 `codex/integration-p3`。本轮只签发规划。以后每次集成均需用户授权，逐批记录实际起止 SHA、合入项与未通过项。B 职能的集成人独占 Bootstrap，B2 不写 Bootstrap。新增公共类型须 B 审，首批优先桌面内部端口。

## Alpha 3.1 产品验收

按 [Alpha 3 桌面交付任务书](ALPHA3-DELIVERY.md) 分批签发。各计算阶段在实际产品 SHA 上独立实跑，通过后交付 Windows x64 EXE、完整运行目录、启动说明、测试报告及 SHA-256。首包须验证用户自行编辑的获准开口截面，从桌面输入到自主计算、曲线与三维结果、工程往返及导出。复用 Alpha 2 模块与来源标记，独立确认计算来自获准后端，域外明确显示 NotSupported 或 Blocked。桌面接线按模块另行授权。当前签署仅覆盖 Windows x64，完整构建、测试、实机、数值、资源安全及工程门槛以 [ADR-0010](../adr/ADR-0010-p3.md) 为准。Linux x64 与 macOS ARM64 另排验收。

```text
仅在获得本批集成授权后打开 D:/00-Code/Animusphere-integration-p3，核对 codex/integration-p3、总控上次签署的完整 HEAD、工作树状态和待审分支。首批为 alpha2-plan-base。缺基点或有他人改动即停止。
读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/INTEGRATION.md、ADR-0006/0007/0008。核查白名单、来源与测试。独立审查每个任务后，仅集成获批提交，拒绝交叉覆盖。
A 线先审 SHELL 和 I18N，以 B 职能接线后签发 A1。随后审 I、REF、UI、M，连接工程操作、双语资源和唯一特征对选择。自动检查 1000 个索引、损坏输入和求解锁。按 ADR-0008 实跑全流程，交便携包、截图、人工试用记录与版本 SHA。MAT-REF 不阻塞交付。
B 线按独立门槛签 B-L、B-G、B-N、B-K。缺任何相应证据不得签发。K 后在实际产品 SHA 复核端到端，Alpha 3 只开放通过范围。每次合入算法变更回归计算锁、存储兼容性及双语。分别报告版本可用性和 P2 工程验收。
除获批合入的文件，只能直接改 src/Animusphere.Desktop/Bootstrap/、docs/reviews/alpha2/、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、scripts/*Alpha2.ps1。其他缺口回任务负责人，涉及共享契约、项目文件、包锁和 CI 另行 B 审。构建、测试、核对冻结哈希和差异，保存独立提交与失败证据。不得推送、合并 master、移动旧标签或自动启动其他任务。
```
