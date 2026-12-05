using Animusphere.Cufsm.Contracts;

namespace Animusphere.ModePreview3D.Rendering;

public enum SurfaceDisplayMode
{
    SolidWithStripMesh = 0,
    SolidWithFineMesh = 1,
    SolidOnly = 2,
    WireframeOnly = 3
}

public sealed record RenderOptions
{
    public SurfaceDisplayMode DisplayMode { get; init; } = SurfaceDisplayMode.SolidWithStripMesh;
    public ColorMapKind ColorMap { get; init; } = ColorMapKind.Turbo;
    public DisplacementComponent Component { get; init; } = DisplacementComponent.Magnitude;
    public float DeformationScale { get; init; } = 1.0f;

    /// <summary>
    /// Positive (+1) or negative (-1) buckling mode sign toggle.
    /// Reverses visual deformation direction without mutating underlying raw eigenvectors.
    /// </summary>
    public int ModeDirectionSign { get; init; } = 1;

    /// <summary>
    /// Harmonic animation multiplier in [-1, +1] (1.0 when static).
    /// </summary>
    public float AnimationFactor { get; init; } = 1.0f;

    public bool ShowSectionNodes { get; init; } = true;
    public bool ShowUndeformedOverlay { get; init; } = true;
    public bool ShowSlicePlane { get; init; }
    public float SliceRatioY { get; init; } = 0.5f;
    public bool ShowOrientationTriad { get; init; } = true;
    public bool ShowWorldAxes { get; init; } = true;
    public bool EnableParallelRasterization { get; init; } = true;
    public bool EnableParallelTriangleSetup { get; init; } = true;
    public bool EnableInteractiveHalfRes { get; init; }
    public int SelectedStripId { get; init; } = -1;

    public int EffectiveDirectionSign => ModeDirectionSign < 0 ? -1 : 1;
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
    int RenderedNodes,
    int RenderedLines,
    int RenderWidth,
    int RenderHeight,
    int ThreadCount);

public readonly record struct PickHitResult(
    bool Hit,
    int TriangleIndex,
    int StripId,
    string RegionId,
    SectionRegionKind RegionKind,
    float LongitudinalXi,
    float TransverseEta,
    float RelativeDisplacementMagnitude,
    float Depth);
