using System.Text.Json;
using Animusphere.Cufsm.Classification;
using MathNet.Numerics.LinearAlgebra.Double;
using Xunit;

namespace Animusphere.Cufsm.Tests.L;

public sealed class CfsmProjectionTests
{
    private static JsonElement Read(string station)
    {
        var path = new DirectoryInfo(AppContext.BaseDirectory);
        while (path != null && !File.Exists(Path.Combine(path.FullName, "Animusphere.slnx"))) path = path.Parent;
        string file = Path.Combine(path!.FullName, "docs", "tasks", "L", "R33", "reference", station + ".json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(file));
        return document.RootElement.Clone();
    }

    [Theory]
    [InlineData("axial-short")]
    [InlineData("mesh-variant")]
    [InlineData("bending")]
    public void SingleDirectionMatchesFrozenModeClassAndReconstructsAtOriginalScale(string name)
    {
        var station = Read(name);
        var basis = DenseMatrix.OfRowArrays(station.GetProperty("basis").Deserialize<double[][]>()!);
        var ranks = station.GetProperty("ranks").Deserialize<int[]>()!;
        foreach (var (vectors, expected) in new[] { ("witnessVectors","witnessPercent"), ("vectors","percent") })
        {
            for (int i = 0; i < 4; i++)
            {
                var original = station.GetProperty(vectors)[i].Deserialize<double[]>()!;
                var target = station.GetProperty(expected)[i].Deserialize<double[]>()!;
                if (vectors == "witnessVectors")
                {
                    double[] known = i == 3 ? [10,20,30,40] : Enumerable.Range(0,4).Select(j => j == i ? 100d : 0d).ToArray();
                    Assert.All(target.Zip(known), pair => Assert.InRange(Math.Abs(pair.First - pair.Second), 0, 1e-9));
                }
                foreach (double scale in new[] { 1d, -3.7, 1e-80 })
                {
                    var raw = DenseMatrix.OfColumnArrays(original.Select(x => x * scale).ToArray());
                    var (groups,residual) = CfsmProjection.Decompose(basis,ranks,raw);
                    Assert.InRange(residual, 0, 1e-10);
                    var reconstructed = new double[original.Length];
                    for (int g = 0; g < 4; g++)
                    {
                        Assert.InRange(Math.Abs(groups[g].ParticipationPercent - target[g]), 0, 1e-8);
                        Assert.Equal(ranks[g], groups[g].BasisRank);
                        var component = groups[g].ComponentVector!.Value.Span;
                        for (int j = 0; j < component.Length; j++) reconstructed[j] += component[j] / scale;
                    }
                    Assert.InRange((DenseVector.OfArray(reconstructed) - DenseVector.OfArray(original)).L2Norm(), 0, 1e-9);
                }
            }
        }
    }

    [Theory]
    [InlineData("axial-short")]
    [InlineData("mesh-variant")]
    public void RestrictedEigenvectorsSatisfyOriginalVirtualWorkAndFrozenModeClassification(string name)
    {
        var s = Read(name);
        var basis = DenseMatrix.OfRowArrays(s.GetProperty("basis").Deserialize<double[][]>()!);
        var k = DenseMatrix.OfRowArrays(s.GetProperty("elastic").Deserialize<double[][]>()!);
        var g = DenseMatrix.OfRowArrays(s.GetProperty("geometric").Deserialize<double[][]>()!);
        var ranks = s.GetProperty("ranks").Deserialize<int[]>()!;
        foreach (var check in s.GetProperty("constrained").EnumerateArray())
        {
            int group = check.GetProperty("group").GetInt32() - 1;
            var t = basis.SubMatrix(0,basis.RowCount,ranks.Take(group).Sum(),ranks[group]);
            var v = DenseVector.OfArray(check.GetProperty("stripVector").Deserialize<double[]>()!);
            double root = check.GetProperty("stripRoot").GetDouble();
            var q = t.Svd().Solve(v);
            var imbalance = k * v - root * (g * v);
            var projected = t.TransposeThisAndMultiply(imbalance);
            double denominator = (t.TransposeThisAndMultiply(k * t).FrobeniusNorm() +
                root * t.TransposeThisAndMultiply(g * t).FrobeniusNorm()) * q.L2Norm();
            Assert.InRange(projected.L2Norm() / denominator, 0, 1e-8);
            Assert.InRange(Math.Abs(root / check.GetProperty("root").GetDouble() - 1), 0, 1e-3);
            var (shares,_) = CfsmProjection.Decompose(basis, ranks, DenseMatrix.OfColumnArrays(v.ToArray()));
            Assert.InRange(shares[group].ParticipationPercent, 100 - 1e-7, 100);
        }
    }

    [Fact]
    public void CompleteNearClusterIsInvariantUnderRotationAndColumnRescaling()
    {
        var s = Read("axial-cluster");
        var basis = DenseMatrix.OfRowArrays(s.GetProperty("basis").Deserialize<double[][]>()!);
        var ranks = s.GetProperty("ranks").Deserialize<int[]>()!;
        var span = DenseMatrix.OfColumnArrays(s.GetProperty("vectors").Deserialize<double[][]>()!.Take(2).ToArray());
        var rotated = span * DenseMatrix.OfArray(new double[,] { {0.6, -0.8}, {0.8, 0.6} });
        rotated.SetColumn(1, -17 * rotated.Column(1));
        var expected = s.GetProperty("clusterPercent").Deserialize<double[]>()!;
        var (groups, _) = CfsmProjection.Decompose(basis, ranks, rotated);
        Assert.InRange(CfsmProjection.Angle(span,rotated), 0, 1e-12);
        for (int i = 0; i < 4; i++)
        {
            Assert.Null(groups[i].ComponentVector);
            Assert.InRange(Math.Abs(expected[i] - groups[i].ParticipationPercent), 0, 1e-7);
        }
    }

    [Fact]
    public void RepeatedEigenvalueKeepsTheWholeEigenspaceAndRejectsDependentColumns()
    {
        var basis = DenseMatrix.CreateIdentity(4);
        var frame = DenseMatrix.OfArray(new double[,] { {1,0}, {0,1}, {0,0}, {0,0} });
        var k = DenseMatrix.OfDiagonalArray([2,2,3,4]);
        Assert.Equal(0d, (k * frame - 2 * frame).FrobeniusNorm());
        var (groups, _) = CfsmProjection.Decompose(basis, [1,1,1,1], frame);
        Assert.Equal(new[] {50d,50d,0d,0d}, groups.Select(g => g.ParticipationPercent));
        frame.SetColumn(1, frame.Column(0));
        Assert.Throws<InvalidDataException>(() => CfsmProjection.Frame(frame));
        basis.SetColumn(1,basis.Column(0));
        Assert.Throws<InvalidDataException>(() => CfsmProjection.Decompose(basis,[1,1,1,1],frame));
    }
}
