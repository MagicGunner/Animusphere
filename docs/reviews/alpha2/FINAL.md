# 第二批正式审查及 Alpha 2 Windows 试用验收 · 2026-12-07

## 交付判定

Windows x64 内部便携版通过。产品标签 alpha2-product-release 为 f099bdeab41d452791b1b734e15c354c019fd544。数值成果在其后的集成提交 b2ea7f21ac0f48f35542a1d480cdf03e87572837 汇合。两者分别供试用与研发。公开自主 FSM 和主轴分析继续锁定，冻结参考振型标记未分类。

|任务与最终提交|签发基点|审查结论与证据|
|---|---|---|
|I ca1eb92c29482e06aabb3647c7ac29fe0aa230d6|A1|工程读写、最近工程、恢复和失效通过。存储专项 46/46。[交付](../../tasks/I/acceptance.md)|
|ALPHA-REF ccfffe0b19ce5bb9c965af305ce3fff3f538f380|A1|分发清单约束导入，数据来源与原始长度、模态索引贯穿组合根。100×10 特征对、76,000 DOF 逐项对照。[交付](../../tasks/ALPHA-REF/acceptance.md)|
|ALPHA-UI ada7d0b2f6ce7b24fb31ffbc733f92472bb2f793|A1|统一壳承载曲线和编辑器，双语切换保护数字草稿，参考模式允许取点。专项 12/12。[交付](../../tasks/ALPHA-UI/acceptance.md)|
|ALPHA-M 431d813927ba756377f33a1c50fde6d7daa64b0e|A1|同源选择驱动真实三维重构和导出。专项 30/30。[交付](../../tasks/ALPHA-M/acceptance.md)|
|A-01-R df2019940d486b634133575fea0ee830802907af|B-L|内部双轴闭环及拒绝通过阶段审查。6 截面×12 工况，强类型弧度、保留 Ixz、独立应力积分和旋转对照。方管、ST170 等惯性轴不可唯一确定，主轴输入明确拒绝。公开准入待审。[报告](../../tasks/A-01-R/README.md)|
|G3 bc01240e6aaa9d43dfbdf7496dd778e5a56c4b57|B-G|Windows 隔离原型通过；G2 159 已认证、7 根数不足、5 护栏拒绝、8 数学拒绝，后者构成认证覆盖缺口。10 个 J 原对中 9 个获证。单列的对称化派生对获证。[报告](../../tasks/G3/README.md)|
|CERT-R 22a3cea0135efe084535bd2475552fa0e9ab4ef6|B-G|研究实现通过。48 项反例回归，179 对分类 167/7/5，实际 J 原对 10/10。原闭口 C-C 的 96 个正根、请求 6 发布 7、最大右残差约 1.32e-15。原对哈希与原式残差见[证书](../../tasks/CERT-R/jbox_cc_raw_summary.json)。|

A1 c6516a971ad00937c5781f06a108c6ade80aaafa，B-L 0a8afda22e00dc294ea249cb67e44fcadeb69ae7，B-G d8d649ef9ac256ab18e4cff994fe0268e0683a58。[签发与白名单](START.md)。七棵任务树 HEAD 经复核，均干净，改动在签发范围。集成人完成共享接线，生产端使用经校验的参考加载器重新构建只读工程。

## 可复核的交付

- 发布目录 D:/00-Code/Animusphere-Evidence/releases/Alpha2-win-x64。入口 Editor/Animusphere.Desktop.exe，EXE SHA-256 为 63b8918e4f28e7fa9e9f73ecaf556ac9f7caebbc47faccd4224d316ce74bebe4。相邻 ZIP 共 81686074 字节，SHA-256 为 256ff5573809f18dce570090e99a76987ada896ee89379f48636bec6d51d24d1。已对照解压目录与 ZIP 全部 343 项清单文件。冻结基准 71 项尺寸与 SHA-256 均符合原清单。
- Windows x64，锁定 SDK 10.0.115。Release 构建零警告零错误，存储、曲线、三维专项及组合根退出 0；集成三项数值成果后 dotnet test Animusphere.slnx -c Release --no-restore 通过 292/292，无跳过。此前 41 项 I18N 专项沿用。组合根运行产品与打包 EXE 两次均通过。无参数从独立工作目录启动 EXE，主窗口 Animusphere · Untitled 正常响应并关闭。
- [组合根实测代码](../../../src/Animusphere.Desktop/Bootstrap/ProductCheck.cs)覆盖语言与输入哈希、保存重开、最近工程、真实数据和 76,000 分量、曲线点与三维视图、PNG/CSV/JSON、只读工程还原、错误来源、旧结果及计算锁。发布目录 screenshots 内有 editor-zh.png、curve-en.png、mode-en.png、带来源标识的导出及 verified.txt。[人工试用与范围](PRODUCT-TRIAL.md)。官方任意网格不能无损转成当前预设，复制到可编辑预设已禁用。人工干净机和其他 RID 产品试用待执行。
- 数值复核重放 experiments/CERT-R/replay_boundary.py，输出完整 2 根；使用已完成盲跑的输出重放 experiments/CERT-R/verify_blind_r.py 及 experiments/G3/scripts/audit_g3_results.py，均退出 0。核对 G3 源包和本机 DLL 与锁定 SHA 一致。OpenBLAS 0.3.30 / LAPACK 3.12.0、LP64 C ABI v1、单线程、固定路径加载、隔离进程、512 MiB Job 上限、33/33 故障与契约记录见 [G3 复现](../../tasks/G3/reproduce.md)。未签名的 G3 DLL 仅用于隔离试验。正式 CI 与 Linux x64、macOS ARM64 本轮无实跑通行记录。
- 仓库外证据 D:/00-Code/Animusphere-Evidence/P2-final/b2ea7f2 保存 239 项及 SHA256SUMS，含实际 J 原字节、CERT-R 和 G3 输出、独立复核以及原始 AlphaRefVerifier 两个源文件。该验证器有任务树绝对路径并会写报告，复现时应在隔离副本设置 RepoRoot、OfficialDir、EvidenceRoot 和项目引用。历史 16/16 结果来自任务交付；本轮使用已入库的 ProductCheck 复核最终 EXE。重放 CERT-R 审计应复制 cert 输出到临时目录，避免覆盖归档。[算法复现](../../tasks/CERT-R/reproduce.md)。

本次接纳内部实现及研究证据。G3-R 完成后由 N2 独立数值验收、B 决定生产范围和接线、K 实现被批准的普通 FSM。ST170 工程 969 项、E1 和工程签署继续开放。原失败证据保留。
