using Avalonia.Controls;
using Avalonia.Input;

namespace Animusphere.Desktop.Editor.Views;

public partial class EditorWorkspaceView : UserControl
{
    public EditorWorkspaceView()
    {
        InitializeComponent();
        WireCanvasEvents();
    }

    public EditorWorkspaceView(DesktopEditorViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }

    private DesktopEditorViewModel? ViewModel => DataContext as DesktopEditorViewModel;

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
