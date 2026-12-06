using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.Localization;

public static class LocalizationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the language service and the common vocabulary. The composition root (B) calls this once;
    /// modules add their own bilingual catalog through <see cref="AddLocalizationCatalog"/>.
    /// </summary>
    public static IServiceCollection AddDesktopLocalization(
        this IServiceCollection services,
        Action<LocalizationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = new LocalizationOptions();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.AddLocalizationCatalog(CommonCatalog.Create());
        services.TryAddSingleton<ILocalizationService>(provider => new LocalizationService(
            provider.GetServices<LocalizationCatalog>(),
            provider.GetRequiredService<LocalizationOptions>()));
        services.TryAddSingleton<LocalizationBindingSource>();
        return services;
    }

    public static IServiceCollection AddLocalizationCatalog(this IServiceCollection services, LocalizationCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(catalog);
        return services.AddSingleton(catalog);
    }
}
