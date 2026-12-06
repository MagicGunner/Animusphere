# CERT-R · 边界簇与实际闭口原矩阵

Antigravity / Gemini Pro · High。与 G3 并行，交 N2 复核。级别为正确性修复。见[原始失败](../reviews/alpha2/README.md)。

```text
仅执行 CERT-R。打开 D:/00-Code/Animusphere-cert-r，核对 codex/cert-r、干净状态及 alpha2-b-g 的签发 SHA。读 AGENTS.md、docs/NEXT_TASKS.md、docs/agents/CERT-R.md、docs/reviews/alpha2/README.md、ADR-0006 至 0009 和 B2 预算。
仅修改 experiments/CERT-R/、docs/tasks/CERT-R/。复用 CERT，提供可重放修复/适配层给 G3，禁止修改历史记录、基准及生产代码。先复现 boundary.py。用精确比较或向外取整的区间贯穿缩放、倒数、簇分界和跨块合并。测试间隙阈值两侧及等号、输入顺序、共同尺度和链式簇，新反例必须完整返回两根。无法证明时显式拒绝。
对 J_Box_CC_UniformComp_L3000 原始字节完成低段、整簇和全谱认证，记录原式残差、秩及子空间。优先可靠慢路径。对称化不得覆盖原对。预算内仍无法认证则原对继续拒绝、报告该工况未通过。复验 179 对与实际 J 输入，禁止按样本名选路。只解决上述问题，达标即交付，超预算停止。列明基点/提交、命令、环境、结果、失败和限制，仅本地提交。
```
