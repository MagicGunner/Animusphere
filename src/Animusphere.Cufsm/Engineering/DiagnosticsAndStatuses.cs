namespace Animusphere.Cufsm.Engineering;

public enum ExecutionStatus
{
    NotRun = 0,
    Completed = 1,
    Cancelled = 2,
    Failed = 3
}

public enum ConvergenceStatus
{
    NotEvaluated = 0,
    Converged = 1,
    NotConverged = 2,
    BudgetExhausted = 3
}

public enum VerificationStatus
{
    NotRun = 0,
    Blocked = 1,
    Failed = 2,
    Passed = 3
}

public enum ModeClassificationStatus
{
    NotRun = 0,
    Classified = 1,
    Mixed = 2,
    Unclassified = 3,
    NotApplicable = 4,
    Failed = 5
}

public enum CaseOriginKind
{
    Official = 0,
    Derived = 1,
    Standardized = 2,
    RealProject = 3
}

public enum DiagnosticSeverity
{
    Info = 0,
    Warning = 1,
    Error = 2
}

public enum AnalysisStage
{
    InputValidation = 0,
    Geometry = 1,
    SectionProperties = 2,
    ReferenceStress = 3,
    Longitudinal = 4,
    ElementFormulation = 5,
    Assembly = 6,
    Reduction = 7,
    EigenSolve = 8,
    ModeReconstruction = 9,
    ModeClassification = 10,
    Batch = 11,
    Storage = 12,
    Export = 13
}

public sealed record Diagnostic(
    string Code,
    DiagnosticSeverity Severity,
    AnalysisStage Stage,
    string Reason,
    string? CaseId = null,
    string? EntityId = null,
    double? NumericValue = null,
    string? Unit = null)
{
    public static Diagnostic Create(
        string code,
        DiagnosticSeverity severity,
        AnalysisStage stage,
        string reason,
        string? caseId = null,
        string? entityId = null,
        double? numericValue = null,
        string? unit = null)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Diagnostic code must be non-empty.", nameof(code));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Diagnostic reason must be non-empty.", nameof(reason));
        }

        if (numericValue is double v && !double.IsFinite(v))
        {
            throw new ArgumentOutOfRangeException(nameof(numericValue), v, "Diagnostic numeric value must be finite when provided.");
        }

        return new Diagnostic(code, severity, stage, reason, caseId, entityId, numericValue, unit);
    }
}

public sealed record OperationResult<T>(
    ExecutionStatus Status,
    T? Value,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool IsSuccess => Status == ExecutionStatus.Completed && Value is not null;

    public static OperationResult<T> Succeeded(T value, IReadOnlyList<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new OperationResult<T>(ExecutionStatus.Completed, value, diagnostics ?? []);
    }

    public static OperationResult<T> Failed(IReadOnlyList<Diagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (diagnostics.Count == 0)
        {
            throw new ArgumentException("At least one diagnostic is required for a failed operation.", nameof(diagnostics));
        }

        return new OperationResult<T>(ExecutionStatus.Failed, default, diagnostics);
    }

    public static OperationResult<T> Cancelled(IReadOnlyList<Diagnostic>? diagnostics = null)
        => new(ExecutionStatus.Cancelled, default, diagnostics ?? []);
}
