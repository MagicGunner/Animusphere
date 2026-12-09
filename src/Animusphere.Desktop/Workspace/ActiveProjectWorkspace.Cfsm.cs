using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Storage;

namespace Animusphere.Desktop.Workspace;

public sealed record CfsmBoundManualAnnotation(ModeSelectionKey Selection, CfsmManualAnnotation Annotation)
{
    internal const int MaxReasonLength = 4096;

    internal static ModeSelectionKey PersistentSelection(ModeSelectionKey key) => new(
        key.SourceKind, key.DatasetId, key.ModelId, key.ResultDigestSha256, key.LengthKind,
        key.OriginalLengthIndex, key.OriginalModeNumber, key.ClusterOrBasisId, projectVersion: 0);

    internal string? Validate(WorkspaceResultDescriptor? result, ResultStalenessState staleness)
    {
        if (result?.AnalysisResult is not { } analysis || result.Provenance.SourceKind != ResultSourceKind.Autonomous)
            return "An annotation requires a current autonomous result.";
        if (Selection.ProjectVersion != 0 || !Enum.IsDefined(Annotation.Judgment) ||
            string.IsNullOrWhiteSpace(Annotation.Reason) || Annotation.Reason.Length > MaxReasonLength ||
            Annotation.RecordedUtc == default || Annotation.RecordedUtc.Offset != TimeSpan.Zero)
            return "The stored manual judgment has invalid metadata.";
        if (ProjectPackageSelection.Validate(Selection, result, staleness) is { } problem)
            return problem;
        var point = analysis.Points[Selection.OriginalLengthIndex];
        var modes = point.Modes.Where(mode => mode.ModeIndex == Selection.OriginalModeNumber).ToArray();
        if (point.BucklingStatus != FsmBucklingPointStatus.CertifiedModes || modes.Length != 1 ||
            Selection.ClusterOrBasisId != modes[0].ClusterId.ToString(CultureInfo.InvariantCulture))
            return "The manual judgment does not match an original certified mode and cluster.";
        return null;
    }
}

public sealed partial class ActiveProjectWorkspace : ICfsmModeEvidenceWorkspace
{
    internal ICfsmDecompositionService? CfsmDecompositionService { get; init; }
    internal event Action<ModeSelectionKey, CfsmManualAnnotation>? CfsmAnnotationChanged;

    private readonly Dictionary<ModeSelectionKey, CfsmBoundManualAnnotation> _cfsmAnnotations = [];
    private long _cfsmAnnotationRevision;
    private long _cfsmSelectionRevision;

    public async ValueTask<OperationResult<CfsmModeEvidenceView>> ReadAsync(
        ModeSelectionKey selection, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!MatchesCfsmSelection(selection))
            return RejectCfsm<CfsmModeEvidenceView>("StaleSelection", "The selected mode is no longer current.");

        CfsmDecompositionResult decomposition;
        if (selection.SourceKind == ResultSourceKind.Autonomous &&
            _activeResult?.AnalysisResult is { } result &&
            _editor.ValidationSummary.FrozenSnapshot?.AnalysisInput is { } input &&
            CfsmDecompositionService is { } service)
        {
            long revision = _cfsmSelectionRevision;
            decomposition = await Task.Run(async () => await service.DecomposeAsync(
                new CfsmDecompositionRequest(input, result, selection.OriginalLengthIndex, selection.OriginalModeNumber),
                cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _cfsmSelectionRevision || !MatchesCfsmSelection(selection))
                return RejectCfsm<CfsmModeEvidenceView>("StaleSelection", "The selected mode changed during decomposition.");
        }
        else
        {
            decomposition = new(CfsmDecompositionStatus.NotSupported, selection.OriginalLengthIndex, [], null, [], null,
                [CfsmDiagnostic("Scope", "Decomposition requires a compatible autonomous calculation and its original input.")]);
        }

        return OperationResult<CfsmModeEvidenceView>.Succeeded(
            new(selection, decomposition, GetCurrentCfsmAnnotation(selection)));
    }

    public ValueTask<OperationResult<CfsmManualAnnotation>> SaveManualAnnotationAsync(
        ModeSelectionKey selection, CfsmManualJudgment judgment, string reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!MatchesCfsmSelection(selection) || IsReadOnlyReference)
            return ValueTask.FromResult(RejectCfsm<CfsmManualAnnotation>("StaleSelection", "The selected mode is no longer current."));

        var annotation = new CfsmManualAnnotation(judgment, reason?.Trim() ?? "", DateTimeOffset.UtcNow);
        var key = CfsmBoundManualAnnotation.PersistentSelection(selection);
        var item = new CfsmBoundManualAnnotation(key, annotation);
        if (item.Validate(_activeResult, _resultStaleness) is { } problem)
            return ValueTask.FromResult(RejectCfsm<CfsmManualAnnotation>("ManualAnnotation", problem));

        _cfsmAnnotations[key] = item;
        _cfsmAnnotationRevision++;
        _isDirty = true;
        NotifyWorkspaceChanged("Recorded a separate manual cFSM judgment.");
        CfsmAnnotationChanged?.Invoke(selection, annotation);
        return ValueTask.FromResult(OperationResult<CfsmManualAnnotation>.Succeeded(annotation));
    }

    internal CfsmManualAnnotation? GetCurrentCfsmAnnotation(ModeSelectionKey selection) =>
        MatchesCfsmSelection(selection) &&
        _cfsmAnnotations.TryGetValue(CfsmBoundManualAnnotation.PersistentSelection(selection), out var item)
            ? item.Annotation : null;

    private bool MatchesCfsmSelection(ModeSelectionKey selection)
    {
        if (_disposed || !Equals(_activeSelection, selection) ||
            ValidateSelectionKeyAgainstActiveResult(selection).Count != 0)
            return false;
        if (selection.SourceKind != ResultSourceKind.Autonomous)
            return true;
        if (_activeResult?.AnalysisResult is not { } result || selection.OriginalLengthIndex >= result.Points.Count)
            return false;
        var point = result.Points[selection.OriginalLengthIndex];
        var modes = point.Modes.Where(mode => mode.ModeIndex == selection.OriginalModeNumber).ToArray();
        return point.LengthKind == selection.LengthKind && modes.Length == 1 && !modes[0].RawEigenvector.IsEmpty &&
            selection.ClusterOrBasisId == modes[0].ClusterId.ToString(CultureInfo.InvariantCulture);
    }

    private static OperationResult<T> RejectCfsm<T>(string code, string message) =>
        OperationResult<T>.Failed([CfsmDiagnostic(code, message)]);

    private static Diagnostic CfsmDiagnostic(string code, string message) =>
        Diagnostic.Create("R33.Workspace." + code, DiagnosticSeverity.Warning, AnalysisStage.ModeClassification, message);
}
