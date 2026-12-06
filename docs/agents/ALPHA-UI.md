# ALPHA-UI · Alpha 阶段任务书

推荐 Copilot / Claude Sonnet · High。起点 `alpha1-review-base`。模型不可用时选择同平台同等级型号。依赖与验收以[统一分配](../NEXT_TASKS.md)为准。

## 可复制的独立会话指令

```text
仅执行 Animusphere ALPHA-UI。打开 D:/00-Code/Animusphere-alpha-ui，应为 copilot/alpha-ui。起点为本地不可移动标签 alpha1-review-base，用 git rev-parse 'refs/tags/alpha1-review-base^{commit}' 核对完整 SHA。
核对工作树、分支、起点及未提交文件。缺目录、基点不符或有他人修改即停止。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/adr/ADR-0007-alpha.md、docs/reviews/alpha1/README.md 和 docs/agents/ALPHA-UI.md。
统一桌面壳与曲线视图，先接 official_batchcufsm5 同源点集。保留半波长/实长、失败断点、缩放/平移/选点和 CSV/JSON/PNG 来源。按文档约定传不可变选择键，不引用试验程序或求解器。用过期、无振型和错源点测试拒绝。共享类型/项目引用交 B2。先交独立可运行界面，合窗联动等 ALPHA-M、B2 联测。
仅改 src/Animusphere.Desktop/Editor/、src/Animusphere.Desktop/Curves/、experiments/L-Preview/src/、docs/tasks/ALPHA-UI/。遵守统一数值门槛与 B 独占规则。冻结文件、其他树和参考源只读，保留失败，禁用未准入计算。锁定还原、Release 构建、测试及实跑适用程序。记录基点/提交、文件、平台、命令/退出码、误差、截图或可复核输出、未运行与阻塞项。只在本分支本地提交，不推送、不合并、不启动其他任务。
```
