namespace Animusphere.Cufsm.Elements;

/// <summary>
/// Structured diagnostic codes emitted during finite strip element formulation and coordinate transformation.
/// </summary>
public static class ElementDiagnosticCodes
{
    public const string UnsupportedEndCondition = "ELEM_UNSUPPORTED_END_CONDITION";
    public const string InvalidMaterialParameters = "ELEM_INVALID_MATERIAL_PARAMETERS";
    public const string DegenerateStripWidth = "ELEM_DEGENERATE_STRIP_WIDTH";
    public const string NonFiniteMatrixValue = "ELEM_NON_FINITE_MATRIX_VALUE";
    public const string MatrixAllocationOverflow = "ELEM_MATRIX_ALLOCATION_OVERFLOW";
}
