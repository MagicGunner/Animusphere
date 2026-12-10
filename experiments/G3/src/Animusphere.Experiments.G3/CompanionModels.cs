using System.Text.Json.Serialization;

namespace Animusphere.Experiments.G3;

public enum NativeOp : int
{
    Dsygvd = 1,
    DggevxN = 2,
    Dggev = 3
}

public enum NativeReturnCode : int
{
    Ok = 0,
    ParamError = 1,
    NonFiniteOrStructureError = 2,
    CapacityOrBudgetError = 3,
    AllocFailed = 4,
    QueryAnomaly = 5,
    LapackNonZero = 6,
    InternalError = 7
}

public enum SpectrumCertificationStatus
{
    NotCertified = 0,
    CertifiedFullSpectrum = 1,
    InsufficientPositiveRoots = 2,
    RefusedGuard = 3,
    RefusedMathematical = 4,
    RefusedResourceBudget = 5,
    RefusedTimeout = 6,
    Cancelled = 7,
    RefusedNativeAllocation = 8
}

public enum InputSymmetryClassification
{
    StrictSymmetric = 0,
    NearSymmetric = 1,
    Asymmetric = 2
}

public enum DataSourceKind
{
    Synthetic = 0,
    FrozenMatlab = 1,
    ExternalImport = 2,
    Autonomous = 3
}

public enum CertificationTier
{
    Tier0GuardOrExactZero = 0,
    Tier1SymmetricReciprocalOnline = 1,
    Tier2HomogeneousQzOnline = 2,
    Tier3AExactRational = 3,
    Tier3BHighPrecisionBall = 4,
    Tier3CStrictSymCluster = 5,
    Tier3IExactInvolution = 6
}

/// <summary>
/// Frozen B2 Budget v1 limits (docs/tasks/B2/abi.md).
/// </summary>
public sealed record G3BudgetV1(
    int MaxOrder = 240,
    ulong MaxWorkCapBytes = 16UL * 1024UL * 1024UL,
    ulong MaxExplicitFp64StageBytes = 32UL * 1024UL * 1024UL,
    ulong MaxWorkerTreePeakBytes = 512UL * 1024UL * 1024UL,
    int SingleFp64TimeoutMs = 10_000,
    int FullPairTimeoutMs = 120_000,
    int BatchTimeoutMs = 7_200_000,
    int CancelGraceMs = 1_000,
    int MaxCertPrecisionBits = 288,
    int MaxExactBlockOrder = 32,
    bool AllowTier3 = true,
    bool AllowAsymmetric = false,
    bool VerifyLdlInertia = true,
    bool AllowInvolutionDecomp = true,
    int MaxInvolutionGenerators = 4,
    int MaxInvolutionNodes = 50_000,
    double MaxInvolutionSearchMs = 500.0);

public sealed record NativeManifestRecord(
    [property: JsonPropertyName("schemaVersion")] string SchemaVersion,
    [property: JsonPropertyName("rid")] string Rid,
    [property: JsonPropertyName("abiVersion")] string AbiVersion,
    [property: JsonPropertyName("libraryFileName")] string LibraryFileName,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("byteLength")] long ByteLength,
    [property: JsonPropertyName("architecture")] string Architecture,
    [property: JsonPropertyName("integerWidth")] string IntegerWidth,
    [property: JsonPropertyName("threading")] string Threading,
    [property: JsonPropertyName("openBlasVersion")] string OpenBlasVersion,
    [property: JsonPropertyName("openBlasTarballSha256")] string OpenBlasTarballSha256,
    [property: JsonPropertyName("lapackVersion")] string LapackVersion,
    [property: JsonPropertyName("authenticodeStatus")] string? AuthenticodeStatus,
    [property: JsonPropertyName("allowedSystemDependents")] string[]? AllowedSystemDependents);

/// <summary>ADR-0007 Group 1: Capability & Availability.</summary>
public sealed record BackendCapabilityRecord(
    string BackendId,
    string ImplementationVersion,
    string LibraryVersion,
    string AbiVersion,
    string NativeBinarySha256,
    string Rid,
    string IntegerWidth,
    int MaxOrder,
    int ThreadCount,
    ulong WorkCapBytes,
    ulong ExplicitStageCapBytes,
    ulong WorkerTreePeakCapBytes,
    string MemoryLimitMechanism,
    string CancellationMechanism,
    bool IsAvailable,
    string? UnavailableReason);

/// <summary>ADR-0007 Group 2: Input & Provenance.</summary>
public sealed record InputProvenanceRecord(
    string CaseLabel,
    DataSourceKind DataSource,
    string SourceCommitOrArchive,
    int Order,
    string StorageOrder,
    string KSha256ColMajor,
    string KgSha256ColMajor,
    string KSha256RowMajor,
    string KgSha256RowMajor,
    InputSymmetryClassification SymmetryClass,
    double KAsymmetryRelativeFrobenius,
    double KgAsymmetryRelativeFrobenius,
    bool IsDerivedSymmetrizedCopy,
    string? SourceKSha256,
    string? SourceKgSha256,
    int KBinaryScaleExponent,
    int KgBinaryScaleExponent,
    string DiagonalScaleDescription,
    string? DofReductionDigest,
    string ReconstructionVersion);

/// <summary>ADR-0007 Group 3: Ordered Solver Attempt Chain.</summary>
public sealed record SolverAttemptRecord(
    int SequenceIndex,
    int BlockId,
    int BlockOrder,
    CertificationTier Tier,
    string MethodId,
    string OptionsDescription,
    string SelectionRuleVersion,
    string Outcome,
    string ReasonCode,
    double ElapsedMilliseconds,
    ulong WorkspaceBytes,
    long WorkerPeakBytes,
    int? AbiReturnCode,
    int? LapackInfo,
    string? NextStepBasis)
{
    public NativeFailureDiagnostic? NativeFailure { get; init; }
}

public sealed record NativeFailureDiagnostic(
    string Stage, NativeOp Operation, int Order, ulong StageBudgetBytes,
    ulong WorkspaceBudgetBytes, ulong ProcessBudgetBytes, ulong QueriedWorkspaceBytes,
    ulong? FailedAllocationGrantedBytes, ulong? FailedAllocationRequestedBytes);

public sealed record LdlInertiaCheckRecord(
    int BlockId,
    string Label,
    double Shift,
    bool Verified,
    int NegativeCount,
    int PositiveCount,
    int ExpectedNegative,
    int ExpectedPositive,
    double CongruenceResidualBound,
    string Message);

public sealed record CertifiedComponentRecord(
    int BlockId,
    int Multiplicity,
    string Kind,
    double MuLo,
    double MuHi,
    double LambdaLo,
    double LambdaHi,
    double LambdaMid,
    double RelativeBound,
    string ExactLambdaLoRational,
    string ExactLambdaHiRational);

public sealed record PublishedClusterRecord(
    int ClusterIndex,
    int[] ModeIndices1Based,
    int Multiplicity,
    double LambdaLoDown,
    double LambdaHiUp,
    double[] LambdaMidValues,
    string ExactIntervalStr,
    double MaxRightResidual,
    double MaxLeftResidual,
    double[] SvdSingularValues,
    double SvdRankRatio,
    int NumericRank,
    string SubspaceProjectorSha256);

/// <summary>ADR-0007 Group 4: Spectrum Certification Record.</summary>
public sealed record SpectrumCertificationRecord(
    SpectrumCertificationStatus Status,
    string ReasonCode,
    CertificationTier HighestTier,
    string RouteSummary,
    string CertifierVersion,
    int Order,
    int RequestedCount,
    int PositiveCount,
    int NegativeCount,
    int InfiniteCount,
    int FloorCount,
    int ComplexCount,
    int UndecidableCount,
    int PublishedCount,
    int MissingCount,
    int[] ExactBlockOrders,
    bool IsKPositiveDefinite,
    double MaxOriginalRightResidual,
    double MaxOriginalLeftResidual,
    double MaxPublishedResidual,
    double WorstLambdaRelativeBound,
    double MinPublishedClusterSvdRatio,
    double MaxDavisKahanSinTheta,
    double TotalElapsedMilliseconds,
    long WorkerPeakWorkingSetBytes,
    long WorkerPeakJobCommitBytes,
    double[]? PublishedLambdas,
    double[]? PublishedVectorsColMajor,
    double[]? FullLambdas,
    IReadOnlyList<CertifiedComponentRecord> Components,
    IReadOnlyList<LdlInertiaCheckRecord> LdlInertiaChecks,
    double MaxPublishedLeftResidual = double.NaN,
    IReadOnlyList<PublishedClusterRecord>? PublishedClusters = null,
    [property: JsonIgnore] double[]? PublishedLeftVectorsColMajor = null,
    [property: JsonIgnore] double[]? FullRightVectorsColMajor = null,
    [property: JsonIgnore] double[]? FullLeftVectorsColMajor = null);

/// <summary>ADR-0007 Group 5: Explicit Release & Engineering Permissions.</summary>
public sealed record ReleasePermissionRecord(
    string BackendAdmissionStatus,
    string ModelApplicabilityStatus,
    string ClassificationStatus,
    string ConvergenceStatus,
    string EngineeringReleaseStatus,
    bool CanPublishEngineeringResults,
    string AdvisoryNote);

/// <summary>Complete G3 Companion Envelope returned alongside standard IGeneralizedEigenSolver results.</summary>
public sealed record G3CertificationEnvelope(
    string RunId,
    BackendCapabilityRecord Capability,
    InputProvenanceRecord Provenance,
    IReadOnlyList<SolverAttemptRecord> Attempts,
    SpectrumCertificationRecord Certification,
    ReleasePermissionRecord Permissions);
