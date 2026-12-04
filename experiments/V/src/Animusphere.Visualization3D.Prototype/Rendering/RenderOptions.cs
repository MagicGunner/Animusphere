namespace Animusphere.Visualization3D.Prototype.Rendering;

public enum SurfaceDisplayMode
{
    SolidWithMesh = 0,
    SolidOnly = 1,
    WireframeOnly = 2
}

public sealed record RenderOptions
{
    public SurfaceDisplayMode DisplayMode { get; init; } = SurfaceDisplayMode.SolidWithMesh;
    public ColorMapKind ColorMap { get; init; } = ColorMapKind.Turbo;
    public DisplacementComponent Component { get; init; } = DisplacementComponent.Magnitude;
    public float DeformationScale { get; init; } = 1.0f;
    public float AnimationFactor { get; init; } = 1.0f;
    public bool ShowUndeformedOverlay { get; init; } = true;
    public bool ShowSlicePlane { get; init; } = false;
    public float SliceRatioY { get; init; } = 0.5f;
    public bool ShowOrientationTriad { get; init; } = true;
    public bool EnableParallelRasterization { get; init; } = true;
    public bool EnableInteractiveHalfRes { get; init; } = false;
    public int SelectedStripId { get; init; } = -1;
}

public readonly record struct RenderStats(
    double TotalMs,
    double TransformMs,
    double SetupMs,
    double RasterMs,
    double OverlayMs,
    int InputTriangles,
    int VisibleTriangles,
    int ClippedTriangles,
    int RenderWidth,
    int RenderHeight,
    int ThreadCount);

public readonly record struct PickHitResult(
    bool Hit,
    int TriangleIndex,
    int StripId,
    int AxialSliceIndex,
    string RegionLabel,
    float RelativeDisplacement,
    float Depth);
