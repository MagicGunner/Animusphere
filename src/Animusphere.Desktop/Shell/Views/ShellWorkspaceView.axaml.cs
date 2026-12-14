using Animusphere.Desktop.Batch;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Animusphere.Desktop.Shell.Views;

public partial class ShellWorkspaceView : UserControl
{
    private InternalBatchRunner? _batchRunner;
    private IInternalFsmLoadingPreviewService? _batchLoadingPreview;
    private ILocalizationService? _batchLocalization;
    private BatchWorkspaceWindow? _batchWindow;

    private readonly ProjectStorageOptions _storage = ProjectStorageOptions.CreateDefault();

    private async void OnOpenLog(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window window || DataContext is not ShellViewModel shell) return;
        string path = _storage.AnalysisLogDirectory;
        try
        {
            if (await window.Launcher.LaunchDirectoryInfoAsync(Directory.CreateDirectory(path))) return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The directory may be inaccessible or the OS may not provide a launcher.
        }
        await new Window
        {
            Title = shell.OpenLogText, SizeToContent = SizeToContent.WidthAndHeight,
            Content = new TextBox { Text = path, IsReadOnly = true, Margin = new(16) }
        }.ShowDialog(window);
    }

    private async void OnAbout(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell && TopLevel.GetTopLevel(this) is Window owner)
            await new AboutWindow { DataContext = shell }.ShowDialog(owner);
    }

    private async void OnRunProductAnalysis(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel shell)
            return;
        await shell.ShowEditorCommand.ExecuteAsync();
        var analysis = shell.Editor.InternalAnalysis;
        if (analysis.CanRunInternalAnalysis)
            await analysis.RunInternalAnalysisAsync();
    }

    private void OnControlledBatch(object? sender, RoutedEventArgs e)
    {
        if (_batchRunner is not { } runner || DataContext is not ShellViewModel shell ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        if (_batchWindow is { } existing)
        {
            if (existing.WindowState == WindowState.Minimized)
                existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }

        var window = new BatchWorkspaceWindow(shell.Workspace, runner, _batchLoadingPreview,
            _batchLocalization?.CurrentLanguage == AppLanguage.ZhCn);
        _batchWindow = window;
        window.Closed += (_, _) => _batchWindow = null;
        window.Show(owner);
    }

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

    public ShellWorkspaceView(ShellViewModel viewModel, InternalBatchRunner? batchRunner = null,
        IInternalFsmAnalysisService? internalService = null, ILocalizationService? localization = null,
        ProjectStorageOptions? storage = null)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (storage is not null) _storage = storage;
        DataContext = viewModel;
        _batchRunner = batchRunner;
        _batchLoadingPreview = internalService as IInternalFsmLoadingPreviewService;
        _batchLocalization = localization;
        ControlledBatchMenu.IsVisible = batchRunner is not null;
    }
}
