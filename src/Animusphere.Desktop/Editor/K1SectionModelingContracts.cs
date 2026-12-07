using System.Globalization;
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

/// <summary>
/// Single UI-preview mesh quality check item explicitly tagged as Mock until K1-Core delivers formal quality DTOs.
/// </summary>
public sealed record K1MockQualityCheckItem(
    string Code,
    string SeverityBadge,
    string Label,
    string Detail,
    bool IsMock = true)
{
    public string DisplayLine => $"[MOCK] [{SeverityBadge}] {Label}: {Detail}";
}

/// <summary>
/// Explicitly marked Mock mesh-quality preview placeholder for UI layout &amp; interaction
/// while awaiting K1-Core's formal mesh quality DTO and public interface.
/// Never represents verified K1-Core or K2-FSM engineering results.
/// </summary>
public sealed record K1MockMeshQualityPreview(
    bool IsMock,
    string SourceBadge,
    string OverallGrade,
    double? MaxToMinStripLengthRatio,
    double? MaxWidthToThicknessRatio,
    double? MinThicknessMm,
    double? MaxThicknessMm,
    string Disclaimer,
    IReadOnlyList<K1MockQualityCheckItem> Checks);

/// <summary>
/// Unified modeling preview snapshot keeping real Animusphere.Cufsm core outputs strictly separated
/// from Mock UI previews awaiting K1-Core contracts.
/// </summary>
public sealed record K1SectionPreviewSnapshot(
    SectionMesh? BuiltMesh,
    SectionMeshTopologyReport? TopologyReport,
    SectionPropertiesResult? Properties,
    ReferenceStressResult? ReferenceStress,
    IReadOnlyList<Diagnostic> CoreDiagnostics,
    K1MockMeshQualityPreview MockQualityPreview);

/// <summary>
/// Decoupled UI-to-Core section modeling port.
/// Real geometry generation, topology validation, midline properties, and reference stress
/// are delegated directly to <c>Animusphere.Cufsm</c>; K1-Core formal DTOs can replace
/// <see cref="BuildMockQualityPreview"/> once published without altering UI views or ViewModels.
/// </summary>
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

    K1MockMeshQualityPreview BuildMockQualityPreview(
        SectionMesh? mesh,
        SectionMeshTopologyReport? topology,
        IReadOnlyList<Diagnostic> diagnostics);
}

/// <summary>
/// Default adapter backed by existing <c>Animusphere.Cufsm</c> geometry/section/loading services,
/// plus an explicitly tagged Mock quality preview for K1-Core-pending UI slots.
/// </summary>
public sealed class CoreBackedK1SectionModelingPort : IK1SectionModelingPort
{
    public const string MockSourceBadge = "MOCK · Awaiting K1-Core DTO";

    public const string MockDisclaimerText =
        "[MOCK] Mesh quality indicators below are UI layout previews only, awaiting K1-Core formal DTO & public interface. " +
        "Core topology errors above come directly from SectionGeometryValidator; K2 FSM buckling remains locked.";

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

    public K1MockMeshQualityPreview BuildMockQualityPreview(
        SectionMesh? mesh,
        SectionMeshTopologyReport? topology,
        IReadOnlyList<Diagnostic> diagnostics)
    {
        var checks = new List<K1MockQualityCheckItem>();
        int errorCount = diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error);

        if (mesh is null || topology is null)
        {
            checks.Add(new K1MockQualityCheckItem(
                "MOCK_Q_BLOCKED",
                "BLOCKED",
                "Mesh Unavailable",
                $"{errorCount} error(s) prevented SectionMesh construction. Fix geometry/input errors first."));

            return new K1MockMeshQualityPreview(
                IsMock: true,
                SourceBadge: MockSourceBadge,
                OverallGrade: "MOCK · Blocked (Invalid Mesh)",
                MaxToMinStripLengthRatio: null,
                MaxWidthToThicknessRatio: null,
                MinThicknessMm: null,
                MaxThicknessMm: null,
                Disclaimer: MockDisclaimerText,
                Checks: Array.AsReadOnly(checks.ToArray()));
        }

        double? lengthRatio = topology.MinStripLengthMm > 0.0
            ? topology.MaxStripLengthMm / topology.MinStripLengthMm
            : null;

        double minT = double.PositiveInfinity;
        double maxT = 0.0;
        double maxBt = 0.0;

        foreach (SectionStrip strip in mesh.Strips)
        {
            if (strip.ThicknessMm < minT) minT = strip.ThicknessMm;
            if (strip.ThicknessMm > maxT) maxT = strip.ThicknessMm;

            if (mesh.ExternalNodeIdToIndex.TryGetValue(strip.StartNodeId, out int u) &&
                mesh.ExternalNodeIdToIndex.TryGetValue(strip.EndNodeId, out int v))
            {
                SectionNode a = mesh.Nodes[u];
                SectionNode b = mesh.Nodes[v];
                double len = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm);
                double bt = len / strip.ThicknessMm;
                if (double.IsFinite(bt) && bt > maxBt)
                {
                    maxBt = bt;
                }
            }
        }

        if (!double.IsFinite(minT)) minT = 0.0;

        bool hasLengthWarning = lengthRatio is double r && r > 8.0;
        bool hasSlenderWarning = maxBt > 40.0;
        bool hasCoarseWarning = mesh.Strips.Count < 4;

        checks.Add(new K1MockQualityCheckItem(
            "MOCK_Q_LEN_RATIO",
            hasLengthWarning ? "WARN" : "OK",
            "Strip Length Ratio (max/min)",
            lengthRatio is double lr
                ? $"{lr.ToString("F2", CultureInfo.InvariantCulture)} (min {topology.MinStripLengthMm.ToString("F2", CultureInfo.InvariantCulture)} mm, max {topology.MaxStripLengthMm.ToString("F2", CultureInfo.InvariantCulture)} mm)"
                : "n/a"));

        checks.Add(new K1MockQualityCheckItem(
            "MOCK_Q_SLENDERNESS",
            hasSlenderWarning ? "WARN" : "OK",
            "Max Strip Width/Thickness (b/t)",
            $"{maxBt.ToString("F1", CultureInfo.InvariantCulture)} (t in [{minT.ToString("F2", CultureInfo.InvariantCulture)}, {maxT.ToString("F2", CultureInfo.InvariantCulture)}] mm)"));

        checks.Add(new K1MockQualityCheckItem(
            "MOCK_Q_DENSITY",
            hasCoarseWarning ? "WARN" : "OK",
            "Discretization Density",
            $"{mesh.Nodes.Count} nodes, {mesh.Strips.Count} strips (corner strips: {mesh.CornerStripIds.Count})"));

        checks.Add(new K1MockQualityCheckItem(
            "MOCK_Q_K1CORE_DTO",
            "INFO",
            "K1-Core Contract Status",
            "Awaiting formal K1-Core quality & template DTO; current values are UI preview only."));

        string grade = errorCount > 0
            ? "MOCK · Errors Present"
            : hasLengthWarning || hasSlenderWarning || hasCoarseWarning
                ? "MOCK · Review Suggested"
                : "MOCK · Ready for K1-Core Check";

        return new K1MockMeshQualityPreview(
            IsMock: true,
            SourceBadge: MockSourceBadge,
            OverallGrade: grade,
            MaxToMinStripLengthRatio: lengthRatio,
            MaxWidthToThicknessRatio: maxBt,
            MinThicknessMm: minT,
            MaxThicknessMm: maxT,
            Disclaimer: MockDisclaimerText,
            Checks: Array.AsReadOnly(checks.ToArray()));
    }
}
