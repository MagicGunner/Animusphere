# CERT · Alpha 阶段任务书

推荐 Antigravity / Gemini Pro · High。起点 `alpha1-review-base`。模型不可用时选择同平台同等级型号。依赖与验收以[统一分配](../NEXT_TASKS.md)为准。

## 可复制的独立会话指令

```text
仅执行 Animusphere CERT。打开 D:/00-Code/Animusphere-cert，应为 codex/cert。起点为本地不可移动标签 alpha1-review-base，用 git rev-parse 'refs/tags/alpha1-review-base^{commit}' 核对完整 SHA。
核对工作树、分支、起点及未提交文件。缺目录、基点不符或有他人修改即停止。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/adr/ADR-0007-alpha.md、docs/reviews/alpha1/README.md 和 docs/agents/CERT.md。
验证 ADR-0007 的在线认证判据，先用存档与 J-01 输入。给出带误差界的惯性/区间计数、零核、完整簇分离、尾谱、升级/拒绝及超时规则。做盲选路径、并行/预算与假阳性反例，报告运行时间及峰值。禁止查参考答案选路。交 B2/G3 接口建议，不替换 ExactInertia。
仅改 experiments/CERT/、docs/tasks/CERT/。遵守统一数值门槛与 B 独占规则。冻结文件、其他树和参考源只读，保留失败，禁用未准入计算。锁定还原、Release 构建、测试及实跑适用程序。记录基点/提交、文件、平台、命令/退出码、误差、截图或可复核输出、未运行与阻塞项。只在本分支本地提交，不推送、不合并、不启动其他任务。
```
