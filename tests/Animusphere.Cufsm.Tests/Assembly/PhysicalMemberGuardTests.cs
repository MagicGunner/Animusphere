using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Cufsm.Reconstruction;
using Xunit;

namespace Animusphere.Cufsm.Tests.MatrixAssembly;

public sealed class PhysicalMemberGuardTests
{
    private static readonly MaterialDefinition Steel = MaterialDefinition.CreateDefaultSteel();
    private static readonly SectionMesh Angle = new("angle", SectionGeometrySourceKind.CustomManualMesh,
        SectionTopologyKind.Open,
        [new(10,0,0,new NodeDofFlags(false,true,false,true)),new(20,50,0),new(30,50,80)],
        [new(1,10,20,2,Steel.Id,"flange"),new(2,20,30,2,Steel.Id,"web")]);

    [Fact]
    public void PhysicalOrderGuardUsesFullDimensionBeforeSolverOrReduction()
    {
        var limit = MemberMatrixSize.Estimate(Angle,20,false);
        Assert.Equal(240,limit.FullOrder);
        Assert.Equal(200,limit.ReducedOrder);
        Assert.Equal(16L*(240*240+200*200),limit.PencilBytes);
        Assert.Equal(2*limit.PencilBytes,MemberMatrixSize.Estimate(Angle,20,true).PencilBytes);
        var member = new MemberAnalysisSpecification(600,EndConditionKind.ClampedClamped,Enumerable.Range(1,21).ToArray());
        var result = PhysicalMemberAnalysis.Solve(Angle,Steel,member,K2LoadingPreparation.Axial(1),null,
            (_,_,_)=>throw new InvalidOperationException("Solver entered above full-order budget."));
        Assert.Null(result.Value);
        Assert.Contains(result.Diagnostics,d=>d.Code=="K2.MemberOrderBudget");
    }

    [Fact]
    public void InvalidCertificateProducesFailureWithoutPoint()
    {
        var member = new MemberAnalysisSpecification(600,EndConditionKind.ClampedClamped,[1,3]);
        var result = PhysicalMemberAnalysis.Solve(Angle,Steel,member,K2LoadingPreparation.Axial(1),null,
            (_,_,_) => throw new InvalidDataException("Incomplete certified cluster"));
        Assert.Equal(ExecutionStatus.Failed,result.Status);
        Assert.Null(result.Value);
        Assert.Contains(result.Diagnostics,d=>d.Code=="K2.MemberSolverFailure");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailureAndDeadlineDiscardPoint(bool expires)
    {
        var member = new MemberAnalysisSpecification(900,EndConditionKind.SimplySupportedClamped,[1,3]);
        using var deadline = new CancellationTokenSource();
        bool entered = false;
        var result = PhysicalMemberAnalysis.Solve(Angle,Steel,member,K2LoadingPreparation.Axial(1),null,
            (system,_,token)=>{
                entered = true;
                var map = system.ReducedSystem.ReductionMap;
                Assert.Equal(20,map.FreeDofCount);
                var full = map.ExpandReducedVector(Enumerable.Repeat(1.0,20).ToArray());
                Assert.All(map.FixedDofIndices,i=>Assert.Equal(0,full[i]));
                var mode = new BucklingMode(1,1,1,0,0,full,system.DofMap,ModeNormalizationRule.Custom,
                    1,0,0,ModeClassificationResult.CreateUnclassified("Kinematic witness"));
                Vector3D At(double xi) => ModeShapeSampler.EvaluateStripPoint(Angle,mode,
                    system.Expansion.LengthKind,member.MemberLengthMm,member.EndCondition,1,xi,0).UnscaledGlobalDisplacement;
                Assert.Equal(0,At(0).X);
                Assert.True(Math.Abs(At(0).Y)>1);
                Assert.Equal(new Vector3D(0,0,0),At(1));
                const double step=1e-5;
                Assert.True(Math.Abs(At(step).X/step)>1);
                Assert.True(Math.Abs(At(1-step).X/step)<1e-6);

                if (expires)
                {
                    deadline.CancelAfter(TimeSpan.FromMilliseconds(5));
                    Assert.True(token.WaitHandle.WaitOne(TimeSpan.FromSeconds(5)));
                }
                return OperationResult<LengthAnalysisPointResult>.Failed([Diagnostic.Create("WorkerFailure",
                    DiagnosticSeverity.Error,AnalysisStage.EigenSolve,"Injected worker failure")]);
            },deadline.Token);
        Assert.True(entered);
        Assert.Null(result.Value);
        Assert.Equal(expires ? ExecutionStatus.Cancelled : ExecutionStatus.Failed,result.Status);
        var cancelled = PhysicalMemberAnalysis.Solve(Angle,Steel,member,K2LoadingPreparation.Axial(1),null,
            (_,_,_)=>throw new InvalidOperationException(),new CancellationToken(true));
        Assert.Equal(ExecutionStatus.Cancelled,cancelled.Status);
        Assert.Null(cancelled.Value);
    }
}
