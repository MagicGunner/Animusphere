using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

/// <summary>
/// Renderer-independent request to sample a 3D buckling mode shape from raw CUFSM DOF coefficients.
/// Core returns deterministic unscaled displacements and mesh connectivity; camera, lighting, color map,
/// and visual amplification factor remain exclusively in the rendering layer.
/// </summary>
public sealed record ModeSamplingRequest
{
    public const int DefaultLongitudinalSegmentsPerHalfWave = 12;
    public const int DefaultTransverseSegmentsPerStrip = 4;

    public ModeSamplingRequest(
        string caseId,
        SectionMesh mesh,
        BucklingMode mode,
        LengthParameterKind lengthKind,
        double lengthMm,
        EndConditionKind endCondition,
        int longitudinalSegmentsPerHalfWave = DefaultLongitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip = DefaultTransverseSegmentsPerStrip,
        IReadOnlyList<double>? crossSectionSlicePositionsXi = null)
    {
        if (string.IsNullOrWhiteSpace(caseId))
        {
            throw new ArgumentException("Case ID must be non-empty.", nameof(caseId));
        }

        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(mode);
        if (!Enum.IsDefined(lengthKind) || !Enum.IsDefined(endCondition))
            throw new ArgumentException("Unknown length kind or end condition.");
        if (!mesh.Nodes.Select(node => node.Id).SequenceEqual(mode.DofMap.ExternalNodeIds))
            throw new ArgumentException("Mode DOF order must match mesh node order.", nameof(mode));
        if (lengthKind == LengthParameterKind.HalfWavelength &&
            (endCondition != EndConditionKind.SimplySupported ||
             mode.DofMap.TermCount != 1 || mode.DofMap.LongitudinalTerms[0] != 1))
            throw new ArgumentException("Half-wavelength sampling requires S-S and m=1.", nameof(lengthKind));

        if (longitudinalSegmentsPerHalfWave < 2)
        {
            throw new ArgumentOutOfRangeException(
                nameof(longitudinalSegmentsPerHalfWave),
                longitudinalSegmentsPerHalfWave,
                "Longitudinal sampling segments per half-wave must be >= 2 (recommended >= 12).");
        }

        if (transverseSegmentsPerStrip < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(transverseSegmentsPerStrip),
                transverseSegmentsPerStrip,
                "Transverse sampling segments per strip must be >= 1.");
        }

        double[] slices = crossSectionSlicePositionsXi is null ? [0.5] : crossSectionSlicePositionsXi.ToArray();
        foreach (double xi in slices)
        {
            UnitConverter.RequireFinite(xi, nameof(crossSectionSlicePositionsXi));
            if (xi < 0.0 || xi > 1.0)
            {
                throw new ArgumentOutOfRangeException(nameof(crossSectionSlicePositionsXi), xi, "Normalized longitudinal position xi must be in [0, 1].");
            }
        }

        CaseId = caseId;
        Mesh = mesh;
        Mode = mode;
        LengthKind = lengthKind;
        LengthMm = UnitConverter.RequirePositiveFinite(lengthMm, nameof(lengthMm));
        EndCondition = endCondition;
        LongitudinalSegmentsPerHalfWave = longitudinalSegmentsPerHalfWave;
        TransverseSegmentsPerStrip = transverseSegmentsPerStrip;
        CrossSectionSlicePositionsXi = Array.AsReadOnly(slices);
    }

    public string CaseId { get; }
    public SectionMesh Mesh { get; }
    public BucklingMode Mode { get; }
    public LengthParameterKind LengthKind { get; }
    public double LengthMm { get; }
    public EndConditionKind EndCondition { get; }
    public int LongitudinalSegmentsPerHalfWave { get; }
    public int TransverseSegmentsPerStrip { get; }
    public IReadOnlyList<double> CrossSectionSlicePositionsXi { get; }
}

public readonly record struct SampledModeVertex(
    Point3DMm ReferencePositionMm,
    Vector3D UnscaledDisplacement,
    int StripId,
    string RegionId,
    SectionRegionKind RegionKind,
    double LongitudinalNormalizedXi,
    double TransverseNormalizedEta);

public readonly record struct SampledModeTriangle(
    int VertexIndex0,
    int VertexIndex1,
    int VertexIndex2,
    int StripId,
    string RegionId);

public sealed record SampledCrossSectionSlice(
    double LongitudinalNormalizedXi,
    double YPositionMm,
    IReadOnlyList<SampledModeVertex> Vertices);

/// <summary>
/// Deterministic, renderer-agnostic 3D buckling mode sampling output produced by the core.
/// Compatible with both CPU software depth-buffer renderers and GPU backends without coupling
/// Animusphere.Cufsm to any graphics library.
/// </summary>
public sealed record SampledModeMesh(
    string CaseId,
    int ModeIndex,
    LengthParameterKind LengthKind,
    double LengthMm,
    EndConditionKind EndCondition,
    IReadOnlyList<int> LongitudinalTerms,
    IReadOnlyList<SampledModeVertex> Vertices,
    IReadOnlyList<SampledModeTriangle> Triangles,
    IReadOnlyList<SampledCrossSectionSlice> CrossSectionSlices,
    bool IsValid,
    IReadOnlyList<Diagnostic> Diagnostics,
    string RelativeModeShapeDisclaimer = ContractMetadata.RelativeModeShapeDisclaimer);
