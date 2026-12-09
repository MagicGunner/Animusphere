using System.Numerics;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Modes.Scene;

public readonly record struct ModeRenderTriangle(
    int V0,
    int V1,
    int V2,
    int StripId,
    int StripIndex,
    string RegionId,
    SectionRegionKind RegionKind,
    int LongitudinalSegmentIndex);

public readonly record struct ModeRenderEdge(
    int V0,
    int V1,
    int StripId,
    bool IsStripBoundaryEdge);

public readonly record struct ModeRenderNodeMarker(
    int VertexIndex,
    int ExternalNodeId,
    int LongitudinalStationIndex,
    bool IsEndSectionNode);

public sealed record ModeRenderStripInfo(
    int StripIndex,
    int StripId,
    int StartNodeId,
    int EndNodeId,
    double ThicknessMm,
    string RegionId,
    SectionRegionKind RegionKind);

public sealed record ModeRenderSliceContour(
    double LongitudinalNormalizedXi,
    double YPositionMm,
    ModeRenderEdge[] Edges,
    Vector3[] ReferencePositions,
    Vector3[] NormalizedDisplacements);

/// <summary>
/// Immutable, renderer-ready 3D buckling mode scene built strictly from a single-source
/// <see cref="ResolvedEigenpair"/> and Task F <see cref="SampledModeMesh"/>.
/// Retains unscaled displacements and never mutates core mode data.
/// </summary>
public sealed class ModeRenderScene
{
    public required ResolvedEigenpair Eigenpair { get; init; }
    public required ModeSelectionKey SelectionKey { get; init; }
    public required ResultProvenanceDescriptor Provenance { get; init; }
    public required ModeClassificationStatus ClassificationStatus { get; init; }
    public required string ClassificationNotice { get; init; }
    public required bool IsLongitudinalDisplayReversed { get; init; }
    public CfsmModalGroup? DisplayedComponentGroup { get; init; }

    public required SectionMesh SectionMesh { get; init; }
    public required SampledModeMesh SampledMesh { get; init; }

    public required Vector3[] ReferencePositions { get; init; }
    public required Vector3[] UnscaledDisplacements { get; init; }
    public required Vector3[] NormalizedDisplacements { get; init; }
    public required float[] DisplacementMagnitudes { get; init; }
    public required float[] VertexLongitudinalXi { get; init; }
    public required float[] VertexTransverseEta { get; init; }

    public required ModeRenderTriangle[] Triangles { get; init; }
    public required ModeRenderEdge[] StripMeshEdges { get; init; }
    public required ModeRenderEdge[] FineMeshEdges { get; init; }
    public required ModeRenderEdge[] UndeformedOverlayEdges { get; init; }
    public required ModeRenderNodeMarker[] SectionNodeMarkers { get; init; }
    public required ModeRenderStripInfo[] Strips { get; init; }
    public required ModeRenderSliceContour[] AnalyticalSlices { get; init; }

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
