using Avalonia.Controls;
using Animusphere.Desktop.Modes.Views;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Modes;

/// <summary>
/// Shell module view provider registering <see cref="Mode3DWorkspaceView"/> into <see cref="ShellModuleSlot.Mode3D"/>.
/// Wired into <c>DesktopCompositionRoot</c> by B via <see cref="ModesServiceCollectionExtensions.AddDesktopModes"/>.
/// </summary>
public sealed class Mode3DModuleViewProvider : IShellModuleViewProvider
{
    private readonly Func<Mode3DWorkspaceView> _viewFactory;

    public Mode3DModuleViewProvider(Func<Mode3DWorkspaceView> viewFactory)
    {
        ArgumentNullException.ThrowIfNull(viewFactory);
        _viewFactory = viewFactory;
    }

    public ShellModuleSlot Slot => ShellModuleSlot.Mode3D;
    public string ModuleOwner => "ALPHA-M (3D Buckling Mode View)";
    public string PortSignature => "IWorkspaceResultAccessor.TryResolveEigenpair(ModeSelectionKey) -> Mode3DWorkspaceView";

    public Control CreateView() => _viewFactory();
}
