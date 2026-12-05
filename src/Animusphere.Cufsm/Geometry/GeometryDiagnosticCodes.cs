using Animusphere.Cufsm.Contracts;

namespace Animusphere.Cufsm.Geometry;

/// <summary>
/// Canonical diagnostic codes and tolerances emitted by <see cref="Animusphere.Cufsm.Geometry"/>.
/// </summary>
public static class GeometryDiagnosticCodes
{
    public const string MethodName = "Animusphere.Cufsm.Geometry.SectionMeshBuilder";
    public const string MethodVersion = "1.0.0";

    /// <summary>
    /// Spatial coincidence and segment-intersection tolerance in millimeters.
    /// </summary>
    public const double GeometricToleranceMm = 1e-9;

    /// <summary>
    /// Minimum admissible strip length in millimeters (delegated from <see cref="SectionMesh.MinimumStripLengthMm"/>).
    /// </summary>
    public const double MinimumStripLengthMm = SectionMesh.MinimumStripLengthMm;

    public const string Cancelled = "GEOM_CANCELLED";
    public const string UnsupportedSourceKind = "GEOM_UNSUPPORTED_SOURCE_KIND";
    public const string MissingPresetParameters = "GEOM_MISSING_PRESET_PARAMETERS";
    public const string MissingCustomDefinition = "GEOM_MISSING_CUSTOM_DEFINITION";
    public const string UnsupportedPresetKind = "GEOM_UNSUPPORTED_PRESET_KIND";

    public const string InvalidWallThickness = "GEOM_INVALID_WALL_THICKNESS";
    public const string InvalidCornerRadiusBasis = "GEOM_INVALID_CORNER_RADIUS_BASIS";
    public const string InvalidInnerCornerRadius = "GEOM_INVALID_INNER_CORNER_RADIUS";
    public const string InvalidMidlineCornerRadius = "GEOM_INVALID_MIDLINE_CORNER_RADIUS";
    public const string CornerSubdivisionsRequired = "GEOM_CORNER_SUBDIVISIONS_REQUIRED";
    public const string CornerSubdivisionsIgnoredForSharpCorner = "GEOM_CORNER_SUBDIVISIONS_IGNORED";
    public const string NonPositiveFlatLength = "GEOM_NON_POSITIVE_FLAT_LENGTH";
    public const string StripTooShort = "GEOM_STRIP_TOO_SHORT";
    public const string LipInterference = "GEOM_LIP_INTERFERENCE";
    public const string InvalidLipLength = "GEOM_INVALID_LIP_LENGTH";

    public const string CoincidentNodes = "GEOM_COINCIDENT_NODES";
    public const string DuplicateStripEdge = "GEOM_DUPLICATE_STRIP_EDGE";
    public const string IsolatedNode = "GEOM_ISOLATED_NODE";
    public const string DisconnectedMesh = "GEOM_DISCONNECTED_MESH";
    public const string StripIntersection = "GEOM_STRIP_INTERSECTION";
    public const string OverlappingStrips = "GEOM_OVERLAPPING_STRIPS";
    public const string BrokenClosedLoop = "GEOM_BROKEN_CLOSED_LOOP";
    public const string TopologyMismatch = "GEOM_TOPOLOGY_MISMATCH";
    public const string NonUniformStripOrientation = "GEOM_NON_UNIFORM_STRIP_ORIENTATION";
}
