using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class K2LoadingTests
{
    private static SectionMesh Mesh(double thickness) => SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(
        "channel", "C", new LippedChannelSectionParameters(100, 60, 12, thickness, "steel", straightSubdivisions: 3))).Value!;

    [Theory]
    [InlineData(0.8)]
    [InlineData(2.0)]
    public void FixedTensionSurvivesSectionChange(double thickness)
    {
        var mesh = Mesh(thickness);
        var request = new FsmLoadingRequest(FsmLoadCase.TensionBending, FsmLoadingPath.FixedAxialForce,
            CoordinateAxis.SectionVerticalZ, -1, UnitConverter.KilonewtonsToNewtons(-0.5), null);
        var preview = K2LoadingPreparation.Prepare(mesh, request).Value!;
        var area = SectionPropertiesCalculator.ComputeProperties(mesh).Value!.AreaMm2;
        Assert.Equal(-500, preview.FixedAxialForceN);
        Assert.All(preview.FixedStress!.NodalStresses, v => Assert.Equal(-500 / area, v.LongitudinalStressMpa));
        Assert.Equal(mesh.Nodes.Select(v => v.Id), preview.VariableStress.NodalStresses.Select(v => v.NodeId));
        Assert.Equal(1, preview.VariableStress.NodalStresses.Max(v => Math.Abs(v.LongitudinalStressMpa)), 12);
        Assert.Equal(0, preview.VariableStress.ReferenceAxialForceN);
        Assert.True(preview.VariableStress.ReferenceMomentZMzNmm < 0);
        Assert.True(K2LoadingPreparation.IsNormalized(mesh, preview.VariableLoading, -500));
    }

    [Fact]
    public void RejectsConflictingInputsAndUnnormalizedLoads()
    {
        var mesh = Mesh(1);
        var request = new FsmLoadingRequest(FsmLoadCase.CompressionBending, FsmLoadingPath.FixedAxialForce,
            CoordinateAxis.SectionHorizontalX, 1, 500, null);
        foreach (var invalid in new[] { request with { AxialForceN = -500 }, request with { BendingDirection = 0 },
            request with { ReferenceMomentMagnitudeNmm = 1 }, request with { BendingAxis = CoordinateAxis.MemberLongitudinalY },
            request with { AxialForceN = double.PositiveInfinity }, request with { LoadingPath = FsmLoadingPath.Proportional },
            request with { LoadCase = FsmLoadCase.PureBending }, request with { LoadingPath = (FsmLoadingPath)99 } })
            Assert.False(K2LoadingPreparation.Prepare(mesh, invalid).IsSuccess);

        foreach (var c in new CentroidalLoadingInput[] { new(500, 10, 0), new(0, 10, 0), new(0, 20, 10),
            new(0, 0, 0), CentroidalLoadingInput.FromPrincipalAxes(0, 1, 0) })
            Assert.False(K2LoadingPreparation.IsNormalized(mesh, LoadingDefinition.FromCentroidalResultants("v", c, "test"), 500));
    }
}
