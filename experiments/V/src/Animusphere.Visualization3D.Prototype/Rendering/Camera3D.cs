using System.Numerics;
using Animusphere.Visualization3D.Prototype.Models;

namespace Animusphere.Visualization3D.Prototype.Rendering;

public enum ProjectionKind
{
    Perspective = 0,
    Orthographic = 1
}

public enum CameraPreset
{
    Isometric = 0,
    FrontSection = 1,
    SideElevation = 2,
    TopPlan = 3,
    CloseEndView = 4
}

/// <summary>
/// Right-handed engineering 3D orbit camera aligned with docs/05-contracts.md:
/// Cross-section lies in (X, Z) (+X right, +Z up), member length runs along +Y.
/// </summary>
public sealed class Camera3D
{
    public Vector3 Target { get; set; } = new(0f, 1500f, 0f);
    public float YawRadians { get; set; } = -0.68f;
    public float PitchRadians { get; set; } = 0.34f;
    public float Distance { get; set; } = 3600f;
    public float FieldOfViewRadians { get; set; } = MathF.PI * 38f / 180f;
    public ProjectionKind Projection { get; set; } = ProjectionKind.Perspective;

    public float MinDistance { get; set; } = 60f;
    public float MaxDistance { get; set; } = 40_000f;

    public Vector3 Position
    {
        get
        {
            // Spherical orbit around Target with +Z world up.
            // Yaw = 0 puts camera at (0, -D, 0) looking along +Y (FrontSection view: +X right, +Z up).
            float cosPitch = MathF.Cos(PitchRadians);
            float sinPitch = MathF.Sin(PitchRadians);
            float sinYaw = MathF.Sin(YawRadians);
            float cosYaw = MathF.Cos(YawRadians);

            var offset = new Vector3(
                Distance * cosPitch * sinYaw,
                -Distance * cosPitch * cosYaw,
                Distance * sinPitch);

            return Target + offset;
        }
    }

    public void GetBasis(out Vector3 forward, out Vector3 right, out Vector3 up)
    {
        Vector3 pos = Position;
        forward = Vector3.Normalize(Target - pos);

        Vector3 worldUp = Vector3.UnitZ;
        if (MathF.Abs(Vector3.Dot(forward, worldUp)) > 0.995f)
        {
            worldUp = Vector3.UnitY;
        }

        right = Vector3.Normalize(Vector3.Cross(forward, worldUp));
        up = Vector3.Normalize(Vector3.Cross(right, forward));
    }

    /// <summary>
    /// Transforms a world-space point into right-handed camera view space
    /// (+X right, +Y up, -Z forward along viewing direction).
    /// </summary>
    public void BuildViewParameters(
        out Vector3 eye,
        out Vector3 right,
        out Vector3 up,
        out Vector3 forward,
        out float nearPlane,
        out float farPlane)
    {
        eye = Position;
        GetBasis(out forward, out right, out up);
        nearPlane = MathF.Max(1.0f, Distance * 0.004f);
        farPlane = MathF.Max(nearPlane + 1000f, Distance * 12f + 20_000f);
    }

    public void Orbit(float deltaPixelsX, float deltaPixelsY)
    {
        const float sensitivity = 0.0065f;
        YawRadians += deltaPixelsX * sensitivity;
        PitchRadians = Math.Clamp(PitchRadians + deltaPixelsY * sensitivity, -1.52f, 1.52f);
    }

    public void Pan(float deltaPixelsX, float deltaPixelsY, int viewportWidth, int viewportHeight)
    {
        if (viewportHeight <= 0 || viewportWidth <= 0)
        {
            return;
        }

        GetBasis(out _, out Vector3 right, out Vector3 up);
        float worldHeightAtTarget = Projection == ProjectionKind.Perspective
            ? 2f * Distance * MathF.Tan(FieldOfViewRadians * 0.5f)
            : Distance * 0.9f;

        float unitsPerPixel = worldHeightAtTarget / viewportHeight;
        Target -= right * (deltaPixelsX * unitsPerPixel);
        Target += up * (deltaPixelsY * unitsPerPixel);
    }

    public void Zoom(float wheelSteps)
    {
        float factor = MathF.Pow(0.88f, wheelSteps);
        Distance = Math.Clamp(Distance * factor, MinDistance, MaxDistance);
    }

    public void FitToMesh(SyntheticMeshData mesh, CameraPreset preset = CameraPreset.Isometric)
    {
        Target = mesh.BoundsCenter;
        float radius = MathF.Max(mesh.BoundingRadius, 100f);
        MinDistance = MathF.Max(15f, mesh.CharacteristicSectionSizeMm * 0.15f);
        MaxDistance = MathF.Max(20_000f, radius * 14f);

        switch (preset)
        {
            case CameraPreset.Isometric:
                YawRadians = -0.82f;
                PitchRadians = 0.36f;
                Distance = radius * 2.15f;
                break;

            case CameraPreset.FrontSection:
                // Looking from -Y toward +Y (+X right, +Z up) per docs/05-contracts.md
                YawRadians = 0f;
                PitchRadians = 0f;
                Distance = mesh.MemberLengthMm * 0.65f + mesh.CharacteristicSectionSizeMm * 2.2f;
                break;

            case CameraPreset.SideElevation:
                YawRadians = MathF.PI * 0.5f;
                PitchRadians = 0.02f;
                Distance = radius * 2.35f;
                break;

            case CameraPreset.TopPlan:
                YawRadians = 0f;
                PitchRadians = 1.50f;
                Distance = radius * 2.35f;
                break;

            case CameraPreset.CloseEndView:
                // Close perspective near y=0 end to highlight cross-section depth occlusion & inner walls
                Target = new Vector3(0f, mesh.MemberLengthMm * 0.22f, 0f);
                YawRadians = -0.34f;
                PitchRadians = 0.22f;
                Distance = mesh.CharacteristicSectionSizeMm * 5.2f;
                break;
        }
    }

    public Camera3D Clone() => new()
    {
        Target = Target,
        YawRadians = YawRadians,
        PitchRadians = PitchRadians,
        Distance = Distance,
        FieldOfViewRadians = FieldOfViewRadians,
        Projection = Projection,
        MinDistance = MinDistance,
        MaxDistance = MaxDistance
    };
}
