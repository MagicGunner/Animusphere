using Animusphere.Cufsm.Classification;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using MathNet.Numerics.LinearAlgebra.Double;
using Xunit;

namespace Animusphere.Cufsm.Tests.L;

public sealed class AutonomousBasisPermutationTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach (var (depth, flange, lip, thickness) in new[]
                 { (100d, 50d, 12d, 2d), (180d, 100d, 25d, 0.8d), (137d, 70d, 16d, 1.1d) })
            foreach (int subdivisions in new[] { 3, 4, 5, 6 })
                foreach (double length in new[] { 40d, 10000d })
                    yield return [depth, flange, lip, thickness, subdivisions, length];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ReorderedMeshPreservesNormalizedNaturalColumns(double depth, double flange, double lip,
        double thickness, int subdivisions, double length)
    {
        var material = MaterialDefinition.CreateDefaultSteel();
        var parameters = new LippedChannelSectionParameters(depth, flange, lip, thickness, material.Id,
            straightSubdivisions: subdivisions);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C", parameters)).Value!;
        static int Relabel(int id) => 12345 - 7 * id;
        var nodes = mesh.Nodes.Reverse()
            .Select(n => new SectionNode(Relabel(n.Id), n.XMm, n.ZMm, n.DofFlags)).ToArray();
        var strips = mesh.Strips.Reverse()
            .Select(s => new SectionStrip(Relabel(s.Id), Relabel(s.StartNodeId), Relabel(s.EndNodeId),
                s.ThicknessMm, s.MaterialId, s.RegionId, s.RegionKind)).ToArray();
        var hash = SectionMeshBuilder.ComputeContentHash(mesh.SectionId, mesh.SourceKind, mesh.TopologyKind,
            mesh.TemplateVersion, nodes, strips);
        var permuted = new SectionMesh(mesh.SectionId, mesh.SourceKind, mesh.TopologyKind, nodes, strips,
            mesh.TemplateVersion, hash);

        var original = AutonomousCfsmBasis.Build(mesh, material, length, default);
        var reordered = AutonomousCfsmBasis.Build(permuted, material, length, default);
        int n = nodes.Length;
        int[] ranks = [4, 2, 2 * n - 4, 2 * n - 2];
        Assert.Equal(ranks, original.Ranks);
        Assert.Equal(ranks, reordered.Ranks);
        foreach (var result in new[] { original, reordered })
        {
            Assert.InRange(result.ConditionNumber, 1, 1e8);
            Assert.InRange(result.ConstraintResidual, 0, 1e-8);
        }
        // Undo node storage reversal independently in both raw CUFSM blocks (u,v) and (w,theta).
        var restored = DenseMatrix.Create(4 * n, 4 * n, (row, col) =>
        {
            int blockStart = row < 2 * n ? 0 : 2 * n;
            int index = row - blockStart;
            return reordered.Basis[blockStart + 2 * (n - 1 - index / 2) + index % 2, col];
        });
        for (int col = 0; col < 4 * n; col++)
        {
            var u = original.Basis.Column(col);
            var v = restored.Column(col);
            double signIndependentError = Math.Min((u - v).L2Norm(), (u + v).L2Norm());
            Assert.True(signIndependentError <= 1e-10, $"Column {col} changed by {signIndependentError:R}.");
        }
    }
}
