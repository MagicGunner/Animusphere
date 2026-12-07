using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Animusphere.Desktop.Shell.Views;

public partial class ShellWorkspaceView : UserControl
{
    private static readonly FilePickerFileType ProjectFile = new("Animusphere")
    {
        Patterns = ["*.animusphere"]
    };

    private async void OnFileAction(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel vm || sender is not Control item ||
            TopLevel.GetTopLevel(this) is not { } window) return;
        var files = window.StorageProvider;
        switch (item.Tag)
        {
            case "Recent":
                var recent = await vm.Workspace.StoragePort.GetRecentProjectsAsync();
                var entries = recent.Value?.Select(v => {
                    var entry = new MenuItem { Header = v.FilePath };
                    entry.Click += async (_, _) => await vm.FileOpenCommand.ExecuteAsync(v.FilePath);
                    return entry;
                }).ToList() ?? [];
                if (entries.Count == 0) entries.Add(new MenuItem { Header = "—", IsEnabled = false });
                var menu = new ContextMenu { ItemsSource = entries };
                menu.Open(this);
                break;
            case "Open":
                var open = await files.OpenFilePickerAsync(new() { FileTypeFilter = [ProjectFile] });
                if (open.FirstOrDefault()?.TryGetLocalPath() is { } source)
                    await vm.FileOpenCommand.ExecuteAsync(source);
                break;
            case "Import":
                var folders = await files.OpenFolderPickerAsync(new());
                if (folders.FirstOrDefault()?.TryGetLocalPath() is { } directory)
                    await vm.ReferenceImportCommand.ExecuteAsync(directory);
                break;
            case "Save" when vm.Workspace.CurrentSnapshot.ProjectFilePath is not null:
                await vm.FileSaveCommand.ExecuteAsync();
                break;
            default:
                var save = await files.SaveFilePickerAsync(new() { FileTypeChoices = [ProjectFile],
                    DefaultExtension = "animusphere", ShowOverwritePrompt = true });
                if (save?.TryGetLocalPath() is { } target)
                    await vm.FileSaveAsCommand.ExecuteAsync(target);
                break;
        }
    }

    public ShellWorkspaceView()
    {
        InitializeComponent();
    }

    public ShellWorkspaceView(ShellViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }
}
