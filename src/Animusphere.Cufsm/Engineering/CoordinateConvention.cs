namespace Animusphere.Cufsm.Engineering;

public enum CoordinateAxis
{
    SectionHorizontalX = 0,
    MemberLongitudinalY = 1,
    SectionVerticalZ = 2
}

public enum MomentAxisConvention
{
    /// <summary>
    /// Centroidal geometric axes (Mx corresponds to MATLAB Mxx; Mz corresponds to MATLAB Mzz).
    /// Recommended and unambiguous for symmetric and square sections with equal principal inertias.
    /// </summary>
    CentroidalGeometricAxes = 0,

    /// <summary>
    /// Principal bending axes (M11 / M22). Currently held unverified per Task A finding A-01
    /// until analysis/stresgen.m vs helpers/stresgen.m M11 sign and theta unit ambiguities are resolved.
    /// </summary>
    PrincipalAxes = 1
}

public enum PrincipalAxisMomentVerificationStatus
{
    /// <summary>
    /// Preserves Task A finding A-01: analysis/stresgen.m and helpers/stresgen.m disagree on the
    /// sign of the M11 term and upstream callers differ on radians vs degrees for principal axis angle theta.
    /// </summary>
    UnverifiedPendingA01 = 0,

    Verified = 1
}

public sealed record EndConditionOrientationRule(
    string SimplySupportedClampedStartEnd,
    string SimplySupportedClampedFinishEnd,
    string ReversedDisplayRequirement);

/// <summary>
/// Frozen engineering coordinate, sign, and orientation conventions for Animusphere.Cufsm v1.
/// </summary>
public sealed record CoordinateSystemConvention(
    CoordinateAxis SectionHorizontalAxis,
    CoordinateAxis MemberLongitudinalAxis,
    CoordinateAxis SectionVerticalAxis,
    string CrossSectionViewDirection,
    bool PositiveStressIsCompression,
    bool PositiveAxialForceIsCompression,
    string PositiveMxCompressionRule,
    string PositiveMzTensionRule,
    string ProductOfInertiaDefinition,
    string UpstreamSecondSectionAxisMapping,
    string RotationDofConvention,
    EndConditionOrientationRule EndOrientation,
    PrincipalAxisMomentVerificationStatus PrincipalAxisMomentStatus)
{
    public static CoordinateSystemConvention CanonicalCufsm { get; } = new(
        SectionHorizontalAxis: CoordinateAxis.SectionHorizontalX,
        MemberLongitudinalAxis: CoordinateAxis.MemberLongitudinalY,
        SectionVerticalAxis: CoordinateAxis.SectionVerticalZ,
        CrossSectionViewDirection: "View from -y toward +y with +x right and +z up (right-handed).",
        PositiveStressIsCompression: true,
        PositiveAxialForceIsCompression: true,
        PositiveMxCompressionRule: "Matches MATLAB Mxx: for symmetric section (Ixz = 0), positive Mx causes compression on the +z side.",
        PositiveMzTensionRule: "Matches MATLAB Mzz: for symmetric section (Ixz = 0), positive Mz causes tension on the +x side.",
        ProductOfInertiaDefinition: "Ixz = integral((x - xc) * (z - zc) dA) over the midline strip section.",
        UpstreamSecondSectionAxisMapping: "Upstream cutwp_prop2/stresgen second section coordinate 'y' maps explicitly to Animusphere section axis 'z'.",
        RotationDofConvention: "R is the local strip normal-slope rotation used in Hermite interpolation; do not treat blindly as global +y right-hand rotation.",
        EndOrientation: new EndConditionOrientationRule(
            SimplySupportedClampedStartEnd: "y = 0 (xi = 0) is Simply Supported (S).",
            SimplySupportedClampedFinishEnd: "y = L (xi = 1) is Clamped (C).",
            ReversedDisplayRequirement: "Reversing S-C display requires transforming both longitudinal coordinate and vector components together."),
        PrincipalAxisMomentStatus: PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01);
}
