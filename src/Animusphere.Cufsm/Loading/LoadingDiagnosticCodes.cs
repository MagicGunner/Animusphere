namespace Animusphere.Cufsm.Loading;

/// <summary>
/// Diagnostic codes, method identifiers, and tolerances for reference nodal stress generation and resultant back-calculation.
/// </summary>
public static class LoadingDiagnosticCodes
{
    public const string MethodName = "Animusphere.Cufsm.Loading.CentroidalReferenceStressAndBackCalculation";
    public const string MethodVersion = "1.0.0";

    /// <summary>
    /// Relative determinant threshold (Ixx * Izz - Ixz^2) / max(I1^2, 1e-30) below which bending stiffness is degenerate.
    /// </summary>
    public const double DegenerateInertiaRelativeTolerance = 1e-12;

    /// <summary>
    /// Relative zero-stress threshold used to classify stress regimes (zero stress, zero minimum fiber, tension/compression).
    /// </summary>
    public const double ZeroStressRelativeTolerance = 1e-10;

    public const string Cancelled = "LOAD_CANCELLED";
    public const string PrincipalAxisLockedA01 = "LOAD_PRINCIPAL_AXIS_LOCKED_A01";
    public const string UnsupportedInputKind = "LOAD_UNSUPPORTED_INPUT_KIND";
    public const string MissingCentroidalInput = "LOAD_MISSING_CENTROIDAL_INPUT";
    public const string MissingNodalStressInput = "LOAD_MISSING_NODAL_STRESS_INPUT";
    public const string MissingNodeStress = "LOAD_MISSING_NODE_STRESS";
    public const string UnknownNodeStress = "LOAD_UNKNOWN_NODE_STRESS";
    public const string DegenerateBendingInertia = "LOAD_DEGENERATE_BENDING_INERTIA";
    public const string MeshPropertiesMismatch = "LOAD_MESH_PROPERTIES_MISMATCH";
    public const string ZeroReferenceStress = "LOAD_ZERO_REFERENCE_STRESS";
    public const string AllTensionStress = "LOAD_ALL_TENSION_STRESS";
    public const string NonPositivePeakBendingCompression = "LOAD_NON_POSITIVE_PEAK_BENDING_COMPRESSION";
    public const string InvalidStressRatio = "LOAD_INVALID_STRESS_RATIO";
}
