using Animusphere.Desktop.Controls;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace Animusphere.Desktop.Editor.Views;

public partial class EditorWorkspaceView : UserControl
{
    private ShellViewModel? _shell;

    public EditorWorkspaceView()
    {
        InitializeComponent();
        WireCanvasEvents();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
    }

    public EditorWorkspaceView(DesktopEditorViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
        viewModel.Labels.PropertyChanged += (_, _) => ApplyLocalizedChromeAndToolTips();
        ApplyLocalizedChromeAndToolTips();
    }

    private DesktopEditorViewModel? ViewModel => DataContext as DesktopEditorViewModel;

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        ShellWorkspaceView? shellView = this.FindLogicalAncestorOfType<ShellWorkspaceView>();
        if (shellView?.DataContext is ShellViewModel shell)
        {
            _shell = shell;
            _shell.UiPreferencesChanged += OnShellUiPreferencesChanged;
            ApplyLayoutFromShell();
        }

        ApplyLocalizedChromeAndToolTips();
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_shell is not null)
        {
            PersistColumnWidthsToShell();
            _shell.UiPreferencesChanged -= OnShellUiPreferencesChanged;
            _shell = null;
        }
    }

    private void OnShellUiPreferencesChanged(object? sender, EventArgs e)
    {
        ApplyLayoutFromShell();
    }

    private void ApplyLayoutFromShell()
    {
        if (_shell is null || EditorMainGrid.ColumnDefinitions.Count < 5)
        {
            return;
        }

        var layout = _shell.LayoutSettings;
        LeftPaneBorder.IsVisible = layout.IsEditorLeftPanelVisible;
        LeftSplitter.IsVisible = layout.IsEditorLeftPanelVisible;
        EditorMainGrid.ColumnDefinitions[0].Width = layout.IsEditorLeftPanelVisible
            ? new GridLength(layout.EditorLeftPanelWidth)
            : new GridLength(0);
        EditorMainGrid.ColumnDefinitions[1].Width = layout.IsEditorLeftPanelVisible
            ? new GridLength(3)
            : new GridLength(0);

        RightPaneBorder.IsVisible = layout.IsEditorRightPanelVisible;
        RightSplitter.IsVisible = layout.IsEditorRightPanelVisible;
        EditorMainGrid.ColumnDefinitions[4].Width = layout.IsEditorRightPanelVisible
            ? new GridLength(layout.EditorRightPanelWidth)
            : new GridLength(0);
        EditorMainGrid.ColumnDefinitions[3].Width = layout.IsEditorRightPanelVisible
            ? new GridLength(3)
            : new GridLength(0);
    }

    private void PersistColumnWidthsToShell()
    {
        if (_shell is null || EditorMainGrid.ColumnDefinitions.Count < 5)
        {
            return;
        }

        double leftW = LeftPaneBorder.IsVisible && LeftPaneBorder.Bounds.Width >= 220
            ? LeftPaneBorder.Bounds.Width
            : _shell.LayoutSettings.EditorLeftPanelWidth;
        double rightW = RightPaneBorder.IsVisible && RightPaneBorder.Bounds.Width >= 220
            ? RightPaneBorder.Bounds.Width
            : _shell.LayoutSettings.EditorRightPanelWidth;

        _shell.UpdateLayoutSettings(s => s with
        {
            EditorLeftPanelWidth = leftW,
            EditorRightPanelWidth = rightW
        });
    }

    private void OnToggleLeftPanel(object? sender, RoutedEventArgs e)
    {
        if (_shell is not null)
        {
            PersistColumnWidthsToShell();
            _shell.IsEditorLeftPanelVisible = !_shell.IsEditorLeftPanelVisible;
        }
        else
        {
            LeftPaneBorder.IsVisible = !LeftPaneBorder.IsVisible;
            LeftSplitter.IsVisible = LeftPaneBorder.IsVisible;
            EditorMainGrid.ColumnDefinitions[0].Width = LeftPaneBorder.IsVisible ? new GridLength(312) : new GridLength(0);
        }
    }

    private void OnToggleRightPanel(object? sender, RoutedEventArgs e)
    {
        if (_shell is not null)
        {
            PersistColumnWidthsToShell();
            _shell.IsEditorRightPanelVisible = !_shell.IsEditorRightPanelVisible;
        }
        else
        {
            RightPaneBorder.IsVisible = !RightPaneBorder.IsVisible;
            RightSplitter.IsVisible = RightPaneBorder.IsVisible;
            EditorMainGrid.ColumnDefinitions[4].Width = RightPaneBorder.IsVisible ? new GridLength(296) : new GridLength(0);
        }
    }

    private void ApplyLocalizedChromeAndToolTips()
    {
        bool isEn = ViewModel?.Labels.K1TabGeometry == "Section";
        ModeOpenSegBtn.Content = isEn ? "Open" : "开口";
        ModeClosedSegBtn.Content = isEn ? "Closed" : "闭口";
        ModeCustomSegBtn.Content = isEn ? "Custom" : "自定义";
        GeometryGroupExpander.Header = isEn ? "Section Geometry" : "截面尺寸";
        CornerGroupExpander.Header = isEn ? "Fillets & Orientation" : "圆角与姿态";
        MeshGroupExpander.Header = isEn ? "Mesh Discretization" : "网格划分";
        CustomOpsExpander.Header = isEn ? "Batch Edit" : "批量操作";
        MaterialGroupExpander.Header = isEn ? "Material" : "材料属性";
        PoissonShortLabel.Text = isEn ? "Poisson's ratio ν" : "泊松比 ν";
        ResetSteelBtn.Content = isEn ? "Reset Default Steel" : "重置为默认钢材";
        LoadingGroupExpander.Header = isEn ? "Load Case" : "荷载工况";
        LoadModeStructuredBtn.Content = isEn ? "Standard Cases" : "标准工况";
        LoadModeLegacyBtn.Content = isEn ? "Manual Input" : "手动输入";
        LoadPathFixedBtn.Content = isEn ? "Fixed Axial N₀" : "固定轴力 N₀";
        LoadPathPropBtn.Content = isEn ? "Proportional" : "同比例加载";
        AdvancedSolverExpander.Header = isEn ? "Precision & Notes" : "求解精度与说明";
        RightPropertiesTab.Header = isEn ? "Properties" : "属性";
        PropsHeadingText.Text = isEn ? "Section Properties" : "截面几何属性";
        PropAreaLabel.Text = isEn ? "Mesh Area A" : "网格面积 A";
        OctagonAreaExpander.Header = isEn ? "Analytic Area & Deviation" : "解析面积与网格偏差";
        PropAnalyticAreaLabel.Text = isEn ? "Analytic Area" : "解析面积";
        PropMeshAreaDetailLabel.Text = isEn ? "Mesh Area" : "网格面积";
        PropAreaDeviationLabel.Text = isEn ? "Deviation" : "离散偏差";
        PropCentroidLabel.Text = isEn ? "Centroid (x, z)" : "形心 (x, z)";
        PropIxxLabel.Text = isEn ? "Inertia Ixx" : "惯性矩 Ixx";
        PropIzzLabel.Text = isEn ? "Inertia Izz" : "惯性矩 Izz";
        PropBoxLabel.Text = isEn ? "Midline Box" : "中线包络";
        PropStressLabel.Text = isEn ? "Ref. Stress σ" : "参考应力 σ";
        TechDetailsExpander.Header = isEn ? "Technical Details" : "技术与拓扑详情";

        RichToolTipBuilder.Apply(ToggleLeftPanelBtn,
            isEn ? "Toggle Properties Panel" : "折叠 / 展开属性面板",
            description: isEn ? "Maximize 2D drawing space by hiding the left inspector." : "隐藏或显示左侧参数属性面板以扩大绘图视野。");
        RichToolTipBuilder.Apply(ToggleRightPanelBtn,
            isEn ? "Toggle Nodes & Properties Panel" : "折叠 / 展开右侧面板",
            description: isEn ? "Hide or show the right node, strip, and properties panel." : "隐藏或显示右侧节点、单元与属性面板。");
        RichToolTipBuilder.Apply(CanvasSelectBtn,
            isEn ? "Select / Drag" : "选择与拖动", "Esc",
            isEn ? "Click nodes or strips to inspect; drag to pan with right button." : "点选节点或单元进行高亮查看；右键拖动可平移视图。");
        RichToolTipBuilder.Apply(CanvasAddNodeBtn,
            isEn ? "Add Node" : "绘制节点",
            description: isEn ? "Click on the canvas to place a new section node." : "在绘图区点击放置新的截面节点。");
        RichToolTipBuilder.Apply(CanvasAddStripBtn,
            isEn ? "Add Plate Strip" : "连接板件",
            description: isEn ? "Click two nodes sequentially to connect a thin-walled strip." : "依次点击两个节点创建薄壁板件单元。");
        RichToolTipBuilder.Apply(CanvasDeleteBtn,
            isEn ? "Delete Entity" : "删除图元", "Delete",
            isEn ? "Click a node or strip in custom mode to remove it." : "在自定义模式下点击要删除的节点或板件。");
        RichToolTipBuilder.Apply(CanvasMeshEditBtn,
            isEn ? "Interactive Mesh Editing" : "网格分段编辑",
            description: isEn ? "Left-click a plate to add subdivisions; right-click to reduce." : "左键点击板件增加分段，右键减少分段。");
        RichToolTipBuilder.Apply(CanvasMeshUndoBtn, isEn ? "Undo Mesh Edit" : "撤销网格编辑", "Ctrl+Z");
        RichToolTipBuilder.Apply(CanvasMeshRedoBtn, isEn ? "Redo Mesh Edit" : "重做网格编辑", "Ctrl+Y");
        RichToolTipBuilder.Apply(CanvasMeshRestoreBtn, isEn ? "Restore Default Mesh" : "恢复默认网格");
        RichToolTipBuilder.Apply(CanvasFitBtn,
            isEn ? "Fit View" : "适应窗口", "F",
            isEn ? "Scale and center the full section in the viewport." : "将全部截面自动缩放并居中显示在绘图区。");

        RichToolTipBuilder.Apply(LayerGridBtn, isEn ? "Coordinate Grid" : "坐标网格",
            description: isEn ? "Show or hide background CAD grid and axes." : "显示或隐藏背景坐标网格及原点轴线。");
        RichToolTipBuilder.Apply(LayerNodesBtn, isEn ? "Node IDs" : "节点编号",
            description: isEn ? "Show or hide collision-free node labels." : "显示或隐藏节点编号标注（自动防重叠）。");
        RichToolTipBuilder.Apply(LayerStripsBtn, isEn ? "Strip IDs" : "单元编号",
            description: isEn ? "Show or hide plate strip ID labels." : "显示或隐藏板件单元编号标注。");
        RichToolTipBuilder.Apply(LayerThickBtn, isEn ? "Wall Thickness" : "板厚轮廓",
            description: isEn ? "Show or hide scaled wall thickness ribbons." : "显示或隐藏按比例绘制的截面壁厚轮廓。");
        RichToolTipBuilder.Apply(LayerDimsBtn, isEn ? "Centroid & Dimensions" : "形心与外包络尺寸",
            description: isEn ? "Show or hide section centroid marker and Δx / Δz dimensions." : "显示或隐藏截面形心与 Δx / Δz 外尺寸标注。");
        RichToolTipBuilder.Apply(LayerRestraintsBtn, isEn ? "Boundary Restraints" : "节点约束",
            description: isEn ? "Show or hide nodal DOF restraint markers." : "显示或隐藏节点自由度约束标识。");
        RichToolTipBuilder.Apply(LayerStressBtn, isEn ? "Reference Stress Preview" : "应力分布预览",
            description: isEn ? "Overlay nodal longitudinal stress from the active load case." : "在截面上叠加显示当前工况的纵向参考应力分布。");
    }

    private void WireCanvasEvents()
    {
        if (this.FindControl<SectionCanvasControl>("SectionCanvas") is not { } canvas)
        {
            return;
        }

        canvas.NodeSelected += id => ViewModel?.HandleCanvasNodeSelected(id);
        canvas.StripSelected += id => ViewModel?.HandleCanvasStripSelected(id);
        canvas.MeshStripHovered += id => ViewModel?.UpdateMeshHover(id);
        canvas.MeshSubdivisionRequested += (id, delta) => ViewModel?.AdjustMeshSubdivision(id, delta);
        canvas.CustomNodeRequested += (x, z) => ViewModel?.HandleCanvasCustomNodeRequested(x, z);
        canvas.CustomNodeMoved += (id, x, z) => ViewModel?.HandleCanvasCustomNodeMoved(id, x, z);
        canvas.CustomStripRequested += (u, v) => ViewModel?.HandleCanvasCustomStripRequested(u, v);
        canvas.CustomNodeDeleteRequested += id => ViewModel?.HandleCanvasCustomNodeDeleteRequested(id);
        canvas.CustomStripDeleteRequested += id => ViewModel?.HandleCanvasCustomStripDeleteRequested(id);
        canvas.TelemetryUpdated += (x, z, zoom) => ViewModel?.UpdateCanvasTelemetry(x, z, zoom);
    }

    private void OnPresetNodeRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: SectionNodeDisplayItem item })
        {
            ViewModel?.HandleCanvasNodeSelected(item.NodeId);
            ViewModel?.HandleCanvasStripSelected(null);
        }
    }

    private void OnPresetStripRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: SectionStripDisplayItem item })
        {
            ViewModel?.HandleCanvasNodeSelected(null);
            ViewModel?.HandleCanvasStripSelected(item.StripId);
        }
    }

    private void OnCustomNodeRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: EditableSectionNodeViewModel item })
        {
            ViewModel?.HandleCanvasNodeSelected(item.NodeId);
            ViewModel?.HandleCanvasStripSelected(null);
        }
    }

    private void OnCustomStripRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: EditableSectionStripViewModel item })
        {
            ViewModel?.HandleCanvasNodeSelected(null);
            ViewModel?.HandleCanvasStripSelected(item.StripId);
        }
    }

    private void OnK2PointRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: K2PointSummaryItem { IsSelectable: true } item })
        {
            _ = ViewModel?.InternalAnalysis.TrySelectPointFromCurrentRun(item.OriginalLengthIndex, item.GoverningModeNumber);
        }
    }
}
