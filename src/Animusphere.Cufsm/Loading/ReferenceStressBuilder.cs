using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Section;

namespace Animusphere.Cufsm.Loading;

/// <summary>
/// Converts reference centroidal loads (N, Mx, Mz) or explicit nodal longitudinal stresses into
/// a validated <see cref="ReferenceStressResult"/> with exact same-mesh midline resultant back-calculation.
/// </summary>
/// <remarks>
/// Follows <see cref="CoordinateSystemConvention.CanonicalCufsm"/>:
/// compression is positive; for symmetric sections (<c>Ixz = 0</c>), positive <c>Mx</c> (MATLAB <c>Mxx</c>)
/// compresses <c>+z</c> and positive <c>Mz</c> (MATLAB <c>Mzz</c>) tensions <c>+x</c>.
/// For unsymmetric sections, product of inertia <c>Ixz</c> is retained (unrestrained bending, upstream <c>unsymm = 1</c>)
/// so midline resultant integration closes identically to the applied <c>(N, Mx, Mz)</c>.
/// Principal-axis bending (<see cref="MomentAxisConvention.PrincipalAxes"/>, M11/M22) remains strictly locked
/// pending A-01 engineering approval.
/// </remarks>
public static class ReferenceStressBuilder
{
    /// <summary>
    /// Computes nodal reference stresses and exact midline resultant back-calculation using properties computed on <paramref name="mesh"/>.
    /// </summary>
    public static OperationResult<ReferenceStressResult> BuildReferenceStress(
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

        // Enforce A-01 lock before performing any property computation.
        if (loading.InputKind == LoadingInputKind.CentroidalResultants &&
            loading.CentroidalLoading is { AxisConvention: not MomentAxisConvention.CentroidalGeometricAxes } lockedInput)
        {
            return CreatePrincipalAxisLockedFailure(loading.Id, lockedInput.AxisConvention);
        }

        OperationResult<SectionPropertiesResult> propResult = SectionPropertiesCalculator.ComputeProperties(mesh, cancellationToken);
        if (propResult.Status == ExecutionStatus.Cancelled)
        {
            return OperationResult<ReferenceStressResult>.Cancelled(propResult.Diagnostics);
        }

        if (!propResult.IsSuccess || propResult.Value is null)
        {
            return OperationResult<ReferenceStressResult>.Failed(propResult.Diagnostics);
        }

        return BuildReferenceStressCore(mesh, loading, propResult.Value, cancellationToken);
    }

    /// <summary>
    /// Computes nodal reference stresses and exact midline resultant back-calculation using precomputed same-mesh properties.
    /// </summary>
    public static OperationResult<ReferenceStressResult> BuildReferenceStress(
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

        if (loading.InputKind == LoadingInputKind.CentroidalResultants &&
            loading.CentroidalLoading is { AxisConvention: not MomentAxisConvention.CentroidalGeometricAxes } lockedInput)
        {
            return CreatePrincipalAxisLockedFailure(loading.Id, lockedInput.AxisConvention);
        }

        if (!string.Equals(precomputedProperties.SectionId, mesh.SectionId, StringComparison.Ordinal) ||
            (mesh.ContentHash is not null &&
             precomputedProperties.MeshContentHash is not null &&
             !string.Equals(precomputedProperties.MeshContentHash, mesh.ContentHash, StringComparison.Ordinal)))
        {
            return OperationResult<ReferenceStressResult>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.MeshPropertiesMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Precomputed SectionPropertiesResult ('{precomputedProperties.SectionId}') does not match target SectionMesh ('{mesh.SectionId}') or its ContentHash.",
                    entityId: loading.Id)
            ]);
        }

        // A section ID may survive remeshing. Without both fingerprints, recompute.
        if (string.IsNullOrWhiteSpace(mesh.ContentHash) || string.IsNullOrWhiteSpace(precomputedProperties.MeshContentHash))
            return BuildReferenceStress(mesh, loading, cancellationToken);

        return BuildReferenceStressCore(mesh, loading, precomputedProperties, cancellationToken);
    }

    /// <summary>
    /// Integrates linear nodal longitudinal stresses along each midline strip to back-calculate
    /// centroidal axial force <c>N</c> and bending moments <c>(Mx, Mz)</c>.
    /// </summary>
    public static ResultantForceBackCalculation BackCalculateResultants(
        SectionMesh mesh,
        IReadOnlyList<NodalStressEntry> nodalStresses,
        double centroidXMm,
        double centroidZMm)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(nodalStresses);
        UnitConverter.RequireFinite(centroidXMm, nameof(centroidXMm));
        UnitConverter.RequireFinite(centroidZMm, nameof(centroidZMm));

        double[] alignedStresses = AlignAndValidateNodalStresses(mesh, nodalStresses);
        return IntegrateMidlineResultants(mesh, alignedStresses, centroidXMm, centroidZMm);
    }

    /// <summary>
    /// Computes per-strip longitudinal end tractions <c>Ty = sigma * t</c> (N/mm, compression positive)
    /// aligned with <see cref="SectionMesh.Strips"/>.
    /// </summary>
    public static IReadOnlyList<StripEndTraction> ComputeStripEndTractions(
        SectionMesh mesh,
        IReadOnlyList<NodalStressEntry> nodalStresses)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(nodalStresses);

        double[] alignedStresses = AlignAndValidateNodalStresses(mesh, nodalStresses);
        var tractions = new StripEndTraction[mesh.Strips.Count];

        for (int i = 0; i < mesh.Strips.Count; i++)
        {
            SectionStrip strip = mesh.Strips[i];
            int u = mesh.ExternalNodeIdToIndex[strip.StartNodeId];
            int v = mesh.ExternalNodeIdToIndex[strip.EndNodeId];
            double sStart = alignedStresses[u];
            double sEnd = alignedStresses[v];
            double t = strip.ThicknessMm;

            tractions[i] = new StripEndTraction(
                StripId: strip.Id,
                StartNodeId: strip.StartNodeId,
                EndNodeId: strip.EndNodeId,
                ThicknessMm: t,
                StartStressMpa: sStart,
                EndStressMpa: sEnd,
                StartTractionNPerMm: NormalizeZero(sStart * t),
                EndTractionNPerMm: NormalizeZero(sEnd * t));
        }

        return Array.AsReadOnly(tractions);
    }

    /// <summary>
    /// Summarizes nodal longitudinal stress extrema and classifies the compression/tension regime.
    /// </summary>
    public static StressFieldSummary SummarizeStressField(
        IReadOnlyList<NodalStressEntry> nodalStresses,
        double relativeZeroTolerance = LoadingDiagnosticCodes.ZeroStressRelativeTolerance)
    {
        ArgumentNullException.ThrowIfNull(nodalStresses);
        if (nodalStresses.Count == 0)
        {
            throw new ArgumentException("At least one nodal stress entry is required.", nameof(nodalStresses));
        }

        UnitConverter.RequirePositiveFinite(relativeZeroTolerance, nameof(relativeZeroTolerance));

        double minStress = nodalStresses[0].LongitudinalStressMpa;
        int minNodeId = nodalStresses[0].NodeId;
        double maxStress = minStress;
        int maxNodeId = minNodeId;

        for (int i = 1; i < nodalStresses.Count; i++)
        {
            NodalStressEntry entry = nodalStresses[i];
            if (entry.LongitudinalStressMpa < minStress)
            {
                minStress = entry.LongitudinalStressMpa;
                minNodeId = entry.NodeId;
            }

            if (entry.LongitudinalStressMpa > maxStress)
            {
                maxStress = entry.LongitudinalStressMpa;
                maxNodeId = entry.NodeId;
            }
        }

        double maxAbs = Math.Max(Math.Abs(minStress), Math.Abs(maxStress));
        double zeroTol = relativeZeroTolerance * Math.Max(1.0, maxAbs);

        StressRegime regime;
        if (maxAbs <= zeroTol)
        {
            regime = StressRegime.ZeroStress;
        }
        else if (maxStress <= zeroTol)
        {
            regime = StressRegime.FullTension;
        }
        else if (minStress < -zeroTol)
        {
            regime = StressRegime.MixedTensionCompression;
        }
        else if (minStress <= zeroTol)
        {
            regime = StressRegime.ZeroStressAtMinimumFiber;
        }
        else
        {
            regime = StressRegime.FullCompression;
        }

        return new StressFieldSummary(
            MinStressMpa: NormalizeZero(minStress),
            MinStressNodeId: minNodeId,
            MaxStressMpa: NormalizeZero(maxStress),
            MaxStressNodeId: maxNodeId,
            Regime: regime);
    }

    private static OperationResult<ReferenceStressResult> BuildReferenceStressCore(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult properties,
        CancellationToken cancellationToken)
    {
        var diagnostics = new List<Diagnostic>();

        return loading.InputKind switch
        {
            LoadingInputKind.CentroidalResultants => BuildFromCentroidalResultants(mesh, loading, properties, diagnostics, cancellationToken),
            LoadingInputKind.NodalLongitudinalStress => BuildFromNodalStresses(mesh, loading, properties, diagnostics, cancellationToken),
            _ => OperationResult<ReferenceStressResult>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.UnsupportedInputKind,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Unsupported loading input kind '{loading.InputKind}'.",
                    entityId: loading.Id)
            ])
        };
    }

    private static OperationResult<ReferenceStressResult> BuildFromCentroidalResultants(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult properties,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (loading.CentroidalLoading is null)
        {
            return OperationResult<ReferenceStressResult>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.MissingCentroidalInput,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"LoadingDefinition '{loading.Id}' specifies CentroidalResultants without CentroidalLoading.",
                    entityId: loading.Id)
            ]);
        }

        CentroidalLoadingInput input = loading.CentroidalLoading;
        if (input.AxisConvention != MomentAxisConvention.CentroidalGeometricAxes)
        {
            return CreatePrincipalAxisLockedFailure(loading.Id, input.AxisConvention);
        }

        double n = input.AxialForceN;
        double mx = input.MomentXMxNmm;
        double mz = input.MomentZMzNmm;
        bool hasBending = mx != 0.0 || mz != 0.0;

        double area = properties.AreaMm2;
        double xc = properties.CentroidXMm;
        double zc = properties.CentroidZMm;
        double ixx = properties.IxxMm4;
        double izz = properties.IzzMm4;
        double ixz = properties.IxzMm4;

        double det = (ixx * izz) - (ixz * ixz);
        double detScale = Math.Max(properties.PrincipalI1Mm4 * properties.PrincipalI1Mm4, 1e-30);
        if (hasBending && (!double.IsFinite(det) || det <= LoadingDiagnosticCodes.DegenerateInertiaRelativeTolerance * detScale))
        {
            return OperationResult<ReferenceStressResult>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.DegenerateBendingInertia,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Cannot apply centroidal bending moments (Mx={mx.ToString("G6", CultureInfo.InvariantCulture)}, Mz={mz.ToString("G6", CultureInfo.InvariantCulture)}) on a degenerate/collinear section where Ixx*Izz - Ixz^2 = {det.ToString("E3", CultureInfo.InvariantCulture)} (unlike helpers/stresgen.m, NaN stress increments are never silently zeroed).",
                    entityId: loading.Id,
                    numericValue: double.IsFinite(det) ? det : null,
                    unit: "mm^8")
            ]);
        }

        int nodeCount = mesh.Nodes.Count;
        var nodalEntries = new NodalStressEntry[nodeCount];
        var alignedStresses = new double[nodeCount];

        double axialStress = n / area;
        double coeffX = hasBending ? -((mz * ixx) + (mx * ixz)) / det : 0.0;
        double coeffZ = hasBending ? ((mz * ixz) + (mx * izz)) / det : 0.0;

        for (int k = 0; k < nodeCount; k++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return CreateCancelled(loading.Id);
            }

            SectionNode node = mesh.Nodes[k];
            double rx = node.XMm - xc;
            double rz = node.ZMm - zc;
            double sigma = NormalizeZero(axialStress + (coeffX * rx) + (coeffZ * rz));

            alignedStresses[k] = sigma;
            nodalEntries[k] = new NodalStressEntry(node.Id, sigma);
        }

        ResultantForceBackCalculation backCalc = IntegrateMidlineResultants(mesh, alignedStresses, xc, zc);
        AppendRegimeDiagnostics(loading.Id, nodalEntries, diagnostics);

        var result = new ReferenceStressResult(
            LoadingId: loading.Id,
            MeshContentHash: mesh.ContentHash,
            NodalStresses: Array.AsReadOnly(nodalEntries),
            ReferenceAxialForceN: NormalizeZero(n),
            ReferenceMomentXMxNmm: NormalizeZero(mx),
            ReferenceMomentZMzNmm: NormalizeZero(mz),
            BackCalculatedAxialForceN: backCalc.AxialForceN,
            BackCalculatedMomentXMxNmm: backCalc.MomentXMxNmm,
            BackCalculatedMomentZMzNmm: backCalc.MomentZMzNmm,
            AxialForceIntegrationResidualN: NormalizeZero(backCalc.AxialForceN - n),
            MomentXIntegrationResidualNmm: NormalizeZero(backCalc.MomentXMxNmm - mx),
            MomentZIntegrationResidualNmm: NormalizeZero(backCalc.MomentZMzNmm - mz),
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));

        return OperationResult<ReferenceStressResult>.Succeeded(result, result.Diagnostics);
    }

    private static OperationResult<ReferenceStressResult> BuildFromNodalStresses(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult properties,
        List<Diagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (loading.NodalStresses is null || loading.NodalStresses.Count == 0)
        {
            return OperationResult<ReferenceStressResult>.Failed([
                Diagnostic.Create(
                    LoadingDiagnosticCodes.MissingNodalStressInput,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"LoadingDefinition '{loading.Id}' specifies NodalLongitudinalStress without nodal stress entries.",
                    entityId: loading.Id)
            ]);
        }

        var errors = new List<Diagnostic>();
        var stressByNodeId = new Dictionary<int, double>(loading.NodalStresses.Count);
        foreach (NodalStressEntry entry in loading.NodalStresses)
        {
            if (!mesh.ExternalNodeIdToIndex.ContainsKey(entry.NodeId))
            {
                errors.Add(Diagnostic.Create(
                    LoadingDiagnosticCodes.UnknownNodeStress,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Nodal stress entry references unknown node ID '{entry.NodeId}' not present in mesh '{mesh.SectionId}'.",
                    entityId: entry.NodeId.ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                stressByNodeId[entry.NodeId] = entry.LongitudinalStressMpa;
            }
        }

        foreach (SectionNode node in mesh.Nodes)
        {
            if (!stressByNodeId.ContainsKey(node.Id))
            {
                errors.Add(Diagnostic.Create(
                    LoadingDiagnosticCodes.MissingNodeStress,
                    DiagnosticSeverity.Error,
                    AnalysisStage.ReferenceStress,
                    $"Nodal stress loading '{loading.Id}' is missing an entry for mesh node ID '{node.Id}'.",
                    entityId: node.Id.ToString(CultureInfo.InvariantCulture)));
            }
        }

        if (errors.Count > 0)
        {
            return OperationResult<ReferenceStressResult>.Failed(Array.AsReadOnly(errors.ToArray()));
        }

        int nodeCount = mesh.Nodes.Count;
        var alignedStresses = new double[nodeCount];
        var orderedEntries = new NodalStressEntry[nodeCount];
        for (int k = 0; k < nodeCount; k++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return CreateCancelled(loading.Id);
            }

            int nodeId = mesh.Nodes[k].Id;
            double sigma = NormalizeZero(stressByNodeId[nodeId]);
            alignedStresses[k] = sigma;
            orderedEntries[k] = new NodalStressEntry(nodeId, sigma);
        }

        ResultantForceBackCalculation backCalc = IntegrateMidlineResultants(
            mesh,
            alignedStresses,
            properties.CentroidXMm,
            properties.CentroidZMm);

        AppendRegimeDiagnostics(loading.Id, orderedEntries, diagnostics);

        var result = new ReferenceStressResult(
            LoadingId: loading.Id,
            MeshContentHash: mesh.ContentHash,
            NodalStresses: Array.AsReadOnly(orderedEntries),
            ReferenceAxialForceN: backCalc.AxialForceN,
            ReferenceMomentXMxNmm: backCalc.MomentXMxNmm,
            ReferenceMomentZMzNmm: backCalc.MomentZMzNmm,
            BackCalculatedAxialForceN: backCalc.AxialForceN,
            BackCalculatedMomentXMxNmm: backCalc.MomentXMxNmm,
            BackCalculatedMomentZMzNmm: backCalc.MomentZMzNmm,
            AxialForceIntegrationResidualN: 0.0,
            MomentXIntegrationResidualNmm: 0.0,
            MomentZIntegrationResidualNmm: 0.0,
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));

        return OperationResult<ReferenceStressResult>.Succeeded(result, result.Diagnostics);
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
    /// Exact analytical integration of linear nodal stress over thin-walled midline strips
    /// (algebraically equivalent to 2-point Gauss-Legendre quadrature for integrands of degree at most 2).
    /// </summary>
    private static ResultantForceBackCalculation IntegrateMidlineResultants(
        SectionMesh mesh,
        double[] alignedStresses,
        double centroidXMm,
        double centroidZMm)
    {
        double axialN = 0.0;
        double momentMx = 0.0;
        double momentMz = 0.0;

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
            double rx2 = fn.XMm - centroidXMm;
            double rz1 = sn.ZMm - centroidZMm;
            double rz2 = fn.ZMm - centroidZMm;

            // N = integral(sigma dA)
            axialN += 0.5 * (s1 + s2) * ai;

            // Mx = integral(sigma * (z - zc) dA)  [positive Mx compresses +z]
            momentMx += ((((s1 * rz1) + (s2 * rz2)) / 3.0) + (((s1 * rz2) + (s2 * rz1)) / 6.0)) * ai;

            // Mz = -integral(sigma * (x - xc) dA) [positive Mz tensions +x]
            momentMz -= ((((s1 * rx1) + (s2 * rx2)) / 3.0) + (((s1 * rx2) + (s2 * rx1)) / 6.0)) * ai;
        }

        return new ResultantForceBackCalculation(
            AxialForceN: NormalizeZero(axialN),
            MomentXMxNmm: NormalizeZero(momentMx),
            MomentZMzNmm: NormalizeZero(momentMz));
    }

    private static void AppendRegimeDiagnostics(
        string loadingId,
        IReadOnlyList<NodalStressEntry> nodalEntries,
        List<Diagnostic> diagnostics)
    {
        StressFieldSummary summary = SummarizeStressField(nodalEntries);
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

    private static OperationResult<ReferenceStressResult> CreatePrincipalAxisLockedFailure(
        string loadingId,
        MomentAxisConvention convention)
        => OperationResult<ReferenceStressResult>.Failed([
            Diagnostic.Create(
                LoadingDiagnosticCodes.PrincipalAxisLockedA01,
                DiagnosticSeverity.Error,
                AnalysisStage.ReferenceStress,
                $"Loading '{loadingId}' requests MomentAxisConvention.{convention} (M11/M22), which is locked pending A-01 engineering approval (PrincipalAxisMomentStatus = {CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus}). Use CentroidalGeometricAxes (Mx, Mz) instead.",
                entityId: loadingId)
        ]);

    private static OperationResult<ReferenceStressResult> CreateCancelled(string loadingId)
        => OperationResult<ReferenceStressResult>.Cancelled([
            Diagnostic.Create(
                LoadingDiagnosticCodes.Cancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.ReferenceStress,
                "Reference stress calculation was cancelled.",
                entityId: loadingId)
        ]);

    private static double NormalizeZero(double value) => value == 0.0 ? 0.0 : value;
}
