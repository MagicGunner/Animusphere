using Avalonia.Controls;
using Animusphere.Desktop.ReferenceData.Views;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.ReferenceData;

/// <summary>
/// Registers <see cref="ReferenceInspectorView"/> into the Alpha 2 single-window Shell
/// under <see cref="ShellModuleSlot.ReferenceInspector"/>.
/// </summary>
public sealed class ReferenceInspectorModuleViewProvider : IShellModuleViewProvider
{
    private readonly ReferenceInspectorView _view;

    public ReferenceInspectorModuleViewProvider(ReferenceInspectorView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
    }

    public ShellModuleSlot Slot => ShellModuleSlot.ReferenceInspector;
    public string ModuleOwner => "ALPHA-REF (Official Frozen Reference Reader & Resolver)";
    public string PortSignature => "IReferenceDataPort + IWorkspaceResultAccessor -> ReferenceInspectorView";

    public Control CreateView() => _view;
}
