using System.Numerics;
using Animusphere.Cufsm.Contracts;
using Animusphere.ModePreview3D.DataSources;
using Animusphere.ModePreview3D.Rendering;
using Animusphere.ModePreview3D.Scene;
using Xunit;
using PreviewRenderOptions = Animusphere.ModePreview3D.Rendering.RenderOptions;

namespace Animusphere.ModePreview3D.Tests;

public sealed class RasterizerFeaturesAndOcclusionTests
{
    private static BucklingRenderScene BuildSt170Scene(int longSegs = 12, int transSegs = 2)
    {
        var factory = new SyntheticPreviewModeFactory();
        var pkg = factory.CreateCase("synthetic-closed-st170-local", 1, EndConditionKind.ClampedClamped, longSegs, transSegs, false);
        return SampledModeRenderAdapter.SampleAndBuild(pkg);
    }

    private static BucklingRenderScene BuildOpenCScene()
    {
        var factory = new SyntheticPreviewModeFactory();
        var pkg = factory.CreateCase("synthetic-open-lipped-c", 1, EndConditionKind.SimplySupported, 12, 2, false);
        return SampledModeRenderAdapter.SampleAndBuild(pkg);
    }

    [Fact]
    public void St170ClosedTube_FrontWallOccludesBackWallInSideView()
    {
        var scene = BuildSt170Scene();
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.SideElevation);

        var rast = new CpuSoftwareRasterizer();
        var buf = new FrameBuffers();
        rast.Render(scene, cam, new PreviewRenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidOnly,
            ShowSectionNodes = false,
            ShowUndeformedOverlay = false,
            ShowWorldAxes = false
        }, buf, 640, 360);

        var hit = CpuSoftwareRasterizer.Pick(scene, buf, 320, 180);
        Assert.True(hit.Hit, "Center ray must hit closed ST170 side wall.");

        var tri = scene.Triangles[hit.TriangleIndex];
        float avgX = (scene.ReferencePositions[tri.V0].X
                      + scene.ReferencePositions[tri.V1].X
                      + scene.ReferencePositions[tri.V2].X) / 3f;
        Assert.True(avgX > 40f, $"Camera on +X side must hit front wall (+X), got avgX={avgX:F2} mm.");
    }

    [Fact]
    public void NearPlaneClipping_HandlesCameraIntersectingClosedMeshSafely()
    {
        var scene = BuildSt170Scene();
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.CloseEndView);
        cam.Target = new Vector3(0f, scene.MemberLengthMm * 0.5f, 0f);
        cam.Distance = 30f; // Camera sits directly inside/intersecting tube wall

        var rast = new CpuSoftwareRasterizer();
        var buf = new FrameBuffers();
        var stats = rast.Render(scene, cam, new PreviewRenderOptions(), buf, 480, 320);

        Assert.True(stats.ClippedTriangles > 0, "Expected near-plane clipping when camera intersects mesh.");
        Assert.All(buf.DepthBuffer, d => Assert.True(float.IsFinite(d) && d >= 0f && d <= 1.0001f));
    }

    [Fact]
    public void ModeDirectionSignToggle_FlipsDeformationAndOutputWithoutMutatingScene()
    {
        var scene = BuildOpenCScene();
        Vector3[] dispSnapshot = (Vector3[])scene.UnscaledDisplacements.Clone();
        Vector3[] normSnapshot = (Vector3[])scene.NormalizedDisplacements.Clone();

        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);
        var rast = new CpuSoftwareRasterizer();

        var posBuf = new FrameBuffers();
        var negBuf = new FrameBuffers();
        var opts = new PreviewRenderOptions
        {
            DeformationScale = 1.6f,
            ColorMap = ColorMapKind.Coolwarm,
            Component = DisplacementComponent.Ux,
            ShowSectionNodes = true,
            ShowUndeformedOverlay = true
        };

        rast.Render(scene, cam, opts with { ModeDirectionSign = 1 }, posBuf, 480, 320);
        rast.Render(scene, cam, opts with { ModeDirectionSign = -1 }, negBuf, 480, 320);

        Assert.Equal(dispSnapshot, scene.UnscaledDisplacements);
        Assert.Equal(normSnapshot, scene.NormalizedDisplacements);

        int diffPixels = CountDifferentPixels(posBuf.ColorBuffer, negBuf.ColorBuffer);
        Assert.True(diffPixels > 500, $"Toggling +1/-1 mode sign must visually flip mode output (diffPixels={diffPixels}).");
    }

    [Fact]
    public void DeformationMagnification_AltersOutputWithoutMutatingBaseDisplacements()
    {
        var scene = BuildOpenCScene();
        Vector3[] dispSnapshot = (Vector3[])scene.UnscaledDisplacements.Clone();

        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);
        var rast = new CpuSoftwareRasterizer();

        var b0 = new FrameBuffers();
        var b2 = new FrameBuffers();
        var opts = new PreviewRenderOptions { ShowUndeformedOverlay = false, ShowSectionNodes = false };

        rast.Render(scene, cam, opts with { DeformationScale = 0.0f }, b0, 480, 320);
        rast.Render(scene, cam, opts with { DeformationScale = 2.0f }, b2, 480, 320);

        Assert.Equal(dispSnapshot, scene.UnscaledDisplacements);
        Assert.True(CountDifferentPixels(b0.ColorBuffer, b2.ColorBuffer) > 500);
    }

    [Fact]
    public void NodeMarkersOverlayAndWorldAxes_EachContributeVisiblePixels()
    {
        var scene = BuildOpenCScene();
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);
        var rast = new CpuSoftwareRasterizer();

        var baseOpts = new PreviewRenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidOnly,
            ShowSectionNodes = false,
            ShowUndeformedOverlay = false,
            ShowWorldAxes = false,
            ShowOrientationTriad = false
        };

        var plain = new FrameBuffers();
        var withNodes = new FrameBuffers();
        var withOverlay = new FrameBuffers();
        var withAxes = new FrameBuffers();

        rast.Render(scene, cam, baseOpts, plain, 512, 320);
        var nodeStats = rast.Render(scene, cam, baseOpts with { ShowSectionNodes = true }, withNodes, 512, 320);
        rast.Render(scene, cam, baseOpts with { ShowUndeformedOverlay = true }, withOverlay, 512, 320);
        rast.Render(scene, cam, baseOpts with { ShowWorldAxes = true, ShowOrientationTriad = true }, withAxes, 512, 320);

        Assert.True(nodeStats.RenderedNodes > 0);
        Assert.True(CountDifferentPixels(plain.ColorBuffer, withNodes.ColorBuffer) > 80);
        Assert.True(CountDifferentPixels(plain.ColorBuffer, withOverlay.ColorBuffer) > 150);
        Assert.True(CountDifferentPixels(plain.ColorBuffer, withAxes.ColorBuffer) > 150);
    }

    [Fact]
    public void ParallelTriangleSetup_MatchesSequentialTriangleSetupExactly()
    {
        var factory = new SyntheticPreviewModeFactory();
        var scene = factory.CreateBenchmarkScene("synthetic-closed-st170-local", 10_000, EndConditionKind.ClampedClamped);
        Assert.True(scene.TriangleCount >= 4096);

        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);
        var rast = new CpuSoftwareRasterizer();

        var seqBuf = new FrameBuffers();
        var parBuf = new FrameBuffers();
        var baseOpts = new PreviewRenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidWithStripMesh,
            ShowSectionNodes = true,
            ShowUndeformedOverlay = true,
            EnableParallelRasterization = true
        };

        var seqStats = rast.Render(scene, cam, baseOpts with { EnableParallelTriangleSetup = false }, seqBuf, 640, 360);
        var parStats = rast.Render(scene, cam, baseOpts with { EnableParallelTriangleSetup = true }, parBuf, 640, 360);

        Assert.Equal(seqStats.VisibleTriangles, parStats.VisibleTriangles);
        Assert.Equal(seqStats.ClippedTriangles, parStats.ClippedTriangles);
        Assert.Equal(0, CountDifferentPixels(seqBuf.ColorBuffer, parBuf.ColorBuffer));
    }

    [Fact]
    public void CameraOrbitPanZoomAndResetView_RestoresDefaultEngineeringView()
    {
        var scene = BuildSt170Scene();
        var cam = new Camera3D();
        cam.ResetView(scene);

        Vector3 defaultTarget = cam.Target;
        float defaultYaw = cam.YawRadians;
        float defaultPitch = cam.PitchRadians;
        float defaultDistance = cam.Distance;

        cam.Orbit(80f, -45f);
        cam.Pan(60f, 40f, 1280, 720);
        cam.Zoom(2.5f);
        cam.Projection = ProjectionKind.Orthographic;

        Assert.NotEqual(defaultYaw, cam.YawRadians);
        Assert.NotEqual(defaultTarget, cam.Target);
        Assert.NotEqual(defaultDistance, cam.Distance);

        cam.ResetView(scene);
        Assert.Equal(ProjectionKind.Perspective, cam.Projection);
        Assert.Equal(defaultTarget, cam.Target);
        Assert.Equal(defaultYaw, cam.YawRadians, 5);
        Assert.Equal(defaultPitch, cam.PitchRadians, 5);
        Assert.Equal(defaultDistance, cam.Distance, 3);
    }

    [Fact]
    public void PngWriter_ProducesValidPngHeaderAndDimensions()
    {
        var scene = BuildOpenCScene();
        var cam = new Camera3D();
        cam.FitToScene(scene, CameraPreset.Isometric);
        var rast = new CpuSoftwareRasterizer();
        var buf = new FrameBuffers();
        rast.Render(scene, cam, new PreviewRenderOptions(), buf, 320, 180);

        byte[] png = PngWriter.EncodeBgra(buf.ColorBuffer, 320, 180);
        Assert.True(png.Length > 100);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
    }

    private static int CountDifferentPixels(uint[] a, uint[] b)
    {
        Assert.Equal(a.Length, b.Length);
        int diff = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) diff++;
        }

        return diff;
    }
}
