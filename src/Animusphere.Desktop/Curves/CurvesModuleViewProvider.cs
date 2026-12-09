using Animusphere.Desktop.Curves.Views;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Shell.Hosting;
using Animusphere.Desktop.Workspace;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Animusphere.Desktop.Curves;

/// <summary>Hosts the curves view in the Shell's BucklingCurve slot.</summary>
public sealed class CurvesModuleViewProvider : IShellModuleViewProvider
{
    private readonly CurvesWorkspaceView _view;

    public CurvesModuleViewProvider(CurvesWorkspaceView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
    }

    public ShellModuleSlot Slot => ShellModuleSlot.BucklingCurve;
    public string ModuleOwner => "ALPHA-UI";
    public string PortSignature => "IWorkspaceResultAccessor + ModeSelectionKey (original indices)";

    public Control CreateView() => _view;
}

public static class CurvesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the buckling-curve module: bilingual catalog, labels, view model, view and the Shell slot provider.
    /// Requires <c>AddDesktopLocalization</c> and <c>AddDesktopShell</c> (for <see cref="IWorkspaceResultAccessor"/>).
    /// </summary>
    public static IServiceCollection AddDesktopCurves(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddLocalizationCatalog(CurveCatalog.Create());
        services.TryAddSingleton(provider => new CurveLabels(provider.GetService<ILocalizationService>()));
        services.TryAddSingleton(provider => new CurveWorkspaceViewModel(
            provider.GetRequiredService<IWorkspaceResultAccessor>(),
            provider.GetRequiredService<CurveLabels>(),
            provider.GetService<IFsmAnalysisService>(),
            provider.GetService<K2InternalAnalysisViewModel>(),
            provider.GetService<ICfsmModeEvidenceWorkspace>()));
        services.TryAddTransient<CurvesWorkspaceView>(provider =>
            new CurvesWorkspaceView(provider.GetRequiredService<CurveWorkspaceViewModel>()));
        services.AddSingleton<IShellModuleViewProvider, CurvesModuleViewProvider>();
        return services;
    }
}
