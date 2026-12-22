using Animusphere.Cufsm.Engineering;

namespace Animusphere.Cufsm.Contracts;

public enum SectionGeometrySourceKind
{
    PresetTemplate = 0,

    /// <summary>
    /// Arbitrary ordered nodes and strips supplied directly to the core.
    /// Preserved in v1 core contracts even though v1 desktop exposes only preset section editors.
    /// </summary>
    CustomManualMesh = 1,

    /// <summary>Editable plate layout with mesh subdivisions specified per plate.</summary>
    CustomPlateLayout = 2
}

public enum PresetSectionKind
{
    Channel = 0,
    LippedChannel = 1,
    RectangularTube = 2,
    RoundedCornerSquareTube = 3,
    RegularOctagonalTube = 4,
    ChamferedOctagonalTube = 5
}

public enum CornerRadiusBasis
{
    OuterRadius = 0,
    MidlineRadius = 1
}

public enum SectionRegionKind
{
    Flat = 0,
    Corner = 1,
    Web = 2,
    Flange = 3,
    Lip = 4,
    Custom = 5
}

public enum SectionTopologyKind
{
    Unknown = 0,
    Open = 1,
    ClosedSingleLoop = 2,
    MultiCell = 3,
    Branched = 4
}

public readonly record struct NodeDofFlags(
    bool FreeU = true,
    bool FreeV = true,
    bool FreeW = true,
    bool FreeR = true)
{
    public static NodeDofFlags AllFree { get; } = new(true, true, true, true);
}

public sealed record SectionNode
{
    public SectionNode(int id, double xMm, double zMm, NodeDofFlags? dofFlags = null)
    {
        Id = id;
        XMm = UnitConverter.RequireFinite(xMm, nameof(xMm));
        ZMm = UnitConverter.RequireFinite(zMm, nameof(zMm));
        DofFlags = dofFlags ?? NodeDofFlags.AllFree;
    }

    public int Id { get; }
    public double XMm { get; }
    public double ZMm { get; }
    public NodeDofFlags DofFlags { get; }
}

public sealed record SectionStrip
{
    public SectionStrip(
        int id,
        int startNodeId,
        int endNodeId,
        double thicknessMm,
        string materialId,
        string regionId,
        SectionRegionKind regionKind = SectionRegionKind.Flat)
    {
        if (string.IsNullOrWhiteSpace(materialId))
        {
            throw new ArgumentException("Material ID must be non-empty.", nameof(materialId));
        }

        if (string.IsNullOrWhiteSpace(regionId))
        {
            throw new ArgumentException("Region ID must be non-empty.", nameof(regionId));
        }

        Id = id;
        StartNodeId = startNodeId;
        EndNodeId = endNodeId;
        ThicknessMm = UnitConverter.RequirePositiveFinite(thicknessMm, nameof(thicknessMm));
        MaterialId = materialId;
        RegionId = regionId;
        RegionKind = regionKind;
    }

    public int Id { get; }
    public int StartNodeId { get; }
    public int EndNodeId { get; }
    public double ThicknessMm { get; }
    public string MaterialId { get; }
    public string RegionId { get; }
    public SectionRegionKind RegionKind { get; }
}

public abstract record PresetSectionParameters
{
    protected PresetSectionParameters(
        PresetSectionKind presetKind,
        string templateVersion,
        double thicknessMm,
        string materialId,
        int straightSubdivisions,
        int cornerSubdivisions)
    {
        if (string.IsNullOrWhiteSpace(templateVersion))
        {
            throw new ArgumentException("Template version must be non-empty.", nameof(templateVersion));
        }

        if (string.IsNullOrWhiteSpace(materialId))
        {
            throw new ArgumentException("Material ID must be non-empty.", nameof(materialId));
        }

        if (straightSubdivisions < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(straightSubdivisions), straightSubdivisions, "Straight subdivisions must be >= 1.");
        }

        if (cornerSubdivisions < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerSubdivisions), cornerSubdivisions, "Corner subdivisions must be >= 0.");
        }

        PresetKind = presetKind;
        TemplateVersion = templateVersion;
        ThicknessMm = UnitConverter.RequirePositiveFinite(thicknessMm, nameof(thicknessMm));
        MaterialId = materialId;
        StraightSubdivisions = straightSubdivisions;
        CornerSubdivisions = cornerSubdivisions;
    }

    public PresetSectionKind PresetKind { get; }
    public string TemplateVersion { get; }
    public double ThicknessMm { get; }
    public string MaterialId { get; }
    private readonly IReadOnlyDictionary<string, int>? _regionSubdivisions;

    /// <summary>Overrides keyed by the template's ordinal strip region IDs. Omitted regions use the global counts.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, int>? RegionSubdivisions
    {
        get => _regionSubdivisions;
        init => _regionSubdivisions = value is { Count: > 0 }
            ? new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(
                new Dictionary<string, int>(value, StringComparer.Ordinal))
            : null;
    }

    public int StraightSubdivisions { get; }
    public int CornerSubdivisions { get; }
}

public sealed record ChannelSectionParameters : PresetSectionParameters
{
    public ChannelSectionParameters(
        double outerDepthMm,
        double outerFlangeWidthMm,
        double thicknessMm,
        string materialId,
        double outerCornerRadiusMm = 0.0,
        int straightSubdivisions = 4,
        int cornerSubdivisions = 0,
        string templateVersion = "1.0.0")
        : base(PresetSectionKind.Channel, templateVersion, thicknessMm, materialId, straightSubdivisions, cornerSubdivisions)
    {
        OuterDepthMm = UnitConverter.RequirePositiveFinite(outerDepthMm, nameof(outerDepthMm));
        OuterFlangeWidthMm = UnitConverter.RequirePositiveFinite(outerFlangeWidthMm, nameof(outerFlangeWidthMm));
        OuterCornerRadiusMm = UnitConverter.RequireFinite(outerCornerRadiusMm, nameof(outerCornerRadiusMm));
        if (OuterCornerRadiusMm < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(outerCornerRadiusMm), outerCornerRadiusMm, "Corner radius cannot be negative.");
        }
    }

    public double OuterDepthMm { get; }
    public double OuterFlangeWidthMm { get; }
    public double OuterCornerRadiusMm { get; }
}

public sealed record LippedChannelSectionParameters : PresetSectionParameters
{
    public LippedChannelSectionParameters(
        double outerDepthMm,
        double outerFlangeWidthMm,
        double outerLipLengthMm,
        double thicknessMm,
        string materialId,
        double outerCornerRadiusMm = 0.0,
        int straightSubdivisions = 4,
        int cornerSubdivisions = 0,
        string templateVersion = "1.0.0")
        : base(PresetSectionKind.LippedChannel, templateVersion, thicknessMm, materialId, straightSubdivisions, cornerSubdivisions)
    {
        OuterDepthMm = UnitConverter.RequirePositiveFinite(outerDepthMm, nameof(outerDepthMm));
        OuterFlangeWidthMm = UnitConverter.RequirePositiveFinite(outerFlangeWidthMm, nameof(outerFlangeWidthMm));
        OuterLipLengthMm = UnitConverter.RequirePositiveFinite(outerLipLengthMm, nameof(outerLipLengthMm));
        OuterCornerRadiusMm = UnitConverter.RequireFinite(outerCornerRadiusMm, nameof(outerCornerRadiusMm));
        if (OuterCornerRadiusMm < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(outerCornerRadiusMm), outerCornerRadiusMm, "Corner radius cannot be negative.");
        }
    }

    public double OuterDepthMm { get; }
    public double OuterFlangeWidthMm { get; }
    public double OuterLipLengthMm { get; }
    public double OuterCornerRadiusMm { get; }
}

public sealed record RectangularTubeSectionParameters : PresetSectionParameters
{
    public RectangularTubeSectionParameters(
        double outerWidthMm,
        double outerHeightMm,
        double thicknessMm,
        string materialId,
        double cornerRadiusMm = 0.0,
        CornerRadiusBasis cornerRadiusBasis = CornerRadiusBasis.OuterRadius,
        int straightSubdivisions = 4,
        int cornerSubdivisions = 0,
        string templateVersion = "1.0.0")
        : base(PresetSectionKind.RectangularTube, templateVersion, thicknessMm, materialId, straightSubdivisions, cornerSubdivisions)
    {
        OuterWidthMm = UnitConverter.RequirePositiveFinite(outerWidthMm, nameof(outerWidthMm));
        OuterHeightMm = UnitConverter.RequirePositiveFinite(outerHeightMm, nameof(outerHeightMm));
        CornerRadiusMm = UnitConverter.RequireFinite(cornerRadiusMm, nameof(cornerRadiusMm));
        if (CornerRadiusMm < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerRadiusMm), cornerRadiusMm, "Corner radius cannot be negative.");
        }

        CornerRadiusBasis = cornerRadiusBasis;
    }

    public double OuterWidthMm { get; }
    public double OuterHeightMm { get; }
    public double CornerRadiusMm { get; }
    public CornerRadiusBasis CornerRadiusBasis { get; }
}

/// <summary>Outer dimensions precede CCW rotation from +x towards +z. Ro = 0 selects ideal sharp corners.</summary>
public abstract record OctagonalTubeSectionParameters : PresetSectionParameters
{
    public const string Version = "octagon-1.0.0";

    private protected OctagonalTubeSectionParameters(
        PresetSectionKind kind, string templateVersion, double thicknessMm, string materialId,
        double outerCornerRadiusMm, double rotationDegrees, int straightSubdivisions, int cornerSubdivisions)
        : base(kind, templateVersion, thicknessMm, materialId, straightSubdivisions, cornerSubdivisions)
    {
        OuterCornerRadiusMm = UnitConverter.RequireFinite(outerCornerRadiusMm, nameof(outerCornerRadiusMm));
        ArgumentOutOfRangeException.ThrowIfNegative(outerCornerRadiusMm);
        RotationDegrees = UnitConverter.RequireFinite(rotationDegrees, nameof(rotationDegrees));
    }

    public double OuterCornerRadiusMm { get; }
    public double RotationDegrees { get; }

    /// <summary>
    /// Exact wall area (mm²) for valid dimensions: t times the continuous midline perimeter.
    /// Used for comparison only. FSM properties are based on the actual mesh chords.
    /// </summary>
    public abstract double AnalyticAreaMm2 { get; }

    // Every vertex removes setback * tan(turn / 2) from each adjacent outer edge.
    // For rounded sections a full turn of circular arcs completes the midline.
    internal double SetbackMm => OuterCornerRadiusMm == 0 ? ThicknessMm / 2 : OuterCornerRadiusMm;
    protected double MidlineArcLengthMm => Math.Tau * (SetbackMm - ThicknessMm / 2);
}

public sealed record RegularOctagonalTubeSectionParameters : OctagonalTubeSectionParameters
{
    internal const int SideCount = 8;

    public RegularOctagonalTubeSectionParameters(
        double outerAcrossFlatsMm,
        double thicknessMm,
        string materialId,
        double outerCornerRadiusMm = 6,
        double rotationDegrees = 0,
        int straightSubdivisions = 4,
        int cornerSubdivisions = 2,
        string templateVersion = Version)
        : base(PresetSectionKind.RegularOctagonalTube, templateVersion, thicknessMm, materialId,
            outerCornerRadiusMm, rotationDegrees, straightSubdivisions, cornerSubdivisions)
    {
        OuterAcrossFlatsMm = UnitConverter.RequirePositiveFinite(outerAcrossFlatsMm, nameof(outerAcrossFlatsMm));
    }

    public double OuterAcrossFlatsMm { get; }
    public override double AnalyticAreaMm2 => ThicknessMm *
        (SideCount * (OuterAcrossFlatsMm - 2 * SetbackMm) * Math.Tan(Math.PI / SideCount) + MidlineArcLengthMm);
}

public sealed record ChamferedOctagonalTubeSectionParameters : OctagonalTubeSectionParameters
{
    public ChamferedOctagonalTubeSectionParameters(
        double outerWidthMm,
        double outerHeightMm,
        double chamferXMm,
        double chamferYMm,
        double thicknessMm,
        string materialId,
        double outerCornerRadiusMm = 6,
        double rotationDegrees = 0,
        int straightSubdivisions = 4,
        int cornerSubdivisions = 2,
        string templateVersion = Version)
        : base(PresetSectionKind.ChamferedOctagonalTube, templateVersion, thicknessMm, materialId,
            outerCornerRadiusMm, rotationDegrees, straightSubdivisions, cornerSubdivisions)
    {
        OuterWidthMm = UnitConverter.RequirePositiveFinite(outerWidthMm, nameof(outerWidthMm));
        OuterHeightMm = UnitConverter.RequirePositiveFinite(outerHeightMm, nameof(outerHeightMm));
        ChamferXMm = UnitConverter.RequirePositiveFinite(chamferXMm, nameof(chamferXMm));
        ChamferYMm = UnitConverter.RequirePositiveFinite(chamferYMm, nameof(chamferYMm));
    }

    public double OuterWidthMm { get; }
    public double OuterHeightMm { get; }
    public double ChamferXMm { get; }
    public double ChamferYMm { get; }
    public override double AnalyticAreaMm2
    {
        get
        {
            double diagonal = double.Hypot(ChamferXMm, ChamferYMm);
            double outer = 2 * (OuterWidthMm - 2 * ChamferXMm + OuterHeightMm - 2 * ChamferYMm) + 4 * diagonal;
            double halfTurns = ChamferYMm / (diagonal + ChamferXMm) + ChamferXMm / (diagonal + ChamferYMm);
            return ThicknessMm * (outer - 8 * SetbackMm * halfTurns + MidlineArcLengthMm);
        }
    }
}

public sealed record RoundedCornerSquareTubeParameters : PresetSectionParameters
{
    public RoundedCornerSquareTubeParameters(
        double outerSideLengthMm,
        double cornerRadiusMm,
        double thicknessMm,
        string materialId,
        CornerRadiusBasis cornerRadiusBasis = CornerRadiusBasis.OuterRadius,
        int straightSubdivisions = 8,
        int cornerSubdivisions = 8,
        string templateVersion = "1.0.0")
        : base(PresetSectionKind.RoundedCornerSquareTube, templateVersion, thicknessMm, materialId, straightSubdivisions, cornerSubdivisions)
    {
        OuterSideLengthMm = UnitConverter.RequirePositiveFinite(outerSideLengthMm, nameof(outerSideLengthMm));
        CornerRadiusMm = UnitConverter.RequirePositiveFinite(cornerRadiusMm, nameof(cornerRadiusMm));
        CornerRadiusBasis = cornerRadiusBasis;

        if (cornerSubdivisions < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerSubdivisions), cornerSubdivisions, "Rounded-corner square tubes require at least 1 corner subdivision.");
        }

        if (thicknessMm >= outerSideLengthMm / 2.0)
        {
            throw new ArgumentOutOfRangeException(nameof(thicknessMm), thicknessMm, "Wall thickness must be less than half of outer side length.");
        }

        double outerRadius = cornerRadiusBasis == CornerRadiusBasis.OuterRadius
            ? cornerRadiusMm
            : cornerRadiusMm + (thicknessMm / 2.0);
        if (outerRadius > outerSideLengthMm / 2.0)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerRadiusMm), cornerRadiusMm, "Corner radius cannot exceed half of outer side length.");
        }
    }

    public double OuterSideLengthMm { get; }
    public double CornerRadiusMm { get; }
    public CornerRadiusBasis CornerRadiusBasis { get; }

    /// <summary>
    /// Creates standardized ST170x170 R40 geometry parameters using integer tenth-millimeter thickness index (20..60 => 2.0..6.0 mm)
    /// to avoid floating-point step drift during batch generation.
    /// </summary>
    public static RoundedCornerSquareTubeParameters CreateStandardSt170(
        int thicknessTenthsMm,
        string materialId,
        int straightSubdivisions = 8,
        int cornerSubdivisions = 8)
    {
        if (thicknessTenthsMm < 20 || thicknessTenthsMm > 60)
        {
            throw new ArgumentOutOfRangeException(nameof(thicknessTenthsMm), thicknessTenthsMm, "Standardized ST170 thickness index must be in [20, 60] (2.0 to 6.0 mm).");
        }

        return new RoundedCornerSquareTubeParameters(
            outerSideLengthMm: 170.0,
            cornerRadiusMm: 40.0,
            thicknessMm: thicknessTenthsMm / 10.0,
            materialId: materialId,
            cornerRadiusBasis: CornerRadiusBasis.OuterRadius,
            straightSubdivisions: straightSubdivisions,
            cornerSubdivisions: cornerSubdivisions);
    }
}

/// <summary>
/// Arbitrary manual midline node-and-strip definition. Preserves original node and strip ordering,
/// external IDs, and region tags so custom sections can be analyzed without modifying core contracts.
/// </summary>
public sealed record CustomSectionDefinition
{
    public CustomSectionDefinition(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        SectionTopologyKind declaredTopology = SectionTopologyKind.Unknown,
        bool preserveInputOrdering = true,
        string? sourceNote = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(strips);

        if (nodes.Count < 2)
        {
            throw new ArgumentException("Custom section requires at least 2 nodes.", nameof(nodes));
        }

        if (strips.Count < 1)
        {
            throw new ArgumentException("Custom section requires at least 1 strip.", nameof(strips));
        }

        Nodes = Array.AsReadOnly(nodes.ToArray());
        Strips = Array.AsReadOnly(strips.ToArray());
        DeclaredTopology = declaredTopology;
        PreserveInputOrdering = preserveInputOrdering;
        SourceNote = sourceNote;
    }

    public IReadOnlyList<SectionNode> Nodes { get; }
    public IReadOnlyList<SectionStrip> Strips { get; }
    public SectionTopologyKind DeclaredTopology { get; }
    public bool PreserveInputOrdering { get; }
    public string? SourceNote { get; }
}

public sealed record SectionDefinition
{
    private SectionDefinition(
        string id,
        string name,
        SectionGeometrySourceKind sourceKind,
        PresetSectionParameters? presetParameters,
        CustomSectionDefinition? customDefinition,
        string schemaVersion,
        string? notes,
        CustomPlateLayout? plateLayout = null)
    {
        PlateLayout = plateLayout;
        Id = id;
        Name = name;
        SourceKind = sourceKind;
        PresetParameters = presetParameters;
        CustomDefinition = customDefinition;
        SchemaVersion = schemaVersion;
        Notes = notes;
    }

    public string Id { get; }
    public string Name { get; }
    public SectionGeometrySourceKind SourceKind { get; }
    public PresetSectionParameters? PresetParameters { get; }
    public CustomSectionDefinition? CustomDefinition { get; }
    public CustomPlateLayout? PlateLayout { get; }
    public string SchemaVersion { get; }
    public string? Notes { get; }

    public static SectionDefinition FromPreset(
        string id,
        string name,
        PresetSectionParameters presetParameters,
        string? notes = null)
    {
        RequireNonEmpty(id, nameof(id));
        RequireNonEmpty(name, nameof(name));
        ArgumentNullException.ThrowIfNull(presetParameters);

        return new SectionDefinition(
            id,
            name,
            SectionGeometrySourceKind.PresetTemplate,
            presetParameters,
            customDefinition: null,
            ContractMetadata.ContractSchemaVersion,
            notes);
    }

    public static SectionDefinition FromCustomMesh(
        string id,
        string name,
        CustomSectionDefinition customDefinition,
        string? notes = null)
    {
        RequireNonEmpty(id, nameof(id));
        RequireNonEmpty(name, nameof(name));
        ArgumentNullException.ThrowIfNull(customDefinition);

        return new SectionDefinition(
            id,
            name,
            SectionGeometrySourceKind.CustomManualMesh,
            presetParameters: null,
            customDefinition,
            ContractMetadata.ContractSchemaVersion,
            notes);
    }

    public static SectionDefinition FromCustomPlates(
        string id,
        string name,
        CustomPlateLayout plateLayout,
        string? notes = null)
    {
        RequireNonEmpty(id, nameof(id));
        RequireNonEmpty(name, nameof(name));
        ArgumentNullException.ThrowIfNull(plateLayout);

        return new SectionDefinition(
            id, name, SectionGeometrySourceKind.CustomPlateLayout, presetParameters: null,
            customDefinition: null, ContractMetadata.ContractSchemaVersion, notes, plateLayout);
    }

    private static void RequireNonEmpty(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value cannot be null or whitespace.", paramName);
        }
    }
}

/// <summary>
/// Immutable discretized thin-walled midline strip mesh shared by properties, loading, assembly,
/// mode classification, and 3D reconstruction.
/// </summary>
public sealed record SectionMesh
{
    public const double MinimumStripLengthMm = 1e-12;

    public SectionMesh(
        string sectionId,
        SectionGeometrySourceKind sourceKind,
        SectionTopologyKind topologyKind,
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips,
        string? templateVersion = null,
        string? contentHash = null)
    {
        if (string.IsNullOrWhiteSpace(sectionId))
        {
            throw new ArgumentException("Section ID must be non-empty.", nameof(sectionId));
        }

        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(strips);

        SectionId = sectionId;
        SourceKind = sourceKind;
        TopologyKind = topologyKind;
        TemplateVersion = templateVersion;
        ContentHash = contentHash;
        Nodes = Array.AsReadOnly(nodes.ToArray());
        Strips = Array.AsReadOnly(strips.ToArray());

        IReadOnlyList<Diagnostic> errors = ValidateTopology(Nodes, Strips);
        if (errors.Count > 0)
        {
            throw new ArgumentException(
                $"Invalid SectionMesh '{sectionId}': {string.Join("; ", errors.Select(e => $"{e.Code}: {e.Reason}"))}",
                nameof(strips));
        }

        var nodeMap = new Dictionary<int, int>(Nodes.Count);
        for (int i = 0; i < Nodes.Count; i++)
        {
            nodeMap.Add(Nodes[i].Id, i);
        }

        var stripMap = new Dictionary<int, int>(Strips.Count);
        var cornerIds = new List<int>();
        for (int i = 0; i < Strips.Count; i++)
        {
            stripMap.Add(Strips[i].Id, i);
            if (Strips[i].RegionKind == SectionRegionKind.Corner)
            {
                cornerIds.Add(Strips[i].Id);
            }
        }

        ExternalNodeIdToIndex = new System.Collections.ObjectModel.ReadOnlyDictionary<int, int>(nodeMap);
        ExternalStripIdToIndex = new System.Collections.ObjectModel.ReadOnlyDictionary<int, int>(stripMap);
        CornerStripIds = Array.AsReadOnly(cornerIds.ToArray());
    }

    public string SectionId { get; }
    public SectionGeometrySourceKind SourceKind { get; }
    public SectionTopologyKind TopologyKind { get; }
    public string? TemplateVersion { get; }
    public string? ContentHash { get; }
    public IReadOnlyList<SectionNode> Nodes { get; }
    public IReadOnlyList<SectionStrip> Strips { get; }
    public IReadOnlyDictionary<int, int> ExternalNodeIdToIndex { get; }
    public IReadOnlyDictionary<int, int> ExternalStripIdToIndex { get; }
    public IReadOnlyList<int> CornerStripIds { get; }

    public static IReadOnlyList<Diagnostic> ValidateTopology(
        IReadOnlyList<SectionNode> nodes,
        IReadOnlyList<SectionStrip> strips)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(strips);

        var diagnostics = new List<Diagnostic>();

        if (nodes.Count < 2)
        {
            diagnostics.Add(Diagnostic.Create(
                "MESH_TOO_FEW_NODES",
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                "A section mesh must contain at least 2 nodes."));
        }

        if (strips.Count < 1)
        {
            diagnostics.Add(Diagnostic.Create(
                "MESH_TOO_FEW_STRIPS",
                DiagnosticSeverity.Error,
                AnalysisStage.Geometry,
                "A section mesh must contain at least 1 strip."));
        }

        var nodeById = new Dictionary<int, SectionNode>(nodes.Count);
        foreach (SectionNode node in nodes)
        {
            if (!nodeById.TryAdd(node.Id, node))
            {
                diagnostics.Add(Diagnostic.Create(
                    "MESH_DUPLICATE_NODE_ID",
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Duplicate node ID '{node.Id}' found in section mesh.",
                    entityId: node.Id.ToString()));
            }
        }

        var seenStrips = new HashSet<int>();
        foreach (SectionStrip strip in strips)
        {
            if (!seenStrips.Add(strip.Id))
            {
                diagnostics.Add(Diagnostic.Create(
                    "MESH_DUPLICATE_STRIP_ID",
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Duplicate strip ID '{strip.Id}' found in section mesh.",
                    entityId: strip.Id.ToString()));
            }

            if (strip.StartNodeId == strip.EndNodeId)
            {
                diagnostics.Add(Diagnostic.Create(
                    "MESH_DEGENERATE_STRIP_ENDPOINTS",
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Strip '{strip.Id}' references the same node '{strip.StartNodeId}' at both ends.",
                    entityId: strip.Id.ToString()));
                continue;
            }

            bool hasStart = nodeById.TryGetValue(strip.StartNodeId, out SectionNode? startNode);
            bool hasEnd = nodeById.TryGetValue(strip.EndNodeId, out SectionNode? endNode);

            if (!hasStart)
            {
                diagnostics.Add(Diagnostic.Create(
                    "MESH_MISSING_START_NODE",
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Strip '{strip.Id}' references unknown start node ID '{strip.StartNodeId}'.",
                    entityId: strip.Id.ToString()));
            }

            if (!hasEnd)
            {
                diagnostics.Add(Diagnostic.Create(
                    "MESH_MISSING_END_NODE",
                    DiagnosticSeverity.Error,
                    AnalysisStage.Geometry,
                    $"Strip '{strip.Id}' references unknown end node ID '{strip.EndNodeId}'.",
                    entityId: strip.Id.ToString()));
            }

            if (hasStart && hasEnd && startNode is not null && endNode is not null)
            {
                double dx = endNode.XMm - startNode.XMm;
                double dz = endNode.ZMm - startNode.ZMm;
                double length = double.Hypot(dx, dz);
                if (!double.IsFinite(length) || length <= MinimumStripLengthMm)
                {
                    diagnostics.Add(Diagnostic.Create(
                        "MESH_ZERO_LENGTH_STRIP",
                        DiagnosticSeverity.Error,
                        AnalysisStage.Geometry,
                        $"Strip '{strip.Id}' has zero or degenerate length.",
                        entityId: strip.Id.ToString(),
                        numericValue: double.IsFinite(length) ? length : null,
                        unit: CanonicalUnits.Length));
                }
            }
        }

        return diagnostics;
    }
}
