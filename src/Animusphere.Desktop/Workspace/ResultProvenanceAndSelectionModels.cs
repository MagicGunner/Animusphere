using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Workspace;

/// <summary>
/// Actual provenance of any result surfaced in the desktop workspace per ADR-0008.
/// Every source kind is tracked distinctly; verified external frozen imports also retain
/// their underlying frozen source identity and import channel.
/// </summary>
public enum ResultSourceKind
{
    None = 0,
    FrozenMatlab = 1,
    ExternalImport = 2,
    Synthetic = 3,
    Autonomous = 4,
    InternalMatlabExperiment = 5
}

/// <summary>
/// Immutable provenance metadata attached to a desktop workspace result.
/// </summary>
public sealed record ResultProvenanceDescriptor
{
    public ResultProvenanceDescriptor(
        ResultSourceKind sourceKind,
        string datasetId,
        string modelId,
        string resultDigestSha256,
        string unitsSummary,
        bool isReadOnlyReference,
        bool isSyntheticDevelopmentOnly = false,
        bool isVerifiedTrustedManifest = false,
        ResultSourceKind? underlyingFrozenSourceKind = null,
        string? importChannel = null,
        string? sourcePathOrManifestId = null,
        string? upstreamCommit = null)
    {
        if (!Enum.IsDefined(sourceKind) || sourceKind == ResultSourceKind.None)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceKind), sourceKind, "Result provenance requires a concrete source kind.");
        }

        if (underlyingFrozenSourceKind is { } underlying && (!Enum.IsDefined(underlying) || underlying == ResultSourceKind.None))
        {
            throw new ArgumentOutOfRangeException(nameof(underlyingFrozenSourceKind), underlying, "Underlying frozen source kind must be valid when specified.");
        }

        if (string.IsNullOrWhiteSpace(datasetId))
        {
            throw new ArgumentException("Dataset ID must be non-empty.", nameof(datasetId));
        }

        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new ArgumentException("Model ID must be non-empty.", nameof(modelId));
        }

        if (string.IsNullOrWhiteSpace(resultDigestSha256))
        {
            throw new ArgumentException("Result digest SHA-256 must be non-empty.", nameof(resultDigestSha256));
        }

        if (string.IsNullOrWhiteSpace(unitsSummary))
        {
            throw new ArgumentException("Units summary must be non-empty.", nameof(unitsSummary));
        }

        if (sourceKind == ResultSourceKind.Synthetic && !isSyntheticDevelopmentOnly)
        {
            throw new ArgumentException("Synthetic results must explicitly declare IsSyntheticDevelopmentOnly = true.", nameof(isSyntheticDevelopmentOnly));
        }

        if (sourceKind == ResultSourceKind.ExternalImport &&
            underlyingFrozenSourceKind == ResultSourceKind.FrozenMatlab &&
            string.IsNullOrWhiteSpace(importChannel))
        {
            throw new ArgumentException("Verified external frozen copies must record their import channel alongside frozen identity.", nameof(importChannel));
        }

        SourceKind = sourceKind;
        DatasetId = datasetId.Trim();
        ModelId = modelId.Trim();
        ResultDigestSha256 = resultDigestSha256.Trim();
        UnitsSummary = unitsSummary.Trim();
        IsReadOnlyReference = isReadOnlyReference;
        IsSyntheticDevelopmentOnly = isSyntheticDevelopmentOnly;
        IsVerifiedTrustedManifest = isVerifiedTrustedManifest;
        UnderlyingFrozenSourceKind = underlyingFrozenSourceKind;
        ImportChannel = string.IsNullOrWhiteSpace(importChannel) ? null : importChannel.Trim();
        SourcePathOrManifestId = string.IsNullOrWhiteSpace(sourcePathOrManifestId) ? null : sourcePathOrManifestId.Trim();
        UpstreamCommit = string.IsNullOrWhiteSpace(upstreamCommit) ? null : upstreamCommit.Trim();
    }

    public ResultSourceKind SourceKind { get; }
    public string DatasetId { get; }
    public string ModelId { get; }
    public string ResultDigestSha256 { get; }
    public string UnitsSummary { get; }
    public bool IsReadOnlyReference { get; }
    public bool IsSyntheticDevelopmentOnly { get; }
    public bool IsVerifiedTrustedManifest { get; }
    public ResultSourceKind? UnderlyingFrozenSourceKind { get; }
    public string? ImportChannel { get; }
    public string? SourcePathOrManifestId { get; }
    public string? UpstreamCommit { get; }
}

/// <summary>
/// Single-source selection key defined by ADR-0008.
/// Uniquely identifies an eigenpair by provenance, dataset/model/result digest, length kind and
/// original 0-based length index, original 1-based mode number, optional cluster/basis ID
/// (explicitly null when unknown), and active project edit version.
/// Sorting, filtering, or zooming preserves original indices and never looks up by lambda.
/// </summary>
public sealed record ModeSelectionKey
{
    public ModeSelectionKey(
        ResultSourceKind sourceKind,
        string datasetId,
        string modelId,
        string resultDigestSha256,
        LengthParameterKind lengthKind,
        int originalLengthIndex,
        int originalModeNumber,
        string? clusterOrBasisId,
        long projectVersion)
    {
        if (!Enum.IsDefined(sourceKind) || sourceKind == ResultSourceKind.None)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceKind), sourceKind, "Selection key requires a concrete source kind.");
        }

        if (string.IsNullOrWhiteSpace(datasetId))
        {
            throw new ArgumentException("Dataset ID must be non-empty.", nameof(datasetId));
        }

        if (string.IsNullOrWhiteSpace(modelId))
        {
            throw new ArgumentException("Model ID must be non-empty.", nameof(modelId));
        }

        if (string.IsNullOrWhiteSpace(resultDigestSha256))
        {
            throw new ArgumentException("Result digest SHA-256 must be non-empty.", nameof(resultDigestSha256));
        }

        if (!Enum.IsDefined(lengthKind))
        {
            throw new ArgumentOutOfRangeException(nameof(lengthKind), lengthKind, "Unknown length parameter kind.");
        }

        if (originalLengthIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(originalLengthIndex), originalLengthIndex, "Original length index is 0-based and must be >= 0.");
        }

        if (originalModeNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(originalModeNumber), originalModeNumber, "Original mode number is 1-based and must be >= 1.");
        }

        if (projectVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(projectVersion), projectVersion, "Project version must be >= 0.");
        }

        SourceKind = sourceKind;
        DatasetId = datasetId.Trim();
        ModelId = modelId.Trim();
        ResultDigestSha256 = resultDigestSha256.Trim();
        LengthKind = lengthKind;
        OriginalLengthIndex = originalLengthIndex;
        OriginalModeNumber = originalModeNumber;
        ClusterOrBasisId = string.IsNullOrWhiteSpace(clusterOrBasisId) ? null : clusterOrBasisId.Trim();
        ProjectVersion = projectVersion;
    }

    public ResultSourceKind SourceKind { get; }
    public string DatasetId { get; }
    public string ModelId { get; }
    public string ResultDigestSha256 { get; }
    public LengthParameterKind LengthKind { get; }

    /// <summary>Zero-based original length index in the underlying dataset (e.g. 0..99).</summary>
    public int OriginalLengthIndex { get; }

    /// <summary>One-based display ordinal corresponding to <see cref="OriginalLengthIndex"/> + 1.</summary>
    public int DisplayLengthOrdinal => OriginalLengthIndex + 1;

    /// <summary>One-based original mode index in the underlying dataset (e.g. 1..10).</summary>
    public int OriginalModeNumber { get; }

    /// <summary>Explicitly null when cluster or degenerate basis identity is unknown.</summary>
    public string? ClusterOrBasisId { get; }

    /// <summary>Active workspace edit version at the time the selection was created.</summary>
    public long ProjectVersion { get; }
}

/// <summary>
/// Immutable identity and read-only metadata for the result currently attached to the active workspace.
/// Reuses core <see cref="AnalysisResult"/>, <see cref="SectionMesh"/>, <see cref="ResultStalenessState"/>,
/// and <see cref="ModeClassificationStatus"/> without duplicating core contracts.
/// </summary>
public sealed record WorkspaceResultDescriptor
{
    public WorkspaceResultDescriptor(
        string resultId,
        ResultProvenanceDescriptor provenance,
        long boundProjectVersion,
        ResultStalenessState stalenessState,
        ModeClassificationStatus summaryClassificationStatus,
        string classificationNotice,
        bool isEligibleForDesignCodeInput = false,
        string? boundInputHash = null,
        string? boundMeshHash = null,
        SectionMesh? resultSectionMesh = null,
        AnalysisResult? analysisResult = null,
        int? lengthCount = null,
        int? modeCountPerLength = null)
    {
        if (string.IsNullOrWhiteSpace(resultId))
        {
            throw new ArgumentException("Result ID must be non-empty.", nameof(resultId));
        }

        ArgumentNullException.ThrowIfNull(provenance);
        if (!Enum.IsDefined(stalenessState))
        {
            throw new ArgumentOutOfRangeException(nameof(stalenessState));
        }

        if (!Enum.IsDefined(summaryClassificationStatus))
        {
            throw new ArgumentOutOfRangeException(nameof(summaryClassificationStatus));
        }

        if (string.IsNullOrWhiteSpace(classificationNotice))
        {
            throw new ArgumentException("Classification notice must be explicitly populated.", nameof(classificationNotice));
        }

        if (isEligibleForDesignCodeInput)
        {
            throw new NotSupportedException("Design-code eligibility cannot be enabled in Alpha 2.");
        }

        ResultId = resultId.Trim();
        Provenance = provenance;
        BoundProjectVersion = boundProjectVersion;
        StalenessState = stalenessState;
        SummaryClassificationStatus = summaryClassificationStatus;
        ClassificationNotice = classificationNotice.Trim();
        IsEligibleForDesignCodeInput = false;
        BoundInputHash = string.IsNullOrWhiteSpace(boundInputHash) ? null : boundInputHash.Trim();
        BoundMeshHash = string.IsNullOrWhiteSpace(boundMeshHash) ? null : boundMeshHash.Trim();
        ResultSectionMesh = resultSectionMesh;
        AnalysisResult = analysisResult;
        LengthCount = lengthCount ?? analysisResult?.Points.Count;
        ModeCountPerLength = modeCountPerLength;
    }

    public string ResultId { get; }
    public ResultProvenanceDescriptor Provenance { get; }
    public long BoundProjectVersion { get; }
    public ResultStalenessState StalenessState { get; }
    public ModeClassificationStatus SummaryClassificationStatus { get; }
    public string ClassificationNotice { get; }
    public bool IsEligibleForDesignCodeInput { get; }
    public string? BoundInputHash { get; }
    public string? BoundMeshHash { get; }
    public SectionMesh? ResultSectionMesh { get; }
    public AnalysisResult? AnalysisResult { get; }
    public int? LengthCount { get; }
    public int? ModeCountPerLength { get; }

    public bool IsRestoredFromProject { get; init; }
    public bool IsReadOnlyReference => Provenance.IsReadOnlyReference;
}

/// <summary>
/// Single-source eigenpair resolved from a validated <see cref="ModeSelectionKey"/>.
/// Shared read-only between curve (ALPHA-UI) and 3D mode (ALPHA-M) views so both display
/// the exact same length, load factor lambda, and raw eigenvector without interpolation or fallback.
/// </summary>
public sealed record ResolvedEigenpair
{
    public ResolvedEigenpair(
        ModeSelectionKey key,
        ResultProvenanceDescriptor provenance,
        SectionMesh mesh,
        LengthParameterKind lengthKind,
        double lengthMm,
        EndConditionKind endCondition,
        IReadOnlyList<int> longitudinalTerms,
        BucklingMode mode,
        string unitsNote,
        string? clusterLimitationNote = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(longitudinalTerms);
        ArgumentNullException.ThrowIfNull(mode);

        if (!Enum.IsDefined(lengthKind) || !Enum.IsDefined(endCondition))
        {
            throw new ArgumentException("Unknown length kind or end condition.");
        }

        if (longitudinalTerms.Count == 0)
        {
            throw new ArgumentException("At least one longitudinal term is required.", nameof(longitudinalTerms));
        }

        if (string.IsNullOrWhiteSpace(unitsNote))
        {
            throw new ArgumentException("Units note must be non-empty.", nameof(unitsNote));
        }

        Key = key;
        Provenance = provenance;
        Mesh = mesh;
        LengthKind = lengthKind;
        LengthMm = UnitConverter.RequirePositiveFinite(lengthMm, nameof(lengthMm));
        EndCondition = endCondition;
        LongitudinalTerms = Array.AsReadOnly(longitudinalTerms.ToArray());
        Mode = mode;
        UnitsNote = unitsNote.Trim();
        ClusterLimitationNote = string.IsNullOrWhiteSpace(clusterLimitationNote) ? null : clusterLimitationNote.Trim();
    }

    public ModeSelectionKey Key { get; }
    public ResultProvenanceDescriptor Provenance { get; }
    public SectionMesh Mesh { get; }
    public LengthParameterKind LengthKind { get; }
    public double LengthMm { get; }
    public EndConditionKind EndCondition { get; }
    public IReadOnlyList<int> LongitudinalTerms { get; }
    public BucklingMode Mode { get; }
    public string UnitsNote { get; }
    public string? ClusterLimitationNote { get; }
}
