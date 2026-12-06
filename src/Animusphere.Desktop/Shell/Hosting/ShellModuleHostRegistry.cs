using Avalonia.Controls;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Shell.Hosting;

/// <summary>
/// Describes one named module slot hosted inside the Alpha 2 single-window Shell.
/// </summary>
public sealed record ShellModuleSlotDescriptor(
    ShellModuleSlot Slot,
    string ModuleOwner,
    string TitleKey,
    string PortSignature,
    ModuleAvailabilityState Availability,
    string? UnavailableReasonKey);

/// <summary>
/// Extension point registered in DI by downstream modules (via Bootstrap wiring by B)
/// to supply native Avalonia controls for named <see cref="ShellModuleSlot"/> panes.
/// </summary>
public interface IShellModuleViewProvider
{
    ShellModuleSlot Slot { get; }
    string ModuleOwner { get; }
    string PortSignature { get; }
    Control CreateView();
}

/// <summary>
/// Built-in view provider hosting Task H's <see cref="Editor.Views.EditorWorkspaceView"/>.
/// </summary>
public sealed class EditorModuleViewProvider : IShellModuleViewProvider
{
    private readonly Editor.Views.EditorWorkspaceView _editorView;

    public EditorModuleViewProvider(Editor.Views.EditorWorkspaceView editorView)
    {
        ArgumentNullException.ThrowIfNull(editorView);
        _editorView = editorView;
    }

    public ShellModuleSlot Slot => ShellModuleSlot.Editor;
    public string ModuleOwner => "H (Desktop Input Editor)";
    public string PortSignature => "DesktopEditorViewModel + EditorWorkspaceView";

    public Control CreateView() => _editorView;
}

/// <summary>
/// Registry of all desktop module slots and their runtime availability.
/// Unwired slots explicitly report <see cref="ModuleAvailabilityState.Unavailable"/>
/// so the Shell displays honest Unavailable cards rather than silent stubs.
/// </summary>
public interface IShellModuleHostRegistry
{
    IReadOnlyList<ShellModuleSlotDescriptor> GetSlotDescriptors();
    ShellModuleSlotDescriptor GetSlotDescriptor(ShellModuleSlot slot);
    Control? TryResolveView(ShellModuleSlot slot);
}

public sealed class ShellModuleHostRegistry : IShellModuleHostRegistry
{
    private readonly Dictionary<ShellModuleSlot, IShellModuleViewProvider> _providers = [];
    private readonly Dictionary<ShellModuleSlot, Control> _cachedViews = [];
    private readonly IReferenceDataPort _referencePort;
    private readonly IFsmAnalysisService _analysisService;

    public ShellModuleHostRegistry(
        IEnumerable<IShellModuleViewProvider> providers,
        IReferenceDataPort referencePort,
        IFsmAnalysisService analysisService)
    {
        ArgumentNullException.ThrowIfNull(providers);
        ArgumentNullException.ThrowIfNull(referencePort);
        ArgumentNullException.ThrowIfNull(analysisService);

        _referencePort = referencePort;
        _analysisService = analysisService;

        foreach (IShellModuleViewProvider provider in providers)
        {
            _providers[provider.Slot] = provider;
        }
    }

    public IReadOnlyList<ShellModuleSlotDescriptor> GetSlotDescriptors()
    {
        return Array.AsReadOnly([
            GetSlotDescriptor(ShellModuleSlot.Editor),
            GetSlotDescriptor(ShellModuleSlot.BucklingCurve),
            GetSlotDescriptor(ShellModuleSlot.Mode3D),
            GetSlotDescriptor(ShellModuleSlot.ReferenceInspector),
            GetSlotDescriptor(ShellModuleSlot.AnalysisDiagnostics)
        ]);
    }

    public ShellModuleSlotDescriptor GetSlotDescriptor(ShellModuleSlot slot)
    {
        return slot switch
        {
            ShellModuleSlot.Editor => new ShellModuleSlotDescriptor(
                Slot: ShellModuleSlot.Editor,
                ModuleOwner: _providers.TryGetValue(slot, out IShellModuleViewProvider? ep) ? ep.ModuleOwner : "H",
                TitleKey: "shell.menu.view.editor",
                PortSignature: _providers.TryGetValue(slot, out IShellModuleViewProvider? ep2) ? ep2.PortSignature : "DesktopEditorViewModel",
                Availability: _providers.ContainsKey(slot) ? ModuleAvailabilityState.Available : ModuleAvailabilityState.Unavailable,
                UnavailableReasonKey: _providers.ContainsKey(slot) ? null : "workspace.module.storage.unavailable"),

            ShellModuleSlot.BucklingCurve => new ShellModuleSlotDescriptor(
                Slot: ShellModuleSlot.BucklingCurve,
                ModuleOwner: _providers.TryGetValue(slot, out IShellModuleViewProvider? cp) ? cp.ModuleOwner : "ALPHA-UI",
                TitleKey: "shell.menu.view.curves",
                PortSignature: "IWorkspaceResultAccessor + ModeSelectionKey -> IShellModuleViewProvider(BucklingCurve)",
                Availability: _providers.ContainsKey(slot) ? ModuleAvailabilityState.Available : ModuleAvailabilityState.Unavailable,
                UnavailableReasonKey: _providers.ContainsKey(slot) ? null : "workspace.module.curves.unavailable"),

            ShellModuleSlot.Mode3D => new ShellModuleSlotDescriptor(
                Slot: ShellModuleSlot.Mode3D,
                ModuleOwner: _providers.TryGetValue(slot, out IShellModuleViewProvider? mp) ? mp.ModuleOwner : "ALPHA-M",
                TitleKey: "shell.menu.view.mode3d",
                PortSignature: "IWorkspaceResultAccessor.TryResolveEigenpair(ModeSelectionKey) -> IShellModuleViewProvider(Mode3D)",
                Availability: _providers.ContainsKey(slot) ? ModuleAvailabilityState.Available : ModuleAvailabilityState.Unavailable,
                UnavailableReasonKey: _providers.ContainsKey(slot) ? null : "workspace.module.mode3d.unavailable"),

            ShellModuleSlot.ReferenceInspector => new ShellModuleSlotDescriptor(
                Slot: ShellModuleSlot.ReferenceInspector,
                ModuleOwner: _providers.TryGetValue(slot, out IShellModuleViewProvider? rp) ? rp.ModuleOwner : "ALPHA-REF",
                TitleKey: "shell.menu.view.reference",
                PortSignature: "IReferenceDataPort + IWorkspaceResultAccessor -> IShellModuleViewProvider(ReferenceInspector)",
                Availability: _providers.ContainsKey(slot) && _referencePort.IsAvailable
                    ? ModuleAvailabilityState.Available
                    : ModuleAvailabilityState.Unavailable,
                UnavailableReasonKey: _providers.ContainsKey(slot) && _referencePort.IsAvailable
                    ? null
                    : "workspace.module.reference.unavailable"),

            ShellModuleSlot.AnalysisDiagnostics => new ShellModuleSlotDescriptor(
                Slot: ShellModuleSlot.AnalysisDiagnostics,
                ModuleOwner: "ALPHA-SHELL / IFsmAnalysisService",
                TitleKey: "shell.menu.view.diagnostics",
                PortSignature: "IFsmAnalysisService (LockedFsmAnalysisService)",
                Availability: _analysisService.GetCapabilityReport().IsRunnable
                    ? ModuleAvailabilityState.Available
                    : ModuleAvailabilityState.Locked,
                UnavailableReasonKey: null),

            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown shell module slot.")
        };
    }

    public Control? TryResolveView(ShellModuleSlot slot)
    {
        if (_cachedViews.TryGetValue(slot, out Control? cached))
        {
            return cached;
        }

        if (_providers.TryGetValue(slot, out IShellModuleViewProvider? provider))
        {
            Control view = provider.CreateView();
            _cachedViews[slot] = view;
            return view;
        }

        return null;
    }
}
