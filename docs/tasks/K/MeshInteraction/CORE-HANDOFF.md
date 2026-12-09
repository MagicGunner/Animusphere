# K2-MESH-INTERACTION · Core 交付

分支 `codex/k2-mesh-interaction`，工作树 `D:/00-Code/Animusphere-Worktrees/k2-mesh-interaction/Animusphere`。起始工作树干净，基点 `cf9f84fc9bf65ad625ca267ef739b098adc1fed3`。产品与检查宿主提交 `5ee488aad83e89a77221a9d6c347dcdc5ea5b66b`，补齐测试命名空间后，在干净的 `026298589cdeae62b2fe68cc5b689de5f5e824bd` 完成全部复验。

## API 与兼容性

- `Contracts/GeometryContracts.cs` 在原预设类型增加可选 init 属性 `RegionSubdivisions`，复制为 Ordinal 只读映射。UI 可以用 `preset with { RegionSubdivisions = overrides }` 构造候选。缺项回落至项目自己的全局参数，空映射按 null 处理。草稿写出时可以省略等于当前默认值的合法项。
- `Geometry/PresetSectionMeshGenerator.cs` 在各模板现有直段和四分之一圆弧调用处采用有效分段数。分别校验每个直段长度和圆弧弦长，错误诊断携带区域 ID。四类预设逐区加密的回归比较了接口节点 ID 的连续性、闭合端、其他区域的全套条带端点坐标与分段数，以及显式默认值和空覆盖的网格哈希。[任务测试](../../../../tests/Animusphere.Cufsm.Tests/K2Core/MeshInteractionTests.cs)
- 只读重开先前发布的 4 mm、1/2 网格工程，恢复当前结果并从原草稿重新冻结。包 SHA-256 为 `a209e0d4e3af13cdca47c1c6f7f3b958c3ad4e366782873cf1f01de624506e00`。输入哈希 `f5bc3c3e5bd730fd6a4b65d4157a4e87f622b61eb5a5dfda90856da0b846e5e9`、网格哈希 `eba5eba5c4a9ae7dc6e9db7b609903624f079a8e0e04ba989b6bbb222c95ec11` 与旧包逐一相等。[旧工程复验](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/core-cf9f84f-verified-r2/legacy/legacy.json)
- `Geometry/SectionMeshBuilder.cs` 暴露 `CountDegreesOfFreedom(mesh, longitudinalTerms)`，复用装配的 DOF 和节点约束映射。ST170 单项 5/10 网格为 60 节点、240 总 DOF、240 约化阶。顶板从 5 增至 6 后为 61、244、244。检查宿主读取冻结 `G3BudgetV1.MaxOrder` 为 240。带约束的两节点双项例为 16 总 DOF、12 约化阶。UI 接手后可在提交候选前比较增量与上限，并保留历史超限工程的减密操作。[边界见证](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/core-cf9f84f-verified-r2/actual/budget.json)

## 同模型独立 CUFSM 对照

ST170×170 外 R40，t=2/4/6 mm。E=210000 MPa、ν=0.3，S–S、m=1，正 Mx，峰值压应力 1 MPa。每圆角 2 段，底、左、右各 1 段，仅顶板 2 段。每档 13 节点、13 条带、52 阶。半波长为 `40 × 250^(i/16) mm`，i=0…16。参考端从几何尺寸独立构造节点、应力和条带，在锁定 CUFSM `ab449cef8d05bb489df591d2e5b4e74571a793f5` 的隔离归档副本调用原函数装配，再以对称倒数谱提取参考根和向量。实际端采用本次 Core 网格、ST170 单项装配和冻结 G3-R。每点检查前 10 个正根和边界簇完整性。[参考脚本](mesh_reference.m) · [实算宿主](MeshInteractionCheck.cs) · [审计脚本](mesh_audit.m)

| 厚度 | 通过点 / 比较模态 | 最大相对根差 | 最大独立左 / 右残差（向上取整） |
|---|---:|---:|---:|
| 2 mm | 17 / 170 | 9.026e−10 | 1.124e−14 / 1.124e−14 |
| 4 mm | 17 / 170 | 7.228e−10 | 1.600e−14 / 1.600e−14 |
| 6 mm | 17 / 170 | 6.294e−10 | 3.264e−14 / 3.264e−14 |

最小孤立 MAC 为 0.999999999999999，最大证书及逐根综合残差为 1.103e−12（向上取整）。51 点的比较前缀均为孤立根，多维簇主角无适用样本。最大相对矩阵差 K 为 4.724e−16、G 为 3.609e−16（向上取整）。单点最长 303 ms，每档扫描最长 1.238 s，Job commit 峰值 170405888 B、工作集 66662400 B、LAPACK 工作区 46912 B。[逐点与资源](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/core-cf9f84f-verified-r2/final/points.csv) · [逐根](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/core-cf9f84f-verified-r2/final/roots.csv) · [左右残差及三档实际网格身份](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/core-cf9f84f-verified-r2/final/residuals.csv)

## 复验记录与 P3 签收边界

Windows x64 10.0.26300，SDK 10.0.116，MATLAB R2025b 25.2.0.2998904，Git 2.52.0.windows.1，PowerShell 7.6.9。冻结 DLL SHA-256 为 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`。复验命令如下，输出目录须为新目录。

```powershell
./docs/tasks/K/MeshInteraction/Verify-MeshInteraction.ps1 -OutputDirectory D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/p3-replay
```

锁定还原、Release 构建、全量测试（404/404，零跳过）、检查宿主构建、旧包重开、实际求解、MATLAB 参考生成及逐点审计均退出 0。早期一次复建因任务测试缺少命名空间退出 1，修正提交及该次日志已保留。最终目录中 reference 保存独立原输入、矩阵及模态，actual 保存实际输入、原矩阵、向量、认证和资源。642 个文件已按清单重新读取并校验，清单 SHA-256 为 `ec043c8a656c3217c67a0e788a452aa1aa30f1acf6f790dc36b03935a2d6e199`。[复验入口](Verify-MeshInteraction.ps1) · [宿主项目扩展](Check.targets) · [完整标准输出](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/core-cf9f84f-verified-r2-stdout.log) · [文件清单](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/core-cf9f84f-verified-r2/files.csv)

P3 待签收范围仅含上述三档厚度、顶板加密、正 Mx 与 17 个离散样点。生产计算入口继续执行原签署域。0.5% 收敛目标和既有失败记录继续适用。UI、变网格草稿重开、编辑拒绝的撤销栈与结果状态、变网格产品重算及 Windows ZIP 为后续阶段验收项。
