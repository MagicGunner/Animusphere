using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class OctagonalAssemblyTests
{
    private static readonly MaterialDefinition Steel = MaterialDefinition.CreateDefaultSteel();

    private static SectionMesh Tube(double rotation) => SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(
        "octagon","F",new ChamferedOctagonalTubeSectionParameters(170,150,35,30,2.5,Steel.Id,8,rotation))).Value!;

    [Theory]
    [InlineData(40)]
    [InlineData(10000)]
    public void RotatedInclinedAndArcElementsRetainSymmetricEnergy(double length)
    {
        var mesh = Tube(17);
        var term = LongitudinalExpansionSpec.ForHalfWavelength(length);
        var request = new FsmLoadingRequest(FsmLoadCase.TensionBending,FsmLoadingPath.Proportional,
            CoordinateAxis.SectionHorizontalX,1,-5000,1e6);
        var load = K2LoadingPreparation.Prepare(mesh,request).Value!.VariableLoading;
        var full = GlobalMatrixAssembler.Assemble(mesh,Steel,load,term).Value!;
        var paired = GlobalMatrixAssembler.Assemble(mesh,Steel,load,term,AssemblyConstraintSpec.St170SingleTerm).Value!;
        Check(full.GlobalElasticStiffness,paired.GlobalElasticStiffness);
        Check(full.GlobalGeometricStiffness,paired.GlobalGeometricStiffness);

        static void Check(DenseMatrixBuffer a, DenseMatrixBuffer b)
        {
            Assert.Equal(192,b.RowCount);
            double norm = 0, error = 0;
            for (int i = 0; i < b.RowCount; i++)
            for (int j = 0; j < b.RowCount; j++)
            {
                Assert.Equal(b[i,j],b[j,i]);
                norm += a[i,j]*a[i,j];
                error += Math.Pow(a[i,j]-b[i,j],2);
            }
            Assert.InRange(Math.Sqrt(error/norm),0,1e-14);
        }
    }

    [Theory]
    [InlineData(1,10000,true)]
    [InlineData(-1,-7500,true)]
    [InlineData(-1,10000,false)]
    [InlineData(1,-7500,false)]
    public void RotatingShapeAndMomentTogetherPreservesSignedStress(int sign, double force, bool fixedPath)
    {
        var first = Prepare(Tube(0),CoordinateAxis.SectionHorizontalX);
        var rotated = Prepare(Tube(90),CoordinateAxis.SectionVerticalZ);
        Assert.Equal(fixedPath ? force : null, rotated.FixedAxialForceN);
        Assert.Equal(fixedPath ? 0 : force,rotated.VariableLoading.CentroidalLoading!.AxialForceN);
        Assert.Equal(first.VariableStress.ReferenceMomentXMxNmm,rotated.VariableStress.ReferenceMomentZMzNmm,6);
        for (int i = 0; i < 48; i++)
            Assert.Equal(first.VariableStress.NodalStresses[i].LongitudinalStressMpa,
                rotated.VariableStress.NodalStresses[i].LongitudinalStressMpa,10);

        FsmLoadingPreview Prepare(SectionMesh mesh, CoordinateAxis axis)
        {
            var request = new FsmLoadingRequest(force > 0 ? FsmLoadCase.CompressionBending : FsmLoadCase.TensionBending,
                fixedPath ? FsmLoadingPath.FixedAxialForce : FsmLoadingPath.Proportional,axis,sign,force,fixedPath ? null : 1e6);
            var load = K2LoadingPreparation.Prepare(mesh,request).Value!;
            var input = AnalysisInput.CreateSignatureSweep("F",CaseOriginKind.Derived,Steel,mesh,
                load.VariableLoading,new([40,10000]),fixedAxialForceN:load.FixedAxialForceN);
            Assert.Empty(GeneralSectionDomain.Check(input,240));
            return load;
        }
    }
}
