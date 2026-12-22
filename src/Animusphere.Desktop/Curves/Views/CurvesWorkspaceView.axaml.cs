using System.Text;
using Animusphere.Desktop.Controls;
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
        DataContextChanged += (_, _) =>
        {
            PlotControl.ViewModel = ViewModel;
            if (ViewModel is { } vm)
            {
                vm.Changed += (_, _) => ApplyLocalizedChromeAndToolTips();
                ApplyLocalizedChromeAndToolTips();
            }
        };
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

    public Task TriggerExportCsvPickerAsync() => ExportWithPickerAsync(ExportKind.Csv);
    public Task TriggerExportPngPickerAsync() => ExportWithPickerAsync(ExportKind.Png);

    private void OnToggleInspector(object? sender, RoutedEventArgs e)
    {
        bool next = !CurvesRightPane.IsVisible;
        CurvesRightPane.IsVisible = next;
        CurvesSplitter.IsVisible = next;
        CurvesMainGrid.ColumnDefinitions[2].Width = next ? new GridLength(300) : new GridLength(0);
        CurvesMainGrid.ColumnDefinitions[1].Width = next ? new GridLength(3) : new GridLength(0);
    }

    private void ApplyLocalizedChromeAndToolTips()
    {
        bool isEn = ViewModel?.Labels.ResetView == "Reset View";
        SelectedResultHeading.Text = isEn ? "Selected Point Critical Result" : "选中点临界结果";
        LabelHalfWave.Text = isEn ? "Half-wave a" : "半波长 a";
        LabelModeOrder.Text = isEn ? "Mode" : "模态阶次";
        LabelLoadFactor.Text = isEn ? "Load factor λ" : "荷载因子 λ";
        LabelNcr.Text = isEn ? "Critical Ncr" : "临界轴力 Ncr";
        LabelMcrX.Text = isEn ? "Critical Mcr,x" : "临界弯矩 Mcr,x";
        LabelMcrZ.Text = isEn ? "Critical Mcr,z" : "临界弯矩 Mcr,z";
        LabelStress.Text = isEn ? "Critical σcr" : "临界压应力 σcr";
        DetailsExpander.Header = isEn ? "Calculation Details & Notes" : "计算详情与人工标注";

        RichToolTipBuilder.Apply(ResetViewButton, isEn ? "Fit Curve View" : "适应曲线窗口", "F",
            isEn ? "Reset zoom and pan to display the full buckling curve." : "重置缩放与平移以完整显示全部曲线。");
        RichToolTipBuilder.Apply(FullSignatureButton, isEn ? "Full Range" : "返回全范围");
        RichToolTipBuilder.Apply(ZoomValleyButton, isEn ? "Zoom to Valley" : "放大至所选谷值",
            description: isEn ? "Focus plot around the selected local minimum." : "将曲线视野聚焦到当前选中的极小值区域。");
        RichToolTipBuilder.Apply(RefineValleyButton, isEn ? "Refine Selected Valley" : "加密所选谷值",
            description: isEn ? "Run additional adaptive points around the selected valley." : "在当前谷值区间执行自适应加密采样。");
        RichToolTipBuilder.Apply(ClearSelectionButton, isEn ? "Clear Selection" : "清除选点");
        RichToolTipBuilder.Apply(LogXToggle, isEn ? "Logarithmic X Axis" : "横轴对数坐标");
        RichToolTipBuilder.Apply(LogYToggle, isEn ? "Logarithmic Y Axis" : "纵轴对数坐标");
        RichToolTipBuilder.Apply(MarkersToggle, isEn ? "Show Data Points" : "显示采样数据点");
        RichToolTipBuilder.Apply(MinimaToggle, isEn ? "Show Local Minima" : "显示极小值标记");
        RichToolTipBuilder.Apply(SigOnlyToggle, isEn ? "Lowest Positive Root Only (λ₁)" : "仅显示最低有效正根 (λ₁)");
        RichToolTipBuilder.Apply(ExportCsvButton, isEn ? "Export CSV" : "导出 CSV 数据");
        RichToolTipBuilder.Apply(ExportJsonButton, isEn ? "Export JSON" : "导出 JSON 数据");
        RichToolTipBuilder.Apply(ExportPngButton, isEn ? "Export Curve PNG" : "导出高清曲线图片");
        RichToolTipBuilder.Apply(ToggleInspectorBtn, isEn ? "Toggle Results Panel" : "折叠 / 展开右侧结果面板");
    }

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
        if (ViewModel is not { } vm) return false;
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
        if (ViewModel is not { } vm) return;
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
        if (path is null) return;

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
