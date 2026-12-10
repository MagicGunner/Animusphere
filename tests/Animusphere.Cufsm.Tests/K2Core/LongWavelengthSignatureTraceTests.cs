using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class LongWavelengthSignatureTraceTests
{
    [Fact]
    public void AbsentLongWavelengthTracePreservesExistingSerializedIdentity()
    {
        SignatureScanPass[] passes = [new([40.0, 10000.0])];
        SignatureScanRegion[] regions = [];
        string previousPayload = JsonSerializer.Serialize(new { Passes = passes, Regions = regions });
        var trace = new SignatureScanTrace(passes, regions);

        Assert.Equal(previousPayload, JsonSerializer.Serialize(trace));
        Assert.Null(JsonSerializer.Deserialize<SignatureScanTrace>(previousPayload)!.LongWavelength);
    }

    [Fact]
    public void BoundaryMinimumAndWholeClusterKeepOriginalIndicesOnRoundTrip()
    {
        var upper = new SignatureSampledMinimum(new(1, 2), SignatureMinimumLocation.UpperScanBoundary, null);
        var branch = new SignatureBranchTrack("branch-1", LongWavelengthBranchBehavior.FlexuralTorsional,
            "qualification-case", [new(1, [2, 3], SignatureBranchContinuity.Ambiguous, null, null)]);
        var trace = new SignatureScanTrace([new([40.0, 10000.0])], [])
        {
            LongWavelength = new([upper], [branch])
        };

        var loaded = JsonSerializer.Deserialize<SignatureScanTrace>(JsonSerializer.Serialize(trace))!;
        Assert.Equal(upper, Assert.Single(loaded.LongWavelength!.Minima));
        var observation = Assert.Single(Assert.Single(loaded.LongWavelength.Branches).Observations);
        Assert.Equal(1, observation.OriginalLengthIndex);
        Assert.Equal(new[] { 2, 3 }, observation.OriginalModeNumbers);
        Assert.Equal(SignatureBranchContinuity.Ambiguous, observation.Continuity);
    }
}
