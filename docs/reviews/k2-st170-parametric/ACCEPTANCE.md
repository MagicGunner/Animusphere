# K2-ST170-PARAMETRIC · P3 独立审定

2026-12-10 接受当前 Windows x64 主机上的限域内部试用。工程适用范围等待签署。G3-R、240 阶上限、公开计算入口状态和未分类规则沿用冻结基线。

## 源码、证据与交付

| 项目 | 复核结果 |
| --- | --- |
| 开发分支及最终交付 | `codex/k2-st170-parametric` · `4151ad1d3701f788a87b411f81cc8e7625728a4e` · 原工作树干净 |
| 已测发布源码 | `a8aa6da7c7f320fb4b72d18b9261945f2e714c7c` · 通过 `Review.targets` 启用限域内部入口 |
| P3 集成基线 | `codex/integration-p3` · `a7af47d26351f944dfb7b425094743eb0a04a2f5` · 源码、发布脚本及构建开关逐项一致 |
| 原始证据 | 10,032 个文件大小及摘要全部复核 · 原清单 SHA-256 `fece76c5277ee50d20ef7dd92992fde6f455a36336df20a11dc19b0a3ad5fab9` |
| Windows 试用包 | 更新包内试用说明和全清单 · 全部程序、示例工程和冻结样例字节与原受测包一致 · 348 个载荷文件逐项复核 · 解包后后端验证退出 0 |
| ZIP SHA-256 | `8ed983fb8268bc597dbe4e0c96230d209efdb00459b9ff1fd7729f3a6fa596fc` |
| Release 和实际窗口 | 复用 411/411 Release 和实机证据 · 样例 60 点、保存重开前后 600 模态行、JSON 序列相同 · 三维结果可追溯到曲线模型、同一长度与模态 · 原截图内部编码为 JPEG |

[内部试用 ZIP](D:/00-Code/Animusphere-Evidence/releases/K2-ST170-PARAMETRIC-P3-a8aa6da-win-x64.zip) · [ZIP 摘要](D:/00-Code/Animusphere-Evidence/releases/K2-ST170-PARAMETRIC-P3-a8aa6da-win-x64.zip.sha256) · [开包验证](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/trial-backend-command.json) · [P3 核验记录](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/delivery-audit.log) · [开发侧报告](../../tasks/K/ST170-Parametric/RESULTS.md)

## 接受范围

标准外尺寸 170 × 170 mm、外 R40、单室闭口、均匀有限厚度 2.0～6.0 mm，默认各向同性线弹性钢 E=210000 MPa、ν=0.30、G 由 E 和 ν 推导。S–S、单纵向项 m=1，八区独立分段／弦段，可用网格由标准几何重建并依实际连通性、输入身份与预算判定，矩阵阶数 ≤240。初始扫描允许 40～10000 mm 内 2～60 个严格递增半波长。原自适应加密与时限继续生效。工况为纯压、正 Mx 纯弯，以及固定 N 与同比例加载各自的压弯／拉弯。保留基于数值证书的逐点发布、拒绝、预载不定或失稳、取消和超时。

| 验收项 | P3 界定 |
| --- | --- |
| 参数化准入 | 通过限域内部试用。独立按条件准入并重建核对网格。样本覆盖端点、域内非整数厚度、网格分配和边界负例。 |
| 同网格一致性 | 307/307 点及 3,075 根通过。最大相对根差 4.038×10⁻⁹；独立全量原对的最大左右重算残差各为 9.23×10⁻¹²；近根簇最大主角 1.906×10⁻¹¹ rad。 |
| 求解认证及资源 | 102 个新增固定轴力点的预载与移位两阶段记录齐全，负预载无正根时仍保留真实预载结果。临界、初始失稳、全拉无正根、244 阶拒绝及整扫截止均保留原语义。上限与所有原时限保持。 |
| 网格收敛与实际构件 | 240 阶全域网格收敛未签署。闭口 cFSM 保持未分类，有效普通 FSM 可按内部范围发布。实际构件及一般端部边界、设计规范输入、干净离线主机和跨平台发布未在本次验收。 |

## 网格、扫长与边界

P3 使用 MATLAB R2025b，复用冻结 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 的隔离副本及独立组装。各厚度和路径将轴力、预载和 Mx 参考量固定为原 240 阶模型的物理结果量，继续按每层截面属性生成平衡应力。五种厚度为 2、3.14159、4、4.625、6 mm。各分配在相同半波长比较根和共同坐标最低位移子空间，另在固定网格上逐级缩窄谷区。

- **方案 A。** 十条三层分配路线覆盖直板增密、圆角增密、横纵偏密及受压侧局部加密。受压侧偏密的一个 212→220→240 阶方案在 20 个内部谷的定长点上两次变化为 0.035%～0.081% 和 0.078%～0.149%，相对 672 阶为 0.0003%～0.124%。240 阶的独立局部细扫对高阶各自最低根的最大差异为 0.125%，最后两轮根值和谷位变化分别不超过 0.000068% 和 0.094%。同一方案的短、中、长锚点 90 项有 86 项同时满足两次 0.5% 和细网差异 0.5%；约 632.46 mm 的 2/3.14159/4 mm 纯压及 2 mm 同比例压弯超标，最大 2.185%。该结果支持在 240 阶内继续寻找按加载分配的规则。
- **方案 B。** 240→336→448→560→672 阶建立独立有限网格参考。最后两次定长变化上界为 0.135%、0.076%。原均匀分配 240 阶与 672 阶的定长差在内部谷为 0.593%～1.164%，分别局部细扫后两网谷底差为 0.595%～1.166%。在各自固定网格上，站点到复扫谷底的最大根值变化分别为 0.000144% 和 0.00211%，网格离散差显著大于采样误差。内部谷证据支持局部网格改进；当前样本不足以判定必须扩容，也不足以签署整个参数域收敛。

五种厚度在纯压及同比例压弯的 10 个组合均保留 10000 mm 搜索边界最低采样标记。细网对照在相同端点计算，不作内部谷认定或实际构件换算。P3 首次复算在细网长波下触发了力向量相对残差断言。证据保留该失败，同时记录独立参考的范数型后向误差及力向量相对残差。细网内部谷的力向量相对残差低于 1.01×10⁻¹¹，长波端最高约 4.37×10⁻⁶，后者仅作参考趋势。产品运行时认证保持原标准。

[分配对照](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/allocation.csv) · [细网定长参考](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/reference.csv) · [固定网格扫长](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/scan.csv) · [固定物理载荷](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/held-loads.csv) · [偏密方案短中长锚点](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/layout-anchors.csv) · [偏密方案扫长](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/layout-scan.csv) · [复算脚本](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/p3_mesh_study.m) · [P3 证据清单](D:/00-Code/Animusphere-Evidence/K2-ST170-PARAMETRIC/p3-mesh-review/p3-files.csv)

### P3 范围外及后续

只签发 [K2-ST170-MESH-CONVERGENCE](../../agents/K2-ST170-MESH-CONVERGENCE.md)。整合复用独立 CUFSM 和参数批量清单，按单室闭口计算域推进。通用截面及实际构件边界依对应数学及工程范围另行验收。
