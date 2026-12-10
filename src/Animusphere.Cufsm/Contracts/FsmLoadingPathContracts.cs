using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

public enum FsmLoadCase
{
    PureCompression,
    PureBending,
    CompressionBending,
    TensionBending
}

public enum FsmLoadingPath
{
    FixedAxialForce,
    Proportional
}

/// <summary>
/// Requested K2-R3 loading before normalization. AxialForceN is the signed fixed or
/// reference force. ReferenceMomentMagnitudeNmm is positive and is used only for
/// proportional interaction. BendingDirection is +1 or -1 for bending, and 0 for axial only.
/// </summary>
public sealed record FsmLoadingRequest(
    FsmLoadCase LoadCase,
    FsmLoadingPath LoadingPath,
    CoordinateAxis? BendingAxis,
    int BendingDirection,
    double? AxialForceN,
    double? ReferenceMomentMagnitudeNmm);

/// <summary>
/// Normalized loading and its stress preview on the exact mesh used for the analysis.
/// Use VariableLoading and FixedAxialForceN to freeze the input. A fixed path always
/// carries FixedStress, including for a zero preload.
/// </summary>
public sealed record FsmLoadingPreview(
    LoadingDefinition VariableLoading,
    double? FixedAxialForceN,
    ReferenceStressResult VariableStress,
    ReferenceStressResult? FixedStress);

public enum FsmBucklingPointStatus
{
    CertifiedModes,
    InitialCritical,
    InitialUnstable,
    InitialIndeterminate,
    NoPositiveRoot,
    Uncertified
}
