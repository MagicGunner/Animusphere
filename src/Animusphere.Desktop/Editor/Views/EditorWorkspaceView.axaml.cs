using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Views;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;

namespace Animusphere.Desktop.Editor.Views;

public partial class EditorWorkspaceView : UserControl
{
    private static readonly FilePickerFileType ProjectFileType = new("Animusphere Project")
    {
        Patterns = ["*.animusphere"]
    };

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

    private async void OnNavigateShellView(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Tag: string target })
        {
            return;
        }

        ShellWorkspaceView? shellView = this.FindLogicalAncestorOfType<ShellWorkspaceView>();
        if (shellView?.DataContext is not ShellViewModel shellVm)
        {
            return;
        }

        switch (target)
        {
            case "Curves":
                await shellVm.ShowCurvesCommand.ExecuteAsync();
                break;
            case "Mode3D":
                await shellVm.ShowMode3DCommand.ExecuteAsync();
                break;
        }
    }

    private async void OnProjectQuickAction(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Tag: string action })
        {
            return;
        }

        ShellWorkspaceView? shellView = this.FindLogicalAncestorOfType<ShellWorkspaceView>();
        if (shellView?.DataContext is not ShellViewModel shellVm)
        {
            return;
        }

        if (string.Equals(action, "New", StringComparison.Ordinal))
        {
            await shellVm.FileNewCommand.ExecuteAsync();
            return;
        }

        if (TopLevel.GetTopLevel(this) is not { StorageProvider: { } storage })
        {
            return;
        }

        switch (action)
        {
            case "Open":
            {
                IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    AllowMultiple = false,
                    FileTypeFilter = [ProjectFileType]
                });
                if (files.FirstOrDefault()?.TryGetLocalPath() is { } sourcePath)
                {
                    await shellVm.FileOpenCommand.ExecuteAsync(sourcePath);
                }

                break;
            }

            case "Save" when shellVm.Workspace.CurrentSnapshot.ProjectFilePath is not null:
                await shellVm.FileSaveCommand.ExecuteAsync();
                break;

            case "Save":
            case "SaveAs":
            {
                IStorageFile? saved = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    FileTypeChoices = [ProjectFileType],
                    DefaultExtension = "animusphere",
                    ShowOverwritePrompt = true
                });
                if (saved?.TryGetLocalPath() is { } targetPath)
                {
                    await shellVm.FileSaveAsCommand.ExecuteAsync(targetPath);
                }

                break;
            }
        }
    }
}
