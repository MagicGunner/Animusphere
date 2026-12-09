using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

public enum CfsmDecompositionStatus
{
    Unclassified = 0,
    Available = 1,
    NotSupported = 2
}

public enum CfsmModalGroup
{
    Local = 1,
    Distortional = 2,
    Global = 3,
    Other = 4
}

/// <summary>Original zero-based length index and one-based mode number in the certified run.</summary>
public sealed record CfsmDecompositionRequest(
    AnalysisInput Input,
    AnalysisResult Result,
    int OriginalLengthIndex,
    int OriginalModeNumber);

/// <summary>Reproducible identity of the reference, basis configuration, metric and numerical cutoffs.</summary>
public sealed record CfsmProjectionDefinition(
    string ReferenceCommit,
    string MethodVersion,
    string BasisConfigurationId,
    string MetricId,
    string ToleranceVersion);

/// <summary>A percentage in the declared metric. A component vector, when present, uses raw DofMap order.</summary>
public sealed record CfsmGroupContribution(
    CfsmModalGroup Group,
    double ParticipationPercent,
    int BasisRank,
    ReadOnlyMemory<double>? ComponentVector = null);

/// <summary>
/// Matching evidence under the recorded metric. Reconstruction residual is a dimensionless
/// relative norm and is separate from eigenpair residual and group participation.
/// </summary>
public sealed record CfsmProjectionEvidence(
    CfsmProjectionDefinition Definition,
    double RelativeReconstructionResidual,
    double? MaximumSubspaceAngleRadians,
    string ReliabilityReason);

/// <summary>
/// For a complete near/repeated root cluster, OriginalModeNumbers contains every member and
/// participation describes the whole subspace. Component vectors remain absent for a cluster.
/// Unclassified or unsupported results have no contributions and carry a diagnostic.
/// </summary>
public sealed record CfsmDecompositionResult(
    CfsmDecompositionStatus Status,
    int OriginalLengthIndex,
    IReadOnlyList<int> OriginalModeNumbers,
    int? ClusterId,
    IReadOnlyList<CfsmGroupContribution> Contributions,
    CfsmProjectionEvidence? Evidence,
    IReadOnlyList<Diagnostic> Diagnostics);

public interface ICfsmDecompositionService
{
    ValueTask<CfsmDecompositionResult> DecomposeAsync(
        CfsmDecompositionRequest request,
        CancellationToken cancellationToken);
}
