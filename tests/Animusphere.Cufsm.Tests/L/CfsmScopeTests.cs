using Animusphere.Cufsm.Analysis;
using Animusphere.Cufsm.Classification;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Xunit;

namespace Animusphere.Cufsm.Tests.L;

public sealed class CfsmScopeTests
{
    [Theory]
    [InlineData("ST170", 192, "CfsmBasis.Rounded")]
    [InlineData("RoundedC", 76, "CfsmBasis.Rounded")]
    [InlineData("SharpBox", 64, "CfsmBasis.Topology")]
    [InlineData("DenseC", 144, "CfsmBasis.Mesh")]
    public async Task OrdinaryAdmissionIsIndependentOfBasisSupport(string caseId, int order, string code)
    {
        var steel = MaterialDefinition.CreateDefaultSteel();
        PresetSectionParameters section = caseId switch
        {
            "ST170" => new RoundedCornerSquareTubeParameters(170, 40, 4, steel.Id,
                straightSubdivisions: 6, cornerSubdivisions: 6),
            "RoundedC" => new LippedChannelSectionParameters(120, 60, 15, 1, steel.Id, 6, 2, 2),
            "SharpBox" => new RectangularTubeSectionParameters(100, 150, 4, steel.Id),
            "DenseC" => new LippedChannelSectionParameters(120, 60, 15, 1, steel.Id, straightSubdivisions: 7),
            _ => throw new ArgumentOutOfRangeException(nameof(caseId))
        };
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(caseId, caseId, section)).Value!;
        Assert.NotNull(mesh.ContentHash);
        Assert.Equal(order, SectionMeshBuilder.CountDegreesOfFreedom(mesh, [1]).TotalDofCount);
        var load = K2LoadingPreparation.Prepare(mesh,
            new(FsmLoadCase.PureCompression, FsmLoadingPath.Proportional, null, 0, null, null)).Value!;
        var input = AnalysisInput.CreateSignatureSweep(caseId, CaseOriginKind.Derived,
            steel, mesh, load.VariableLoading, new([40, 100]));
        Assert.Empty(GeneralSectionDomain.Check(input, 240));

        // Exercise the scope guard without synthesizing any spectrum or certified modes.
        var run = new AnalysisResult(caseId, input.CaseOrigin, input.AnalysisType, ExecutionStatus.NotRun,
            ConvergenceStatus.NotEvaluated, VerificationStatus.NotRun, VerificationStatus.NotRun,
            new(input.SchemaVersion, "", mesh.ContentHash, "", "", ContractMetadata.PinnedUpstreamCommit,
                "", input.Precision.ToleranceVersion, "", "", "", "", 1, null, "scope only"), null, [], []);
        var view = await new CfsmAutonomousDecompositionService().DecomposeAsync(new(input, run, 0, 1), default);
        Assert.Equal(CfsmDecompositionStatus.NotSupported, view.Status);
        Assert.Equal(code, Assert.Single(view.Diagnostics).Code);
        Assert.Empty(view.Contributions);
        Assert.Empty(view.OriginalModeNumbers);
        Assert.Null(view.Evidence);
    }
}
