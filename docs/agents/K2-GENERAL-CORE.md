# K2-GENERAL-CORE · 通用截面数值准入

P3 于 2026-12-10 正式签发。Codex GPT-6.2 Astra High。工作树 `D:/00-Code/Animusphere-Worktrees/k2-general-core/Animusphere`，分支 `codex/k2-general-core`。共同签发基线是本地标签 `k2-v1-kickoff` 指向的完整 Git 提交。可与同批两项立即并行，依赖接口与限制以 [V1.0 交付契约](../V1-DELIVERY.md) 为准。

## 目标与复用

为合法开口路径和单室闭环建立参数化的半波长计算准入。支持常见 C、Z、几字形、方管、矩形管、ST170 及拓扑等价的自定义几何，按证据逐步开放连续尺寸、厚度、圆角和独立网格。

沿用 `SectionMeshBuilder`、`SectionGeometryValidator`、`CustomPlateMesher`、截面属性、形心应力/加载准备、S–S 单项组装、特征曲线、自适应扫描和冻结 G3-R。保留 ST170 同网格、冻结 CUFSM、已证实四点收敛与失败证据，沿用现有普通 FSM 与 cFSM 独立管理。

## 实际增量与顺序

1. 首个工作提交写明开口和单室闭口谓词，并将现有 ST170 清单/宿主方法推广为一个按参数行生成几何与载荷、重建独立 CUFSM 输入并比较输出的验证链。先选已有 C 和 ST170 与自定义等价网格作为兼容对照。
2. 扩展到 Z、几字形、圆角矩形管及代表性非整毫米、网格/圆角边界、加载路径。对非法拓扑、相交、非法材料/厚度、超限、空正根、预载不定、取消和超时保留结构化证据。输入身份校验独立于物理准入，域条件不依赖预录的哈希。
3. 对每个证明域提交启动证据、同网格误差、原对认证、截面与扫长收敛、适用范围与未通过样例。重点保留 40～10000 mm、自定义扫描、不支持分类时有效普通 FSM 可用。真实接线由 P3/B 合入公共服务的受控入口，首批半波长验收可先发。

白名单为 `src/Animusphere.Cufsm/Analysis/` 中通用准入和必要旧准入兼容、`Geometry/` 或 `Loading/` 中有明确复现的缺陷或复用所需小改动、同名测试、`docs/tasks/K/General-Core/`。组装和多纵向项改动由 Boundary 独占；公共服务、共享契约、项目文件和 G3-R 归 P3/B。

## 交付检查

锁定还原、Release 受影响回归、领域正负独立对照和实际 Windows x64 EXE 受控运行。交付代表 C、Z、几字形、圆角管和两类自定义工程及可复跑批算。同网格根差 ≤0.1%，其余沿用冻结门槛，逐域记录网格及扫长收敛的适用范围和资源。

## Codex 启动指令

```powershell
Set-Location -LiteralPath 'D:/00-Code/Animusphere-Worktrees/k2-general-core/Animusphere'
git status --short --branch
git rev-parse HEAD 'k2-v1-kickoff^{commit}'
Get-Content -Encoding utf8 -LiteralPath 'docs/agents/K2-GENERAL-CORE.md'
```

> 执行 K2-GENERAL-CORE。先读 AGENTS.md、本任务书、V1.0 交付契约，核对分支和完整签发基线。从本任务书的首个工作提交立即开始，复用现有实现和证据。保留 240 阶、运行时认证和生产状态。在指定白名单内本地提交，接口缺口交 P3/B，不推送或合并。
