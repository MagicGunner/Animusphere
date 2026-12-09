using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Modes.Localization;
using Animusphere.Desktop.Modes.Views;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.Modes;

/// <summary>
/// Dependency injection registration extension for the ALPHA-M 3D buckling mode module.
/// Intended to be invoked by B inside <c>DesktopCompositionRoot.ConfigureServices</c>.
/// </summary>
public static class ModesServiceCollectionExtensions
{
    public static IServiceCollection AddDesktopModes(
        this IServiceCollection services,
        string? defaultExportDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLocalizationCatalog(ModesCatalog.Create());

        services.TryAddSingleton(sp => new Mode3DViewModel(
            workspace: sp.GetRequiredService<IWorkspaceResultAccessor>(),
            localization: sp.GetRequiredService<ILocalizationService>(),
            defaultExportDirectory: defaultExportDirectory,
            cfsmEvidenceWorkspace: sp.GetService<ICfsmModeEvidenceWorkspace>()));

        services.TryAddTransient(sp => new Mode3DWorkspaceView(sp.GetRequiredService<Mode3DViewModel>()));
        services.TryAddTransient<Func<Mode3DWorkspaceView>>(sp => sp.GetRequiredService<Mode3DWorkspaceView>);
        services.AddSingleton<IShellModuleViewProvider, Mode3DModuleViewProvider>();

        return services;
    }
}
