# Animusphere · 总体架构与技术决策

当前增量架构见[双线决策](adr/ADR-0008-dual-track.md)。区分桌面工程、参考数据读取、完整 FSM 服务与矩阵求解。保持现有三项目，产品排期按[当前路线](07-roadmap.md)。

首版默认三个生产与测试项目，源码、基准和临时技术试验按目录隔离。持久化格式和渲染后端可按验证结果调整。

## 项目与依赖

根解决方案固定为 Animusphere.slnx。项目、程序集和根命名空间同名。首批为 Animusphere.Cufsm、Animusphere.Desktop、Animusphere.Cufsm.Tests。将来确需独立提取时使用 Animusphere.Core、Animusphere.Sections、Animusphere.Visualization3D。暂不新建这些项目。

| 目录 | 责任与允许依赖 |
|---|---|
| src/Animusphere.Cufsm | Engineering、Geometry、Section、Loading、Longitudinal、Elements、Assembly、Numerics、Analysis、Classification。仅依赖 .NET 与选定数值库，无文件或外部服务依赖。 |
| src/Animusphere.Desktop | Avalonia、MVVM、启动处依赖注入。负责项目编辑、绘图、批算调度、文件与 Excel。单向引用 Animusphere.Cufsm。 |
| tests/Animusphere.Cufsm.Tests | xUnit 直接引用 Animusphere.Cufsm，覆盖单元、契约、基准与回归。桌面文件往返及实机验收单列，确有需要再建桌面测试项目。 |
| reference、benchmarks、docs、.github | 只读上游、基准导出与数据、架构决策及方法文档、三平台 CI。均为普通目录。 |

桌面编辑模型 → 校验并冻结输入 → 单工况求解 → 结果和诊断 → 曲线、模态、保存与导出。核心按工况重入，无全局可变状态。第二个业务模块真正需要共享单位或材料时，再提取 Engineering。避免为将来的网络、数据库、插件和求解器预建空项目。

## 依赖方向

```text
Animusphere.Desktop ─────► Animusphere.Cufsm ◄───── Animusphere.Cufsm.Tests
  Editor                  Contracts / Engineering
  Batch                   Geometry / Section / Loading
  Results                 Longitudinal / Elements / Assembly
  Storage / Export        Numerics / Analysis / Reconstruction / Classification
```

单向依赖以程序集引用与架构测试强制。计算库可从 xUnit 或任意 .NET 宿主直接调用。Linux 无需启动桌面进程。桌面在组合根注入操作与文件服务，计算核心不引用 DI 容器。按真实功能组织命名空间，启用 Nullable Reference Types。采用 SOLID、KISS、YAGNI，不建插件注册总线或微服务。

## 可调整的架构决策

| 决策 | 默认方案与理由 | 重评条件 |
|---|---|---|
| ADR01 计算边界 | 三项目模块化单体。共享类型先留核心内，减少跨项目改动 | 第二个业务模块实际复用 |
| ADR02 数值 | 托管对称分解优先，QZ 独立诊断，禁止求逆 Kg | 内存、耗时、残差或漏根不达标 |
| ADR03 三维 | CPU 深度缓冲先验证，核心输出可复现采样 | 双平台性能或交互不达标时比较 GPU |
| ADR04 离线数据 | 版本化项目包优先，Excel 只作交换 | 批量查询、断点或索引需求出现后用 SQLite |
| ADR05 批算 | 默认并行度 1，用户调整，上限受内存和求解器线程限制 | P2 测到峰值后设平台建议值 |
| ADR06 基准 | 纯弯 +Mx = 1 kN·m，轴压 1 MPa，默认取前 10 个有效正根并补齐簇 | P2 收敛和全谱复核后冻结。官方例保留原参数 |
| ADR07 桌面 | 原生 Avalonia 控件及 MVVM，.NET 10 自包含发布 | 有具体导航或渲染瓶颈再引入库 |

调整需记录动机、兼容性、基准影响与回归证据。不能通过修改默认值放宽 0.1% 判据或扩大验证声明。

## 桌面与存储选择

选 Avalonia 复用 C#、MVVM 与依赖注入经验。WPF 原有界面和项目兼容均不进入首版。先用简单 ViewModel 和构造函数注入，复杂导航出现后再评估 Prism。曲线和截面共用核心重构结果，屏幕缩放、变形放大倍数不改变物理量。 首版只提供预设截面参数编辑。批算支持有界并行、进度与取消。三维先验证 CPU 投影和深度缓冲，性能不足再比较原生 GPU 路线。

建议以版本化项目包保存 JSON 输入、清单和二进制振型，原子写入并核查哈希。SQLite 适合批量查询和断点恢复，出现明确需求再引入。Excel 使用 Open XML SDK 生成 .xlsx，无需安装 Office。导出工况、单位、参考荷载、λ、临界量、分类状态、诊断和基准版本，完整振型保留在项目包。Excel 展示精度不能用作数值回归依据。 对 ST170，分类验证未通过时逐模态保存“未分类”和原因。界面、重开项目及 Excel 应一致，求解和验证状态各自保留。

## 综合软件后续路线建议

1. 支架设计阶段抽取真正共享的几何、材料、坐标与荷载数据。先固定支架参数化，再跟踪支架多转角。风、雪、地震荷载按国家和版本单独发布，先用给定荷载验证模型。

2. SAP2000 V26 放入独立 Windows 进程。先验本机建模、分析、单位与坐标映射、反力平衡、许可失败和实例清理。[V26.0 禁用原生远程 API](https://www.csiamerica.com/software/SAP2000/26/ReleaseNotesSAP2000v2600.pdf)，具体补丁版和 .NET 10 兼容性须实测。远程方案以 [CSI 合同许可](https://www.csiamerica.com/sites/default/files/pdf/CSI-Software-License-Agreement.pdf)及书面确认作前提，通过自建服务提交任务，由 Windows 主机调用本机 API。

3. 规范验算可与支架建模并行。先确定 AISI DSM 或 Eurocode 的适用版本、国家附录、材料和构件范围。只接收约定清楚且已验证的临界量，独立验证条文适用性、组合与计算书。无适格分类或临界量时拒绝自动代入。

4. 桩基竖向、水平及桩土相互作用从可核验的基础反力与土层模型接入。自主有限元先做小型独立基准，再与外部求解器比较。两条路线分别验收。

5. 有远程需求后用 ASP.NET Core 托管同一核心，版本化任务、鉴权、取消和结果校验，服务端优先 PostgreSQL。优化和 AI 仅调用已验证操作，保存输入与决策记录，由工程师审核设计结论。
