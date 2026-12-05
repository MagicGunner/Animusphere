using Animusphere.BucklingCurve.Prototype.Model;
using Animusphere.BucklingCurve.Prototype.Plot;
using Animusphere.BucklingCurve.Prototype.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Animusphere.BucklingCurve.Prototype;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        Plot.ModeLink = _vm;
    }

    public BucklingCurveControl PlotControl => Plot;

    public MainViewModel ViewModel => _vm;

    private void OnResetView(object? sender, RoutedEventArgs e) => Plot.ResetView();

    private async void OnExportCsv(object? sender, RoutedEventArgs e)
        => await ExportTextAsync("csv", "text/csv", CurveDataExporter.ToCsv(_vm.SelectedDataset));

    private async void OnExportJson(object? sender, RoutedEventArgs e)
        => await ExportTextAsync("json", "application/json", CurveDataExporter.ToJson(_vm.SelectedDataset));

    private async void OnExportPng(object? sender, RoutedEventArgs e)
    {
        var file = await PickAsync("png", "image/png");
        if (file?.TryGetLocalPath() is not { } path)
            return;
        var size = Plot.SavePng(path);
        ExportStatus.Text = $"Saved {path} ({size.Width}x{size.Height} px)";
    }

    private async Task ExportTextAsync(string ext, string mime, string content)
    {
        var file = await PickAsync(ext, mime);
        if (file?.TryGetLocalPath() is not { } path)
            return;
        await File.WriteAllTextAsync(path, content);
        ExportStatus.Text = $"Saved {path}";
    }

    private Task<IStorageFile?> PickAsync(string ext, string mime)
        => StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = $"{_vm.SelectedDataset.Id}.{ext}",
            DefaultExtension = ext,
            FileTypeChoices = [new FilePickerFileType(ext.ToUpperInvariant()) { Patterns = [$"*.{ext}"], MimeTypes = [mime] }]
        });
}
