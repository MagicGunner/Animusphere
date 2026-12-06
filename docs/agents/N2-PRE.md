# N2-PRE · Alpha 阶段任务书

推荐 Codex Astra · High。起点 `alpha1-review-base`。模型不可用时选择同平台同等级型号。依赖与验收以[统一分配](../NEXT_TASKS.md)为准。

## 可复制的独立会话指令

```text
仅执行 Animusphere N2-PRE。打开 D:/00-Code/Animusphere-n2-pre，应为 codex/n2-pre。起点为本地不可移动标签 alpha1-review-base，用 git rev-parse 'refs/tags/alpha1-review-base^{commit}' 核对完整 SHA。
核对工作树、分支、起点及未提交文件。缺目录、基点不符或有他人修改即停止。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/adr/ADR-0007-alpha.md、docs/reviews/alpha1/README.md 和 docs/agents/N2-PRE.md。
独立复核 C-R 原始导出、文件、矩阵、完整第 6/7 簇及第 8 根间隔，调查 G2 的四项 MATLAB 秩失败、尾根与 J-01。独立核对 FC/FC-B 模态子空间、闭合、重根跨类及三端部适用反例。分开给出基准晋升建议、分类限制和未执行项。不得修改预期，不代签正式 N2。
仅改 benchmarks/reports/N2-PRE/、tests/Animusphere.Cufsm.Tests/N2-PRE/、docs/tasks/N2-PRE/。遵守统一数值门槛与 B 独占规则。冻结文件、其他树和参考源只读，保留失败，禁用未准入计算。锁定还原、Release 构建、测试及实跑适用程序。记录基点/提交、文件、平台、命令/退出码、误差、截图或可复核输出、未运行与阻塞项。只在本分支本地提交，不推送、不合并、不启动其他任务。
```
