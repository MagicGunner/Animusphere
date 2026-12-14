using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class St170ReciprocityTests
{
    [Fact]
    public void InclinedCornerElementEnergiesRemainReciprocalAfterAssembly()
    {
        var steel = MaterialDefinition.CreateDefaultSteel();
        var template = RoundedCornerSquareTubeParameters.CreateStandardSt170(40,steel.Id,1,2);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("ST170","ST170",template)).Value!;
        var load = K2LoadingPreparation.Axial(1);
        var length = LongitudinalExpansionSpec.ForHalfWavelength(40);
        var original = GlobalMatrixAssembler.Assemble(mesh,steel,load,length).Value!;
        var paired = GlobalMatrixAssembler.Assemble(mesh,steel,load,length,AssemblyConstraintSpec.St170SingleTerm).Value!;
        Assert.Equal(48, paired.GlobalElasticStiffness.RowCount);
        Check(original.GlobalElasticStiffness,paired.GlobalElasticStiffness);
        Check(original.GlobalGeometricStiffness,paired.GlobalGeometricStiffness);
    }

    [Theory]
    [InlineData(4, 3, 40)]
    [InlineData(5, 5, 10000)]
    [InlineData(7, 6, 6000)]
    public void PairedOpenBendingPreservesElementEnergyAndPreload(int flats, int arcs, double a)
    {
        var steel = MaterialDefinition.CreateDefaultSteel();
        var template = new LippedChannelSectionParameters(210,100,50,2,steel.Id,4,flats,arcs);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("C","Channel",template)).Value!;
        var length = LongitudinalExpansionSpec.ForHalfWavelength(a);
        var moment = LoadingDefinition.FromCentroidalResultants("Mx",new(0,1e6,0),"Derived");
        foreach (var load in new[] { moment, K2LoadingPreparation.Axial(10000) })
        {
            var original = GlobalMatrixAssembler.Assemble(mesh,steel,load,length).Value!;
            var paired = GlobalMatrixAssembler.Assemble(mesh,steel,load,length,AssemblyConstraintSpec.OpenBendingSingleTerm).Value!;
            Assert.Equal(4 * (5 * flats + 4 * arcs + 1),paired.GlobalElasticStiffness.RowCount);
            Assert.Equal(GlobalMatrixAssembler.OpenBendingMethodVersion,paired.MethodVersion);
            Check(original.GlobalElasticStiffness, paired.GlobalElasticStiffness);
            Check(original.GlobalGeometricStiffness, paired.GlobalGeometricStiffness);
        }
    }

    private static void Check(DenseMatrixBuffer original, DenseMatrixBuffer paired)
    {
        Assert.Equal(original.RowCount,paired.RowCount);
        double norm = 0, delta = 0;
        for (int i=0; i<paired.RowCount; i++)
        for (int j=0; j<paired.RowCount; j++)
        {
            Assert.Equal(paired[i,j],paired[j,i]);
            norm += Math.Pow(original[i,j],2);
            delta += Math.Pow(original[i,j]-paired[i,j],2);
        }
        Assert.InRange(Math.Sqrt(delta/norm),0,1e-14);
    }
}
