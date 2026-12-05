using Animusphere.Desktop.Editor.Views;
using Microsoft.Extensions.DependencyInjection;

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

        services.AddSingleton<EditorResultStateTracker>();
        services.AddSingleton<MaterialEditorViewModel>();
        services.AddSingleton<PresetSectionEditorViewModel>();
        services.AddSingleton<LoadingEditorViewModel>();
        services.AddSingleton<AnalysisModeEditorViewModel>();
        services.AddSingleton<DesktopEditorViewModel>();
        services.AddTransient<EditorWorkspaceView>();

        return services;
    }
}
