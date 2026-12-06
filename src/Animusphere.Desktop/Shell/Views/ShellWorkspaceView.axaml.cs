using Avalonia.Controls;

namespace Animusphere.Desktop.Shell.Views;

public partial class ShellWorkspaceView : UserControl
{
    public ShellWorkspaceView()
    {
        InitializeComponent();
    }

    public ShellWorkspaceView(ShellViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }
}
