using Animusphere.Desktop.Editor.Views;
using Animusphere.Desktop.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Dependency injection registration entry point for Task H desktop input editing.
/// Intended to be invoked by Task B inside <c>DesktopCompositionRoot.ConfigureServices</c>.
/// </summary>
public static class EditorServiceCollectionExtensions
{
    public static IServiceCollection AddDesktopEditor(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLocalizationCatalog(EditorCatalog.Create());
        services.TryAddSingleton(sp => new EditorLabels(sp.GetService<ILocalizationService>()));
        services.AddSingleton<EditorResultStateTracker>();
        services.AddSingleton(sp => new MaterialEditorViewModel(sp.GetService<EditorLabels>()));
        services.AddSingleton(sp => new PresetSectionEditorViewModel(sp.GetService<EditorLabels>()));
        services.AddSingleton(sp => new LoadingEditorViewModel(sp.GetService<EditorLabels>()));
        services.AddSingleton(sp => new AnalysisModeEditorViewModel(sp.GetService<EditorLabels>()));
        services.AddSingleton(sp => new DesktopEditorViewModel(
            sp.GetRequiredService<MaterialEditorViewModel>(),
            sp.GetRequiredService<PresetSectionEditorViewModel>(),
            sp.GetRequiredService<LoadingEditorViewModel>(),
            sp.GetRequiredService<AnalysisModeEditorViewModel>(),
            sp.GetRequiredService<EditorResultStateTracker>(),
            sp.GetService<EditorLabels>()));
        services.AddTransient<EditorWorkspaceView>();

        return services;
    }
}
