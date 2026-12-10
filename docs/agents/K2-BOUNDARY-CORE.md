# K2-BOUNDARY-CORE · 实际构件长度与端部边界

P3 于 2026-12-10 正式签发。Codex GPT-6.2 Astra High。工作树 `D:/00-Code/Animusphere-Worktrees/k2-boundary-core/Animusphere`，分支 `codex/k2-boundary-core`。共同签发基线是本地标签 `k2-v1-kickoff` 指向的完整 Git 提交。可与同批两项立即并行，依赖接口与限制以 [V1.0 交付契约](../V1-DELIVERY.md) 为准。

## 目标与复用

让 `GeneralBoundaryMember` 基于实际长度 L、S–S／C–C／S–C 及多纵向项产出已认证临界荷载和完整重建模态。以已有验收截面先做独立复用验证，与通用半波长并行。

复用 Task F/J、`LongitudinalExpansionSpec`、`LongitudinalBasisFunctions`、`LongitudinalIntegralCalculator`、`GlobalMatrixAssembler`、`DofReductionMap`、`ModeShapeSampler`、`MemberAnalysisSpecification`、`K2CertifiedPoint` 与冻结 G3-R。已有成员编辑和存档字段可直接对接。

## 实际增量与顺序

1. 首个工作提交落下已有开口截面的验证入口，检查 S–S 单项重合、多项 S–S、C–C、S–C 的耦合块、端部实际位移/斜率、自由度约化、S–C 方向及模态重建。CUFSM 一般边界的 DOF、项序、坐标和单位需一一对应。S–C 为 y=0 简支、y=L 固支。
2. 以物理 L 对照同一截面／加载的多个长度、网格与项序，分别验证截面与纵向截断收敛。对单室闭口先复查多项装配与预载稳定性；已验 ST170 成对能量路径只对 S–S m=1 有证据，独立给出多项有效域及实际缺陷。固定与同比例加载沿用本体符号和认证，不拼接半波长曲线。
3. 运行前计算名义及约化阶数和内存，验证 240 阶边界、取消、故障不发布及预算截止。确有困难时提交一份共享隔离规模研究的证据请求，包含矩阵阶数、内存、耗时、稳定性和认证影响。由 P3/B 单点接入真实受控服务。

白名单为 `src/Animusphere.Cufsm/{Assembly,Elements,Longitudinal,Reconstruction}/`，同名测试和 `docs/tasks/K/Boundary-Core/`。以上数值目录由该任务唯一负责。实际产品服务接线、存档、DTO、共享项目和锁文件由 P3/B 提交。

## 交付检查

独立 CUFSM 或解析参考覆盖三种边界、有代表性的多项、加载路径、到期与超预算；输出真实物理 L、模式重建、全部实际加载输入及可复跑矩阵/谱证据。达到原同网格及认证门槛，超预算域据实保留。锁定 Release 和 Windows EXE 验证构件分析入口、模态、保存重开。

## Codex 启动指令

```powershell
Set-Location -LiteralPath 'D:/00-Code/Animusphere-Worktrees/k2-boundary-core/Animusphere'
git status --short --branch
git rev-parse HEAD 'k2-v1-kickoff^{commit}'
Get-Content -Encoding utf8 -LiteralPath 'docs/agents/K2-BOUNDARY-CORE.md'
```

> 执行 K2-BOUNDARY-CORE。先读 AGENTS.md、本任务书、V1.0 交付契约，核对分支和完整签发基线。从本任务书的首个工作提交立即开始，复用现有实现和证据。保留 240 阶、运行时认证和生产状态。在指定白名单内本地提交，接口缺口交 P3/B，不推送或合并。
