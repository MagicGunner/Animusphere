# K1-Core Windows x64 验收 · 2026-12-07

基线 `eaac2ac0b20640b577f1b6b241d65942c9dfca5c` 与 `p3-k1-development-base` 一致。签发工作树位于 `C:/Users/MissBlue/.codex/worktrees/animusphere-k1-core/Animusphere`，分支 `codex/k1-core`。公共契约提交 `7bb2668bcd0f6b6faf2799542c01d8a9a9ba79fd`。工程存储与可执行包的受测源码提交 `e46d865039fa36cbd72ae98d3f80ca40a59ce8a1`。

## 构建和测试

|验证|命令或证据|退出码与状态|
|---|---|---|
|SDK 和 RID|`dotnet --version`、打包后的 `k1-core-check.json`|0，SDK 10.0.115，Windows x64 build 26300|
|锁定还原|`dotnet restore Animusphere.slnx --locked-mode`|0|
|Release 构建|`dotnet build Animusphere.slnx -c Release --no-restore`|0，0 警告、0 错误|
|测试|`dotnet test Animusphere.slnx -c Release --no-build`、`K1-Win64.trx`|0，303 通过，0 失败、0 跳过。K1 新增 11 项|
|Storage 回归|锁定还原后 `dotnet test docs/tasks/I/tests/Animusphere.Desktop.Storage.Tests/Animusphere.Desktop.Storage.Tests.csproj -c Release --no-restore`、`K1-storage.trx`|0，46 通过，0 失败、0 跳过。首次在发布临时导出中因 RID 锁项不符退出 1，随后在任务树锁定还原及重跑通过|
|发布|`Publish-K1Win64.ps1`，从指定提交导出并 `dotnet publish -c Release -r win-x64 --self-contained true`|0，RID 还原仅在临时导出执行，原锁项内容摘要逐一复核|
|包内核心验收|`Editor/Animusphere.Desktop.exe --verify-k1-core <evidence>`|0，10 项通过。自定义桌面接线为 Blocked|
|包内桌面回归|`Editor/Animusphere.Desktop.exe --verify-product <evidence>`|0，冻结参考、工程打开、曲线及振型联动链路通过，1000 个特征对、76000 个自由度分量|
|包内文件验证|`archive-verification.txt`|341 个内容文件逐项与 SHA-256 清单一致|

构建和发布进程的参数、工作目录和退出码见证据目录中的 `commands.jsonl`。`START.md` 提供启动方式。

## 功能验收

|范围|证据|状态|
|---|---|---|
|开口和闭口预设|打包 EXE 实际启动，圆角闭口预设及槽形预设均显示节点和条带|Passed|
|自定义直板|三角闭口、闭环带开支路及三角多室单元测试通过。打包 EXE 核心检查中三角形按 3/2/2 细分得到 7 个节点和 7 条带|Passed|
|共享节点和编号|原接点、原板首条带、局部方向及原 U/V/W/R 状态保留。顺序变化后网格摘要相同|Passed|
|无效几何|测试覆盖缺失接点、无共享接点的交叉、闭合声明不符、非法厚度及 2048 条带上限。实际槽形编辑输入 0 mm 显示正值错误并清除网格|Passed|
|厚度、材料和边界|实际槽形编辑改为 3.5 mm 后网格恢复。更改材料与更改厚度均改变冻结输入摘要，S-C 的 3000 mm 构件及材料常数精确往返|Passed|
|工程保存重开与失效|打包 EXE 经真实存储端口往返 1.0.0 预设、1.1.0 自定义草稿、冻结条带、原节点约束和不完整草稿。厚度修改使合成见证结果过期，重开保留过期状态|Passed|
|自定义桌面完整操作|审查时 `codex/k1-ui` 仍在签发基线。自定义录入、错误呈现、网格预览及桌面交互重开等待 K1-UI 提交集成|Blocked|
|独立发布门槛|干净断网客户机与其他 RID|NotRun|

实际 Windows 窗口截图 `closed-preset-desktop.jpg`、`open-preset-desktop.jpg`、`invalid-thickness-desktop.jpg` 和 `updated-thickness-desktop.jpg` 位于包外证据目录。自定义样本的保存重开证据来自打包 EXE 的核心验收入口。

## 签名与边界

- ZIP SHA-256 为 `e50e088a77cf31d2c09562849eaf0d40e746ed3153389497a82c76e75678d6ff`。
- EXE SHA-256 为 `adf22d1a5a2f851ae975da491403eaa319e8adf6371865c0d79cbd1e5e9edaee`。
- G3-R 冻结标签 `g3-r-win-x64-frozen` 仍指向 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`。普通 FSM 与公开主轴生产入口仍为锁定。基点到交付的源码差异限于 K1-Core 签发目录，构建产物和运行截图放在仓库外。

变更文件列在 `git diff --name-status eaac2ac0b20640b577f1b6b241d65942c9dfca5c HEAD`。K1-UI 对接见 [桌面接线](UI-HANDOFF.md)，运行见 [启动说明](START.md)。
