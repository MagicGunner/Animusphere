using System.Text;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Views;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;

namespace Animusphere.Desktop.Curves.Views;

public partial class CurvesWorkspaceView : UserControl
{
    public CurvesWorkspaceView()
    {
        InitializeComponent();
        ResetViewButton.Click += (_, _) => ViewModel?.ResetView();
        FullSignatureButton.Click += (_, _) => ViewModel?.ResetView();
        ZoomValleyButton.Click += (_, _) => ViewModel?.ZoomValley();
        RefineValleyButton.Click += async (_, _) =>
        {
            if (ViewModel is { } model)
                await model.RefineValleyAsync();
        };
        ClearSelectionButton.Click += (_, _) => ViewModel?.ClearSelection();
        CancelInternalRunButton.Click += (_, _) => ViewModel?.CancelInternalRun();
        OpenMode3DButton.Click += async (_, _) => await NavigateToMode3DAsync();
        SaveCfsmManualAnnotationButton.Click += async (_, _) =>
        {
            if (ViewModel is { } model)
            {
                await model.CfsmEvidence.SaveManualAnnotationAsync();
            }
        };
        ExportCsvButton.Click += async (_, _) => await ExportWithPickerAsync(ExportKind.Csv);
        ExportJsonButton.Click += async (_, _) => await ExportWithPickerAsync(ExportKind.Json);
        ExportPngButton.Click += async (_, _) => await ExportWithPickerAsync(ExportKind.Png);
        DataContextChanged += (_, _) => PlotControl.ViewModel = ViewModel;
    }

    public CurvesWorkspaceView(CurveWorkspaceViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }

    private enum ExportKind
    {
        Csv,
        Json,
        Png
    }

    public CurveWorkspaceViewModel? ViewModel => DataContext as CurveWorkspaceViewModel;

    public Plot.CurvePlotControl Plot => PlotControl;

    /// <summary>Writes the current dataset as CSV (UTF-8, no BOM). Returns false when nothing valid can be exported.</summary>
    public bool ExportCsvTo(string path) => ExportText(path, ViewModel is { CanExportWithSelectionEvidence: true } model ? model.BuildCsv() : null);

    public bool ExportJsonTo(string path) => ExportText(path, ViewModel is { CanExportWithSelectionEvidence: true } model ? model.BuildJson() : null);

    public bool ExportPngTo(string path)
    {
        if (ViewModel is not { IsReady: true } vm)
        {
            ViewModel?.ReportExportUnavailable();
            return false;
        }

        try
        {
            PlotControl.SavePng(path);
            vm.ReportExport(true, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            vm.ReportExport(false, ex.Message);
            return false;
        }
    }

    private bool ExportText(string path, string? content)
    {
        if (ViewModel is not { } vm)
        {
            return false;
        }

        if (content is null)
        {
            vm.ReportExportUnavailable();
            return false;
        }

        try
        {
            File.WriteAllText(path, content, new UTF8Encoding(false));
            vm.ReportExport(true, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            vm.ReportExport(false, ex.Message);
            return false;
        }
    }

    private async Task ExportWithPickerAsync(ExportKind kind)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        if (kind == ExportKind.Png ? !vm.IsReady : !vm.CanExportWithSelectionEvidence)
        {
            vm.ReportExportUnavailable();
            return;
        }

        IStorageProvider? storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            vm.ReportExport(false, "storage provider unavailable");
            return;
        }

        (string titleKey, string extension, string mime) = kind switch
        {
            ExportKind.Csv => (CurveKeys.ExportCsvTitle, "csv", "text/csv"),
            ExportKind.Json => (CurveKeys.ExportJsonTitle, "json", "application/json"),
            _ => (CurveKeys.ExportPngTitle, "png", "image/png")
        };

        string dataset = vm.Dataset?.Identity.DatasetId ?? "curve";
        string safeName = string.Concat(dataset.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
        IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = vm.Labels.Text(titleKey),
            SuggestedFileName = $"curve_{safeName}.{extension}",
            DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = [$"*.{extension}"], MimeTypes = [mime] }]
        });

        string? path = file?.TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        _ = kind switch
        {
            ExportKind.Csv => ExportCsvTo(path),
            ExportKind.Json => ExportJsonTo(path),
            _ => ExportPngTo(path)
        };
    }

    private void OnEigenpairOptionPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: CurveEigenpairOption option })
        {
            _ = ViewModel?.TrySelectByOriginalIndices(option.OriginalLengthIndex, option.OriginalModeNumber);
        }
    }

    private void OnLongWavelengthMinimumPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: CurveLongWavelengthMinimumItem { IsSelectable: true } item })
        {
            _ = ViewModel?.TrySelectByOriginalIndices(item.OriginalLengthIndex, item.OriginalModeNumber);
        }
    }

    private void OnLongWavelengthModeTargetClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CurveLongWavelengthModeTarget { IsSelectable: true } target })
        {
            _ = ViewModel?.TrySelectByOriginalIndices(target.OriginalLengthIndex, target.OriginalModeNumber);
        }
    }

    private void OnCfsmClusterMemberClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: CurveCfsmClusterMemberTarget { IsSelectable: true } member })
        {
            _ = ViewModel?.CfsmEvidence.TrySelectClusterMember(member.OriginalLengthIndex, member.OriginalModeNumber);
        }
    }

    private async Task NavigateToMode3DAsync()
    {
        ShellWorkspaceView? shellView = this.FindLogicalAncestorOfType<ShellWorkspaceView>();
        if (shellView?.DataContext is ShellViewModel shellVm)
        {
            await shellVm.ShowMode3DCommand.ExecuteAsync();
        }
    }
}
