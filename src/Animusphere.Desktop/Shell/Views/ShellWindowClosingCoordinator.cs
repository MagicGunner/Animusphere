using Avalonia.Controls;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Shell.Views;

/// <summary>
/// Reusable window-closing coordinator intended to be attached by B in <c>Bootstrap/MainWindow.axaml.cs</c>.
/// Intercepts closing while the active project is dirty, invokes the Save / Discard / Cancel guard,
/// and cancels window close if the user cancels or if Save fails.
/// </summary>
public sealed class ShellWindowClosingCoordinator
{
    private readonly IActiveProjectWorkspace _workspace;
    private bool _exitConfirmed;
    private bool _handlingClose;

    public ShellWindowClosingCoordinator(IActiveProjectWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        _workspace = workspace;
    }

    public void Attach(Window window, ShellViewModel shellViewModel)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(shellViewModel);

        shellViewModel.ExitApproved += (_, _) =>
        {
            _exitConfirmed = true;
            window.Close();
        };

        window.Closing += async (_, e) =>
        {
            if (_exitConfirmed || !_workspace.IsDirty)
            {
                return;
            }

            e.Cancel = true;
            if (_handlingClose)
            {
                return;
            }

            _handlingClose = true;
            try
            {
                ProjectTransitionResult result = await _workspace.RequestExitAsync();
                if (result.IsSuccess)
                {
                    _exitConfirmed = true;
                    window.Close();
                }
            }
            finally
            {
                _handlingClose = false;
            }
        };
    }
}
