namespace Animusphere.Cufsm.Loading;

/// <summary>
/// Longitudinal stress distribution regime over a discretized cross-section (compression positive).
/// </summary>
public enum StressRegime
{
    ZeroStress = 0,
    FullTension = 1,
    MixedTensionCompression = 2,
    ZeroStressAtMinimumFiber = 3,
    FullCompression = 4
}

/// <summary>
/// Summary of nodal longitudinal stress extrema and compression/tension state (compression positive).
/// </summary>
public sealed record StressFieldSummary(
    double MinStressMpa,
    int MinStressNodeId,
    double MaxStressMpa,
    int MaxStressNodeId,
    StressRegime Regime);

/// <summary>
/// Midline-integrated section resultants back-calculated from nodal longitudinal stresses.
/// Positive axial force is compression; positive Mx compresses +z (for Ixz = 0); positive Mz tensions +x (for Ixz = 0).
/// </summary>
public sealed record ResultantForceBackCalculation(
    double AxialForceN,
    double MomentXMxNmm,
    double MomentZMzNmm);

/// <summary>
/// Strip longitudinal end stresses (MPa) and edge tractions Ty = sigma * t (N/mm, compression positive)
/// required by element geometric stiffness formulation (upstream stripmain.m / kglocal.m).
/// </summary>
public sealed record StripEndTraction(
    int StripId,
    int StartNodeId,
    int EndNodeId,
    double ThicknessMm,
    double StartStressMpa,
    double EndStressMpa,
    double StartTractionNPerMm,
    double EndTractionNPerMm);
