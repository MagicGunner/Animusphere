namespace Animusphere.Cufsm.Contracts;

/// <summary>Location of the lowest observed value in the requested half-wavelength interval.</summary>
public enum SignatureMinimumLocation
{
    Interior,
    LowerScanBoundary,
    UpperScanBoundary
}

/// <summary>Zero-based length index and exact one-based mode number in the enclosing analysis run.</summary>
public sealed record SignatureModeReference(int OriginalLengthIndex, int OriginalModeNumber);

/// <summary>Indices of certified samples on either side of a measured interior minimum.</summary>
public sealed record SignatureMinimumBracket(int LowerLengthIndex, int UpperLengthIndex, SignatureRegionState State);

public sealed record SignatureSampledMinimum(
    SignatureModeReference Mode, SignatureMinimumLocation Location, SignatureMinimumBracket? Bracket);

/// <summary>Observed long-wave shape behavior. These values are separate from cFSM classification.</summary>
public enum LongWavelengthBranchBehavior
{
    Undetermined,
    Flexural,
    Torsional,
    FlexuralTorsional
}

public enum SignatureBranchContinuity
{
    Ambiguous,
    Matched
}

/// <summary>
/// One observation from the enclosing certified run. A cluster carries the original mode numbers
/// of all its members. Adjacent comparison measures are null at the first observation.
/// </summary>
public sealed record SignatureBranchObservation(
    int OriginalLengthIndex,
    IReadOnlyList<int> OriginalModeNumbers,
    SignatureBranchContinuity Continuity,
    double? AdjacentMac,
    double? AdjacentMaxSubspaceAngleRadians);

/// <summary>Track identity and evidence reference scoped to a single analysis result.</summary>
public sealed record SignatureBranchTrack(
    string TrackId,
    LongWavelengthBranchBehavior Behavior,
    string EvidenceReference,
    IReadOnlyList<SignatureBranchObservation> Observations);

public sealed record LongWavelengthSignatureTrace(
    IReadOnlyList<SignatureSampledMinimum> Minima, IReadOnlyList<SignatureBranchTrack> Branches);
