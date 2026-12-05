namespace Animusphere.Cufsm.MatrixAssembly;

/// <summary>
/// Structured diagnostic codes emitted during global finite strip matrix assembly and constraint reduction.
/// </summary>
public static class AssemblyDiagnosticCodes
{
    public const string PrincipalAxisLockedA01 = "ASM_PRINCIPAL_AXIS_LOCKED_A01";
    public const string UnsupportedEndCondition = "ASM_UNSUPPORTED_END_CONDITION";
    public const string UnsupportedConstraintScope = "ASM_UNSUPPORTED_CONSTRAINT_SCOPE";
    public const string MaterialMismatch = "ASM_MATERIAL_MISMATCH";
    public const string NonCanonicalMaterialForCentroidalLoading = "ASM_NON_CANONICAL_MATERIAL_FOR_CENTROIDAL_LOAD";
    public const string StressCoverageMismatch = "ASM_STRESS_COVERAGE_MISMATCH";
    public const string DofCapacityExceeded = "ASM_DOF_CAPACITY_EXCEEDED";
    public const string NoFreeDofs = "ASM_NO_FREE_DOFS";
    public const string NonFiniteMatrixValue = "ASM_NON_FINITE_MATRIX_VALUE";
    public const string ZeroGeometricStiffness = "ASM_ZERO_GEOMETRIC_STIFFNESS";
    public const string Cancelled = "ASM_CANCELLED";
}
