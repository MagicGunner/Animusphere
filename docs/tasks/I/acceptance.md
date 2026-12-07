# Animusphere I · 验收报告

- **工作树 / 分支**：`D:/00-Code/Animusphere-i` / `codex/i`
- **开发基点**：`refs/tags/alpha2-product-a1` = `c6516a971ad00937c5781f06a108c6ade80aaafa`
- **开发接管说明**：本分支由原 Copilot 会话完成存储/导出主体实现与部分测试夹具骨架后中断，由 Antigravity 在原工作树与原分支上核查代码现状、修复校验与过期逻辑缺陷、补全专项与静态守卫测试、执行构建与验证并完成本地提交。
- **平台与工具链**：Windows `10.0.26300.0` (x64)，.NET SDK `10.0.115`（`global.json` 锁定）
- **提交范围**：仅本地提交（详见 `git log codex/i -1`）；未推送、未合并、未新建工作树、未改动他人白名单。

## 1. 交付文件清单（严格限定于 Task I 白名单）

| 路径 | 说明 |
|---|---|
| `src/Animusphere.Desktop/Storage/ProjectPackageFormat.cs` | `.animusphere` ZIP 容器结构、绑定 `ContractMetadata.ProjectPackageSchemaVersion`（`1.0.0`）、资源上限 `ProjectPackageLimits`、32 个稳定错误码 `StorageDiagnosticCodes` |
| `src/Animusphere.Desktop/Storage/ProjectStorageOptions.cs` | 存储配置项与默认每用户目录工厂 `CreateDefault()` |
| `src/Animusphere.Desktop/Storage/ProjectPathGuard.cs` | 路径合法性校验（拒绝相对路径、`..`、UNC/设备路径、ADS、Windows 保留设备名、尾部点/空格、空主名、错误扩展名与超长路径） |
| `src/Animusphere.Desktop/Storage/AtomicFileWriter.cs` | 原子写入（同目录临时文件 + `WriteThrough` 落盘刷新 + 读回 SHA-256 校验 + `File.Replace`/`File.Move` 原子替换 + 异常自动清理临时文件） |
| `src/Animusphere.Desktop/Storage/ProjectPackageDtos.cs` | 严格 JSON DTO 与序列化选项（`Strict` 数值、`UnmappedMemberHandling.Disallow`、禁止重复键、禁止整数枚举） |
| `src/Animusphere.Desktop/Storage/ProjectPackageMapper.cs` | 核心/工作区类型与 DTO 无损映射；小端 IEEE-754 binary64 特征向量编解码；拒绝伪造规范输入资格/规范版本、清除自称可信清单标记、将自称 `Passed` 重置为 `NotRun`；点/DOF/模态唯一性与孤立向量校验 |
| `src/Animusphere.Desktop/Storage/ProjectPackageWriter.cs` | 内存构建确定性项目包；统一过期状态评估 `ProjectPackageStaleness`；严格选点索引与稀疏 `ModeIndex` 校验 |
| `src/Animusphere.Desktop/Storage/ProjectPackageReader.cs` | 解压上限与压缩比炸弹防护、有界流读取（防伪造头大内存预分配）、先验版本后反序列化、条目与输入哈希核验、清单/结果执行收敛状态一致性校验、过期状态与选点丢弃处理 |
| `src/Animusphere.Desktop/Storage/RecentProjectsStore.cs` | MRU 最近工程持久化（原子写入、去重、上限裁剪、缺失文件隐藏并记录诊断而不删盘、损坏/未知版本/超限列表安全降级） |
| `src/Animusphere.Desktop/Storage/ProjectStoragePort.cs` | 实现 `IProjectStoragePort`（`OpenAsync`、`SaveAsync` 写入前全量预读自检、`GetRecentProjectsAsync`、`EvaluateSaveTarget`、`RemoveRecentProjectAsync`、`ClearRecentProjectsAsync`） |
| `src/Animusphere.Desktop/Storage/ProjectCatalog.cs` | `project.*` 双语资源目录（zh-CN / en），覆盖全部 32 个存储码与 3 个导出码及对话框/最近工程文案 |
| `src/Animusphere.Desktop/Storage/ProjectStorageServiceCollectionExtensions.cs` | `AddProjectStorage(...)` DI 扩展（供 B 在 `DesktopCompositionRoot` 接线） |
| `src/Animusphere.Desktop/Export/ResultExporter.cs` | 无 Office 的 CSV（UTF-8 BOM + 公式注入转义 + 最短无损双精度）与 JSON 导出，保留来源/底层冻结来源/导入渠道/可信度/过期/未分类/失败与诊断 |
| `tests/Animusphere.Cufsm.Tests/I/StorageContractAndStaticGuardTests.cs` | 核心契约与源码静态守卫测试（3 项，零 Avalonia/Office/文化变更依赖） |
| `docs/tasks/I/tests/Animusphere.Desktop.Storage.Tests/` | Task I 独立 xUnit 专项测试工程（46 项测试，直接编译无 UI 的 Storage/Export/Workspace/Editor/Localization 源码，含 `packages.lock.json`） |
| `docs/tasks/I/wiring-request.md` | 给 B（Bootstrap）与 Shell 的接线说明 |
| `docs/tasks/I/acceptance.md` | 本验收报告 |

## 2. 验收逐项证据

| 验收项 | 状态 | 证据 |
|---|---|---|
| 复用核心 `StorageContracts`（无复制） | **Passed** | `StorageContractAndStaticGuardTests.DesktopStorageAndExportSources_HaveNoUiOrOfficeDependenciesAndReuseCoreContracts`；`ProjectPackageWriter`/`Reader` 直接使用 `ProjectPackageManifest`、`EigenvectorBinaryDescriptor`、`ResultStalenessState`、`ContractMetadata.ProjectPackageSchemaVersion` |
| 往返无精度损失（含小端 binary64 振型、边界值、跨区域文化） | **Passed** | `PackageRoundTripTests`（4 项）：验证 `-0.0`、`double.Epsilon`、`MaxValue`、无理数振型、构件/特征曲线、形心内力/节点应力、`ReferenceStressResult`、无冻结输入的草稿保存，及 `de-DE`/`fr-FR` 文化下逐比特（`DoubleToInt64Bits`）一致 |
| 原子保存、覆盖确认与失败/崩溃恢复 | **Passed** | `AtomicWriteAndRecoveryTests`（6 项）：验证未确认覆盖返回 `STORAGE_OVERWRITE_NOT_CONFIRMED` 且原文件逐字节不变；锁定目标/非法请求/取消时原文件完好且无残留 `.tmp-*`；残留孤立临时文件不影响打开与下次保存；`EvaluateSaveTarget` 准确报告目标状态 |
| 最近工程记录（排序、去重、裁剪、缺失隐藏、损坏恢复） | **Passed** | `RecentProjectsStoreTests`（5 项）：验证倒序、Windows 大小写无关去重、上限裁剪、文件缺失隐藏（`STORAGE_RECENT_ENTRY_MISSING`）并在恢复后重新可见、损坏/未知版本/超限 JSON 安全降级（`STORAGE_RECENT_LIST_CORRUPT`）、目录不可写仅发警告不阻断已落盘保存 |
| 输入哈希一致性与结果过期状态 | **Passed** | `StalenessAndIntegrityTests`（5 项）：验证 Writer/Reader 共享过期判定，覆盖 `BoundInputHash`、`BoundMeshHash`、`ResultSectionMesh`、`ReferenceStress` 及剥离 `BoundInputHash` 后的 `RunManifest.InputHash` 失配；过期时拒绝保存选点、打开时丢弃旧选点并标记 `StaleRequiresRecompute` |
| 拒伪造审批状态、参考权限重验与合成标记 | **Passed** | `StalenessAndIntegrityTests`（2 项）：伪造 `IsEligibleForDesignCodeInput`（结果或模态）及 `DesignCodeStandardVersion` 直接拒绝（`STORAGE_FORGED_APPROVAL_REJECTED`）；自称 `Passed` 重置为 `NotRun`（`STORAGE_APPROVAL_NOT_TRUSTED`）；自称 `IsVerifiedTrustedManifest` 清除（`STORAGE_TRUST_FLAG_STRIPPED`）；清单与结果执行/收敛状态失配拒绝；`Synthetic` 发警告并拒绝伪装 |
| 损坏包、未知版本诊断、路径与解压上限保护 | **Passed** | `SecurityAndCorruptionTests`（19 项，含 14 组路径理论用例）：空/截断/非 ZIP 报 `STORAGE_PACKAGE_CORRUPT`；未知包版本（含未来新增字段）及未知契约版本报 `STORAGE_PACKAGE_UNKNOWN_VERSION`；路径穿越/未登记条目/哈希篡改/重复或截断或全零或大端振型/整型枚举全部拒绝；ZIP 压缩比炸弹、单条/总解压大小、条目数、文件大小上限均触发对应诊断 |
| 未保存状态、关闭/退出保护与 Workspace 联动 | **Passed** | `WorkspaceLifecycleAndDiTests`（5 项）：对接真实 `ActiveProjectWorkspace`、`DesktopEditorViewModel` 与 `LockedFsmAnalysisService`，验证新建→编辑→脏保护（取消/放弃/保存/保存失败保留原工程与原磁盘文件）→保存→重开→选点解析原振型→编辑过期→重存重开→只读参考复制可编辑清空结果→重开求解锁保持；验证 `AddProjectStorage` DI 严格构建与 `ProjectCatalog` 双语审计全清 |
| 无 Office 导出（CSV / JSON） | **Passed** | `ResultExporterTests`（2 项）：验证无 Office 依赖导出、保留来源/冻结身份/导入渠道/过期/未分类/失败点、公式注入转义、区域无关无损数值、原子写入与覆盖确认；Excel 长表与报告按任务书留待 Beta |
| 核心测试无 UI 依赖 | **Passed** | `StorageContractAndStaticGuardTests`（3 项）及 `ArchitectureDependencyTests` 均通过，`Animusphere.Cufsm.Tests` 仅引用 `Animusphere.Cufsm` |
| 白名单合规 | **Passed** | 仅修改/新增 `src/Animusphere.Desktop/Storage/`、`src/Animusphere.Desktop/Export/`、`tests/Animusphere.Cufsm.Tests/I/`、`docs/tasks/I/`；项目文件、包锁、Bootstrap、Shell、Workspace、Cufsm 核心、CI、冻结数据及其他工作树零改动 |
| 桌面编译与 A1 运行无回归 | **Passed** | `Animusphere.Desktop` Release 构建 0 警告 0 错误，`--smoke-test` 与 `--verify-shell`（实跑渲染 `zh.png` / `en.png`）均退出码 0 |
| Bootstrap 组合根接线与 Shell 文件对话框交互截图 | **NotRun** | `Bootstrap/` 与 `Shell/` 不在 Task I 白名单内；待 B 集成 `AddProjectStorage()` 与 Shell 接入文件选择器后由总控进行交互实测与截图 |
| macOS ARM64 / Linux x64 实机验证 | **Blocked** | 当前仅具备 Windows x64 运行环境 |

## 3. 执行命令与结果记录

| 命令 | 退出码 | 结果摘要 |
|---|---|---|
| `dotnet --version` | 0 | `10.0.115`（Windows NT `10.0.26300.0` x64） |
| `dotnet restore Animusphere.slnx --locked-mode` | 0 | 3 个解决方案项目锁文件还原通过 |
| `dotnet build Animusphere.slnx -c Release --no-restore` | 0 | 0 警告 0 错误（`Animusphere.Cufsm` / `Animusphere.Desktop` / `Animusphere.Cufsm.Tests`） |
| `dotnet test Animusphere.slnx -c Release --no-build` | 0 | **273 / 273 通过**（原基线 270 + Task I 核心/静态守卫 3，失败 0，跳过 0） |
| `dotnet restore docs/tasks/I/tests/Animusphere.Desktop.Storage.Tests/Animusphere.Desktop.Storage.Tests.csproj --locked-mode` | 0 | 独立任务测试项目锁文件还原通过 |
| `dotnet build docs/tasks/I/tests/Animusphere.Desktop.Storage.Tests/Animusphere.Desktop.Storage.Tests.csproj -c Release --no-restore` | 0 | 0 警告 0 错误 |
| `dotnet test docs/tasks/I/tests/Animusphere.Desktop.Storage.Tests/Animusphere.Desktop.Storage.Tests.csproj -c Release --no-build` | 0 | **46 / 46 通过**（失败 0，跳过 0） |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --smoke-test` | 0 | `Animusphere.Desktop smoke-test OK \| Schema=1.0.0 \| Upstream=ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| `dotnet run --project src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-build -- --verify-shell <temp>` | 0 | Avalonia 桌面窗口实跑渲染 `en.png` (197,934 B) 与 `zh.png` (185,809 B) 通过并清理临时目录 |

## 4. 阻塞、限制与后续依赖

1. **待 B 接线（NotRun）**：`DesktopCompositionRoot.ConfigureServices` 尚未调用 `services.AddProjectStorage()`，详见 `docs/tasks/I/wiring-request.md`。
2. **待 Shell 对接 UI 交互（NotRun）**：文件选择对话框（打开/另存为）、覆盖确认弹窗与“最近工程”菜单项渲染由 Shell 负责接线并在总控集成后实测截图。
3. **跨平台验证（Blocked）**：macOS ARM64 与 Linux x64 需在对应平台或 CI 复核路径大小写比较与原子替换行为。
4. **已知设计限制**：为确保本地原子替换语义，`ProjectPathGuard` 有意拒绝 UNC 网络共享路径（`\\server\share\...`）；Excel 长表分片与工程报告按任务书留待 Beta。
