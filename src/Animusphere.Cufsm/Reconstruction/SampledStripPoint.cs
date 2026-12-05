using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Reconstruction;

/// <summary>
/// Unscaled point-level 3D buckling mode evaluation on a specific strip at (xi, eta),
/// returning both global (dX, dY, dZ) and strip-local (u, v, w) displacement components
/// together with the unscaled local transverse normal bending slope dw/ds.
/// </summary>
public readonly record struct SampledStripPoint(
    int StripId,
    string RegionId,
    SectionRegionKind RegionKind,
    double LongitudinalNormalizedXi,
    double TransverseNormalizedEta,
    Point3DMm ReferencePositionMm,
    Vector3D UnscaledGlobalDisplacement,
    Vector3D UnscaledLocalDisplacement,
    double UnscaledLocalNormalSlopeDwDs);
