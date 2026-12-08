namespace Animusphere.Cufsm.Contracts;

/// <summary>A directed straight plate centerline with thickness in mm and uniform subdivisions.</summary>
public sealed record SectionPlate(
    int Id,
    int StartNodeId,
    int EndNodeId,
    double ThicknessMm,
    string MaterialId,
    int Subdivisions = 1)
{
    public string? RegionId { get; init; }
    public SectionRegionKind RegionKind { get; init; } = SectionRegionKind.Custom;
}

/// <summary>Editable joints and plates before subdivision. Connections are explicit through shared node IDs.</summary>
public sealed record CustomPlateLayout
{
    public const string CurrentVersion = "1";

    public CustomPlateLayout(
        IReadOnlyList<SectionNode> joints,
        IReadOnlyList<SectionPlate> plates,
        SectionTopologyKind declaredTopology = SectionTopologyKind.Unknown,
        string version = CurrentVersion)
    {
        ArgumentNullException.ThrowIfNull(joints);
        ArgumentNullException.ThrowIfNull(plates);
        Joints = Array.AsReadOnly(joints.ToArray());
        Plates = Array.AsReadOnly(plates.ToArray());
        DeclaredTopology = declaredTopology;
        Version = version;
    }

    public IReadOnlyList<SectionNode> Joints { get; }
    public IReadOnlyList<SectionPlate> Plates { get; }
    public SectionTopologyKind DeclaredTopology { get; }
    public string Version { get; }
}
