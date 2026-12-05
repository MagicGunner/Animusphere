using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Longitudinal;

namespace Animusphere.Cufsm.Reconstruction;

/// <summary>
/// Renderer-independent 3D buckling mode shape reconstructor and unscaled three-component sampler.
/// <para>
/// Implements full-DOF transverse interpolation (linear for tangential u and longitudinal v; cubic Hermite
/// with strip width b and local normal slope R for w) combined with longitudinal superposition across all
/// ordered terms in <see cref="DofMap.LongitudinalTerms"/> using Y_m(xi) for (U, W, R) and
/// G_m(xi) = (dY_m/dxi)/(m*pi) for V.
/// </para>
/// <para>
/// Upstream reference: <c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>,
/// <c>plotters/dispshp2.m</c> lines 85-165, 345-351, 446-457, <c>analysis/trans.m</c>, and
/// <c>analysis/assemble.m</c>.
/// </para>
/// </summary>
public static class ModeShapeSampler
{
    public const string MethodVersion = "1.0.0";
    public const string UpstreamReference = "cufsm-git@ab449cef8d05bb489df591d2e5b4e74571a793f5 (plotters/dispshp2.m, analysis/trans.m, analysis/assemble.m)";

    /// <summary>
    /// Diagnostic code emitted when <see cref="ReverseLongitudinalDisplay"/> mirrors a sampled mesh
    /// along the longitudinal axis (e.g., for C-S reversed display of an S-C solution).
    /// </summary>
    public const string LongitudinalDisplayReversedDiagnosticCode = "MODE_LONGITUDINAL_DISPLAY_REVERSED";

    /// <summary>
    /// Samples an unscaled 3D buckling mode mesh (vertices, strip-local triangles, and exact analytical
    /// cross-section slices) from raw CUFSM DOF coefficients. Never mutates or visually amplifies raw mode data.
    /// </summary>
    public static SampledModeMesh SampleMode(
        ModeSamplingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        SectionMesh mesh = request.Mesh;
        BucklingMode mode = request.Mode;
        DofMap dofMap = mode.DofMap;
        ReadOnlySpan<double> raw = mode.RawEigenvector.Span;

        // Validate expansion specification explicitly (strict separation of HalfWavelength vs PhysicalMemberLength).
        _ = LongitudinalExpansionSpec.Create(
            request.LengthKind,
            request.LengthMm,
            request.EndCondition,
            dofMap.LongitudinalTerms);

        int termCount = dofMap.TermCount;
        int maxTerm = dofMap.LongitudinalTerms[termCount - 1];
        int effectiveHalfWaves = LongitudinalBasisFunctions.GetMaximumHarmonicHalfWaveCount(request.EndCondition, maxTerm);
        int longitudinalSegments = checked(effectiveHalfWaves * request.LongitudinalSegmentsPerHalfWave);
        int transverseSegments = request.TransverseSegmentsPerStrip;

        int longStations = checked(longitudinalSegments + 1);
        int transStations = checked(transverseSegments + 1);
        int stripCount = mesh.Strips.Count;
        int verticesPerStrip = checked(longStations * transStations);
        int totalVertices = checked(stripCount * verticesPerStrip);
        int trianglesPerStrip = checked(longitudinalSegments * transverseSegments * 2);
        int totalTriangles = checked(stripCount * trianglesPerStrip);

        // Precompute longitudinal coordinates and basis factors Y_m(xi) and G_m(xi).
        var xiStations = new double[longStations];
        var yStationsMm = new double[longStations];
        var transverseFactors = new double[longStations, termCount];
        var longitudinalFactors = new double[longStations, termCount];

        for (int i = 0; i < longStations; i++)
        {
            double xi = i == longitudinalSegments ? 1.0 : (double)i / longitudinalSegments;
            xiStations[i] = xi;
            yStationsMm[i] = xi * request.LengthMm;

            for (int t = 0; t < termCount; t++)
            {
                int m = dofMap.LongitudinalTerms[t];
                LongitudinalBasisValue basis = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
                    request.EndCondition,
                    m,
                    xi,
                    request.LengthMm);
                transverseFactors[i, t] = basis.Value;
                longitudinalFactors[i, t] = basis.LongitudinalDisplacementFactor;
            }
        }

        // Precompute eta stations.
        var etaStations = new double[transStations];
        for (int j = 0; j < transStations; j++)
        {
            etaStations[j] = j == transverseSegments ? 1.0 : (double)j / transverseSegments;
        }

        // Precompute cross-section slice basis factors (evaluated analytically at exact slice xi).
        int sliceCount = request.CrossSectionSlicePositionsXi.Count;
        var sliceTransverseFactors = new double[sliceCount, termCount];
        var sliceLongitudinalFactors = new double[sliceCount, termCount];
        var sliceVertices = new SampledModeVertex[sliceCount][];
        int verticesPerSlice = checked(stripCount * transStations);
        for (int sIdx = 0; sIdx < sliceCount; sIdx++)
        {
            double sliceXi = request.CrossSectionSlicePositionsXi[sIdx];
            sliceVertices[sIdx] = new SampledModeVertex[verticesPerSlice];
            for (int t = 0; t < termCount; t++)
            {
                int m = dofMap.LongitudinalTerms[t];
                LongitudinalBasisValue basis = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
                    request.EndCondition,
                    m,
                    sliceXi,
                    request.LengthMm);
                sliceTransverseFactors[sIdx, t] = basis.Value;
                sliceLongitudinalFactors[sIdx, t] = basis.LongitudinalDisplacementFactor;
            }
        }

        var vertices = new SampledModeVertex[totalVertices];
        var triangles = new SampledModeTriangle[totalTriangles];

        // Reusable per-strip buffers for transverse interpolated global components per term slot.
        var refX = new double[transStations];
        var refZ = new double[transStations];
        var termUx = new double[transStations, termCount];
        var termUy = new double[transStations, termCount];
        var termUz = new double[transStations, termCount];

        int triangleWriteIndex = 0;

        for (int stripIndex = 0; stripIndex < stripCount; stripIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            StripLocalFrame frame = StripLocalFrame.FromMesh(mesh, stripIndex);

            for (int j = 0; j < transStations; j++)
            {
                double eta = etaStations[j];
                Point2DMm refPos2D = frame.EvaluateReferenceCrossSectionMm(eta);
                refX[j] = refPos2D.XMm;
                refZ[j] = refPos2D.ZMm;

                for (int t = 0; t < termCount; t++)
                {
                    EvaluateStripTermGlobalAtEta(
                        frame,
                        dofMap,
                        raw,
                        t,
                        eta,
                        out double gx,
                        out double gy,
                        out double gz,
                        out _,
                        out _,
                        out _,
                        out _);

                    termUx[j, t] = gx;
                    termUy[j, t] = gy;
                    termUz[j, t] = gz;
                }
            }

            int stripVertexBase = stripIndex * verticesPerStrip;

            // Populate 3D surface vertices for this strip.
            for (int i = 0; i < longStations; i++)
            {
                double xi = xiStations[i];
                double yMm = yStationsMm[i];
                int rowBase = stripVertexBase + (i * transStations);

                for (int j = 0; j < transStations; j++)
                {
                    double dx = 0.0;
                    double dy = 0.0;
                    double dz = 0.0;

                    for (int t = 0; t < termCount; t++)
                    {
                        double ym = transverseFactors[i, t];
                        double gm = longitudinalFactors[i, t];
                        dx += termUx[j, t] * ym;
                        dy += termUy[j, t] * gm;
                        dz += termUz[j, t] * ym;
                    }

                    vertices[rowBase + j] = new SampledModeVertex(
                        ReferencePositionMm: new Point3DMm(refX[j], yMm, refZ[j]),
                        UnscaledDisplacement: new Vector3D(dx, dy, dz),
                        StripId: frame.StripId,
                        RegionId: frame.RegionId,
                        RegionKind: frame.RegionKind,
                        LongitudinalNormalizedXi: xi,
                        TransverseNormalizedEta: etaStations[j]);
                }
            }

            // Populate triangles with consistent winding aligned to strip positive normal e_w = e_s x e_y.
            for (int i = 0; i < longitudinalSegments; i++)
            {
                int row0 = stripVertexBase + (i * transStations);
                int row1 = row0 + transStations;

                for (int j = 0; j < transverseSegments; j++)
                {
                    int v00 = row0 + j;
                    int v01 = row0 + j + 1;
                    int v10 = row1 + j;
                    int v11 = row1 + j + 1;

                    triangles[triangleWriteIndex++] = new SampledModeTriangle(
                        v00,
                        v01,
                        v11,
                        frame.StripId,
                        frame.RegionId);

                    triangles[triangleWriteIndex++] = new SampledModeTriangle(
                        v00,
                        v11,
                        v10,
                        frame.StripId,
                        frame.RegionId);
                }
            }

            // Populate exact analytical cross-section slices for this strip.
            int sliceStripBase = stripIndex * transStations;
            for (int sIdx = 0; sIdx < sliceCount; sIdx++)
            {
                double sliceXi = request.CrossSectionSlicePositionsXi[sIdx];
                double sliceYMm = sliceXi * request.LengthMm;
                SampledModeVertex[] targetSlice = sliceVertices[sIdx];

                for (int j = 0; j < transStations; j++)
                {
                    double dx = 0.0;
                    double dy = 0.0;
                    double dz = 0.0;

                    for (int t = 0; t < termCount; t++)
                    {
                        double ym = sliceTransverseFactors[sIdx, t];
                        double gm = sliceLongitudinalFactors[sIdx, t];
                        dx += termUx[j, t] * ym;
                        dy += termUy[j, t] * gm;
                        dz += termUz[j, t] * ym;
                    }

                    targetSlice[sliceStripBase + j] = new SampledModeVertex(
                        ReferencePositionMm: new Point3DMm(refX[j], sliceYMm, refZ[j]),
                        UnscaledDisplacement: new Vector3D(dx, dy, dz),
                        StripId: frame.StripId,
                        RegionId: frame.RegionId,
                        RegionKind: frame.RegionKind,
                        LongitudinalNormalizedXi: sliceXi,
                        TransverseNormalizedEta: etaStations[j]);
                }
            }
        }

        var slices = new SampledCrossSectionSlice[sliceCount];
        for (int sIdx = 0; sIdx < sliceCount; sIdx++)
        {
            double sliceXi = request.CrossSectionSlicePositionsXi[sIdx];
            slices[sIdx] = new SampledCrossSectionSlice(
                LongitudinalNormalizedXi: sliceXi,
                YPositionMm: sliceXi * request.LengthMm,
                Vertices: Array.AsReadOnly(sliceVertices[sIdx]));
        }

        return new SampledModeMesh(
            CaseId: request.CaseId,
            ModeIndex: mode.ModeIndex,
            LengthKind: request.LengthKind,
            LengthMm: request.LengthMm,
            EndCondition: request.EndCondition,
            LongitudinalTerms: dofMap.LongitudinalTerms,
            Vertices: Array.AsReadOnly(vertices),
            Triangles: Array.AsReadOnly(triangles),
            CrossSectionSlices: Array.AsReadOnly(slices),
            IsValid: true,
            Diagnostics: Array.Empty<Diagnostic>(),
            RelativeModeShapeDisclaimer: ContractMetadata.RelativeModeShapeDisclaimer);
    }

    /// <summary>
    /// Evaluates the exact unscaled global (dX, dY, dZ) and strip-local (u, v, w) displacement components
    /// and local transverse bending slope dw/ds on strip <paramref name="stripIndex"/> at normalized
    /// longitudinal position <paramref name="xi"/> in [0, 1] and normalized transverse position
    /// <paramref name="eta"/> in [0, 1].
    /// </summary>
    public static SampledStripPoint EvaluateStripPoint(
        SectionMesh mesh,
        BucklingMode mode,
        LengthParameterKind lengthKind,
        double lengthMm,
        EndConditionKind endCondition,
        int stripIndex,
        double xi,
        double eta)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(mode);

        if (!mesh.Nodes.Select(node => node.Id).SequenceEqual(mode.DofMap.ExternalNodeIds))
        {
            throw new ArgumentException("Mode DOF order must match mesh node order.", nameof(mode));
        }

        _ = LongitudinalExpansionSpec.Create(lengthKind, lengthMm, endCondition, mode.DofMap.LongitudinalTerms);

        UnitConverter.RequireFinite(xi, nameof(xi));
        if (xi < 0.0 || xi > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(xi), xi, "Normalized longitudinal position xi must be in [0, 1].");
        }

        UnitConverter.RequireFinite(eta, nameof(eta));
        if (eta < 0.0 || eta > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(eta), eta, "Normalized transverse position eta must be in [0, 1].");
        }

        StripLocalFrame frame = StripLocalFrame.FromMesh(mesh, stripIndex);
        Point2DMm ref2D = frame.EvaluateReferenceCrossSectionMm(eta);
        double yMm = xi * lengthMm;

        DofMap dofMap = mode.DofMap;
        ReadOnlySpan<double> raw = mode.RawEigenvector.Span;

        double totalGlobalX = 0.0;
        double totalGlobalY = 0.0;
        double totalGlobalZ = 0.0;
        double totalLocalU = 0.0;
        double totalLocalV = 0.0;
        double totalLocalW = 0.0;
        double totalSlopeDwDs = 0.0;

        for (int t = 0; t < dofMap.TermCount; t++)
        {
            int m = dofMap.LongitudinalTerms[t];
            LongitudinalBasisValue basis = LongitudinalBasisFunctions.EvaluateAtNormalizedPosition(
                endCondition,
                m,
                xi,
                lengthMm);

            EvaluateStripTermGlobalAtEta(
                frame,
                dofMap,
                raw,
                t,
                eta,
                out double gx,
                out double gy,
                out double gz,
                out double lu,
                out double lv,
                out double lw,
                out double slope);

            double ym = basis.Value;
            double gm = basis.LongitudinalDisplacementFactor;

            totalGlobalX += gx * ym;
            totalGlobalY += gy * gm;
            totalGlobalZ += gz * ym;
            totalLocalU += lu * ym;
            totalLocalV += lv * gm;
            totalLocalW += lw * ym;
            totalSlopeDwDs += slope * ym;
        }

        return new SampledStripPoint(
            StripId: frame.StripId,
            RegionId: frame.RegionId,
            RegionKind: frame.RegionKind,
            LongitudinalNormalizedXi: xi,
            TransverseNormalizedEta: eta,
            ReferencePositionMm: new Point3DMm(ref2D.XMm, yMm, ref2D.ZMm),
            UnscaledGlobalDisplacement: new Vector3D(totalGlobalX, totalGlobalY, totalGlobalZ),
            UnscaledLocalDisplacement: new Vector3D(totalLocalU, totalLocalV, totalLocalW),
            UnscaledLocalNormalSlopeDwDs: totalSlopeDwDs);
    }

    /// <summary>
    /// Evaluates the exact unscaled point displacement on the strip identified by external
    /// <paramref name="stripId"/>.
    /// </summary>
    public static SampledStripPoint EvaluateStripPointByStripId(
        SectionMesh mesh,
        BucklingMode mode,
        LengthParameterKind lengthKind,
        double lengthMm,
        EndConditionKind endCondition,
        int stripId,
        double xi,
        double eta)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (!mesh.ExternalStripIdToIndex.TryGetValue(stripId, out int stripIndex))
        {
            throw new KeyNotFoundException($"Strip ID '{stripId}' is not present in section mesh '{mesh.SectionId}'.");
        }

        return EvaluateStripPoint(mesh, mode, lengthKind, lengthMm, endCondition, stripIndex, xi, eta);
    }

    /// <summary>
    /// Applies the canonical longitudinal reversal mapping required when displaying an asymmetric
    /// boundary condition such as S-C in reversed C-S orientation:
    /// <list type="bullet">
    /// <item><description>xi_rev = 1 - xi, y_rev = L - y</description></item>
    /// <item><description>(dX_rev, dY_rev, dZ_rev) = (dX, -dY, dZ)</description></item>
    /// <item><description>Triangle winding (v0, v1, v2) -> (v0, v2, v1) to preserve consistent surface normal orientation.</description></item>
    /// </list>
    /// </summary>
    public static SampledModeMesh ReverseLongitudinalDisplay(SampledModeMesh sampledMesh)
    {
        ArgumentNullException.ThrowIfNull(sampledMesh);

        double lengthMm = sampledMesh.LengthMm;

        var reversedVertices = new SampledModeVertex[sampledMesh.Vertices.Count];
        for (int i = 0; i < sampledMesh.Vertices.Count; i++)
        {
            reversedVertices[i] = ReverseVertex(sampledMesh.Vertices[i], lengthMm);
        }

        var reversedTriangles = new SampledModeTriangle[sampledMesh.Triangles.Count];
        for (int i = 0; i < sampledMesh.Triangles.Count; i++)
        {
            SampledModeTriangle tri = sampledMesh.Triangles[i];
            reversedTriangles[i] = new SampledModeTriangle(
                tri.VertexIndex0,
                tri.VertexIndex2,
                tri.VertexIndex1,
                tri.StripId,
                tri.RegionId);
        }

        var reversedSlices = new SampledCrossSectionSlice[sampledMesh.CrossSectionSlices.Count];
        for (int s = 0; s < sampledMesh.CrossSectionSlices.Count; s++)
        {
            SampledCrossSectionSlice slice = sampledMesh.CrossSectionSlices[s];
            var sliceVerts = new SampledModeVertex[slice.Vertices.Count];
            for (int v = 0; v < slice.Vertices.Count; v++)
            {
                sliceVerts[v] = ReverseVertex(slice.Vertices[v], lengthMm);
            }

            double xiRev = 1.0 - slice.LongitudinalNormalizedXi;
            reversedSlices[s] = new SampledCrossSectionSlice(
                LongitudinalNormalizedXi: xiRev,
                YPositionMm: lengthMm - slice.YPositionMm,
                Vertices: Array.AsReadOnly(sliceVerts));
        }

        var diagnostics = new List<Diagnostic>(sampledMesh.Diagnostics.Count + 1);
        diagnostics.AddRange(sampledMesh.Diagnostics);
        diagnostics.Add(Diagnostic.Create(
            LongitudinalDisplayReversedDiagnosticCode,
            DiagnosticSeverity.Info,
            AnalysisStage.ModeReconstruction,
            "Sampled mode longitudinal display was mirrored (y -> L - y, dY -> -dY, winding flipped) for reversed end-orientation viewing.",
            caseId: sampledMesh.CaseId));

        return new SampledModeMesh(
            CaseId: sampledMesh.CaseId,
            ModeIndex: sampledMesh.ModeIndex,
            LengthKind: sampledMesh.LengthKind,
            LengthMm: sampledMesh.LengthMm,
            EndCondition: sampledMesh.EndCondition,
            LongitudinalTerms: sampledMesh.LongitudinalTerms,
            Vertices: Array.AsReadOnly(reversedVertices),
            Triangles: Array.AsReadOnly(reversedTriangles),
            CrossSectionSlices: Array.AsReadOnly(reversedSlices),
            IsValid: sampledMesh.IsValid,
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()),
            RelativeModeShapeDisclaimer: sampledMesh.RelativeModeShapeDisclaimer);
    }

    private static SampledModeVertex ReverseVertex(SampledModeVertex vertex, double lengthMm)
    {
        double xiRev = 1.0 - vertex.LongitudinalNormalizedXi;
        double yRev = lengthMm - vertex.ReferencePositionMm.YMm;
        return new SampledModeVertex(
            ReferencePositionMm: new Point3DMm(
                vertex.ReferencePositionMm.XMm,
                yRev,
                vertex.ReferencePositionMm.ZMm),
            UnscaledDisplacement: new Vector3D(
                vertex.UnscaledDisplacement.X,
                -vertex.UnscaledDisplacement.Y,
                vertex.UnscaledDisplacement.Z),
            StripId: vertex.StripId,
            RegionId: vertex.RegionId,
            RegionKind: vertex.RegionKind,
            LongitudinalNormalizedXi: xiRev,
            TransverseNormalizedEta: vertex.TransverseNormalizedEta);
    }

    private static void EvaluateStripTermGlobalAtEta(
        in StripLocalFrame frame,
        DofMap dofMap,
        ReadOnlySpan<double> rawEigenvector,
        int termSlotIndex,
        double eta,
        out double globalX,
        out double globalY,
        out double globalZ,
        out double localU,
        out double localV,
        out double localW,
        out double localSlopeDwDs)
    {
        double u1 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.StartNodeIndex, DofKind.U)];
        double v1 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.StartNodeIndex, DofKind.V)];
        double w1 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.StartNodeIndex, DofKind.W)];
        double r1 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.StartNodeIndex, DofKind.R)];

        double u2 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.EndNodeIndex, DofKind.U)];
        double v2 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.EndNodeIndex, DofKind.V)];
        double w2 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.EndNodeIndex, DofKind.W)];
        double r2 = rawEigenvector[dofMap.GetIndexBySlot(termSlotIndex, frame.EndNodeIndex, DofKind.R)];

        frame.InterpolateTermLocal(
            eta,
            u1,
            v1,
            w1,
            r1,
            u2,
            v2,
            w2,
            r2,
            out localU,
            out localV,
            out localW,
            out localSlopeDwDs);

        (globalX, globalZ) = frame.LocalToGlobal(localU, localW);
        globalY = localV;
    }
}
