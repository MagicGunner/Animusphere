using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

public enum EndConditionKind
{
    /// <summary>Simply supported at both ends (S-S).</summary>
    SimplySupported = 0,

    /// <summary>Clamped at both ends (C-C).</summary>
    ClampedClamped = 1,

    /// <summary>Simply supported at y = 0 (xi = 0) and clamped at y = L (xi = 1) (S-C).</summary>
    SimplySupportedClamped = 2
}

public enum AnalysisType
{
    /// <summary>Traditional CUFSM Signature Curve: half-wavelength sweep with fixed S-S and m = 1.</summary>
    SignatureCurve = 0,

    /// <summary>General Boundary Conditions member analysis at a physical member length L with selected end condition and longitudinal term set.</summary>
    GeneralBoundaryMember = 1
}

public enum LengthParameterKind
{
    HalfWavelength = 0,
    PhysicalMemberLength = 1
}

public sealed record SignatureSweepSpecification
{
    private static readonly IReadOnlyList<int> FixedSingleTerm = Array.AsReadOnly(new[] { 1 });

    public SignatureSweepSpecification(IReadOnlyList<double> halfWavelengthsMm)
    {
        ArgumentNullException.ThrowIfNull(halfWavelengthsMm);
        if (halfWavelengthsMm.Count == 0)
        {
            throw new ArgumentException("At least one positive half-wavelength is required.", nameof(halfWavelengthsMm));
        }

        var copy = new double[halfWavelengthsMm.Count];
        for (int i = 0; i < halfWavelengthsMm.Count; i++)
        {
            copy[i] = UnitConverter.RequirePositiveFinite(halfWavelengthsMm[i], nameof(halfWavelengthsMm));
        }

        HalfWavelengthsMm = Array.AsReadOnly(copy);
    }

    public IReadOnlyList<double> HalfWavelengthsMm { get; }
    public EndConditionKind EndCondition => EndConditionKind.SimplySupported;
    public IReadOnlyList<int> LongitudinalTerms => FixedSingleTerm;
    public LengthParameterKind LengthKind => LengthParameterKind.HalfWavelength;
}

public sealed record MemberAnalysisSpecification
{
    public MemberAnalysisSpecification(
        double memberLengthMm,
        EndConditionKind endCondition,
        IReadOnlyList<int> longitudinalTerms)
    {
        MemberLengthMm = UnitConverter.RequirePositiveFinite(memberLengthMm, nameof(memberLengthMm));
        if (!Enum.IsDefined(endCondition))
        {
            throw new ArgumentOutOfRangeException(nameof(endCondition), endCondition, "Unsupported end condition for v1.");
        }

        ArgumentNullException.ThrowIfNull(longitudinalTerms);
        if (longitudinalTerms.Count == 0)
        {
            throw new ArgumentException("At least one positive longitudinal term is required.", nameof(longitudinalTerms));
        }

        var copy = new int[longitudinalTerms.Count];
        int prev = 0;
        for (int i = 0; i < longitudinalTerms.Count; i++)
        {
            int m = longitudinalTerms[i];
            if (m <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(longitudinalTerms), m, "Longitudinal term numbers must be >= 1.");
            }

            if (i > 0 && m <= prev)
            {
                throw new ArgumentException(
                    $"Longitudinal terms must be strictly ascending without duplicates (found {m} after {prev}).",
                    nameof(longitudinalTerms));
            }

            copy[i] = m;
            prev = m;
        }

        EndCondition = endCondition;
        LongitudinalTerms = Array.AsReadOnly(copy);
    }

    public double MemberLengthMm { get; }
    public EndConditionKind EndCondition { get; }
    public IReadOnlyList<int> LongitudinalTerms { get; }
    public LengthParameterKind LengthKind => LengthParameterKind.PhysicalMemberLength;
}

public sealed record SolverPrecisionOptions
{
    public SolverPrecisionOptions(
        int requestedModeCount = 10,
        bool includeClusterCompletion = true,
        double normalizedResidualTolerance = 1e-8,
        double symmetryTolerance = 1e-10,
        double positiveEigenvalueFloor = 1e-12,
        string toleranceVersion = "draft-v1")
    {
        if (requestedModeCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(requestedModeCount), requestedModeCount, "Requested mode count k must be >= 1.");
        }

        if (string.IsNullOrWhiteSpace(toleranceVersion))
        {
            throw new ArgumentException("Tolerance version must be non-empty.", nameof(toleranceVersion));
        }

        RequestedModeCount = requestedModeCount;
        IncludeClusterCompletion = includeClusterCompletion;
        NormalizedResidualTolerance = UnitConverter.RequirePositiveFinite(normalizedResidualTolerance, nameof(normalizedResidualTolerance));
        SymmetryTolerance = UnitConverter.RequirePositiveFinite(symmetryTolerance, nameof(symmetryTolerance));
        PositiveEigenvalueFloor = UnitConverter.RequirePositiveFinite(positiveEigenvalueFloor, nameof(positiveEigenvalueFloor));
        ToleranceVersion = toleranceVersion;
    }

    public int RequestedModeCount { get; }
    public bool IncludeClusterCompletion { get; }
    public double NormalizedResidualTolerance { get; }
    public double SymmetryTolerance { get; }
    public double PositiveEigenvalueFloor { get; }
    public string ToleranceVersion { get; }

    public static SolverPrecisionOptions Default { get; } = new();
}

/// <summary>
/// Frozen read-only analysis request. Strictly separates Signature Curve half-wavelength sweeps
/// from General Boundary Conditions physical member length analyses.
/// </summary>
public sealed record AnalysisInput
{
    private AnalysisInput(
        string schemaVersion,
        string caseId,
        CaseOriginKind caseOrigin,
        MaterialDefinition material,
        SectionMesh mesh,
        LoadingDefinition loading,
        AnalysisType analysisType,
        SignatureSweepSpecification? signatureSweep,
        MemberAnalysisSpecification? memberAnalysis,
        SolverPrecisionOptions precision,
        string source,
        string? inputHash,
        double? fixedAxialForceN = null)
    {
        SchemaVersion = schemaVersion;
        CaseId = caseId;
        CaseOrigin = caseOrigin;
        Material = material;
        Mesh = mesh;
        Loading = loading;
        AnalysisType = analysisType;
        SignatureSweep = signatureSweep;
        MemberAnalysis = memberAnalysis;
        Precision = precision;
        Source = source;
        InputHash = inputHash;
        FixedAxialForceN = fixedAxialForceN;
    }

    public string SchemaVersion { get; }
    public string CaseId { get; }
    public CaseOriginKind CaseOrigin { get; }
    public MaterialDefinition Material { get; }
    public SectionMesh Mesh { get; }
    public LoadingDefinition Loading { get; }
    public AnalysisType AnalysisType { get; }
    public SignatureSweepSpecification? SignatureSweep { get; }
    public MemberAnalysisSpecification? MemberAnalysis { get; }
    public SolverPrecisionOptions Precision { get; }
    public string Source { get; }
    public string? InputHash { get; }

    /// <summary>
    /// Held axial preload in N (positive compression), including zero for a fixed loading path.
    /// Null denotes scaling the existing Loading alone.
    /// </summary>
    public double? FixedAxialForceN { get; }

    public static AnalysisInput CreateSignatureSweep(
        string caseId,
        CaseOriginKind caseOrigin,
        MaterialDefinition material,
        SectionMesh mesh,
        LoadingDefinition loading,
        SignatureSweepSpecification signatureSweep,
        SolverPrecisionOptions? precision = null,
        string source = "UserInput",
        string? inputHash = null,
        double? fixedAxialForceN = null)
    {
        ValidateCommon(caseId, material, mesh, loading, source);
        if (!Enum.IsDefined(caseOrigin))
            throw new ArgumentOutOfRangeException(nameof(caseOrigin));
        ArgumentNullException.ThrowIfNull(signatureSweep);
        if (fixedAxialForceN is double preload)
            UnitConverter.RequireFinite(preload, nameof(fixedAxialForceN));

        return new AnalysisInput(
            ContractMetadata.ContractSchemaVersion,
            caseId,
            caseOrigin,
            material,
            mesh,
            loading,
            AnalysisType.SignatureCurve,
            signatureSweep,
            memberAnalysis: null,
            precision ?? SolverPrecisionOptions.Default,
            source,
            inputHash,
            fixedAxialForceN);
    }

    public static AnalysisInput CreateMemberAnalysis(
        string caseId,
        CaseOriginKind caseOrigin,
        MaterialDefinition material,
        SectionMesh mesh,
        LoadingDefinition loading,
        MemberAnalysisSpecification memberAnalysis,
        SolverPrecisionOptions? precision = null,
        string source = "UserInput",
        string? inputHash = null,
        double? fixedAxialForceN = null)
    {
        ValidateCommon(caseId, material, mesh, loading, source);
        if (!Enum.IsDefined(caseOrigin))
            throw new ArgumentOutOfRangeException(nameof(caseOrigin));
        ArgumentNullException.ThrowIfNull(memberAnalysis);
        if (fixedAxialForceN is double preload)
            UnitConverter.RequireFinite(preload, nameof(fixedAxialForceN));

        return new AnalysisInput(
            ContractMetadata.ContractSchemaVersion,
            caseId,
            caseOrigin,
            material,
            mesh,
            loading,
            AnalysisType.GeneralBoundaryMember,
            signatureSweep: null,
            memberAnalysis,
            precision ?? SolverPrecisionOptions.Default,
            source,
            inputHash,
            fixedAxialForceN);
    }

    private static void ValidateCommon(
        string caseId,
        MaterialDefinition material,
        SectionMesh mesh,
        LoadingDefinition loading,
        string source)
    {
        if (string.IsNullOrWhiteSpace(caseId))
        {
            throw new ArgumentException("Case ID must be non-empty.", nameof(caseId));
        }

        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("Source must be non-empty.", nameof(source));
        }

        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(loading);
        if (material.UnitSystem != UnitSystemId.CanonicalMillimeterNewtonMpa)
            throw new ArgumentException("Convert all upstream quantities to N, mm and MPa before analysis.", nameof(material));
        if (mesh.Strips.Any(strip => strip.MaterialId != material.Id))
            throw new ArgumentException("Every strip must reference the analysis material.", nameof(mesh));
        if (loading.NodalStresses is { } stresses &&
            (stresses.Count != mesh.Nodes.Count ||
             stresses.Any(entry => !mesh.ExternalNodeIdToIndex.ContainsKey(entry.NodeId))))
            throw new ArgumentException("Nodal stresses must cover exactly the mesh node IDs.", nameof(loading));
        if (loading.CentroidalLoading is { AxisConvention: not MomentAxisConvention.CentroidalGeometricAxes })
            throw new NotSupportedException("Principal-axis loading is held pending A-01 verification.");
    }
}

public enum ModeNormalizationRule
{
    MaxAbsoluteComponentUnit = 0,
    L2UnitNorm = 1,
    Custom = 2
}

public enum ModeClassificationMethod
{
    None = 0,
    TraditionalCfsm = 1,
    ForceBasedFcFsm = 2
}

public sealed record ModeClassificationResult
{
    private ModeClassificationResult(
        ModeClassificationStatus status,
        ModeClassificationMethod method,
        string? methodVersion,
        double? globalContribution,
        double? distortionalContribution,
        double? localContribution,
        double? otherOrEnergyDeviationContribution,
        string? residualMeaningNote,
        string? basisDescription,
        string? unclassifiedReason,
        bool isEligibleForDesignCodeInput)
    {
        Status = status;
        Method = method;
        MethodVersion = methodVersion;
        GlobalContribution = globalContribution;
        DistortionalContribution = distortionalContribution;
        LocalContribution = localContribution;
        OtherOrEnergyDeviationContribution = otherOrEnergyDeviationContribution;
        ResidualMeaningNote = residualMeaningNote;
        BasisDescription = basisDescription;
        UnclassifiedReason = unclassifiedReason;
        IsEligibleForDesignCodeInput = isEligibleForDesignCodeInput;
    }

    public ModeClassificationStatus Status { get; }
    public ModeClassificationMethod Method { get; }
    public string? MethodVersion { get; }
    public double? GlobalContribution { get; }
    public double? DistortionalContribution { get; }
    public double? LocalContribution { get; }

    /// <summary>
    /// For TraditionalCfsm this is the 'Other' basis group share.
    /// For ForceBasedFcFsm this is the signed deviation 100% - (G + D + L) and MUST NOT be labeled as TraditionalCfsm 'Other'.
    /// </summary>
    public double? OtherOrEnergyDeviationContribution { get; }

    public string? ResidualMeaningNote { get; }
    public string? BasisDescription { get; }
    public string? UnclassifiedReason { get; }

    /// <summary>
    /// Always false for unclassified, mixed, failed, or unverified modes so downstream design checks
    /// cannot silently consume unverified buckling modes.
    /// </summary>
    public bool IsEligibleForDesignCodeInput { get; }

    public static ModeClassificationResult CreateUnclassified(
        string reason,
        ModeClassificationMethod method = ModeClassificationMethod.None,
        string? methodVersion = null)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Unclassified modes must provide an explicit reason.", nameof(reason));
        }

        return new ModeClassificationResult(
            status: ModeClassificationStatus.Unclassified,
            method: method,
            methodVersion: methodVersion,
            globalContribution: null,
            distortionalContribution: null,
            localContribution: null,
            otherOrEnergyDeviationContribution: null,
            residualMeaningNote: null,
            basisDescription: null,
            unclassifiedReason: reason,
            isEligibleForDesignCodeInput: false);
    }

    public static ModeClassificationResult CreateClassified(
        ModeClassificationStatus status,
        ModeClassificationMethod method,
        string methodVersion,
        double globalContribution,
        double distortionalContribution,
        double localContribution,
        double otherOrEnergyDeviationContribution,
        string residualMeaningNote,
        string basisDescription,
        bool isEligibleForDesignCodeInput = false)
    {
        if (status is not (ModeClassificationStatus.Classified or ModeClassificationStatus.Mixed))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Status must be Classified or Mixed.");
        }

        if (!Enum.IsDefined(method) || method == ModeClassificationMethod.None)
        {
            throw new ArgumentException("A concrete classification method must be specified.", nameof(method));
        }

        if (string.IsNullOrWhiteSpace(methodVersion))
        {
            throw new ArgumentException("Method version must be non-empty.", nameof(methodVersion));
        }

        if (string.IsNullOrWhiteSpace(residualMeaningNote))
        {
            throw new ArgumentException("Residual meaning note must clarify cFSM Other vs fcFSM energy deviation.", nameof(residualMeaningNote));
        }

        if (string.IsNullOrWhiteSpace(basisDescription))
        {
            throw new ArgumentException("Basis description must be non-empty.", nameof(basisDescription));
        }

        UnitConverter.RequireFinite(globalContribution, nameof(globalContribution));
        UnitConverter.RequireFinite(distortionalContribution, nameof(distortionalContribution));
        UnitConverter.RequireFinite(localContribution, nameof(localContribution));
        UnitConverter.RequireFinite(otherOrEnergyDeviationContribution, nameof(otherOrEnergyDeviationContribution));

        if (isEligibleForDesignCodeInput)
            throw new NotSupportedException("Classification alone cannot authorize design-code input in v1.");

        return new ModeClassificationResult(
            status,
            method,
            methodVersion,
            globalContribution,
            distortionalContribution,
            localContribution,
            otherOrEnergyDeviationContribution,
            residualMeaningNote,
            basisDescription,
            unclassifiedReason: null,
            isEligibleForDesignCodeInput: false);
    }
}

public sealed record BucklingMode
{
    private readonly double[] _rawEigenvector;

    public BucklingMode(
        int modeIndex,
        double loadFactorLambda,
        double criticalAxialForceN,
        double criticalMomentXMxNmm,
        double criticalMomentZMzNmm,
        ReadOnlySpan<double> rawEigenvector,
        DofMap dofMap,
        ModeNormalizationRule normalizationRule,
        double preNormalizationScale,
        double normalizedResidual,
        int clusterId,
        ModeClassificationResult classification)
    {
        if (modeIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(modeIndex), modeIndex, "Mode index is 1-based and must be >= 1.");
        }

        ArgumentNullException.ThrowIfNull(dofMap);
        ArgumentNullException.ThrowIfNull(classification);

        if (rawEigenvector.Length != dofMap.TotalDofCount)
        {
            throw new ArgumentException(
                $"Raw eigenvector length ({rawEigenvector.Length}) must match DofMap.TotalDofCount ({dofMap.TotalDofCount}).",
                nameof(rawEigenvector));
        }

        LoadFactorLambda = UnitConverter.RequirePositiveFinite(loadFactorLambda, nameof(loadFactorLambda));
        CriticalAxialForceN = UnitConverter.RequireFinite(criticalAxialForceN, nameof(criticalAxialForceN));
        CriticalMomentXMxNmm = UnitConverter.RequireFinite(criticalMomentXMxNmm, nameof(criticalMomentXMxNmm));
        CriticalMomentZMzNmm = UnitConverter.RequireFinite(criticalMomentZMzNmm, nameof(criticalMomentZMzNmm));
        PreNormalizationScale = UnitConverter.RequirePositiveFinite(preNormalizationScale, nameof(preNormalizationScale));
        NormalizedResidual = UnitConverter.RequireFinite(normalizedResidual, nameof(normalizedResidual));
        if (NormalizedResidual < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(normalizedResidual), normalizedResidual, "Normalized residual cannot be negative.");
        }

        if (clusterId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(clusterId), clusterId, "Cluster ID cannot be negative.");
        }

        _rawEigenvector = rawEigenvector.ToArray();
        for (int i = 0; i < _rawEigenvector.Length; i++)
        {
            if (!double.IsFinite(_rawEigenvector[i]))
            {
                throw new ArgumentException($"Raw eigenvector contains non-finite value at index {i}.", nameof(rawEigenvector));
            }
        }

        if (!_rawEigenvector.Any(value => value != 0))
            throw new ArgumentException("Eigenvector must be nonzero.", nameof(rawEigenvector));

        ModeIndex = modeIndex;
        DofMap = dofMap;
        NormalizationRule = normalizationRule;
        ClusterId = clusterId;
        Classification = classification;
    }

    public int ModeIndex { get; }
    public double LoadFactorLambda { get; }
    public double CriticalAxialForceN { get; }
    public double CriticalMomentXMxNmm { get; }
    public double CriticalMomentZMzNmm { get; }

    /// <summary>Raw unscaled double-precision eigenvector in DofMap order. Visual amplification never mutates this vector.</summary>
    public ReadOnlyMemory<double> RawEigenvector => _rawEigenvector;

    public DofMap DofMap { get; }
    public ModeNormalizationRule NormalizationRule { get; }
    public double PreNormalizationScale { get; }
    public double NormalizedResidual { get; }
    public int ClusterId { get; }
    public ModeClassificationResult Classification { get; }
}

public sealed record LengthAnalysisPointResult(
    LengthParameterKind LengthKind,
    double LengthMm,
    EndConditionKind EndCondition,
    IReadOnlyList<int> LongitudinalTerms,
    IReadOnlyList<BucklingMode> Modes,
    int RequestedModeCount,
    int ValidPositiveRootCount,
    int MissingRootCount,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    /// <summary>Explicit outcome for a K2-R3 point. Null preserves the legacy result contract.</summary>
    public FsmBucklingPointStatus? BucklingStatus { get; init; }
}

public sealed record RunManifest(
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
    string? DesignCodeStandardVersion = null,
    string DesignCodeStandardApplicability = ContractMetadata.DesignCodeStandardNotApplicable);

public sealed record AnalysisResult(
    string CaseId,
    CaseOriginKind CaseOrigin,
    AnalysisType AnalysisType,
    ExecutionStatus ExecutionStatus,
    ConvergenceStatus ConvergenceStatus,
    VerificationStatus AlgorithmBenchmarkStatus,
    VerificationStatus EngineeringAcceptanceStatus,
    RunManifest Manifest,
    ReferenceStressResult? ReferenceStress,
    IReadOnlyList<LengthAnalysisPointResult> Points,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    /// <summary>Fixed axial stress for a fixed loading path. ReferenceStress contains the variable part.</summary>
    public ReferenceStressResult? FixedStress { get; init; }
    public SignatureScanTrace? SignatureScan { get; init; }
}
