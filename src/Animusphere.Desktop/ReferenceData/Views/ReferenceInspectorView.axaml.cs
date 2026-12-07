using Avalonia.Controls;

namespace Animusphere.Desktop.ReferenceData.Views;

public partial class ReferenceInspectorView : UserControl
{
    public ReferenceInspectorView()
    {
        InitializeComponent();
    }

    public ReferenceInspectorView(ReferenceInspectorViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        DataContext = viewModel;
    }
}
