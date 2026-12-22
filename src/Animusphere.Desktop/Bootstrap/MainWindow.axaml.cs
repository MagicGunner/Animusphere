using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Animusphere.Desktop.Bootstrap;

public partial class MainWindow : Window
{
    private Shell.Views.ShellWorkspaceView? _shellView;

    public MainWindow()
        : this(new MainWindowViewModel())
    {
    }

    public MainWindow(MainWindowViewModel viewModel, Shell.Views.ShellWorkspaceView shell,
        Shell.ShellViewModel workspace, Shell.Views.ShellWindowClosingCoordinator closing)
        : this(viewModel)
    {
        _shellView = shell;
        Content = shell;
        Title = workspace.WindowTitle;
        workspace.PropertyChanged += OnTitleChanged;
        Closed += (_, _) => workspace.PropertyChanged -= OnTitleChanged;
        closing.Attach(this, workspace);

        // Keep content strictly inside visible monitor bounds when maximized on Windows high-DPI / multi-monitor setups.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == OffScreenMarginProperty)
            {
                Padding = WindowState == WindowState.Maximized ? OffScreenMargin : new Thickness(0);
                _shellView?.NotifyWindowStateChanged(WindowState);
            }
        };

        void OnTitleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == nameof(workspace.WindowTitle))
                Title = workspace.WindowTitle;
        }
    }

    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _shellView is null)
        {
            return;
        }

        // Preserve native text editing / copy / paste / undo / delete whenever a text field has focus.
        bool isTextEditing = FocusManager?.GetFocusedElement() is TextBox or SelectableTextBlock;
        if (_shellView.TryHandleGlobalShortcut(e, isTextEditing))
        {
            e.Handled = true;
        }
    }
}
