using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Batch;

public sealed record BatchCaseOutcome(
    AnalysisInput Input,
    ExecutionStatus Status,
    AnalysisExecutionResponse? Response,
    IReadOnlyList<Diagnostic> Diagnostics);

public sealed record InternalBatchRun(BatchAnalysisResult Summary, IReadOnlyList<BatchCaseOutcome> Cases)
{
    /// <summary>One ordered series per completed case, with failed or uncertified stations retained as gaps.</summary>
    public IEnumerable<BatchCurveSeries> Curves => Cases.Where(item => item.Status == ExecutionStatus.Completed)
        .Select(item => new BatchCurveSeries(item.Input.CaseId, item.Input.InputHash, item.Response!.Result!.AnalysisType,
            Array.AsReadOnly(item.Response.Result.Points.OrderBy(point => point.LengthMm).Select(point =>
                new BatchCurveSample(point.LengthKind, point.LengthMm, point.EndCondition, point.BucklingStatus,
                    point.BucklingStatus == FsmBucklingPointStatus.CertifiedModes
                        ? point.Modes.MinBy(mode => mode.LoadFactorLambda)
                        : null)).ToArray())));
}

public sealed record BatchCurveSeries(
    string CaseId, string? InputHash, AnalysisType AnalysisType, IReadOnlyList<BatchCurveSample> Samples);

public sealed record BatchCurveSample(
    LengthParameterKind LengthKind, double LengthMm, EndConditionKind EndCondition,
    FsmBucklingPointStatus? Status, BucklingMode? LowestCertifiedMode);

/// <summary>Runs frozen inputs through the controlled single-case service using its worker/thread limits.</summary>
public sealed class InternalBatchRunner(IInternalFsmAnalysisService service)
{
    public async Task<InternalBatchRun> RunAsync(
        BatchAnalysisRequest request,
        IProgress<BatchProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        // The single-run contract owns native resources and uses one solver thread per run.
        // Execute one case at a time to avoid queue wait consuming a case's internal deadline.
        var outcomes = new List<BatchCaseOutcome>(request.Cases.Count);
        int completed = 0, failed = 0, cancelled = 0;
        Report(null, AnalysisStage.Batch);

        foreach (var input in request.Cases)
        {
            BatchCaseOutcome outcome;
            if (cancellationToken.IsCancellationRequested)
            {
                outcome = Cancelled(input, "The case was queued when the batch was cancelled.");
            }
            else
            {
                Report(input.CaseId, AnalysisStage.InputValidation);
                outcome = await RunCaseAsync(input, progress is null ? null :
                    new CaseProgress(p => Report(input.CaseId, p.Stage)), cancellationToken).ConfigureAwait(false);
            }

            outcomes.Add(outcome);
            switch (outcome.Status)
            {
                case ExecutionStatus.Completed: completed++; break;
                case ExecutionStatus.Cancelled: cancelled++; break;
                default: failed++; break;
            }

            Report(null, AnalysisStage.Batch);
        }

        var ordered = outcomes.OrderBy(item => item.Input.CaseId, StringComparer.Ordinal).ToArray();
        var status = cancelled > 0 ? ExecutionStatus.Cancelled
            : failed > 0 ? ExecutionStatus.Failed : ExecutionStatus.Completed;
        var summary = new BatchAnalysisResult(status,
            Array.AsReadOnly(ordered.Where(item => item.Status == ExecutionStatus.Completed)
                .Select(item => item.Response!.Result!).ToArray()),
            completed, failed, cancelled, Array.AsReadOnly(ordered.SelectMany(item => item.Diagnostics).ToArray()));
        return new InternalBatchRun(summary, Array.AsReadOnly(ordered));

        void Report(string? caseId, AnalysisStage stage) =>
            progress?.Report(new BatchProgressReport(request.Cases.Count, completed, failed, cancelled, caseId, stage));
    }

    private async Task<BatchCaseOutcome> RunCaseAsync(
        AnalysisInput input, IProgress<AnalysisProgressReport>? progress, CancellationToken token)
    {
        AnalysisExecutionResponse response;
        try
        {
            token.ThrowIfCancellationRequested();
            response = await service.RunSingleAnalysisAsync(input, progress, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Cancelled(input, "The running case was cancelled.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new(input, ExecutionStatus.Failed, null,
                [CaseDiagnostic(input, "Batch.SingleRunFailed", ex.Message)]);
        }

        var diagnostics = response.Diagnostics.Concat(response.Result?.Diagnostics ?? [])
            .Select(d => d with { CaseId = input.CaseId }).Distinct().ToList();
        var status = response.ExecutionStatus;
        if (status == ExecutionStatus.Completed &&
            (response.Result is not { ExecutionStatus: ExecutionStatus.Completed } result ||
             result.CaseId != input.CaseId || result.AnalysisType != input.AnalysisType ||
             result.Manifest.InputHash != input.InputHash || result.Manifest.MeshHash != input.Mesh.ContentHash))
        {
            status = ExecutionStatus.Failed;
            diagnostics.Add(CaseDiagnostic(input, "Batch.ResultIdentityMismatch",
                "The single-run result does not match the frozen case."));
        }

        return new(input, status, response, diagnostics.AsReadOnly());
    }

    private static BatchCaseOutcome Cancelled(AnalysisInput input, string reason) =>
        new(input, ExecutionStatus.Cancelled, null,
            [Diagnostic.Create("Batch.Cancelled", DiagnosticSeverity.Info, AnalysisStage.Batch, reason, input.CaseId)]);

    private static Diagnostic CaseDiagnostic(AnalysisInput input, string code, string reason) =>
        Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.Batch, reason, input.CaseId);

    private sealed class CaseProgress(Action<AnalysisProgressReport> report) : IProgress<AnalysisProgressReport>
    {
        public void Report(AnalysisProgressReport value) => report(value);
    }
}
