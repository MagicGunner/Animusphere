using Animusphere.Desktop.Batch;
using Animusphere.Desktop.Controls;
using Animusphere.Desktop.Curves.Views;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Modes.Views;
using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Shell.Toolbar;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Animusphere.Desktop.Shell.Views;

public partial class ShellWorkspaceView : UserControl
{
    private InternalBatchRunner? _batchRunner;
    private IInternalFsmLoadingPreviewService? _batchLoadingPreview;
    private ILocalizationService? _batchLocalization;
    private BatchWorkspaceWindow? _batchWindow;

    private readonly ProjectStorageOptions _storage = ProjectStorageOptions.CreateDefault();
    private readonly List<ToolbarEntryConfig> _overflowEntries = [];
    private ShellViewModel? _boundShell;

    private static readonly FilePickerFileType ProjectFile = new("Animusphere")
    {
        Patterns = ["*.animusphere"]
    };

    public ShellWorkspaceView()
    {
        InitializeComponent();
        ToolbarHostBorder.SizeChanged += (_, _) => UpdateToolbarOverflow();
    }

    public ShellWorkspaceView(ShellViewModel viewModel, InternalBatchRunner? batchRunner = null,
        IInternalFsmAnalysisService? internalService = null, ILocalizationService? localization = null,
        ProjectStorageOptions? storage = null)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (storage is not null) _storage = storage;
        DataContext = viewModel;
        _boundShell = viewModel;
        _batchRunner = batchRunner;
        _batchLoadingPreview = internalService as IInternalFsmLoadingPreviewService;
        _batchLocalization = localization;
        ControlledBatchMenu.IsVisible = batchRunner is not null;

        viewModel.PropertyChanged += OnShellPropertyChanged;
        viewModel.UiPreferencesChanged += OnUiPreferencesChanged;

        RebuildToolbar();
        UpdateQuickControlsAndStatusIndicator();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_boundShell is not null)
        {
            _boundShell.PropertyChanged -= OnShellPropertyChanged;
            _boundShell.UiPreferencesChanged -= OnUiPreferencesChanged;
        }
    }

    private void OnShellPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(ShellViewModel.IsEnglish)
            or nameof(ShellViewModel.ActiveSlot)
            or nameof(ShellViewModel.IsCalculationRunning)
            or nameof(ShellViewModel.IsResultStale)
            or nameof(ShellViewModel.IsStatusOrderExceeded)
            or nameof(ShellViewModel.CleanStatusText)
            or nameof(ShellViewModel.IsThemeDarkSelected)
            or nameof(ShellViewModel.IsThemeLightSelected)
            or nameof(ShellViewModel.IsThemeSystemSelected))
        {
            Dispatcher.UIThread.Post(() =>
            {
                RebuildToolbar();
                UpdateQuickControlsAndStatusIndicator();
            });
        }
    }

    private void OnUiPreferencesChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            RebuildToolbar();
            UpdateQuickControlsAndStatusIndicator();
        });
    }

    #region Custom Title Bar Interactions

    public void NotifyWindowStateChanged(WindowState state)
    {
        if (Application.Current is not { } app) return;
        string iconKey = state == WindowState.Maximized ? "Icon.WinRestore" : "Icon.WinMaximize";
        if (app.TryFindResource(iconKey, app.ActualThemeVariant, out object? res) && res is Geometry geom)
        {
            MaxRestoreIcon.Data = geom;
        }

        bool isEn = _boundShell?.IsEnglish == true;
        RichToolTipBuilder.Apply(MaxRestoreButton,
            state == WindowState.Maximized ? (isEn ? "Restore" : "还原") : (isEn ? "Maximize" : "最大化"));
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && TopLevel.GetTopLevel(this) is Window window)
        {
            window.BeginMoveDrag(e);
        }
    }

    private void OnTitleBarDoubleTapped(object? sender, TappedEventArgs e)
    {
        ToggleMaximizeRestore();
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.WindowState = WindowState.Minimized;
        }
    }

    private void OnMaximizeRestoreClick(object? sender, RoutedEventArgs e) => ToggleMaximizeRestore();

    private void ToggleMaximizeRestore()
    {
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.WindowState = window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is Window window)
        {
            window.Close();
        }
    }

    #endregion

    #region Customizable & Responsive Toolbar

    private void RebuildToolbar()
    {
        if (_boundShell is not { } shell) return;

        ToolbarItemsPanel.Children.Clear();
        _overflowEntries.Clear();

        ToolbarConfiguration config = shell.ToolbarConfiguration;
        bool isEn = shell.IsEnglish;
        bool showText = config.DisplayMode == ToolbarDisplayMode.IconAndText;
        double iconPx = config.IconSize == ToolbarIconSize.Compact ? 15.0 : 18.0;

        bool lastWasSeparator = true;
        foreach (ToolbarEntryConfig entry in config.Entries)
        {
            if (entry.IsSeparator)
            {
                if (!lastWasSeparator && ToolbarItemsPanel.Children.Count > 0)
                {
                    var sep = new Border
                    {
                        Width = 1,
                        Height = config.IconSize == ToolbarIconSize.Compact ? 16 : 20,
                        Margin = new Thickness(4, 2),
                        VerticalAlignment = VerticalAlignment.Center,
                        Tag = entry
                    };
                    sep.Bind(Border.BackgroundProperty, sep.GetResourceObservable("BorderSubtleBrush"));
                    ToolbarItemsPanel.Children.Add(sep);
                    lastWasSeparator = true;
                }
                continue;
            }

            if (!entry.IsVisible) continue;
            if (!ToolbarCommandCatalog.ById.TryGetValue(entry.CommandId, out ToolbarCommandDescriptor? desc)) continue;
            if (config.GroupVisibility.TryGetValue(desc.Group, out bool groupVisible) && !groupVisible) continue;
            if (desc.Id == "analysis.batch" && _batchRunner is null) continue;
            // Show Run when idle, Cancel when running (don't clutter toolbar with disabled Cancel during normal idle)
            if (desc.Id == "analysis.cancel" && !shell.Editor.InternalAnalysis.IsRunning) continue;
            if (desc.Id == "analysis.run" && shell.Editor.InternalAnalysis.IsRunning) continue;

            Button btn = CreateToolbarButton(shell, desc, entry, isEn, showText, iconPx);
            ToolbarItemsPanel.Children.Add(btn);
            lastWasSeparator = false;
        }

        // Remove trailing separator if any
        if (ToolbarItemsPanel.Children.Count > 0 && ToolbarItemsPanel.Children[^1] is Border)
        {
            ToolbarItemsPanel.Children.RemoveAt(ToolbarItemsPanel.Children.Count - 1);
        }

        Dispatcher.UIThread.Post(UpdateToolbarOverflow, DispatcherPriority.Render);
    }

    private Button CreateToolbarButton(
        ShellViewModel shell,
        ToolbarCommandDescriptor desc,
        ToolbarEntryConfig entry,
        bool isEn,
        bool showText,
        double iconPx)
    {
        var (canExecute, isActive, unavailableReason) = EvaluateCommandState(shell, desc.Id, isEn);

        var btn = new Button
        {
            Tag = entry,
            IsEnabled = canExecute,
            Padding = showText ? new Thickness(7, 3) : new Thickness(5, 4),
            MinWidth = iconPx + 12,
            MinHeight = iconPx + 10
        };

        if (desc.IsPrimaryAction)
        {
            btn.Classes.Add("ToolbarRunBtn");
        }
        else if (desc.IsDangerAction)
        {
            btn.Classes.Add("ToolbarCancelBtn");
        }
        else
        {
            btn.Classes.Add("ToolbarBtn");
            if (isActive)
            {
                btn.Classes.Add("active");
            }
        }

        AutomationProperties.SetName(btn, desc.GetLabel(isEn));
        if (!string.IsNullOrWhiteSpace(desc.AutomationId))
        {
            AutomationProperties.SetAutomationId(btn, desc.AutomationId);
        }

        var iconPath = VectorIconFactory.CreatePath(desc.IconKey, iconPx);
        iconPath.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, btn.GetObservable(ForegroundProperty));
        if (desc.IsPrimaryAction || desc.IsDangerAction)
        {
            iconPath.Fill = Brushes.White;
            iconPath.Stroke = Brushes.White;
        }

        if (showText)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(iconPath);
            sp.Children.Add(new TextBlock
            {
                Text = desc.GetLabel(isEn),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            btn.Content = sp;
        }
        else
        {
            btn.Content = iconPath;
        }

        RichToolTipBuilder.Apply(
            btn,
            desc.GetLabel(isEn),
            desc.Shortcut,
            desc.GetDescription(isEn),
            canExecute ? null : unavailableReason);

        btn.Click += async (_, _) => await ExecuteToolbarCommandAsync(desc.Id);
        return btn;
    }

    private void UpdateToolbarOverflow()
    {
        if (ToolbarHostBorder.Bounds.Width <= 40) return;

        // Reserve space for right quick controls + overflow chevron
        double available = Math.Max(80, ToolbarHostBorder.Bounds.Width - 175);
        double used = 0;
        _overflowEntries.Clear();

        foreach (Control child in ToolbarItemsPanel.Children)
        {
            child.IsVisible = true;
        }

        ToolbarItemsPanel.Measure(new Size(double.PositiveInfinity, 40));

        bool overflowStarted = false;
        foreach (Control child in ToolbarItemsPanel.Children)
        {
            double itemW = Math.Max(child.DesiredSize.Width, child is Border ? 9 : 28) + 2;
            if (!overflowStarted && used + itemW <= available)
            {
                used += itemW;
                child.IsVisible = true;
            }
            else
            {
                overflowStarted = true;
                child.IsVisible = false;
                if (child.Tag is ToolbarEntryConfig entry && !entry.IsSeparator)
                {
                    _overflowEntries.Add(entry);
                }
            }
        }

        ToolbarOverflowButton.IsVisible = _overflowEntries.Count > 0;
    }

    private void OnToolbarOverflowClick(object? sender, RoutedEventArgs e)
    {
        if (_boundShell is not { } shell || _overflowEntries.Count == 0) return;
        bool isEn = shell.IsEnglish;
        var items = new List<MenuItem>();
        foreach (ToolbarEntryConfig entry in _overflowEntries)
        {
            if (!ToolbarCommandCatalog.ById.TryGetValue(entry.CommandId, out ToolbarCommandDescriptor? desc)) continue;
            var (canExec, _, _) = EvaluateCommandState(shell, desc.Id, isEn);
            var mi = new MenuItem
            {
                Header = desc.GetLabel(isEn),
                IsEnabled = canExec
            };
            mi.Click += async (_, _) => await ExecuteToolbarCommandAsync(desc.Id);
            items.Add(mi);
        }

        var cm = new ContextMenu { ItemsSource = items };
        cm.Open(ToolbarOverflowButton);
    }

    private void OnToolbarBackgroundPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsRightButtonPressed || _boundShell is not { } shell) return;
        e.Handled = true;
        ShowToolbarContextMenu(shell);
    }

    private void ShowToolbarContextMenu(ShellViewModel shell)
    {
        bool isEn = shell.IsEnglish;
        ToolbarConfiguration cfg = shell.ToolbarConfiguration;
        var menuItems = new List<object>();

        foreach (ToolbarGroupId group in Enum.GetValues<ToolbarGroupId>())
        {
            bool visible = !cfg.GroupVisibility.TryGetValue(group, out bool v) || v;
            var item = new MenuItem
            {
                Header = ToolbarCommandCatalog.GetGroupLabel(group, isEn),
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = visible
            };
            ToolbarGroupId capturedGroup = group;
            item.Click += (_, _) =>
            {
                var updatedGroups = new Dictionary<ToolbarGroupId, bool>(shell.ToolbarConfiguration.GroupVisibility)
                {
                    [capturedGroup] = !visible
                };
                shell.UpdateToolbarConfiguration(shell.ToolbarConfiguration with { GroupVisibility = updatedGroups });
            };
            menuItems.Add(item);
        }

        menuItems.Add(new Separator());

        var iconOnlyItem = new MenuItem
        {
            Header = isEn ? "Icons Only" : "仅显示图标",
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = cfg.DisplayMode == ToolbarDisplayMode.IconOnly
        };
        iconOnlyItem.Click += (_, _) =>
            shell.UpdateToolbarConfiguration(shell.ToolbarConfiguration with { DisplayMode = ToolbarDisplayMode.IconOnly });
        menuItems.Add(iconOnlyItem);

        var iconTextItem = new MenuItem
        {
            Header = isEn ? "Icons and Text" : "图标与文字",
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = cfg.DisplayMode == ToolbarDisplayMode.IconAndText
        };
        iconTextItem.Click += (_, _) =>
            shell.UpdateToolbarConfiguration(shell.ToolbarConfiguration with { DisplayMode = ToolbarDisplayMode.IconAndText });
        menuItems.Add(iconTextItem);

        menuItems.Add(new Separator());

        var compactItem = new MenuItem
        {
            Header = isEn ? "Compact Icons (16 px)" : "紧凑图标 (16 px)",
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = cfg.IconSize == ToolbarIconSize.Compact
        };
        compactItem.Click += (_, _) =>
            shell.UpdateToolbarConfiguration(shell.ToolbarConfiguration with { IconSize = ToolbarIconSize.Compact });
        menuItems.Add(compactItem);

        var standardItem = new MenuItem
        {
            Header = isEn ? "Standard Icons (20 px)" : "标准图标 (20 px)",
            ToggleType = MenuItemToggleType.Radio,
            IsChecked = cfg.IconSize == ToolbarIconSize.Standard
        };
        standardItem.Click += (_, _) =>
            shell.UpdateToolbarConfiguration(shell.ToolbarConfiguration with { IconSize = ToolbarIconSize.Standard });
        menuItems.Add(standardItem);

        menuItems.Add(new Separator());

        var customizeItem = new MenuItem { Header = isEn ? "Customize Toolbar..." : "自定义工具栏..." };
        customizeItem.Click += OnCustomizeToolbar;
        menuItems.Add(customizeItem);

        var resetItem = new MenuItem { Header = isEn ? "Reset Default Toolbar" : "恢复默认工具栏" };
        resetItem.Click += (_, _) => shell.UpdateToolbarConfiguration(ToolbarConfiguration.CreateDefault());
        menuItems.Add(resetItem);

        var cm = new ContextMenu { ItemsSource = menuItems };
        cm.Open(ToolbarHostBorder);
    }

    private (bool CanExecute, bool IsActive, string? UnavailableReason) EvaluateCommandState(
        ShellViewModel shell, string commandId, bool isEn)
    {
        var editor = shell.Editor;
        bool editable = shell.IsEditorInteractive;

        return commandId switch
        {
            "file.new" or "file.open" or "file.save" or "file.saveAs" => (true, false, null),
            "edit.undo" => (editable && editor.UndoMeshEditCommand.CanExecute(null), false,
                isEn ? "Available after modifying mesh subdivisions in Mesh Edit mode." : "仅在网格编辑模式下修改分段后可用。"),
            "edit.redo" => (editable && editor.RedoMeshEditCommand.CanExecute(null), false,
                isEn ? "Available after undoing a mesh edit." : "仅在撤销网格编辑后可用。"),
            "edit.copyToCustom" => (editable && editor.CopyPresetToCustomCommand.CanExecute(null), false,
                isEn ? "Requires a valid preset section mesh." : "需要有效的预设截面网格。"),
            "edit.delete" => (editable && editor.IsCustomSectionMode && (editor.SelectedNodeId is not null || editor.SelectedStripId is not null), false,
                isEn ? "Select a node or strip in Custom Section mode." : "仅在自定义截面模式下选中节点或单元后可用。"),
            "section.open" => (editable, editor.IsOpenPresetMode, null),
            "section.closed" => (editable, editor.IsClosedPresetMode, null),
            "section.custom" => (editable, editor.IsCustomSectionMode, null),
            "section.meshEdit" => (editable && editor.CanEditMesh, editor.IsMeshEditing,
                isEn ? "Available for valid preset or custom plate sections." : "当前截面暂不支持交互网格编辑。"),
            "section.meshRestore" => (editable && editor.RestoreMeshDefaultsCommand.CanExecute(null), false,
                isEn ? "Enter Mesh Edit mode to restore default subdivisions." : "请先进入网格编辑模式。"),
            "view.zoomIn" or "view.zoomOut" => (shell.IsEditorSlotActive, false,
                isEn ? "Available in the Section Editor workspace." : "在截面编辑工作区可用。"),
            "view.fit" => (true, false, null),
            "view.grid" => (shell.IsEditorSlotActive, editor.ShowGrid, null),
            "view.nodes" => (shell.IsEditorSlotActive, editor.ShowNodeIds, null),
            "view.strips" => (shell.IsEditorSlotActive, editor.ShowStripIds, null),
            "view.dims" => (shell.IsEditorSlotActive, editor.ShowCentroidAndDims, null),
            "view.stress" => (shell.IsEditorSlotActive, editor.ShowStressPreview, null),
            "analysis.run" => (editor.InternalAnalysis.CanRunInternalAnalysis, false,
                isEn ? "Check input validity or 240-DOF matrix order limit." : "请检查输入参数有效性或 240 阶矩阵上限。"),
            "analysis.cancel" => (editor.InternalAnalysis.IsRunning, false, null),
            "analysis.batch" => (_batchRunner is not null, false, null),
            "analysis.details" => (true, false, null),
            "result.curves" => (true, shell.IsCurvesSlotActive, null),
            "result.mode3d" => (true, shell.IsMode3DSlotActive, null),
            "result.exportCsv" => (shell.HasCurrentResult, false,
                isEn ? "Run a calculation first to export curve data." : "请先完成计算再导出曲线数据。"),
            "result.exportPng" => (shell.HasCurrentResult, false,
                isEn ? "Run a calculation first to export PNG." : "请先完成计算再导出图片。"),
            _ => (false, false, null)
        };
    }

    private async Task ExecuteToolbarCommandAsync(string commandId)
    {
        if (_boundShell is not { } shell) return;
        var editor = shell.Editor;

        switch (commandId)
        {
            case "file.new":
                await shell.FileNewCommand.ExecuteAsync();
                break;
            case "file.open":
                await RunFileDialogAsync("Open");
                break;
            case "file.save":
                await RunFileDialogAsync("Save");
                break;
            case "file.saveAs":
                await RunFileDialogAsync("SaveAs");
                break;
            case "edit.undo":
                editor.UndoMeshEditCommand.Execute(null);
                break;
            case "edit.redo":
                editor.RedoMeshEditCommand.Execute(null);
                break;
            case "edit.copyToCustom":
                editor.CopyPresetToCustomCommand.Execute(null);
                break;
            case "edit.delete":
                DeleteSelectedCustomEntity(shell);
                break;
            case "section.open":
                await shell.ShowEditorCommand.ExecuteAsync();
                editor.SwitchToOpenPresetCommand.Execute(null);
                break;
            case "section.closed":
                await shell.ShowEditorCommand.ExecuteAsync();
                editor.SwitchToClosedPresetCommand.Execute(null);
                break;
            case "section.custom":
                await shell.ShowEditorCommand.ExecuteAsync();
                editor.SwitchToCustomSectionCommand.Execute(null);
                break;
            case "section.meshEdit":
                await shell.ShowEditorCommand.ExecuteAsync();
                editor.IsMeshEditing = !editor.IsMeshEditing;
                break;
            case "section.meshRestore":
                editor.RestoreMeshDefaultsCommand.Execute(null);
                break;
            case "view.zoomIn":
                editor.ZoomInCanvasCommand.Execute(null);
                break;
            case "view.zoomOut":
                editor.ZoomOutCanvasCommand.Execute(null);
                break;
            case "view.fit":
                FitActiveWorkspaceView(shell);
                break;
            case "view.grid":
                editor.ShowGrid = !editor.ShowGrid;
                break;
            case "view.nodes":
                editor.ShowNodeIds = !editor.ShowNodeIds;
                break;
            case "view.strips":
                editor.ShowStripIds = !editor.ShowStripIds;
                break;
            case "view.dims":
                editor.ShowCentroidAndDims = !editor.ShowCentroidAndDims;
                break;
            case "view.stress":
                editor.ShowStressPreview = !editor.ShowStressPreview;
                break;
            case "analysis.run":
                await RunProductAnalysisAsync(shell);
                break;
            case "analysis.cancel":
                editor.InternalAnalysis.CancelInternalAnalysis();
                break;
            case "analysis.batch":
                OpenBatchWindow(shell);
                break;
            case "analysis.details":
                await OpenCalculationDetailsAsync(shell);
                break;
            case "result.curves":
                await shell.ShowCurvesCommand.ExecuteAsync();
                break;
            case "result.mode3d":
                await shell.ShowMode3DCommand.ExecuteAsync();
                break;
            case "result.exportCsv":
                await shell.ShowCurvesCommand.ExecuteAsync();
                if (shell.ActiveHostedControl is CurvesWorkspaceView cvCsv)
                {
                    await cvCsv.TriggerExportCsvPickerAsync();
                }
                break;
            case "result.exportPng":
                if (shell.IsMode3DSlotActive && shell.ActiveHostedControl is Mode3DWorkspaceView mv)
                {
                    try { _ = mv.ExportViewportPng(); } catch { }
                }
                else
                {
                    await shell.ShowCurvesCommand.ExecuteAsync();
                    if (shell.ActiveHostedControl is CurvesWorkspaceView cvPng)
                    {
                        await cvPng.TriggerExportPngPickerAsync();
                    }
                }
                break;
        }
    }

    private void UpdateQuickControlsAndStatusIndicator()
    {
        if (_boundShell is not { } shell) return;
        bool isEn = shell.IsEnglish;

        // Language quick toggle
        QuickLanguageLabel.Text = isEn ? "中文" : "EN";
        RichToolTipBuilder.Apply(QuickLanguageButton,
            isEn ? "Switch to Chinese (简体中文)" : "切换到英文 (English)",
            description: isEn ? "Switch interface language without altering model data." : "切换界面语言，保留当前模型与计算结果。");

        // Theme quick toggle
        bool isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        if (Application.Current is { } app &&
            app.TryFindResource(isDark ? "Icon.Sun" : "Icon.Moon", app.ActualThemeVariant, out object? res) &&
            res is Geometry geom)
        {
            QuickThemeIcon.Data = geom;
        }
        RichToolTipBuilder.Apply(QuickThemeButton,
            isDark ? (isEn ? "Switch to Light Theme" : "切换为浅色主题") : (isEn ? "Switch to Dark Theme" : "切换为深色主题"),
            description: isEn ? "Toggle between light and dark color schemes." : "在浅色与深色工程界面主题间快速切换。");

        RichToolTipBuilder.Apply(CustomizeToolbarButton,
            isEn ? "Customize Toolbar" : "自定义工具栏",
            description: isEn ? "Configure visible tool groups, command order, and icon size." : "配置工具分组、命令顺序、图标尺寸与显示方式。");

        RichToolTipBuilder.Apply(MinimizeButton, isEn ? "Minimize" : "最小化");
        RichToolTipBuilder.Apply(CloseButton, isEn ? "Close" : "关闭");

        // Status dot & order limit color
        string dotBrushKey = shell.IsCalculationRunning ? "AccentBrush"
            : shell.IsStatusOrderExceeded || !shell.Editor.IsInputValid ? "DangerBrush"
            : shell.IsResultStale ? "WarningBrush"
            : "SuccessBrush";
        StatusDot.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, StatusDot.GetResourceObservable(dotBrushKey));

        StatusOrderBlock.Bind(TextBlock.ForegroundProperty,
            StatusOrderBlock.GetResourceObservable(shell.IsStatusOrderExceeded ? "DangerBrush" : "TextSecondaryBrush"));
    }

    #endregion

    #region Global Keyboard Shortcuts

    public bool TryHandleGlobalShortcut(KeyEventArgs e, bool isTextEditing)
    {
        if (_boundShell is not { } shell) return false;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrl && !shift && e.Key == Key.N) { _ = shell.FileNewCommand.ExecuteAsync(); return true; }
        if (ctrl && !shift && e.Key == Key.O) { _ = RunFileDialogAsync("Open"); return true; }
        if (ctrl && !shift && e.Key == Key.S) { _ = RunFileDialogAsync("Save"); return true; }
        if (ctrl && shift && e.Key == Key.S) { _ = RunFileDialogAsync("SaveAs"); return true; }
        if (ctrl && e.Key == Key.D1) { _ = shell.ShowEditorCommand.ExecuteAsync(); return true; }
        if (ctrl && e.Key == Key.D2) { _ = shell.ShowCurvesCommand.ExecuteAsync(); return true; }
        if (ctrl && e.Key == Key.D3) { _ = shell.ShowMode3DCommand.ExecuteAsync(); return true; }
        if (e.Key == Key.F5 && !shift) { _ = RunProductAnalysisAsync(shell); return true; }
        if (e.Key == Key.F5 && shift) { shell.Editor.InternalAnalysis.CancelInternalAnalysis(); return true; }
        if (e.Key == Key.F1) { _ = OpenShortcutsAsync(shell); return true; }

        if (isTextEditing) return false;

        if (ctrl && !shift && e.Key == Key.Z && shell.Editor.UndoMeshEditCommand.CanExecute(null))
        {
            shell.Editor.UndoMeshEditCommand.Execute(null);
            return true;
        }
        if (ctrl && !shift && e.Key == Key.Y && shell.Editor.RedoMeshEditCommand.CanExecute(null))
        {
            shell.Editor.RedoMeshEditCommand.Execute(null);
            return true;
        }
        if (e.Key == Key.Delete)
        {
            DeleteSelectedCustomEntity(shell);
            return true;
        }
        if (e.Key == Key.F && !ctrl && !shift)
        {
            FitActiveWorkspaceView(shell);
            return true;
        }
        if (e.Key == Key.Escape)
        {
            if (shell.Editor.IsMeshEditing) shell.Editor.IsMeshEditing = false;
            else shell.Editor.ActiveCanvasTool = Editor.SectionCanvasTool.Select;
            return true;
        }

        return false;
    }

    private static void FitActiveWorkspaceView(ShellViewModel shell)
    {
        if (shell.IsEditorSlotActive)
        {
            shell.Editor.FitCanvasCommand.Execute(null);
        }
        else if (shell.IsCurvesSlotActive && shell.ActiveHostedControl is CurvesWorkspaceView cv)
        {
            cv.ViewModel?.ResetView();
        }
        else if (shell.IsMode3DSlotActive && shell.ActiveHostedControl is Mode3DWorkspaceView mv)
        {
            mv.Viewport.ResetView();
        }
    }

    private static void DeleteSelectedCustomEntity(ShellViewModel shell)
    {
        if (!shell.IsEditorInteractive || !shell.Editor.IsCustomSectionMode) return;
        if (shell.Editor.SelectedNodeId is int nodeId)
        {
            shell.Editor.HandleCanvasCustomNodeDeleteRequested(nodeId);
        }
        else if (shell.Editor.SelectedStripId is int stripId)
        {
            shell.Editor.HandleCanvasCustomStripDeleteRequested(stripId);
        }
    }

    #endregion

    #region Menu & Dialog Handlers

    private async void OnQuickThemeToggle(object? sender, RoutedEventArgs e)
    {
        if (_boundShell is not { } shell) return;
        bool isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        await (isDark ? shell.SetThemeLightCommand : shell.SetThemeDarkCommand).ExecuteAsync();
    }

    private async void OnCustomizeToolbar(object? sender, RoutedEventArgs e)
    {
        if (_boundShell is not { } shell || TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new ToolbarCustomizeWindow(shell.ToolbarConfiguration, shell.IsEnglish);
        await dlg.ShowDialog(owner);
        if (dlg.ResultConfiguration is { } updated)
        {
            shell.UpdateToolbarConfiguration(updated);
        }
    }

    private async void OnCalculationDetails(object? sender, RoutedEventArgs e)
    {
        if (_boundShell is { } shell)
        {
            await OpenCalculationDetailsAsync(shell);
        }
    }

    private async Task OpenCalculationDetailsAsync(ShellViewModel shell)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        await new CalculationDetailsWindow(shell).ShowDialog(owner);
    }

    private async void OnProjectProperties(object? sender, RoutedEventArgs e)
    {
        if (_boundShell is not { } shell || TopLevel.GetTopLevel(this) is not Window owner) return;
        await new ProjectPropertiesWindow(shell).ShowDialog(owner);
    }

    private async void OnShowShortcuts(object? sender, RoutedEventArgs e)
    {
        if (_boundShell is { } shell)
        {
            await OpenShortcutsAsync(shell);
        }
    }

    private async Task OpenShortcutsAsync(ShellViewModel shell)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        await new ShortcutsWindow(shell.IsEnglish).ShowDialog(owner);
    }

    private void OnResetDefaultLayout(object? sender, RoutedEventArgs e)
    {
        _boundShell?.ResetDefaultLayout();
    }

    private void OnDeleteSelected(object? sender, RoutedEventArgs e)
    {
        if (_boundShell is { } shell)
        {
            DeleteSelectedCustomEntity(shell);
        }
    }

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
            Title = shell.OpenLogText,
            SizeToContent = SizeToContent.WidthAndHeight,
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
        if (DataContext is ShellViewModel shell)
        {
            await RunProductAnalysisAsync(shell);
        }
    }

    private static async Task RunProductAnalysisAsync(ShellViewModel shell)
    {
        var analysis = shell.Editor.InternalAnalysis;
        if (analysis.CanRunInternalAnalysis)
        {
            await analysis.RunInternalAnalysisAsync();
        }
    }

    private void OnControlledBatch(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
        {
            OpenBatchWindow(shell);
        }
    }

    private void OpenBatchWindow(ShellViewModel shell)
    {
        if (_batchRunner is not { } runner || TopLevel.GetTopLevel(this) is not Window owner) return;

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

    private async void OnFileAction(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string tag })
        {
            await RunFileDialogAsync(tag);
        }
    }

    private async Task RunFileDialogAsync(string actionTag)
    {
        if (DataContext is not ShellViewModel vm || TopLevel.GetTopLevel(this) is not { } window) return;
        var files = window.StorageProvider;
        switch (actionTag)
        {
            case "Recent":
                var recent = await vm.Workspace.StoragePort.GetRecentProjectsAsync();
                var entries = recent.Value?.Select(v =>
                {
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
                var save = await files.SaveFilePickerAsync(new()
                {
                    FileTypeChoices = [ProjectFile],
                    DefaultExtension = "animusphere",
                    ShowOverwritePrompt = true
                });
                if (save?.TryGetLocalPath() is { } target)
                    await vm.FileSaveAsCommand.ExecuteAsync(target);
                break;
        }
    }

    #endregion
}
