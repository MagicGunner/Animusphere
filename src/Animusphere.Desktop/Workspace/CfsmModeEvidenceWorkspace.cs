using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Workspace;

public enum CfsmManualJudgment
{
    Unclassified = 0,
    Local = 1,
    Distortional = 2,
    Global = 3,
    Mixed = 4,
    Other = 5
}

/// <summary>Separate operator record. It never changes solver classification or design eligibility.</summary>
public sealed record CfsmManualAnnotation(
    CfsmManualJudgment Judgment,
    string Reason,
    DateTimeOffset RecordedUtc);

/// <summary>The workspace echoes the exact selection key used for this optional evidence.</summary>
public sealed record CfsmModeEvidenceView(
    ModeSelectionKey Selection,
    CfsmDecompositionResult Decomposition,
    CfsmManualAnnotation? ManualAnnotation);

/// <summary>Uses the active workspace result and rejects requests for stale selection keys.</summary>
public interface ICfsmModeEvidenceWorkspace
{
    ValueTask<OperationResult<CfsmModeEvidenceView>> ReadAsync(
        ModeSelectionKey selection,
        CancellationToken cancellationToken);

    ValueTask<OperationResult<CfsmManualAnnotation>> SaveManualAnnotationAsync(
        ModeSelectionKey selection,
        CfsmManualJudgment judgment,
        string reason,
        CancellationToken cancellationToken);
}
