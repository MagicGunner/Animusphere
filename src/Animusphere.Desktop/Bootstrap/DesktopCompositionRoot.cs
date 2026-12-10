using Animusphere.Cufsm.Classification;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.ReferenceData;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Modes;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Localization;
using Animusphere.Desktop.Workspace;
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
        services.AddDesktopLocalization();
        services.AddLocalizationCatalog(LocalizationCatalog.FromEntries("shell",
            ShellStringResources.AllKeys.Select(key =>
            {
                if (!ShellStringResources.TryGet("zh-CN", key, out var zh) ||
                    !ShellStringResources.TryGet("en", key, out var en))
                    throw new InvalidOperationException(key);
                return (ShellLanguageBridge.Key(key), zh, en);
            }).ToArray()));
        services.AddSingleton<IShellLocalizationBackend, ShellLanguageBridge>();
        services.AddProjectStorage();
        services.AddDesktopReferenceData();
        services.AddSingleton(sp => new ActiveProjectWorkspace(
            sp.GetRequiredService<DesktopEditorViewModel>(), sp.GetRequiredService<IFsmAnalysisService>(),
            sp.GetRequiredService<IProjectStoragePort>(), sp.GetRequiredService<IReferenceDataPort>(),
            sp.GetRequiredService<IDirtyProjectPrompt>())
        {
            RestoreReference = sp.GetRequiredService<OfficialFrozenReferenceDataPort>().RestoreVerifiedAsync,
            CfsmDecompositionService = sp.GetRequiredService<ICfsmDecompositionService>()
        });
        services.AddSingleton<ICfsmDecompositionService, CfsmAutonomousDecompositionService>();
        services.AddSingleton<ICfsmModeEvidenceWorkspace>(sp => sp.GetRequiredService<ActiveProjectWorkspace>());
        services.AddSingleton<WindowsG3Backend>();
        services.AddSingleton<IInternalFsmAnalysisService, InternalFsmAnalysisService>();
        services.AddSingleton<Animusphere.Desktop.Batch.InternalBatchRunner>();
        services.AddSingleton<IFsmAnalysisService>(sp =>
        {
            var deployment = new Lazy<string>(sp.GetRequiredService<WindowsG3Backend>().Describe);
            return new LockedFsmAnalysisService(() => deployment.Value);
        });

        services.AddDesktopShell();
        services.AddDesktopCurves();
        services.AddDesktopModes();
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
