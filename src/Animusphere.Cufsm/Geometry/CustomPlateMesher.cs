using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Geometry;

/// <summary>Deterministic uniform subdivision of straight thin-wall plate centerlines.</summary>
public static class CustomPlateMesher
{
    // The shared geometric intersection and coincidence checks are pairwise.
    public const int MaximumMeshStrips = 2048;
    public const string InvalidLayout = "GEOM_INVALID_PLATE_LAYOUT";
    public const string InvalidSubdivisionCount = "GEOM_INVALID_PLATE_SUBDIVISIONS";
    public const string MeshBudgetExceeded = "GEOM_PLATE_MESH_BUDGET_EXCEEDED";
    public const string InvalidMaterialId = "GEOM_INVALID_PLATE_MATERIAL_ID";

    /// <summary>Each plate's strips share this region ID, including after project reload.</summary>
    public static string GetPlateRegionId(int plateId) => $"plate/{plateId.ToString(CultureInfo.InvariantCulture)}";

    internal static OperationResult<CustomSectionDefinition> Subdivide(
        CustomPlateLayout layout,
        CancellationToken cancellationToken)
    {
        if (layout.Version != CustomPlateLayout.CurrentVersion ||
            !Enum.IsDefined(layout.DeclaredTopology) ||
            layout.Joints.Count < 2 || layout.Plates.Count == 0 ||
            layout.Joints.Any(joint => joint is null) || layout.Plates.Any(plate => plate is null))
        {
            return OperationResult<CustomSectionDefinition>.Failed([
                Error(InvalidLayout, "Provide a supported layout version and topology, at least two joints and at least one plate.")
            ]);
        }

        long stripCount = 0;
        var errors = new List<Diagnostic>();
        foreach (SectionPlate plate in layout.Plates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (plate.Subdivisions < 1)
            {
                errors.Add(Error(InvalidSubdivisionCount, "A plate requires at least one subdivision.", plate.Id));
            }

            if (!double.IsFinite(plate.ThicknessMm) || plate.ThicknessMm <= 0)
            {
                errors.Add(Error(GeometryDiagnosticCodes.InvalidWallThickness, "Plate thickness in mm must be finite and positive.", plate.Id));
            }

            if (string.IsNullOrWhiteSpace(plate.MaterialId))
            {
                errors.Add(Error(InvalidMaterialId, "Supply a nonempty material ID.", plate.Id));
            }

            stripCount += plate.Subdivisions;
        }

        if (errors.Count > 0)
        {
            return OperationResult<CustomSectionDefinition>.Failed(errors.AsReadOnly());
        }

        if (stripCount > MaximumMeshStrips || layout.Joints.Count > MaximumMeshStrips + 1)
        {
            return OperationResult<CustomSectionDefinition>.Failed([
                Error(MeshBudgetExceeded, $"A custom mesh supports at most {MaximumMeshStrips} strips and {MaximumMeshStrips + 1} joints.")
            ]);
        }

        SectionNode[] joints = layout.Joints.OrderBy(joint => joint.Id).ToArray();
        SectionPlate[] plates = layout.Plates.OrderBy(plate => plate.Id).ToArray();
        SectionStrip[] coarseStrips = plates.Select(plate => MakeStrip(plate, plate.Id, plate.StartNodeId, plate.EndNodeId)).ToArray();
        SectionMeshTopologyReport coarse = SectionGeometryValidator.Analyze(joints, coarseStrips, layout.DeclaredTopology);
        if (coarse.HasErrors)
        {
            return OperationResult<CustomSectionDefinition>.Failed(coarse.Diagnostics);
        }

        var jointsById = joints.ToDictionary(joint => joint.Id);
        var plateIds = plates.Select(plate => plate.Id).ToHashSet();
        var nodes = new List<SectionNode>(joints);
        var strips = new List<SectionStrip>((int)stripCount);
        int nextNodeId = 1;
        int nextStripId = 1;
        foreach (SectionPlate plate in plates)
        {
            SectionNode start = jointsById[plate.StartNodeId];
            SectionNode end = jointsById[plate.EndNodeId];
            int previousId = start.Id;
            for (int segment = 1; segment <= plate.Subdivisions; segment++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int nodeId = end.Id;
                if (segment < plate.Subdivisions)
                {
                    while (jointsById.ContainsKey(nextNodeId))
                    {
                        nextNodeId++;
                    }

                    nodeId = nextNodeId++;
                    double fraction = (double)segment / plate.Subdivisions;
                    nodes.Add(new SectionNode(nodeId,
                        double.Lerp(start.XMm, end.XMm, fraction),
                        double.Lerp(start.ZMm, end.ZMm, fraction)));
                }

                while (plateIds.Contains(nextStripId))
                {
                    nextStripId++;
                }

                int stripId = segment == 1 ? plate.Id : nextStripId++;
                strips.Add(MakeStrip(plate, stripId, previousId, nodeId));
                previousId = nodeId;
            }
        }

        return OperationResult<CustomSectionDefinition>.Succeeded(new CustomSectionDefinition(
            nodes, strips, coarse.DetectedTopology));
    }

    private static SectionStrip MakeStrip(SectionPlate plate, int id, int start, int end) =>
        new(id, start, end, plate.ThicknessMm, plate.MaterialId, plate.RegionId ?? GetPlateRegionId(plate.Id), plate.RegionKind);

    private static Diagnostic Error(string code, string reason, int? plateId = null) =>
        Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.Geometry, reason,
            entityId: plateId?.ToString(CultureInfo.InvariantCulture));
}
