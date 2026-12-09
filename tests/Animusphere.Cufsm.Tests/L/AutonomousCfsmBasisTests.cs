using System.Text.Json;
using Animusphere.Cufsm.Classification;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using MathNet.Numerics.LinearAlgebra.Double;
using Xunit;

namespace Animusphere.Cufsm.Tests.L;

public sealed class AutonomousCfsmBasisTests
{
    [Fact]
    public void InvalidProjectionMetricAndNonfiniteInputsCannotPublishContributions()
    {
        var basis = DenseMatrix.CreateIdentity(4);
        var direction = DenseMatrix.OfColumnArrays(new double[] { 1, 0, 0, 0 });
        Assert.Throws<InvalidDataException>(() => CfsmProjection.Decompose(basis, [2, 1, 1, 0], direction));
        basis[0, 0] = double.NaN;
        Assert.Throws<InvalidDataException>(() => CfsmProjection.Decompose(basis, [1, 1, 1, 1], direction));
        basis[0, 0] = 1;
        direction[0, 0] = double.PositiveInfinity;
        Assert.Throws<InvalidDataException>(() => CfsmProjection.Decompose(basis, [1, 1, 1, 1], direction));
    }

    [Theory]
    [InlineData("axial-short")]
    [InlineData("axial-intermediate")]
    [InlineData("axial-long")]
    [InlineData("bending")]
    [InlineData("axial-cluster")]
    [InlineData("mesh-variant")]
    public void ActualMeshSpansFrozenGroupsAndReproducesTheirCoefficientMetric(string id)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Animusphere.slnx")))
            directory = directory.Parent;
        string file = Path.Combine(directory!.FullName, "docs/tasks/L/R33/reference", id + ".json");
        using var packet = JsonDocument.Parse(File.ReadAllBytes(file));
        var station = packet.RootElement;
        var material = MaterialDefinition.CreateDefaultSteel();
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C",
            new LippedChannelSectionParameters(100, 60, 12, 0.8, material.Id,
                straightSubdivisions: station.GetProperty("subdivisions").GetInt32()))).Value!;
        var actual = AutonomousCfsmBasis.Build(mesh, material, station.GetProperty("length").GetDouble(), default);
        var expected = DenseMatrix.OfRowArrays(station.GetProperty("basis").Deserialize<double[][]>()!);
        Assert.Equal(station.GetProperty("ranks").Deserialize<int[]>(), actual.Ranks);
        Assert.Equal(4 * mesh.Nodes.Count, actual.Ranks.Sum());
        Assert.InRange(actual.ConditionNumber, 1, 1e8);
        Assert.InRange(actual.ConstraintResidual, 0, 1e-8);
        int start = 0;
        foreach (int rank in actual.Ranks)
        {
            double angle = CfsmProjection.Angle(actual.Basis.SubMatrix(0, expected.RowCount, start, rank),
                expected.SubMatrix(0, expected.RowCount, start, rank));
            Assert.True(angle <= 1e-6, $"{id} group at column {start}: {angle:R} rad");
            start += rank;
        }

        // Exercise both ordinary eigenvectors and CUFSM witnesses with analytically mixed coefficients.
        foreach (var (vectors, percentages) in new[] { ("vectors", "percent"), ("witnessVectors", "witnessPercent") })
        {
            var raw = station.GetProperty(vectors).Deserialize<double[][]>()!;
            var reference = station.GetProperty(percentages).Deserialize<double[][]>()!;
            for (int i = 0; i < raw.Length; i++)
            {
                var v = DenseMatrix.OfColumnArrays(raw[i]);
                var (groups, residual) = CfsmProjection.Decompose(actual.Basis, actual.Ranks, v);
                Assert.InRange(residual, 0, 1e-10);
                Assert.All(groups.Zip(reference[i]), p =>
                    Assert.InRange(Math.Abs(p.First.ParticipationPercent - p.Second), 0, 1));
            }
        }
    }
}
