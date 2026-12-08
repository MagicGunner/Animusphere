using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Section;

namespace Animusphere.Cufsm.Loading;

public static class K2LoadingPreparation
{
    public static LoadingDefinition Axial(double n) => Load(n, 0, 0);

    private static LoadingDefinition Load(double n, double mx, double mz) =>
        LoadingDefinition.FromCentroidalResultants("K2-centroidal", new(n, mx, mz), "K2 centroidal geometric axes");

    public static OperationResult<FsmLoadingPreview> Prepare(SectionMesh mesh, FsmLoadingRequest request)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return PrepareFinite(mesh, request);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            // Finite loads can overflow while applying the inertia tensor to this mesh.
            return Invalid(ex.Message);
        }
    }

    private static OperationResult<FsmLoadingPreview> PrepareFinite(SectionMesh mesh, FsmLoadingRequest request)
    {
        var properties = SectionPropertiesCalculator.ComputeProperties(mesh);
        if (properties.Value is not { } p)
            return OperationResult<FsmLoadingPreview>.Failed(properties.Diagnostics);

        bool fixedPath = request.LoadingPath == FsmLoadingPath.FixedAxialForce;
        double? force = request.AxialForceN, magnitude = request.ReferenceMomentMagnitudeNmm;
        bool valid = request.LoadCase switch
        {
            FsmLoadCase.PureCompression or FsmLoadCase.PureBending => !fixedPath && force is null && magnitude is null,
            FsmLoadCase.CompressionBending => fixedPath ? force >= 0 : force > 0,
            FsmLoadCase.TensionBending => force < 0,
            _ => false
        };
        bool axialOnly = request.LoadCase == FsmLoadCase.PureCompression;
        bool interaction = request.LoadCase is FsmLoadCase.CompressionBending or FsmLoadCase.TensionBending;
        valid &= Enum.IsDefined(request.LoadingPath) && (force is null || double.IsFinite(force.Value));
        valid &= axialOnly ? request.BendingAxis is null && request.BendingDirection == 0 :
            request.BendingAxis is CoordinateAxis.SectionHorizontalX or CoordinateAxis.SectionVerticalZ &&
            request.BendingDirection is 1 or -1;
        valid &= interaction && !fixedPath ? magnitude is > 0 && double.IsFinite(magnitude.Value) : magnitude is null;
        if (!valid) return Invalid("Inconsistent load case, path, axis, direction or signed reference loads.");

        bool x = request.BendingAxis == CoordinateAxis.SectionHorizontalX;
        double moment = 0;
        if (!axialOnly)
        {
            if (magnitude is null)
            {
                var unit = ReferenceStressBuilder.BuildReferenceStress(mesh, Load(0, x ? 1 : 0, x ? 0 : 1), p);
                if (unit.Value is null) return OperationResult<FsmLoadingPreview>.Failed(unit.Diagnostics);
                magnitude = 1 / unit.Value.NodalStresses.Max(s => Math.Abs(s.LongitudinalStressMpa));
                if (!double.IsFinite(magnitude.Value)) return Invalid("Undefined unit bending stress.");
            }
            moment = request.BendingDirection * magnitude.Value;
        }
        double n = axialOnly ? p.AreaMm2 : fixedPath ? 0 : force ?? 0;
        var variable = Load(n, x ? moment : 0, x ? 0 : moment);
        var stress = ReferenceStressBuilder.BuildReferenceStress(mesh, variable, p);
        if (stress.Value is null) return OperationResult<FsmLoadingPreview>.Failed(stress.Diagnostics);
        var preload = fixedPath ? ReferenceStressBuilder.BuildReferenceStress(mesh, Axial(force!.Value), p) : null;
        static bool FiniteResultants(ReferenceStressResult field) => double.IsFinite(field.BackCalculatedAxialForceN) &&
            double.IsFinite(field.BackCalculatedMomentXMxNmm) && double.IsFinite(field.BackCalculatedMomentZMzNmm);
        if (!FiniteResultants(stress.Value) || preload?.Value is { } fixedStress && !FiniteResultants(fixedStress))
            return Invalid("Integrated reference loads exceed the finite numeric range.");
        if (preload is { Value: null }) return OperationResult<FsmLoadingPreview>.Failed(preload.Diagnostics);
        return OperationResult<FsmLoadingPreview>.Succeeded(new(variable, fixedPath ? force : null, stress.Value, preload?.Value));
    }

    private static OperationResult<FsmLoadingPreview> Invalid(string reason) =>
        OperationResult<FsmLoadingPreview>.Failed([Diagnostic.Create("K2.InvalidLoading", DiagnosticSeverity.Error,
            AnalysisStage.ReferenceStress, reason)]);

    public static bool IsNormalized(SectionMesh mesh, LoadingDefinition loading, double? fixedForce)
    {
        if (loading.CentroidalLoading is not { AxisConvention: MomentAxisConvention.CentroidalGeometricAxes } c)
            return false;
        bool mx = c.MomentXMxNmm != 0, mz = c.MomentZMzNmm != 0;
        if (mx && mz || fixedForce.HasValue && (c.AxialForceN != 0 || !(mx || mz))) return false;
        if (!(mx || mz))
            return SectionPropertiesCalculator.ComputeProperties(mesh).Value is { } p &&
                Math.Abs(c.AxialForceN / p.AreaMm2 - 1) <= 1e-12;
        if (c.AxialForceN != 0)
        {
            var combined = c.AxialForceN > 0 ? FsmLoadCase.CompressionBending : FsmLoadCase.TensionBending;
            double moment = mx ? c.MomentXMxNmm : c.MomentZMzNmm;
            return Prepare(mesh, new(combined, FsmLoadingPath.Proportional,
                mx ? CoordinateAxis.SectionHorizontalX : CoordinateAxis.SectionVerticalZ,
                Math.Sign(moment), c.AxialForceN, Math.Abs(moment))).IsSuccess;
        }
        var normalized = Prepare(mesh, new(FsmLoadCase.PureBending, FsmLoadingPath.Proportional,
            mx ? CoordinateAxis.SectionHorizontalX : CoordinateAxis.SectionVerticalZ, 1, null, null));
        if (normalized.Value is not { } preview) return false;
        double expected = mx ? preview.VariableStress.ReferenceMomentXMxNmm : preview.VariableStress.ReferenceMomentZMzNmm;
        return Math.Abs(Math.Abs(mx ? c.MomentXMxNmm : c.MomentZMzNmm) / expected - 1) <= 1e-12;
    }
}
