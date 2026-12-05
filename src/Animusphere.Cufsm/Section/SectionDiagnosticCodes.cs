namespace Animusphere.Cufsm.Section;

/// <summary>
/// Diagnostic codes, method identifiers, and numerical tolerances for thin-walled midline section properties.
/// </summary>
public static class SectionDiagnosticCodes
{
    public const string MethodName = "Animusphere.Cufsm.Section.MidlineThinWalledProperties";
    public const string MethodVersion = "1.0.0";

    public const string OpenTorsionMethod = "Thin-walled open-section St. Venant torsion (J = sum(L * t^3) / 3; cutwp_prop2 open branch)";
    public const string ClosedTorsionMethod = "Thin-walled single-cell closed-section Bredt-Batho torsion (J = 4 * Ae^2 / sum(L / t); cutwp_prop2 closed branch)";
    public const string OpenVlasovMethod = "Thin-walled open-section Vlasov sectorial coordinates (cutwp_prop2 open branch)";
    public const string PrincipalAxisMethod = "Midline thin-walled inertia tensor eigen-orientation (theta = 0.5 * atan2(-2 * Ixz, Ixx - Izz))";
    public const string ClosedUnsupportedMethod = "cutwp_prop2 closed-section branch";
    public const string UnsupportedTopologyMethod = "Midline thin-walled torsion/warping topology scope";

    /// <summary>
    /// Zero-snapping tolerance matching upstream cutwp_prop2.m (1e-12 relative to sqrt(A) or A^2).
    /// </summary>
    public const double ZeroSnapTolerance = 1e-12;

    /// <summary>
    /// Relative inertia spread (I1 - I2) / ((I1 + I2) / 2) at or below which principal axes are treated as non-unique.
    /// </summary>
    public const double EqualPrincipalInertiaRelativeTolerance = 1e-10;

    /// <summary>
    /// Relative determinant threshold (Ixx * Izz - Ixz^2) / I1^2 below which a section is treated as collinear/degenerate.
    /// </summary>
    public const double DegenerateInertiaRelativeTolerance = 1e-12;

    public const string Cancelled = "SEC_CANCELLED";
    public const string InvalidMeshTopology = "SEC_INVALID_MESH_TOPOLOGY";
    public const string PrincipalAxisNonUnique = "SEC_PRINCIPAL_AXIS_NON_UNIQUE";
    public const string ClosedWarpingAndShearCenterUnavailable = "SEC_CLOSED_WARPING_AND_SHEAR_CENTER_UNAVAILABLE";
    public const string UnsupportedTorsionWarpingTopology = "SEC_UNSUPPORTED_TORSION_WARPING_TOPOLOGY";
    public const string DegenerateCollinearSection = "SEC_DEGENERATE_COLLINEAR_SECTION";
}
