using Animusphere.Cufsm.Contracts;

namespace Animusphere.ModePreview3D.Contracts;

/// <summary>
/// Explicitly distinguishes preview data origin so synthetic or frozen reference fixtures
/// can never masquerade as live verified Animusphere engineering solver output.
/// </summary>
public enum PreviewDataProvenanceKind
{
    /// <summary>
    /// Synthetic DOF modal vector reconstructed through Task F ModeShapeSampler on a Task D SectionMesh.
    /// Explicitly NOT a real FSM eigenvalue solution.
    /// </summary>
    SyntheticPreview = 0,

    /// <summary>
    /// Archived frozen MATLAB CUFSM benchmark eigenvector loaded read-only from benchmarks/fixtures
    /// and reconstructed through Task F ModeShapeSampler. Explicitly NOT computed by Animusphere G-R/G2 solvers.
    /// </summary>
    FrozenBenchmarkFixture = 1
}

/// <summary>
/// Immutable provenance &amp; engineering metadata attached to every previewed buckling mode scene.
/// Designed to map cleanly to future AnalysisResult + LengthAnalysisPointResult + BucklingMode in formal Task M.
/// </summary>
public sealed record ModePreviewProvenance(
    PreviewDataProvenanceKind ProvenanceKind,
    string ProvenanceTag,
    string BannerText,
    string CaseId,
    string DisplayTitle,
    string SectionSummary,
    SectionTopologyKind TopologyKind,
    LengthParameterKind LengthKind,
    double LengthMm,
    EndConditionKind EndCondition,
    IReadOnlyList<int> LongitudinalTerms,
    int ModeIndex,
    double? ReferenceLoadFactorLambda,
    string ClassificationNote,
    bool IsLongitudinalDisplayReversed,
    string? SourceFixtureRelativePath = null,
    string? SourceFixtureSha256 = null)
{
    public const string SyntheticPreviewTag = "SYNTHETIC_PREVIEW_DATA_NOT_SOLVER_RESULT";
    public const string FrozenBenchmarkTag = "FROZEN_MATLAB_BENCHMARK_FIXTURE_NOT_ANIMUSPHERE_SOLVER";

    public bool IsVerifiedEngineeringResult => false;
}

/// <summary>
/// Preview-stage input bundle combining a Task D SectionMesh, a Task B BucklingMode (from frozen fixture
/// or clearly marked synthetic DOF vector), and Task F sampling parameters.
/// </summary>
public sealed record ModePreviewCaseDescriptor(
    string CaseKey,
    string DisplayName,
    string GroupLabel,
    PreviewDataProvenanceKind ProvenanceKind,
    SectionTopologyKind TopologyKind,
    string ShortDescription);

/// <summary>
/// Renderer-independent data source boundary for 3D buckling mode visualization.
/// In M-Preview this is implemented only by FrozenMatlabFixtureLoader and SyntheticPreviewModeFactory.
/// In formal Task M (after K/N2 acceptance), a verified AnalysisResult provider can implement an equivalent contract.
/// </summary>
public interface IBucklingModePreviewDataSource
{
    IReadOnlyList<ModePreviewCaseDescriptor> GetAvailableCases();

    ModePreviewInputPackage LoadCase(
        string caseKey,
        int modeIndex,
        EndConditionKind? overrideEndCondition,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip,
        bool reverseLongitudinalDisplay,
        CancellationToken cancellationToken = default);
}

public sealed record ModePreviewInputPackage(
    SectionMesh SectionMesh,
    BucklingMode Mode,
    ModeSamplingRequest SamplingRequest,
    ModePreviewProvenance Provenance,
    bool ReverseLongitudinalDisplay);
