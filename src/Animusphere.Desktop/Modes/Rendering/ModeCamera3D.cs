using System.Numerics;
using Animusphere.Desktop.Modes.Scene;

namespace Animusphere.Desktop.Modes.Rendering;

public enum ModeProjectionKind
{
    Perspective = 0,
    Orthographic = 1
}

public enum ModeCameraPreset
{
    Isometric = 0,
    FrontSection = 1,
    SideElevation = 2,
    TopPlan = 3,
    CloseEndView = 4
}

public readonly record struct ModeCameraSnapshot(
    Vector3 Target,
    float YawRadians,
    float PitchRadians,
    float Distance,
    float FieldOfViewRadians,
    ModeProjectionKind Projection,
    float MinDistance,
    float MaxDistance);

/// <summary>
/// Right-handed engineering 3D orbit camera aligned with core coordinate convention:
/// cross-section in (X, Z) (+X right, +Z up when viewing from -Y toward +Y), member length along +Y.
/// </summary>
public sealed class ModeCamera3D
{
    public Vector3 Target { get; set; } = new(0f, 1500f, 0f);
    public float YawRadians { get; set; } = -0.82f;
    public float PitchRadians { get; set; } = 0.36f;
    public float Distance { get; set; } = 3600f;
    public float FieldOfViewRadians { get; set; } = MathF.PI * 38f / 180f;
    public ModeProjectionKind Projection { get; set; } = ModeProjectionKind.Perspective;

    public float MinDistance { get; set; } = 40f;
    public float MaxDistance { get; set; } = 50_000f;

    public Vector3 Position
    {
        get
        {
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
        farPlane = MathF.Max(nearPlane + 1000f, Distance * 12f + 25_000f);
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
        float worldHeightAtTarget = Projection == ModeProjectionKind.Perspective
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

    public void ResetView(ModeRenderScene scene)
    {
        Projection = ModeProjectionKind.Perspective;
        FitToScene(scene, ModeCameraPreset.Isometric);
    }

    public void FitToScene(ModeRenderScene scene, ModeCameraPreset preset = ModeCameraPreset.Isometric)
    {
        ArgumentNullException.ThrowIfNull(scene);

        Target = scene.BoundsCenter;
        float radius = MathF.Max(scene.BoundingRadius, 80f);
        MinDistance = MathF.Max(15f, scene.CharacteristicSectionSizeMm * 0.15f);
        MaxDistance = MathF.Max(25_000f, radius * 14f);

        switch (preset)
        {
            case ModeCameraPreset.Isometric:
                YawRadians = -0.82f;
                PitchRadians = 0.36f;
                Distance = radius * 2.15f;
                break;

            case ModeCameraPreset.FrontSection:
                YawRadians = 0f;
                PitchRadians = 0f;
                Distance = scene.MemberLengthMm * 0.65f + scene.CharacteristicSectionSizeMm * 2.3f;
                break;

            case ModeCameraPreset.SideElevation:
                YawRadians = MathF.PI * 0.5f;
                PitchRadians = 0.02f;
                Distance = radius * 2.35f;
                break;

            case ModeCameraPreset.TopPlan:
                YawRadians = 0f;
                PitchRadians = 1.50f;
                Distance = radius * 2.35f;
                break;

            case ModeCameraPreset.CloseEndView:
                Target = new Vector3(scene.BoundsCenter.X, scene.MemberLengthMm * 0.22f, scene.BoundsCenter.Z);
                YawRadians = -0.34f;
                PitchRadians = 0.22f;
                Distance = scene.CharacteristicSectionSizeMm * 5.2f;
                break;
        }
    }

    public ModeCameraSnapshot CaptureSnapshot() => new(
        Target,
        YawRadians,
        PitchRadians,
        Distance,
        FieldOfViewRadians,
        Projection,
        MinDistance,
        MaxDistance);

    public void RestoreSnapshot(ModeCameraSnapshot snapshot)
    {
        Target = snapshot.Target;
        YawRadians = snapshot.YawRadians;
        PitchRadians = snapshot.PitchRadians;
        Distance = snapshot.Distance;
        FieldOfViewRadians = snapshot.FieldOfViewRadians;
        Projection = snapshot.Projection;
        MinDistance = snapshot.MinDistance;
        MaxDistance = snapshot.MaxDistance;
    }
}
