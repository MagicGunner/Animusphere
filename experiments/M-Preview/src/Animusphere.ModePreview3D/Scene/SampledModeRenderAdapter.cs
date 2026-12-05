using System.Numerics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Reconstruction;
using Animusphere.ModePreview3D.Contracts;

namespace Animusphere.ModePreview3D.Scene;

/// <summary>
/// Converts Task F <see cref="ModeShapeSampler"/> output (<see cref="SampledModeMesh"/>) and Task D
/// <see cref="SectionMesh"/> into a renderer-ready <see cref="BucklingRenderScene"/> without ever mutating
/// the raw eigenvector or core unscaled displacements.
/// </summary>
public static class SampledModeRenderAdapter
{
    public static BucklingRenderScene SampleAndBuild(
        ModePreviewInputPackage package,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);

        SampledModeMesh sampled = ModeShapeSampler.SampleMode(package.SamplingRequest, cancellationToken);
        if (package.ReverseLongitudinalDisplay)
        {
            sampled = ModeShapeSampler.ReverseLongitudinalDisplay(sampled);
        }

        return BuildFromSampledMesh(package.SectionMesh, sampled, package.Provenance);
    }

    public static BucklingRenderScene BuildFromSampledMesh(
        SectionMesh sectionMesh,
        SampledModeMesh sampledMesh,
        ModePreviewProvenance provenance)
    {
        ArgumentNullException.ThrowIfNull(sectionMesh);
        ArgumentNullException.ThrowIfNull(sampledMesh);
        ArgumentNullException.ThrowIfNull(provenance);

        int stripCount = sectionMesh.Strips.Count;
        int vertexCount = sampledMesh.Vertices.Count;
        int triangleCount = sampledMesh.Triangles.Count;

        if (stripCount <= 0 || vertexCount <= 0 || triangleCount <= 0)
        {
            throw new ArgumentException("SampledModeMesh must contain at least one strip, vertex, and triangle.", nameof(sampledMesh));
        }

        int verticesPerStrip = vertexCount / stripCount;
        int trianglesPerStrip = triangleCount / stripCount;

        // Recover (longStations, transStations) deterministically from Task F strip-ordered vertex layout.
        // ModeShapeSampler writes vertices per strip in row-major order: i in [0..longStations-1], j in [0..transStations-1].
        int transStations = DetectTransverseStationCount(sampledMesh.Vertices, verticesPerStrip);
        int longStations = verticesPerStrip / transStations;
        if (longStations < 2 || transStations < 2 || longStations * transStations != verticesPerStrip)
        {
            throw new InvalidOperationException(
                $"Unexpected Task F vertex grid layout: verticesPerStrip={verticesPerStrip}, transStations={transStations}, longStations={longStations}.");
        }

        int longSegments = longStations - 1;
        int transSegments = transStations - 1;

        var refPositions = new Vector3[vertexCount];
        var unscaledDisp = new Vector3[vertexCount];
        var normalizedDisp = new Vector3[vertexCount];
        var magnitudes = new float[vertexCount];
        var xiArray = new float[vertexCount];
        var etaArray = new float[vertexCount];

        Vector3 minPt = new(float.PositiveInfinity);
        Vector3 maxPt = new(float.NegativeInfinity);
        double maxMag = 0.0;

        for (int i = 0; i < vertexCount; i++)
        {
            SampledModeVertex v = sampledMesh.Vertices[i];
            var p = new Vector3((float)v.ReferencePositionMm.XMm, (float)v.ReferencePositionMm.YMm, (float)v.ReferencePositionMm.ZMm);
            refPositions[i] = p;
            minPt = Vector3.Min(minPt, p);
            maxPt = Vector3.Max(maxPt, p);

            double dx = v.UnscaledDisplacement.X;
            double dy = v.UnscaledDisplacement.Y;
            double dz = v.UnscaledDisplacement.Z;
            unscaledDisp[i] = new Vector3((float)dx, (float)dy, (float)dz);

            double mag = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (mag > maxMag)
            {
                maxMag = mag;
            }

            xiArray[i] = (float)v.LongitudinalNormalizedXi;
            etaArray[i] = (float)v.TransverseNormalizedEta;
        }

        double invMaxMag = maxMag > 1e-15 ? 1.0 / maxMag : 0.0;
        for (int i = 0; i < vertexCount; i++)
        {
            SampledModeVertex v = sampledMesh.Vertices[i];
            double dx = v.UnscaledDisplacement.X * invMaxMag;
            double dy = v.UnscaledDisplacement.Y * invMaxMag;
            double dz = v.UnscaledDisplacement.Z * invMaxMag;
            normalizedDisp[i] = new Vector3((float)dx, (float)dy, (float)dz);
            magnitudes[i] = (float)Math.Clamp(Math.Sqrt(dx * dx + dy * dy + dz * dz), 0.0, 1.0);
        }

        float sizeX = maxPt.X - minPt.X;
        float sizeZ = maxPt.Z - minPt.Z;
        float charSectionSize = MathF.Max(10f, MathF.Max(sizeX, sizeZ));
        float visualRefAmpMm = charSectionSize * 0.16f;
        Vector3 center = (minPt + maxPt) * 0.5f;
        float boundingRadius = MathF.Max(charSectionSize, Vector3.Distance(minPt, maxPt) * 0.5f);

        // Strip metadata table
        var stripInfos = new RenderStripInfo[stripCount];
        var stripIdToIndex = new Dictionary<int, int>(stripCount);
        for (int s = 0; s < stripCount; s++)
        {
            SectionStrip strip = sectionMesh.Strips[s];
            stripIdToIndex[strip.Id] = s;
            stripInfos[s] = new RenderStripInfo(
                StripIndex: s,
                StripId: strip.Id,
                StartNodeId: strip.StartNodeId,
                EndNodeId: strip.EndNodeId,
                ThicknessMm: strip.ThicknessMm,
                RegionId: strip.RegionId,
                RegionKind: strip.RegionKind);
        }

        // Convert triangles preserving Task F indices & strip/region ownership
        var triangles = new RenderTriangle[triangleCount];
        int trisPerRow = transSegments * 2;
        for (int t = 0; t < triangleCount; t++)
        {
            SampledModeTriangle src = sampledMesh.Triangles[t];
            int stripIdx = stripIdToIndex.TryGetValue(src.StripId, out int idx) ? idx : t / Math.Max(1, trianglesPerStrip);
            int localTri = t % Math.Max(1, trianglesPerStrip);
            int longSeg = localTri / Math.Max(1, trisPerRow);
            SectionRegionKind regionKind = stripInfos[stripIdx].RegionKind;
            triangles[t] = new RenderTriangle(
                src.VertexIndex0,
                src.VertexIndex1,
                src.VertexIndex2,
                src.StripId,
                stripIdx,
                src.RegionId,
                regionKind,
                longSeg);
        }

        // Build wireframe edge sets:
        // 1) StripMeshEdges: CUFSM strip boundaries (eta=0 and eta=1 longitudinal lines + transverse strip rings at major stations)
        // 2) FineMeshEdges: full sampled quad grid edges (all longitudinal & transverse subdivisions)
        // 3) UndeformedOverlayEdges: clean ghost frame showing ends, key longitudinal ribs, and cross-section rings
        int stripRingStep = Math.Max(1, longSegments / 16);
        int fineLongStep = longSegments > 80 ? Math.Max(1, longSegments / 40) : 1;
        int overlayRingStep = Math.Max(1, longSegments / 6);

        var stripEdges = new List<RenderEdge>(stripCount * (longSegments * 2 + 24));
        var fineEdges = new List<RenderEdge>(stripCount * (longSegments * transStations + (longStations / fineLongStep + 1) * transSegments));
        var overlayEdges = new List<RenderEdge>(stripCount * (longSegments + 10));

        // Track longitudinal node edges already emitted on shared nodes so closed/open meshes don't draw duplicate seam lines
        var emittedLongitudinalNodeIds = new HashSet<int>();
        var emittedOverlayNodeIds = new HashSet<int>();

        for (int s = 0; s < stripCount; s++)
        {
            SectionStrip strip = sectionMesh.Strips[s];
            int stripBase = s * verticesPerStrip;

            bool emitStartLongitudinal = emittedLongitudinalNodeIds.Add(strip.StartNodeId);
            bool emitEndLongitudinal = emittedLongitudinalNodeIds.Add(strip.EndNodeId);
            bool emitStartOverlay = emittedOverlayNodeIds.Add(strip.StartNodeId);
            bool emitEndOverlay = emittedOverlayNodeIds.Add(strip.EndNodeId);

            // Longitudinal strip boundary edges (at CUFSM node lines eta = 0 and eta = 1)
            for (int i = 0; i < longSegments; i++)
            {
                int row0 = stripBase + i * transStations;
                int row1 = row0 + transStations;

                if (emitStartLongitudinal)
                {
                    stripEdges.Add(new RenderEdge(row0, row1, strip.Id, IsStripBoundaryEdge: true));
                }

                if (emitEndLongitudinal)
                {
                    stripEdges.Add(new RenderEdge(row0 + transSegments, row1 + transSegments, strip.Id, IsStripBoundaryEdge: true));
                }

                // Overlay longitudinal ribs at every CUFSM node (or sparser if very fine section mesh)
                if (emitStartOverlay && (stripCount <= 28 || (s % 2 == 0)))
                {
                    overlayEdges.Add(new RenderEdge(row0, row1, strip.Id, IsStripBoundaryEdge: true));
                }

                if (emitEndOverlay && (stripCount <= 28 || (s % 2 == 0)))
                {
                    overlayEdges.Add(new RenderEdge(row0 + transSegments, row1 + transSegments, strip.Id, IsStripBoundaryEdge: true));
                }
            }

            // Transverse strip edges along member stations
            for (int i = 0; i < longStations; i++)
            {
                int row = stripBase + i * transStations;
                bool isEnd = i == 0 || i == longSegments;

                if (isEnd || (i % stripRingStep) == 0)
                {
                    for (int j = 0; j < transSegments; j++)
                    {
                        stripEdges.Add(new RenderEdge(row + j, row + j + 1, strip.Id, IsStripBoundaryEdge: true));
                    }
                }

                if (isEnd || (i % overlayRingStep) == 0)
                {
                    // Connect strip endpoints directly for crisp undeformed reference ring
                    overlayEdges.Add(new RenderEdge(row, row + transSegments, strip.Id, IsStripBoundaryEdge: true));
                }
            }

            // Fine mesh edges (sub-strip Hermite discretization grid)
            for (int i = 0; i < longSegments; i++)
            {
                int row0 = stripBase + i * transStations;
                int row1 = row0 + transStations;
                for (int j = 0; j < transStations; j++)
                {
                    if (j == 0 && !emitStartLongitudinal) continue;
                    if (j == transSegments && !emitEndLongitudinal) continue;
                    fineEdges.Add(new RenderEdge(row0 + j, row1 + j, strip.Id, IsStripBoundaryEdge: j == 0 || j == transSegments));
                }
            }

            for (int i = 0; i < longStations; i += fineLongStep)
            {
                int row = stripBase + i * transStations;
                for (int j = 0; j < transSegments; j++)
                {
                    fineEdges.Add(new RenderEdge(row + j, row + j + 1, strip.Id, IsStripBoundaryEdge: i == 0 || i == longSegments));
                }
            }
            if ((longStations - 1) % fineLongStep != 0)
            {
                int lastRow = stripBase + longSegments * transStations;
                for (int j = 0; j < transSegments; j++)
                {
                    fineEdges.Add(new RenderEdge(lastRow + j, lastRow + j + 1, strip.Id, IsStripBoundaryEdge: true));
                }
            }
        }

        // Build CUFSM Section Node markers (unique external node IDs at ends & representative axial stations)
        var nodeFirstStripVertexOffset = new Dictionary<int, (int StripIndex, int LocalTransIndex)>(sectionMesh.Nodes.Count);
        for (int s = 0; s < stripCount; s++)
        {
            SectionStrip strip = sectionMesh.Strips[s];
            nodeFirstStripVertexOffset.TryAdd(strip.StartNodeId, (s, 0));
            nodeFirstStripVertexOffset.TryAdd(strip.EndNodeId, (s, transSegments));
        }

        int nodeStationStep = Math.Max(1, longSegments / 8);
        var stationIndices = new List<int> { 0 };
        for (int i = nodeStationStep; i < longSegments; i += nodeStationStep)
        {
            stationIndices.Add(i);
        }
        if (stationIndices[^1] != longSegments)
        {
            stationIndices.Add(longSegments);
        }

        var nodeMarkers = new List<RenderNodeMarker>(sectionMesh.Nodes.Count * stationIndices.Count);
        foreach (SectionNode node in sectionMesh.Nodes)
        {
            if (!nodeFirstStripVertexOffset.TryGetValue(node.Id, out var mapping))
            {
                continue;
            }

            int stripBase = mapping.StripIndex * verticesPerStrip;
            foreach (int station in stationIndices)
            {
                int vIdx = stripBase + station * transStations + mapping.LocalTransIndex;
                bool isEnd = station == 0 || station == longSegments;
                nodeMarkers.Add(new RenderNodeMarker(vIdx, node.Id, station, isEnd));
            }
        }

        // Convert analytical cross-section slices produced by Task F
        var slices = new RenderSliceContour[sampledMesh.CrossSectionSlices.Count];
        for (int sIdx = 0; sIdx < sampledMesh.CrossSectionSlices.Count; sIdx++)
        {
            SampledCrossSectionSlice srcSlice = sampledMesh.CrossSectionSlices[sIdx];
            int svCount = srcSlice.Vertices.Count;
            var sliceRef = new Vector3[svCount];
            var sliceNormDisp = new Vector3[svCount];
            var sliceEdges = new List<RenderEdge>(stripCount * transSegments);

            for (int v = 0; v < svCount; v++)
            {
                SampledModeVertex sv = srcSlice.Vertices[v];
                sliceRef[v] = new Vector3((float)sv.ReferencePositionMm.XMm, (float)sv.ReferencePositionMm.YMm, (float)sv.ReferencePositionMm.ZMm);
                sliceNormDisp[v] = new Vector3(
                    (float)(sv.UnscaledDisplacement.X * invMaxMag),
                    (float)(sv.UnscaledDisplacement.Y * invMaxMag),
                    (float)(sv.UnscaledDisplacement.Z * invMaxMag));
            }

            for (int s = 0; s < stripCount; s++)
            {
                int row = s * transStations;
                int stripId = sectionMesh.Strips[s].Id;
                for (int j = 0; j < transSegments; j++)
                {
                    if (row + j + 1 < svCount)
                    {
                        sliceEdges.Add(new RenderEdge(row + j, row + j + 1, stripId, IsStripBoundaryEdge: true));
                    }
                }
            }

            slices[sIdx] = new RenderSliceContour(
                srcSlice.LongitudinalNormalizedXi,
                srcSlice.YPositionMm,
                sliceEdges.ToArray(),
                sliceRef,
                sliceNormDisp);
        }

        return new BucklingRenderScene
        {
            Provenance = provenance,
            SectionMesh = sectionMesh,
            SampledMesh = sampledMesh,
            ReferencePositions = refPositions,
            UnscaledDisplacements = unscaledDisp,
            NormalizedDisplacements = normalizedDisp,
            DisplacementMagnitudes = magnitudes,
            VertexLongitudinalXi = xiArray,
            VertexTransverseEta = etaArray,
            Triangles = triangles,
            StripMeshEdges = stripEdges.ToArray(),
            FineMeshEdges = fineEdges.ToArray(),
            UndeformedOverlayEdges = overlayEdges.ToArray(),
            SectionNodeMarkers = nodeMarkers.ToArray(),
            Strips = stripInfos,
            AnalyticalSlices = slices,
            MaxUnscaledDisplacement = maxMag,
            VisualReferenceAmplitudeMm = visualRefAmpMm,
            MemberLengthMm = (float)sampledMesh.LengthMm,
            CharacteristicSectionSizeMm = charSectionSize,
            BoundsMin = minPt,
            BoundsMax = maxPt,
            BoundsCenter = center,
            BoundingRadius = boundingRadius,
            LongitudinalStationCount = longStations,
            TransverseStationCount = transStations,
            RelativeModeShapeDisclaimer = sampledMesh.RelativeModeShapeDisclaimer
        };
    }

    private static int DetectTransverseStationCount(IReadOnlyList<SampledModeVertex> vertices, int verticesPerStrip)
    {
        double firstXi = vertices[0].LongitudinalNormalizedXi;
        int count = 1;
        while (count < verticesPerStrip && Math.Abs(vertices[count].LongitudinalNormalizedXi - firstXi) <= 1e-12)
        {
            count++;
        }

        return count;
    }
}
