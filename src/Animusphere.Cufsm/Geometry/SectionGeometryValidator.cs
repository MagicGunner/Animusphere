using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Geometry;

/// <summary>
/// Geometric and topological summary produced by <see cref="SectionGeometryValidator"/>.
/// </summary>
public sealed record SectionMeshTopologyReport(
    SectionTopologyKind DetectedTopology,
    int NodeCount,
    int StripCount,
    int ConnectedComponentCount,
    int CycleRank,
    bool IsConsistentlyOriented,
    double? SignedLoopAreaMm2,
    bool? IsCounterClockwise,
    double MinStripLengthMm,
    double MaxStripLengthMm,
    double TotalMidlineLengthMm,
    double BoundingBoxMinXMm,
    double BoundingBoxMaxXMm,
    double BoundingBoxMinZMm,
    double BoundingBoxMaxZMm,
    IReadOnlyList<Diagnostic> Diagnostics)
{
    public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
}

/// <summary>
/// Validates thin-walled midline node-and-strip geometry for topological soundness,
/// seam closure, orientation consistency, coincident nodes, duplicate edges, and 2D self-intersections.
/// </summary>
public static class SectionGeometryValidator
{
    public static SectionMeshTopologyReport Analyze(SectionMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return Analyze(mesh.Nodes, mesh.Strips, mesh.TopologyKind);
    }

    public static SectionMeshTopologyReport Analyze(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        SectionTopologyKind declaredTopology = SectionTopologyKind.Unknown,
        double geometricToleranceMm = GeometryDiagnosticCodes.GeometricToleranceMm)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(strips);
        UnitConverter.RequirePositiveFinite(geometricToleranceMm, nameof(geometricToleranceMm));

        var diagnostics = new List<Diagnostic>();
        IReadOnlyList<Diagnostic> baseErrors = SectionMesh.ValidateTopology(nodes, strips);
        diagnostics.AddRange(baseErrors);

        double minX = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double minZ = double.PositiveInfinity;
        double maxZ = double.NegativeInfinity;

        for (int i = 0; i < nodes.Count; i++)
        {
            SectionNode n = nodes[i];
            if (n.XMm < minX) minX = n.XMm;
            if (n.XMm > maxX) maxX = n.XMm;
            if (n.ZMm < minZ) minZ = n.ZMm;
            if (n.ZMm > maxZ) maxZ = n.ZMm;
        }

        if (nodes.Count == 0)
        {
            minX = maxX = minZ = maxZ = 0.0;
        }

        // If base topology already failed (missing nodes, duplicate IDs, zero-length strips, etc.),
        // still run coincident-node check when feasible, then return early without indexing invalid maps.
        CheckCoincidentNodes(nodes, geometricToleranceMm, diagnostics);

        if (baseErrors.Count > 0)
        {
            return new SectionMeshTopologyReport(
                DetectedTopology: SectionTopologyKind.Unknown,
                NodeCount: nodes.Count,
                StripCount: strips.Count,
                ConnectedComponentCount: 0,
                CycleRank: 0,
                IsConsistentlyOriented: false,
                SignedLoopAreaMm2: null,
                IsCounterClockwise: null,
                MinStripLengthMm: 0.0,
                MaxStripLengthMm: 0.0,
                TotalMidlineLengthMm: 0.0,
                BoundingBoxMinXMm: minX,
                BoundingBoxMaxXMm: maxX,
                BoundingBoxMinZMm: minZ,
                BoundingBoxMaxZMm: maxZ,
                Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));
        }

        var nodeIndexById = new Dictionary<int, int>(nodes.Count);
        for (int i = 0; i < nodes.Count; i++)
        {
            nodeIndexById.Add(nodes[i].Id, i);
        }

        int nodeCount = nodes.Count;
        int stripCount = strips.Count;

        var startIndices = new int[stripCount];
        var endIndices = new int[stripCount];
        var stripLengths = new double[stripCount];
        var inDegree = new int[nodeCount];
        var outDegree = new int[nodeCount];
        var totalDegree = new int[nodeCount];
        var adjacency = new List<(int NeighborIndex, int StripIndex)>[nodeCount];
        for (int i = 0; i < nodeCount; i++)
        {
            adjacency[i] = new List<(int, int)>();
        }

        var seenUndirectedEdges = new Dictionary<(int Low, int High), int>(stripCount);
        double minLength = double.PositiveInfinity;
        double maxLength = 0.0;
        double totalLength = 0.0;

        for (int i = 0; i < stripCount; i++)
        {
            SectionStrip strip = strips[i];
            int u = nodeIndexById[strip.StartNodeId];
            int v = nodeIndexById[strip.EndNodeId];
            startIndices[i] = u;
            endIndices[i] = v;

            double length = double.Hypot(nodes[v].XMm - nodes[u].XMm, nodes[v].ZMm - nodes[u].ZMm);
            stripLengths[i] = length;
            if (length < minLength) minLength = length;
            if (length > maxLength) maxLength = length;
            totalLength += length;

            outDegree[u]++;
            inDegree[v]++;
            totalDegree[u]++;
            totalDegree[v]++;
            adjacency[u].Add((v, i));
            adjacency[v].Add((u, i));

            (int low, int high) edgeKey = u < v ? (u, v) : (v, u);
            if (seenUndirectedEdges.TryGetValue(edgeKey, out int firstStripId))
            {
                diagnostics.Add(Diagnostic.Create(
                    GeometryDiagnosticCodes.DuplicateStripEdge,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Strip '{strip.Id}' duplicates an existing strip edge (strip '{firstStripId}') between nodes '{nodes[edgeKey.low].Id}' and '{nodes[edgeKey.high].Id}'.",
                    entityId: strip.Id.ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                seenUndirectedEdges.Add(edgeKey, strip.Id);
            }
        }

        // Check isolated nodes
        for (int i = 0; i < nodeCount; i++)
        {
            if (totalDegree[i] == 0)
            {
                diagnostics.Add(Diagnostic.Create(
                    GeometryDiagnosticCodes.IsolatedNode,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Node '{nodes[i].Id}' is not connected to any strip.",
                    entityId: nodes[i].Id.ToString(CultureInfo.InvariantCulture)));
            }
        }

        // Connected components via BFS
        int componentCount = CountConnectedComponents(nodeCount, adjacency);
        if (componentCount > 1)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.DisconnectedMesh,
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                $"Section mesh consists of {componentCount} disconnected components; a single connected cross-section is required.",
                numericValue: componentCount,
                unit: CanonicalUnits.Dimensionless));
        }

        // Pairwise 2D strip intersection and collinear overlap check
        CheckStripIntersections(nodes, strips, startIndices, endIndices, stripLengths, geometricToleranceMm, diagnostics);

        // Classify graph topology
        int cycleRank = stripCount - nodeCount + componentCount;
        SectionTopologyKind detectedTopology = ClassifyTopology(
            nodeCount,
            stripCount,
            componentCount,
            cycleRank,
            totalDegree);

        // Validate against declared topology (detect broken closed loops and mismatches)
        if (declaredTopology != SectionTopologyKind.Unknown && detectedTopology != declaredTopology)
        {
            if (declaredTopology == SectionTopologyKind.ClosedSingleLoop)
            {
                diagnostics.Add(Diagnostic.Create(
                    GeometryDiagnosticCodes.BrokenClosedLoop,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Section declares ClosedSingleLoop topology, but detected topology is {detectedTopology} (nodes={nodeCount}, strips={stripCount}, components={componentCount}, cycleRank={cycleRank})."));
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(
                    GeometryDiagnosticCodes.TopologyMismatch,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Declared topology {declaredTopology} does not match detected topology {detectedTopology} (nodes={nodeCount}, strips={stripCount}, components={componentCount}, cycleRank={cycleRank})."));
            }
        }

        // Orientation consistency check for open chains and closed single loops
        bool isConsistentlyOriented = CheckOrientationConsistency(
            detectedTopology,
            nodeCount,
            inDegree,
            outDegree,
            totalDegree);

        if (detectedTopology is SectionTopologyKind.Open or SectionTopologyKind.ClosedSingleLoop && !isConsistentlyOriented)
        {
            diagnostics.Add(Diagnostic.Create(
                GeometryDiagnosticCodes.NonUniformStripOrientation,
                DiagnosticSeverity.Warning,
                AnalysisStage.Geometry,
                $"Strips in {detectedTopology} section do not follow a single consistent midline direction."));
        }

        // Compute signed loop area for ClosedSingleLoop
        double? signedLoopArea = null;
        bool? isCcw = null;
        if (detectedTopology == SectionTopologyKind.ClosedSingleLoop && componentCount == 1)
        {
            signedLoopArea = ComputeClosedLoopSignedArea(nodes, strips, startIndices, endIndices, adjacency, isConsistentlyOriented);
            if (signedLoopArea is double area && Math.Abs(area) > geometricToleranceMm * geometricToleranceMm)
            {
                isCcw = area > 0.0;
            }
        }

        return new SectionMeshTopologyReport(
            DetectedTopology: detectedTopology,
            NodeCount: nodeCount,
            StripCount: stripCount,
            ConnectedComponentCount: componentCount,
            CycleRank: cycleRank,
            IsConsistentlyOriented: isConsistentlyOriented,
            SignedLoopAreaMm2: signedLoopArea,
            IsCounterClockwise: isCcw,
            MinStripLengthMm: double.IsFinite(minLength) ? minLength : 0.0,
            MaxStripLengthMm: maxLength,
            TotalMidlineLengthMm: totalLength,
            BoundingBoxMinXMm: minX,
            BoundingBoxMaxXMm: maxX,
            BoundingBoxMinZMm: minZ,
            BoundingBoxMaxZMm: maxZ,
            Diagnostics: Array.AsReadOnly(diagnostics.ToArray()));
    }

    private static void CheckCoincidentNodes(
        IReadOnlyList<SectionNode> nodes,
        double toleranceMm,
        List<Diagnostic> diagnostics)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            SectionNode a = nodes[i];
            for (int j = i + 1; j < nodes.Count; j++)
            {
                SectionNode b = nodes[j];
                if (a.Id == b.Id)
                {
                    continue;
                }

                double dist = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm);
                if (dist <= toleranceMm)
                {
                    diagnostics.Add(Diagnostic.Create(
                        GeometryDiagnosticCodes.CoincidentNodes,
                        DiagnosticSeverity.Error,
                        AnalysisStage.Geometry,
                        $"Nodes '{a.Id}' and '{b.Id}' are spatially coincident (distance {dist:E3} mm <= {toleranceMm:E3} mm); shared joints or closed-loop seams must reuse a single node.",
                        entityId: $"{a.Id},{b.Id}",
                        numericValue: dist,
                        unit: CanonicalUnits.Length));
                }
            }
        }
    }

    private static int CountConnectedComponents(
        int nodeCount,
        List<(int NeighborIndex, int StripIndex)>[] adjacency)
    {
        var visited = new bool[nodeCount];
        var queue = new Queue<int>();
        int components = 0;

        for (int start = 0; start < nodeCount; start++)
        {
            if (visited[start])
            {
                continue;
            }

            components++;
            visited[start] = true;
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                foreach ((int neighbor, _) in adjacency[current])
                {
                    if (!visited[neighbor])
                    {
                        visited[neighbor] = true;
                        queue.Enqueue(neighbor);
                    }
                }
            }
        }

        return components;
    }

    private static SectionTopologyKind ClassifyTopology(
        int nodeCount,
        int stripCount,
        int componentCount,
        int cycleRank,
        int[] totalDegree)
    {
        if (componentCount != 1 || nodeCount < 2 || stripCount < 1)
        {
            return SectionTopologyKind.Unknown;
        }

        int degree1 = 0;
        int degree2 = 0;
        int degree3Plus = 0;

        for (int i = 0; i < nodeCount; i++)
        {
            int d = totalDegree[i];
            if (d == 1) degree1++;
            else if (d == 2) degree2++;
            else if (d >= 3) degree3Plus++;
            else return SectionTopologyKind.Unknown;
        }

        if (degree3Plus == 0 && degree1 == 2 && degree2 == nodeCount - 2 && cycleRank == 0)
        {
            return SectionTopologyKind.Open;
        }

        if (degree3Plus == 0 && degree1 == 0 && degree2 == nodeCount && cycleRank == 1)
        {
            return SectionTopologyKind.ClosedSingleLoop;
        }

        if (cycleRank >= 2)
        {
            return SectionTopologyKind.MultiCell;
        }

        if (degree3Plus > 0)
        {
            return SectionTopologyKind.Branched;
        }

        return SectionTopologyKind.Unknown;
    }

    private static bool CheckOrientationConsistency(
        SectionTopologyKind topology,
        int nodeCount,
        int[] inDegree,
        int[] outDegree,
        int[] totalDegree)
    {
        if (topology == SectionTopologyKind.ClosedSingleLoop)
        {
            for (int i = 0; i < nodeCount; i++)
            {
                if (inDegree[i] != 1 || outDegree[i] != 1)
                {
                    return false;
                }
            }

            return true;
        }

        if (topology == SectionTopologyKind.Open)
        {
            int sources = 0;
            int sinks = 0;
            for (int i = 0; i < nodeCount; i++)
            {
                if (totalDegree[i] == 2)
                {
                    if (inDegree[i] != 1 || outDegree[i] != 1)
                    {
                        return false;
                    }
                }
                else if (totalDegree[i] == 1)
                {
                    if (outDegree[i] == 1 && inDegree[i] == 0) sources++;
                    else if (inDegree[i] == 1 && outDegree[i] == 0) sinks++;
                    else return false;
                }
            }

            return sources == 1 && sinks == 1;
        }

        return true;
    }

    private static double ComputeClosedLoopSignedArea(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        int[] startIndices,
        int[] endIndices,
        List<(int NeighborIndex, int StripIndex)>[] adjacency,
        bool isConsistentlyOriented)
    {
        // If consistently oriented, sum x_i * z_j - x_j * z_i directly over all directed strips.
        if (isConsistentlyOriented)
        {
            double twiceArea = 0.0;
            for (int i = 0; i < strips.Count; i++)
            {
                SectionNode a = nodes[startIndices[i]];
                SectionNode b = nodes[endIndices[i]];
                twiceArea += (a.XMm * b.ZMm) - (b.XMm * a.ZMm);
            }

            return 0.5 * twiceArea;
        }

        // Otherwise walk the undirected cycle from node 0 to compute geometric loop area magnitude.
        double walkedTwiceArea = 0.0;
        int prev = -1;
        int curr = 0;
        for (int step = 0; step < nodes.Count; step++)
        {
            (int n0, _) = adjacency[curr][0];
            (int n1, _) = adjacency[curr][1];
            int next = n0 == prev ? n1 : n0;
            SectionNode a = nodes[curr];
            SectionNode b = nodes[next];
            walkedTwiceArea += (a.XMm * b.ZMm) - (b.XMm * a.ZMm);
            prev = curr;
            curr = next;
        }

        return 0.5 * walkedTwiceArea;
    }

    private static void CheckStripIntersections(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        int[] startIndices,
        int[] endIndices,
        double[] stripLengths,
        double toleranceMm,
        List<Diagnostic> diagnostics)
    {
        int stripCount = strips.Count;
        var minX = new double[stripCount];
        var maxX = new double[stripCount];
        var minZ = new double[stripCount];
        var maxZ = new double[stripCount];

        for (int i = 0; i < stripCount; i++)
        {
            SectionNode a = nodes[startIndices[i]];
            SectionNode b = nodes[endIndices[i]];
            minX[i] = Math.Min(a.XMm, b.XMm);
            maxX[i] = Math.Max(a.XMm, b.XMm);
            minZ[i] = Math.Min(a.ZMm, b.ZMm);
            maxZ[i] = Math.Max(a.ZMm, b.ZMm);
        }

        for (int i = 0; i < stripCount; i++)
        {
            int u1 = startIndices[i];
            int v1 = endIndices[i];
            SectionNode p1 = nodes[u1];
            SectionNode p2 = nodes[v1];

            for (int j = i + 1; j < stripCount; j++)
            {
                if (maxX[i] + toleranceMm < minX[j] ||
                    maxX[j] + toleranceMm < minX[i] ||
                    maxZ[i] + toleranceMm < minZ[j] ||
                    maxZ[j] + toleranceMm < minZ[i])
                {
                    continue;
                }

                int u2 = startIndices[j];
                int v2 = endIndices[j];

                // Both endpoints shared is already reported as DuplicateStripEdge.
                if ((u1 == u2 && v1 == v2) || (u1 == v2 && v1 == u2))
                {
                    continue;
                }

                // One shared endpoint: check collinear fold-back overlap.
                if (TryGetSharedEndpoint(u1, v1, u2, v2, out int shared, out int other1, out int other2))
                {
                    SectionNode sNode = nodes[shared];
                    SectionNode o1 = nodes[other1];
                    SectionNode o2 = nodes[other2];

                    double d1x = (o1.XMm - sNode.XMm) / stripLengths[i];
                    double d1z = (o1.ZMm - sNode.ZMm) / stripLengths[i];
                    double d2x = (o2.XMm - sNode.XMm) / stripLengths[j];
                    double d2z = (o2.ZMm - sNode.ZMm) / stripLengths[j];

                    double cross = Math.Abs((d1x * d2z) - (d1z * d2x));
                    double dot = (d1x * d2x) + (d1z * d2z);
                    double minLen = Math.Min(stripLengths[i], stripLengths[j]);

                    if (dot > 0.0 && (cross * minLen) <= toleranceMm)
                    {
                        diagnostics.Add(Diagnostic.Create(
                            GeometryDiagnosticCodes.OverlappingStrips,
                            DiagnosticSeverity.Error,
                            AnalysisStage.Geometry,
                            $"Strips '{strips[i].Id}' and '{strips[j].Id}' overlap collinearly from shared node '{sNode.Id}'.",
                            entityId: $"{strips[i].Id},{strips[j].Id}"));
                    }

                    continue;
                }

                SectionNode q1 = nodes[u2];
                SectionNode q2 = nodes[v2];
                if (SegmentsIntersectOrTouch(p1, p2, stripLengths[i], q1, q2, stripLengths[j], toleranceMm))
                {
                    diagnostics.Add(Diagnostic.Create(
                        GeometryDiagnosticCodes.StripIntersection,
                        DiagnosticSeverity.Error,
                        AnalysisStage.Geometry,
                        $"Strips '{strips[i].Id}' and '{strips[j].Id}' intersect or touch without sharing a joint node.",
                        entityId: $"{strips[i].Id},{strips[j].Id}"));
                }
            }
        }
    }

    private static bool TryGetSharedEndpoint(
        int u1,
        int v1,
        int u2,
        int v2,
        out int shared,
        out int other1,
        out int other2)
    {
        if (u1 == u2) { shared = u1; other1 = v1; other2 = v2; return true; }
        if (u1 == v2) { shared = u1; other1 = v1; other2 = u2; return true; }
        if (v1 == u2) { shared = v1; other1 = u1; other2 = v2; return true; }
        if (v1 == v2) { shared = v1; other1 = u1; other2 = u2; return true; }

        shared = other1 = other2 = -1;
        return false;
    }

    private static bool SegmentsIntersectOrTouch(
        SectionNode p1,
        SectionNode p2,
        double lenP,
        SectionNode q1,
        SectionNode q2,
        double lenQ,
        double toleranceMm)
    {
        double rx = p2.XMm - p1.XMm;
        double rz = p2.ZMm - p1.ZMm;
        double sx = q2.XMm - q1.XMm;
        double sz = q2.ZMm - q1.ZMm;

        // Signed perpendicular distances from endpoints of Q to line P
        double dq1 = (((q1.XMm - p1.XMm) * rz) - ((q1.ZMm - p1.ZMm) * rx)) / lenP;
        double dq2 = (((q2.XMm - p1.XMm) * rz) - ((q2.ZMm - p1.ZMm) * rx)) / lenP;

        // Signed perpendicular distances from endpoints of P to line Q
        double dp1 = (((p1.XMm - q1.XMm) * sz) - ((p1.ZMm - q1.ZMm) * sx)) / lenQ;
        double dp2 = (((p2.XMm - q1.XMm) * sz) - ((p2.ZMm - q1.ZMm) * sx)) / lenQ;

        bool qStraddlesP = (dq1 > toleranceMm && dq2 < -toleranceMm) || (dq1 < -toleranceMm && dq2 > toleranceMm);
        bool pStraddlesQ = (dp1 > toleranceMm && dp2 < -toleranceMm) || (dp1 < -toleranceMm && dp2 > toleranceMm);

        if (qStraddlesP && pStraddlesQ)
        {
            return true;
        }

        // Touching / collinear overlap checks: any endpoint lies within tolerance of the opposite segment.
        if (Math.Abs(dq1) <= toleranceMm && IsPointOnSegmentProjection(q1, p1, rx, rz, lenP, toleranceMm)) return true;
        if (Math.Abs(dq2) <= toleranceMm && IsPointOnSegmentProjection(q2, p1, rx, rz, lenP, toleranceMm)) return true;
        if (Math.Abs(dp1) <= toleranceMm && IsPointOnSegmentProjection(p1, q1, sx, sz, lenQ, toleranceMm)) return true;
        if (Math.Abs(dp2) <= toleranceMm && IsPointOnSegmentProjection(p2, q1, sx, sz, lenQ, toleranceMm)) return true;

        return false;
    }

    private static bool IsPointOnSegmentProjection(
        SectionNode pt,
        SectionNode segStart,
        double dx,
        double dz,
        double segLength,
        double toleranceMm)
    {
        double proj = (((pt.XMm - segStart.XMm) * dx) + ((pt.ZMm - segStart.ZMm) * dz)) / segLength;
        return proj >= -toleranceMm && proj <= segLength + toleranceMm;
    }
}
