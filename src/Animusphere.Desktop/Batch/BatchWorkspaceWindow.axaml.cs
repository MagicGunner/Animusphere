using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Export;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Animusphere.Desktop.Batch;

internal partial class BatchWorkspaceWindow : Window
{
    private readonly IActiveProjectWorkspace _workspace;
    private readonly InternalBatchRunner _runner;
    private readonly BatchMemberQueue _queue;
    private readonly bool _chinese;
    private CancellationTokenSource? _running;
    private bool _exporting;
    private InternalBatchRun? _result;

    internal BatchWorkspaceWindow(IActiveProjectWorkspace workspace, InternalBatchRunner runner,
        IInternalFsmLoadingPreviewService? loadingPreview, bool chinese)
    {
        _workspace = workspace;
        _runner = runner;
        _queue = new BatchMemberQueue(loadingPreview);
        _chinese = chinese;

        InitializeComponent();
        Title = Local("内部受控批算", "Controlled Batch Analysis");
        Instructions.Text = Local(
            "构件实长批算。可在主窗口编辑预设、加载和端部，然后添加当前预设的参数范围。已加入的输入会各自冻结。此窗口仅用于内部验证。",
            "Run batches of physical members. Configure the preset, loading and end condition in the main editor, then add its parameter range. Each queued input is frozen for internal verification.");
        StartLabel.Text = Local("起点（mm）", "Start (mm)");
        EndLabel.Text = Local("终点（mm）", "End (mm)");
        CountLabel.Text = Local("等距点数", "Samples");
        ThicknessLabel.Text = Local("板厚 t", "Thickness t");
        LengthLabel.Text = Local("构件实长 L", "Physical member length L");
        CaptureButton.Content = Local("添加当前预设", "Add Current Preset");
        SampleButton.Content = Local("添加验证示例", "Add Verification Example");
        RemoveButton.Content = Local("移除选中范围", "Remove Selected Range");
        ResultsHeading.Text = Local("最近一次批算结果（选中查看详情）", "Last Run Results (select for details)");
        RunButton.Content = Local("运行批算", "Run Batch");
        CancelButton.Content = Local("取消运行", "Cancel Run");
        CsvButton.Content = Local("导出 CSV", "Export CSV");
        ExcelButton.Content = Local("导出 Excel", "Export Excel");
        foreach (var (box, label) in new[]
        {
            (ThicknessStart, Local("板厚起点 mm", "Thickness start mm")),
            (ThicknessEnd, Local("板厚终点 mm", "Thickness end mm")),
            (ThicknessCount, Local("板厚点数", "Thickness samples")),
            (LengthStart, Local("实长起点 mm", "Member length start mm")),
            (LengthEnd, Local("实长终点 mm", "Member length end mm")),
            (LengthCount, Local("实长点数", "Member length samples"))
        })
        {
            AutomationProperties.SetName(box, label);
        }

        // Empty end fields are legal for a single sample and mean the start value.
        ThicknessStart.PlaceholderText = LengthStart.PlaceholderText = Local("取当前值", "Use current value");
        ThicknessEnd.PlaceholderText = LengthEnd.PlaceholderText = Local("单点可留空", "Optional for one sample");
        Closing += OnWindowClosing;
        RefreshQueue();
    }

    private void OnCapture(object? sender, RoutedEventArgs e)
    {
        if (!TryCounts(out int thicknessCount, out int lengthCount))
            return;

        var editor = _workspace.Editor;
        if (_workspace.IsReadOnlyReference || editor.IsCustomSectionMode ||
            editor.AnalysisMode.SelectedAnalysisType != AnalysisType.GeneralBoundaryMember)
        {
            StatusText.Text = Local("请在可编辑工程中选择预设截面和构件实长分析。",
                "Select a preset section and physical member analysis in an editable project.");
            return;
        }

        string? thicknessStart = StartValue(ThicknessStart.Text, thicknessCount,
            editor.Section.ThicknessText, editor.Section.LengthUnit);
        string? lengthStart = StartValue(LengthStart.Text, lengthCount,
            editor.AnalysisMode.MemberLengthText, editor.AnalysisMode.MemberLengthUnit);
        if (!TryRange(thicknessStart, ThicknessEnd.Text, thicknessCount, ThicknessLabel.Text!, out var thickness) ||
            !TryRange(lengthStart, LengthEnd.Text, lengthCount, LengthLabel.Text!, out var length))
            return;

        Add(() => _queue.Add(EditorDraftSnapshot.Capture(editor), thickness, length));
    }

    private void OnSample(object? sender, RoutedEventArgs e)
    {
        if (_workspace.IsReadOnlyReference)
        {
            StatusText.Text = Local("请先打开可编辑工程。", "Open an editable project first.");
            return;
        }
        if (CanAdd(3, 3))
            Add(_queue.AddVerificationExample);
    }

    private void Add(Action add)
    {
        try
        {
            add();
            RefreshQueue();
            StatusText.Text = Local("已将冻结输入加入队列。", "Frozen inputs added to the queue.");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException)
        {
            StatusText.Text = Local("当前范围无法加入队列。", "This range could not be queued.") + " " + ex.Message;
        }
    }

    private bool TryCounts(out int thickness, out int lengths)
    {
        thickness = lengths = 0;
        if (!long.TryParse(ThicknessCount.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long t) ||
            !long.TryParse(LengthCount.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l) ||
            t < 1 || l < 1)
        {
            StatusText.Text = Local("点数必须为正整数，每批最多 24 项。", "Enter positive whole sample counts. A batch holds up to 24 cases.");
            return false;
        }
        if (!CanAdd(t, l))
            return false;

        thickness = (int)t;
        lengths = (int)l;
        return true;
    }

    private bool CanAdd(long thickness, long lengths)
    {
        int remaining = BatchMemberQueue.MaximumCases - _queue.Count;
        if (thickness <= remaining / lengths)
            return true;

        StatusText.Text = Local(
            $"资源上限为 {BatchMemberQueue.MaximumCases} 项，以限制冻结输入与模态结果的内存占用。请求 {thickness} × {lengths} 项，队列剩余 {remaining} 项。请减少点数或移除范围。",
            $"Limit: {BatchMemberQueue.MaximumCases} cases to bound memory for frozen inputs and modal results. Requested {thickness} × {lengths}, with {remaining} slots available. Reduce sample counts or remove a range.");
        return false;
    }

    private static string? StartValue(string? entered, int count, string fromEditor, LengthDisplayUnit unit)
    {
        if (count != 1 || !string.IsNullOrWhiteSpace(entered))
            return entered;
        return EditorInputParsing.TryParsePositiveDouble(fromEditor, "Current editor value", "", out double current, out _)
            ? BatchMemberQueue.Number(EditorUnitConverter.ToCanonicalLengthMm(current, unit))
            : null;
    }

    private bool TryRange(string? first, string? last, int count, string field, out BatchRange range)
    {
        range = default;
        if (count == 1 && string.IsNullOrWhiteSpace(last))
            last = first;

        if (!EditorInputParsing.TryParsePositiveDouble(first, field, "mm", out double start, out _) ||
            !EditorInputParsing.TryParsePositiveDouble(last, field, "mm", out double end, out _) ||
            (count == 1 ? start != end : start >= end))
        {
            StatusText.Text = $"{field} · " + Local("请输入正数。单点的起点和终点应相同，多点的终点应大于起点。",
                "Enter positive values. Use equal endpoints for one sample and an increasing range for multiple samples.");
            return false;
        }

        range = new BatchRange(start, end, count);
        return true;
    }

    private void OnQueueSelection(object? sender, SelectionChangedEventArgs e) =>
        RemoveButton.IsEnabled = QueueList.SelectedIndex >= 0;

    private void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedIndex >= 0)
        {
            _queue.Remove(QueueList.SelectedIndex);
            RefreshQueue();
            StatusText.Text = Local("已移除选中范围。", "Selected range removed.");
        }
    }

    private void RefreshQueue()
    {
        QueueList.ItemsSource = _queue.Groups.Select(group => group.Label).ToArray();
        QueueSummary.Text = Local($"冻结批项 {_queue.Count} / {BatchMemberQueue.MaximumCases}",
            $"Frozen cases {_queue.Count} / {BatchMemberQueue.MaximumCases}");
        RefreshActions();
    }

    private void RefreshActions()
    {
        bool idle = _running is null && !_exporting;
        QueueControls.IsEnabled = idle;
        RemoveButton.IsEnabled = idle && QueueList.SelectedIndex >= 0;
        RunButton.IsEnabled = idle && _queue.Count > 0;
        CancelButton.IsEnabled = _running is { IsCancellationRequested: false };
        CsvButton.IsEnabled = ExcelButton.IsEnabled = idle && _result is not null;
    }

    private async void OnRun(object? sender, RoutedEventArgs e)
    {
        if (_running is not null || _queue.Count == 0 || _exporting)
            return;
        if (_workspace.IsReadOnlyReference || _workspace.Editor.InternalAnalysis.IsRunning)
        {
            StatusText.Text = Local("请在可编辑工程中等待当前单算结束。", "Use an editable project and wait for any single run to finish.");
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _running = cancellation;
        var owner = Owner as Window;
        bool ownerEnabled = owner?.IsEnabled == true;
        if (ownerEnabled) owner!.IsEnabled = false;
        _result = null;
        ResultList.ItemsSource = null;
        Progress.Value = 0;
        RefreshActions();
        try
        {
            var progress = new Progress<BatchProgressReport>(value =>
            {
                if (ReferenceEquals(_running, cancellation) && !cancellation.IsCancellationRequested)
                    ShowProgress(value);
            });
            _result = await _runner.RunAsync(_queue.FreezeRequest(), progress, cancellation.Token);
            ResultList.ItemsSource = _result.Cases.Select(ResultLine).ToArray();
            if (_result.Cases.Count > 0) ResultList.SelectedIndex = 0;
            var summary = _result.Summary;
            ShowProgress(new BatchProgressReport(_result.Cases.Count, summary.CompletedCount, summary.FailedCount,
                summary.CancelledCount, null, AnalysisStage.Batch));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            StatusText.Text = Local("批算执行失败。", "The batch could not run.") + " " + ex.Message;
        }
        finally
        {
            if (ownerEnabled) owner!.IsEnabled = true;
            _running = null;
            RefreshActions();
        }
    }

    private void ShowProgress(BatchProgressReport value)
    {
        int terminal = value.CompletedCases + value.FailedCases + value.CancelledCases;
        Progress.Value = (double)terminal / value.TotalCases;
        StatusText.Text = Local(
            $"完成 {value.CompletedCases} / 失败 {value.FailedCases} / 取消 {value.CancelledCases} / 共 {value.TotalCases} 项",
            $"Completed {value.CompletedCases} / failed {value.FailedCases} / cancelled {value.CancelledCases} / total {value.TotalCases}")
            + (value.CurrentCaseId is { } id ? $"   ·   {id}   ·   {value.CurrentStage}" : string.Empty);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => CancelBatch();

    private void CancelBatch()
    {
        _running?.Cancel();
        RefreshActions();
        StatusText.Text = Local("正在取消。已完成的批项会保留。", "Cancelling. Completed cases will be kept.");
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_running is not null)
        {
            e.Cancel = true;
            CancelBatch();
        }
        else if (_exporting)
        {
            e.Cancel = true;
        }
    }

    private void OnResultSelection(object? sender, SelectionChangedEventArgs e)
    {
        if (_result is null || ResultList.SelectedIndex < 0)
        {
            DetailsScroll.IsVisible = false;
            return;
        }

        var item = _result.Cases[ResultList.SelectedIndex];
        var result = item.Response?.Result;
        var loading = result?.ReferenceStress;
        var pointDiagnostics = result?.Points.SelectMany(point => point.Diagnostics) ?? [];
        var lines = new List<string> { $"SHA-256  {item.Input.InputHash}" };
        if (loading is not null)
        {
            lines.Add(Local("实际参考加载", "Actual reference loading") + $" · N = {BatchMemberQueue.Number(loading.ReferenceAxialForceN)} N · " +
                $"Mx = {BatchMemberQueue.Number(loading.ReferenceMomentXMxNmm)} N·mm · Mz = {BatchMemberQueue.Number(loading.ReferenceMomentZMzNmm)} N·mm");
        }
        if (result?.FixedStress is { } fixedStress)
            lines.Add($"N₀ = {BatchMemberQueue.Number(fixedStress.ReferenceAxialForceN)} N");
        if (result is not null)
            lines.Add($"{result.Manifest.SolverBackendName} · {result.Manifest.EvidenceId}");
        lines.AddRange(item.Diagnostics.Concat(pointDiagnostics).Select(d => $"{d.Code} · {d.Reason}"));
        ResultDetails.Text = string.Join(Environment.NewLine, lines);
        DetailsScroll.IsVisible = true;
    }

    private string ResultLine(BatchCaseOutcome item)
    {
        string outcome = item.Status switch
        {
            ExecutionStatus.Completed => Local("完成", "Completed"),
            ExecutionStatus.Cancelled => Local("取消", "Cancelled"),
            _ => Local("失败", "Failed")
        };
        var point = item.Status == ExecutionStatus.Completed ? item.Response?.Result?.Points.FirstOrDefault() : null;
        string detail = point is null ? item.Diagnostics.FirstOrDefault()?.Code ?? string.Empty : point.BucklingStatus.ToString()!;
        if (point is { BucklingStatus: FsmBucklingPointStatus.CertifiedModes } &&
            point.Modes.MinBy(mode => mode.LoadFactorLambda) is { } lowest)
        {
            detail += $" · λ = {lowest.LoadFactorLambda.ToString("G8", CultureInfo.InvariantCulture)}";
            if (lowest.Classification.Status == ModeClassificationStatus.Unclassified)
                detail += " · " + Local("未分类", "Unclassified");
        }

        var member = item.Input.MemberAnalysis!;
        return $"{outcome}   ·   {item.Input.CaseId} mm   ·   {member.EndCondition}   ·   {detail}";
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        if (_result is not { } result || sender is not Button { Tag: string extension } || _exporting)
            return;

        _exporting = true;
        RefreshActions();
        try
        {
            var type = new FilePickerFileType(extension == ".xlsx" ? "Excel" : "CSV") { Patterns = ["*" + extension] };
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = "Animusphere-batch",
                DefaultExtension = extension[1..],
                FileTypeChoices = [type],
                ShowOverwritePrompt = true
            });
            if (file?.TryGetLocalPath() is not { } path)
                return;

            await BatchResultExporter.ExportAsync(result, path, overwriteExisting: true);
            StatusText.Text = Local("已导出", "Exported") + $" · {path}";
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or StoragePackageException or InvalidOperationException)
        {
            StatusText.Text = Local("导出失败。", "Export failed.") + " " + ex.Message;
        }
        finally
        {
            _exporting = false;
            RefreshActions();
        }
    }

    private string Local(string zh, string en) => _chinese ? zh : en;
}
