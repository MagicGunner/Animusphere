# ALPHA-M · Alpha 阶段任务书

推荐 Antigravity / Gemini Pro · High。起点 `alpha1-review-base`。模型不可用时选择同平台同等级型号。依赖与验收以[统一分配](../NEXT_TASKS.md)为准。

## 可复制的独立会话指令

```text
仅执行 Animusphere ALPHA-M。打开 D:/00-Code/Animusphere-alpha-m，应为 codex/alpha-m。起点为本地不可移动标签 alpha1-review-base，用 git rev-parse 'refs/tags/alpha1-review-base^{commit}' 核对完整 SHA。
核对工作树、分支、起点及未提交文件。缺目录、基点不符或有他人修改即停止。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/adr/ADR-0007-alpha.md、docs/reviews/alpha1/README.md 和 docs/agents/ALPHA-M.md。
抽取适配现有 F 重构的三维视图。验证包内冻结清单和选点键，不按最近长度、夹取索引或错误来源替代。保留旋转、缩放、放大、动画和 PNG 标识，修复同秒导出冲突。错误输入、缺失模态或模型变更清空旧图。提供冻结 C 示例及合成 ST170 的显式区分。合窗依赖 ALPHA-UI 和 B2。
仅改 experiments/M-Preview/src/、experiments/M-Preview/tests/、src/Animusphere.Desktop/Modes/、docs/tasks/ALPHA-M/。遵守统一数值门槛与 B 独占规则。冻结文件、其他树和参考源只读，保留失败，禁用未准入计算。锁定还原、Release 构建、测试及实跑适用程序。记录基点/提交、文件、平台、命令/退出码、误差、截图或可复核输出、未运行与阻塞项。只在本分支本地提交，不推送、不合并、不启动其他任务。
```
