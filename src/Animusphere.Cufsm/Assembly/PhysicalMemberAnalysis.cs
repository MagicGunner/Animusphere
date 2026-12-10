using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;

namespace Animusphere.Cufsm.MatrixAssembly;

/// <summary>Dense FP64 pencil payloads in bytes. Worker scratch and object overhead are accounted separately.</summary>
public sealed record MemberMatrixSize(long FullOrder, long ReducedOrder, long PencilBytes)
{
    public static MemberMatrixSize Estimate(SectionMesh mesh, int termCount, bool hasPreload)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(termCount);
        checked
        {
            long full = 4L * mesh.Nodes.Count * termCount;
            long free = 0;
            foreach (var node in mesh.Nodes)
            {
                var f = node.DofFlags;
                free += Convert.ToInt32(f.FreeU) + Convert.ToInt32(f.FreeV) +
                    Convert.ToInt32(f.FreeW) + Convert.ToInt32(f.FreeR);
            }
            free *= termCount;
            long entries = full * full + (free == full ? 0 : free * free);
            return new(full, free, entries * 2 * sizeof(double) * (hasPreload ? 2 : 1));
        }
    }
}

/// <summary>One physical length in mm. The injected point solver owns full-spectrum and preload certification.</summary>
public static class PhysicalMemberAnalysis
{
    public const int MaximumOrder = 240;

    public static OperationResult<LengthAnalysisPointResult> Solve(SectionMesh mesh, MaterialDefinition material,
        MemberAnalysisSpecification member, LoadingDefinition variableLoading, double? fixedAxialForceN,
        Func<AssembledSystemMatrices, AssembledSystemMatrices?, CancellationToken,
            OperationResult<LengthAnalysisPointResult>> certifiedSolve,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(certifiedSolve);
        if (cancellationToken.IsCancellationRequested)
            return OperationResult<LengthAnalysisPointResult>.Cancelled();

        MemberMatrixSize size;
        try
        {
            size = MemberMatrixSize.Estimate(mesh, member.LongitudinalTerms.Count, fixedAxialForceN.HasValue);
        }
        catch (OverflowException)
        {
            return OverBudget("Physical member matrix size exceeds Int64 capacity.");
        }
        if (size.FullOrder > MaximumOrder)
            return OverBudget($"Physical member full order {size.FullOrder}, reduced {size.ReducedOrder}, pencil bytes {size.PencilBytes}, maximum order {MaximumOrder}.");

        if (fixedAxialForceN is double force &&
            (!double.IsFinite(force) || variableLoading.CentroidalLoading is not { AxialForceN: 0 } bending ||
             (bending.MomentXMxNmm == 0 && bending.MomentZMzNmm == 0)))
            return OperationResult<LengthAnalysisPointResult>.Failed([Diagnostic.Create("K2.InvalidLoading",
                DiagnosticSeverity.Error, AnalysisStage.ReferenceStress, "Fixed axial preload requires a finite force and a variable bending moment.")]);
        var expansion = LongitudinalExpansionSpec.FromMemberAnalysis(member);
        OperationResult<AssembledSystemMatrices> Assemble(LoadingDefinition load) =>
            GlobalMatrixAssembler.Assemble(mesh, material, load, expansion, AssemblyConstraintSpec.PhysicalMemberEnergy, cancellationToken: cancellationToken);
        var variable = Assemble(variableLoading);
        if (!variable.IsSuccess)
            return new(variable.Status, null, variable.Diagnostics);
        AssembledSystemMatrices? preload = null;
        if (fixedAxialForceN is double axial)
        {
            var initial = Assemble(K2LoadingPreparation.Axial(axial));
            if (!initial.IsSuccess)
                return new(initial.Status, null, initial.Diagnostics);
            preload = initial.Value;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = certifiedSolve(variable.Value!, preload, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!result.IsSuccess) return result;
            return result with { Value = result.Value! with {
                LengthKind = expansion.LengthKind, LengthMm = expansion.LengthMm,
                EndCondition = expansion.EndCondition, LongitudinalTerms = expansion.Terms } };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResult<LengthAnalysisPointResult>.Cancelled();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException)
        {
            return OperationResult<LengthAnalysisPointResult>.Failed([Diagnostic.Create("K2.MemberSolverFailure",
                DiagnosticSeverity.Error, AnalysisStage.EigenSolve, error.Message)]);
        }
    }

    private static OperationResult<LengthAnalysisPointResult> OverBudget(string reason) =>
        OperationResult<LengthAnalysisPointResult>.Failed([Diagnostic.Create("K2.MemberOrderBudget",
            DiagnosticSeverity.Error, AnalysisStage.Assembly, reason)]);
}
