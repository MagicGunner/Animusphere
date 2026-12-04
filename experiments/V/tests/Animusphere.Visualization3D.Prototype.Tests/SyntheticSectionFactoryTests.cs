using Animusphere.Visualization3D.Prototype.Models;
using Xunit;

namespace Animusphere.Visualization3D.Prototype.Tests;

public sealed class SyntheticSectionFactoryTests
{
    [Theory]
    [InlineData(SectionKind.CSection, MeshDensityTier.Coarse2k, 2_000)]
    [InlineData(SectionKind.CSection, MeshDensityTier.Target10k, 10_000)]
    [InlineData(SectionKind.HatSection, MeshDensityTier.Target10k, 10_000)]
    [InlineData(SectionKind.St170Tube, MeshDensityTier.Target10k, 10_000)]
    [InlineData(SectionKind.St170Tube, MeshDensityTier.Stress100k, 100_000)]
    public void Create_ProducesExactTriangleCountsAndSyntheticTag(
        SectionKind section,
        MeshDensityTier tier,
        int expectedTriangles)
    {
        var mesh = SyntheticSectionFactory.Create(
            section,
            SyntheticModeKind.LocalBuckling,
            BoundaryConditionKind.SimplySupported,
            tier);

        Assert.True(mesh.IsSyntheticData);
        Assert.Contains("模拟", mesh.DisplayName);
        Assert.Contains("模拟", mesh.ProvenanceNotice);
        Assert.Equal(expectedTriangles, mesh.TriangleCount);
        Assert.Equal(mesh.VertexCount, mesh.BaseDisplacements.Length);
        Assert.Equal(mesh.VertexCount, mesh.DisplacementMagnitudes.Length);

        float maxMag = mesh.DisplacementMagnitudes.Max();
        Assert.InRange(maxMag, 0.999f, 1.001f);
    }

    [Fact]
    public void St170Tube_IsClosedLoopWithSharedSeamAndNoDuplicateEdges()
    {
        var mesh = SyntheticSectionFactory.Create(
            SectionKind.St170Tube,
            SyntheticModeKind.LocalBuckling,
            BoundaryConditionKind.SimplySupported,
            MeshDensityTier.Target10k);

        Assert.True(mesh.IsClosedSection);
        Assert.Equal(mesh.SectionNodeCount, mesh.SectionStripCount);

        // Last strip closes cleanly back to node 0
        var lastStrip = mesh.Strips[^1];
        Assert.Equal(0, lastStrip.EndNodeIndex);

        // Verify centerline extents match 170 - t = 167 mm (+/- 83.5 mm)
        Assert.InRange(mesh.BoundsMin.X, -83.6f, -83.4f);
        Assert.InRange(mesh.BoundsMax.X, 83.4f, 83.6f);
        Assert.InRange(mesh.BoundsMin.Z, -83.6f, -83.4f);
        Assert.InRange(mesh.BoundsMax.Z, 83.4f, 83.6f);
        Assert.InRange(mesh.BoundsMin.Y, -0.01f, 0.01f);
        Assert.InRange(mesh.BoundsMax.Y, 5999.9f, 6000.1f);

        // No duplicate directed edges on the cross-section
        var edgeSet = new HashSet<(int, int)>();
        foreach (var strip in mesh.Strips)
        {
            Assert.NotEqual(strip.StartNodeIndex, strip.EndNodeIndex);
            Assert.True(edgeSet.Add((strip.StartNodeIndex, strip.EndNodeIndex)));
        }
    }

    [Fact]
    public void LongitudinalBasis_RespectsEndBoundaryConditions()
    {
        // S-S: Y(0) = 0, Y(1) = 0, dY(0.5) = 0 for m=1
        var (ss0, _) = SyntheticSectionFactory.EvaluateLongitudinalBasis(BoundaryConditionKind.SimplySupported, 1, 0f);
        var (ss1, _) = SyntheticSectionFactory.EvaluateLongitudinalBasis(BoundaryConditionKind.SimplySupported, 1, 1f);
        var (_, ssMidDy) = SyntheticSectionFactory.EvaluateLongitudinalBasis(BoundaryConditionKind.SimplySupported, 1, 0.5f);
        Assert.True(MathF.Abs(ss0) < 1e-5f);
        Assert.True(MathF.Abs(ss1) < 1e-5f);
        Assert.True(MathF.Abs(ssMidDy) < 1e-5f);

        // C-C: Y(0) = Y(1) = dY(0) = dY(1) = 0
        var (cc0, ccDy0) = SyntheticSectionFactory.EvaluateLongitudinalBasis(BoundaryConditionKind.ClampedClamped, 2, 0f);
        var (cc1, ccDy1) = SyntheticSectionFactory.EvaluateLongitudinalBasis(BoundaryConditionKind.ClampedClamped, 2, 1f);
        Assert.True(MathF.Abs(cc0) < 1e-5f);
        Assert.True(MathF.Abs(cc1) < 1e-5f);
        Assert.True(MathF.Abs(ccDy0) < 1e-5f);
        Assert.True(MathF.Abs(ccDy1) < 1e-5f);

        // S-C: Y(0)=0, dY(0)!=0; Y(1)=0, dY(1)=0 (xi=1 clamped)
        var (sc0, scDy0) = SyntheticSectionFactory.EvaluateLongitudinalBasis(BoundaryConditionKind.SimplyClamped, 1, 0f);
        var (sc1, scDy1) = SyntheticSectionFactory.EvaluateLongitudinalBasis(BoundaryConditionKind.SimplyClamped, 1, 1f);
        Assert.True(MathF.Abs(sc0) < 1e-5f);
        Assert.True(MathF.Abs(scDy0) > 0.1f);
        Assert.True(MathF.Abs(sc1) < 1e-5f);
        Assert.True(MathF.Abs(scDy1) < 1e-5f);
    }
}
