using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Canonical diagnostic codes and locked scope notices for Task H desktop input editing.
/// </summary>
public static class EditorDiagnosticCodes
{
    public const string InputRequired = "EDITOR_INPUT_REQUIRED";
    public const string InvalidNumber = "EDITOR_INVALID_NUMBER";
    public const string InvalidInteger = "EDITOR_INVALID_INTEGER";
    public const string NonPositiveValue = "EDITOR_NON_POSITIVE_VALUE";
    public const string NegativeValue = "EDITOR_NEGATIVE_VALUE";
    public const string OutOfRangeValue = "EDITOR_OUT_OF_RANGE";

    public const string MaterialModelLocked = "EDITOR_MATERIAL_MODEL_LOCKED";
    public const string InconsistentShearModulus = "EDITOR_INCONSISTENT_SHEAR_MODULUS";

    public const string CustomSectionEditorUnavailable = "EDITOR_CUSTOM_SECTION_UNAVAILABLE";
    public const string PresetParameterInvalid = "EDITOR_PRESET_PARAMETER_INVALID";
    public const string MeshGenerationFailed = "EDITOR_MESH_GENERATION_FAILED";

    public const string PrincipalAxesLockedA01 = "EDITOR_PRINCIPAL_AXES_LOCKED_A01";
    public const string ZeroReferenceLoadingWarning = "EDITOR_ZERO_REFERENCE_LOADING";
    public const string NodalStressIncomplete = "EDITOR_NODAL_STRESS_INCOMPLETE";
    public const string NodalStressDuplicateNode = "EDITOR_NODAL_STRESS_DUPLICATE_NODE";

    public const string K2PreviewServiceUnavailable = "K2.Blocked";
    public const string K2AxialSignMismatch = "EDITOR_K2_AXIAL_SIGN_MISMATCH";
    public const string K2ReferenceMomentInvalid = "EDITOR_K2_REFERENCE_MOMENT_INVALID";
    public const string K2BendingAxisRequired = "EDITOR_K2_BENDING_AXIS_REQUIRED";
    public const string K2FixedAxialRequiresSignatureCurve = "EDITOR_K2_FIXED_AXIAL_SIGNATURE_ONLY";

    public const string HalfWavelengthListInvalid = "EDITOR_HALF_WAVELENGTH_LIST_INVALID";
    public const string LogSweepRangeInvalid = "EDITOR_LOG_SWEEP_RANGE_INVALID";
    public const string LongitudinalTermsInvalid = "EDITOR_LONGITUDINAL_TERMS_INVALID";
    public const string LengthSeparationViolation = "EDITOR_LENGTH_SEPARATION_VIOLATION";
    public const string SolverEntryLocked = "EDITOR_SOLVER_ENTRY_LOCKED";

    public const string A01LockNotice =
        "Principal-axis moments (M11/M22) are locked pending A-01 verification " +
        "(analysis/stresgen.m vs helpers/stresgen.m M11 sign and angle unit review by Tasks E/N). " +
        "Use centroidal geometric axes (Mx, Mz) only.";

    public const string SolverLockNotice =
        "Solver execution is locked pending independent FSM verification. Input preview only.";

    public const string PresetOnlyEditorNotice =
        "First release provides preset section parameter editing only (Channel, Lipped Channel, " +
        "Rectangular Tube, Rounded-Corner Square Tube / ST170, Regular and Chamfered Octagonal Tubes). General manual node-strip editor is not provided.";

    public const string St170AssumptionNotice =
        "ST170x170 R40 uses standardized algorithm assumptions (170x170 outer box, outer R40, uniform wall thickness, " +
        "concentric corners, welds ignored). Real-project engineering acceptance remains blocked pending E1 drawings.";

    public const string HalfWavelengthSeparationNotice =
        "Signature Curve uses half-wavelength a (S-S, m = [1]). Do not interpret half-wavelength curves directly as " +
        "the minimum buckling load factor of a physical member length L.";

    public const string PhysicalMemberSeparationNotice =
        "General Boundary Conditions analysis uses physical member length L with selected end condition (S-S, C-C, or S-C; " +
        "S-C has y = 0 Simply Supported and y = L Clamped) and explicit positive longitudinal terms. " +
        "Do not replace clamped ends with effective-length approximations.";

    public static bool IsPrincipalAxisLocked =>
        CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus != PrincipalAxisMomentVerificationStatus.Verified;
}
