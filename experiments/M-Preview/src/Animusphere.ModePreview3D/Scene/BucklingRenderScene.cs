using System.Numerics;
using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.Contracts;

namespace Animusphere.ModePreview3D.Scene;

public readonly record struct RenderTriangle(
    int V0,
    int V1,
    int V2,
    int StripId,
    int StripIndex,
    string RegionId,
    SectionRegionKind RegionKind,
    int LongitudinalSegmentIndex);

public readonly record struct RenderEdge(
    int V0,
    int V1,
    int StripId,
    bool IsStripBoundaryEdge);

public readonly record struct RenderNodeMarker(
    int VertexIndex,
    int ExternalNodeId,
    int LongitudinalStationIndex,
    bool IsEndSectionNode);

public sealed record RenderStripInfo(
    int StripIndex,
    int StripId,
    int StartNodeId,
    int EndNodeId,
    double ThicknessMm,
    string RegionId,
    SectionRegionKind RegionKind);

public sealed record RenderSliceContour(
    double LongitudinalNormalizedXi,
    double YPositionMm,
    RenderEdge[] Edges,
    Vector3[] ReferencePositions,
    Vector3[] NormalizedDisplacements);

/// <summary>
/// Immutable, renderer-ready 3D buckling mode scene built directly from Task D SectionMesh
/// and Task F SampledModeMesh. Retains unscaled displacement vectors and never mutates core mode data.
/// </summary>
public sealed class BucklingRenderScene
{
    public required ModePreviewProvenance Provenance { get; init; }
    public required SectionMesh SectionMesh { get; init; }
    public required SampledModeMesh SampledMesh { get; init; }

    public required Vector3[] ReferencePositions { get; init; }
    public required Vector3[] UnscaledDisplacements { get; init; }
    public required Vector3[] NormalizedDisplacements { get; init; }
    public required float[] DisplacementMagnitudes { get; init; }
    public required float[] VertexLongitudinalXi { get; init; }
    public required float[] VertexTransverseEta { get; init; }

    public required RenderTriangle[] Triangles { get; init; }
    public required RenderEdge[] StripMeshEdges { get; init; }
    public required RenderEdge[] FineMeshEdges { get; init; }
    public required RenderEdge[] UndeformedOverlayEdges { get; init; }
    public required RenderNodeMarker[] SectionNodeMarkers { get; init; }
    public required RenderStripInfo[] Strips { get; init; }
    public required RenderSliceContour[] AnalyticalSlices { get; init; }

    public required double MaxUnscaledDisplacement { get; init; }
    public required float VisualReferenceAmplitudeMm { get; init; }
    public required float MemberLengthMm { get; init; }
    public required float CharacteristicSectionSizeMm { get; init; }
    public required Vector3 BoundsMin { get; init; }
    public required Vector3 BoundsMax { get; init; }
    public required Vector3 BoundsCenter { get; init; }
    public required float BoundingRadius { get; init; }
    public required int LongitudinalStationCount { get; init; }
    public required int TransverseStationCount { get; init; }
    public required string RelativeModeShapeDisclaimer { get; init; }

    public int VertexCount => ReferencePositions.Length;
    public int TriangleCount => Triangles.Length;
    public int SectionNodeCount => SectionMesh.Nodes.Count;
    public int SectionStripCount => SectionMesh.Strips.Count;
    public bool IsClosedSection => SectionMesh.TopologyKind is SectionTopologyKind.ClosedSingleLoop or SectionTopologyKind.MultiCell;
}
