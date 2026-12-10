using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Storage;

// JSON shapes of the project package. Enums are written by name; doubles use the shortest round-trip form,
// so every finite binary64 value (including -0) is restored bit for bit. Non-finite values cannot be written.

internal sealed record DiagnosticDto(
    string Code,
    DiagnosticSeverity Severity,
    AnalysisStage Stage,
    string Reason,
    string? CaseId,
    string? EntityId,
    double? NumericValue,
    string? Unit);

internal sealed record PackageEntryDto(string Path, long Length, string Sha256);

internal sealed record PackageManifestDto(
    string PackageSchemaVersion,
    string ContractSchemaVersion,
    string CreatedByVersion,
    string PinnedUpstreamCommit,
    DateTimeOffset CreatedUtc,
    DateTimeOffset SavedUtc,
    string Units,
    Guid ProjectId,
    string ProjectName,
    string InputSnapshotSha256,
    ResultStalenessState StalenessState,
    ExecutionStatus ExecutionStatus,
    ConvergenceStatus ConvergenceStatus,
    VerificationStatus AlgorithmBenchmarkStatus,
    VerificationStatus EngineeringAcceptanceStatus,
    IReadOnlyList<EigenvectorBinaryDescriptor> EigenvectorEntries,
    IReadOnlyList<PackageEntryDto> Entries,
    SelectionKeyDto? ActiveSelection,
    string? Notes);

internal sealed record SelectionKeyDto(
    ResultSourceKind SourceKind,
    string DatasetId,
    string ModelId,
    string ResultDigestSha256,
    LengthParameterKind LengthKind,
    int OriginalLengthIndex,
    int OriginalModeNumber,
    string? ClusterOrBasisId);

internal sealed record MaterialDto(
    string Id,
    string Name,
    MaterialModel Model,
    double ExMpa,
    double EyMpa,
    double NuX,
    double NuY,
    double ShearModulusMpa,
    UnitSystemId UnitSystem,
    string Source,
    bool IsShearModulusDerived,
    string? Notes);

internal sealed record NodeDto(int Id, double XMm, double ZMm, bool FreeU, bool FreeV, bool FreeW, bool FreeR);

internal sealed record StripDto(
    int Id,
    int StartNodeId,
    int EndNodeId,
    double ThicknessMm,
    string MaterialId,
    string RegionId,
    SectionRegionKind RegionKind);

internal sealed record MeshDto(
    string SectionId,
    SectionGeometrySourceKind SourceKind,
    SectionTopologyKind TopologyKind,
    string? TemplateVersion,
    string? ContentHash,
    IReadOnlyList<NodeDto> Nodes,
    IReadOnlyList<StripDto> Strips);

internal sealed record NodalStressDto(int NodeId, double StressMpa);

internal sealed record LoadingDto(
    string Id,
    LoadingInputKind InputKind,
    double? AxialForceN,
    double? MomentXMxNmm,
    double? MomentZMzNmm,
    MomentAxisConvention? AxisConvention,
    IReadOnlyList<NodalStressDto>? NodalStresses,
    string Source,
    string? Description);

internal sealed record PrecisionDto(
    int RequestedModeCount,
    bool IncludeClusterCompletion,
    double NormalizedResidualTolerance,
    double SymmetryTolerance,
    double PositiveEigenvalueFloor,
    string ToleranceVersion);

internal sealed record MemberSpecDto(double MemberLengthMm, EndConditionKind EndCondition, IReadOnlyList<int> LongitudinalTerms);

internal sealed record InputDto(
    string SchemaVersion,
    string Units,
    string CaseId,
    CaseOriginKind CaseOrigin,
    string Source,
    string? InputHash,
    AnalysisType AnalysisType,
    MaterialDto Material,
    MeshDto Mesh,
    LoadingDto Loading,
    IReadOnlyList<double>? HalfWavelengthsMm,
    MemberSpecDto? MemberAnalysis,
    PrecisionDto Precision)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? FixedAxialForceN { get; init; }
}

internal sealed record ProvenanceDto(
    ResultSourceKind SourceKind,
    string DatasetId,
    string ModelId,
    string ResultDigestSha256,
    string UnitsSummary,
    bool IsReadOnlyReference,
    bool IsSyntheticDevelopmentOnly,
    bool IsVerifiedTrustedManifest,
    ResultSourceKind? UnderlyingFrozenSourceKind,
    string? ImportChannel,
    string? SourcePathOrManifestId,
    string? UpstreamCommit);

internal sealed record ClassificationDto(
    ModeClassificationStatus Status,
    ModeClassificationMethod Method,
    string? MethodVersion,
    double? GlobalContribution,
    double? DistortionalContribution,
    double? LocalContribution,
    double? OtherOrEnergyDeviationContribution,
    string? ResidualMeaningNote,
    string? BasisDescription,
    string? UnclassifiedReason,
    bool IsEligibleForDesignCodeInput);

internal sealed record ModeDto(
    int ModeIndex,
    double LoadFactorLambda,
    double CriticalAxialForceN,
    double CriticalMomentXMxNmm,
    double CriticalMomentZMzNmm,
    ModeNormalizationRule NormalizationRule,
    double PreNormalizationScale,
    double NormalizedResidual,
    int ClusterId,
    ClassificationDto Classification);

internal sealed record DofMapDto(IReadOnlyList<int> ExternalNodeIds, IReadOnlyList<int> LongitudinalTerms);

internal sealed record PointDto(
    LengthParameterKind LengthKind,
    double LengthMm,
    EndConditionKind EndCondition,
    IReadOnlyList<int> LongitudinalTerms,
    int RequestedModeCount,
    int ValidPositiveRootCount,
    int MissingRootCount,
    IReadOnlyList<DiagnosticDto> Diagnostics,
    DofMapDto? DofMap,
    string? EigenvectorEntry,
    IReadOnlyList<ModeDto> Modes)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FsmBucklingPointStatus? BucklingStatus { get; init; }
}

internal sealed record RunManifestDto(
    string SchemaVersion,
    string InputHash,
    string MeshHash,
    string CoreVersion,
    string CoreCommit,
    string PinnedUpstreamCommit,
    string MethodVersion,
    string ToleranceVersion,
    string RuntimePlatform,
    string ProcessArchitecture,
    string SolverBackendName,
    string SolverBackendVersion,
    int ThreadCount,
    string? EvidenceId,
    string ApplicableScope,
    string? DesignCodeStandardVersion,
    string DesignCodeStandardApplicability);

internal sealed record ReferenceStressDto(
    string LoadingId,
    string? MeshContentHash,
    IReadOnlyList<NodalStressDto> NodalStresses,
    double ReferenceAxialForceN,
    double ReferenceMomentXMxNmm,
    double ReferenceMomentZMzNmm,
    double BackCalculatedAxialForceN,
    double BackCalculatedMomentXMxNmm,
    double BackCalculatedMomentZMzNmm,
    double AxialForceIntegrationResidualN,
    double MomentXIntegrationResidualNmm,
    double MomentZIntegrationResidualNmm,
    IReadOnlyList<DiagnosticDto> Diagnostics);

internal sealed record AnalysisResultDto(
    string CaseId,
    CaseOriginKind CaseOrigin,
    AnalysisType AnalysisType,
    ExecutionStatus ExecutionStatus,
    ConvergenceStatus ConvergenceStatus,
    VerificationStatus AlgorithmBenchmarkStatus,
    VerificationStatus EngineeringAcceptanceStatus,
    RunManifestDto Manifest,
    ReferenceStressDto? ReferenceStress,
    IReadOnlyList<PointDto> Points,
    IReadOnlyList<DiagnosticDto> Diagnostics)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReferenceStressDto? FixedStress { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SignatureScanTrace? SignatureScan { get; init; }
}

internal sealed record ResultDto(
    string ResultId,
    ProvenanceDto Provenance,
    ResultStalenessState StalenessState,
    ModeClassificationStatus SummaryClassificationStatus,
    string ClassificationNotice,
    bool IsEligibleForDesignCodeInput,
    string? BoundInputHash,
    string? BoundMeshHash,
    MeshDto? ResultSectionMesh,
    AnalysisResultDto? AnalysisResult,
    int? LengthCount,
    int? ModeCountPerLength);

internal static class PackageJson
{
    public static JsonSerializerOptions CreateOptions(int maxDepth) => new()
    {
        WriteIndented = true,
        MaxDepth = maxDepth,
        NumberHandling = JsonNumberHandling.Strict,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
}
