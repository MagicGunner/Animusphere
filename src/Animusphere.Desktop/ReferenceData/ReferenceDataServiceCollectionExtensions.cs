using Animusphere.Desktop.Localization;
using Animusphere.Desktop.ReferenceData.Views;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.ReferenceData;

/// <summary>
/// Dependency injection registration extension for ALPHA-REF.
/// Invoke inside <c>DesktopCompositionRoot.ConfigureServices</c> BEFORE <c>AddDesktopShell()</c>
/// so <see cref="IReferenceDataPort"/> replaces the default <see cref="UnavailableReferenceDataPort"/>,
/// <see cref="ReferenceDataCatalog"/> registers under <c>ref.*</c>, and
/// <see cref="ReferenceInspectorModuleViewProvider"/> activates <see cref="ShellModuleSlot.ReferenceInspector"/>.
/// </summary>
public static class ReferenceDataServiceCollectionExtensions
{
    public static IServiceCollection AddDesktopReferenceData(
        this IServiceCollection services,
        string? officialBundledFixtureDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLocalizationCatalog(ReferenceDataCatalog.Create());

        services.AddSingleton(_ => new OfficialFrozenReferenceDataPort(officialBundledFixtureDirectory));
        services.AddSingleton<IOfficialFrozenReferenceReader>(sp => sp.GetRequiredService<OfficialFrozenReferenceDataPort>());
        services.Replace(ServiceDescriptor.Singleton<IReferenceDataPort>(sp => sp.GetRequiredService<OfficialFrozenReferenceDataPort>()));

        services.TryAddSingleton<ReferenceInspectorViewModel>();
        services.TryAddTransient<ReferenceInspectorView>();
        services.AddSingleton<IShellModuleViewProvider, ReferenceInspectorModuleViewProvider>();

        return services;
    }
}
