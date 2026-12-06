# ALPHA-I18N · 验收报告

- 工作树 / 分支：`D:/00-Code/Animusphere-alpha-i18n` / `copilot/alpha-i18n`
- 基点：`refs/tags/alpha2-plan-base^{commit}` = `aaf7ec3584cbba1ca1074bc106249eced41533ae`，开工时 HEAD 与之相同，工作区干净
- 平台：Windows 10.0.26300 x64，.NET SDK 10.0.115（`global.json` 锁定）
- 提交：仅本地提交，提交哈希见 `git log copilot/alpha-i18n -1`；未推送、未合并

## 交付物

|路径|内容|
|---|---|
|`src/Animusphere.Desktop/Localization/AppLanguage.cs`|`AppLanguage`（zh-CN、en）、标签解析、启动语言决议（已保存偏好 → 系统语言 → zh-CN）|
|`.../LocalizationKeys.cs`|模块前缀表、键语法 `module.group.name`、错误码到键的确定性映射|
|`.../LocalizationCatalog.cs`|按模块的不可变双语资源，校验键语法与前缀归属，拒绝重复键|
|`.../ILocalizationService.cs`、`LocalizationService.cs`|就地切换、`LanguageChanged`/`CatalogsChanged` 通知、单调 `Revision`、回退、缺键记录、严格模式、审计入口|
|`.../LocalizedText.cs`|`LocalizedText`（单文本，随切换刷新）与 `LocalizationBindingSource`（索引器 `Item[]` 通知）|
|`.../LocalizationAudit.cs`|缺键、空值、占位符不一致、占位符语法错误检查|
|`.../CommonKeys.cs`、`CommonCatalog.cs`|公共词表：菜单、命令、单位（符号+名称）、状态、语言名、通用错误码，共 90 键|
|`.../LocalizationServiceCollectionExtensions.cs`|`AddDesktopLocalization()`、`AddLocalizationCatalog()`，供 B 接线|
|`docs/tasks/ALPHA-I18N/tests/Animusphere.Desktop.Localization.Tests/`|任务内独立 xUnit 项目，直接编入 Localization 源码（不引入 Avalonia），含 `packages.lock.json`|
|`docs/tasks/ALPHA-I18N/wiring-request.md`|给 B、Shell 与各模块的接线与资源约定|

## 规则

- 键：`module.group.name`，小写 `[a-z0-9_]`，至少三段。前缀：`common`、`shell`、`editor`、`ref`、`curves`、`modes`、`project`。每个模块只登记一个目录，且只能含自己前缀下的键。
- 错误码：保持稳定机器码（如 `EDITOR_INVALID_NUMBER`），消息键为 `module.error.<小写码>`。
- 回退：当前语言 → 另一种语言 → 可见标记 `[!key]`。回退与缺失均被记录，严格模式（测试/CI）抛 `KeyNotFoundException`。
- 区域无关：服务从不修改 `CultureInfo.Current*`；`Format` 固定 `InvariantCulture`；`Culture` 仅供显示。文件字段、枚举、机器导出与哈希不经过本服务。
- 通知：`SetLanguage` 在调用线程同步通知；某订阅者抛错不影响其余订阅者，之后以 `AggregateException` 报告，语言不回滚。UI 线程调度由 Shell 负责。
- 持久化：本任务不写配置。主题与语言保存交 Shell，用 `AppLanguages.Resolve(saved, system)` 决定启动语言。

## 验收逐项

|项|状态|证据|
|---|---|---|
|语言往返|Passed|`LanguageRoundTrip_...`、`EveryCommonKey_RoundTrips_...`：90 键两种语言往返文本一致，均为精确命中，无回退/缺失；相同语言不重复通知，事件含前后语言与递增 Revision|
|缺键|Passed|`MissingKey_...`、`KeyMissingInCurrentLanguage_...`、`Audit_Reports_...`、`EveryCommonKeysConstant_...`、`EveryCommonErrorCode_...`：标记、记录、回退、严格抛出、审计各类问题；每个 `CommonKeys` 常量与每个错误码两种语言均存在|
|数字草稿无损|Passed（服务层）|`LanguageSwitch_DoesNotChangeProcessCultureOrNumericDraftText`：在 de-DE/fr-FR 进程文化下多次切换，草稿样本（`1,5`、`1.5e-3`、全角、空串、`NaN` 等）逐字不变、进程文化不变；`Format_UsesInvariant...` 两种语言均输出 `1234.5`；源码守卫禁止赋值进程/线程文化|
|编辑器草稿实际保留|NotRun|H 编辑器尚未接入本服务；须总控在接线后验证|
|动态刷新|Passed（服务层）/ NotRun（XAML）|`LocalizedText_...`、`BindingSource_...`：切换后文本与 `Item[]` 通知就地更新，无需重建。Avalonia 索引器/编译绑定在 XAML 中的实际刷新未运行，见缺口|
|线程安全|Passed|并发 8000 次读 + 切换无缺失/回退|
|依赖边界|Passed|源码守卫：Localization 不含 Avalonia 或 `Animusphere.Cufsm`，仅含 `.cs`；DI 构建通过 `ValidateScopes`+`ValidateOnBuild`|
|白名单|Passed|仅新增 `src/Animusphere.Desktop/Localization/`、`docs/tasks/ALPHA-I18N/`；项目文件、包锁、Bootstrap、Editor、CI、冻结数据均未改|

## 命令与结果

|命令|退出码|结果|
|---|---|---|
|`dotnet restore Animusphere.slnx --locked-mode`|0|三个项目还原|
|`dotnet build Animusphere.slnx -c Release --no-restore`|0|0 警告 0 错误（含 Desktop 编译 Localization）|
|`dotnet test Animusphere.slnx -c Release --no-build`|0|270/270 通过（基线套件不变；本任务测试不在该解决方案内）|
|`dotnet restore docs/tasks/ALPHA-I18N/tests/Animusphere.Desktop.Localization.Tests --locked-mode`|0|锁文件一致|
|`dotnet test docs/tasks/ALPHA-I18N/tests/Animusphere.Desktop.Localization.Tests -c Release --no-restore`|0|41/41 通过|
|`dotnet run --project src/Animusphere.Desktop -c Release --no-build -- --smoke-test`|0|`smoke-test OK`，Schema 1.0.0|

首次测试运行曾失败 1 项（我写的键数阈值 100 高于实际 90），已改为 ≥ 90，未放宽其他断言。

## 缺口、阻塞与 NotRun

- **接线 NotRun / 待 B**：`AddDesktopLocalization()` 尚未接入 `DesktopCompositionRoot`，无 UI 截图可提供；两种语言全流程、无遗漏、哈希/导出不变由总控接线后检查。
- **XAML 动态刷新 NotRun**：`LocalizationBindingSource` 的 `[key]` 索引器绑定在 Avalonia 12 编译绑定下对含 `.` 的键是否可用未经验证；若不可用，可改用每个标签持有 `LocalizedText` 的视图模型属性，二者均不需重建工程或窗口。该风险记入缺口，不以重建代替。
- **测试工程位置**：`tests/Animusphere.Cufsm.Tests` 与解决方案属 B 独占，本项目放在任务目录且不在 `Animusphere.slnx` 内；是否纳入 CI 由 B 决定。
- **资源形式**：因不得改项目文件，资源为代码内双语表而非 `.resx`/嵌入文件；换形式须 B 修改项目文件。
- **各模块文案**：H 编辑器现有英文常量（如 `PresetOnlyEditorNotice`）未本地化，属 Editor 白名单；ALPHA-UI/REF/M/I 各自登记目录。
- 未在 macOS/Linux 运行（Blocked：仅 Windows 环境）。
