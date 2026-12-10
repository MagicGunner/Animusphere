using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Xunit;

namespace Animusphere.Cufsm.Tests.MatrixAssembly;

public sealed class PhysicalMemberAssemblyTests
{
    [Theory]
    [InlineData(EndConditionKind.SimplySupported, 0)]
    [InlineData(EndConditionKind.ClampedClamped, 2)]
    [InlineData(EndConditionKind.SimplySupportedClamped, 1)]
    public void OpenChannelPreservesPhysicalLengthAndCoupledTermBlocks(EndConditionKind boundary, int coupledGap)
    {
        const double length = 600;
        var steel = MaterialDefinition.CreateDefaultSteel();
        var preset = new LippedChannelSectionParameters(121, 81, 15.5, 1, steel.Id, straightSubdivisions: 3);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("C", "C", preset)).Value!;
        AssembledSystemMatrices Assemble(LongitudinalExpansionSpec spec) =>
            GlobalMatrixAssembler.Assemble(mesh, steel, K2LoadingPreparation.Axial(1), spec).Value!;

        var member = Assemble(LongitudinalExpansionSpec.ForPhysicalMember(length, boundary, [1, 2, 3]));
        Assert.Equal(LengthParameterKind.PhysicalMemberLength, member.Expansion.LengthKind);
        Assert.Equal(192, member.ReducedSystem.ReductionMap.FreeDofCount);
        int blockSize = 4 * mesh.Nodes.Count;
        foreach (var matrix in new[] { member.GlobalElasticStiffness, member.GlobalGeometricStiffness })
        {
            for (int gap = 1; gap < 3; gap++)
            {
                double largest = 0;
                for (int i = 0; i < blockSize; i++)
                for (int j = 0; j < blockSize; j++)
                    largest = Math.Max(largest, Math.Abs(matrix[i, gap * blockSize + j]));
                Assert.Equal(gap == coupledGap, largest > 0);
            }
        }

        if (boundary == EndConditionKind.SimplySupported)
        {
            var half = Assemble(LongitudinalExpansionSpec.ForHalfWavelength(length));
            for (int i = 0; i < blockSize; i++)
            for (int j = 0; j < blockSize; j++)
            {
                Assert.Equal(half.GlobalElasticStiffness[i,j], member.GlobalElasticStiffness[i,j]);
                Assert.Equal(half.GlobalGeometricStiffness[i,j], member.GlobalGeometricStiffness[i,j]);
            }
        }
    }
}
