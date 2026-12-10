using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Active top-level modeling mode in the K1 desktop section editor.
/// </summary>
public enum SectionEditorMode
{
    OpenPreset = 0,
    ClosedPreset = 1,
    CustomSection = 2
}

/// <summary>
/// Interactive pointer tool on the 2D section &amp; plate-mesh canvas.
/// </summary>
public enum SectionCanvasTool
{
    Select = 0,
    AddNode = 1,
    AddStrip = 2,
    Delete = 3
}

/// <summary>
/// Draft node geometry rendered on the 2D canvas even when a custom mesh has validation errors.
/// </summary>
public sealed record SectionCanvasDraftNode(
    int NodeId,
    double XMm,
    double ZMm,
    NodeDofFlags DofFlags,
    bool IsSelected,
    bool HasError);

/// <summary>
/// Draft strip geometry rendered on the 2D canvas even when a custom mesh has validation errors.
/// </summary>
public sealed record SectionCanvasDraftStrip(
    int StripId,
    int StartNodeId,
    int EndNodeId,
    double ThicknessMm,
    SectionRegionKind RegionKind,
    string RegionId,
    bool IsSelected,
    bool HasError);

/// <summary>Desktop adapter for the existing Core section services.</summary>
public interface IK1SectionModelingPort
{
    OperationResult<SectionMesh> BuildMesh(
        SectionDefinition definition,
        CancellationToken cancellationToken = default);

    SectionMeshTopologyReport AnalyzeTopology(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        SectionTopologyKind declaredTopology = SectionTopologyKind.Unknown);

    OperationResult<SectionPropertiesResult> ComputeSectionProperties(SectionMesh mesh);

    OperationResult<ReferenceStressResult> BuildReferenceStress(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult properties);
}

public sealed class CoreBackedK1SectionModelingPort : IK1SectionModelingPort
{
    public OperationResult<SectionMesh> BuildMesh(
        SectionDefinition definition,
        CancellationToken cancellationToken = default)
        => SectionMeshBuilder.BuildMesh(definition, cancellationToken);

    public SectionMeshTopologyReport AnalyzeTopology(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        SectionTopologyKind declaredTopology = SectionTopologyKind.Unknown)
        => SectionGeometryValidator.Analyze(nodes, strips, declaredTopology);

    public OperationResult<SectionPropertiesResult> ComputeSectionProperties(SectionMesh mesh)
        => SectionPropertiesCalculator.ComputeProperties(mesh);

    public OperationResult<ReferenceStressResult> BuildReferenceStress(
        SectionMesh mesh,
        LoadingDefinition loading,
        SectionPropertiesResult properties)
        => ReferenceStressBuilder.BuildReferenceStress(mesh, loading, properties);
}
