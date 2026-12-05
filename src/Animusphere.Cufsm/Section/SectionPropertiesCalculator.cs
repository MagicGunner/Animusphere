using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Cufsm.Section;

/// <summary>
/// Computes thin-walled midline cross-section properties on the exact discretized <see cref="SectionMesh"/>.
/// Mirrors upstream CUFSM <c>helpers/cutwp_prop2.m</c> (pinned commit <c>ab449cef8d05bb489df591d2e5b4e74571a793f5</c>)
/// with explicit coordinate mapping (upstream <c>y</c> -> Animusphere <c>z</c>), topology-invariant traversal,
/// and explicit <see cref="ComputedProperty{T}"/> unavailability reporting (never disguising unavailable values as 0 or NaN).
/// </summary>
/// <remarks>
/// Input and output units follow <see cref="CanonicalUnits"/>: coordinates and thickness in mm, area in mm^2,
/// moments/product of inertia and torsion constant J in mm^4, warping constant Cw in mm^6, principal axis angle in rad.
/// Formulas are dimensionally homogeneous; when evaluated on upstream-unit meshes for benchmark traceability,
/// outputs carry the corresponding powers of the input length unit.
/// </remarks>
public static class SectionPropertiesCalculator
{
    /// <summary>
    /// Computes same-mesh thin-walled midline cross-section properties.
    /// </summary>
    public static OperationResult<SectionPropertiesResult> ComputeProperties(
        SectionMesh mesh,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        if (cancellationToken.IsCancellationRequested)
        {
            return OperationResult<SectionPropertiesResult>.Cancelled([
                Diagnostic.Create(
                    SectionDiagnosticCodes.Cancelled,
                    DiagnosticSeverity.Info,
                    AnalysisStage.SectionProperties,
                    "Section property calculation was cancelled before start.",
                    entityId: mesh.SectionId)
            ]);
        }

        SectionMeshTopologyReport topologyReport = SectionGeometryValidator.Analyze(mesh);
        var diagnostics = new List<Diagnostic>();

        if (topologyReport.HasErrors)
        {
            diagnostics.Add(Diagnostic.Create(
                SectionDiagnosticCodes.InvalidMeshTopology,
                DiagnosticSeverity.Error,
                AnalysisStage.SectionProperties,
                $"Cannot compute section properties for '{mesh.SectionId}' because geometry validation reported {topologyReport.Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error)} error(s).",
                entityId: mesh.SectionId));

            foreach (Diagnostic d in topologyReport.Diagnostics)
            {
                if (d.Severity == DiagnosticSeverity.Error)
                {
                    diagnostics.Add(d);
                }
            }

            return OperationResult<SectionPropertiesResult>.Failed(Array.AsReadOnly(diagnostics.ToArray()));
        }

        // Preserve non-fatal geometry warnings (e.g., NonUniformStripOrientation on custom meshes).
        foreach (Diagnostic d in topologyReport.Diagnostics)
        {
            if (d.Severity != DiagnosticSeverity.Error)
            {
                diagnostics.Add(d);
            }
        }

        int nodeCount = mesh.Nodes.Count;
        int stripCount = mesh.Strips.Count;

        var startIdx = new int[stripCount];
        var endIdx = new int[stripCount];
        var lengths = new double[stripCount];
        var thicknesses = new double[stripCount];
        var xm = new double[stripCount];
        var zm = new double[stripCount];
        var dx = new double[stripCount];
        var dz = new double[stripCount];

        double area = 0.0;
        double firstMomentZ = 0.0; // integral(x dA)
        double firstMomentX = 0.0; // integral(z dA)

        for (int i = 0; i < stripCount; i++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return CreateCancelled(mesh.SectionId);
            }

            SectionStrip strip = mesh.Strips[i];
            int u = mesh.ExternalNodeIdToIndex[strip.StartNodeId];
            int v = mesh.ExternalNodeIdToIndex[strip.EndNodeId];
            startIdx[i] = u;
            endIdx[i] = v;

            SectionNode sn = mesh.Nodes[u];
            SectionNode fn = mesh.Nodes[v];

            double dxi = fn.XMm - sn.XMm;
            double dzi = fn.ZMm - sn.ZMm;
            double len = double.Hypot(dxi, dzi);
            double t = strip.ThicknessMm;
            double xmi = 0.5 * (sn.XMm + fn.XMm);
            double zmi = 0.5 * (sn.ZMm + fn.ZMm);
            double ai = len * t;

            dx[i] = dxi;
            dz[i] = dzi;
            lengths[i] = len;
            thicknesses[i] = t;
            xm[i] = xmi;
            zm[i] = zmi;

            area += ai;
            firstMomentZ += ai * xmi;
            firstMomentX += ai * zmi;
        }

        double xc = firstMomentZ / area;
        double zc = firstMomentX / area;

        double charLength = Math.Sqrt(area);
        if (Math.Abs(xc / charLength) < SectionDiagnosticCodes.ZeroSnapTolerance)
        {
            xc = 0.0;
        }

        if (Math.Abs(zc / charLength) < SectionDiagnosticCodes.ZeroSnapTolerance)
        {
            zc = 0.0;
        }

        xc = NormalizeZero(xc);
        zc = NormalizeZero(zc);

        // Midline thin-walled centroidal second moments and product of inertia:
        // Ixx = integral((z - zc)^2 dA), Izz = integral((x - xc)^2 dA), Ixz = integral((x - xc)*(z - zc) dA).
        double ixx = 0.0;
        double izz = 0.0;
        double ixz = 0.0;

        for (int i = 0; i < stripCount; i++)
        {
            double ai = lengths[i] * thicknesses[i];
            double rx = xm[i] - xc;
            double rz = zm[i] - zc;

            ixx += (((dz[i] * dz[i]) / 12.0) + (rz * rz)) * ai;
            izz += (((dx[i] * dx[i]) / 12.0) + (rx * rx)) * ai;
            ixz += (((dx[i] * dz[i]) / 12.0) + (rx * rz)) * ai;
        }

        if (Math.Abs(ixz / (area * area)) < SectionDiagnosticCodes.ZeroSnapTolerance)
        {
            ixz = 0.0;
        }

        ixx = ClampNonNegativeZero(ixx);
        izz = ClampNonNegativeZero(izz);
        ixz = NormalizeZero(ixz);

        // Principal moments and axis angle.
        // Upstream cutwp_prop2.m: theta = angle(Ix - Iy - 2*Ixy*1i) / 2 = 0.5 * atan2(-2*Ixz, Ixx - Izz).
        double iAvg = 0.5 * (ixx + izz);
        double halfDiff = 0.5 * (ixx - izz);
        double mohrRadius = double.Hypot(halfDiff, ixz);
        double relativeSpread = iAvg > 0.0 ? (2.0 * mohrRadius) / iAvg : 0.0;
        bool hasUniquePrincipalAxis = relativeSpread > SectionDiagnosticCodes.EqualPrincipalInertiaRelativeTolerance;

        double i1;
        double i2;
        ComputedProperty<double> principalAxisAngle;

        if (hasUniquePrincipalAxis)
        {
            double imagPart = ixz == 0.0 ? 0.0 : -2.0 * ixz;
            double realPart = NormalizeZero(ixx - izz);
            double thetaRad = NormalizeZero(0.5 * Math.Atan2(imagPart, realPart));

            double cosT = Math.Cos(thetaRad);
            double sinT = Math.Sin(thetaRad);

            // Rotate centroid-shifted nodal coordinates into principal frame (1, 2):
            // [x1; z2] = [cos(theta) sin(theta); -sin(theta) cos(theta)] * [x - xc; z - zc]
            var x1 = new double[nodeCount];
            var z2 = new double[nodeCount];
            for (int k = 0; k < nodeCount; k++)
            {
                double rx = mesh.Nodes[k].XMm - xc;
                double rz = mesh.Nodes[k].ZMm - zc;
                x1[k] = (cosT * rx) + (sinT * rz);
                z2[k] = (-sinT * rx) + (cosT * rz);
            }

            double sumI1 = 0.0;
            double sumI2 = 0.0;
            for (int i = 0; i < stripCount; i++)
            {
                int u = startIdx[i];
                int v = endIdx[i];
                double dx12 = x1[v] - x1[u];
                double dz12 = z2[v] - z2[u];
                double xm12 = 0.5 * (x1[u] + x1[v]);
                double zm12 = 0.5 * (z2[u] + z2[v]);
                double ai = lengths[i] * thicknesses[i];

                sumI1 += (((dz12 * dz12) / 12.0) + (zm12 * zm12)) * ai;
                sumI2 += (((dx12 * dx12) / 12.0) + (xm12 * xm12)) * ai;
            }

            i1 = ClampNonNegativeZero(sumI1);
            i2 = ClampNonNegativeZero(sumI2);
            principalAxisAngle = ComputedProperty<double>.Available(
                thetaRad,
                CanonicalUnits.Angle,
                SectionDiagnosticCodes.PrincipalAxisMethod);
        }
        else
        {
            i1 = ClampNonNegativeZero(iAvg + mohrRadius);
            i2 = ClampNonNegativeZero(iAvg - mohrRadius);
            string reason =
                $"Principal moments of inertia are effectively equal (I1 = {i1.ToString("G6", CultureInfo.InvariantCulture)}, I2 = {i2.ToString("G6", CultureInfo.InvariantCulture)}, relative spread = {relativeSpread.ToString("E3", CultureInfo.InvariantCulture)}); principal axis angle is not uniquely defined. Use centroidal geometric axes (Mx, Mz).";
            principalAxisAngle = ComputedProperty<double>.Unavailable(
                CanonicalUnits.Angle,
                SectionDiagnosticCodes.PrincipalAxisMethod,
                reason);

            diagnostics.Add(Diagnostic.Create(
                SectionDiagnosticCodes.PrincipalAxisNonUnique,
                DiagnosticSeverity.Info,
                AnalysisStage.SectionProperties,
                reason,
                entityId: mesh.SectionId,
                numericValue: relativeSpread,
                unit: CanonicalUnits.Dimensionless));
        }

        // Topology-dependent torsional and warping properties.
        ComputedProperty<double> torsionJ;
        ComputedProperty<double> warpingCw;
        ComputedProperty<double> shearCenterX;
        ComputedProperty<double> shearCenterZ;

        if (topologyReport.DetectedTopology == SectionTopologyKind.ClosedSingleLoop &&
            topologyReport.ConnectedComponentCount == 1 &&
            topologyReport.CycleRank == 1)
        {
            torsionJ = ComputeClosedSingleLoopTorsionJ(mesh, startIdx, endIdx, lengths, thicknesses, xc, zc);

            const string closedReason =
                "cutwp_prop2 closed-section branch computes Bredt-Batho J only and leaves shear center (Xs, Zs) and warping constant Cw uncomputed (NaN upstream); represented explicitly as Unavailable.";

            warpingCw = ComputedProperty<double>.Unavailable(
                CanonicalUnits.WarpingConstant,
                SectionDiagnosticCodes.ClosedUnsupportedMethod,
                closedReason);
            shearCenterX = ComputedProperty<double>.Unavailable(
                CanonicalUnits.Length,
                SectionDiagnosticCodes.ClosedUnsupportedMethod,
                closedReason);
            shearCenterZ = ComputedProperty<double>.Unavailable(
                CanonicalUnits.Length,
                SectionDiagnosticCodes.ClosedUnsupportedMethod,
                closedReason);

            diagnostics.Add(Diagnostic.Create(
                SectionDiagnosticCodes.ClosedWarpingAndShearCenterUnavailable,
                DiagnosticSeverity.Info,
                AnalysisStage.SectionProperties,
                closedReason,
                entityId: mesh.SectionId));
        }
        else if ((topologyReport.DetectedTopology == SectionTopologyKind.Open ||
                  topologyReport.DetectedTopology == SectionTopologyKind.Branched) &&
                 topologyReport.ConnectedComponentCount == 1 &&
                 topologyReport.CycleRank == 0)
        {
            double jOpen = 0.0;
            for (int i = 0; i < stripCount; i++)
            {
                double t = thicknesses[i];
                jOpen += (lengths[i] * t * t * t) / 3.0;
            }

            torsionJ = ComputedProperty<double>.Available(
                ClampNonNegativeZero(jOpen),
                CanonicalUnits.TorsionConstant,
                SectionDiagnosticCodes.OpenTorsionMethod);

            ComputeOpenTreeShearCenterAndWarping(
                mesh,
                startIdx,
                endIdx,
                lengths,
                thicknesses,
                area,
                xc,
                zc,
                ixx,
                izz,
                ixz,
                i1,
                diagnostics,
                out double xs,
                out double zs,
                out double cw);

            shearCenterX = ComputedProperty<double>.Available(
                xs,
                CanonicalUnits.Length,
                SectionDiagnosticCodes.OpenVlasovMethod);
            shearCenterZ = ComputedProperty<double>.Available(
                zs,
                CanonicalUnits.Length,
                SectionDiagnosticCodes.OpenVlasovMethod);
            warpingCw = ComputedProperty<double>.Available(
                cw,
                CanonicalUnits.WarpingConstant,
                SectionDiagnosticCodes.OpenVlasovMethod);
        }
        else
        {
            string unsupportedReason =
                $"Torsion constant J, shear center (Xs, Zs), and warping constant Cw are unavailable for topology '{topologyReport.DetectedTopology}' (cycleRank={topologyReport.CycleRank}, components={topologyReport.ConnectedComponentCount}); thin-walled open-tree and single-cell closed formulas do not apply.";

            torsionJ = ComputedProperty<double>.Unavailable(
                CanonicalUnits.TorsionConstant,
                SectionDiagnosticCodes.UnsupportedTopologyMethod,
                unsupportedReason);
            warpingCw = ComputedProperty<double>.Unavailable(
                CanonicalUnits.WarpingConstant,
                SectionDiagnosticCodes.UnsupportedTopologyMethod,
                unsupportedReason);
            shearCenterX = ComputedProperty<double>.Unavailable(
                CanonicalUnits.Length,
                SectionDiagnosticCodes.UnsupportedTopologyMethod,
                unsupportedReason);
            shearCenterZ = ComputedProperty<double>.Unavailable(
                CanonicalUnits.Length,
                SectionDiagnosticCodes.UnsupportedTopologyMethod,
                unsupportedReason);

            diagnostics.Add(Diagnostic.Create(
                SectionDiagnosticCodes.UnsupportedTorsionWarpingTopology,
                DiagnosticSeverity.Warning,
                AnalysisStage.SectionProperties,
                unsupportedReason,
                entityId: mesh.SectionId,
                numericValue: topologyReport.CycleRank,
                unit: CanonicalUnits.Dimensionless));
        }

        var result = new SectionPropertiesResult(
            SectionId: mesh.SectionId,
            MeshContentHash: mesh.ContentHash,
            MethodName: SectionDiagnosticCodes.MethodName,
            MethodVersion: SectionDiagnosticCodes.MethodVersion,
            AreaMm2: area,
            CentroidXMm: xc,
            CentroidZMm: zc,
            IxxMm4: ixx,
            IzzMm4: izz,
            IxzMm4: ixz,
            PrincipalI1Mm4: i1,
            PrincipalI2Mm4: i2,
            PrincipalAxisAngleRad: principalAxisAngle,
            TorsionConstantJMm4: torsionJ,
            WarpingConstantCwMm6: warpingCw,
            ShearCenterXMm: shearCenterX,
            ShearCenterZMm: shearCenterZ,
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));

        return OperationResult<SectionPropertiesResult>.Succeeded(result, result.Diagnostics);
    }

    private static ComputedProperty<double> ComputeClosedSingleLoopTorsionJ(
        SectionMesh mesh,
        int[] startIdx,
        int[] endIdx,
        double[] lengths,
        double[] thicknesses,
        double xc,
        double zc)
    {
        int nodeCount = mesh.Nodes.Count;
        int stripCount = mesh.Strips.Count;

        // Build undirected adjacency so closed-loop J is invariant to strip ordering and individual strip reversal.
        var adjacency = new List<(int Neighbor, int StripIndex)>[nodeCount];
        for (int k = 0; k < nodeCount; k++)
        {
            adjacency[k] = new List<(int, int)>(2);
        }

        double perimeterOverT = 0.0;
        for (int i = 0; i < stripCount; i++)
        {
            adjacency[startIdx[i]].Add((endIdx[i], i));
            adjacency[endIdx[i]].Add((startIdx[i], i));
            perimeterOverT += lengths[i] / thicknesses[i];
        }

        // Walk the single cycle once in a consistent direction and integrate signed double-area about centroid.
        double twiceSignedArea = 0.0;
        int prev = -1;
        int curr = 0;
        for (int step = 0; step < stripCount; step++)
        {
            (int n0, _) = adjacency[curr][0];
            (int n1, _) = adjacency[curr][1];
            int next = n0 == prev ? n1 : n0;

            double xu = mesh.Nodes[curr].XMm - xc;
            double zu = mesh.Nodes[curr].ZMm - zc;
            double xv = mesh.Nodes[next].XMm - xc;
            double zv = mesh.Nodes[next].ZMm - zc;
            twiceSignedArea += (xu * zv) - (xv * zu);

            prev = curr;
            curr = next;
        }

        double enclosedArea = 0.5 * Math.Abs(twiceSignedArea);
        if (enclosedArea <= 0.0 || !double.IsFinite(enclosedArea) || perimeterOverT <= 0.0)
        {
            return ComputedProperty<double>.Unavailable(
                CanonicalUnits.TorsionConstant,
                SectionDiagnosticCodes.ClosedTorsionMethod,
                "Enclosed midline loop area is degenerate (<= 0); Bredt-Batho torsion constant J cannot be computed.");
        }

        double jClosed = (4.0 * enclosedArea * enclosedArea) / perimeterOverT;
        return ComputedProperty<double>.Available(
            ClampNonNegativeZero(jClosed),
            CanonicalUnits.TorsionConstant,
            SectionDiagnosticCodes.ClosedTorsionMethod);
    }

    private static void ComputeOpenTreeShearCenterAndWarping(
        SectionMesh mesh,
        int[] startIdx,
        int[] endIdx,
        double[] lengths,
        double[] thicknesses,
        double area,
        double xc,
        double zc,
        double ixx,
        double izz,
        double ixz,
        double i1,
        List<Diagnostic> diagnostics,
        out double xs,
        out double zs,
        out double cw)
    {
        int nodeCount = mesh.Nodes.Count;
        int stripCount = mesh.Strips.Count;

        var adjacency = new List<(int Neighbor, int StripIndex)>[nodeCount];
        for (int k = 0; k < nodeCount; k++)
        {
            adjacency[k] = new List<(int, int)>();
        }

        for (int i = 0; i < stripCount; i++)
        {
            adjacency[startIdx[i]].Add((endIdx[i], i));
            adjacency[endIdx[i]].Add((startIdx[i], i));
        }

        // Pass 1: Sectorial coordinate w about centroid (xc, zc) via BFS spanning tree traversal.
        int root = startIdx[0];
        var visited = new bool[nodeCount];
        var w = new double[nodeCount];
        var queue = new Queue<int>(nodeCount);

        visited[root] = true;
        w[root] = 0.0;
        queue.Enqueue(root);

        double iwx = 0.0;
        double iwz = 0.0;

        while (queue.Count > 0)
        {
            int u = queue.Dequeue();
            double xu = mesh.Nodes[u].XMm - xc;
            double zu = mesh.Nodes[u].ZMm - zc;

            foreach ((int v, int stripIndex) in adjacency[u])
            {
                if (visited[v])
                {
                    continue;
                }

                double xv = mesh.Nodes[v].XMm - xc;
                double zv = mesh.Nodes[v].ZMm - zc;

                // Exact double-sectorial increment p * L = (x_u - xc)*(z_v - zc) - (x_v - xc)*(z_u - zc).
                double sectorialIncrement = (xu * zv) - (xv * zu);
                w[v] = w[u] + sectorialIncrement;
                visited[v] = true;
                queue.Enqueue(v);

                double ai = lengths[stripIndex] * thicknesses[stripIndex];
                double wu = w[u];
                double wv = w[v];

                iwx += (((wu * xu) + (wv * xv)) / 3.0 + ((wu * xv) + (wv * xu)) / 6.0) * ai;
                iwz += (((wu * zu) + (wv * zv)) / 3.0 + ((wu * zv) + (wv * zu)) / 6.0) * ai;
            }
        }

        double det = (ixx * izz) - (ixz * ixz);
        double detScale = i1 * i1;
        if (detScale > 0.0 && det > SectionDiagnosticCodes.DegenerateInertiaRelativeTolerance * detScale)
        {
            xs = (((izz * iwz) - (ixz * iwx)) / det) + xc;
            zs = (-((ixx * iwx) - (ixz * iwz)) / det) + zc;
        }
        else
        {
            xs = xc;
            zs = zc;
            diagnostics.Add(Diagnostic.Create(
                SectionDiagnosticCodes.DegenerateCollinearSection,
                DiagnosticSeverity.Info,
                AnalysisStage.SectionProperties,
                "Section midline is collinear (Ixx * Izz - Ixz^2 ≈ 0); shear center defaults to centroid (Xc, Zc) and primary warping Cw = 0.",
                entityId: mesh.SectionId,
                numericValue: det,
                unit: "mm^8"));
        }

        double charLength = Math.Sqrt(area);
        if (Math.Abs(xs / charLength) < SectionDiagnosticCodes.ZeroSnapTolerance)
        {
            xs = 0.0;
        }

        if (Math.Abs(zs / charLength) < SectionDiagnosticCodes.ZeroSnapTolerance)
        {
            zs = 0.0;
        }

        xs = NormalizeZero(xs);
        zs = NormalizeZero(zs);

        // Pass 2: Sectorial coordinate wo about shear center (xs, zs) and normalized unit warping wn.
        Array.Clear(visited);
        var wo = new double[nodeCount];
        visited[root] = true;
        wo[root] = 0.0;
        queue.Enqueue(root);

        double wnoMean = 0.0;

        while (queue.Count > 0)
        {
            int u = queue.Dequeue();
            double xu = mesh.Nodes[u].XMm - xs;
            double zu = mesh.Nodes[u].ZMm - zs;

            foreach ((int v, int stripIndex) in adjacency[u])
            {
                if (visited[v])
                {
                    continue;
                }

                double xv = mesh.Nodes[v].XMm - xs;
                double zv = mesh.Nodes[v].ZMm - zs;

                wo[v] = wo[u] + ((xu * zv) - (xv * zu));
                visited[v] = true;
                queue.Enqueue(v);

                double ai = lengths[stripIndex] * thicknesses[stripIndex];
                wnoMean += (0.5 * (wo[u] + wo[v]) * ai) / area;
            }
        }

        var wn = new double[nodeCount];
        for (int k = 0; k < nodeCount; k++)
        {
            wn[k] = wnoMean - wo[k];
        }

        double cwSum = 0.0;
        for (int i = 0; i < stripCount; i++)
        {
            double w1 = wn[startIdx[i]];
            double w2 = wn[endIdx[i]];
            double ai = lengths[i] * thicknesses[i];
            cwSum += (((w1 * w1) + (w1 * w2) + (w2 * w2)) / 3.0) * ai;
        }

        cw = ClampNonNegativeZero(cwSum);
    }

    private static OperationResult<SectionPropertiesResult> CreateCancelled(string sectionId)
        => OperationResult<SectionPropertiesResult>.Cancelled([
            Diagnostic.Create(
                SectionDiagnosticCodes.Cancelled,
                DiagnosticSeverity.Info,
                AnalysisStage.SectionProperties,
                "Section property calculation was cancelled.",
                entityId: sectionId)
        ]);

    private static double NormalizeZero(double value) => value == 0.0 ? 0.0 : value;

    private static double ClampNonNegativeZero(double value)
        => value <= 0.0 ? 0.0 : value;
}
