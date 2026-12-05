namespace Animusphere.BucklingCurve.Prototype.Model;

/// <summary>Payload handed to a future 3D mode viewer when a plotted point is selected.</summary>
public sealed record ModeLinkRequest(
    string DatasetId,
    bool IsSynthetic,
    int ModeNumber,
    int PointIndex,
    LengthKind LengthKind,
    double LengthMm,
    double? LoadFactor,
    PointStatus Status,
    string? Note)
{
    /// <summary>Only Valid points can have a modal shape to show.</summary>
    public bool HasModeData => Status == PointStatus.Valid;
}

/// <summary>
/// Seam for the later 3D modal display. The plot calls this on every selection change
/// (null = selection cleared) and has no knowledge of the receiver.
/// </summary>
public interface IModeViewLink
{
    void OnPointSelected(ModeLinkRequest? request);
}

public sealed class NullModeViewLink : IModeViewLink
{
    public static NullModeViewLink Instance { get; } = new();

    public void OnPointSelected(ModeLinkRequest? request)
    {
    }
}
