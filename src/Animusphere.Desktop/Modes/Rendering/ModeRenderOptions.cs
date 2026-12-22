using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Modes.Rendering;

public enum ModeSurfaceDisplayMode
{
    SolidWithStripMesh = 0,
    SolidWithFineMesh = 1,
    SolidOnly = 2,
    WireframeOnly = 3
}

public sealed record ModeRenderOptions
{
    public ModeSurfaceDisplayMode DisplayMode { get; init; } = ModeSurfaceDisplayMode.SolidWithStripMesh;
    public ModeColorMapKind ColorMap { get; init; } = ModeColorMapKind.Turbo;
    public ModeDisplacementComponent Component { get; init; } = ModeDisplacementComponent.Magnitude;
    public float DeformationScale { get; init; } = 1.25f;

    /// <summary>
    /// Positive (+1) or negative (-1) visual buckling mode direction toggle.
    /// Never mutates underlying raw eigenvectors or core unscaled displacements.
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
    public bool UseLightBackground { get; init; }

    public int EffectiveDirectionSign => ModeDirectionSign < 0 ? -1 : 1;
}

public readonly record struct ModeRenderStats(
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

public readonly record struct ModePickHitResult(
    bool Hit,
    int TriangleIndex,
    int StripId,
    string RegionId,
    SectionRegionKind RegionKind,
    float LongitudinalXi,
    float TransverseEta,
    float RelativeDisplacementMagnitude,
    float Depth);
