# K2-MESH-INTERACTION · 内部计算准入与 UI 交接

接线基点 `832e35b323b7263aa764f2d3c223542c2b6328a2`，P3 签收 `8ad15eba96fdfa7ce679516deaa6a2b179452bdf`。本文件随接线源码同一提交交付，UI 从该提交接手。数学对照沿用 P3 对 51 点、510 个模态的签收。[P3 签收范围](D:/00-Code/Animusphere-Worktrees/Animusphere-integration-p3/docs/reviews/k2-mesh-interaction/CORE-ACCEPTANCE.md)

## UI 调用接口

1. 用 `PresetSectionParameters.RegionSubdivisions` 表示逐板参数，并通过 `SectionMeshBuilder.BuildMesh` 生成候选。几何有效性由该结果决定。预览与编辑使用真实候选网格，保存使用本工程草稿与生成网格。对增加操作，用 `CountDegreesOfFreedom` 与冻结的 `G3BudgetV1.MaxOrder` 检查阶数。[Core 接口及边界证据](CORE-HANDOFF.md)
2. 成功修改后，沿用现有 Workspace 草稿改变、旧结果失效、清除选点及重新冻结流程。在冻结的实际输入上调用 `IInternalFsmAnalysisService.EvaluateAdmission(input)`。当返回 `K2.NotSupported` 时，向用户显示计算诊断 `Reason`，合法网格仍可编辑、预览和保存。仅 `IsAllowed` 的输入进入 `RunSingleAnalysisAsync(input)`，发布时使用对应的冻结输入与操作标识。
3. ST170×170 外 R40、t=2/4/6 mm 的标准预设支持原直段 1 / 圆角 2 网格，以及仅 `flat-top=2`、其余直板各 1、每圆角 2 弦的网格。工况为默认钢、S–S、m=1、归一化正 Mx 纯弯、默认精度。半波长使用 `40 × 250^(i/16) mm`（i=0…16），沿用既有样点精度及至少两点的严格递增子集。求解服务按同一截面 ID 重建批准网格，逐项核对模板版本、网格哈希、节点、条带，再校验载荷归一化和冻结输入指纹。[Core 域判定](../../../../src/Animusphere.Cufsm/Analysis/St170VerificationDomain.cs) · [桌面服务](../../../../src/Animusphere.Desktop/Bootstrap/InternalFsmAnalysisService.cs)

## Windows x64 接线回归

锁定 SDK 10.0.116；还原、Release 构建、测试及独立检查宿主均退出 0。回归 404/404、零跳过。接线宿主经桌面依赖注入解析内部和生产服务，调用冻结 G3-R DLL（SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50`）。每组实算 40、10000 mm 两点，每点返回 10 个认证模态，并核对实际向量长度及运行清单绑定的两种哈希。

| t（mm） | 网格 | 约化阶数 | 40 mm 半波长首根 |
|---:|---|---:|---:|
| 4 | 原 1/2 | 48 | 2841.065329 |
| 2 | 仅顶板加密 | 52 | 717.935312 |
| 4 | 仅顶板加密 | 52 | 2675.613234 |
| 6 | 仅顶板加密 | 52 | 5675.729668 |

12 个负例覆盖同为 52 阶的底板加密及单圆角加密、复制网格哈希、沿用旧输入哈希、域外长度、4.1 mm 厚度、负 Mx、固定轴力、非归一化弯矩、非默认精度、非默认材料、244 阶超限。每例均核对准入诊断和实际运行返回的空结果。四组可实算输入在普通生产服务均返回锁定诊断。交互编辑、新草稿的跨进程保存与重开、窗口选点失效及 ZIP 由 UI 阶段验收。[服务级检查源码](MeshAdmissionCheck.cs) · [运行清单与拒绝诊断](D:/00-Code/Animusphere-Evidence/K2-MESH-INTERACTION/admission-832e35b-delivery/actual/admission.json)

复跑时依次执行 `dotnet restore Animusphere.slnx --locked-mode`、`dotnet build Animusphere.slnx -c Release --no-restore`、`dotnet test Animusphere.slnx -c Release --no-build`。再以 [Check.targets](Check.targets) 的绝对路径作为 `CustomAfterMicrosoftCommonTargets` 构建 Release 桌面宿主，输出到独立目录。在其 `native/win-x64` 放置原冻结 DLL 与对应清单，设置 `DOTNET_ROOT` 为锁定 SDK 目录，然后调用 `Animusphere.Desktop.exe <新证据目录> --admission`。此入口仅运行接线回归。[检查入口](MeshInteractionCheck.cs)
