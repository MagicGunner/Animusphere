using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Curves.Views;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Editor.Views;
using Animusphere.Desktop.Modes;
using Animusphere.Desktop.Modes.Views;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Shell.Views;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

/// <summary>
/// Full behavioral regression harness for V1.1-UI-RC3-FIX covering:
/// - P1-1: Delete & Undo/Redo scoped strictly to Section Editor + valid selection + target focus (Menu/Toolbar/Keyboard unified)
/// - P1-2: Analysis Failure, Rejection, Cancellation, Prior-Result-Kept, Stale, and Successful Retry status feedback
/// - P2-1: Octagonal tube analytical area, mesh area, and deviation (zh-CN + en, Nr subdivision responsiveness)
/// - P2-2: 3D PNG export (no-scene failure, unwritable directory failure, valid export path) + UI preference save failure notice
/// - P2-3: Cross-process toolbar/layout recovery, Customize Dialog Save vs Cancel, narrow overflow command execution,
///         zh-CN/en layout truncation assertions, and Curve mode list diagnostic cleanup.
/// </summary>
internal static class UiRedesignBehaviorCheck
{
    private sealed class AutoDiscardDirtyPrompt : IDirtyProjectPrompt
    {
        public Task<DirtyProjectDecision> ConfirmAsync(DirtyProjectPromptRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(DirtyProjectDecision.Discard);
    }

    private sealed class SwitchableFaultFsmService(InternalFsmAnalysisService inner)
        : IInternalFsmAnalysisService, IInternalFsmLoadingPreviewService
    {
        public Func<AnalysisInput, AnalysisAdmissionDecision>? AdmissionOverride { get; set; }
        public Func<AnalysisInput, IProgress<AnalysisProgressReport>?, CancellationToken, Task<AnalysisExecutionResponse>>? RunOverride { get; set; }

        public OperationResult<FsmLoadingPreview> PrepareLoading(SectionMesh mesh, FsmLoadingRequest req)
            => inner.PrepareLoading(mesh, req);

        public AnalysisAdmissionDecision EvaluateAdmission(AnalysisInput input)
            => AdmissionOverride is not null ? AdmissionOverride(input) : inner.EvaluateAdmission(input);

        public Task<AnalysisExecutionResponse> RunSingleAnalysisAsync(
            AnalysisInput input,
            IProgress<AnalysisProgressReport>? progress = null,
            CancellationToken cancellationToken = default)
            => RunOverride is not null
                ? RunOverride(input, progress, cancellationToken)
                : inner.RunSingleAnalysisAsync(input, progress, cancellationToken);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Behavioral Regression Failed: " + message);
    }

    public static int RunP1BaselineProbe(string outputDir, string examplesDir)
    {
        try
        {
            Program.BuildAvaloniaApp().SetupWithoutStarting();
            Task<int> work = RunP1BaselineProbeAsync(Path.GetFullPath(outputDir), Path.GetFullPath(examplesDir));
            var frame = new DispatcherFrame();
            _ = work.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
            return work.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory(outputDir);
            File.WriteAllText(Path.Combine(outputDir, "p1-probe-exception.txt"), ex.ToString());
            return 2;
        }
    }

    public static int RunFullBehaviorSuite(string outputDir, string examplesDir)
    {
        try
        {
            Program.BuildAvaloniaApp().SetupWithoutStarting();
            string? examples = string.Equals(examplesDir, "builtin", StringComparison.OrdinalIgnoreCase)
                ? null : Path.GetFullPath(examplesDir);
            Task work = RunFullBehaviorSuiteAsync(Path.GetFullPath(outputDir), examples);
            var frame = new DispatcherFrame();
            _ = work.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
            work.GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory(outputDir);
            File.WriteAllText(Path.Combine(outputDir, "behavior-failure.txt"), ex.ToString());
            return 1;
        }
    }

    public static int RunToolbarChildProcessVerify(string prefsPath, string outputJsonPath)
    {
        try
        {
            Program.BuildAvaloniaApp().SetupWithoutStarting();
            Task work = RunToolbarChildProcessVerifyAsync(Path.GetFullPath(prefsPath), Path.GetFullPath(outputJsonPath));
            var frame = new DispatcherFrame();
            _ = work.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
            work.GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputJsonPath)!);
            File.WriteAllText(outputJsonPath + ".error.txt", ex.ToString());
            return 1;
        }
    }

    private static async Task<int> RunP1BaselineProbeAsync(string outputDir, string examplesDir)
    {
        Directory.CreateDirectory(outputDir);
        string temp = Directory.CreateTempSubdirectory("Animusphere-p1-probe-").FullName;

        var services = new ServiceCollection();
        services.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(Path.Combine(temp, "shell.json")));
        services.AddSingleton<IUiPreferencesStore>(new JsonUiPreferencesStore(Path.Combine(temp, "ui.json")));
        services.AddSingleton<IDirtyProjectPrompt>(new AutoDiscardDirtyPrompt());
        DesktopCompositionRoot.ConfigureServices(services);
        services.AddSingleton<InternalFsmAnalysisService>();
        services.AddSingleton<SwitchableFaultFsmService>();
        services.AddSingleton<IInternalFsmAnalysisService>(sp => sp.GetRequiredService<SwitchableFaultFsmService>());
        services.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = temp });
        using ServiceProvider sp = services.BuildServiceProvider();

        var fault = sp.GetRequiredService<SwitchableFaultFsmService>();
        fault.AdmissionOverride = _ => new AnalysisAdmissionDecision(true, AnalysisInvocationOrigin.EditorPanelCommand, "Test.Ok", "Permitted for fault test", []);
        fault.RunOverride = (_, _, _) => Task.FromException<AnalysisExecutionResponse>(new InvalidOperationException("Injected solver failure for P1-2 verification"));

        var shell = sp.GetRequiredService<ShellViewModel>();
        var workspace = shell.Workspace;
        var win = sp.GetRequiredService<MainWindow>();
        var shellView = (ShellWorkspaceView)win.Content!;
        var editor = shell.Editor;

        win.Width = 1280;
        win.Height = 760;
        win.Show();
        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        await Task.Delay(120);

        // P1-2 Probe
        var openRes = await workspace.OpenProjectAsync(Path.Combine(examplesDir, "Octagon-B.animusphere"));
        await Task.Delay(150);
        bool f5Handled = shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.F5 }, isTextEditing: false);
        await Task.Delay(300);

        string p12StatusText = shell.CleanStatusText;
        string p12RunState = editor.InternalAnalysis.RunState.ToString();
        string p12Summary = editor.InternalAnalysis.ProgressSummaryText;
        var statusDot = shellView.FindControl<Avalonia.Controls.Shapes.Ellipse>("StatusDot");
        var detailsBtn = shellView.FindControl<Button>("StatusBarDetailsBtn");
        string p12DotFill = statusDot?.Fill?.ToString() ?? "null";
        bool p12DetailsVisible = detailsBtn?.IsVisible == true;
        bool p12Pass = editor.InternalAnalysis.RunState == K2RunLifecycleState.Failed
            && shell.StatusSeverity == ShellStatusSeverity.Error
            && !string.Equals(p12StatusText, "就绪", StringComparison.Ordinal)
            && !string.Equals(p12StatusText, "Ready", StringComparison.Ordinal)
            && p12StatusText.Contains("失败", StringComparison.Ordinal)
            && p12StatusText.Contains("Injected solver failure", StringComparison.Ordinal)
            && p12DetailsVisible;

        RenderWindowPng(win, Path.Combine(outputDir, "p1-2-after-failure.png"));

        // P1-1 Probe
        await shell.ShowEditorCommand.ExecuteAsync();
        editor.SwitchToCustomSectionCommand.Execute(null);
        editor.CustomSection.LoadClosedBoxStarterCommand.Execute(null);
        editor.HandleCanvasNodeSelected(null);
        editor.HandleCanvasStripSelected(editor.CustomSection.Strips.First().StripId);
        int stripsBefore = editor.CustomSection.Strips.Count;

        await shell.ShowCurvesCommand.ExecuteAsync();
        await Task.Delay(120);
        bool deleteHandled = shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Delete }, isTextEditing: false);
        int stripsAfter = editor.CustomSection.Strips.Count;
        bool p11Pass = !deleteHandled && stripsAfter == stripsBefore && !shell.CanDeleteSelectionInActiveContext;

        win.Close();

        var report = new
        {
            timestampUtc = DateTimeOffset.UtcNow,
            openOctagonB = openRes.IsSuccess,
            p1_1 = new
            {
                activeSlot = shell.ActiveSlot.ToString(),
                stripsBefore,
                stripsAfter,
                deleteHandled,
                canDeleteInActiveContext = shell.CanDeleteSelectionInActiveContext,
                passed = p11Pass
            },
            p1_2 = new
            {
                f5Handled,
                runState = p12RunState,
                statusSeverity = shell.StatusSeverity.ToString(),
                progressSummary = p12Summary,
                statusBarText = p12StatusText,
                statusDotFill = p12DotFill,
                detailsButtonVisible = p12DetailsVisible,
                passed = p12Pass
            }
        };

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(outputDir, "p1-probe-result.json"), json);
        return (p11Pass && p12Pass) ? 0 : 1;
    }

    private static async Task RunFullBehaviorSuiteAsync(string outputDir, string? examplesDir)
    {
        Directory.CreateDirectory(outputDir);
        string temp = Directory.CreateTempSubdirectory("Animusphere-ui-behavior-").FullName;
        string uiPrefsPath = Path.Combine(temp, "ui-preferences.json");
        string settingsPath = Path.Combine(temp, "shell-settings.json");

        var services = new ServiceCollection();
        services.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(settingsPath));
        services.AddSingleton<IUiPreferencesStore>(new JsonUiPreferencesStore(uiPrefsPath));
        services.AddSingleton<IDirtyProjectPrompt>(new AutoDiscardDirtyPrompt());
        DesktopCompositionRoot.ConfigureServices(services);
        services.AddSingleton<InternalFsmAnalysisService>();
        services.AddSingleton<SwitchableFaultFsmService>();
        services.AddSingleton<IInternalFsmAnalysisService>(sp => sp.GetRequiredService<SwitchableFaultFsmService>());
        services.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = temp });
        using ServiceProvider sp = services.BuildServiceProvider();

        var fault = sp.GetRequiredService<SwitchableFaultFsmService>();
        var shell = sp.GetRequiredService<ShellViewModel>();
        var workspace = shell.Workspace;
        var win = sp.GetRequiredService<MainWindow>();
        var shellView = (ShellWorkspaceView)win.Content!;
        var editor = shell.Editor;

        win.Width = 1280;
        win.Height = 760;
        win.Show();
        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        await Task.Delay(120);

        // =========================================================================
        // TEST 1 (P1-1): Delete & Undo/Redo unified context scoping across views
        // =========================================================================
        await shell.ShowEditorCommand.ExecuteAsync();
        editor.SwitchToCustomSectionCommand.Execute(null);
        editor.CustomSection.LoadClosedBoxStarterCommand.Execute(null);
        editor.HandleCanvasNodeSelected(null);
        int firstStripId = editor.CustomSection.Strips.First().StripId;
        editor.HandleCanvasStripSelected(firstStripId);
        int stripsStart = editor.CustomSection.Strips.Count;
        bool dirtyBefore = workspace.CurrentSnapshot.IsDirty;
        long editVerBefore = workspace.CurrentSnapshot.EditVersion;

        var menuDelete = shellView.FindControl<MenuItem>("MenuEditDeleteItem");
        var menuUndo = shellView.FindControl<MenuItem>("MenuEditUndoItem");
        var menuRedo = shellView.FindControl<MenuItem>("MenuEditRedoItem");

        // 1a. On BucklingCurve: Delete blocked across Menu, Toolbar, Keyboard
        await shell.ShowCurvesCommand.ExecuteAsync();
        await Task.Delay(80);
        Require(!shell.CanDeleteSelectionInActiveContext, "P1-1: CanDelete must be false on BucklingCurve");
        Require(menuDelete is { IsEnabled: false }, "P1-1: Edit->Delete menu must be disabled on BucklingCurve");
        Require(!shellView.EvaluateToolbarCommandForTest("edit.delete").CanExecute, "P1-1: Toolbar edit.delete must be disabled on BucklingCurve");
        Require(!shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Delete }, false, false), "P1-1: Keyboard Delete must NOT handle on BucklingCurve");
        Require(editor.CustomSection.Strips.Count == stripsStart, "P1-1: Strip count must stay unchanged on BucklingCurve");
        Require(workspace.CurrentSnapshot.EditVersion == editVerBefore && workspace.CurrentSnapshot.IsDirty == dirtyBefore, "P1-1: Dirty/EditVersion must stay unchanged on BucklingCurve");

        // 1b. On Mode3D: Delete blocked
        await shell.ShowMode3DCommand.ExecuteAsync();
        await Task.Delay(80);
        Require(!shell.CanDeleteSelectionInActiveContext, "P1-1: CanDelete must be false on Mode3D");
        Require(menuDelete is { IsEnabled: false }, "P1-1: Edit->Delete menu must be disabled on Mode3D");
        Require(!shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Delete }, false, false), "P1-1: Keyboard Delete must NOT handle on Mode3D");
        Require(editor.CustomSection.Strips.Count == stripsStart, "P1-1: Strip count must stay unchanged on Mode3D");

        // 1c. On SectionEditor: TextBox focus and Non-Target focus must NOT intercept Delete
        await shell.ShowEditorCommand.ExecuteAsync();
        await Task.Delay(80);
        Require(shell.CanDeleteSelectionInActiveContext, "P1-1: CanDelete must be true on SectionEditor with selected strip");
        Require(menuDelete is { IsEnabled: true }, "P1-1: Edit->Delete menu must be enabled on SectionEditor");
        Require(shellView.EvaluateToolbarCommandForTest("edit.delete").CanExecute, "P1-1: Toolbar edit.delete must be enabled on SectionEditor");
        Require(!shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Delete }, isTextEditing: true, isNonTargetDeleteFocus: true), "P1-1: Delete must not intercept while editing text");
        Require(!shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Delete }, isTextEditing: false, isNonTargetDeleteFocus: true), "P1-1: Delete must not intercept on non-target control focus");
        Require(editor.CustomSection.Strips.Count == stripsStart, "P1-1: Strip count must remain unchanged when focus blocked");

        // 1d. On SectionEditor with target focus: Delete succeeds cleanly
        Require(shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Delete }, isTextEditing: false, isNonTargetDeleteFocus: false), "P1-1: Delete must succeed on SectionEditor with selected strip");
        Require(editor.CustomSection.Strips.Count == stripsStart - 1, "P1-1: Strip count should decrement by 1 on valid SectionEditor Delete");

        // =========================================================================
        // Helpers to open Octagon-B/F from disk OR construct exact in-memory presets
        // so tests remain 100% self-contained even in clean-room source archives.
        // =========================================================================
        async Task LoadOctagonBAsync()
        {
            if (examplesDir is not null)
            {
                string diskPath = Path.Combine(examplesDir, "Octagon-B.animusphere");
                Require(File.Exists(diskPath), $"Missing example: {diskPath}");
                Require((await workspace.OpenProjectAsync(diskPath)).IsSuccess, "Open Octagon-B.animusphere");
                return;
            }

            await shell.FileNewCommand.ExecuteAsync();
            await shell.ShowEditorCommand.ExecuteAsync();
            editor.SwitchToClosedPresetCommand.Execute(null);
            // Octagon-B geometry, docs/V1.1-OCTAGONAL-TRIAL.md. Use a short sweep for UI checks.
            editor.Section.SelectedPreset = PresetSectionKind.RegularOctagonalTube;
            editor.Section.PrimaryHeightOrSideText = "160";
            editor.Section.ThicknessText = "2";
            editor.Section.CornerRadiusText = "6";
            editor.Section.StraightSubdivisionsText = "4";
            editor.Section.CornerSubdivisionsText = "2";
            editor.Section.RotationDegreesText = "0";
            editor.AnalysisMode.LogSweepMinText = "40";
            editor.AnalysisMode.LogSweepMaxText = "1000";
            editor.AnalysisMode.LogSweepPointCountText = "4";
            editor.InternalAnalysis.ApplyLogSweepCommand.Execute(null);
        }

        async Task LoadOctagonFAsync()
        {
            if (examplesDir is not null)
            {
                string diskPath = Path.Combine(examplesDir, "Octagon-F.animusphere");
                Require(File.Exists(diskPath), $"Missing example: {diskPath}");
                Require((await workspace.OpenProjectAsync(diskPath)).IsSuccess, "Open Octagon-F.animusphere");
                return;
            }

            await shell.FileNewCommand.ExecuteAsync();
            await shell.ShowEditorCommand.ExecuteAsync();
            editor.SwitchToClosedPresetCommand.Execute(null);
            editor.Section.SelectedPreset = PresetSectionKind.ChamferedOctagonalTube;
            editor.Section.LinkRegularDimensions = false;
            editor.Section.PrimaryHeightOrSideText = "150";
            editor.Section.SecondaryWidthText = "170";
            editor.Section.ThicknessText = "2.5";
            editor.Section.CornerRadiusText = "8";
            editor.Section.ChamferXText = "35";
            editor.Section.ChamferYText = "30";
            editor.Section.StraightSubdivisionsText = "4";
            editor.Section.CornerSubdivisionsText = "2";
        }

        // 1e. Ctrl+Z / Ctrl+Y scoped strictly to SectionEditor
        await LoadOctagonBAsync();
        await Task.Delay(100);
        int octStripsBase = editor.ActiveStripCount;
        editor.IsMeshEditing = true;
        editor.AdjustMeshSubdivision(1, +1);
        int octStripsAfterEdit = editor.ActiveStripCount;
        Require(octStripsAfterEdit > octStripsBase, "Mesh edit should increase strips");
        Require(shell.CanUndoInActiveContext && menuUndo is { IsEnabled: true }, "Undo must be enabled on SectionEditor after mesh edit");

        await shell.ShowCurvesCommand.ExecuteAsync();
        await Task.Delay(60);
        Require(!shell.CanUndoInActiveContext && menuUndo is { IsEnabled: false }, "Ctrl+Z must be disabled on BucklingCurve");
        Require(!shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Z, KeyModifiers = KeyModifiers.Control }, false), "Ctrl+Z must NOT handle on BucklingCurve");
        Require(editor.ActiveStripCount == octStripsAfterEdit, "Strip count must remain unchanged after Ctrl+Z on BucklingCurve");

        await shell.ShowMode3DCommand.ExecuteAsync();
        await Task.Delay(60);
        Require(!shell.CanUndoInActiveContext, "Ctrl+Z must be disabled on Mode3D");
        Require(!shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Z, KeyModifiers = KeyModifiers.Control }, false), "Ctrl+Z must NOT handle on Mode3D");

        await shell.ShowEditorCommand.ExecuteAsync();
        await Task.Delay(60);
        Require(!shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Z, KeyModifiers = KeyModifiers.Control }, isTextEditing: true), "Ctrl+Z must NOT intercept inside TextBox");
        Require(shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Z, KeyModifiers = KeyModifiers.Control }, isTextEditing: false), "Ctrl+Z must succeed on SectionEditor");
        Require(editor.ActiveStripCount == octStripsBase, "Undo must restore base strip count");
        Require(shell.CanRedoInActiveContext && menuRedo is { IsEnabled: true }, "Redo must be enabled after Undo on SectionEditor");
        Require(shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.Y, KeyModifiers = KeyModifiers.Control }, isTextEditing: false), "Ctrl+Y must succeed on SectionEditor");
        Require(editor.ActiveStripCount == octStripsAfterEdit, "Redo must restore edited strip count");
        editor.RestoreMeshDefaultsCommand.Execute(null);
        editor.IsMeshEditing = false;

        // =========================================================================
        // TEST 2 (P1-2): Failure, Rejection, Cancellation, Prior Result, Retry, Stale
        // =========================================================================
        bool hasNativeG3 = File.Exists(Path.Combine(AppContext.BaseDirectory, "native", "win-x64", "animusphere_g3_abi_v1.dll"));
        var detailsBtn = shellView.FindControl<Button>("StatusBarDetailsBtn");

        // 2a. Solver exception (no prior result) - configure admission override BEFORE loading project so live preview allows run
        fault.AdmissionOverride = _ => new AnalysisAdmissionDecision(true, AnalysisInvocationOrigin.EditorPanelCommand, "Test.Ok", "Permitted", []);
        fault.RunOverride = (_, _, _) => Task.FromException<AnalysisExecutionResponse>(new InvalidOperationException("Injected G3 failure"));
        await LoadOctagonBAsync();
        await Task.Delay(120);
        shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.F5 }, false);
        await Task.Delay(250);
        Require(shell.IsCalculationFailed && shell.StatusSeverity == ShellStatusSeverity.Error,
            $"P1-2a: Failed state must set Error severity (runState={editor.InternalAnalysis.RunState}, severity={shell.StatusSeverity}, text='{shell.CleanStatusText}')");
        Require(shell.CleanStatusText.Contains("失败", StringComparison.Ordinal) && shell.CleanStatusText.Contains("Injected G3 failure", StringComparison.Ordinal),
            $"P1-2a: Status must show failure reason, got '{shell.CleanStatusText}'");
        Require(detailsBtn is { IsVisible: true }, "P1-2a: Details button must be visible on failure");

        // 2b. Admission rejection
        fault.AdmissionOverride = _ => new AnalysisAdmissionDecision(false, AnalysisInvocationOrigin.EditorPanelCommand, "Test.Denied", "Unsupported boundary test", []);
        fault.RunOverride = null;
        await editor.InternalAnalysis.RunInternalAnalysisAsync();
        await Task.Delay(150);
        Require(shell.IsCalculationRejected && shell.StatusSeverity == ShellStatusSeverity.Error, "P1-2b: Rejection must set Error severity");
        Require(shell.CleanStatusText.Contains("被拒绝", StringComparison.Ordinal), $"P1-2b: Status must indicate rejection, got '{shell.CleanStatusText}'");
        Require(detailsBtn is { IsVisible: true }, "P1-2b: Details button must be visible on rejection");

        // 2c. Cancellation
        var cancelStarted = new TaskCompletionSource();
        fault.AdmissionOverride = _ => new AnalysisAdmissionDecision(true, AnalysisInvocationOrigin.EditorPanelCommand, "Test.Ok", "Permitted", []);
        fault.RunOverride = async (_, _, ct) =>
        {
            cancelStarted.TrySetResult();
            await Task.Delay(5000, ct);
            throw new OperationCanceledException(ct);
        };
        await LoadOctagonBAsync();
        await Task.Delay(100);
        shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.F5 }, false);
        await cancelStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(60);
        Require(shell.IsCalculationRunning && shell.StatusSeverity == ShellStatusSeverity.Accent, "P1-2c: Running must set Accent severity");
        shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.F5, KeyModifiers = KeyModifiers.Shift }, false);
        for (int waitMs = 0; waitMs < 2000 && shell.IsCalculationRunning; waitMs += 40)
        {
            await Task.Delay(40);
        }
        Require(shell.IsCalculationCancelled && shell.StatusSeverity == ShellStatusSeverity.Warning,
            $"P1-2c: Cancelled must set Warning severity (runState={editor.InternalAnalysis.RunState}, isCancelled={shell.IsCalculationCancelled}, severity={shell.StatusSeverity}, text='{shell.CleanStatusText}')");
        Require(shell.CleanStatusText.Contains("取消", StringComparison.Ordinal), $"P1-2c: Status must indicate cancellation, got '{shell.CleanStatusText}'");

        // 2d. Successful retry (uses real G3-R native solver when packaged; falls back to harness fixture only in unpackaged dotnet test)
        if (hasNativeG3)
        {
            fault.AdmissionOverride = null;
            fault.RunOverride = null;
        }
        else
        {
            fault.AdmissionOverride = _ => new AnalysisAdmissionDecision(true, AnalysisInvocationOrigin.EditorPanelCommand, "Test.Ok", "Permitted in unpackaged test", []);
            fault.RunOverride = (inp, _, _) => Task.FromResult(BuildHarnessCompletedResponse(inp));
        }
        await LoadOctagonBAsync();
        await Task.Delay(100);
        ExecutionStatus realStatus = await editor.InternalAnalysis.RunInternalAnalysisAsync();
        Require(realStatus == ExecutionStatus.Completed, "P1-2d: Successful retry must complete");
        await Task.Delay(150);
        Require(shell.HasCurrentResult && shell.StatusSeverity == ShellStatusSeverity.Normal, "P1-2d: Completed retry must restore Normal/Green severity");
        Require(shell.CleanStatusText == "计算完成", $"P1-2d: Expected '计算完成', got '{shell.CleanStatusText}'");
        Require(detailsBtn is { IsVisible: false }, "P1-2d: Details button must stay hidden on clean completion");

        // 2e. Failure ON TOP of existing valid result must clearly distinguish prior result kept vs current failure
        fault.AdmissionOverride = _ => new AnalysisAdmissionDecision(true, AnalysisInvocationOrigin.EditorPanelCommand, "Test.Ok", "Permitted", []);
        fault.RunOverride = (_, _, _) => Task.FromException<AnalysisExecutionResponse>(new InvalidOperationException("Retry solver fault"));
        shellView.TryHandleGlobalShortcut(new KeyEventArgs { Key = Key.F5 }, false);
        await Task.Delay(250);
        Require(shell.HasCurrentResult, "P1-2e: Prior valid result should still be retained");
        Require(shell.IsCalculationFailed && shell.StatusSeverity == ShellStatusSeverity.Error, "P1-2e: Failed rerun must still show Error severity");
        Require(shell.CleanStatusText.Contains("保留上次结果", StringComparison.Ordinal) && shell.CleanStatusText.Contains("Retry solver fault", StringComparison.Ordinal),
            $"P1-2e: Must distinguish prior result kept + failure reason, got '{shell.CleanStatusText}'");
        RenderWindowPng(win, Path.Combine(outputDir, "after-p1-2-failure-with-prior.png"));

        // 2f. Edit model -> Stale result (Warning severity)
        if (hasNativeG3)
        {
            fault.AdmissionOverride = null;
            fault.RunOverride = null;
        }
        else
        {
            fault.RunOverride = (inp, _, _) => Task.FromResult(BuildHarnessCompletedResponse(inp));
        }
        editor.Section.PrimaryHeightOrSideText = "155";
        await Task.Delay(150);
        Require(shell.IsResultStale && shell.StatusSeverity == ShellStatusSeverity.Warning, "P1-2f: Editing model must transition to Stale/Warning");
        Require(shell.CleanStatusText == "结果已过期", $"P1-2f: Expected '结果已过期', got '{shell.CleanStatusText}'");

        // =========================================================================
        // TEST 3 (P2-1): Octagonal analytical area vs mesh area & deviation (zh-CN + en)
        // =========================================================================
        await LoadOctagonBAsync();
        await shell.ShowEditorCommand.ExecuteAsync();
        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        await Task.Delay(120);

        var editorView = (EditorWorkspaceView)shell.ActiveHostedControl!;
        var propAreaLabel = editorView.FindControl<TextBlock>("PropAreaLabel");
        var octExpander = editorView.FindControl<Expander>("OctagonAreaExpander");
        Require(propAreaLabel?.Text == "网格面积 A", $"P2-1 zh-CN area label expected '网格面积 A', got '{propAreaLabel?.Text}'");
        Require(editor.HasOctagonAreaComparison && octExpander is { IsVisible: true }, "P2-1: Octagon area expander must be visible on Octagon-B");

        double analyticNr2 = editor.LiveOctagonAnalyticAreaMm2 ?? 0;
        double meshNr2 = editor.LiveOctagonMeshAreaMm2 ?? 0;
        double devNr2 = editor.LiveOctagonAreaDeviationPercent ?? 0;
        Require(Math.Abs(analyticNr2 - 1043.689569) < 0.01, $"P2-1: Unexpected analytic area {analyticNr2}");
        Require(Math.Abs(meshNr2 - 1043.286619) < 0.01, $"P2-1: Unexpected mesh area {meshNr2}");
        Require(devNr2 < 0 && Math.Abs(devNr2 + 0.03861) < 0.005, $"P2-1: Unexpected deviation {devNr2}");

        // Increase corner subdivisions Nr: 2 -> 3 => analytic stays invariant, mesh area moves closer to analytic!
        editor.Section.CornerSubdivisionsText = "3";
        await Task.Delay(120);
        double analyticNr3 = editor.LiveOctagonAnalyticAreaMm2 ?? 0;
        double meshNr3 = editor.LiveOctagonMeshAreaMm2 ?? 0;
        double devNr3 = editor.LiveOctagonAreaDeviationPercent ?? 0;
        Require(Math.Abs(analyticNr3 - analyticNr2) < 1e-9, $"P2-1: Analytic area must stay invariant across Nr change ({analyticNr2} vs {analyticNr3})");
        Require(meshNr3 > meshNr2, $"P2-1: Mesh area must increase toward analytic when Nr increases ({meshNr2} -> {meshNr3})");
        Require(Math.Abs(devNr3) < Math.Abs(devNr2), $"P2-1: Area deviation magnitude must shrink ({devNr2} -> {devNr3})");

        // Switch to English and check labels + tooltip
        await shell.SetLanguageEnCommand.ExecuteAsync();
        await Task.Delay(120);
        Require(propAreaLabel?.Text == "Mesh Area A", $"P2-1 en area label expected 'Mesh Area A', got '{propAreaLabel?.Text}'");
        Require(octExpander?.Header?.ToString() == "Analytic Area & Deviation", $"P2-1 en expander header mismatch: '{octExpander?.Header}'");
        Require(editor.LiveOctagonAreaTooltipText.Contains("Analytical", StringComparison.OrdinalIgnoreCase) || editor.LiveOctagonAreaTooltipText.Contains("Analytic", StringComparison.OrdinalIgnoreCase),
            $"P2-1 en tooltip mismatch: '{editor.LiveOctagonAreaTooltipText}'");

        // =========================================================================
        // TEST 4 (P2-2): 3D PNG export (no-scene, unwritable dir, valid path) + prefs save failure
        // =========================================================================
        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        await LoadOctagonBAsync();
        await shell.ShowMode3DCommand.ExecuteAsync();
        await Task.Delay(120);
        var modeView = (Mode3DWorkspaceView)shell.ActiveHostedControl!;

        // 4a. No scene export -> explicit error feedback (no silent swallow)
        Require(!modeView.ViewModel.HasActiveScene, "P2-2a: Should have no active scene before solve");
        bool noSceneOk = modeView.TryExportViewportPngWithFeedback(shell, temp);
        Require(!noSceneOk, "P2-2a: Export with no scene must return false");
        Require(modeView.ViewModel.IsLastExportError && modeView.ViewModel.HasExportStatus, "P2-2a: Mode3DViewModel must record export error");
        Require(shell.StatusSeverity == ShellStatusSeverity.Error && shell.CleanStatusText.Contains("无有效三维模态", StringComparison.Ordinal),
            $"P2-2a: Status bar must surface no-scene error, got '{shell.CleanStatusText}'");

        // Solve to create a real 3D scene
        Require(await editor.InternalAnalysis.RunInternalAnalysisAsync() == ExecutionStatus.Completed, "P2-2: Solve Octagon-B for 3D export");
        await Task.Delay(180);
        Require(modeView.ViewModel.HasActiveScene, "P2-2: Active 3D scene must exist after solve");

        // 4b. Unwritable directory (file path used as directory reliably throws IOException on Windows)
        string blockerFile = Path.Combine(temp, "not-a-dir.txt");
        File.WriteAllText(blockerFile, "blocker");
        string unwritableDir = Path.Combine(blockerFile, "sub");
        bool failExportOk = modeView.TryExportViewportPngWithFeedback(shell, unwritableDir);
        Require(!failExportOk, "P2-2b: Export to unwritable directory must return false");
        Require(modeView.ViewModel.IsLastExportError && modeView.ViewModel.HasExportStatus, "P2-2b: Mode3DViewModel must record write failure");
        Require(shell.StatusSeverity == ShellStatusSeverity.Error && shell.CleanStatusText.Contains("导出失败", StringComparison.Ordinal),
            $"P2-2b: Status bar must show failure reason, got '{shell.CleanStatusText}'");

        // 4c. Valid export path -> success + path visible in both Mode3D panel and status bar
        string validExportDir = Path.Combine(temp, "mode3d-exports");
        Directory.CreateDirectory(validExportDir);
        bool okExport = modeView.TryExportViewportPngWithFeedback(shell, validExportDir);
        Require(okExport, "P2-2c: Export to valid directory must succeed");
        Require(!modeView.ViewModel.IsLastExportError && modeView.ViewModel.HasExportStatus, "P2-2c: Mode3DViewModel must show success status");
        Require(modeView.ViewModel.ExportStatusText.Contains(validExportDir, StringComparison.OrdinalIgnoreCase),
            $"P2-2c: Mode3D export status must include path, got '{modeView.ViewModel.ExportStatusText}'");
        Require(shell.StatusSeverity == ShellStatusSeverity.Normal && shell.CleanStatusText.Contains(validExportDir, StringComparison.OrdinalIgnoreCase),
            $"P2-2c: Status bar must include exported path, got '{shell.CleanStatusText}'");

        // 4d. Curve mode list diagnostic cleanup check (no res=... or cluster ... in default CleanSecondaryLine)
        await shell.ShowCurvesCommand.ExecuteAsync();
        await Task.Delay(120);
        var curvesView = (CurvesWorkspaceView)shell.ActiveHostedControl!;
        Require(curvesView.ViewModel is { SelectedLengthModes.Count: > 0 }, "P2-3: Curves must have selected length modes");
        foreach (var opt in curvesView.ViewModel!.SelectedLengthModes)
        {
            Require(!opt.CleanSecondaryLine.Contains("res=", StringComparison.OrdinalIgnoreCase)
                && !opt.CleanSecondaryLine.Contains("cluster ", StringComparison.OrdinalIgnoreCase),
                $"P2-3: Curve CleanSecondaryLine must not contain residual/cluster noise: '{opt.CleanSecondaryLine}'");
        }

        // 4e. UI preference save failure notice (isolated ShellViewModel with unwritable store path)
        var badPrefStore = new JsonUiPreferencesStore(Path.Combine(blockerFile, "ui-prefs.json"));
        Require(!badPrefStore.Save(new UiPreferencesSnapshot(ToolbarConfiguration.CreateDefault(), WorkspaceLayoutSettings.Default)),
            "P2-2e: Saving to unwritable path must fail");
        Require(!string.IsNullOrWhiteSpace(badPrefStore.LastSaveError), "P2-2e: LastSaveError must record IO error");
        var badServices = new ServiceCollection();
        badServices.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(Path.Combine(temp, "bad-shell.json")));
        badServices.AddSingleton<IUiPreferencesStore>(badPrefStore);
        badServices.AddSingleton<IDirtyProjectPrompt>(new AutoDiscardDirtyPrompt());
        DesktopCompositionRoot.ConfigureServices(badServices);
        using (ServiceProvider badSp = badServices.BuildServiceProvider())
        {
            var badShell = badSp.GetRequiredService<ShellViewModel>();
            await badShell.SetLanguageZhCnCommand.ExecuteAsync();
            badShell.UpdateToolbarConfiguration(ToolbarConfiguration.CreateDefault() with { IconSize = ToolbarIconSize.Compact });
            Require(badShell.StatusSeverity == ShellStatusSeverity.Warning && badShell.CleanStatusText.Contains("保存失败", StringComparison.Ordinal),
                $"P2-2e: ShellViewModel must surface preference save failure notice, got '{badShell.CleanStatusText}'");
        }

        // =========================================================================
        // TEST 5 (P2-3): Customize Dialog Save/Cancel, Cross-Process Toolbar Recovery,
        //                Narrow Overflow Command Execution, and zh-CN/en Layout Truncation
        // =========================================================================

        // 5a. Customize Dialog Cancel vs Save
        var cancelDlg = new ToolbarCustomizeWindow(shell.ToolbarConfiguration, isEnglish: false);
        cancelDlg.Show();
        cancelDlg.FindControl<RadioButton>("IconAndTextRadio")!.IsChecked = true;
        cancelDlg.FindControl<Button>("CancelButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(50);
        Require(cancelDlg.ResultConfiguration is null, "P2-3a: Cancel in Customize Toolbar must return null");

        var saveDlg = new ToolbarCustomizeWindow(shell.ToolbarConfiguration, isEnglish: false);
        saveDlg.Show();
        saveDlg.FindControl<RadioButton>("IconAndTextRadio")!.IsChecked = true;
        saveDlg.FindControl<RadioButton>("CompactSizeRadio")!.IsChecked = true;
        saveDlg.FindControl<ListBox>("EntriesList")!.SelectedIndex = 0;
        saveDlg.FindControl<Button>("MoveDownButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        saveDlg.FindControl<Button>("AddSeparatorButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        saveDlg.FindControl<Button>("SaveButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(50);
        ToolbarConfiguration savedCfg = saveDlg.ResultConfiguration
            ?? throw new InvalidOperationException("P2-3a: Save in Customize Toolbar must return updated config");
        Require(savedCfg.DisplayMode == ToolbarDisplayMode.IconAndText && savedCfg.IconSize == ToolbarIconSize.Compact,
            "P2-3a: Saved config must reflect IconAndText + Compact");
        Require(savedCfg.Entries[0].CommandId == "file.open" && savedCfg.Entries[1].CommandId == "file.new",
            "P2-3a: Saved config must reflect reordered first two commands");
        Require(savedCfg.Entries[2].IsSeparator, "P2-3a: Saved config must contain added separator");

        // Apply via ShellViewModel + customize layout -> verify in a SEPARATE CHILD PROCESS!
        savedCfg.GroupVisibility[ToolbarGroupId.Result] = false;
        shell.UpdateToolbarConfiguration(savedCfg);
        shell.UpdateLayoutSettings(l => l with { EditorLeftPanelWidth = 344, IsEditorRightPanelVisible = false });
        await Task.Delay(80);

        string exePath = Environment.ProcessPath!;
        string childOutJson = Path.Combine(temp, "child-toolbar-verify.json");
        using (var child = Process.Start(new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = $"--verify-ui-toolbar-child \"{uiPrefsPath}\" \"{childOutJson}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        })!)
        {
            Require(child.WaitForExit(30000), "P2-3b: Child toolbar verification process timed out");
            Require(child.ExitCode == 0, $"P2-3b: Child toolbar verification process failed with exit {child.ExitCode}");
        }
        Require(File.Exists(childOutJson), "P2-3b: Child verification output JSON missing");

        // Restore default toolbar & layout for overflow + truncation checks
        shell.UpdateToolbarConfiguration(ToolbarConfiguration.CreateDefault());
        shell.ResetDefaultLayout();
        await shell.ShowEditorCommand.ExecuteAsync();
        await Task.Delay(120);

        // 5b. Narrow Window Overflow + Actually Executing an Overflow Command
        // Verify default IconOnly at 1280 fits cleanly without overflow, and IconAndText at 980 triggers overflow cleanly.
        win.Width = 1280;
        win.Height = 720;
        win.UpdateLayout();
        await Task.Delay(100);
        shellView.RefreshToolbarOverflowNow();
        var overflowBtn = shellView.FindControl<Button>("ToolbarOverflowButton");
        Require(overflowBtn is { IsVisible: false }, "P2-3c: Default IconOnly toolbar must fit without overflow at 1280px");

        shell.UpdateToolbarConfiguration(ToolbarConfiguration.CreateDefault() with { DisplayMode = ToolbarDisplayMode.IconAndText });
        win.Width = 980;
        win.Height = 720;
        await Task.Delay(120);
        win.UpdateLayout();
        shellView.RefreshToolbarOverflowNow();
        Require(overflowBtn is { IsVisible: true }, "P2-3c: Overflow button must be visible in IconAndText mode at 980px width");
        IReadOnlyList<MenuItem> overflowItems = shellView.BuildOverflowMenuItems();
        Require(overflowItems.Count > 0, "P2-3c: Overflow menu must contain hidden commands");
        MenuItem? curvesOverflowItem = overflowItems.FirstOrDefault(m => string.Equals(m.Tag as string, "result.curves", StringComparison.Ordinal));
        Require(curvesOverflowItem is { IsEnabled: true }, "P2-3c: result.curves overflow item must be present and enabled");
        curvesOverflowItem!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Task.Delay(120);
        Require(shell.ActiveSlot == ShellModuleSlot.BucklingCurve, "P2-3c: Clicking overflow menu item must switch workspace to BucklingCurve");
        shell.UpdateToolbarConfiguration(ToolbarConfiguration.CreateDefault());

        // 5c. zh-CN and en Layout Truncation Assertions on Section Editor (1280x760)
        win.Width = 1280;
        win.Height = 760;
        await shell.ShowEditorCommand.ExecuteAsync();
        await LoadOctagonFAsync();

        foreach (bool useEn in new[] { false, true })
        {
            if (useEn) await shell.SetLanguageEnCommand.ExecuteAsync();
            else await shell.SetLanguageZhCnCommand.ExecuteAsync();
            win.UpdateLayout();
            await Task.Delay(120);

            foreach (string btnName in new[] { "MeshCoarseBtn", "MeshStandardBtn", "MeshFineBtn" })
            {
                var btn = editorView.FindControl<Button>(btnName)
                    ?? throw new InvalidOperationException($"P2-3d ({(useEn ? "en" : "zh")}): Missing {btnName}");
                Require(btn.Bounds.Width > 50, $"P2-3d ({(useEn ? "en" : "zh")}): Collapsed {btnName}");
                foreach (TextBlock tb in btn.GetLogicalDescendants().OfType<TextBlock>())
                {
                    tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Require(tb.DesiredSize.Width <= btn.Bounds.Width - 4,
                        $"P2-3d ({(useEn ? "en" : "zh")}): Text '{tb.Text}' (desired {tb.DesiredSize.Width:F1}px) clips inside {btnName} (width {btn.Bounds.Width:F1}px)");
                    Require(tb.FontSize >= 10.5,
                        $"P2-3d ({(useEn ? "en" : "zh")}): FontSize {tb.FontSize} on '{tb.Text}' is below 10.5px minimum");
                }
            }
        }

        win.Close();

        var summary = new
        {
            verifiedAtUtc = DateTimeOffset.UtcNow,
            exampleSource = examplesDir is null ? "builtin" : "files",
            usedRealNativeG3 = hasNativeG3,
            p1_1_deleteAndUndoRedoContextScoping = "Passed",
            p1_2_failureRejectionCancelPriorStaleRetry = "Passed",
            p2_1_octagonAnalyticVsMeshArea = new
            {
                status = "Passed",
                nr2Analytic = Math.Round(analyticNr2, 6),
                nr2Mesh = Math.Round(meshNr2, 6),
                nr2DevPercent = Math.Round(devNr2, 5),
                nr3Analytic = Math.Round(analyticNr3, 6),
                nr3Mesh = Math.Round(meshNr3, 6),
                nr3DevPercent = Math.Round(devNr3, 5)
            },
            p2_2_export3dAndPrefsSaveFailureFeedback = "Passed",
            p2_3_customizeDialogCrossProcessOverflowAndTruncation = "Passed"
        };

        File.WriteAllText(
            Path.Combine(outputDir, "ui-behavior-verification.json"),
            JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task RunToolbarChildProcessVerifyAsync(string prefsPath, string outputJsonPath)
    {
        string temp = Directory.CreateTempSubdirectory("Animusphere-tb-child-").FullName;
        var services = new ServiceCollection();
        services.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(Path.Combine(temp, "shell.json")));
        services.AddSingleton<IUiPreferencesStore>(new JsonUiPreferencesStore(prefsPath));
        services.AddSingleton<IDirtyProjectPrompt>(new AutoDiscardDirtyPrompt());
        DesktopCompositionRoot.ConfigureServices(services);
        using ServiceProvider sp = services.BuildServiceProvider();

        var shell = sp.GetRequiredService<ShellViewModel>();
        var win = sp.GetRequiredService<MainWindow>();
        win.Width = 1280;
        win.Height = 720;
        win.Show();
        await Task.Delay(100);

        Require(shell.ToolbarConfiguration.DisplayMode == ToolbarDisplayMode.IconAndText, "Child process: DisplayMode not restored");
        Require(shell.ToolbarConfiguration.IconSize == ToolbarIconSize.Compact, "Child process: IconSize not restored");
        Require(shell.ToolbarConfiguration.GroupVisibility[ToolbarGroupId.Result] == false, "Child process: Result group visibility not restored");
        Require(shell.ToolbarConfiguration.Entries[0].CommandId == "file.open", "Child process: Command order not restored");
        Require(shell.ToolbarConfiguration.Entries[2].IsSeparator, "Child process: Separator not restored");
        Require(Math.Abs(shell.LayoutSettings.EditorLeftPanelWidth - 344) < 1e-6, "Child process: Left panel width not restored");
        Require(!shell.LayoutSettings.IsEditorRightPanelVisible, "Child process: Right panel visibility not restored");

        win.Close();
        Directory.CreateDirectory(Path.GetDirectoryName(outputJsonPath)!);
        File.WriteAllText(outputJsonPath, JsonSerializer.Serialize(new
        {
            childPid = Environment.ProcessId,
            restored = true,
            displayMode = shell.ToolbarConfiguration.DisplayMode.ToString(),
            iconSize = shell.ToolbarConfiguration.IconSize.ToString(),
            firstCommand = shell.ToolbarConfiguration.Entries[0].CommandId,
            leftPanelWidth = shell.LayoutSettings.EditorLeftPanelWidth,
            rightPanelVisible = shell.LayoutSettings.IsEditorRightPanelVisible
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static AnalysisExecutionResponse BuildHarnessCompletedResponse(AnalysisInput input)
    {
        var dofMap = DofMap.Create(input.Mesh.Nodes.Select(n => n.Id).ToArray(), [1]);
        double[] vec = new double[dofMap.TotalDofCount];
        for (int i = 0; i < vec.Length; i++)
        {
            vec[i] = Math.Sin((i + 1) * 0.25);
        }

        var lengths = input.SignatureSweep?.HalfWavelengthsMm is { Count: > 0 } hs ? hs : [60.0, 200.0];
        var points = new List<LengthAnalysisPointResult>(lengths.Count);
        for (int idx = 0; idx < lengths.Count; idx++)
        {
            double a = lengths[idx];
            var mode = new BucklingMode(
                modeIndex: 1,
                loadFactorLambda: 120.0 + idx * 10.0,
                criticalAxialForceN: 125000.0,
                criticalMomentXMxNmm: 0.0,
                criticalMomentZMzNmm: 0.0,
                rawEigenvector: vec,
                dofMap: dofMap,
                normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
                preNormalizationScale: 1.0,
                normalizedResidual: 1e-16,
                clusterId: 1,
                classification: ModeClassificationResult.CreateUnclassified(
                    "Unpackaged UI test fixture",
                    ModeClassificationMethod.None));
            points.Add(new LengthAnalysisPointResult(
                LengthKind: LengthParameterKind.HalfWavelength,
                LengthMm: a,
                EndCondition: EndConditionKind.SimplySupported,
                LongitudinalTerms: [1],
                Modes: [mode],
                RequestedModeCount: 1,
                ValidPositiveRootCount: 1,
                MissingRootCount: 0,
                Diagnostics: [])
            {
                BucklingStatus = FsmBucklingPointStatus.CertifiedModes
            });
        }

        var manifest = new RunManifest(
            SchemaVersion: input.SchemaVersion,
            InputHash: input.InputHash ?? string.Empty,
            MeshHash: input.Mesh.ContentHash ?? string.Empty,
            CoreVersion: "1.1.0-test",
            CoreCommit: "test",
            PinnedUpstreamCommit: ContractMetadata.PinnedUpstreamCommit,
            MethodVersion: "test-harness",
            ToleranceVersion: input.Precision.ToleranceVersion,
            RuntimePlatform: RuntimeInformation.OSDescription,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            SolverBackendName: "TestHarnessUnpackaged",
            SolverBackendVersion: "1.0.0",
            ThreadCount: 1,
            EvidenceId: "test-harness-01",
            ApplicableScope: "UI Behavior Test Harness");

        var result = new AnalysisResult(
            CaseId: input.CaseId,
            CaseOrigin: input.CaseOrigin,
            AnalysisType: input.AnalysisType,
            ExecutionStatus: ExecutionStatus.Completed,
            ConvergenceStatus: ConvergenceStatus.NotEvaluated,
            AlgorithmBenchmarkStatus: VerificationStatus.NotRun,
            EngineeringAcceptanceStatus: VerificationStatus.NotRun,
            Manifest: manifest,
            ReferenceStress: null,
            Points: Array.AsReadOnly(points.ToArray()),
            Diagnostics: []);

        var capability = new AnalysisCapabilityReport(
            "UI.TestHarness",
            "Unpackaged UI Behavior Test Harness",
            "1.0.0",
            "test-harness",
            RuntimeInformation.OSDescription,
            RuntimeInformation.RuntimeIdentifier,
            RuntimeInformation.ProcessArchitecture.ToString(),
            true,
            false,
            false,
            false,
            "TestHarness",
            string.Empty,
            string.Empty,
            VerificationStatus.Passed,
            "Test harness",
            ["UI Behavior Test"],
            [nameof(IInternalFsmAnalysisService)],
            []);

        return new AnalysisExecutionResponse(
            ExecutionStatus.Completed,
            ResultSourceKind.Autonomous,
            result,
            capability,
            [])
        {
            HasPointwiseOutcomes = true
        };
    }

    private static void RenderWindowPng(Window win, string path)
    {
        win.UpdateLayout();
        int w = Math.Max(64, (int)Math.Round(win.ClientSize.Width > 0 ? win.ClientSize.Width : win.Width));
        int h = Math.Max(64, (int)Math.Round(win.ClientSize.Height > 0 ? win.ClientSize.Height : win.Height));
        using var rtb = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
        rtb.Render(win);
        rtb.Save(path, new PngBitmapEncoderOptions());
    }
}
