using Animusphere.Desktop.Editor.Views;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Dependency injection registration entry point for desktop section and input editing.
/// Invoked inside <c>DesktopCompositionRoot.ConfigureServices</c>.
/// </summary>
public static class EditorServiceCollectionExtensions
{
    public static IServiceCollection AddDesktopEditor(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLocalizationCatalog(EditorCatalog.Create());
        services.TryAddSingleton(sp => new EditorLabels(sp.GetService<ILocalizationService>()));
        services.TryAddSingleton<IK1SectionModelingPort, CoreBackedK1SectionModelingPort>();
        services.AddSingleton<EditorResultStateTracker>();
        services.AddSingleton(sp => new MaterialEditorViewModel(sp.GetService<EditorLabels>()));
        services.AddSingleton(sp => new PresetSectionEditorViewModel(sp.GetService<EditorLabels>()));
        services.AddSingleton(sp => new CustomSectionEditorViewModel(
            sp.GetRequiredService<IK1SectionModelingPort>(),
            sp.GetService<EditorLabels>()));
        services.AddSingleton(sp => new LoadingEditorViewModel(
            sp.GetService<EditorLabels>(),
            sp.GetService<IInternalFsmLoadingPreviewService>() ?? sp.GetService<IInternalFsmAnalysisService>() as IInternalFsmLoadingPreviewService));
        services.AddSingleton(sp => new AnalysisModeEditorViewModel(sp.GetService<EditorLabels>()));
        services.AddSingleton(sp =>
        {
            var editor = new DesktopEditorViewModel(
                sp.GetRequiredService<MaterialEditorViewModel>(),
                sp.GetRequiredService<PresetSectionEditorViewModel>(),
                sp.GetRequiredService<LoadingEditorViewModel>(),
                sp.GetRequiredService<AnalysisModeEditorViewModel>(),
                sp.GetRequiredService<EditorResultStateTracker>(),
                sp.GetService<EditorLabels>(),
                sp.GetRequiredService<CustomSectionEditorViewModel>(),
                sp.GetRequiredService<IK1SectionModelingPort>());
            EditorDraftSnapshot.CreateNewProject().ApplyTo(editor);
            return editor;
        });
        services.TryAddSingleton(sp => new K2InternalAnalysisViewModel(
            editor: sp.GetRequiredService<DesktopEditorViewModel>(),
            workspace: sp.GetService<IActiveProjectWorkspace>(),
            internalAnalysisService: sp.GetService<IInternalFsmAnalysisService>(),
            labels: sp.GetService<EditorLabels>(),
            attachToEditor: true));
        services.AddTransient(sp =>
        {
            DesktopEditorViewModel editor = sp.GetRequiredService<DesktopEditorViewModel>();
            K2InternalAnalysisViewModel k2 = sp.GetRequiredService<K2InternalAnalysisViewModel>();
            editor.AttachInternalAnalysisCoordinator(k2);
            return new EditorWorkspaceView(editor);
        });

        return services;
    }
}
