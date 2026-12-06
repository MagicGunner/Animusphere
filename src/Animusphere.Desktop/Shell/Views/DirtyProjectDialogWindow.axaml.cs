using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Animusphere.Desktop.Shell.Localization;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Shell.Views;

public sealed class DirtyProjectDialogViewModel
{
    public DirtyProjectDialogViewModel(
        DirtyProjectPromptRequest request,
        IShellLocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(localization);

        string transitionLabel = request.TransitionKind switch
        {
            DirtyProjectTransitionKind.NewProject => localization.GetString("shell.dirty.transition.new"),
            DirtyProjectTransitionKind.OpenProject => localization.GetString("shell.dirty.transition.open"),
            DirtyProjectTransitionKind.ImportReference => localization.GetString("shell.dirty.transition.importRef"),
            DirtyProjectTransitionKind.ReloadReference => localization.GetString("shell.dirty.transition.reloadRef"),
            DirtyProjectTransitionKind.CloseProject => localization.GetString("shell.dirty.transition.close"),
            _ => localization.GetString("shell.dirty.transition.exit")
        };

        DialogTitle = localization.GetString("shell.dirty.title");
        MessageText = localization.Format("shell.dirty.messageFormat", request.ProjectName, transitionLabel);
        ShowSaveUnavailableNote = !request.IsSaveSupported;
        SaveUnavailableNoteText = localization.GetString("shell.dirty.saveUnavailableNote");
        SaveButtonText = localization.GetString("shell.dirty.button.save");
        DiscardButtonText = localization.GetString("shell.dirty.button.discard");
        CancelButtonText = localization.GetString("shell.dirty.button.cancel");
    }

    public string DialogTitle { get; }
    public string MessageText { get; }
    public bool ShowSaveUnavailableNote { get; }
    public string SaveUnavailableNoteText { get; }
    public string SaveButtonText { get; }
    public string DiscardButtonText { get; }
    public string CancelButtonText { get; }
}

public partial class DirtyProjectDialogWindow : Window
{
    public DirtyProjectDialogWindow()
    {
        InitializeComponent();
    }

    public DirtyProjectDialogWindow(DirtyProjectDialogViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }

    private void OnSaveClicked(object? sender, RoutedEventArgs e) => Close(DirtyProjectDecision.Save);

    private void OnDiscardClicked(object? sender, RoutedEventArgs e) => Close(DirtyProjectDecision.Discard);

    private void OnCancelClicked(object? sender, RoutedEventArgs e) => Close(DirtyProjectDecision.Cancel);
}

/// <summary>
/// Avalonia modal dialog implementation of <see cref="IDirtyProjectPrompt"/>.
/// Falls back safely to <see cref="DirtyProjectDecision.Cancel"/> if no visible owner window exists.
/// </summary>
public sealed class AvaloniaDirtyProjectPrompt : IDirtyProjectPrompt
{
    private readonly IShellLocalizationService _localization;

    public AvaloniaDirtyProjectPrompt(IShellLocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        _localization = localization;
    }

    public async Task<DirtyProjectDecision> ConfirmAsync(
        DirtyProjectPromptRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (cancellationToken.IsCancellationRequested)
        {
            return DirtyProjectDecision.Cancel;
        }

        Window? owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null || !owner.IsVisible)
        {
            return DirtyProjectDecision.Cancel;
        }

        var vm = new DirtyProjectDialogViewModel(request, _localization);
        var dialog = new DirtyProjectDialogWindow(vm);
        DirtyProjectDecision? result = await dialog.ShowDialog<DirtyProjectDecision?>(owner);
        return result ?? DirtyProjectDecision.Cancel;
    }
}
