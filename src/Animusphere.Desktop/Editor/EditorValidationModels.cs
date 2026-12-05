using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Read-only frozen snapshot emitted by the desktop input editor once all fields pass validation.
/// Ready to be persisted or passed to a future verified solver pipeline (Task K).
/// </summary>
public sealed record FrozenEditorInputSnapshot(
    AnalysisInput AnalysisInput,
    SectionDefinition SectionDefinition,
    SectionMeshTopologyReport TopologyReport,
    string CanonicalInputHash,
    int UnreducedDofCount,
    long EstimatedDensePairBytes,
    IReadOnlyList<Diagnostic> Warnings);

public sealed record EditorValidationSummary(
    bool IsValid,
    FrozenEditorInputSnapshot? FrozenSnapshot,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public int ErrorCount => Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error);

    public int WarningCount => Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Warning);
}
