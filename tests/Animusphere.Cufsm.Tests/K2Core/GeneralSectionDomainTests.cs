using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Core;

public sealed class GeneralSectionDomainTests
{
    private static readonly MaterialDefinition Steel = MaterialDefinition.CreateDefaultSteel();
    private static readonly SectionNode[] Nodes = [new(10,0,0),new(30,70,0),new(40,70,35),new(20,0,35)];

    private static SectionMesh Mesh(SectionTopologyKind kind, params (int Start,int End)[] edges)
    {
        var strips = edges.Select((e,i) => new SectionStrip(i+1,e.Start,e.End,1.017+i/20d,Steel.Id,"wall")).ToArray();
        return new("custom",SectionGeometrySourceKind.CustomManualMesh,kind,Nodes,strips);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndependentPlateThicknessAndExternalIdsDoNotRequireArchivedIdentity(bool closed)
    {
        var mesh = closed ? Mesh(SectionTopologyKind.ClosedSingleLoop,(10,30),(30,40),(40,20),(20,10)) :
            Mesh(SectionTopologyKind.Open,(10,30),(30,40),(40,20));
        Assert.Empty(GeneralSectionDomain.CheckMesh(mesh,Steel,240));
        Assert.False(GeneralSectionDomain.HasBoundMesh(mesh));
        var bound = SectionMeshBuilder.BuildMesh(SectionDefinition.FromCustomMesh("renamed","trial",
            new(mesh.Nodes,mesh.Strips,mesh.TopologyKind))).Value!;
        Assert.True(GeneralSectionDomain.HasBoundMesh(bound));
        var load = K2LoadingPreparation.Prepare(bound,new(FsmLoadCase.PureCompression,FsmLoadingPath.Proportional,null,0,null,null)).Value!;
        AnalysisInput Input(double[] lengths) => AnalysisInput.CreateSignatureSweep("general",CaseOriginKind.Derived,
            Steel,bound,load.VariableLoading,new(lengths));
        Assert.Empty(GeneralSectionDomain.Check(Input([40,173.12,10000]),240));
        foreach (double[] lengths in new double[][] { [40], [39,42], [42,42], [40,10001], [73,60] })
            Assert.NotEmpty(GeneralSectionDomain.Check(Input(lengths),240));
        Assert.Equal("K2.General.Order",Assert.Single(GeneralSectionDomain.CheckMesh(bound,Steel,15)).Code);
        var other = MaterialDefinition.CreateIsotropic(Steel.Id,"test",190000,0.3,"test");
        Assert.Equal("K2.General.Material",Assert.Single(GeneralSectionDomain.CheckMesh(bound,other,240)).Code);
    }

    [Theory]
    [InlineData(170, 7, true)]
    [InlineData(170, 8, false)]
    [InlineData(180, 7, false)]
    public void SignedBendingExtensionChecksSectionIdentityAndOrder(int side, int flat, bool admitted)
    {
        var section = new RoundedCornerSquareTubeParameters(side, 40, 4, Steel.Id,
            straightSubdivisions: flat, cornerSubdivisions: 8);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("tube", "tube", section)).Value!;
        foreach (var axis in new[] { CoordinateAxis.SectionVerticalZ, CoordinateAxis.SectionHorizontalX })
        {
            var load = K2LoadingPreparation.Prepare(mesh, new(FsmLoadCase.CompressionBending,
                FsmLoadingPath.Proportional, axis, -1, 10000, 1000000)).Value!;
            var input = AnalysisInput.CreateSignatureSweep("tube", CaseOriginKind.Derived, Steel,
                mesh, load.VariableLoading, new([40, 10000]));
            Assert.Equal(admitted, GeneralSectionDomain.Check(input, 240).Count == 0);
        }
    }

    [Fact]
    public void InvalidPathsAreRejectedBeforeAssembly()
    {
        var crossing = Mesh(SectionTopologyKind.Open,(10,40),(40,30),(30,20));
        Assert.Contains(GeneralSectionDomain.CheckMesh(crossing,Steel,240),d=>d.Code==GeometryDiagnosticCodes.StripIntersection);
        var disconnected = Mesh(SectionTopologyKind.Open,(10,30),(40,20));
        Assert.Contains(GeneralSectionDomain.CheckMesh(disconnected,Steel,240),d=>d.Code==GeometryDiagnosticCodes.DisconnectedMesh);
        var branched = Mesh(SectionTopologyKind.Branched,(10,30),(30,40),(30,20));
        Assert.NotEmpty(GeneralSectionDomain.CheckMesh(branched,Steel,240));
        var twoCells = Mesh(SectionTopologyKind.MultiCell,(10,30),(30,40),(40,20),(20,10),(10,40));
        Assert.NotEmpty(GeneralSectionDomain.CheckMesh(twoCells,Steel,240));
        var broken = Mesh(SectionTopologyKind.ClosedSingleLoop,(10,30),(30,40),(40,20));
        Assert.Contains(GeneralSectionDomain.CheckMesh(broken,Steel,240),d=>d.Code==GeometryDiagnosticCodes.BrokenClosedLoop);
        var badPlate = SectionDefinition.FromCustomPlates("invalid","test",new(Nodes,[new(1,10,30,double.NaN,Steel.Id)]));
        Assert.Contains(SectionMeshBuilder.BuildMesh(badPlate).Diagnostics,d=>d.Code==GeometryDiagnosticCodes.InvalidWallThickness);
    }
}
