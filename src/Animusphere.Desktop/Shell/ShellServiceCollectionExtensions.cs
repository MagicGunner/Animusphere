using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Shell.Commands;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Shell.Localization;
using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Shell.Theme;
using Animusphere.Desktop.Shell.Views;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.Shell;

/// <summary>
/// Dependency injection registration extension for ALPHA-SHELL and Workspace.
/// Intended to be invoked by B inside <c>DesktopCompositionRoot.ConfigureServices</c> to form A1.
/// Downstream ports (<see cref="IProjectStoragePort"/>, <see cref="IReferenceDataPort"/>,
/// <see cref="IDirtyProjectPrompt"/>, <see cref="IShellLocalizationBackend"/>) use
/// <c>TryAddSingleton</c> so B can register concrete module adapters seamlessly without modifying Shell.
/// </summary>
public static class ShellServiceCollectionExtensions
{
    public static IServiceCollection AddDesktopShell(
        this IServiceCollection services,
        string? settingsFilePath = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Locked analysis service boundary (Alpha 2: permanently non-runnable, no settings unlock).
        services.TryAddSingleton<IFsmAnalysisService, LockedFsmAnalysisService>();

        // Default unavailable adapters for not-yet-wired downstream modules (I, ALPHA-REF).
        services.TryAddSingleton<IProjectStoragePort, UnavailableProjectStoragePort>();
        services.TryAddSingleton<IReferenceDataPort, UnavailableReferenceDataPort>();

        // Interactive dirty-project prompt (defaults to Avalonia modal prompt with safe Cancel fallback if headless).
        services.TryAddSingleton<IDirtyProjectPrompt, AvaloniaDirtyProjectPrompt>();

        // Active single-project workspace reusing Task H DesktopEditorViewModel.
        services.TryAddSingleton<ActiveProjectWorkspace>(sp => new ActiveProjectWorkspace(
            editor: sp.GetRequiredService<DesktopEditorViewModel>(),
            analysisService: sp.GetRequiredService<IFsmAnalysisService>(),
            storagePort: sp.GetRequiredService<IProjectStoragePort>(),
            referenceDataPort: sp.GetRequiredService<IReferenceDataPort>(),
            dirtyPrompt: sp.GetRequiredService<IDirtyProjectPrompt>()));
        services.TryAddSingleton<IActiveProjectWorkspace>(sp => sp.GetRequiredService<ActiveProjectWorkspace>());
        services.TryAddSingleton<IWorkspaceResultAccessor>(sp => sp.GetRequiredService<ActiveProjectWorkspace>());

        // Settings, localization (bridges optional IShellLocalizationBackend from ALPHA-I18N), and theme services.
        services.TryAddSingleton<IShellSettingsStore>(_ => new JsonShellSettingsStore(settingsFilePath));
        services.TryAddSingleton<IUiPreferencesStore>(_ => new JsonUiPreferencesStore());
        services.TryAddSingleton<IShellLocalizationService>(sp => new ShellLocalizationService(
            externalBackend: sp.GetService<IShellLocalizationBackend>()));
        services.TryAddSingleton<IShellThemeService>(_ => new ShellThemeService());

        // Command router & module view host registry.
        services.TryAddSingleton<IShellCommandRouter, ShellCommandRouter>();
        services.AddSingleton<IShellModuleViewProvider, EditorModuleViewProvider>();
        services.TryAddSingleton<IShellModuleHostRegistry, ShellModuleHostRegistry>();

        // Root Shell ViewModel, main workspace view, and window-closing dirty guard coordinator.
        services.TryAddSingleton<ShellViewModel>();
        services.TryAddTransient<ShellWorkspaceView>();
        services.TryAddSingleton<ShellWindowClosingCoordinator>();

        return services;
    }
}
