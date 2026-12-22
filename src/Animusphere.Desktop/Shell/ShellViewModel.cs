using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Controls;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Shell.Commands;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Shell.Localization;
using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Shell.Theme;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Shell;

public sealed class ShellAsyncCommand : ICommand
{
    private readonly Func<object?, Task> _executeAsync;
    private readonly Func<object?, bool>? _canExecute;

    public ShellAsyncCommand(Func<object?, Task> executeAsync, Func<object?, bool>? canExecute = null)
    {
        ArgumentNullException.ThrowIfNull(executeAsync);
        _executeAsync = executeAsync;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        await ExecuteAsync(parameter);
    }

    public Task ExecuteAsync(object? parameter = null) => _executeAsync(parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public enum ShellStatusSeverity
{
    Normal = 0,
    Accent = 1,
    Warning = 2,
    Error = 3
}

public sealed record ShellDiagnosticLogEntry(
    string TimestampUtc,
    string SeverityBadge,
    string Code,
    string Message)
{
    public string SummaryLine => $"[{TimestampUtc}] [{SeverityBadge}] {Code}: {Message}";
}

public sealed record ShellModuleTabItem(
    ShellModuleSlot Slot,
    string Title,
    string AvailabilityLabel,
    ModuleAvailabilityState Availability,
    bool IsSelected)
{
    public string TabCaption => Availability == ModuleAvailabilityState.Available
        ? Title
        : $"{Title} [{AvailabilityLabel}]";
}

/// <summary>
/// Root ViewModel for the Alpha 2 single-window desktop Shell.
/// Coordinates single active project workspace, view hosting, menu/toolbar command routing,
/// live bilingual localization (zh-CN / en), theme switching, settings persistence,
/// unavailable module presentation, and permanent multi-entry FSM solver locking.
/// </summary>
public sealed class ShellViewModel : ObservableEditorObject, IDisposable
{
    private readonly IActiveProjectWorkspace _workspace;
    private readonly IShellCommandRouter _commandRouter;
    private readonly IShellModuleHostRegistry _hostRegistry;
    private readonly IShellLocalizationService _localization;
    private readonly IShellThemeService _themeService;
    private readonly IShellSettingsStore _settingsStore;
    private readonly IUiPreferencesStore _uiPreferencesStore;

    private ShellSettings _currentSettings;
    private ToolbarConfiguration _toolbarConfiguration;
    private WorkspaceLayoutSettings _layoutSettings;
    private ShellModuleSlot _activeSlot = ShellModuleSlot.Editor;
    private Control? _activeHostedControl;
    private ShellModuleSlotDescriptor _activeSlotDescriptor;
    private string _lastFeedbackMessage = string.Empty;
    private string? _transientNoticeText;
    private ShellStatusSeverity _transientNoticeSeverity = ShellStatusSeverity.Normal;
    private bool _disposed;

    public ShellViewModel(
        IActiveProjectWorkspace workspace,
        IShellCommandRouter commandRouter,
        IShellModuleHostRegistry hostRegistry,
        IShellLocalizationService localization,
        IShellThemeService themeService,
        IShellSettingsStore settingsStore,
        IUiPreferencesStore? uiPreferencesStore = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(commandRouter);
        ArgumentNullException.ThrowIfNull(hostRegistry);
        ArgumentNullException.ThrowIfNull(localization);
        ArgumentNullException.ThrowIfNull(themeService);
        ArgumentNullException.ThrowIfNull(settingsStore);

        _workspace = workspace;
        _commandRouter = commandRouter;
        _hostRegistry = hostRegistry;
        _localization = localization;
        _themeService = themeService;
        _settingsStore = settingsStore;
        _uiPreferencesStore = uiPreferencesStore ?? new JsonUiPreferencesStore();

        UiPreferencesSnapshot uiPrefs = _uiPreferencesStore.Load();
        _toolbarConfiguration = uiPrefs.Toolbar;
        _layoutSettings = uiPrefs.Layout;

        // Load persisted preferences (language + theme only; never unlocks solver).
        ShellSettingsLoadResult loaded = _settingsStore.Load();
        _currentSettings = loaded.Settings;
        _localization.TrySetCulture(_currentSettings.LanguageCode);
        _themeService.SetTheme(_currentSettings.Theme);

        foreach (Diagnostic d in loaded.Diagnostics)
        {
            AppendLog(d.Severity, d.Code, d.Reason);
        }

        RegisterAllCommands();

        // Bindable menu & toolbar commands (explicitly tagged with invocation origin for multi-entry lock).
        FileNewCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.FileNew));
        FileOpenCommand = new ShellAsyncCommand(p => _commandRouter.ExecuteAsync(ShellCommandId.FileOpen, p));
        FileSaveCommand = new ShellAsyncCommand(p => _commandRouter.ExecuteAsync(ShellCommandId.FileSave, p));
        FileSaveAsCommand = new ShellAsyncCommand(p => _commandRouter.ExecuteAsync(ShellCommandId.FileSaveAs, p));
        FileCloseCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.FileClose));
        FileExitCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.FileExit));

        ReferenceImportCommand = new ShellAsyncCommand(p => _commandRouter.ExecuteAsync(ShellCommandId.ReferenceImport, p));
        ReferenceReloadCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.ReferenceReload), _ => _workspace.IsReadOnlyReference);
        ReferenceCopyToEditableCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.ReferenceCopyToEditable), _ => CanCopyReference);

        ShowEditorCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.ViewShowEditor));
        ShowCurvesCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.ViewShowCurves));
        ShowMode3DCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.ViewShowMode3D));
        ShowReferenceCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.ViewShowReference));
        ShowDiagnosticsCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.ViewShowDiagnostics));

        MenuRunSingleAnalysisCommand = new ShellAsyncCommand(
            _ => _commandRouter.ExecuteAsync(ShellCommandId.AnalysisRunSingle, invocationOrigin: AnalysisInvocationOrigin.MenuCommand),
            _ => _commandRouter.CanExecute(ShellCommandId.AnalysisRunSingle));
        MenuRunBatchAnalysisCommand = new ShellAsyncCommand(
            _ => _commandRouter.ExecuteAsync(ShellCommandId.AnalysisRunBatch, invocationOrigin: AnalysisInvocationOrigin.MenuCommand),
            _ => _commandRouter.CanExecute(ShellCommandId.AnalysisRunBatch));
        ToolbarRunSingleAnalysisCommand = new ShellAsyncCommand(
            _ => _commandRouter.ExecuteAsync(ShellCommandId.AnalysisRunSingle, invocationOrigin: AnalysisInvocationOrigin.ToolbarButton),
            _ => _commandRouter.CanExecute(ShellCommandId.AnalysisRunSingle));
        ToolbarRunBatchAnalysisCommand = new ShellAsyncCommand(
            _ => _commandRouter.ExecuteAsync(ShellCommandId.AnalysisRunBatch, invocationOrigin: AnalysisInvocationOrigin.ToolbarButton),
            _ => _commandRouter.CanExecute(ShellCommandId.AnalysisRunBatch));
        InspectCapabilitiesCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.AnalysisInspectCapabilities));

        SetLanguageZhCnCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.PreferencesSetLanguageZhCn));
        SetLanguageEnCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.PreferencesSetLanguageEn));
        ToggleLanguageCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.PreferencesToggleLanguage));
        SetThemeLightCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.PreferencesSetThemeLight));
        SetThemeDarkCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.PreferencesSetThemeDark));
        SetThemeSystemCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.PreferencesSetThemeSystem));

        ClearSelectionCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.WorkspaceClearSelection), _ => _workspace.ActiveSelection is not null);
        CancelActiveOperationsCommand = new ShellAsyncCommand(_ => _commandRouter.ExecuteAsync(ShellCommandId.WorkspaceCancelActiveOperations));

        _activeSlotDescriptor = _hostRegistry.GetSlotDescriptor(_activeSlot);
        _activeHostedControl = _hostRegistry.TryResolveView(_activeSlot);

        _workspace.WorkspaceChanged += OnWorkspaceChanged;
        _workspace.SelectionChanged += OnSelectionChanged;
        _workspace.Editor.PropertyChanged += OnEditorPropertyChanged;
        _workspace.Editor.InternalAnalysis.PropertyChanged += OnAnalysisPropertyChanged;
        _localization.CultureChanged += OnCultureChanged;
        _themeService.ThemeChanged += OnThemeChanged;
        _commandRouter.CommandExecuted += OnCommandExecuted;

        RefreshCollectionsAndDerivedState();
    }

    public event EventHandler? ExitApproved;
    public event EventHandler? UiPreferencesChanged;

    public IActiveProjectWorkspace Workspace => _workspace;
    public DesktopEditorViewModel Editor => _workspace.Editor;
    public IUiPreferencesStore UiPreferencesStore => _uiPreferencesStore;
    public ToolbarConfiguration ToolbarConfiguration => _toolbarConfiguration;
    public WorkspaceLayoutSettings LayoutSettings => _layoutSettings;

    public bool IsEnglish => _localization.CurrentCultureCode == ShellStringResources.En;

    public bool ShowToolbar
    {
        get => _layoutSettings.ShowToolbar;
        set
        {
            if (_layoutSettings.ShowToolbar != value)
            {
                _layoutSettings = _layoutSettings with { ShowToolbar = value };
                PersistUiPreferences();
            }
        }
    }

    public bool ShowStatusBar
    {
        get => _layoutSettings.ShowStatusBar;
        set
        {
            if (_layoutSettings.ShowStatusBar != value)
            {
                _layoutSettings = _layoutSettings with { ShowStatusBar = value };
                PersistUiPreferences();
            }
        }
    }

    public bool IsEditorLeftPanelVisible
    {
        get => _layoutSettings.IsEditorLeftPanelVisible;
        set
        {
            if (_layoutSettings.IsEditorLeftPanelVisible != value)
            {
                _layoutSettings = _layoutSettings with { IsEditorLeftPanelVisible = value };
                PersistUiPreferences();
            }
        }
    }

    public bool IsEditorRightPanelVisible
    {
        get => _layoutSettings.IsEditorRightPanelVisible;
        set
        {
            if (_layoutSettings.IsEditorRightPanelVisible != value)
            {
                _layoutSettings = _layoutSettings with { IsEditorRightPanelVisible = value };
                PersistUiPreferences();
            }
        }
    }

    public void UpdateToolbarConfiguration(ToolbarConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _toolbarConfiguration = configuration;
        PersistUiPreferences();
    }

    public void UpdateLayoutSettings(Func<WorkspaceLayoutSettings, WorkspaceLayoutSettings> updater)
    {
        ArgumentNullException.ThrowIfNull(updater);
        WorkspaceLayoutSettings next = updater(_layoutSettings);
        if (next != _layoutSettings)
        {
            _layoutSettings = next;
            PersistUiPreferences();
        }
    }

    public void ResetDefaultLayout()
    {
        _layoutSettings = WorkspaceLayoutSettings.Default;
        PersistUiPreferences();
    }

    private void PersistUiPreferences()
    {
        bool saved = _uiPreferencesStore.Save(new UiPreferencesSnapshot(_toolbarConfiguration, _layoutSettings));
        if (!saved)
        {
            string reason = string.IsNullOrWhiteSpace(_uiPreferencesStore.LastSaveError)
                ? (_localization.CurrentCultureCode == ShellStringResources.En ? "Storage write failed" : "写入配置失败")
                : _uiPreferencesStore.LastSaveError!;
            PostStatusNotice(_localization.Format("shell.notice.prefsSaveFailedFormat", reason), ShellStatusSeverity.Warning);
        }

        OnPropertyChanged(nameof(ToolbarConfiguration));
        OnPropertyChanged(nameof(LayoutSettings));
        OnPropertyChanged(nameof(ShowToolbar));
        OnPropertyChanged(nameof(ShowStatusBar));
        OnPropertyChanged(nameof(IsEditorLeftPanelVisible));
        OnPropertyChanged(nameof(IsEditorRightPanelVisible));
        UiPreferencesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void PostStatusNotice(string message, ShellStatusSeverity severity = ShellStatusSeverity.Normal)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        _transientNoticeText = message.Trim();
        _transientNoticeSeverity = severity;
        DiagnosticSeverity logSeverity = severity switch
        {
            ShellStatusSeverity.Error => DiagnosticSeverity.Error,
            ShellStatusSeverity.Warning => DiagnosticSeverity.Warning,
            _ => DiagnosticSeverity.Info
        };
        AppendLog(logSeverity, "UI.NOTICE", _transientNoticeText);
        NotifyStatusPropertiesChanged();
    }

    public void ClearStatusNotice()
    {
        if (_transientNoticeText is null && _transientNoticeSeverity == ShellStatusSeverity.Normal)
        {
            return;
        }

        _transientNoticeText = null;
        _transientNoticeSeverity = ShellStatusSeverity.Normal;
        NotifyStatusPropertiesChanged();
    }

    // Unified Edit Command Scoping (shared by Menu, Toolbar, and Keyboard Shortcuts)
    public bool CanUndoInActiveContext => IsEditorSlotActive && IsEditorInteractive && _workspace.Editor.UndoMeshEditCommand.CanExecute(null);
    public bool CanRedoInActiveContext => IsEditorSlotActive && IsEditorInteractive && _workspace.Editor.RedoMeshEditCommand.CanExecute(null);
    public bool CanCopyToCustomInActiveContext => IsEditorSlotActive && IsEditorInteractive && _workspace.Editor.CopyPresetToCustomCommand.CanExecute(null);
    public bool CanDeleteSelectionInActiveContext =>
        IsEditorSlotActive &&
        IsEditorInteractive &&
        _workspace.Editor.IsCustomSectionMode &&
        (_workspace.Editor.SelectedNodeId.HasValue || _workspace.Editor.SelectedStripId.HasValue);

    public bool TryExecuteUndoInActiveContext()
    {
        if (!CanUndoInActiveContext)
        {
            return false;
        }

        _workspace.Editor.UndoMeshEditCommand.Execute(null);
        NotifyEditContextPropertiesChanged();
        return true;
    }

    public bool TryExecuteRedoInActiveContext()
    {
        if (!CanRedoInActiveContext)
        {
            return false;
        }

        _workspace.Editor.RedoMeshEditCommand.Execute(null);
        NotifyEditContextPropertiesChanged();
        return true;
    }

    public bool TryExecuteDeleteSelectionInActiveContext()
    {
        if (!CanDeleteSelectionInActiveContext)
        {
            return false;
        }

        if (_workspace.Editor.SelectedNodeId is int nodeId)
        {
            _workspace.Editor.HandleCanvasCustomNodeDeleteRequested(nodeId);
            NotifyEditContextPropertiesChanged();
            return true;
        }

        if (_workspace.Editor.SelectedStripId is int stripId)
        {
            _workspace.Editor.HandleCanvasCustomStripDeleteRequested(stripId);
            NotifyEditContextPropertiesChanged();
            return true;
        }

        return false;
    }

    // Clean Titlebar & Status Bar Properties
    public string ProjectDisplayName => _workspace.CurrentSnapshot.ProjectName;
    public bool IsProjectDirty => _workspace.CurrentSnapshot.IsDirty;
    public bool IsResultStale => _workspace.CurrentSnapshot.ActiveResult is not null && _workspace.CurrentSnapshot.ResultStaleness != ResultStalenessState.Current;
    public bool HasCurrentResult => _workspace.CurrentSnapshot.ActiveResult is not null && _workspace.CurrentSnapshot.ResultStaleness == ResultStalenessState.Current;
    public bool IsCalculationRunning => _workspace.Editor.InternalAnalysis.IsRunning;
    public bool IsCalculationFailed => !IsCalculationRunning && _workspace.Editor.InternalAnalysis.RunState == K2RunLifecycleState.Failed;
    public bool IsCalculationRejected => IsCalculationFailed && _workspace.Editor.InternalAnalysis.IsLastRunRejected;
    public bool IsCalculationCancelled => !IsCalculationRunning && _workspace.Editor.InternalAnalysis.RunState == K2RunLifecycleState.Cancelled;
    public string StaleBadgeText => _localization.GetString("shell.status.stale");
    public string StatusDetailsButtonText => _localization.GetString("shell.status.detailsBtn");

    public bool HasActionableStatusDetails =>
        IsCalculationFailed ||
        IsCalculationCancelled ||
        IsStatusOrderExceeded ||
        !_workspace.Editor.IsInputValid ||
        (_transientNoticeSeverity == ShellStatusSeverity.Error && !string.IsNullOrWhiteSpace(_transientNoticeText));

    public ShellStatusSeverity StatusSeverity
    {
        get
        {
            if (IsCalculationRunning)
                return ShellStatusSeverity.Accent;
            if (IsCalculationFailed)
                return ShellStatusSeverity.Error;
            if (IsCalculationCancelled)
                return ShellStatusSeverity.Warning;
            if (!string.IsNullOrWhiteSpace(_transientNoticeText))
                return _transientNoticeSeverity;
            if (IsStatusOrderExceeded || !_workspace.Editor.IsInputValid)
                return ShellStatusSeverity.Error;
            if (IsResultStale)
                return ShellStatusSeverity.Warning;
            return ShellStatusSeverity.Normal;
        }
    }

    public string CleanStatusText
    {
        get
        {
            if (IsCalculationRunning)
                return $"{_localization.GetString("shell.status.running")} {_workspace.Editor.InternalAnalysis.ProgressPercent:F0}%";
            if (IsCalculationFailed)
            {
                string reason = _workspace.Editor.InternalAnalysis.LastFailureReason;
                bool hasPriorResult = _workspace.CurrentSnapshot.ActiveResult is not null;
                string key = IsCalculationRejected
                    ? (hasPriorResult ? "shell.status.rejectedKeepPriorFormat" : "shell.status.rejectedFormat")
                    : (hasPriorResult ? "shell.status.failedKeepPriorFormat" : "shell.status.failedFormat");
                return _localization.Format(key, reason);
            }
            if (IsCalculationCancelled)
            {
                bool hasPriorResult = _workspace.CurrentSnapshot.ActiveResult is not null;
                return _localization.GetString(hasPriorResult ? "shell.status.cancelledKeepPrior" : "shell.status.cancelled");
            }
            if (!string.IsNullOrWhiteSpace(_transientNoticeText))
                return _transientNoticeText!;
            if (_workspace.Editor.IsMeshEditing)
                return _workspace.Editor.MeshRegionSummary;
            if (_workspace.Editor.IsMatrixOrderExceeded)
                return _localization.GetString("shell.status.orderExceeded");
            if (!_workspace.Editor.IsInputValid)
                return _localization.GetString("shell.status.invalid");
            if (IsResultStale)
                return _localization.GetString("shell.status.stale");
            if (HasCurrentResult)
                return _localization.GetString("shell.status.completed");
            return _localization.GetString("shell.status.ready");
        }
    }

    public string StatusNodesText => _localization.Format("shell.status.nodesFormat", _workspace.Editor.ActiveNodeCount);
    public string StatusStripsText => _localization.Format("shell.status.stripsFormat", _workspace.Editor.ActiveStripCount);
    public string StatusOrderText => _localization.Format("shell.status.orderFormat", _workspace.Editor.ActiveMatrixOrder, DesktopEditorViewModel.MeshOrderLimit);
    public bool IsStatusOrderExceeded => _workspace.Editor.IsMatrixOrderExceeded;
    public string StatusUnitsText => "N · mm · MPa";

    // Additional Localized Menu Labels
    public string MenuFilePropertiesText => _localization.GetString("shell.menu.file.properties");
    public string MenuEditHeader => _localization.GetString("shell.menu.edit");
    public string MenuEditUndoText => _localization.GetString("shell.menu.edit.undo");
    public string MenuEditRedoText => _localization.GetString("shell.menu.edit.redo");
    public string MenuEditCopyCustomText => _localization.GetString("shell.menu.edit.copyCustom");
    public string MenuEditDeleteText => _localization.GetString("shell.menu.edit.delete");
    public string MenuToolsHeader => _localization.GetString("shell.menu.tools");
    public string MenuToolsCustomizeToolbarText => _localization.GetString("shell.menu.tools.customizeToolbar");
    public string MenuHelpHeader => _localization.GetString("shell.menu.help");
    public string MenuHelpShortcutsText => _localization.GetString("shell.menu.help.shortcuts");
    public string MenuHelpScopeText => _localization.GetString("shell.menu.help.scope");
    public string MenuViewToolbarText => _localization.GetString("shell.menu.view.toolbar");
    public string MenuViewLeftPanelText => _localization.GetString("shell.menu.view.leftPanel");
    public string MenuViewRightPanelText => _localization.GetString("shell.menu.view.rightPanel");
    public string MenuViewStatusBarText => _localization.GetString("shell.menu.view.statusBar");
    public string MenuViewDetailsText => _localization.GetString("shell.menu.view.details");
    public string MenuViewResetLayoutText => _localization.GetString("shell.menu.view.resetLayout");

    public bool IsThemeLightSelected => _themeService.CurrentTheme == ShellThemePreference.Light;
    public bool IsThemeDarkSelected => _themeService.CurrentTheme == ShellThemePreference.Dark;
    public bool IsThemeSystemSelected => _themeService.CurrentTheme == ShellThemePreference.System;
    public bool IsLanguageZhSelected => _localization.CurrentCultureCode == ShellStringResources.ZhCn;
    public bool IsLanguageEnSelected => _localization.CurrentCultureCode == ShellStringResources.En;
    public IShellCommandRouter CommandRouter => _commandRouter;
    public IShellModuleHostRegistry HostRegistry => _hostRegistry;
    public IShellLocalizationService Localization => _localization;
    public IShellThemeService ThemeService => _themeService;
    public IShellSettingsStore SettingsStore => _settingsStore;

    public ObservableCollection<ShellModuleTabItem> ModuleTabs { get; } = [];
    public ObservableCollection<ShellDiagnosticLogEntry> DiagnosticLog { get; } = [];
    public ObservableCollection<string> CapabilityConstraints { get; } = [];
    public ObservableCollection<string> CapabilityAttemptLines { get; } = [];

    // Commands
    public ShellAsyncCommand FileNewCommand { get; }
    public ShellAsyncCommand FileOpenCommand { get; }
    public ShellAsyncCommand FileSaveCommand { get; }
    public ShellAsyncCommand FileSaveAsCommand { get; }
    public ShellAsyncCommand FileCloseCommand { get; }
    public ShellAsyncCommand FileExitCommand { get; }
    public ShellAsyncCommand ReferenceImportCommand { get; }
    public ShellAsyncCommand ReferenceReloadCommand { get; }
    public ShellAsyncCommand ReferenceCopyToEditableCommand { get; }
    public ShellAsyncCommand ShowEditorCommand { get; }
    public ShellAsyncCommand ShowCurvesCommand { get; }
    public ShellAsyncCommand ShowMode3DCommand { get; }
    public ShellAsyncCommand ShowReferenceCommand { get; }
    public ShellAsyncCommand ShowDiagnosticsCommand { get; }
    public ShellAsyncCommand MenuRunSingleAnalysisCommand { get; }
    public ShellAsyncCommand MenuRunBatchAnalysisCommand { get; }
    public ShellAsyncCommand ToolbarRunSingleAnalysisCommand { get; }
    public ShellAsyncCommand ToolbarRunBatchAnalysisCommand { get; }
    public ShellAsyncCommand InspectCapabilitiesCommand { get; }
    public ShellAsyncCommand SetLanguageZhCnCommand { get; }
    public ShellAsyncCommand SetLanguageEnCommand { get; }
    public ShellAsyncCommand ToggleLanguageCommand { get; }
    public ShellAsyncCommand SetThemeLightCommand { get; }
    public ShellAsyncCommand SetThemeDarkCommand { get; }
    public ShellAsyncCommand SetThemeSystemCommand { get; }
    public ShellAsyncCommand ClearSelectionCommand { get; }
    public ShellAsyncCommand CancelActiveOperationsCommand { get; }

    // Active Host State
    public ShellModuleSlot ActiveSlot => _activeSlot;
    public Control? ActiveHostedControl => _activeHostedControl;
    public ShellModuleSlotDescriptor ActiveSlotDescriptor => _activeSlotDescriptor;

    public bool IsEditorSlotActive => _activeSlot == ShellModuleSlot.Editor;
    public bool IsCurvesSlotActive => _activeSlot == ShellModuleSlot.BucklingCurve;
    public bool IsMode3DSlotActive => _activeSlot == ShellModuleSlot.Mode3D;
    public bool IsReferenceSlotActive => _activeSlot == ShellModuleSlot.ReferenceInspector;
    public bool IsDiagnosticsSlotActive => _activeSlot == ShellModuleSlot.AnalysisDiagnostics;

    public bool CanCopyReference => IsReadOnlyReference && _workspace.ActiveResult?.Provenance.DatasetId != ReferenceData.TrustedFrozenManifestCatalog.OfficialDatasetId;
    public bool ShowHostedControl => (!IsEditorSlotActive || !IsReadOnlyReference || CanCopyReference) && !IsDiagnosticsSlotActive && _activeHostedControl is not null;
    public bool ShowUnavailableModuleCard => !IsDiagnosticsSlotActive && _activeHostedControl is null;

    public bool IsReadOnlyReference => _workspace.IsReadOnlyReference;
    public bool IsHostedControlInteractive => !IsEditorSlotActive || IsEditorInteractive;
    public string OpenLogText => _localization.CurrentCultureCode == "en" ? "Open calculation logs" : "打开计算日志文件夹";
    public string RecentText => _localization.CurrentCultureCode == "en" ? "Recent projects" : "最近工程";
    public bool IsEditorInteractive => !_workspace.IsReadOnlyReference;
    public bool IsAnalysisUnlocked => _workspace.AnalysisService.GetCapabilityReport().IsRunnable;

    // Window & Persistent Safety Strip
    public string WindowTitle
    {
        get
        {
            WorkspaceSnapshot snap = _workspace.CurrentSnapshot;
            string dirty = snap.IsDirty ? _localization.GetString("shell.app.dirtySuffix") : string.Empty;
            return _localization.Format("shell.app.title.format", snap.ProjectName, dirty);
        }
    }

    public string AboutText => _localization.GetString("about.title");
    public string AboutAnalysis => _localization.GetString("about.analysis");
    public string AboutScope => _localization.GetString("about.scope");
    public string AboutModes => _localization.GetString("about.modes");
    public string AboutClassification => _localization.GetString("about.classification");
    public string AboutDomain => _localization.GetString("about.domain");
    public string AboutProject => _localization.GetString("about.project");

    public string CompactProjectStatus
    {
        get
        {
            var snap = _workspace.CurrentSnapshot;
            string status = snap.ActiveResult is null ? "about.empty" :
                snap.ResultStaleness == ResultStalenessState.Current ? "about.current" : "about.stale";
            return $"{_localization.GetString(status)}  ·  {snap.ProjectName}{(snap.IsDirty ? " *" : "")}";
        }
    }

    public string LockBannerTitle => _localization.GetString("shell.banner.lockTitle");
    public string LockBannerDetail => _localization.GetString("shell.banner.lockDetail");
    public string ReadOnlyEditorBannerText => _localization.GetString("shell.banner.readonlyEditorNotice");

    public string ProjectSummaryBanner
    {
        get
        {
            WorkspaceSnapshot snap = _workspace.CurrentSnapshot;
            string access = snap.AccessMode == ProjectAccessMode.ReadOnlyReference
                ? _localization.GetString("shell.banner.access.readonlyReference")
                : _localization.GetString("shell.banner.access.editable");
            string dirty = snap.IsDirty
                ? _localization.GetString("shell.banner.dirty.modified")
                : _localization.GetString("shell.banner.dirty.clean");
            return _localization.Format("shell.banner.projectFormat", snap.ProjectName, access, snap.EditVersion, dirty);
        }
    }

    public string ProvenanceSummaryBanner
    {
        get
        {
            WorkspaceSnapshot snap = _workspace.CurrentSnapshot;
            string sourceText = FormatSourceKind(snap.ActiveResult?.Provenance.SourceKind ?? ResultSourceKind.None);
            if (snap.ActiveResult?.Provenance is { SourceKind: ResultSourceKind.ExternalImport, UnderlyingFrozenSourceKind: ResultSourceKind.FrozenMatlab } prov)
            {
                sourceText = $"{sourceText} [{prov.ImportChannel} -> FrozenMatlab]";
            }

            string stalenessText = snap.ActiveResult is null
                ? _localization.GetString("status.staleness.none")
                : snap.ResultStaleness == ResultStalenessState.Current
                    ? _localization.GetString("status.staleness.current")
                    : _localization.GetString("status.staleness.stale");

            return _localization.Format("shell.banner.provenanceFormat", sourceText, stalenessText);
        }
    }

    public string ClassificationSummaryBanner
    {
        get
        {
            WorkspaceResultDescriptor? result = _workspace.ActiveResult;
            ModeClassificationStatus status = result?.SummaryClassificationStatus ?? ModeClassificationStatus.Unclassified;
            string label = FormatClassificationStatus(status);
            if (!string.IsNullOrWhiteSpace(result?.ClassificationNotice))
            {
                label = $"{label} ({result.ClassificationNotice})";
            }

            return _localization.Format("shell.banner.classificationFormat", label);
        }
    }

    // Localized Menu & Toolbar Labels
    public string MenuFileHeader => _localization.GetString("shell.menu.file");
    public string MenuFileNewText => _localization.GetString("shell.menu.file.new");
    public string MenuFileOpenText => _localization.GetString("shell.menu.file.open");
    public string MenuFileSaveText => _localization.GetString("shell.menu.file.save");
    public string MenuFileSaveAsText => _localization.GetString("shell.menu.file.saveAs");
    public string MenuFileCloseText => _localization.GetString("shell.menu.file.close");
    public string MenuFileImportReferenceText => _localization.GetString("shell.menu.file.importReference");
    public string MenuFileReloadReferenceText => _localization.GetString("shell.menu.file.reloadReference");
    public string MenuFileCopyReferenceToEditableText => _localization.GetString("shell.menu.file.copyReferenceToEditable");
    public string MenuFileExitText => _localization.GetString("shell.menu.file.exit");

    public string MenuViewHeader => _localization.GetString("shell.menu.view");
    public string MenuViewEditorText => _localization.GetString("shell.menu.view.editor");
    public string MenuViewCurvesText => _localization.GetString("shell.menu.view.curves");
    public string MenuViewMode3DText => _localization.GetString("shell.menu.view.mode3d");
    public string MenuViewReferenceText => _localization.GetString("shell.menu.view.reference");
    public string MenuViewDiagnosticsText => _localization.GetString("shell.menu.view.diagnostics");

    public string MenuSectionHeader => _localization.GetString("shell.menu.section");
    public string MenuAnalysisHeader => _localization.GetString("shell.menu.analysis");
    public string MenuAnalysisRunSingleText => _localization.GetString("shell.menu.analysis.runSingle");
    public string MenuAnalysisRunBatchText => _localization.GetString("shell.menu.analysis.runBatch");
    public string MenuAnalysisCapabilitiesText => _localization.GetString("shell.menu.analysis.capabilities");

    public string MenuPreferencesHeader => _localization.GetString("shell.menu.preferences");
    public string MenuPreferencesLanguageHeader => _localization.GetString("shell.menu.preferences.language");
    public string MenuPreferencesZhCnText => _localization.GetString("shell.menu.preferences.language.zhCn");
    public string MenuPreferencesEnText => _localization.GetString("shell.menu.preferences.language.en");
    public string MenuPreferencesThemeHeader => _localization.GetString("shell.menu.preferences.theme");
    public string MenuPreferencesThemeLightText => _localization.GetString("shell.menu.preferences.theme.light");
    public string MenuPreferencesThemeDarkText => _localization.GetString("shell.menu.preferences.theme.dark");
    public string MenuPreferencesThemeSystemText => _localization.GetString("shell.menu.preferences.theme.system");

    public string ToolbarNewText => _localization.GetString("shell.toolbar.new");
    public string ToolbarOpenText => _localization.GetString("shell.toolbar.open");
    public string ToolbarSaveText => _localization.GetString("shell.toolbar.save");
    public string ToolbarCloseText => _localization.GetString("shell.toolbar.close");
    public string ToolbarImportRefText => _localization.GetString("shell.toolbar.importRef");
    public string ToolbarCopyEditableText => _localization.GetString("shell.toolbar.copyEditable");
    public string ToolbarRunSingleLockedText => _localization.GetString("shell.toolbar.runSingleLocked");
    public string ToolbarRunBatchLockedText => _localization.GetString("shell.toolbar.runBatchLocked");
    public string ToolbarCancelOpText => _localization.GetString("shell.toolbar.cancelOp");
    public string ToolbarToggleLanguageText => _localization.GetString("shell.toolbar.toggleLanguage");
    public string ToolbarThemeLightText => _localization.GetString("shell.toolbar.themeLight");
    public string ToolbarThemeDarkText => _localization.GetString("shell.toolbar.themeDark");
    public string ToolbarThemeSystemText => _localization.GetString("shell.toolbar.themeSystem");

    // Unavailable Module Card Properties
    public string UnavailableCardTitle => _localization.GetString("shell.module.unavailableTitle");
    public string UnavailableOwnerLine => $"{_localization.GetString("shell.module.ownerLabel")}{_activeSlotDescriptor.ModuleOwner}";
    public string UnavailablePortLine => $"{_localization.GetString("shell.module.portLabel")}{_activeSlotDescriptor.PortSignature}";
    public string UnavailableStatusLine => $"{_localization.GetString("shell.module.statusLabel")}{FormatAvailability(_activeSlotDescriptor.Availability)}";
    public string UnavailableReasonLine =>
        $"{_localization.GetString("shell.module.reasonLabel")}" +
        (_activeSlotDescriptor.UnavailableReasonKey is { } key ? _localization.GetString(key) : string.Empty);

    // Analysis Capability Diagnostics Properties
    public AnalysisCapabilityReport CapabilityReport => _workspace.AnalysisService.GetCapabilityReport();
    public string DiagnosticsHeaderText => _localization.GetString("shell.diag.header");
    public string DiagBackendIdLabel => $"{_localization.GetString("shell.diag.backendId")}: {CapabilityReport.BackendId}";
    public string DiagBackendVersionLabel => $"{_localization.GetString("shell.diag.backendVersion")}: {CapabilityReport.BackendVersion} ({ShortText(CapabilityReport.ImplementationHash, 12)})";
    public string DiagPlatformLabel => $"{_localization.GetString("shell.diag.platform")}: {CapabilityReport.RuntimePlatform} | {CapabilityReport.RuntimeIdentifier} ({CapabilityReport.ProcessArchitecture})";
    public string DiagRunnableLabel => $"{_localization.GetString("shell.diag.runnable")}: {FormatBool(CapabilityReport.IsRunnable)} — {CapabilityReport.AvailabilityStatus}";
    public string DiagSettingsUnlockLabel => $"{_localization.GetString("shell.diag.settingsUnlock")}: {FormatBool(CapabilityReport.CanBeUnlockedBySettings)}";
    public string DiagCertificationLabel => $"{_localization.GetString("shell.diag.certification")}: {CapabilityReport.CertificationStatus} — {CapabilityReport.CertificationSummary}";
    public string DiagConstraintsHeader => _localization.GetString("shell.diag.constraintsHeader");
    public string DiagAttemptsHeader => _localization.GetString("shell.diag.attemptsHeader");
    public string DiagLogHeader => _localization.GetString("shell.diag.logHeader");

    // Status Bar
    public string SelectionStatusBarText
    {
        get
        {
            ModeSelectionKey? sel = _workspace.ActiveSelection;
            if (sel is null)
            {
                return _localization.GetString("shell.statusbar.selectionNone");
            }

            return _localization.Format(
                "shell.statusbar.selectionFormat",
                sel.SourceKind,
                sel.DatasetId,
                sel.DisplayLengthOrdinal,
                sel.OriginalModeNumber,
                sel.ProjectVersion);
        }
    }

    public string HashStatusBarText
    {
        get
        {
            WorkspaceSnapshot snap = _workspace.CurrentSnapshot;
            if (IsReadOnlyReference && _workspace.ActiveResult is { } reference)
                return $"{reference.Provenance.DatasetId} · SHA-256 {ShortText(reference.Provenance.ResultDigestSha256, 12)}";
            return _localization.Format(
                "shell.statusbar.hashFormat",
                ShortText(snap.CurrentInputHash, 12),
                ShortText(snap.CurrentMeshHash, 12));
        }
    }

    public string StaleAsyncStatusBarText =>
        _localization.Format("shell.statusbar.staleAsyncFormat", _workspace.DiscardedStaleAsyncResultCount);

    public string PreferencesStatusBarText =>
        _localization.Format("shell.statusbar.prefFormat", _localization.CurrentCultureCode, _themeService.CurrentTheme);

    public string LastFeedbackMessage => _lastFeedbackMessage;

    public void SelectSlot(ShellModuleSlot slot)
    {
        if (!Enum.IsDefined(slot))
        {
            return;
        }

        _activeSlot = slot;
        _activeSlotDescriptor = _hostRegistry.GetSlotDescriptor(slot);
        _activeHostedControl = slot == ShellModuleSlot.AnalysisDiagnostics ? null : _hostRegistry.TryResolveView(slot);
        RefreshCollectionsAndDerivedState();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _workspace.WorkspaceChanged -= OnWorkspaceChanged;
        _workspace.SelectionChanged -= OnSelectionChanged;
        _workspace.Editor.PropertyChanged -= OnEditorPropertyChanged;
        _workspace.Editor.InternalAnalysis.PropertyChanged -= OnAnalysisPropertyChanged;
        _localization.CultureChanged -= OnCultureChanged;
        _themeService.ThemeChanged -= OnThemeChanged;
        _commandRouter.CommandExecuted -= OnCommandExecuted;
    }

    private void RegisterAllCommands()
    {
        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.FileNew, "shell.menu.file.new", false, false),
            async (param, ct) => ToCommandResult(ShellCommandId.FileNew, await _workspace.NewProjectAsync(param as string, ct)));

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.FileOpen, "shell.menu.file.open", false, false),
            async (param, ct) =>
            {
                string path = param as string ?? string.Empty;
                if (!_workspace.StoragePort.IsAvailable)
                {
                    var diag = Diagnostic.Create(
                        WorkspaceDiagnosticCodes.StoragePortUnavailable,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.Storage,
                        _localization.GetString(_workspace.StoragePort.UnavailableReasonKey));
                    return new ShellCommandExecutionResult(
                        ShellCommandId.FileOpen,
                        ExecutionStatus.Failed,
                        WorkspaceDiagnosticCodes.StoragePortUnavailable,
                        _localization.Format("shell.command.moduleUnavailable", WorkspaceDiagnosticCodes.StoragePortUnavailable),
                        [diag]);
                }

                return ToCommandResult(ShellCommandId.FileOpen, await _workspace.OpenProjectAsync(path, ct));
            });

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.FileSave, "shell.menu.file.save", false, false),
            async (param, ct) =>
            {
                if (!_workspace.StoragePort.IsAvailable)
                {
                    var diag = Diagnostic.Create(
                        WorkspaceDiagnosticCodes.StoragePortUnavailable,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.Storage,
                        _localization.GetString(_workspace.StoragePort.UnavailableReasonKey));
                    return new ShellCommandExecutionResult(
                        ShellCommandId.FileSave,
                        ExecutionStatus.Failed,
                        WorkspaceDiagnosticCodes.StoragePortUnavailable,
                        _localization.Format("shell.command.moduleUnavailable", WorkspaceDiagnosticCodes.StoragePortUnavailable),
                        [diag]);
                }

                return ToCommandResult(ShellCommandId.FileSave, await _workspace.SaveProjectAsync(param as string, true, ct));
            });

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.FileSaveAs, "shell.menu.file.saveAs", false, false),
            async (param, ct) =>
            {
                if (!_workspace.StoragePort.IsAvailable)
                {
                    var diag = Diagnostic.Create(
                        WorkspaceDiagnosticCodes.StoragePortUnavailable,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.Storage,
                        _localization.GetString(_workspace.StoragePort.UnavailableReasonKey));
                    return new ShellCommandExecutionResult(
                        ShellCommandId.FileSaveAs,
                        ExecutionStatus.Failed,
                        WorkspaceDiagnosticCodes.StoragePortUnavailable,
                        _localization.Format("shell.command.moduleUnavailable", WorkspaceDiagnosticCodes.StoragePortUnavailable),
                        [diag]);
                }

                return ToCommandResult(ShellCommandId.FileSaveAs, await _workspace.SaveProjectAsync(param as string, true, ct));
            });

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.FileClose, "shell.menu.file.close", false, false),
            async (_, ct) => ToCommandResult(ShellCommandId.FileClose, await _workspace.CloseProjectAsync(ct)));

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.FileExit, "shell.menu.file.exit", false, false),
            async (_, ct) =>
            {
                ProjectTransitionResult result = await _workspace.RequestExitAsync(ct);
                if (result.IsSuccess)
                {
                    ExitApproved?.Invoke(this, EventArgs.Empty);
                }

                return ToCommandResult(ShellCommandId.FileExit, result);
            });

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.ReferenceImport, "shell.menu.file.importReference", false, false),
            async (param, ct) =>
            {
                if (!_workspace.ReferenceDataPort.IsAvailable)
                {
                    SelectSlot(ShellModuleSlot.ReferenceInspector);
                    var diag = Diagnostic.Create(
                        WorkspaceDiagnosticCodes.ReferencePortUnavailable,
                        DiagnosticSeverity.Warning,
                        AnalysisStage.Storage,
                        _localization.GetString(_workspace.ReferenceDataPort.UnavailableReasonKey));
                    return new ShellCommandExecutionResult(
                        ShellCommandId.ReferenceImport,
                        ExecutionStatus.Failed,
                        WorkspaceDiagnosticCodes.ReferencePortUnavailable,
                        _localization.Format("shell.command.moduleUnavailable", WorkspaceDiagnosticCodes.ReferencePortUnavailable),
                        [diag]);
                }

                return ToCommandResult(ShellCommandId.ReferenceImport, await _workspace.ImportReferenceAsync(param as string ?? string.Empty, ct));
            });

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.ReferenceReload, "shell.menu.file.reloadReference", false, false),
            async (_, ct) => ToCommandResult(ShellCommandId.ReferenceReload, await _workspace.ReloadReferenceAsync(ct)),
            _ => _workspace.IsReadOnlyReference);

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.ReferenceCopyToEditable, "shell.menu.file.copyReferenceToEditable", false, false),
            (param, _) => Task.FromResult(ToCommandResult(ShellCommandId.ReferenceCopyToEditable, _workspace.CopyReferenceToEditableProject(param as string))),
            _ => CanCopyReference);

        // View navigation commands
        RegisterViewCommand(ShellCommandId.ViewShowEditor, "shell.menu.view.editor", ShellModuleSlot.Editor);
        RegisterViewCommand(ShellCommandId.ViewShowCurves, "shell.menu.view.curves", ShellModuleSlot.BucklingCurve);
        RegisterViewCommand(ShellCommandId.ViewShowMode3D, "shell.menu.view.mode3d", ShellModuleSlot.Mode3D);
        RegisterViewCommand(ShellCommandId.ViewShowReference, "shell.menu.view.reference", ShellModuleSlot.ReferenceInspector);
        RegisterViewCommand(ShellCommandId.ViewShowDiagnostics, "shell.menu.view.diagnostics", ShellModuleSlot.AnalysisDiagnostics);

        // Analysis commands (permanently locked in Alpha 2)
        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.AnalysisRunSingle, "shell.menu.analysis.runSingle", IsAnalysisCommand: true, IsPermanentlyLocked: true),
            (_, _) => Task.FromResult(CreateLockedCommandResult(ShellCommandId.AnalysisRunSingle)),
            _ => false);

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.AnalysisRunBatch, "shell.menu.analysis.runBatch", IsAnalysisCommand: true, IsPermanentlyLocked: true),
            (_, _) => Task.FromResult(CreateLockedCommandResult(ShellCommandId.AnalysisRunBatch)),
            _ => false);

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.AnalysisInspectCapabilities, "shell.menu.analysis.capabilities", false, false),
            (_, _) =>
            {
                SelectSlot(ShellModuleSlot.AnalysisDiagnostics);
                return Task.FromResult(new ShellCommandExecutionResult(
                    ShellCommandId.AnalysisInspectCapabilities,
                    ExecutionStatus.Completed,
                    null,
                    _localization.GetString("shell.diag.header"),
                    []));
            });

        // Preferences: language & theme (persisted atomically; never reconstructs workspace/editor)
        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.PreferencesSetLanguageZhCn, "shell.menu.preferences.language.zhCn", false, false),
            (_, _) => Task.FromResult(ApplyLanguage(ShellCommandId.PreferencesSetLanguageZhCn, ShellStringResources.ZhCn)));

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.PreferencesSetLanguageEn, "shell.menu.preferences.language.en", false, false),
            (_, _) => Task.FromResult(ApplyLanguage(ShellCommandId.PreferencesSetLanguageEn, ShellStringResources.En)));

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.PreferencesToggleLanguage, "shell.toolbar.toggleLanguage", false, false),
            (_, _) =>
            {
                string next = string.Equals(_localization.CurrentCultureCode, ShellStringResources.ZhCn, StringComparison.Ordinal)
                    ? ShellStringResources.En
                    : ShellStringResources.ZhCn;
                return Task.FromResult(ApplyLanguage(ShellCommandId.PreferencesToggleLanguage, next));
            });

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.PreferencesSetThemeLight, "shell.menu.preferences.theme.light", false, false),
            (_, _) => Task.FromResult(ApplyTheme(ShellCommandId.PreferencesSetThemeLight, ShellThemePreference.Light)));

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.PreferencesSetThemeDark, "shell.menu.preferences.theme.dark", false, false),
            (_, _) => Task.FromResult(ApplyTheme(ShellCommandId.PreferencesSetThemeDark, ShellThemePreference.Dark)));

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.PreferencesSetThemeSystem, "shell.menu.preferences.theme.system", false, false),
            (_, _) => Task.FromResult(ApplyTheme(ShellCommandId.PreferencesSetThemeSystem, ShellThemePreference.System)));

        // Workspace control commands
        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.WorkspaceClearSelection, "shell.command.selectionCleared", false, false),
            (_, _) =>
            {
                _workspace.ClearSelection("Cleared via Shell command.");
                return Task.FromResult(new ShellCommandExecutionResult(
                    ShellCommandId.WorkspaceClearSelection,
                    ExecutionStatus.Completed,
                    null,
                    _localization.GetString("shell.command.selectionCleared"),
                    []));
            });

        _commandRouter.Register(
            new ShellCommandDescriptor(ShellCommandId.WorkspaceCancelActiveOperations, "shell.toolbar.cancelOp", false, false),
            (_, _) =>
            {
                _workspace.CancelActiveOperations("Cancelled via Shell toolbar/command.");
                return Task.FromResult(new ShellCommandExecutionResult(
                    ShellCommandId.WorkspaceCancelActiveOperations,
                    ExecutionStatus.Completed,
                    WorkspaceDiagnosticCodes.AsyncOperationCancelled,
                    _localization.GetString("shell.command.cancelledOps"),
                    []));
            });
    }

    private void RegisterViewCommand(ShellCommandId id, string titleKey, ShellModuleSlot slot)
    {
        _commandRouter.Register(
            new ShellCommandDescriptor(id, titleKey, false, false),
            (_, _) =>
            {
                SelectSlot(slot);
                return Task.FromResult(new ShellCommandExecutionResult(
                    id,
                    ExecutionStatus.Completed,
                    null,
                    _localization.GetString(titleKey),
                    []));
            });
    }

    private ShellCommandExecutionResult ApplyLanguage(ShellCommandId commandId, string cultureCode)
    {
        _localization.TrySetCulture(cultureCode);
        _currentSettings = _currentSettings with { LanguageCode = _localization.CurrentCultureCode };
        OperationResult<ShellSettings> saveResult = _settingsStore.Save(_currentSettings);
        return new ShellCommandExecutionResult(
            commandId,
            ExecutionStatus.Completed,
            saveResult.IsSuccess ? null : WorkspaceDiagnosticCodes.SettingsSaveFailed,
            _localization.Format("shell.command.languageSwitched", _localization.CurrentCultureCode),
            saveResult.Diagnostics);
    }

    private ShellCommandExecutionResult ApplyTheme(ShellCommandId commandId, ShellThemePreference theme)
    {
        _themeService.SetTheme(theme);
        _currentSettings = _currentSettings with { Theme = _themeService.CurrentTheme };
        OperationResult<ShellSettings> saveResult = _settingsStore.Save(_currentSettings);
        return new ShellCommandExecutionResult(
            commandId,
            ExecutionStatus.Completed,
            saveResult.IsSuccess ? null : WorkspaceDiagnosticCodes.SettingsSaveFailed,
            _localization.Format("shell.command.themeSwitched", _themeService.CurrentTheme),
            saveResult.Diagnostics);
    }

    private ShellCommandExecutionResult CreateLockedCommandResult(ShellCommandId commandId)
    {
        AnalysisAdmissionDecision decision = _workspace.AnalysisService.EvaluateAdmission(
            AnalysisInvocationOrigin.CommandRouter,
            _workspace.Editor.ValidationSummary.FrozenSnapshot?.AnalysisInput,
            _workspace.CurrentSnapshot);
        return new ShellCommandExecutionResult(
            commandId,
            ExecutionStatus.Failed,
            decision.Code,
            _localization.Format("shell.command.lockedRejected", decision.Code),
            decision.Diagnostics);
    }

    private ShellCommandExecutionResult ToCommandResult(ShellCommandId commandId, ProjectTransitionResult transition)
    {
        string? code = transition.Diagnostics.FirstOrDefault()?.Code;
        string message = transition.IsSuccess
            ? _localization.Format("shell.command.projectTransitionOk", transition.Snapshot.LastChangeReason)
            : transition.Diagnostics.FirstOrDefault()?.Reason ?? transition.Snapshot.LastChangeReason;
        return new ShellCommandExecutionResult(commandId, transition.Status, code, message, transition.Diagnostics);
    }

    private void OnWorkspaceChanged(object? sender, WorkspaceChangedEventArgs e)
    {
        _transientNoticeText = null;
        _transientNoticeSeverity = ShellStatusSeverity.Normal;
        AppendLog(DiagnosticSeverity.Info, "WORKSPACE", e.Reason);
        RefreshCollectionsAndDerivedState();
    }

    private void OnSelectionChanged(object? sender, ModeSelectionChangedEventArgs e)
    {
        RefreshCollectionsAndDerivedState();
    }

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(DesktopEditorViewModel.ActiveNodeCount)
            or nameof(DesktopEditorViewModel.ActiveStripCount)
            or nameof(DesktopEditorViewModel.ActiveMatrixOrder)
            or nameof(DesktopEditorViewModel.IsMatrixOrderExceeded)
            or nameof(DesktopEditorViewModel.IsInputValid)
            or nameof(DesktopEditorViewModel.IsMeshEditing)
            or nameof(DesktopEditorViewModel.MeshRegionSummary)
            or nameof(DesktopEditorViewModel.ActiveSectionMode)
            or nameof(DesktopEditorViewModel.IsCustomSectionMode)
            or nameof(DesktopEditorViewModel.SelectedNodeId)
            or nameof(DesktopEditorViewModel.SelectedStripId)
            or nameof(DesktopEditorViewModel.CanEditMesh)
            or nameof(DesktopEditorViewModel.ShowGrid)
            or nameof(DesktopEditorViewModel.ShowNodeIds)
            or nameof(DesktopEditorViewModel.ShowStripIds)
            or nameof(DesktopEditorViewModel.ShowCentroidAndDims)
            or nameof(DesktopEditorViewModel.ShowStressPreview))
        {
            NotifyStatusPropertiesChanged();
            NotifyEditContextPropertiesChanged();
            OnPropertyChanged(nameof(StatusNodesText));
            OnPropertyChanged(nameof(StatusStripsText));
            OnPropertyChanged(nameof(StatusOrderText));
            OnPropertyChanged(nameof(IsStatusOrderExceeded));
            UiPreferencesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnAnalysisPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(K2InternalAnalysisViewModel.IsRunning)
            or nameof(K2InternalAnalysisViewModel.ProgressPercent)
            or nameof(K2InternalAnalysisViewModel.CanRunInternalAnalysis)
            or nameof(K2InternalAnalysisViewModel.RunState)
            or nameof(K2InternalAnalysisViewModel.LastExecutionStatus)
            or nameof(K2InternalAnalysisViewModel.IsLastRunRejected)
            or nameof(K2InternalAnalysisViewModel.LastFailureReason)
            or nameof(K2InternalAnalysisViewModel.ProgressSummaryText)
            or nameof(K2InternalAnalysisViewModel.IsAdmissionAllowed))
        {
            if (IsCalculationRunning)
            {
                _transientNoticeText = null;
                _transientNoticeSeverity = ShellStatusSeverity.Normal;
            }

            NotifyStatusPropertiesChanged();
            UiPreferencesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void NotifyStatusPropertiesChanged()
    {
        OnPropertyChanged(nameof(IsCalculationRunning));
        OnPropertyChanged(nameof(IsCalculationFailed));
        OnPropertyChanged(nameof(IsCalculationRejected));
        OnPropertyChanged(nameof(IsCalculationCancelled));
        OnPropertyChanged(nameof(IsResultStale));
        OnPropertyChanged(nameof(HasCurrentResult));
        OnPropertyChanged(nameof(HasActionableStatusDetails));
        OnPropertyChanged(nameof(StatusSeverity));
        OnPropertyChanged(nameof(CleanStatusText));
        OnPropertyChanged(nameof(StaleBadgeText));
    }

    private void NotifyEditContextPropertiesChanged()
    {
        OnPropertyChanged(nameof(CanUndoInActiveContext));
        OnPropertyChanged(nameof(CanRedoInActiveContext));
        OnPropertyChanged(nameof(CanCopyToCustomInActiveContext));
        OnPropertyChanged(nameof(CanDeleteSelectionInActiveContext));
    }

    private void OnCultureChanged(object? sender, ShellCultureChangedEventArgs e)
    {
        RefreshCollectionsAndDerivedState();
    }

    private void OnThemeChanged(object? sender, ShellThemeChangedEventArgs e)
    {
        RefreshCollectionsAndDerivedState();
    }

    private void OnCommandExecuted(object? sender, ShellCommandExecutedEventArgs e)
    {
        _lastFeedbackMessage = e.Result.Message;
        DiagnosticSeverity severity = e.Result.Status switch
        {
            ExecutionStatus.Failed => DiagnosticSeverity.Error,
            ExecutionStatus.Cancelled => DiagnosticSeverity.Warning,
            _ => DiagnosticSeverity.Info
        };
        AppendLog(severity, e.Result.DiagnosticCode ?? e.Result.CommandId.ToString(), e.Result.Message);
        RefreshCollectionsAndDerivedState();
    }

    private void AppendLog(DiagnosticSeverity severity, string code, string message)
    {
        string badge = severity switch
        {
            DiagnosticSeverity.Error => "ERROR",
            DiagnosticSeverity.Warning => "WARN",
            _ => "INFO"
        };
        DiagnosticLog.Insert(0, new ShellDiagnosticLogEntry(
            DateTimeOffset.UtcNow.ToString("HH:mm:ss"),
            badge,
            code,
            message));

        while (DiagnosticLog.Count > 50)
        {
            DiagnosticLog.RemoveAt(DiagnosticLog.Count - 1);
        }
    }

    private void RefreshCollectionsAndDerivedState()
    {
        ModuleTabs.Clear();
        foreach (ShellModuleSlotDescriptor slot in _hostRegistry.GetSlotDescriptors())
        {
            ModuleTabs.Add(new ShellModuleTabItem(
                slot.Slot,
                _localization.GetString(slot.TitleKey),
                FormatAvailability(slot.Availability),
                slot.Availability,
                slot.Slot == _activeSlot));
        }

        AnalysisCapabilityReport report = CapabilityReport;
        CapabilityConstraints.Clear();
        foreach (string constraint in report.InputConstraints)
        {
            CapabilityConstraints.Add(constraint);
        }

        CapabilityAttemptLines.Clear();
        if (report.AttemptChain.Count == 0)
        {
            CapabilityAttemptLines.Add(_localization.GetString("shell.diag.noAttempts"));
        }
        else
        {
            foreach (AnalysisAttemptRecord attempt in report.AttemptChain)
            {
                CapabilityAttemptLines.Add(
                    $"#{attempt.AttemptNumber} [{attempt.Origin}] {attempt.AlgorithmOrAction} -> {attempt.OutcomeStatus} ({attempt.DiagnosticCode}): {attempt.FailureReason}");
            }
        }

        ReferenceReloadCommand.RaiseCanExecuteChanged();
        ReferenceCopyToEditableCommand.RaiseCanExecuteChanged();
        ClearSelectionCommand.RaiseCanExecuteChanged();
        MenuRunSingleAnalysisCommand.RaiseCanExecuteChanged();
        MenuRunBatchAnalysisCommand.RaiseCanExecuteChanged();
        ToolbarRunSingleAnalysisCommand.RaiseCanExecuteChanged();
        ToolbarRunBatchAnalysisCommand.RaiseCanExecuteChanged();

        // Notify all bound Shell properties without touching Editor or Workspace instances.
        OnPropertyChanged(string.Empty);
    }

    private string FormatSourceKind(ResultSourceKind source) => source switch
    {
        ResultSourceKind.FrozenMatlab => _localization.GetString("source.frozenMatlab"),
        ResultSourceKind.ExternalImport => _localization.GetString("source.externalImport"),
        ResultSourceKind.Synthetic => _localization.GetString("source.synthetic"),
        ResultSourceKind.Autonomous => _localization.GetString("source.autonomous"),
        ResultSourceKind.InternalMatlabExperiment => _localization.GetString("source.internalMatlabExperiment"),
        _ => _localization.GetString("source.none")
    };

    private string FormatClassificationStatus(ModeClassificationStatus status) => status switch
    {
        ModeClassificationStatus.Classified => _localization.GetString("status.classification.classified"),
        ModeClassificationStatus.Mixed => _localization.GetString("status.classification.mixed"),
        ModeClassificationStatus.Unclassified => _localization.GetString("status.classification.unclassified"),
        ModeClassificationStatus.NotApplicable => _localization.GetString("status.classification.notApplicable"),
        ModeClassificationStatus.Failed => _localization.GetString("status.classification.failed"),
        _ => _localization.GetString("status.classification.notRun")
    };

    private string FormatAvailability(ModuleAvailabilityState state) => state switch
    {
        ModuleAvailabilityState.Available => _localization.GetString("status.availability.available"),
        ModuleAvailabilityState.Locked => _localization.GetString("status.availability.locked"),
        _ => _localization.GetString("status.availability.unavailable")
    };

    private string FormatBool(bool value)
        => value ? _localization.GetString("shell.diag.boolTrue") : _localization.GetString("shell.diag.boolFalse");

    private static string ShortText(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "none";
        }

        return value.Length <= maxLen ? value : value[..maxLen];
    }
}
