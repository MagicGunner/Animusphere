# J-R · Alpha 阶段任务书

推荐 Antigravity / Gemini Pro · High。起点 `alpha1-review-base`。模型不可用时选择同平台同等级型号。依赖与验收以[统一分配](../NEXT_TASKS.md)为准。

## 可复制的独立会话指令

```text
仅执行 Animusphere J-R。打开 D:/00-Code/Animusphere-j-r，应为 codex/j-r。起点为本地不可移动标签 alpha1-review-base，用 git rev-parse 'refs/tags/alpha1-review-base^{commit}' 核对完整 SHA。
核对工作树、分支、起点及未提交文件。缺目录、基点不符或有他人修改即停止。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/adr/ADR-0007-alpha.md、docs/reviews/alpha1/README.md 和 docs/agents/J-R.md。
追溯 J-01。按 check_j.py 复现并保留哈希，对原 MATLAB、平均、N 重建、J 形心和冻结应力输入分别给秩/惯性、全谱、最低 6 根及边界簇。逐条定位几何、应力、旋转和项间零块的来源，用解析/高精度辨别模型与舍入差异。若需改 J 生产实现先报告具体缺陷与最小补丁建议。不得把不同输入强行调成相同尾谱。
仅改 experiments/J-R/、tests/Animusphere.Cufsm.Tests/J-R/、docs/tasks/J-R/。遵守统一数值门槛与 B 独占规则。冻结文件、其他树和参考源只读，保留失败，禁用未准入计算。锁定还原、Release 构建、测试及实跑适用程序。记录基点/提交、文件、平台、命令/退出码、误差、截图或可复核输出、未运行与阻塞项。只在本分支本地提交，不推送、不合并、不启动其他任务。
```
