using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Workspace;

/// <summary>
/// Runs a scoped Windows x64 K2 verification build against a frozen editor input.
/// The public FSM service and its production admission remain separate.
/// </summary>
public interface IInternalFsmAnalysisService
{
    AnalysisAdmissionDecision EvaluateAdmission(AnalysisInput input);

    Task<AnalysisExecutionResponse> RunSingleAnalysisAsync(
        AnalysisInput input,
        IProgress<AnalysisProgressReport>? progress = null,
        CancellationToken cancellationToken = default);
}
