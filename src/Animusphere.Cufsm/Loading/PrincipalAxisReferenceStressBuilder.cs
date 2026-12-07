using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Section;

namespace Animusphere.Cufsm.Loading;

/// <summary>
/// Independent midline-integrated resultant back-calculation in both centroidal geometric axes (N, Mx, Mz)
/// and centroidal principal axes (M11, M22). All five integrals are evaluated directly from nodal stresses
/// without deriving one frame's back-calculated moments from reference moments or by rotating the other frame.
/// </summary>
internal sealed record DualAxisResultantBackCalculation(
    double AxialForceN,
    double MomentXMxNmm,
    double MomentZMzNmm,
    double MomentM11Nmm,
    double MomentM22Nmm);

/// <summary>
/// Controlled internal A-01-R trial entry point for principal-axis and dual-frame reference stress
/// generation and independent midline back-calculation.
/// </summary>
/// <remarks>
/// Public A-01 locks in <see cref="ReferenceStressBuilder"/> and <see cref="AnalysisInput"/> remain intact
/// pending independent review and engineering sign-off.
/// Units: coordinates mm, area mm^2, inertia mm^4, angle rad, force N, moment N*mm, stress MPa (compression positive).
/// Formulas (A-01 / B2):
/// <list type="bullet">
///   <item><description><c>N = integral(sigma dA)</c>, <c>Mx = integral(sigma * (z - zc) dA)</c>, <c>Mz = -integral(sigma * (x - xc) dA)</c></description></item>
///   <item><description><c>M11 = integral(sigma * z2 dA)</c>, <c>M22 = -integral(sigma * x1 dA)</c></description></item>
///   <item><description><c>sigma(x1, z2) = N / A + M11 * z2 / I1 - M22 * x1 / I2</c> (+M11 compresses +z2; +M22 tensions +x1)</description></item>
/// </list>
/// </remarks>
internal static class PrincipalAxisReferenceStressBuilder
{
    /// <summary>
    /// Computes controlled dual-axis nodal reference stresses and independent dual-frame back-calculation
    /// using properties computed on the exact same <paramref name="mesh"/> inside this call.
    /// </summary>
    public static OperationResult<PrincipalAxisResultants> BuildExperimentalDualAxisStress(
        SectionMesh mesh,
        LoadingDefinition loading,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(loading);

        if (cancellationToken.IsCancellationRequested)
        {
            return CreateCancelled(loading.Id);
        }

        OperationResult<PrincipalAxisResultants>? inputError = ValidateLoadingDefinition(loading);
        if (inputError is not null)
        {
            return inputError;
        }

        OperationResult<SectionPropertiesResult> propResult = SectionPropertiesCalculator.ComputeProperties(mesh, cancellationToken);
        if (propResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<PrincipalAxisResultants>.Cancelled(propResult.Diagnostics);
        }

        if (!propResult.IsSuccess || propResult.Value is null)
        {
            return OperationResult<PrincipalAxisResultants>.Failed(propResult.Diagnostics);
        }

        return BuildCore(mesh, loading, propResult.Value, precomputedProperties: null, cancellationToken);
    }

    /// <summary>
    /// Computes controlled dual-axis nodal reference stresses and independent dual-frame back-calculation
    /// using <paramref name="precomputedProperties"/> after verifying non-empty matching mesh content hashes,
    /// positive non-degenerate inertias, unique principal axis, and full consistency with the same-mesh inertia tensor.
    /// </summary>
    public static OperationResult<PrincipalAxisResultants> BuildExperimentalDualAxisStress(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult precomputedProperties,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(loading);
        ArgumentNullException.ThrowIfNull(precomputedProperties);

        if (cancellationToken.IsCancellationRequested)
        {
            return CreateCancelled(loading.Id);
        }

        OperationResult<PrincipalAxisResultants>? inputError = ValidateLoadingDefinition(loading);
        if (inputError is not null)
        {
            return inputError;
        }

        // Strict provenance check: two null/empty content hashes never prove same-mesh origin.
        if (!string.Equals(precomputedProperties.SectionId, mesh.SectionId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(mesh.ContentHash) ||
            string.IsNullOrWhiteSpace(precomputedProperties.MeshContentHash) ||
            !string.Equals(precomputedProperties.MeshContentHash, mesh.ContentHash, StringComparison.Ordinal))
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.MeshPropertiesMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Precomputed SectionPropertiesResult ('{precomputedProperties.SectionId}') requires a matching SectionId and non-empty matching MeshContentHash for SectionMesh ('{mesh.SectionId}'). Two empty hashes do not establish provenance; use the same-call overload without precomputed properties for unhashed meshes.",
                    entityId: loading.Id)
            ]);
        }

        // Reject invalid or non-positive/degenerate precomputed properties immediately.
        OperationResult<PrincipalAxisResultants>? preAreaError = ValidateAreaAndCentroid(precomputedProperties, loading.Id);
        if (preAreaError is not null)
        {
            return preAreaError;
        }

        OperationResult<PrincipalAxisResultants>? preInertiaError = ValidateInertiaTensorNonDegenerate(precomputedProperties, loading.Id);
        if (preInertiaError is not null)
        {
            return preInertiaError;
        }

        // Independently recompute same-mesh tensor to guarantee precomputed properties were not forged or stale.
        OperationResult<SectionPropertiesResult> freshResult = SectionPropertiesCalculator.ComputeProperties(mesh, cancellationToken);
        if (freshResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<PrincipalAxisResultants>.Cancelled(freshResult.Diagnostics);
        }

        if (!freshResult.IsSuccess || freshResult.Value is null)
        {
            return OperationResult<PrincipalAxisResultants>.Failed(freshResult.Diagnostics);
        }

        return BuildCore(mesh, loading, freshResult.Value, precomputedProperties, cancellationToken);
    }

    /// <summary>
    /// Independently integrates linear nodal stresses over midline strips to back-calculate
    /// <c>(N, Mx, Mz)</c> and <c>(M11, M22)</c> directly in their respective frames.
    /// </summary>
    public static DualAxisResultantBackCalculation BackCalculateDualAxisResultants(
        SectionMesh mesh,
        IReadOnlyList<NodalStressEntry> nodalStresses,
        double centroidXMm,
        double centroidZMm,
        AngleRad principalAxisAngle)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(nodalStresses);
        UnitConverter.RequireFinite(centroidXMm, nameof(centroidXMm));
        UnitConverter.RequireFinite(centroidZMm, nameof(centroidZMm));
        UnitConverter.RequireFinite(principalAxisAngle.Value, nameof(principalAxisAngle));

        double[] alignedStresses = AlignAndValidateNodalStresses(mesh, nodalStresses);
        return IntegrateDualAxisMidlineResultants(mesh, alignedStresses, centroidXMm, centroidZMm, principalAxisAngle);
    }

    private static OperationResult<PrincipalAxisResultants> BuildCore(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult freshProperties,
        SectionPropertiesResult? precomputedProperties,
        CancellationToken cancellationToken)
    {
        OperationResult<PrincipalAxisResultants>? areaError = ValidateAreaAndCentroid(freshProperties, loading.Id);
        if (areaError is not null)
        {
            return areaError;
        }

        OperationResult<PrincipalAxisResultants>? inertiaError = ValidateInertiaTensorNonDegenerate(freshProperties, loading.Id);
        if (inertiaError is not null)
        {
            return inertiaError;
        }

        if (!freshProperties.TryGetPrincipalAxisAngle(out AngleRad angle))
        {
            string detail = string.IsNullOrWhiteSpace(freshProperties.PrincipalAxisAngleRad.UnavailableReason)
                ? $"Principal moments of inertia are not uniquely separated (I1={freshProperties.PrincipalI1Mm4.ToString("G6", CultureInfo.InvariantCulture)}, I2={freshProperties.PrincipalI2Mm4.ToString("G6", CultureInfo.InvariantCulture)})."
                : freshProperties.PrincipalAxisAngleRad.UnavailableReason!;

            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.PrincipalAxisNonUnique,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Principal-axis loading/resultants rejected for '{loading.Id}' because section '{mesh.SectionId}' does not have a unique principal axis ({detail}). Use MomentAxisConvention.CentroidalGeometricAxes (Mx, Mz) via ReferenceStressBuilder.BuildReferenceStress instead; principal-axis requests are never auto-retried as geometric axes.",
                    entityId: loading.Id)
            ]);
        }

        OperationResult<PrincipalAxisResultants>? diagError = VerifyPrincipalTensorDiagonalization(freshProperties, angle, loading.Id);
        if (diagError is not null)
        {
            return diagError;
        }

        if (precomputedProperties is not null)
        {
            OperationResult<PrincipalAxisResultants>? consistencyError = VerifyPrecomputedMatchesSameMesh(
                precomputedProperties,
                freshProperties,
                angle,
                loading.Id);
            if (consistencyError is not null)
            {
                return consistencyError;
            }
        }

        SectionPropertiesResult effectiveProps = precomputedProperties ?? freshProperties;
        CentroidalLoadingInput input = loading.CentroidalLoading!;

        double area = effectiveProps.AreaMm2;
        double xc = effectiveProps.CentroidXMm;
        double zc = effectiveProps.CentroidZMm;
        double ixx = effectiveProps.IxxMm4;
        double izz = effectiveProps.IzzMm4;
        double ixz = effectiveProps.IxzMm4;
        double i1 = effectiveProps.PrincipalI1Mm4;
        double i2 = effectiveProps.PrincipalI2Mm4;

        double n = input.AxialForceN;
        double mxRef;
        double mzRef;
        double m11Ref;
        double m22Ref;

        int nodeCount = mesh.Nodes.Count;
        var nodalEntries = new NodalStressEntry[nodeCount];
        var alignedStresses = new double[nodeCount];

        double axialStress = n / area;

        if (input.AxisConvention == MomentAxisConvention.PrincipalAxes)
        {
            m11Ref = input.MomentXMxNmm;
            m22Ref = input.MomentZMzNmm;
            (mxRef, mzRef) = MomentAxisTransformer.PrincipalToGeometricMoments(m11Ref, m22Ref, angle);

            for (int k = 0; k < nodeCount; k++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return CreateCancelled(loading.Id);
                }

                SectionNode node = mesh.Nodes[k];
                double rx = node.XMm - xc;
                double rz = node.ZMm - zc;
                (double x1, double z2) = MomentAxisTransformer.CentroidalToPrincipalCoordinates(rx, rz, angle);

                // Canonical A-01 principal-axis stress: +M11 compresses +z2, +M22 tensions +x1.
                double sigma = axialStress + ((m11Ref * z2) / i1) - ((m22Ref * x1) / i2);
                if (!double.IsFinite(sigma))
                {
                    return OperationResult<PrincipalAxisResultants>.Failed([
                        Diagnostic.Create(
                            LoadingDiagnosticCodes.DegenerateBendingInertia,
                            DiagnosticSeverity.Error,
                            AnalysisStage.ReferenceStress,
                            $"Non-finite principal-axis nodal stress encountered at node '{node.Id}'.",
                            entityId: loading.Id)
                    ]);
                }

                sigma = NormalizeZero(sigma);
                alignedStresses[k] = sigma;
                nodalEntries[k] = new NodalStressEntry(node.Id, sigma);
            }
        }
        else
        {
            mxRef = input.MomentXMxNmm;
            mzRef = input.MomentZMzNmm;
            (m11Ref, m22Ref) = MomentAxisTransformer.GeometricToPrincipalMoments(mxRef, mzRef, angle);

            double det = (ixx * izz) - (ixz * ixz);
            bool hasBending = mxRef != 0.0 || mzRef != 0.0;
            double coeffX = hasBending ? -((mzRef * ixx) + (mxRef * ixz)) / det : 0.0;
            double coeffZ = hasBending ? ((mzRef * ixz) + (mxRef * izz)) / det : 0.0;

            for (int k = 0; k < nodeCount; k++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return CreateCancelled(loading.Id);
                }

                SectionNode node = mesh.Nodes[k];
                double rx = node.XMm - xc;
                double rz = node.ZMm - zc;
                double sigma = axialStress + (coeffX * rx) + (coeffZ * rz);
                if (!double.IsFinite(sigma))
                {
                    return OperationResult<PrincipalAxisResultants>.Failed([
                        Diagnostic.Create(
                            LoadingDiagnosticCodes.DegenerateBendingInertia,
                            DiagnosticSeverity.Error,
                            AnalysisStage.ReferenceStress,
                            $"Non-finite geometric-axis nodal stress encountered at node '{node.Id}'.",
                            entityId: loading.Id)
                    ]);
                }

                sigma = NormalizeZero(sigma);
                alignedStresses[k] = sigma;
                nodalEntries[k] = new NodalStressEntry(node.Id, sigma);
            }
        }

        DualAxisResultantBackCalculation backCalc = IntegrateDualAxisMidlineResultants(
            mesh,
            alignedStresses,
            xc,
            zc,
            angle);

        var diagnostics = new List<Diagnostic>();
        AppendRegimeDiagnostics(loading.Id, nodalEntries, diagnostics);

        double normN = NormalizeZero(n);
        double normMx = NormalizeZero(mxRef);
        double normMz = NormalizeZero(mzRef);
        double normM11 = NormalizeZero(m11Ref);
        double normM22 = NormalizeZero(m22Ref);

        var geometricResult = new ReferenceStressResult(
            LoadingId: loading.Id,
            MeshContentHash: mesh.ContentHash,
            NodalStresses: Array.AsReadOnly(nodalEntries),
            ReferenceAxialForceN: normN,
            ReferenceMomentXMxNmm: normMx,
            ReferenceMomentZMzNmm: normMz,
            BackCalculatedAxialForceN: backCalc.AxialForceN,
            BackCalculatedMomentXMxNmm: backCalc.MomentXMxNmm,
            BackCalculatedMomentZMzNmm: backCalc.MomentZMzNmm,
            AxialForceIntegrationResidualN: NormalizeZero(backCalc.AxialForceN - normN),
            MomentXIntegrationResidualNmm: NormalizeZero(backCalc.MomentXMxNmm - normMx),
            MomentZIntegrationResidualNmm: NormalizeZero(backCalc.MomentZMzNmm - normMz),
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));

        var dualResult = new PrincipalAxisResultants(
            geometric: geometricResult,
            section: effectiveProps,
            inputAxes: input.AxisConvention,
            referenceMomentM11Nmm: normM11,
            referenceMomentM22Nmm: normM22,
            backCalculatedMomentM11Nmm: backCalc.MomentM11Nmm,
            backCalculatedMomentM22Nmm: backCalc.MomentM22Nmm);

        return OperationResult<PrincipalAxisResultants>.Succeeded(dualResult, geometricResult.Diagnostics);
    }

    private static OperationResult<PrincipalAxisResultants>? ValidateLoadingDefinition(LoadingDefinition loading)
    {
        if (loading.InputKind != LoadingInputKind.CentroidalResultants)
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.UnsupportedInputKind,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Experimental dual-axis reference stress builder only accepts LoadingInputKind.CentroidalResultants (received '{loading.InputKind}').",
                    entityId: loading.Id)
            ]);
        }

        if (loading.CentroidalLoading is null)
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.MissingCentroidalInput,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"LoadingDefinition '{loading.Id}' specifies CentroidalResultants without CentroidalLoading.",
                    entityId: loading.Id)
            ]);
        }

        if (!Enum.IsDefined(loading.CentroidalLoading.AxisConvention))
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.UnsupportedInputKind,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"LoadingDefinition '{loading.Id}' specifies an undefined MomentAxisConvention '{loading.CentroidalLoading.AxisConvention}'.",
                    entityId: loading.Id)
            ]);
        }

        return null;
    }

    private static OperationResult<PrincipalAxisResultants>? ValidateAreaAndCentroid(
        SectionPropertiesResult properties,
        string loadingId)
    {
        if (!double.IsFinite(properties.AreaMm2) || properties.AreaMm2 <= 0.0 ||
            !double.IsFinite(properties.CentroidXMm) || !double.IsFinite(properties.CentroidZMm))
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.InvalidSectionProperties,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Section '{properties.SectionId}' has non-finite or non-positive area/centroid (Area={properties.AreaMm2.ToString("G6", CultureInfo.InvariantCulture)} mm^2).",
                    entityId: loadingId)
            ]);
        }

        return null;
    }

    private static OperationResult<PrincipalAxisResultants>? ValidateInertiaTensorNonDegenerate(
        SectionPropertiesResult properties,
        string loadingId)
    {
        double ixx = properties.IxxMm4;
        double izz = properties.IzzMm4;
        double ixz = properties.IxzMm4;
        double i1 = properties.PrincipalI1Mm4;
        double i2 = properties.PrincipalI2Mm4;

        if (!double.IsFinite(ixx) || !double.IsFinite(izz) || !double.IsFinite(ixz) ||
            !double.IsFinite(i1) || !double.IsFinite(i2) ||
            ixx <= 0.0 || izz <= 0.0 || i1 <= 0.0 || i2 <= 0.0 || i1 < i2)
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.DegenerateBendingInertia,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Section '{properties.SectionId}' has non-finite, non-positive, or misordered bending inertias (Ixx={ixx.ToString("G6", CultureInfo.InvariantCulture)}, Izz={izz.ToString("G6", CultureInfo.InvariantCulture)}, Ixz={ixz.ToString("G6", CultureInfo.InvariantCulture)}, I1={i1.ToString("G6", CultureInfo.InvariantCulture)}, I2={i2.ToString("G6", CultureInfo.InvariantCulture)}).",
                    entityId: loadingId)
            ]);
        }

        double det = (ixx * izz) - (ixz * ixz);
        double detPrincipal = i1 * i2;
        double detScale = Math.Max(i1 * i1, 1e-30);
        double threshold = LoadingDiagnosticCodes.DegenerateInertiaRelativeTolerance * detScale;

        if (!double.IsFinite(det) || det <= threshold || !double.IsFinite(detPrincipal) || detPrincipal <= threshold)
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.DegenerateBendingInertia,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Section '{properties.SectionId}' has degenerate bending inertia tensor (Ixx*Izz - Ixz^2 = {det.ToString("E3", CultureInfo.InvariantCulture)} <= {threshold.ToString("E3", CultureInfo.InvariantCulture)}); principal-axis stress calculation is rejected.",
                    entityId: loadingId,
                    numericValue: double.IsFinite(det) ? det : null,
                    unit: "mm^8")
            ]);
        }

        return null;
    }

    private static OperationResult<PrincipalAxisResultants>? VerifyPrincipalTensorDiagonalization(
        SectionPropertiesResult properties,
        AngleRad angle,
        string loadingId)
    {
        (double s, double c) = Math.SinCos(angle.Value);
        double cos2 = (c * c) - (s * s);
        double sin2 = 2.0 * s * c;

        double iAvg = 0.5 * (properties.IxxMm4 + properties.IzzMm4);
        double halfDiff = 0.5 * (properties.IxxMm4 - properties.IzzMm4);

        double i1FromTensor = iAvg + (halfDiff * cos2) - (properties.IxzMm4 * sin2);
        double i2FromTensor = iAvg - (halfDiff * cos2) + (properties.IxzMm4 * sin2);
        double i12FromTensor = (halfDiff * sin2) + (properties.IxzMm4 * cos2);

        double scale = Math.Max(properties.PrincipalI1Mm4, 1.0);
        double tol = LoadingDiagnosticCodes.PropertyTensorConsistencyRelativeTolerance * scale;

        if (Math.Abs(i1FromTensor - properties.PrincipalI1Mm4) > tol ||
            Math.Abs(i2FromTensor - properties.PrincipalI2Mm4) > tol ||
            Math.Abs(i12FromTensor) > tol)
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.InvalidSectionProperties,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Principal angle {angle.Value.ToString("G12", CultureInfo.InvariantCulture)} rad does not diagonalize the section inertia tensor (|I12|={Math.Abs(i12FromTensor).ToString("E3", CultureInfo.InvariantCulture)} mm^4).",
                    entityId: loadingId)
            ]);
        }

        return null;
    }

    private static OperationResult<PrincipalAxisResultants>? VerifyPrecomputedMatchesSameMesh(
        SectionPropertiesResult precomputed,
        SectionPropertiesResult fresh,
        AngleRad freshAngle,
        string loadingId)
    {
        const double relTol = LoadingDiagnosticCodes.PropertyTensorConsistencyRelativeTolerance;

        double areaScale = Math.Max(fresh.AreaMm2, 1.0);
        double lengthScale = Math.Max(
            Math.Sqrt(fresh.AreaMm2),
            Math.Max(Math.Abs(fresh.CentroidXMm), Math.Max(Math.Abs(fresh.CentroidZMm), 1.0)));
        double inertiaScale = Math.Max(fresh.PrincipalI1Mm4, 1.0);

        bool metricsMatch =
            Math.Abs(precomputed.AreaMm2 - fresh.AreaMm2) <= relTol * areaScale &&
            Math.Abs(precomputed.CentroidXMm - fresh.CentroidXMm) <= relTol * lengthScale &&
            Math.Abs(precomputed.CentroidZMm - fresh.CentroidZMm) <= relTol * lengthScale &&
            Math.Abs(precomputed.IxxMm4 - fresh.IxxMm4) <= relTol * inertiaScale &&
            Math.Abs(precomputed.IzzMm4 - fresh.IzzMm4) <= relTol * inertiaScale &&
            Math.Abs(precomputed.IxzMm4 - fresh.IxzMm4) <= relTol * inertiaScale &&
            Math.Abs(precomputed.PrincipalI1Mm4 - fresh.PrincipalI1Mm4) <= relTol * inertiaScale &&
            Math.Abs(precomputed.PrincipalI2Mm4 - fresh.PrincipalI2Mm4) <= relTol * inertiaScale;

        bool angleMatches =
            precomputed.TryGetPrincipalAxisAngle(out AngleRad preAngle) &&
            Math.Abs(preAngle.Value - freshAngle.Value) <= relTol;

        if (!metricsMatch || !angleMatches)
        {
            return OperationResult<PrincipalAxisResultants>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.MeshPropertiesMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Precomputed SectionPropertiesResult ('{precomputed.SectionId}') does not match the area, centroid, inertia tensor, or principal axis angle computed on target SectionMesh.",
                    entityId: loadingId)
            ]);
        }

        return null;
    }

    private static double[] AlignAndValidateNodalStresses(
        SectionMesh mesh,
        IReadOnlyList<NodalStressEntry> nodalStresses)
    {
        var stressById = new Dictionary<int, double>(nodalStresses.Count);
        foreach (NodalStressEntry entry in nodalStresses)
        {
            if (!mesh.ExternalNodeIdToIndex.ContainsKey(entry.NodeId))
            {
                throw new ArgumentException(
                    $"Nodal stress entry references unknown node ID '{entry.NodeId}' not present in mesh '{mesh.SectionId}'.",
                    nameof(nodalStresses));
            }

            if (!stressById.TryAdd(entry.NodeId, entry.LongitudinalStressMpa))
            {
                throw new ArgumentException(
                    $"Duplicate nodal stress entry for node ID '{entry.NodeId}'.",
                    nameof(nodalStresses));
            }
        }

        if (stressById.Count != mesh.Nodes.Count)
        {
            throw new ArgumentException(
                $"Nodal stress entries ({stressById.Count}) must cover all {mesh.Nodes.Count} nodes in mesh '{mesh.SectionId}'.",
                nameof(nodalStresses));
        }

        var aligned = new double[mesh.Nodes.Count];
        for (int k = 0; k < mesh.Nodes.Count; k++)
        {
            aligned[k] = stressById[mesh.Nodes[k].Id];
        }

        return aligned;
    }

    /// <summary>
    /// Exact analytical integration of linear nodal stresses over thin-walled midline strips in both frames:
    /// <c>N = int(sigma dA)</c>, <c>Mx = int(sigma * rz dA)</c>, <c>Mz = -int(sigma * rx dA)</c>,
    /// <c>M11 = int(sigma * z2 dA)</c>, <c>M22 = -int(sigma * x1 dA)</c>.
    /// </summary>
    private static DualAxisResultantBackCalculation IntegrateDualAxisMidlineResultants(
        SectionMesh mesh,
        double[] alignedStresses,
        double centroidXMm,
        double centroidZMm,
        AngleRad principalAxisAngle)
    {
        (double s, double c) = Math.SinCos(principalAxisAngle.Value);

        double axialN = 0.0;
        double momentMx = 0.0;
        double momentMz = 0.0;
        double momentM11 = 0.0;
        double momentM22 = 0.0;

        for (int i = 0; i < mesh.Strips.Count; i++)
        {
            SectionStrip strip = mesh.Strips[i];
            int u = mesh.ExternalNodeIdToIndex[strip.StartNodeId];
            int v = mesh.ExternalNodeIdToIndex[strip.EndNodeId];

            SectionNode sn = mesh.Nodes[u];
            SectionNode fn = mesh.Nodes[v];
            double len = double.Hypot(fn.XMm - sn.XMm, fn.ZMm - sn.ZMm);
            double ai = len * strip.ThicknessMm;

            double s1 = alignedStresses[u];
            double s2 = alignedStresses[v];

            double rx1 = sn.XMm - centroidXMm;
            double rz1 = sn.ZMm - centroidZMm;
            double rx2 = fn.XMm - centroidXMm;
            double rz2 = fn.ZMm - centroidZMm;

            double x1a = (c * rx1) + (s * rz1);
            double z2a = (-s * rx1) + (c * rz1);
            double x1b = (c * rx2) + (s * rz2);
            double z2b = (-s * rx2) + (c * rz2);

            axialN += 0.5 * (s1 + s2) * ai;
            momentMx += ((((s1 * rz1) + (s2 * rz2)) / 3.0) + (((s1 * rz2) + (s2 * rz1)) / 6.0)) * ai;
            momentMz -= ((((s1 * rx1) + (s2 * rx2)) / 3.0) + (((s1 * rx2) + (s2 * rx1)) / 6.0)) * ai;
            momentM11 += ((((s1 * z2a) + (s2 * z2b)) / 3.0) + (((s1 * z2b) + (s2 * z2a)) / 6.0)) * ai;
            momentM22 -= ((((s1 * x1a) + (s2 * x1b)) / 3.0) + (((s1 * x1b) + (s2 * x1a)) / 6.0)) * ai;
        }

        return new DualAxisResultantBackCalculation(
            AxialForceN: NormalizeZero(axialN),
            MomentXMxNmm: NormalizeZero(momentMx),
            MomentZMzNmm: NormalizeZero(momentMz),
            MomentM11Nmm: NormalizeZero(momentM11),
            MomentM22Nmm: NormalizeZero(momentM22));
    }

    private static void AppendRegimeDiagnostics(
        string loadingId,
        IReadOnlyList<NodalStressEntry> nodalEntries,
        List<Diagnostic> diagnostics)
    {
        StressFieldSummary summary = ReferenceStressBuilder.SummarizeStressField(nodalEntries);
        if (summary.Regime == StressRegime.ZeroStress)
        {
            diagnostics.Add(Diagnostic.Create(
                LoadingDiagnosticCodes.ZeroReferenceStress,
                DiagnosticSeverity.Warning,
                AnalysisStage.ReferenceStress,
                $"Loading '{loadingId}' produces identically zero reference longitudinal stress on all nodes; elastic buckling geometric stiffness matrix Kg will be identically zero.",
                entityId: loadingId,
                numericValue: 0.0,
                unit: CanonicalUnits.Stress));
        }
        else if (summary.Regime == StressRegime.FullTension)
        {
            diagnostics.Add(Diagnostic.Create(
                LoadingDiagnosticCodes.AllTensionStress,
                DiagnosticSeverity.Info,
                AnalysisStage.ReferenceStress,
                $"Loading '{loadingId}' places the entire cross-section in tension (max stress = {summary.MaxStressMpa.ToString("G6", CultureInfo.InvariantCulture)} MPa <= 0); no positive compressive buckling root is expected.",
                entityId: loadingId,
                numericValue: summary.MaxStressMpa,
                unit: CanonicalUnits.Stress));
        }
    }

    private static OperationResult<PrincipalAxisResultants> CreateCancelled(string loadingId)
        => OperationResult<PrincipalAxisResultants>.Cancelled([
            Diagnostic.Create(
                LoadingDiagnosticCodes.Cancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.ReferenceStress,
                "Experimental dual-axis reference stress calculation was cancelled.",
                entityId: loadingId)
        ]);

    private static double NormalizeZero(double value) => value == 0.0 ? 0.0 : value;
}
