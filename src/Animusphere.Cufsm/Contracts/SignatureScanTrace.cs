using System.Text.Json.Serialization;

namespace Animusphere.Cufsm.Contracts;

/// <summary>Exact requested lengths for one pass of a certified half-wavelength scan.</summary>
public sealed record SignatureScanPass(IReadOnlyList<double> HalfWavelengthsMm);

public enum SignatureRegionState
{
    Converged,
    BudgetLimited,
    Incomplete
}

/// <summary>A sampled turning region. It makes no assertion about physical mode classification.</summary>
public sealed record SignatureScanRegion(
    double LowerMm, double UpperMm, double SampleMm, bool IsMinimum, SignatureRegionState State);

/// <summary>Pass zero is the editor's initial sweep. Later passes add exact real solve locations.</summary>
public sealed record SignatureScanTrace(
    IReadOnlyList<SignatureScanPass> Passes,
    IReadOnlyList<SignatureScanRegion> Regions)
{
    /// <summary>Optional long-wavelength observations. Legacy trace identity is preserved when absent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LongWavelengthSignatureTrace? LongWavelength { get; init; }
}
