using System.Runtime.InteropServices;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;

namespace Animusphere.Desktop.Workspace;

/// <summary>
/// Enumerates all entry points through which ordinary FSM analysis admission is checked per ADR-0008.
/// </summary>
public enum AnalysisInvocationOrigin
{
    MenuCommand = 0,
    ToolbarButton = 1,
    EditorPanelCommand = 2,
    CommandRouter = 3,
    BatchQueue = 4,
    DirectServiceCall = 5,
    ProjectReopen = 6
}

public sealed record AnalysisProgressReport(
    AnalysisStage Stage,
    double FractionComplete,
    string StatusKey,
    string Detail);

public sealed record AnalysisAttemptRecord(
    int AttemptNumber,
    DateTimeOffset TimestampUtc,
    AnalysisInvocationOrigin Origin,
    string BackendId,
    string AlgorithmOrAction,
    ExecutionStatus OutcomeStatus,
    string DiagnosticCode,
    string FailureReason,
    string? NextActionDecision);

/// <summary>
/// Full capability, provenance, certification, and failure-chain report required by ADR-0007 and ADR-0008.
/// </summary>
public sealed record AnalysisCapabilityReport(
    string BackendId,
    string BackendName,
    string BackendVersion,
    string ImplementationHash,
    string RuntimePlatform,
    string RuntimeIdentifier,
    string ProcessArchitecture,
    bool IsRunnable,
    bool CanBeUnlockedBySettings,
    bool CanBeUnlockedByReferenceImport,
    bool CanBeUnlockedByEnvironmentDetection,
    string AvailabilityStatus,
    string LockCode,
    string LockReason,
    VerificationStatus CertificationStatus,
    string CertificationSummary,
    IReadOnlyList<string> InputConstraints,
    IReadOnlyList<string> CheckedEntryPoints,
    IReadOnlyList<AnalysisAttemptRecord> AttemptChain);

public sealed record AnalysisAdmissionDecision(
    bool IsAllowed,
    AnalysisInvocationOrigin Origin,
    string Code,
    string Reason,
    IReadOnlyList<Diagnostic> Diagnostics);

/// <summary>
/// Application-service response wrapping core <see cref="AnalysisResult"/>, actual provenance,
/// capability snapshot, and structured diagnostics without duplicating core result contracts.
/// </summary>
public sealed record AnalysisExecutionResponse(
    ExecutionStatus ExecutionStatus,
    ResultSourceKind SourceKind,
    AnalysisResult? Result,
    AnalysisCapabilityReport CapabilitySnapshot,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    /// <summary>True when the internal service completed the sweep and verified each point's reported outcome.</summary>
    public bool HasPointwiseOutcomes { get; init; }

    public bool IsSuccess => ExecutionStatus == ExecutionStatus.Completed && Result is not null;
}

/// <summary>
/// Single application-service boundary for full ordinary FSM analysis per ADR-0008.
/// Accepts frozen core <see cref="AnalysisInput"/>, progress, and cancellation; returns core
/// <see cref="AnalysisResult"/>, actual provenance, and diagnostics.
/// In Alpha 2 only the permanently locked non-runnable implementation is registered.
/// </summary>
public interface IFsmAnalysisService
{
    AnalysisCapabilityReport GetCapabilityReport();

    AnalysisAdmissionDecision EvaluateAdmission(
        AnalysisInvocationOrigin origin,
        AnalysisInput? input = null,
        WorkspaceSnapshot? workspace = null);

    Task<AnalysisExecutionResponse> RunSingleAnalysisAsync(
        AnalysisInput input,
        AnalysisInvocationOrigin origin,
        IProgress<AnalysisProgressReport>? progress = null,
        CancellationToken cancellationToken = default);

    Task<OperationResult<BatchAnalysisResult>> RunBatchAnalysisAsync(
        BatchAnalysisRequest request,
        AnalysisInvocationOrigin origin,
        IProgress<BatchProgressReport>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Alpha 2 permanently locked ordinary FSM analysis service.
/// Contains NO runnable solver backend, NO dynamic loading, NO MATLAB process invocation,
/// and NO settings/import/environment unlock path. Every entry point evaluates admission,
/// records the blocked attempt in the audit chain, and returns structured failure without fallback.
/// </summary>
public sealed class LockedFsmAnalysisService : IFsmAnalysisService
{
    public const string LockedBackendId = "animusphere.fsm.locked.alpha2";
    public const string LockedBackendName = "Locked Ordinary FSM Analysis Service (Alpha 2)";
    public const string LockedBackendVersion = "0.2.0-alpha.2-locked";
    public const bool IsRunnableBackendPresent = false;
    public const bool CanUnlockViaSettings = false;

    private static readonly IReadOnlyList<string> LockedInputConstraints = Array.AsReadOnly([
        "Canonical units required: mm, N, MPa (N/mm^2), N*mm, rad.",
        "Half-wavelength SignatureCurve (a, S-S, m=[1]) and GeneralBoundaryMember (L, S-S/C-C/S-C, explicit m-set) strictly separated.",
        "Principal-axis loading (M11/M22) remains locked pending A-01 verification.",
        "ST170 classification remains Unclassified (IsEligibleForDesignCodeInput = false).",
        "Autonomous ordinary FSM execution awaits B2, J-R, A-01-R, CERT, G3, N2, production sign-off, and Task K wiring."
    ]);

    private static readonly IReadOnlyList<string> AllEntryPoints = Array.AsReadOnly(
        Enum.GetNames<AnalysisInvocationOrigin>());

    private readonly Func<string>? _describeDeployment;

    public LockedFsmAnalysisService() { }

    internal LockedFsmAnalysisService(Func<string> describeDeployment) =>
        _describeDeployment = describeDeployment;

    private readonly object _gate = new();
    private readonly List<AnalysisAttemptRecord> _attempts = [];
    private int _attemptCounter;

    public AnalysisCapabilityReport GetCapabilityReport()
    {
        AnalysisAttemptRecord[] chainSnapshot;
        lock (_gate)
        {
            chainSnapshot = _attempts.ToArray();
        }

        return new AnalysisCapabilityReport(
            BackendId: LockedBackendId,
            BackendName: LockedBackendName,
            BackendVersion: LockedBackendVersion,
            ImplementationHash: ContractMetadata.PinnedUpstreamCommit,
            RuntimePlatform: RuntimeInformation.OSDescription,
            RuntimeIdentifier: RuntimeInformation.RuntimeIdentifier,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            IsRunnable: IsRunnableBackendPresent,
            CanBeUnlockedBySettings: CanUnlockViaSettings,
            CanBeUnlockedByReferenceImport: false,
            CanBeUnlockedByEnvironmentDetection: false,
            AvailabilityStatus: _describeDeployment is null ? "Locked (No Runnable Backend)" : "Locked (Production admission pending)",
            LockCode: WorkspaceDiagnosticCodes.AnalysisServiceLocked,
            LockReason: BuildLockReason(),
            CertificationStatus: VerificationStatus.Blocked,
            CertificationSummary: _describeDeployment?.Invoke() ??
                "Blocked pending independent P2 numerical certification (B2/J-R/A-01-R/CERT/G3/N2) and Task K production admission.",
            InputConstraints: LockedInputConstraints,
            CheckedEntryPoints: AllEntryPoints,
            AttemptChain: Array.AsReadOnly(chainSnapshot));
    }

    public AnalysisAdmissionDecision EvaluateAdmission(
        AnalysisInvocationOrigin origin,
        AnalysisInput? input = null,
        WorkspaceSnapshot? workspace = null)
    {
        if (!Enum.IsDefined(origin))
        {
            origin = AnalysisInvocationOrigin.DirectServiceCall;
        }

        string reason = BuildOriginSpecificLockReason(origin, workspace);
        var diagnostics = new List<Diagnostic>(2)
        {
            Diagnostic.Create(
                WorkspaceDiagnosticCodes.AnalysisServiceLocked,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                reason,
                caseId: input?.CaseId),
            Diagnostic.Create(
                EditorDiagnosticCodes.SolverEntryLocked,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                EditorDiagnosticCodes.SolverLockNotice,
                caseId: input?.CaseId)
        };

        return new AnalysisAdmissionDecision(
            IsAllowed: false,
            Origin: origin,
            Code: WorkspaceDiagnosticCodes.AnalysisServiceLocked,
            Reason: reason,
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));
    }

    public Task<AnalysisExecutionResponse> RunSingleAnalysisAsync(
        AnalysisInput input,
        AnalysisInvocationOrigin origin,
        IProgress<AnalysisProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        AnalysisAdmissionDecision admission = EvaluateAdmission(origin, input);
        RecordBlockedAttempt(origin, "RunSingleAnalysisAsync", admission.Code, admission.Reason);

        progress?.Report(new AnalysisProgressReport(
            AnalysisStage.EigenSolve,
            FractionComplete: 0.0,
            StatusKey: "status.analysis.locked",
            Detail: admission.Reason));

        var response = new AnalysisExecutionResponse(
            ExecutionStatus: ExecutionStatus.Failed,
            SourceKind: ResultSourceKind.None,
            Result: null,
            CapabilitySnapshot: GetCapabilityReport(),
            Diagnostics: admission.Diagnostics);

        return Task.FromResult(response);
    }

    public Task<OperationResult<BatchAnalysisResult>> RunBatchAnalysisAsync(
        BatchAnalysisRequest request,
        AnalysisInvocationOrigin origin,
        IProgress<BatchProgressReport>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        AnalysisAdmissionDecision admission = EvaluateAdmission(origin, request.Cases[0]);
        RecordBlockedAttempt(origin, "RunBatchAnalysisAsync", admission.Code, admission.Reason);

        progress?.Report(new BatchProgressReport(
            TotalCases: request.Cases.Count,
            CompletedCases: 0,
            FailedCases: request.Cases.Count,
            CancelledCases: 0,
            CurrentCaseId: request.Cases[0].CaseId,
            CurrentStage: AnalysisStage.EigenSolve));

        return Task.FromResult(OperationResult<BatchAnalysisResult>.Failed(admission.Diagnostics));
    }

    private void RecordBlockedAttempt(
        AnalysisInvocationOrigin origin,
        string actionName,
        string code,
        string reason)
    {
        lock (_gate)
        {
            int nextNumber = ++_attemptCounter;
            _attempts.Add(new AnalysisAttemptRecord(
                AttemptNumber: nextNumber,
                TimestampUtc: DateTimeOffset.UtcNow,
                Origin: origin,
                BackendId: LockedBackendId,
                AlgorithmOrAction: actionName,
                OutcomeStatus: ExecutionStatus.Failed,
                DiagnosticCode: code,
                FailureReason: reason,
                NextActionDecision: "Rejected without fallback (no runnable backend in Alpha 2)."));

            if (_attempts.Count > 100)
            {
                _attempts.RemoveAt(0);
            }
        }
    }

    private static string BuildLockReason()
        => "Ordinary FSM analysis is permanently locked in Alpha 2: no runnable backend is registered, " +
           "and user settings, imported reference data, installed MATLAB, or local libraries cannot unlock execution.";

    private static string BuildOriginSpecificLockReason(AnalysisInvocationOrigin origin, WorkspaceSnapshot? workspace)
    {
        string suffix = workspace?.ActiveResult?.IsReadOnlyReference == true
            ? " Loaded read-only reference datasets never unlock autonomous FSM execution."
            : string.Empty;

        return $"[{origin}] {BuildLockReason()}{suffix}";
    }
}
