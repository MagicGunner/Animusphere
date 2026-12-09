using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.MatrixAssembly;

namespace Animusphere.Cufsm.Geometry;

/// <summary>
/// Primary domain entry point converting a <see cref="SectionDefinition"/> (preset template or manual custom mesh)
/// into a validated, deterministic, immutable <see cref="SectionMesh"/>.
/// </summary>
public static class SectionMeshBuilder
{
    /// <summary>Counts DOFs for the selected terms using assembly's nodal reduction, without allocating stiffness matrices.</summary>
    public static (int NodeCount, int TotalDofCount, int ReducedOrder) CountDegreesOfFreedom(
        SectionMesh mesh, IReadOnlyList<int> longitudinalTerms)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var dofs = DofMap.Create(mesh.Nodes.Select(node => node.Id).ToArray(), longitudinalTerms);
        var reduction = DofReductionMap.FromMeshNodalFixities(mesh, dofs);
        return (mesh.Nodes.Count, reduction.TotalDofCount, reduction.FreeDofCount);
    }

    public static OperationResult<SectionMesh> BuildMesh(
        SectionDefinition definition,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (cancellationToken.IsCancellationRequested)
        {
            return OperationResult<SectionMesh>.Cancelled([
                Diagnostic.Create(
                    GeometryDiagnosticCodes.Cancelled,
                    DiagnosticSeverity.Info,
                    AnalysisStage.Geometry,
                    "Section mesh generation was cancelled before completion.",
                    entityId: definition.Id)
            ]);
        }

        try
        {
            return definition.SourceKind switch
            {
                SectionGeometrySourceKind.PresetTemplate => BuildFromPreset(definition, cancellationToken),
                SectionGeometrySourceKind.CustomManualMesh => BuildFromCustom(definition, definition.CustomDefinition, cancellationToken),
                SectionGeometrySourceKind.CustomPlateLayout => BuildFromPlateLayout(definition, cancellationToken),
                _ => OperationResult<SectionMesh>.Failed([
                    Diagnostic.Create(
                        GeometryDiagnosticCodes.UnsupportedSourceKind,
                        DiagnosticSeverity.Error,
                        AnalysisStage.Geometry,
                        $"Unsupported section geometry source kind '{definition.SourceKind}'.",
                        entityId: definition.Id)
                ])
            };
        }
        catch (OperationCanceledException)
        {
            return OperationResult<SectionMesh>.Cancelled([
                Diagnostic.Create(
                    GeometryDiagnosticCodes.Cancelled,
                    DiagnosticSeverity.Info,
                    AnalysisStage.Geometry,
                    "Section mesh generation was cancelled.",
                    entityId: definition.Id)
            ]);
        }
    }

    /// <summary>
    /// Computes a deterministic SHA-256 hex digest over the canonical ordered mesh content.
    /// </summary>
    public static string ComputeContentHash(
        string sectionId,
        SectionGeometrySourceKind sourceKind,
        SectionTopologyKind topologyKind,
        string? templateVersion,
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips)
    {
        ArgumentNullException.ThrowIfNull(sectionId);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(strips);

        var sb = new StringBuilder(capacity: 256 + (nodes.Count * 48) + (strips.Count * 64));
        bool isPlateLayout = sourceKind == SectionGeometrySourceKind.CustomPlateLayout;
        sb.Append(isPlateLayout ? "animusphere-section-plates-v1\n" : "animusphere-section-mesh-v1\n");
        string EncodeText(string value) => isPlateLayout ? Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) : value;
        sb.Append(EncodeText(sectionId)).Append('|')
          .Append((int)sourceKind).Append('|')
          .Append((int)topologyKind).Append('|')
          .Append(templateVersion ?? string.Empty).Append('\n');

        sb.Append("NODES:").Append(nodes.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
        for (int i = 0; i < nodes.Count; i++)
        {
            SectionNode n = nodes[i];
            sb.Append(n.Id.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(DoubleBitsHex(n.XMm)).Append(',')
              .Append(DoubleBitsHex(n.ZMm)).Append(',')
              .Append(n.DofFlags.FreeU ? '1' : '0')
              .Append(n.DofFlags.FreeV ? '1' : '0')
              .Append(n.DofFlags.FreeW ? '1' : '0')
              .Append(n.DofFlags.FreeR ? '1' : '0')
              .Append('\n');
        }

        sb.Append("STRIPS:").Append(strips.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
        for (int i = 0; i < strips.Count; i++)
        {
            SectionStrip s = strips[i];
            sb.Append(s.Id.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(s.StartNodeId.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(s.EndNodeId.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(DoubleBitsHex(s.ThicknessMm)).Append(',')
              .Append(EncodeText(s.MaterialId)).Append(',')
              .Append(EncodeText(s.RegionId)).Append(',')
              .Append((int)s.RegionKind).Append('\n');
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(sb.ToString());
        byte[] hash = SHA256.HashData(utf8);
        return Convert.ToHexStringLower(hash);
    }

    private static OperationResult<SectionMesh> BuildFromPreset(
        SectionDefinition definition,
        CancellationToken cancellationToken)
    {
        if (definition.PresetParameters is null)
        {
            return OperationResult<SectionMesh>.Failed([
                Diagnostic.Create(
                    GeometryDiagnosticCodes.MissingPresetParameters,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"SectionDefinition '{definition.Id}' specifies PresetTemplate source kind without PresetParameters.",
                    entityId: definition.Id)
            ]);
        }

        PresetSectionMeshGenerator.GeneratedPresetMesh generated =
            PresetSectionMeshGenerator.Generate(definition.PresetParameters, cancellationToken);

        var diagnostics = new List<Diagnostic>(generated.Diagnostics);
        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            return OperationResult<SectionMesh>.Failed(Array.AsReadOnly(diagnostics.ToArray()));
        }

        cancellationToken.ThrowIfCancellationRequested();

        SectionMeshTopologyReport report = SectionGeometryValidator.Analyze(
            generated.Nodes,
            generated.Strips,
            generated.TopologyKind);
        diagnostics.AddRange(report.Diagnostics);

        if (report.HasErrors)
        {
            return OperationResult<SectionMesh>.Failed(Array.AsReadOnly(diagnostics.ToArray()));
        }

        string hash = ComputeContentHash(
            definition.Id,
            SectionGeometrySourceKind.PresetTemplate,
            report.DetectedTopology,
            generated.TemplateVersion,
            generated.Nodes,
            generated.Strips);

        var mesh = new SectionMesh(
            sectionId: definition.Id,
            sourceKind: SectionGeometrySourceKind.PresetTemplate,
            topologyKind: report.DetectedTopology,
            nodes: generated.Nodes,
            strips: generated.Strips,
            templateVersion: generated.TemplateVersion,
            contentHash: hash);

        return OperationResult<SectionMesh>.Succeeded(mesh, Array.AsReadOnly(diagnostics.ToArray()));
    }

    private static OperationResult<SectionMesh> BuildFromPlateLayout(
        SectionDefinition definition,
        CancellationToken cancellationToken)
    {
        OperationResult<CustomSectionDefinition> generated =
            CustomPlateMesher.Subdivide(definition.PlateLayout!, cancellationToken);
        return generated.IsSuccess
            ? BuildFromCustom(definition, generated.Value, cancellationToken)
            : OperationResult<SectionMesh>.Failed(generated.Diagnostics);
    }

    private static OperationResult<SectionMesh> BuildFromCustom(
        SectionDefinition definition,
        CustomSectionDefinition? custom,
        CancellationToken cancellationToken)
    {
        if (custom is null)
        {
            return OperationResult<SectionMesh>.Failed([
                Diagnostic.Create(
                    GeometryDiagnosticCodes.MissingCustomDefinition,
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"SectionDefinition '{definition.Id}' specifies CustomManualMesh source kind without CustomDefinition.",
                    entityId: definition.Id)
            ]);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Normalize -0.0 coordinates while preserving exact values and IDs.
        var normalizedNodes = new SectionNode[custom.Nodes.Count];
        for (int i = 0; i < custom.Nodes.Count; i++)
        {
            SectionNode n = custom.Nodes[i];
            double nx = n.XMm == 0.0 ? 0.0 : n.XMm;
            double nz = n.ZMm == 0.0 ? 0.0 : n.ZMm;
            normalizedNodes[i] = new SectionNode(n.Id, nx, nz, n.DofFlags);
        }

        SectionMeshTopologyReport initialReport = SectionGeometryValidator.Analyze(
            normalizedNodes,
            custom.Strips,
            custom.DeclaredTopology);

        if (initialReport.HasErrors)
        {
            return OperationResult<SectionMesh>.Failed(initialReport.Diagnostics);
        }

        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<SectionNode> finalNodes;
        IReadOnlyList<SectionStrip> finalStrips;
        SectionMeshTopologyReport finalReport;

        if (custom.PreserveInputOrdering)
        {
            finalNodes = normalizedNodes;
            finalStrips = custom.Strips;
            finalReport = initialReport;
        }
        else
        {
            (finalNodes, finalStrips) = CanonicalizeCustomOrdering(
                normalizedNodes,
                custom.Strips,
                initialReport.DetectedTopology);

            finalReport = SectionGeometryValidator.Analyze(
                finalNodes,
                finalStrips,
                custom.DeclaredTopology);

            if (finalReport.HasErrors)
            {
                return OperationResult<SectionMesh>.Failed(finalReport.Diagnostics);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        string hash = ComputeContentHash(
            definition.Id,
            definition.SourceKind,
            finalReport.DetectedTopology,
            templateVersion: null,
            finalNodes,
            finalStrips);

        var mesh = new SectionMesh(
            sectionId: definition.Id,
            sourceKind: definition.SourceKind,
            topologyKind: finalReport.DetectedTopology,
            nodes: finalNodes,
            strips: finalStrips,
            templateVersion: null,
            contentHash: hash);

        return OperationResult<SectionMesh>.Succeeded(mesh, finalReport.Diagnostics);
    }

    private static (IReadOnlyList<SectionNode> Nodes, IReadOnlyList<SectionStrip> Strips) CanonicalizeCustomOrdering(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        SectionTopologyKind topology)
    {
        if (topology is not (SectionTopologyKind.Open or SectionTopologyKind.ClosedSingleLoop))
        {
            SectionNode[] sortedNodes = nodes.OrderBy(n => n.Id).ToArray();
            SectionStrip[] sortedStrips = strips.OrderBy(s => s.Id).ToArray();
            return (sortedNodes, sortedStrips);
        }

        var nodeById = new Dictionary<int, SectionNode>(nodes.Count);
        var adjacency = new Dictionary<int, List<(int NeighborId, SectionStrip Strip)>>(nodes.Count);
        foreach (SectionNode node in nodes)
        {
            nodeById.Add(node.Id, node);
            adjacency.Add(node.Id, new List<(int, SectionStrip)>());
        }

        foreach (SectionStrip strip in strips)
        {
            adjacency[strip.StartNodeId].Add((strip.EndNodeId, strip));
            adjacency[strip.EndNodeId].Add((strip.StartNodeId, strip));
        }

        int startNodeId;
        int firstNeighborId;

        if (topology == SectionTopologyKind.Open)
        {
            startNodeId = adjacency
                .Where(kv => kv.Value.Count == 1)
                .Select(kv => kv.Key)
                .Min();
            firstNeighborId = adjacency[startNodeId][0].NeighborId;
        }
        else
        {
            // ClosedSingleLoop: start at smallest node ID and choose CCW traversal if area is non-zero.
            startNodeId = nodeById.Keys.Min();
            List<(int NeighborId, SectionStrip Strip)> neighbors = adjacency[startNodeId];
            int candidateA = neighbors[0].NeighborId;
            int candidateB = neighbors[1].NeighborId;

            (List<SectionNode> walkNodesA, List<SectionStrip> walkStripsA) =
                WalkPath(startNodeId, candidateA, nodeById, adjacency, isClosed: true);

            double signedAreaA = ComputeSignedArea(walkNodesA);
            if (signedAreaA > GeometryDiagnosticCodes.GeometricToleranceMm * GeometryDiagnosticCodes.GeometricToleranceMm)
            {
                return (walkNodesA.ToArray(), walkStripsA.ToArray());
            }

            if (signedAreaA < -(GeometryDiagnosticCodes.GeometricToleranceMm * GeometryDiagnosticCodes.GeometricToleranceMm))
            {
                (List<SectionNode> walkNodesB, List<SectionStrip> walkStripsB) =
                    WalkPath(startNodeId, candidateB, nodeById, adjacency, isClosed: true);
                return (walkNodesB.ToArray(), walkStripsB.ToArray());
            }

            firstNeighborId = Math.Min(candidateA, candidateB);
        }

        (List<SectionNode> orderedNodes, List<SectionStrip> orderedStrips) =
            WalkPath(startNodeId, firstNeighborId, nodeById, adjacency, isClosed: topology == SectionTopologyKind.ClosedSingleLoop);

        return (orderedNodes.ToArray(), orderedStrips.ToArray());
    }

    private static (List<SectionNode> Nodes, List<SectionStrip> Strips) WalkPath(
        int startNodeId,
        int firstNeighborId,
        Dictionary<int, SectionNode> nodeById,
        Dictionary<int, List<(int NeighborId, SectionStrip Strip)>> adjacency,
        bool isClosed)
    {
        var orderedNodes = new List<SectionNode>(nodeById.Count) { nodeById[startNodeId] };
        var orderedStrips = new List<SectionStrip>(isClosed ? nodeById.Count : nodeById.Count - 1);

        int prevId = startNodeId;
        int currId = firstNeighborId;

        while (true)
        {
            SectionStrip strip = adjacency[prevId].First(e => e.NeighborId == currId).Strip;
            SectionStrip orientedStrip = strip.StartNodeId == prevId && strip.EndNodeId == currId
                ? strip
                : new SectionStrip(
                    strip.Id,
                    startNodeId: prevId,
                    endNodeId: currId,
                    strip.ThicknessMm,
                    strip.MaterialId,
                    strip.RegionId,
                    strip.RegionKind);

            orderedStrips.Add(orientedStrip);

            if (isClosed && currId == startNodeId)
            {
                break;
            }

            orderedNodes.Add(nodeById[currId]);

            List<(int NeighborId, SectionStrip Strip)> edges = adjacency[currId];
            if (!isClosed && edges.Count == 1)
            {
                break;
            }

            int nextId = edges[0].NeighborId == prevId ? edges[1].NeighborId : edges[0].NeighborId;
            prevId = currId;
            currId = nextId;
        }

        return (orderedNodes, orderedStrips);
    }

    private static double ComputeSignedArea(List<SectionNode> loopNodes)
    {
        double twiceArea = 0.0;
        for (int i = 0; i < loopNodes.Count; i++)
        {
            SectionNode a = loopNodes[i];
            SectionNode b = loopNodes[(i + 1) % loopNodes.Count];
            twiceArea += (a.XMm * b.ZMm) - (b.XMm * a.ZMm);
        }

        return 0.5 * twiceArea;
    }

    private static string DoubleBitsHex(double value)
    {
        double normalized = value == 0.0 ? 0.0 : value;
        long bits = BitConverter.DoubleToInt64Bits(normalized);
        return bits.ToString("X16", CultureInfo.InvariantCulture);
    }
}
