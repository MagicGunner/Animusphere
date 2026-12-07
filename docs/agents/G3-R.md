# G3-R · 原生求解原型的认证收尾

由 Antigravity / Gemini Pro High 开发，Codex 独立审查。工作树 D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r，分支 codex/g3-r。签发标签 g3-r-base 的完整 SHA 见 [P3 交接](../handover/P3.md)（位于总控树）。签发对象包含 G3、CERT-R、A-01-R 和本任务书。以 git rev-parse HEAD 与签发 SHA 核对。

## 实施范围

保留 G3 的原生构建、LP64、加载清单、三函数 ABI、工作进程和只读输入。仅允许修改 experiments/G3/src/Animusphere.Experiments.G3/ 内的 C# 认证逻辑及其调用点、新增 experiments/G3-R/ 隔离回归与 docs/tasks/G3-R/ 证据。不修改生产项目、公共契约、CI、包锁、上游、冻结数据、G3/CERT-R 历史证据。保持 Python 在离线复核端。复用 CERT-R 的精确区间、向外取整、跨边界整簇和精确符号置换对合分解。逐元素验证两矩阵满足分解恒等式，以原矩阵认证和判残差；分解条件失败即保留原路由或显式拒绝。认证代码只读输入矩阵、请求与预算，不读取档案预期或算例名。

## 输入与判据

以 [G3 事后审计](../tasks/G3/g3_posthoc_audit.json) 中的 safeRefusalsRequiringExternalOrCertR 八例及 [实际 J 原对](../tasks/CERT-R/jbox_cc_raw_summary.json) 为缺口清单，按字节哈希锁定。八例为五对 R40 工况和 average、integral、raw 三对 ssPureBending1kNmL3000mmM123，具体名称以 JSON 为准。实际 J_Box_CC_UniformComp_L3000 要求 96 正、0 负、0 无穷，请求 6 返回跨界完整 7 根，同时保持原始 K、Kg 哈希。对称化派生对单列。保留边界反例、弱有限根、拒绝、剩余数不足与原矩阵失败记录。

1. 优先做九个输入和 boundary.py 的新旧盲跑并对照谱计数、最低 k、整簇维数、区间、原矩阵左右残差和子空间。转换、倒数及簇闭包须证明向外包围；边界精确等号亦须覆盖。
2. 再跑 G2 全 179 对，目标为 167 已认证、7 正根不足、5 护栏拒绝且逐例吻合；实际 J 全 10 原对通过。检查两组 C-R 候选七根前缀及近重根簇；保留候选状态和独立 QZ 的适用限制。
3. 遵守[原数值要求](../research/p2-route.md)及更严格分项阈值。同模型根相对误差 ≤0.1%，原式归一化残差 ≤1e-8，孤立 MAC ≥0.999，完整簇同维且最大主角 ≤1e-6 rad。维持 G3 的阶数、内存、超时、取消、错误注入、固定加载与零假阳性要求。执行原 33 项 ABI/故障回归，分别记录 Windows、Linux、macOS 的实跑、Blocked 或 NotRun。保留失败输入和失败输出。
4. 对仍未获证的输入，输出结构化拒绝且发布数为零。报告受影响的具体域、可独立验收的域和原因；停止在本任务边界，交 N2 与 B 决策。不得以白名单名称触发认证，不得调宽阈值、增加生产依赖或解除产品锁。

## 交付

在 docs/tasks/G3-R/ 交付文件与 SHA 清单、预注册标准、环境与命令、每例输入哈希和旧/新判定、原式残差、簇与资源对照、失败重放及独立审计入口。大证据置于独立证据目录；小摘要、审计器与复现命令进入 Git。完成仅本地提交并停止，等待签发 B-N。
