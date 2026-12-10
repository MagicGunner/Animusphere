# K2-GENERAL-CORE · P3 交接

交付结论为 Windows x64 受控普通 FSM 半波长试算。参数化输入、独立同网格数值对照和逐域收敛证据已交接。公开计算入口和工程适用范围由 P3/B 签署。

| 项目 | 交付记录 |
|---|---|
| 工作树与分支 | `D:/00-Code/Animusphere-Worktrees/k2-general-core/Animusphere`，`codex/k2-general-core` |
| 签发基点 | `1fcd79a150965a7ee67041722de771d22aff074b` |
| 首批准入及独立验证链 | `0a4a2476ea4c3b6c4ccdb8c6b781cb9a80c470a5` |
| 最终受测源码 | `ba355f9cc74647f75b3e6060efc98ba919db2b02` |
| 参考与后端 | CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 隔离归档。G3-R `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`，DLL SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50` |
| 受控审查包 | 16,913,604 字节，SHA-256 `c0ebb2e855b86a6b9daa61662e537ea97c8f933f0023937938584a3fa5526a71`。本机 .NET 10 x64 框架依赖包。[下载审查包](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/General-Core-win-x64.zip) |

## 已实测范围

- 开口覆盖卷边 C、Z、几字形、自定义等价 C；单室闭环覆盖 ST170、非 ST170 圆角方管、尖角与圆角矩形管、自定义等价 ST170。逐条连接验证，无截面名称或尺寸清单匹配。独立样本包含外包 110.7 × 73.3 mm、顶板额外两段的矩形管；逐板厚度从 1.13 mm 按 0.073 mm 增至 1.422 mm 的自定义 Z 型；每角单弦；244 与 256 阶预算拒绝。
- 默认钢、自由节点、S–S、m=1、40～10000 mm、正 Mx。纯压、纯弯、压弯、拉弯六条路径分别在相同网格上重建物理量。签署条件及冻结输入绑定见[方法与集成接口](METHOD.md)。分类域沿用既有签署。
- 受控 EXE 按 59 行输入执行。53 个认证点发布 533 根，最大同网格相对差 1.04324×10⁻⁶（0.000104324%，位于 C 型 10000 mm 点），门槛为 0.1%。归一化残差最大 3.241×10⁻¹³，孤立 MAC 最小 0.999999999999477，完整簇最大主角 8.559×10⁻¹² rad。依次检查 K、增量 Kg、预载 Kg，与参考矩阵相对差最大为 5.527×10⁻¹⁵、6.751×10⁻¹⁶、7.644×10⁻¹⁶。[逐点结果](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/final/points.csv) · [逐根结果](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/final/roots.csv)
- 57 个实际求解点中另有 4 个保留诊断。Z 型同比例拉弯有 8 个正根，请求 10 根；全拉应力工况正根为 0；C 型预载临界区间含倍率 1，初态不定；240 阶矩形管纯弯触发 120 s 求解限时。这些点发布的模态均为 0。244 和 256 阶在组装前拒绝。实测最大 Worker Job 提交 310,853,632 字节。另在实际内部服务触发整批超时与中途取消，两者均返回空结果。[取消和超时](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/examples/interruptions.json)
- 八份 .animusphere 工程由实际工作区保存并在新 EXE 进程重开。核对冻结输入哈希、逐节点坐标、逐条连接与厚度、正 Mx 和 4 个半波长。工程包含输入草稿和冻结输入；逐根结果在独立报告。解压后的审查包另行复算不等厚 Z、不对称网格矩形管和自定义 ST170，3/3 点和 30/30 根与原包内宿主运行一致。[工程及摘要](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/projects.csv)

## 收敛与限制

对六种代表几何的六条加载路径各做 33 点参考扫描，使用固定物理载荷。下表按两次连续加密、有限细网格参考及共同位移场统计。开闭口自定义兼容对照复用同物理几何。同网格算法对标与网格收敛分别记录。

| 几何 | 定长网格通过／检查 | 内部谷扫长通过／检查 |
|---|---:|---:|
| C | 29/30 | 11/12 |
| Z | 21/25 | 6/7 |
| 几字形 | 26/27 | 8/9 |
| 圆角矩形管 | 25/25 | 6/7 |
| 圆角方管 | 24/25 | 5/7 |
| ST170 | 18/25 | 7/7 |

1,188 个参考初扫点、196 轮局部复扫均有记录。总计 143/157 个网格检查点、43/49 个内部谷达到本批门槛。例如 ST170 纯压在 104.02 mm 处，240 阶候选网格相对本批细网格偏差 1.0013%。五个长波固定压弯初扫点缺可用最低根，分别为 C 与几字形的 10000 mm 和 Z 的 7081.56、8415.20、10000 mm。端点最低值仅登记为搜索边界。工程签署须逐点结合载荷、截面网格和扫长证据；本批不支持全域网格收敛结论。[定长网格](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/mesh.csv) · [逐谷复扫](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/scan.csv) · [初始扫描](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/initial-scan.csv)

原 ST170 参数对照、历史失败及 P3 四点定点收敛继续按原签署使用。实际构件长度、多纵向项、其他边界和新增分类由各自专项负责。公共服务接线、正式生产及干净机验证待 P3/B；本任务的普通 FSM 域函数位于 Core，Windows 宿主通过现有组装与冻结认证通道实算。[原四点验收](../../../reviews/k2-st170-mesh-convergence/ACCEPTANCE.md)

## 复跑与变更

平台为 Windows x64 build 26300，PowerShell 7.6.9、.NET SDK 10.0.116、MATLAB R2025b、Python 3.11.2、Git 2.52.0.windows.1。按 [Replay.ps1](Replay.ps1) 执行锁定还原、Release 构建及测试、受控 EXE、独立参考及收敛。最终还原、构建、测试、建宿主、工程创建与重开、MATLAB 及汇总均退出 0。Release 414/414，跳过 0，构建 0 警告、0 错误。[测试记录](D:/00-Code/Animusphere-Evidence/K2-GENERAL-CORE/ba355f9-final/tests/release.trx)

保留首批 run1 参考脚本节点数/条带数顺序错误及 Z 正根不足触发的失败；修正后复核原数据。run2 首次汇总在读取临界预载诊断及 240 阶超时处失败，后续直接复核冻结区间和独立谱，超时单列。原矩阵、实测输出及失败记录均保留在各自目录。最终重放使用新的证据目录。

| 修改位置 | 文件 |
|---|---|
| Core Analysis | `GeneralSectionDomain.cs` |
| 同名回归 | `tests/Animusphere.Cufsm.Tests/K2Core/GeneralSectionDomainTests.cs` |
| 本任务目录 | `Check.cs`、`Check.targets`、`Examples.cs`、`samples.csv`、`Replay.ps1`、`general_reference.m`、`general_audit.m`、`convergence.m`、`summary.py`、`verify_examples.py`、`pack_trial.py`、`METHOD.md`、本交接 |

P3/B 可在内部服务接入 `GeneralSectionDomain.Check`，保留当前节点预算、完整输入指纹、部署认证与结果管理。正式签署依据本次冻结证据和 P3 独立复核。本地提交与运行均在指定工作树，无共享、组装或冻结 G3-R 文件变更。
