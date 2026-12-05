# C-R · MATLAB 闭口重根簇补充

Antigravity 高能力模型 high。C、N，可并行，按 C 的基准维护权限执行。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。分支 `codex/c-r`，目录 `D:/00-Code/Animusphere-c-r`。
只允许修改 benchmarks/matlab/CR/、benchmarks/supplements/CR-v1/、tests/Animusphere.Cufsm.Tests/CR/、docs/tasks/CR/。其他目录只读。遵守[任务分配及统一验收](../NEXT_TASKS.md)、[数值决策](../adr/ADR-0006-p2.md)、[复验证据](../reviews/p2/README.md)和[正式验收](../06-validation.md)。

以 ssUniformCompressionA200mm 和 ccUniformCompressionL3000mmM123 为对象。按原输入重放 6 根，再递增请求直到跨越第 7 根所在簇，并用下一根间隙及完整谱核定边界。保存 K、Kg、R、全部簇向量、根、单位、映射、原式残差、版本、路径优先级、种子与原始日志。重复导出，记录字节/数值差异。新清单列文件 SHA-256、来源和旧 ID 的一对多关系，校验旧 71 个哈希及前缀，比较子空间维数和主角。新版本先标候选，未经 N2 审核不得成为正式预期。禁止以 C# 输出修正 MATLAB。

## 独立会话指令

```text
仅执行 Animusphere C-R。复用 P2 收尾提交的工作树，按 NEXT_TASKS 确认唯一基点 SHA。打开 D:/00-Code/Animusphere-c-r，核对 codex/c-r、HEAD 和已有改动。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/NEXT_TASKS.md、docs/agents/C-R.md 及引用文档。实际运行隔离 MATLAB，补全两项闭口轴压跨界簇，交 N2 独立审核。只在白名单内编辑，保留历史基准及失败证据。遵守统一验收，记录平台、版本、输入哈希、命令、退出码、证据与阻塞。仅本地提交，不合并或推送。
```
