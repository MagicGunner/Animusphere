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
        Check(original.GlobalElasticStiffness,paired.GlobalElasticStiffness);
        Check(original.GlobalGeometricStiffness,paired.GlobalGeometricStiffness);
    }

    private static void Check(DenseMatrixBuffer original, DenseMatrixBuffer paired)
    {
        Assert.Equal(48,paired.RowCount);
        double norm = 0, delta = 0;
        for (int i=0; i<48; i++)
        for (int j=0; j<48; j++)
        {
            Assert.Equal(paired[i,j],paired[j,i]);
            norm += Math.Pow(original[i,j],2);
            delta += Math.Pow(original[i,j]-paired[i,j],2);
        }
        Assert.InRange(Math.Sqrt(delta/norm),0,1e-14);
    }
}
