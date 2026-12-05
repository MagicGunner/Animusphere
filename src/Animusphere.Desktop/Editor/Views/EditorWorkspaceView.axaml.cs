using Avalonia.Controls;

namespace Animusphere.Desktop.Editor.Views;

public partial class EditorWorkspaceView : UserControl
{
    public EditorWorkspaceView()
    {
        InitializeComponent();
    }

    public EditorWorkspaceView(DesktopEditorViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }
}
