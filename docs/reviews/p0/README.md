# P0 独立集成复验

2026-12-05。审查基点见[项目状态](../../PROJECT_STATUS.md)。原分支报告保留历史证据，以本记录界定放行范围。

## A 和 C0

在 Windows 重跑 audit.py，438 个受控文件通过，其中 263 个只有换行差异。三份清单一致，参考仓库受控文件干净。MATLAB R2026b 26.2.0.3386108 使用绝对路径启动，license('test','MATLAB') 成功，小型 eig 探测输出约 2.3820、4.6180。未运行 CUFSM。探测进程先加 analysis 再加 helpers，which -all 实测 stresgen 和 cutwp_prop2 均为 helpers 优先。该结果仅限此路径序列。C0 的 genpath 不能用于固定原例基准。每次基准运行须重新核对实际解析。A-01 仍未解决。

## B 独立审查

原始 Windows Release 通过 27 项、零跳过。三个项目和直接引用符合任务书。核心只引用 Math.NET，公开类型不泄漏数值库、Avalonia 或 DI，桌面自检只构建容器、ViewModel 和 AppBuilder，不创建真实窗口。原测试涵盖项目图及反射、单位、材料、坐标、拓扑错误、荷载二选一、两种长度、自由度及批算等。默认参数、构造与映射测试不证明方程、数值稳定性或物理边界正确。

| 发现 | 集成处置 |
|---|---|
| 共享 m=1 数组、网格索引和项集可经强转修改 | 包装只读副本和字典。测试非法写入和稀疏项序，DOF 总数溢出提前拒绝 |
| 输入缺乏跨对象校验 | 限定单一材料 ID 与统一单位，节点应力按 ID 完整覆盖。拒绝 A-01 未解的主轴输入 |
| 采样可混用节点序及长度类型 | 拒绝零向量、错序节点、非 S-S 或多项半波长，校验枚举和存储顺序 |
| 调用方可将分类直接标为可验算 | v1 拒绝这种授权。保留未分类原因和独立验证状态 |
| 实验被根包管理覆盖 | 合并后复现 NU1008、NU1004。新增最近层 Directory.Packages.props 隔离，锁文件未改 |
| CI 仅查 shell 架构，SDK 可跨功能带 | 增加测试宿主架构断言，收窄 SDK 到稳定补丁。固定 actions v5 的提交与 macos-15，工作流只读，增加 V 锁定还原和测试 |

新增 8 项回归测试。未发现必须重建总体架构的冲突。正式消费前仍有具体责任边界。D 检查圆角内外半径、可行尺寸、闭环、交叉和连通性。E 检查材料适用范围、参考应力与回算。G 检查矩阵有限性、对称、尺度和正定性。K 必须检查模态所属工况、长度、项集、网格哈希、尺度与证据，拒绝不支持的节点约束。L 核查占比、混合模态和方法适用性。结构化输出记录不保证这些条件已通过。

## V 复验

已阅读[原报告](../../tasks/V/technical-report.md)、[入口](../../tasks/V/README.md)和[Mac 清单](../../tasks/V/macos-arm64-verification.md)。查看 7 张截图并核对尺寸、字节数和 SHA-256。模型显示、闭口前壁、切片、变形比例和动画相位可见。截图 05–07 为纯视口，无完整警示条，外发或导出时须附合成数据说明。七张均为模拟数据。

Windows x64，Build 26300，20 逻辑处理器，运行时 10.0.15。复测沿用原型和相同参数，保留[光栅化 CSV](win-x64-benchmark.csv)与[窗口测量摘要](win-x64-ui.json)。本次启动真实窗口执行自动化，未人工验证全部快捷键和指针动作。

| 场景 | 原交付 P95 毫秒 | 独立复验 P95 毫秒 |
|---|---:|---:|
| ST170 1080p 1 万面，含网格和叠加 | 2.995 | 3.228 |
| ST170 1080p 10 万面，含网格和叠加 | 9.477 | 8.448 |
| 窗口 2440×1662、2 倍 DPI、1 万面 | 5.535 | 4.440 |
| 同窗口 10 万面 | 13.976 | 10.964 |
| 100 次网格及场景切换 | 31.702 | 24.307 |

1 万面软件帧满足 33 ms 试验目标。Viewport3DControl.RequestRenderNow 在 InvalidateVisual 前停止计时，包含光栅与位图拷贝，不含合成器呈现、输入延迟或显示刷新。不能由倒数宣称实际 FPS。100 次后工作集比起点多 16.78 MB，句柄增加 6，活动位图 2。不能据短测证明无泄漏。

- CpuSoftwareRasterizer 的分带并行、Z/ID 缓冲、不透明近面裁剪与前壁选取有测试，复测拾取通过。固定线深度偏置可能穿透邻近面。BlendOver 仅为叠加线做混色，不支持一般半透明曲面的有序合成。远景线密度和锯齿仍需测试。
- 指针事件同步调用渲染，HalfRes 是手动开关。动画相位和请求管理器单测不能证明长时交互平稳。高 DPI 采用物理像素和位图步长，需补跨屏与 Retina 实测。显示端不得复用模拟位移代替 F/K 的原始采样。
- 主要维护成本是自有裁剪、深度、插值、unsafe 位图拷贝和跨版本适配。V 使用 Avalonia 11.3.23，正式桌面 12.2.1。实施时只复用经复验部分。见[三维决策](../../adr/ADR-0004-integration.md)。

## 依赖与分发

[NuGet 版本清单](nuget.tsv)从五个包锁及本机还原的 nuspec 汇总 74 个不同包版本。63 项 MIT、8 项 Apache-2.0，另有 2 项 ANGLE 文件许可和 1 项 xunit.abstractions URL 声明。两方案执行 dotnet list package --vulnerable --include-transitive，nuget.org 本次未报告已知漏洞。

封装包的 MIT 不覆盖所有内含资源。须单列 [Inter 字体 OFL 1.1](https://github.com/rsms/inter/blob/master/LICENSE.txt)、ANGLE 原生声明、Skia/HarfBuzz 及其第三方组件，确认 xunit.abstractions 对应版本文本并区分测试依赖。O 在分发前核对实际 RID 包及 NOTICE，不作商业分发放行。pyCUFSM 未作为依赖或数值真值，使用前另审提交与许可。

## 复验命令

在仓库根运行。输出写入忽略目录，避免覆盖原测量。

```powershell
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build
dotnet run --project src/Animusphere.Desktop -c Release --no-build -- --smoke-test
cd experiments/V
dotnet restore --locked-mode
dotnet test -c Release --no-restore
dotnet run --project src/Animusphere.Visualization3D.Prototype -c Release --no-build -- --benchmark --frames 40 --out artifacts/review
dotnet run --project src/Animusphere.Visualization3D.Prototype -c Release --no-build -- --ui-verify --out artifacts/review --screenshots artifacts/review/shots
```

Mac 专项脚本新增 OS、原生 RID 检查和锁定还原。Windows 仅核对脚本语法，Mac 真机交互与性能仍为 Blocked。
