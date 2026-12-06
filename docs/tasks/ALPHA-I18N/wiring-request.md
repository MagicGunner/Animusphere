# ALPHA-I18N · 接线与资源约定

来源：ALPHA-I18N，分支 `copilot/alpha-i18n`，基点 `aaf7ec3584cbba1ca1074bc106249eced41533ae`。以下内容位于他人白名单，本任务未改动，交 B/集成人与各模块负责人执行。

## 给 B / 集成人（Bootstrap）

1. 在 `DesktopCompositionRoot.ConfigureServices` 调用 `services.AddDesktopLocalization(o => o.InitialLanguage = AppLanguages.Resolve(savedTag, CultureInfo.CurrentUICulture.Name));`。`savedTag` 来自 Shell 的配置读取。
2. 各模块目录用 `services.AddLocalizationCatalog(XxxCatalog.Create())` 登记；`ILocalizationService` 在首次解析时汇集全部目录。注册后启动自检调用 `Audit()`，`IsClean` 为 false 则启动自检失败并打印 `ToString()`。
3. 可选：把 `docs/tasks/ALPHA-I18N/tests/Animusphere.Desktop.Localization.Tests` 纳入解决方案或 CI（需要 B 改 `Animusphere.slnx`）。无新增生产依赖，沿用已有的 `Microsoft.Extensions.DependencyInjection`。
4. CI 与测试宿主中把 `LocalizationOptions.ThrowOnMissingKey` 设为 true，使缺键直接失败。

## 给 Shell

- 语言/主题持久化、语言菜单与 UI 线程调度归 Shell。语言菜单项文本用 `CommonKeys.Language.ZhCn/En`（原语名称，不随语言变化）与 `CommonKeys.Menu.*`。
- 在 UI 线程调用 `ILocalizationService.SetLanguage`；订阅者在同一线程同步收到通知。切换不得重建工程、窗口或视图模型，且必须保留工程、脏标志、输入草稿、选点、视角和图表范围。
- 视图模型异步回调可用 `Revision` 丢弃旧语言下发起的工作。
- 主题切换不得隐藏锁定原因、来源和分类状态；这些文案走 `common.status.*` 与模块键。

## 给各模块（Editor、Curves、Modes、ReferenceData、Project）

- 在自己目录新建一个 `XxxCatalog`，用 `LocalizationCatalog.FromEntries(LocalizationModules.<模块>, (key, "中文", "English"), …)` 声明，键以模块前缀开头，并为键写常量。每个键必须两种语言齐全，占位符 `{0}` 的集合须一致。
- 错误与诊断：保留稳定码，用 `LocalizationKeys.ForErrorCode(module, code)` 取消息键，如 `editor.error.editor_invalid_number`；码、枚举名、文件字段、CSV/JSON 键和哈希输入不得本地化。
- 带数字的消息用 `ILocalizationService.Format`（固定 InvariantCulture），不要用当前文化拼接数字。数字输入草稿保持用户原文，不经过本服务。
- 在 XAML 中优先使用持有 `LocalizedText` 的视图模型属性；使用 `LocalizationBindingSource` 的索引器绑定前，先在真实 Avalonia 12 编译绑定下验证含 `.` 的键。
- 视图模型持有的 `LocalizedText` 须在释放时 `Dispose`。
- 不要把 `ThrowOnMissingKey` 在生产配置打开；生产缺键显示 `[!key]` 并记入 `ObservedMissingKeys`。
