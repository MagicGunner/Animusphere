using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Workspace;

/// <summary>Editable rows in the current section display units. Includes incomplete rows for project re-open.</summary>
public sealed record CustomPlateDraft(
    bool IsSelected,
    string JointRowsText,
    string PlateRowsText,
    SectionTopologyKind DeclaredTopology);

/// <summary>The section editor's custom draft connection to workspace capture, re-open and reset.</summary>
public interface ICustomPlateDraftEditor
{
    CustomPlateDraft? CaptureCustomPlateDraft();

    void RestoreCustomPlateDraft(CustomPlateDraft? draft);
}
