# Animusphere 项目状态

2026-12-05 · 0.1.0-alpha.1 · schema 1.0.0。主仓库 `D:\00-Code\Animusphere`。第二轮集成完成分层审查，**普通 FSM 单项未验收，禁止正式设计使用**。无版本发布，无商业授权或工程数据。

## 已复核的提交

[GitHub 私有仓库](https://github.com/MagicGunner/Animusphere)。本轮开始时九个已有工作树干净，master 与 origin/master 同为 cd8294a，C、D、F、G 同基点，原有提交均在各自白名单。各原始分支原样保留。A、C0、B、V 的历史见 [P0 状态](https://github.com/MagicGunner/Animusphere/blob/cd8294a/docs/PROJECT_STATUS.md)。

|分支|原始提交|集成提交|三平台 CI|阶段结论|
|---|---|---|---|---|
|codex/c|c002523|2373890|[通过](https://github.com/MagicGunner/Animusphere/actions/runs/47486318164)|两次重跑 71 个数据文件一致，待 N|
|codex/d|4c72587|56c707d|[通过](https://github.com/MagicGunner/Animusphere/actions/runs/47486318187)|41 档几何通过，待 E1|
|codex/f|c23e528|c99ad25|[通过](https://github.com/MagicGunner/Animusphere/actions/runs/47486318138)|三端部积分、首模态位移对比通过|
|codex/g|ebf60e6|e4e898c|[通过](https://github.com/MagicGunner/Animusphere/actions/runs/47486318145)|实验复现，正式求解 Failed|
|codex/integration-p1|74ff975|代码检查点|[通过](https://github.com/MagicGunner/Animusphere/actions/runs/47486811026)|原 129 + 14 回归，V 另 14|

本页随集成收尾提交进入 master。换机执行 git fetch 后校验 master 与 origin/master，按[任务分配](NEXT_TASKS.md)固定共同开发基点。收尾提交的三平台运行以[同 SHA 的 CI](https://github.com/MagicGunner/Animusphere/actions/workflows/ci.yml)为准。原始任务报告中的待办按[第二轮验收证据](reviews/p1/README.md)更新。

## 已确认与禁止事项

[ADR-0005](adr/ADR-0005-p1.md) 保留三项目、既有契约与依赖，只在测试中使用 G1。Windows Release 零警告零错误，143 项常规测试、14 项独立原型测试和桌面自检通过。严格求解检查退出 1。CI 不代表工程功能已验收。

|事项|状态与下一步|
|---|---|
|A-01|Blocked。batch 与 plasticbuild_cb 已转度，plasticbuild 漏转。主轴应力符号仍有冲突，等 E、N 及工程审定。|
|E1|Blocked。实际图纸、内力与工程验收待补，禁止以标准化工况替代。|
|N|NotRun。待独立比较器审 C、G 和模态，再审 K 端到端。|
|G1|Failed。TinyMu 缺有限正根，官方 len_100 残差超限。安排 G-R。|
|收敛及 969 组|NotRun。861 纯弯、27 轴压、81 组合只做了规划。分别加密网格和纵向项。|
|ST170 自动分类|NotRun。保持“未分类”并给原因。|
|macOS ARM64 三维实机|Blocked。交互、DPI、性能和遮挡待现场验证。|

立即可并行 E、N 比较器、G-R 和 H。J 等 E，K 等 J、G-R 和 N 分层复核。其余工作遵循[路线图](07-roadmap.md)。本轮未启动后续开发。
