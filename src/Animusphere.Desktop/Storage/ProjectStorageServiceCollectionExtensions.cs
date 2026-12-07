using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.Storage;

public static class ProjectStorageServiceCollectionExtensions
{
    /// <summary>
    /// Registers the real project storage port and the <c>project.*</c> catalog using the default per-user directory.
    /// Uses <c>Replace</c> for <see cref="IProjectStoragePort"/> so it wins regardless of registration order relative
    /// to <c>AddDesktopShell()</c>.
    /// </summary>
    public static IServiceCollection AddProjectStorage(
        this IServiceCollection services,
        Func<ProjectStorageOptions, ProjectStorageOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ProjectStorageOptions options = ProjectStorageOptions.CreateDefault();
        if (configure is not null)
        {
            options = configure(options) ?? throw new InvalidOperationException("Storage options configuration returned null.");
        }

        return services.AddProjectStorage(options);
    }

    /// <summary>
    /// Registers the real project storage port and the <c>project.*</c> catalog with explicit host options.
    /// Uses <c>Replace</c> for <see cref="IProjectStoragePort"/> so it wins regardless of registration order relative
    /// to <c>AddDesktopShell()</c>.
    /// </summary>
    public static IServiceCollection AddProjectStorage(this IServiceCollection services, ProjectStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.Replace(ServiceDescriptor.Singleton(options));
        services.Replace(ServiceDescriptor.Singleton<IProjectStoragePort>(sp => sp.GetRequiredService<ProjectStoragePort>()));
        services.TryAddSingleton<ProjectStoragePort>();
        services.AddLocalizationCatalog(ProjectCatalog.Create());
        return services;
    }
}
