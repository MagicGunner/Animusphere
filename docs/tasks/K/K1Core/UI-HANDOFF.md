# K1 桌面接线

## 核心契约 v1

- 四个现有模板继续通过 `SectionDefinition.FromPreset(...)` 和 `SectionMeshBuilder.BuildMesh(...)` 生成网格。模板尺寸和圆角基准沿用既有契约。
- 自定义直板使用 `CustomPlateLayout`。接点使用 `SectionNode`，坐标为 x、z，单位 mm。板件使用 `SectionPlate`，包含有向起点、终点、正厚度 mm、材料 ID、细分数。相接的板件引用相同的接点 ID。闭口接缝复用同一个接点，支路可接入开链、单闭环或多室布局。
- UI 将文本解析成规范单位，再调用 `SectionDefinition.FromCustomPlates(id, name, layout)`，将同一个 definition 交给 `SectionMeshBuilder.BuildMesh`。预览读取节点、条带和 `ExternalNodeIdToIndex`。调用 `CustomPlateMesher.GetPlateRegionId(plateId)` 可定位原板件的全部子条带。
- 原接点保留 ID 和 U/V/W/R 状态。原板件的第一条带复用板件 ID，生成节点与追加条带各自按从 1 开始的可用 ID 编号。接点和板件按其 ID 排序，板件方向保留。细分节点默认全自由。改变布局或细分后，应按新网格 ID 刷新预览和节点应力表。
- `OperationResult<SectionMesh>` 成功时可含警告。错误或取消没有网格。用 `Diagnostic.Code`、`Severity` 和 `EntityId` 关联校验消息。无显式拓扑时传 `Unknown`。几何验证包含孤立接点、缺失引用、重复边、闭合声明不符、连接断开和没有共享接点的相交。允许最多 2048 条自定义条带，细分数为正整数。

## 材料、边界和工程

板件网格保留每块板的材料引用和厚度。K1 桌面沿用 `MaterialDefinition.CreateIsotropic` 与当前单材料工程输入，将当前有效 UI 材料的 ID 用于各板，校验所有引用后再冻结。涉及不同材料 ID 的布局可用于几何验证。工程冻结入口按现有 `AnalysisInput` 拒绝未匹配的材料引用。端部用现有 `EndConditionKind` 和 `MemberAnalysisSpecification`，S-C 仍是 y=0 简支、y=L 固支。签名曲线规格记录半波长，构件规格记录物理长度。

预览使用生成的 `SectionMesh`，工程编辑草稿应保留板件与接点原始文本。与核心集成约定由 `PresetSectionEditorViewModel` 实现 `Workspace.ICustomPlateDraftEditor`，提供 `CaptureCustomPlateDraft()` 和 `RestoreCustomPlateDraft(CustomPlateDraft? draft)`。草稿字段为 `IsSelected`、`JointRowsText`、`PlateRowsText` 及 `DeclaredTopology`，长度单位复用现有截面单位字段。工程包将自定义草稿保存到 1.1.0 格式，旧预设草稿继续用 1.0.0。草稿文本格式由 UI 持有，工作区逐字保存。编辑事件沿用 Section.InputChanged，确保工作区标脏并清除过期选择。传入空草稿时清空已有自定义字段并使用预设模式。重新加载时按草稿生成网格，复用现有冻结输入、输入摘要和结果失效机制。

## 示例

```csharp
SectionNode[] joints = [new(10, 0, 0), new(20, 30, 0), new(30, 15, 20)];
SectionPlate[] plates =
[
    new(100, 10, 20, 2.0, "steel-default", 3),
    new(200, 20, 30, 2.0, "steel-default", 2),
    new(300, 30, 10, 2.0, "steel-default", 2)
];
var layout = new CustomPlateLayout(joints, plates, SectionTopologyKind.ClosedSingleLoop);
var definition = SectionDefinition.FromCustomPlates("triangle", "Triangular tube", layout);
var result = SectionMeshBuilder.BuildMesh(definition);
```

该截面网格有 7 个节点和 7 条带。增加一条从现有接点引出的自由翼缘，可用 `Branched` 声明。相邻室共用同一块板，额外一室以其余板件闭合。
