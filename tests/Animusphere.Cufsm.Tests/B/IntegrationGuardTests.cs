using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.B;

public sealed class IntegrationGuardTests
{
    private static MaterialDefinition Steel => MaterialDefinition.CreateDefaultSteel("S");

    private static SectionMesh Mesh => new("test", SectionGeometrySourceKind.CustomManualMesh,
        SectionTopologyKind.Open, [new(7, 0, 0), new(3, 100, 0)],
        [new(1, 7, 3, 2, "S", "web", SectionRegionKind.Flat)]);

    private static AnalysisInput Input(LoadingDefinition load, MaterialDefinition? material = null) =>
        AnalysisInput.CreateSignatureSweep("case", CaseOriginKind.Official, material ?? Steel,
            Mesh, load, new SignatureSweepSpecification([100]));

    private static LoadingDefinition Load => LoadingDefinition.FromNodalStresses("L",
        [new(3, -1), new(7, 1)], "test");

    private static BucklingMode Mode(int[] nodes, int[] terms, bool zero = false)
    {
        var map = DofMap.Create(nodes, terms);
        var v = new double[map.TotalDofCount];
        v[0] = zero ? 0 : 1;
        return new(1, 1, 0, 0, 0, v, map, ModeNormalizationRule.L2UnitNorm, 1, 0, 0,
            ModeClassificationResult.CreateUnclassified("test"));
    }

    [Fact]
    public void InputsDoNotExposeMutableArraysOrMaps()
    {
        var input = Input(Load);
        var sweep = input.SignatureSweep!;
        Assert.Throws<NotSupportedException>(() => { ((IList<int>)sweep.LongitudinalTerms)[0] = 2; });
        Assert.Throws<NotSupportedException>(() => { ((IList<double>)sweep.HalfWavelengthsMm)[0] = 0; });
        Assert.Throws<NotSupportedException>(() => { ((IDictionary<int, int>)input.Mesh.ExternalNodeIdToIndex)[7] = 1; });
        Assert.Throws<NotSupportedException>(() => ((IList<SectionNode>)input.Mesh.Nodes).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<NodalStressEntry>)input.Loading.NodalStresses!).Clear());
        var map = DofMap.Create([7, 3], [1, 5]);
        Assert.Throws<NotSupportedException>(() => { ((IList<int>)map.ExternalNodeIds)[0] = 3; });
        Assert.Throws<NotSupportedException>(() => { ((IList<int>)map.LongitudinalTerms)[0] = 2; });
    }

    [Fact]
    public void NodalStressIsMatchedByIdAndRequiresFullCoverage()
    {
        Assert.Equal(3, Input(Load).Loading.NodalStresses![0].NodeId);
        Assert.Throws<ArgumentException>(() => Input(LoadingDefinition.FromNodalStresses("L", [new(7, 1)], "test")));
        Assert.Throws<ArgumentException>(() => Input(LoadingDefinition.FromNodalStresses("L", [new(7, 1), new(4, 1)], "test")));
    }

    [Fact]
    public void RejectsForeignMaterialAndUnconvertedUpstreamUnits()
    {
        Assert.Throws<ArgumentException>(() => Input(Load, MaterialDefinition.CreateDefaultSteel("other")));
        var raw = MaterialDefinition.CreateUpstreamPreserved("S", "raw", MaterialModel.IsotropicLinearElastic,
            29500, 29500, .3, .3, 11346.15, "test");
        Assert.Throws<ArgumentException>(() => Input(Load, raw));
    }

    [Fact]
    public void PrincipalAxisLoadingIsHeldUntilA01IsResolved()
    {
        var load = LoadingDefinition.FromCentroidalResultants("L",
            new(0, 1, 0, MomentAxisConvention.PrincipalAxes), "test");
        Assert.Throws<NotSupportedException>(() => Input(load));
    }

    [Fact]
    public void RejectsZeroModeAndMismatchedSamplingInputs()
    {
        Assert.Throws<ArgumentException>(() => Mode([7, 3], [1], true));
        Assert.Throws<ArgumentException>(() => new ModeSamplingRequest("m", Mesh, Mode([3, 7], [1]),
            LengthParameterKind.PhysicalMemberLength, 100, EndConditionKind.SimplySupported));
        Assert.Throws<ArgumentException>(() => new ModeSamplingRequest("m", Mesh, Mode([7, 3], [1, 4]),
            LengthParameterKind.HalfWavelength, 100, EndConditionKind.SimplySupported));
        Assert.Throws<ArgumentException>(() => new ModeSamplingRequest("m", Mesh, Mode([7, 3], [1]),
            LengthParameterKind.HalfWavelength, 100, EndConditionKind.ClampedClamped));
    }

    [Fact]
    public void ClassificationCannotSelfAuthorizeDesignUse()
    {
        Assert.Throws<NotSupportedException>(() => ModeClassificationResult.CreateClassified(
            ModeClassificationStatus.Classified, ModeClassificationMethod.TraditionalCfsm,
            "test", 100, 0, 0, 0, "Other", "test", true));
    }

    [Fact]
    public void DofOverflowIsRejectedBeforeAllocation()
    {
        var ids = Enumerable.Range(1, 32768).ToArray();
        Assert.Throws<ArgumentOutOfRangeException>(() => DofMap.Create(ids, ids));
    }

    [Fact]
    public void TestHostRunsOnTargetArchitecture()
    {
        var actual = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
        Assert.Contains(actual, new[] { "X64", "Arm64" });
        if (Environment.GetEnvironmentVariable("EXPECTED_ARCH") is { } expected)
            Assert.Equal(expected, actual);
    }
}
