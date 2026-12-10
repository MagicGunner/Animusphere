using Animusphere.Cufsm.Analysis;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class K2R32DisplacementSubspaceTests
{
    [Fact]
    public void SignAndScalePreserveIsolatedMacButOrthogonalModesDoNotMatch()
    {
        var x = DisplacementSubspace.FromColumns([[1, 2, 0]])!;
        Assert.Equal(1, x.Similarity(DisplacementSubspace.FromColumns([[-3, -6, 0]])!), 12);
        Assert.Equal(0, x.Similarity(DisplacementSubspace.FromColumns([[0, 0, 1]])!), 12);
    }

    [Fact]
    public void RotatedClusterKeepsTinyOutOfPlaneAngleAndRejectsRankLoss()
    {
        var plane = DisplacementSubspace.FromColumns([[1, 0, 0], [0, 1, 0]])!;
        const double angle = 7e-7;
        var rotated = DisplacementSubspace.FromColumns([[0, -3, 0], [Math.Cos(angle), 0, Math.Sin(angle)]])!;
        Assert.InRange(plane.MaximumPrincipalAngle(rotated), angle - 1e-12, angle + 1e-12);
        Assert.Null(DisplacementSubspace.FromColumns([[1, 2, 3], [2, 4, 6]]));
        Assert.Null(DisplacementSubspace.FromColumns([[0, 0, 0]]));
        Assert.Equal(0, plane.Similarity(DisplacementSubspace.FromColumns([[1, 0, 0]])!));
    }
}
