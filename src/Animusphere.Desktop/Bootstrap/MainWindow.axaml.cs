using Avalonia.Controls;

namespace Animusphere.Desktop.Bootstrap;

public partial class MainWindow : Window
{
    public MainWindow()
        : this(new MainWindowViewModel())
    {
    }

    public MainWindow(MainWindowViewModel viewModel, Editor.Views.EditorWorkspaceView editor)
        : this(viewModel)
    {
        Content = editor;
    }

    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }
}
