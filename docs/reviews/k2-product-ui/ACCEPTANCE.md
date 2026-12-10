# K2-PRODUCT-UI · P3 独立阶段复核

2026-12-10。接受该候选用于已签署范围的 Windows x64 内部试用。分支 `codex/k2-product-ui`，签发基线 `1fcd79a150965a7ee67041722de771d22aff074b`，实际发布源码 `94a9d251727acc52070882965429603a897fdec4`，验收交付 HEAD `40123dd6382088d7c23517d6e56a23d83e277a79`，工作树干净。签发至受测提交仅修改五个白名单内的桌面编辑、视图与本地化文件，验收提交只增补文档。240 阶、G3-R、公开生产锁和工程存档契约沿用既有设置。

## 包与功能

- 原 ZIP 与 288 个清单文件摘要复核通过，冻结 ABI v1 DLL SHA-256 为 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。从新的解包目录执行冒烟退出 0。P3 从候选隔离源码使用 .NET SDK 10.0.116 锁定还原、Release 构建和测试，411/411 通过。[ZIP](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/final-stage/K2-PRODUCT-UI-94a9d25-win-x64.zip) · [核验日志](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/p3-review/zip-check.log) · [独立 Release 回归](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/p3-review/K2-Product-Ui-P3.trx)
- 保留开发端的 C 型和 ST170 实算、曲线/模态联动、双语、结果失效和保存重开证据。四工况、两种加载路径及原生回调取消由开发端真实服务专项通过。[开发验收及实测](D:/00-Code/Animusphere-Worktrees/k2-product-ui/Animusphere/docs/tasks/K/Product-UI/ACCEPTANCE.md)
- P3 从同一解包候选补测窗口「取消计算」。卷边 C 型纯压，31 节点、30 条带、124 阶，60 个初始半波长覆盖 40～10000 mm。点击时正在求解，最终界面显示已取消、未绑定结果、未回退参考数据，原结果保持过期，曲线及三维按钮禁用。同一输入重试完成 97 个长度点并恢复曲线入口。[取消](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/p3-review/window-cancelled.jpeg) · [取消后重算](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/p3-review/window-cancel-retry.jpeg)

ZIP SHA-256 `cee777ca0e35eb8e3b0e657ecf564bd8a02fce3a14d4180d2b061939cadfb304`。

## 长波 CSV 边界

`axial-20k` 在签发基线及候选均触发既有逐字节 CSV 断言并退出 2。P3 在隔离副本追加一行诊断写出后复跑，重开前后 170 条数据行逐字段相等，文件唯一变化为 `cfsm_selection.selection.ProjectVersion` 由 29 更新为 31。该字段记录工作区编辑版本；结果摘要、选点与 cFSM 诊断一致。完整长波专项仍保留原退出状态。此问题登记为发布导出一致性检查，纳入 P3 导出集成。[基线原始失败](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/5014353/checks/baseline-k2-r32-product/failure.txt) · [独立差异](D:/00-Code/Animusphere-Evidence/K2-PRODUCT-UI/p3-review/r32-diff.json)

## 集成状态

本次结论限于当前已获准的窗口实算及可编辑的构件输入。真实通用域、实际构件长度和端部实算仍需 P3 统一接线并以运行证据审定。部分既有服务诊断和切换语言前生成的失效详情维持原语言。批算／Excel、干净 Windows 和公开生产入口待对应阶段验证。[V1.0 交付契约](../../V1-DELIVERY.md)
