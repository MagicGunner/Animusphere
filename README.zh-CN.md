# Animusphere

**面向薄壁钢截面的开源有限条弹性屈曲分析软件**

[English](README.md) · 简体中文 · [下载 Windows x64 便携版](https://github.com/MagicGunner/Animusphere/releases/download/v1.0.1-win-x64/Animusphere-V1.0.1-Windows-x64.zip) · [V1.0.1 发布页](https://github.com/MagicGunner/Animusphere/releases/tag/v1.0.1-win-x64) · [MIT 许可](LICENSE)

同一根卷边 C 型钢，在不同半波长下会怎样失稳？在屈曲曲线上选一个点，就能同时查看对应的三维模态、临界内力和数值检查结果。桌面端采用 C# 和 Avalonia，有限条求解器在本机运行，无需安装 MATLAB。

![卷边 C 型钢三维模态、未变形轮廓与相对位移色标](docs/tasks/ALPHA-M/screenshots/01-len020-zh.png)

*图为 Alpha 阶段查看器读取的 CUFSM 冻结参考模态，半波长为 95.63 mm，颜色表示相对位移。V1.0.1 的界面有所变化。*

## 第一次计算

1. 下载 [Windows x64 便携包](https://github.com/MagicGunner/Animusphere/releases/download/v1.0.1-win-x64/Animusphere-V1.0.1-Windows-x64.zip)和 [SHA-256 校验文件](https://github.com/MagicGunner/Animusphere/releases/download/v1.0.1-win-x64/Animusphere-V1.0.1-Windows-x64.zip.sha256)。在下载目录运行下方命令，确认哈希一致后完整解压。
2. 确认系统已安装 Microsoft Visual C++ x64 Runtime，保留解压目录结构，双击 `Editor/Animusphere.Desktop.exe`。
3. 打开 `examples/卷边C型钢_纯压.animusphere`，点击工具栏的**计算**。切到曲线页，选择通过数值检查的点。
4. 读取临界轴力（N）和受压应力（MPa），再选一个较长的半波长，对比两处三维变形。另存工程并重新打开，检查结果是否恢复。修改输入后原结果会过期，需重新计算。
5. 用 `ST170` 的纯压、纯弯、等比例压弯三个示例对比同一截面在不同荷载路径下的表现。可导出 CSV、JSON 或图像。

```powershell
Get-FileHash .\Animusphere-V1.0.1-Windows-x64.zip -Algorithm SHA256
```

`35d2e984a9f5bef4157ca58c44bb56216e2714de8f2385bbb4950978b9e2ad1c`

若原生库加载失败，先检查运行库与解压目录。计算失败时可通过**视图 → 打开计算日志文件夹**查看本地记录。诊断包可能包含模型数据，请勿直接公开上传。更多操作见随包 `START.md` 和[Windows 使用手册](docs/V1-WINDOWS-USER.md)。

## 怎样读懂结果

有限条法（FSM）沿构件纵向将截面划分为条带，在各个半波长上求出荷载因子和对应的屈曲模态。选中曲线上的点，既能读出临界值，也能查看相应的变形形态。

![冻结参考数据的屈曲曲线](docs/tasks/ALPHA-UI/screenshots/03-curves-official-frozen-zh-light.png)

*图为 Alpha 阶段的冻结参考曲线。仅凭谷值出现的顺序无法判定模态类别。*

| 分析项目 | V1.0.1 已验证范围 |
| --- | --- |
| 半波长扫描 | 连通开口路径或单室闭环，两端简支，单纵向项，40～10000 mm，初始 2～60 点，名义矩阵阶数上限 240。 |
| 荷载 | 纯压、正 Mx 纯弯，以及已支持的等比例压弯和固定轴力增弯。默认钢材 E = 210000 MPa，ν = 0.30。 |
| 构件实长 | 仅开放经过验证的预设组合。半波长与构件实长须分开输入和解释。 |
| 模态分类 | 约束有限条法（cFSM）仅为部分等翼缘尖角卷边 C 截面及工况提供参与度。未分类模态仍可查看，暂不自动汇总局部、畸变和整体屈曲临界值。 |

**本版用于弹性屈曲研究。** 设计承载力与规范合格判定需另行验算。干净断网 Windows、macOS 和 Linux 客户机未进行本次发布验收。

## 与 CUFSM 的数值对照

[V1.0.1 对照报告](docs/reviews/v1.0.1/generality.md)记录了使用 MATLAB R2025b 和 CUFSM 独立重建截面中线及组装矩阵的过程。20 次运行涵盖 19 套不同输入，含一次重复，共 **384 个采样点、3840 个模态**。

| 参考解法 | 最大相对误差上界 |
| --- | ---: |
| 对称倒数问题 | 4.478 × 10⁻⁶ |
| 广义 QZ | 3.060 × 10⁻⁶ |

上述误差来自相同模型的比较。报告中另有一组 C 型钢网格从 132 阶加密到 184 阶，共同采样点的首根相对差最大约 0.118%。使用新截面时仍需单独检查网格收敛性。

一般边界条件与约束有限条法的理论及算例可参阅 [Li & Schafer (2010)](https://scholarsmine.mst.edu/isccss/20iccfss/20iccfss-session1/2/) 的 CCFSS 会议论文。

## 构建与参与

按 [global.json](global.json) 安装匹配的 .NET 10 SDK，在仓库根目录执行以下 [CI 命令](.github/workflows/ci.yml)，构建解决方案并运行核心与契约测试。需要包含原生依赖的桌面运行环境时，请使用发布包。

```powershell
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal
```

欢迎[反馈问题](https://github.com/MagicGunner/Animusphere/issues)。请提供版本、系统、复现步骤和自建简化算例。数值差异请附单位、网格、边界、荷载和独立对照来源。参与开发前请阅读仓库规则和当前任务。

原创部分采用 [MIT 许可](LICENSE)。感谢 Benjamin W. Schafer 与 CUFSM 贡献者提供参考实现。请保留 [CUFSM 原始许可](reference/licenses/CUFSM-MIT.txt)及适用的[第三方声明](THIRD_PARTY_NOTICES.md)。

## 项目文档

[版本变更](CHANGELOG.md) · [当前状态](docs/PROJECT_STATUS.md) · [当前任务](docs/NEXT_TASKS.md) · [协作指南](docs/handoff.md) · [V1.0 交付范围](docs/V1-DELIVERY.md) · [P3 准入决策](docs/adr/ADR-0010-p3.md)

- [仓库规则](AGENTS.md)
- [项目需求](docs/01-requirements.md)
- [总体架构与决策](docs/02-architecture.md)
- [CUFSM 源码与算法移植](docs/03-port.md)
- [三维模态重构与显示技术验证](docs/04-visualization.md)
- [工程数据模型与接口契约](docs/05-contracts.md)
- [MATLAB 对标与工程验收](docs/06-validation.md)
- [阶段交付、任务清单和依赖](docs/07-roadmap.md)
- [待核验事项、风险和许可证](docs/08-risks.md)
- [17 份独立任务书及首批可复制指令](docs/agents/README.md)
- [原始 CUFSM 许可证与版权](reference/licenses/CUFSM-MIT.txt)
