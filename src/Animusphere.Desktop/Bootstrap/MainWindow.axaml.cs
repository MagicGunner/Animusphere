using Avalonia.Controls;

namespace Animusphere.Desktop.Bootstrap;

public partial class MainWindow : Window
{
    public MainWindow()
        : this(new MainWindowViewModel())
    {
    }

    public MainWindow(MainWindowViewModel viewModel, Shell.Views.ShellWorkspaceView shell,
        Shell.ShellViewModel workspace, Shell.Views.ShellWindowClosingCoordinator closing)
        : this(viewModel)
    {
        Content = shell;
        Title = workspace.WindowTitle;
        workspace.PropertyChanged += OnTitleChanged;
        Closed += (_, _) => workspace.PropertyChanged -= OnTitleChanged;
        closing.Attach(this, workspace);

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
}
