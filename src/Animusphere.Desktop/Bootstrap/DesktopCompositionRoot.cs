using Animusphere.Desktop.Editor;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

/// <summary>
/// Desktop composition root. Dependency injection stays strictly inside Animusphere.Desktop;
/// Animusphere.Cufsm has no DI container dependency.
/// </summary>
public static class DesktopCompositionRoot
{
    public static IServiceCollection ConfigureServices(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<MainWindowViewModel>();
        services.AddTransient<MainWindow>();

        // Extension registration points reserved for subsequent desktop tasks:
        services.AddDesktopEditor();
        // - Task I: Versioned project package storage and Open XML Excel export services
        // - Task M: Curve/3D result presentation and bounded-concurrency batch runner

        return services;
    }

    public static ServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();
        ConfigureServices(services);
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
    }
}
