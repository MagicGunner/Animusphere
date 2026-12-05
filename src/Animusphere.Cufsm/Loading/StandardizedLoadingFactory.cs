using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Section;

namespace Animusphere.Cufsm.Loading;

/// <summary>
/// Bundles a standardized reference loading definition with its same-mesh properties,
/// nodal reference stresses, stress regime classification, and strip end tractions.
/// </summary>
public sealed record StandardizedLoadingCase(
    LoadingDefinition Loading,
    SectionPropertiesResult SectionProperties,
    ReferenceStressResult ReferenceStress,
    StressFieldSummary StressSummary,
    IReadOnlyList<StripEndTraction> StripEndTractions,
    double? AxialToBendingStressRatio = null,
    double? PeakBendingCompressionStressMpa = null,
    double? OverlaidUniformAxialStressMpa = null);

/// <summary>
/// Generates standardized validation loading cases per ADR06 and docs/06-validation.md:
/// pure bending (+Mx = 1 kN*m = 1e6 N*mm), uniform axial compression (1 MPa), and
/// three-tier standardized compression-bending combinations (r = 0.5, 1.0, 2.0 corresponding to 1:2, 1:1, 2:1).
/// </summary>
/// <remarks>
/// Standardized combinations are algorithm verification inputs defined on the same discretized mesh;
/// they do not replace real-project engineering acceptance (E1).
/// </remarks>
public static class StandardizedLoadingFactory
{
    public const double DefaultPureBendingMomentXMxNmm = 1_000_000.0; // +1 kN*m
    public const double DefaultUniformCompressionStressMpa = 1.0;

    public const double StandardRatioOneToTwo = 0.5;
    public const double StandardRatioOneToOne = 1.0;
    public const double StandardRatioTwoToOne = 2.0;

    public static IReadOnlyList<double> StandardCompressionBendingRatios { get; } =
        Array.AsReadOnly(new[] { StandardRatioOneToTwo, StandardRatioOneToOne, StandardRatioTwoToOne });

    /// <summary>
    /// Creates a pure bending reference case about the centroidal geometric x-axis (default +Mx = 1 kN*m = 1e6 N*mm).
    /// </summary>
    public static OperationResult<StandardizedLoadingCase> CreatePureBendingAboutX(
        SectionMesh mesh,
        string loadingId,
        double momentXMxNmm = DefaultPureBendingMomentXMxNmm,
        string? source = null,
        string? description = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        UnitConverter.RequireFinite(momentXMxNmm, nameof(momentXMxNmm));

        var loading = LoadingDefinition.FromCentroidalResultants(
            id: loadingId,
            centroidalLoading: new CentroidalLoadingInput(
                axialForceN: 0.0,
                momentXMxNmm: momentXMxNmm,
                momentZMzNmm: 0.0,
                axisConvention: MomentAxisConvention.CentroidalGeometricAxes),
            source: source ?? "Standardized pure bending about centroidal x-axis (ADR06)",
            description: description ?? $"Pure bending Mx = {momentXMxNmm.ToString("G6", CultureInfo.InvariantCulture)} N*mm on mesh '{mesh.SectionId}'.");

        return BuildStandardizedCase(mesh, loading, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Creates a uniform axial compression reference case (default 1 MPa) with axial force N = sigma * A on the same mesh.
    /// </summary>
    public static OperationResult<StandardizedLoadingCase> CreateUniformAxialCompression(
        SectionMesh mesh,
        string loadingId,
        double uniformCompressiveStressMpa = DefaultUniformCompressionStressMpa,
        string? source = null,
        string? description = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        UnitConverter.RequireFinite(uniformCompressiveStressMpa, nameof(uniformCompressiveStressMpa));

        OperationResult<SectionPropertiesResult> propResult = SectionPropertiesCalculator.ComputeProperties(mesh, cancellationToken);
        if (propResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<StandardizedLoadingCase>.Cancelled(propResult.Diagnostics);
        }

        if (!propResult.IsSuccess || propResult.Value is null)
        {
            return OperationResult<StandardizedLoadingCase>.Failed(propResult.Diagnostics);
        }

        SectionPropertiesResult props = propResult.Value;
        double axialForceN = uniformCompressiveStressMpa * props.AreaMm2;

        var loading = LoadingDefinition.FromCentroidalResultants(
            id: loadingId,
            centroidalLoading: new CentroidalLoadingInput(
                axialForceN: axialForceN,
                momentXMxNmm: 0.0,
                momentZMzNmm: 0.0,
                axisConvention: MomentAxisConvention.CentroidalGeometricAxes),
            source: source ?? "Standardized uniform axial compression (ADR06)",
            description: description ?? $"Uniform axial stress = {uniformCompressiveStressMpa.ToString("G6", CultureInfo.InvariantCulture)} MPa (N = {axialForceN.ToString("G6", CultureInfo.InvariantCulture)} N) on mesh '{mesh.SectionId}'.");

        return BuildStandardizedCase(
            mesh,
            loading,
            precomputedProperties: props,
            overlaidUniformAxialStressMpa: uniformCompressiveStressMpa,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Creates a standardized combined compression-bending reference case per docs/06-validation.md:
    /// computes pure-bending nodal stresses for <c>(Mx, Mz)</c> on <paramref name="mesh"/>, finds peak positive compressive
    /// stress <c>s</c>, and overlays uniform axial compression <c>r * s</c> via <c>N = r * s * A</c>.
    /// </summary>
    public static OperationResult<StandardizedLoadingCase> CreateCombinedCompressionBending(
        SectionMesh mesh,
        string loadingId,
        double axialToBendingStressRatio,
        double referenceMomentXMxNmm = DefaultPureBendingMomentXMxNmm,
        double referenceMomentZMzNmm = 0.0,
        string? source = null,
        string? description = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        UnitConverter.RequireFinite(referenceMomentXMxNmm, nameof(referenceMomentXMxNmm));
        UnitConverter.RequireFinite(referenceMomentZMzNmm, nameof(referenceMomentZMzNmm));

        if (!double.IsFinite(axialToBendingStressRatio) || axialToBendingStressRatio <= 0.0)
        {
            return OperationResult<StandardizedLoadingCase>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.InvalidStressRatio,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Standardized axial-to-bending stress ratio r must be strictly positive and finite (received {axialToBendingStressRatio}).",
                    entityId: loadingId,
                    numericValue: double.IsFinite(axialToBendingStressRatio) ? axialToBendingStressRatio : null,
                    unit: CanonicalUnits.Dimensionless)
            ]);
        }

        OperationResult<SectionPropertiesResult> propResult = SectionPropertiesCalculator.ComputeProperties(mesh, cancellationToken);
        if (propResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<StandardizedLoadingCase>.Cancelled(propResult.Diagnostics);
        }

        if (!propResult.IsSuccess || propResult.Value is null)
        {
            return OperationResult<StandardizedLoadingCase>.Failed(propResult.Diagnostics);
        }

        SectionPropertiesResult props = propResult.Value;

        var bendingOnly = LoadingDefinition.FromCentroidalResultants(
            id: $"{loadingId}__bending_ref",
            centroidalLoading: new CentroidalLoadingInput(
                axialForceN: 0.0,
                momentXMxNmm: referenceMomentXMxNmm,
                momentZMzNmm: referenceMomentZMzNmm,
                axisConvention: MomentAxisConvention.CentroidalGeometricAxes),
            source: "Internal pure-bending reference for standardized compression-bending ratio");

        OperationResult<ReferenceStressResult> bendingStressResult =
            ReferenceStressBuilder.BuildReferenceStress(mesh, bendingOnly, props, cancellationToken);
        if (bendingStressResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<StandardizedLoadingCase>.Cancelled(bendingStressResult.Diagnostics);
        }

        if (!bendingStressResult.IsSuccess || bendingStressResult.Value is null)
        {
            return OperationResult<StandardizedLoadingCase>.Failed(bendingStressResult.Diagnostics);
        }

        StressFieldSummary bendingSummary = ReferenceStressBuilder.SummarizeStressField(bendingStressResult.Value.NodalStresses);
        double peakCompressionS = bendingSummary.MaxStressMpa;
        if (!double.IsFinite(peakCompressionS) || peakCompressionS <= 0.0)
        {
            return OperationResult<StandardizedLoadingCase>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.NonPositivePeakBendingCompression,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Pure bending reference (Mx={referenceMomentXMxNmm}, Mz={referenceMomentZMzNmm}) did not produce a strictly positive compressive nodal stress s (max={peakCompressionS}); cannot form ratio r*s.",
                    entityId: loadingId,
                    numericValue: double.IsFinite(peakCompressionS) ? peakCompressionS : null,
                    unit: CanonicalUnits.Stress)
            ]);
        }

        double uniformAxialStress = axialToBendingStressRatio * peakCompressionS;
        double axialForceN = uniformAxialStress * props.AreaMm2;

        var combinedLoading = LoadingDefinition.FromCentroidalResultants(
            id: loadingId,
            centroidalLoading: new CentroidalLoadingInput(
                axialForceN: axialForceN,
                momentXMxNmm: referenceMomentXMxNmm,
                momentZMzNmm: referenceMomentZMzNmm,
                axisConvention: MomentAxisConvention.CentroidalGeometricAxes),
            source: source ?? $"Standardized combined compression-bending (r = {axialToBendingStressRatio.ToString("G6", CultureInfo.InvariantCulture)}; docs/06-validation.md)",
            description: description ?? $"Combined compression-bending on '{mesh.SectionId}': r={axialToBendingStressRatio.ToString("G6", CultureInfo.InvariantCulture)}, s={peakCompressionS.ToString("G6", CultureInfo.InvariantCulture)} MPa, sigma_a={uniformAxialStress.ToString("G6", CultureInfo.InvariantCulture)} MPa, N={axialForceN.ToString("G6", CultureInfo.InvariantCulture)} N.");

        return BuildStandardizedCase(
            mesh,
            combinedLoading,
            precomputedProperties: props,
            axialToBendingStressRatio: axialToBendingStressRatio,
            peakBendingCompressionStressMpa: peakCompressionS,
            overlaidUniformAxialStressMpa: uniformAxialStress,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Generates all three standardized compression-bending tiers (r = 0.5 [1:2], r = 1.0 [1:1], r = 2.0 [2:1]) on <paramref name="mesh"/>.
    /// </summary>
    public static OperationResult<IReadOnlyList<StandardizedLoadingCase>> CreateStandardThreeTierCombinedSuite(
        SectionMesh mesh,
        string loadingIdPrefix,
        double referenceMomentXMxNmm = DefaultPureBendingMomentXMxNmm,
        double referenceMomentZMzNmm = 0.0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (string.IsNullOrWhiteSpace(loadingIdPrefix))
        {
            throw new ArgumentException("Loading ID prefix must be non-empty.", nameof(loadingIdPrefix));
        }

        (double Ratio, string Tag)[] tiers =
        [
            (StandardRatioOneToTwo, "r0p5_1to2"),
            (StandardRatioOneToOne, "r1p0_1to1"),
            (StandardRatioTwoToOne, "r2p0_2to1")
        ];

        var cases = new List<StandardizedLoadingCase>(tiers.Length);
        var diagnostics = new List<Diagnostic>();

        foreach ((double ratio, string tag) in tiers)
        {
            OperationResult<StandardizedLoadingCase> tierResult = CreateCombinedCompressionBending(
                mesh: mesh,
                loadingId: $"{loadingIdPrefix}_{tag}",
                axialToBendingStressRatio: ratio,
                referenceMomentXMxNmm: referenceMomentXMxNmm,
                referenceMomentZMzNmm: referenceMomentZMzNmm,
                cancellationToken: cancellationToken);

            if (tierResult.Status == ExecutionStatus.Cancelled)
            {
                return OperationResult<IReadOnlyList<StandardizedLoadingCase>>.Cancelled(tierResult.Diagnostics);
            }

            if (!tierResult.IsSuccess || tierResult.Value is null)
            {
                return OperationResult<IReadOnlyList<StandardizedLoadingCase>>.Failed(tierResult.Diagnostics);
            }

            cases.Add(tierResult.Value);
            diagnostics.AddRange(tierResult.Diagnostics);
        }

        return OperationResult<IReadOnlyList<StandardizedLoadingCase>>.Succeeded(
            Array.AsReadOnly(cases.ToArray()),
            Array.AsReadOnly(diagnostics.ToArray()));
    }

    private static OperationResult<StandardizedLoadingCase> BuildStandardizedCase(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult? precomputedProperties = null,
        double? axialToBendingStressRatio = null,
        double? peakBendingCompressionStressMpa = null,
        double? overlaidUniformAxialStressMpa = null,
        CancellationToken cancellationToken = default)
    {
        SectionPropertiesResult props;
        if (precomputedProperties is null)
        {
            OperationResult<SectionPropertiesResult> propResult = SectionPropertiesCalculator.ComputeProperties(mesh, cancellationToken);
            if (propResult.Status == ExecutionStatus.Cancelled)
            {
                return OperationResult<StandardizedLoadingCase>.Cancelled(propResult.Diagnostics);
            }

            if (!propResult.IsSuccess || propResult.Value is null)
            {
                return OperationResult<StandardizedLoadingCase>.Failed(propResult.Diagnostics);
            }

            props = propResult.Value;
        }
        else
        {
            props = precomputedProperties;
        }

        OperationResult<ReferenceStressResult> stressResult =
            ReferenceStressBuilder.BuildReferenceStress(mesh, loading, props, cancellationToken);
        if (stressResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<StandardizedLoadingCase>.Cancelled(stressResult.Diagnostics);
        }

        if (!stressResult.IsSuccess || stressResult.Value is null)
        {
            return OperationResult<StandardizedLoadingCase>.Failed(stressResult.Diagnostics);
        }

        StressFieldSummary summary = ReferenceStressBuilder.SummarizeStressField(stressResult.Value.NodalStresses);
        IReadOnlyList<StripEndTraction> tractions = ReferenceStressBuilder.ComputeStripEndTractions(mesh, stressResult.Value.NodalStresses);

        var standardizedCase = new StandardizedLoadingCase(
            Loading: loading,
            SectionProperties: props,
            ReferenceStress: stressResult.Value,
            StressSummary: summary,
            StripEndTractions: tractions,
            AxialToBendingStressRatio: axialToBendingStressRatio,
            PeakBendingCompressionStressMpa: peakBendingCompressionStressMpa,
            OverlaidUniformAxialStressMpa: overlaidUniformAxialStressMpa);

        return OperationResult<StandardizedLoadingCase>.Succeeded(standardizedCase, stressResult.Diagnostics);
    }
}
