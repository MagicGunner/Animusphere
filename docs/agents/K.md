# K · 普通 FSM 第一阶段任务书

## 授权范围

K1、K2 可在独立工作树及内部验证程序中开发和测试。B 的干净断网 Windows x64 客户机验证排期 Deferred，执行状态 NotRun，VCRUNTIME140.dll 的干净环境验证待补。现有 Windows 主机独立交付验收通过。B 完整准入和 B-K 尚未签署，普通 FSM 与公开主轴生产入口保持锁定。G3-R 冻结标签 `g3-r-win-x64-frozen` 对应 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`。通过既有求解器公共契约调用冻结实现，不变更原型、基准、ABI 或历史证据。[当前状态](../PROJECT_STATUS.md) · [验收标准](../06-validation.md)

第一阶段交付与 CUFSM 相当的普通 FSM 核心功能。覆盖常见开口、闭口和自定义薄壁截面，截面几何、板件网格、材料、厚度、边界，弹性刚度及几何刚度组装、广义特征值求解和半波长曲线。交付局部、畸变、整体屈曲模态的验证和展示、三维可视化、CSV/Excel 导出及工程保存、重开和结果管理。仅在模态识别有独立证据时输出局部、畸变或整体标签，证据不足的模态保留原特征向量并显示未分类。规范抗弯承载力、DSM、光伏支架专项设计和高级 cFSM 属后续范围。

## K1 · 截面建模与板件网格

|任务|执行方|工作树与分支|开工基线|
|---|---|---|---|
|K1 核心与集成|Codex Sol High|`C:/Users/MissBlue/.codex/worktrees/animusphere-k1-core/Animusphere`，`codex/k1-core`|`p3-k1-development-base` = `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`|
|K1 桌面 UI|Antigravity Gemini Neon High|`C:/Users/MissBlue/.codex/worktrees/animusphere-k1-ui/Animusphere`，`codex/k1-ui`|同一固定基线|

- **核心与集成**复用 `SectionDefinition`、`CustomSectionDefinition`、`SectionMesh`、D 的几何生成与验证，负责常见开口与闭口模板及自定义板件的稳定建模，验证材料、厚度、连通性、端部录入和网格诊断。确认节点和条带身份、单位、规范化输入摘要，以及保存重开后的网格与结果失效。遇到共享契约缺口，由 Codex 负责兼容扩展和版本记录。先公布接口、样例、拒绝语义和完整提交，再同步 UI。核心验收通过后，Codex 串行审查 UI 提交并集成到核心树。
- **桌面 UI**复用现有编辑器和网格预览，通过已存在的契约编辑截面、板件和材料，呈现开口、闭口、自定义网格及验证错误。保持静态几何预览和普通 FSM 入口锁。K1 中的曲线与三维原有参考浏览继续可用。UI 遇公共契约、存储或组合根缺口时提交需求，由核心与集成人统一处理。UI 进展可与核心并行，共享接口变更待固定提交再接线。
- **核心白名单**为 `src/Animusphere.Cufsm/Geometry/`、`src/Animusphere.Cufsm/Contracts/` 的兼容扩展、`src/Animusphere.Desktop/Bootstrap/`、`Workspace/`、`Storage/` 的必要接线，以及 `tests/Animusphere.Cufsm.Tests/K1Core/`、`docs/tasks/K/K1Core/` 和 K1 专项发布脚本。集成人独占共享接线。共享构建或包锁确需变更，走仓库既有 B 负责人审查。
- **UI 白名单**为 `src/Animusphere.Desktop/Editor/`、`tests/Animusphere.Cufsm.Tests/K1Ui/`、`docs/tasks/K/K1Ui/`。UI 的第三维视图和曲线代码属 K2 UI。两项各自提交，不在对方工作树编辑。未列路径只读。

K1 必须从打包 EXE 实际操作开口预设、闭口预设、自定义输入、板件网格可视化、坏输入拒绝、修改材料或厚度后的网格更新及工程重开。交付 Windows x64 EXE、完整运行目录、启动说明、构建和测试命令及退出码、实际运行截图、文件 SHA-256 与验收报告。报告注明 K1 验收范围和实测平台。

## K2 · 普通 FSM 计算引擎与结果

K2 在 K1 集成包通过验收、公共契约固定后开工。总控届时签发完整 K2 集成 SHA 并登记各自独立工作树，当前仅安排分工。B 干净客户机验证排期独立于 K2 开发。正式计算入口仍须完成 B 生产准入、受测结果域独立复核和产品发布签署。

|任务|执行方|接口及边界|
|---|---|---|
|K2 核心与集成|Codex Sol High|复用 D/E/F/J 的几何、材料及形心应力、纵向函数、刚度组装及自由度约化。通过 `GeneralizedEigenProblem` / `IGeneralizedEigenSolver` 调用冻结 G3-R，交付最低正根、完整根簇、原式残差、受控资源及拒绝语义。通过 `AnalysisInput`、`AnalysisResult` 和现有 Workspace/Storage、Export 端口完成进度、取消、保存重开、结果失效与 CSV/Excel 导出。编排写在 `src/Animusphere.Cufsm/Analysis/`，共享契约、服务接线、Workspace、Storage、Export 和 Bootstrap 由核心及集成人持有。|
|K2 桌面 UI|Antigravity Gemini Neon High|持有 `Editor/`、`Curves/`、`Modes/`。复用 K1 编辑与网格，显示荷载/边界输入、进度、错误、屈曲曲线及同源特征对选择。以同一输入版本及特征对重构可交互三维模态。通过公共端口触发导出与工程操作，新增界面测试和交付证据放在独立任务目录。|

K2 从已有独立基准的常规开口轴压开始，逐项扩展闭口、自定义和其余已覆盖荷载、端部。半波长特征曲线与一般边界构件实长使用不同量及记录。分别验证轴压、弯曲、组合加载及 S-S、C-C、S-C 在签发域内的组装、谱和模态。保留官方冻结对照、原矩阵身份、最低正根与整簇、原式残差、网格/项集收敛、超预算、超时、取消和域外拒绝。局部、畸变和整体模态须分别有对照，未分类时输出原因。验收覆盖曲线选点与三维同源、结果和来源往返、输入变更失效以及 CSV 和 Excel 数值与单位一致。

K2 交付 Windows x64 可运行普通 FSM 内部验证包及同套运行、截图、测试、SHA-256 和验收材料。产品公开入口仍由最终授权范围决定。[Alpha 3.1 桌面验收](ALPHA3-DELIVERY.md) · [P3 准入决策](../adr/ADR-0010-p3.md)

## K1 可复制启动指令

先阅读总控树 `D:/00-Code/Animusphere-integration-p3/docs/agents/K.md` 及 `docs/NEXT_TASKS.md`，再读任务树 AGENTS.md。以下核验分别从对应工作树执行。

~~~powershell
git worktree list
git branch --show-current
git status --short --branch
git rev-parse HEAD 'p3-k1-development-base^{commit}'
~~~

- **发给 Codex Sol High。** 执行 K1 核心与集成。打开 `C:/Users/MissBlue/.codex/worktrees/animusphere-k1-core/Animusphere`。确认分支 `codex/k1-core`、干净状态及两个 SHA 均为 `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`。按核心白名单实现几何和网格、公开稳定接口与用例，审查 UI 后集成并交付可运行 Windows x64 K1 包。只在任务分支本地提交。
- **发给 Antigravity Gemini Neon High。** 执行 K1 桌面 UI。打开 `C:/Users/MissBlue/.codex/worktrees/animusphere-k1-ui/Animusphere`。确认分支 `codex/k1-ui`、干净状态及两个 SHA 均为 `eaac2ac0b20640b577f1b6b241d65942c9dfca5c`。按 UI 白名单完成截面编辑、网格预览、校验提示和实机截图。提交兼容性报告及 SHA，由 Codex 审查集成。只在任务分支本地提交。

任一身份不符或工作树已有改动，先保留现场并报告。K2 另签基线及启动指令。
