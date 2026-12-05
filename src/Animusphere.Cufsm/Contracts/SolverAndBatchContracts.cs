using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

public enum MatrixStorageOrder
{
    RowMajor = 0,
    ColumnMajor = 1
}

/// <summary>
/// Third-party-agnostic dense generalized eigenvalue problem Kff * phi = lambda * Kgff * phi.
/// Uses plain ReadOnlyMemory&lt;double&gt; buffers so no third-party matrix library types leak across boundaries.
/// </summary>
public sealed record GeneralizedEigenProblem
{
    public GeneralizedEigenProblem(
        int dimension,
        ReadOnlyMemory<double> elasticStiffnessMatrix,
        ReadOnlyMemory<double> geometricStiffnessMatrix,
        MatrixStorageOrder storageOrder,
        SolverPrecisionOptions precision)
    {
        if (dimension < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(dimension), dimension, "Matrix dimension must be >= 1.");
        }

        if (!Enum.IsDefined(storageOrder))
            throw new ArgumentOutOfRangeException(nameof(storageOrder));
        // Buffers are borrowed for a synchronous solve. The owner must not mutate or
        // return pooled storage until Solve exits. The backend validates finite values.
        long expectedLength = (long)dimension * dimension;
        if (elasticStiffnessMatrix.Length != expectedLength)
        {
            throw new ArgumentException(
                $"Elastic stiffness matrix buffer length ({elasticStiffnessMatrix.Length}) must equal dimension^2 ({expectedLength}).",
                nameof(elasticStiffnessMatrix));
        }

        if (geometricStiffnessMatrix.Length != expectedLength)
        {
            throw new ArgumentException(
                $"Geometric stiffness matrix buffer length ({geometricStiffnessMatrix.Length}) must equal dimension^2 ({expectedLength}).",
                nameof(geometricStiffnessMatrix));
        }

        ArgumentNullException.ThrowIfNull(precision);

        Dimension = dimension;
        ElasticStiffnessMatrix = elasticStiffnessMatrix;
        GeometricStiffnessMatrix = geometricStiffnessMatrix;
        StorageOrder = storageOrder;
        Precision = precision;
    }

    public int Dimension { get; }
    public ReadOnlyMemory<double> ElasticStiffnessMatrix { get; }
    public ReadOnlyMemory<double> GeometricStiffnessMatrix { get; }
    public MatrixStorageOrder StorageOrder { get; }
    public SolverPrecisionOptions Precision { get; }
}

public enum EigenCandidateDisposition
{
    AcceptedPositiveReal = 0,
    RejectedNegative = 1,
    RejectedZeroOrNearZero = 2,
    RejectedComplex = 3,
    RejectedNonFinite = 4,
    RejectedResidualTooHigh = 5
}

public sealed record GeneralizedEigenCandidate(
    double RealPart,
    double ImaginaryPart,
    EigenCandidateDisposition Disposition,
    double? NormalizedResidual,
    int? ClusterId,
    ReadOnlyMemory<double>? ReducedEigenvector);

public sealed record GeneralizedEigenSolveResult(
    string BackendName,
    string BackendVersion,
    ExecutionStatus ExecutionStatus,
    bool IsElasticStiffnessPositiveDefinite,
    double ElasticSymmetryDeviation,
    double GeometricSymmetryDeviation,
    IReadOnlyList<GeneralizedEigenCandidate> AcceptedPositiveModes,
    IReadOnlyList<GeneralizedEigenCandidate> AllInspectedCandidates,
    int MissingRootCount,
    IReadOnlyList<Diagnostic> Diagnostics);

/// <summary>
/// Internal/plug-in solver abstraction retained specifically for coexisting numerical backends
/// (e.g., managed Cholesky + symmetric reciprocal spectrum vs independent LAPACK QZ verification).
/// </summary>
public interface IGeneralizedEigenSolver
{
    string BackendName { get; }
    string BackendVersion { get; }

    GeneralizedEigenSolveResult Solve(
        GeneralizedEigenProblem problem,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Optional in-memory debug snapshot callback payload for benchmark matrix comparison and unit testing.
/// </summary>
public sealed record DebugMatrixSnapshot(
    string CaseId,
    AnalysisStage Stage,
    string MatrixName,
    int RowCount,
    int ColumnCount,
    MatrixStorageOrder StorageOrder,
    ReadOnlyMemory<double> Values,
    DofMap? DofMap,
    string ScaleDescription);

/// <summary>
/// Read-only batch execution request with bounded concurrency (default 1 per ADR05).
/// </summary>
public sealed record BatchAnalysisRequest
{
    public BatchAnalysisRequest(
        IReadOnlyList<AnalysisInput> cases,
        int maxDegreeOfParallelism = 1,
        int? solverThreadLimit = null)
    {
        ArgumentNullException.ThrowIfNull(cases);
        if (cases.Count == 0)
        {
            throw new ArgumentException("Batch request must contain at least one analysis case.", nameof(cases));
        }

        if (maxDegreeOfParallelism < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDegreeOfParallelism), maxDegreeOfParallelism, "MaxDegreeOfParallelism must be >= 1.");
        }

        if (solverThreadLimit is int limit && limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(solverThreadLimit), limit, "SolverThreadLimit must be >= 1 when specified.");
        }

        var seenCaseIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (AnalysisInput input in cases)
        {
            ArgumentNullException.ThrowIfNull(input);
            if (!seenCaseIds.Add(input.CaseId))
            {
                throw new ArgumentException($"Duplicate CaseId '{input.CaseId}' in batch request.", nameof(cases));
            }
        }

        Cases = Array.AsReadOnly(cases.ToArray());
        MaxDegreeOfParallelism = maxDegreeOfParallelism;
        SolverThreadLimit = solverThreadLimit;
    }

    public IReadOnlyList<AnalysisInput> Cases { get; }
    public int MaxDegreeOfParallelism { get; }
    public int? SolverThreadLimit { get; }
}

public sealed record BatchProgressReport(
    int TotalCases,
    int CompletedCases,
    int FailedCases,
    int CancelledCases,
    string? CurrentCaseId,
    AnalysisStage CurrentStage);

public sealed record BatchAnalysisResult(
    ExecutionStatus ExecutionStatus,
    IReadOnlyList<AnalysisResult> ResultsOrderedByCaseId,
    int CompletedCount,
    int FailedCount,
    int CancelledCount,
    IReadOnlyList<Diagnostic> Diagnostics);
