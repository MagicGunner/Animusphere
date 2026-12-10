# K2-PRODUCT-UI · V1.0 正常计算与桌面交付

P3 于 2026-12-10 正式签发。Codex GPT-6.2 Sol High。工作树 `D:/00-Code/Animusphere-Worktrees/k2-product-ui/Animusphere`，分支 `codex/k2-product-ui`。共同签发基线是本地标签 `k2-v1-kickoff` 指向的完整 Git 提交。可与同批两项立即并行，依赖接口与限制以 [V1.0 交付契约](../V1-DELIVERY.md) 为准。

## 目标与复用

复用现有 Avalonia Shell，形成从选截面／自定义、材料几何网格、四工况与两种轴弯路径到真实结果、模态、保存重开的完整桌面流程。分别呈现半波长特征曲线和实际构件模式。

沿用现有 Shell、工作区、画布、逐件网格编辑、`CustomSectionEditorViewModel`、`AnalysisModeEditorViewModel`、原中英文资源、曲线、二维/三维模态及存档/结果失效机制。使用现有 `AnalysisAdmissionDecision` 和 `AnalysisExecutionResponse`。

## 实际增量与顺序

1. 首个工作提交用已经可跑的受控入口，补齐计算可用性、域原因、进度、取消、终态和结果来源的最短真实流程。检查既有自定义开口/闭口、材料与逐件网格、四工况及两轴弯路径、单位、中英文和默认设置。保留旧工程扫描范围与采样设置。
2. 复用现有分析模式字段，明确显示半波长与构件 L、端部、纵向项、预计阶数及有效性。Core 证据接入前保留相应限制，同时完成可独立测试的表单、诊断、保存恢复和图形状态绑定。测试替身仅用于测试。
3. 对每次已集成的 Core 增量，实跑计算、取消、域外/越限、曲线选点、二维／三维、编辑后失效及结果重建。未分类结果仍显示认证普通 FSM；结果导出及批量按钮与后续 K2-BATCH 对接同一真实服务。

白名单为 `src/Animusphere.Desktop/{Editor,Shell,Curves,Modes}/` 及相关本地化/视图、与该任务有关的桌面测试和 `docs/tasks/K/Product-UI/`。仅 UI 行为和显示；公共服务/注册、Workspace 公共契约和存档结构由 P3/B。涉及既有生产锁的开关由正式验收签署。

## 交付检查

在 Windows x64 候选 EXE 完成真实分析、图形联动、结果失效、保存关闭重开、双语和诊断实测，覆盖每类已接受一次正常任务和相应负例。不重验无差异画布历史功能。交付可运行阶段包、简明使用说明和未开放域记录。

## Codex 启动指令

```powershell
Set-Location -LiteralPath 'D:/00-Code/Animusphere-Worktrees/k2-product-ui/Animusphere'
git status --short --branch
git rev-parse HEAD 'k2-v1-kickoff^{commit}'
Get-Content -Encoding utf8 -LiteralPath 'docs/agents/K2-PRODUCT-UI.md'
```

> 执行 K2-PRODUCT-UI。先读 AGENTS.md、本任务书、V1.0 交付契约，核对分支和完整签发基线。从本任务书的首个工作提交立即开始，复用现有实现和证据。保留 240 阶、运行时认证和生产状态。在指定白名单内本地提交，接口缺口交 P3/B，不推送或合并。
