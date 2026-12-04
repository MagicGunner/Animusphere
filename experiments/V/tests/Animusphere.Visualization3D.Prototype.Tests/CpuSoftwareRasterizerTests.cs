using System.Buffers.Binary;
using System.Numerics;
using Animusphere.Visualization3D.Prototype.Models;
using Animusphere.Visualization3D.Prototype.Rendering;
using Xunit;

namespace Animusphere.Visualization3D.Prototype.Tests;

public sealed class CpuSoftwareRasterizerTests
{
    [Fact]
    public void DepthBuffer_OccludesFarTriangleRegardlessOfSubmissionOrder()
    {
        // Build two overlapping plates perpendicular to viewing direction (+Y):
        // Near plate at y = 200 (Strip 0), Far plate at y = 800 (Strip 1)
        var nearFirst = CreateTwoOverlappingPlatesMesh(nearFirst: true);
        var farFirst = CreateTwoOverlappingPlatesMesh(nearFirst: false);

        var camera = new Camera3D
        {
            Target = new Vector3(0f, 500f, 0f),
            YawRadians = 0f,
            PitchRadians = 0f,
            Distance = 900f,
            Projection = ProjectionKind.Perspective
        };

        var options = new RenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidOnly,
            ShowUndeformedOverlay = false,
            ShowOrientationTriad = false,
            DeformationScale = 0f
        };

        var rasterizer = new CpuSoftwareRasterizer();
        var bufA = new FrameBuffers();
        var bufB = new FrameBuffers();

        rasterizer.Render(nearFirst, camera, options, bufA, 320, 240);
        rasterizer.Render(farFirst, camera, options, bufB, 320, 240);

        var hitA = CpuSoftwareRasterizer.Pick(nearFirst, bufA, 160, 120);
        var hitB = CpuSoftwareRasterizer.Pick(farFirst, bufB, 160, 120);

        Assert.True(hitA.Hit);
        Assert.True(hitB.Hit);
        // StripId 0 is always the nearer plate (y = 200) regardless of triangle array order
        Assert.Equal(0, hitA.StripId);
        Assert.Equal(0, hitB.StripId);
        Assert.InRange(MathF.Abs(hitA.Depth - hitB.Depth), 0f, 1e-5f);
    }

    [Fact]
    public void St170ClosedTube_FrontWallOccludesBackWallInSideView()
    {
        var mesh = SyntheticSectionFactory.Create(
            SectionKind.St170Tube,
            SyntheticModeKind.LocalBuckling,
            BoundaryConditionKind.SimplySupported,
            MeshDensityTier.Target10k);

        var camera = new Camera3D();
        camera.FitToMesh(mesh, CameraPreset.SideElevation); // Camera on +X side looking toward -X

        var options = new RenderOptions
        {
            DisplayMode = SurfaceDisplayMode.SolidOnly,
            ShowUndeformedOverlay = false,
            DeformationScale = 0.5f
        };

        var rasterizer = new CpuSoftwareRasterizer();
        var buffers = new FrameBuffers();
        var stats = rasterizer.Render(mesh, camera, options, buffers, 640, 360);

        Assert.True(stats.VisibleTriangles > 0);

        var hit = CpuSoftwareRasterizer.Pick(mesh, buffers, 320, 180);
        Assert.True(hit.Hit);

        // Verify the picked triangle belongs to the front wall facing the camera (X > 0)
        var tri = mesh.Triangles[hit.TriangleIndex];
        float avgX = (mesh.BasePositions[tri.V0].X + mesh.BasePositions[tri.V1].X + mesh.BasePositions[tri.V2].X) / 3f;
        Assert.True(avgX > 40f, $"Expected front wall (X > 40 mm), but picked wall at avgX={avgX:F2} mm.");
    }

    [Fact]
    public void NearPlaneClipping_HandlesCameraIntersectingMeshSafely()
    {
        var mesh = SyntheticSectionFactory.Create(
            SectionKind.St170Tube,
            SyntheticModeKind.LocalBuckling,
            BoundaryConditionKind.SimplySupported,
            MeshDensityTier.Coarse2k);

        // Position camera directly inside the tube looking along +Y so triangles cross the near plane
        var camera = new Camera3D
        {
            Target = new Vector3(0f, 3500f, 0f),
            YawRadians = 0f,
            PitchRadians = 0f,
            Distance = 2000f,
            Projection = ProjectionKind.Perspective
        };

        var rasterizer = new CpuSoftwareRasterizer();
        var buffers = new FrameBuffers();
        var stats = rasterizer.Render(mesh, camera, new RenderOptions(), buffers, 480, 320);

        Assert.True(stats.ClippedTriangles > 0, "Expected near-plane clipper to process straddling triangles.");
        Assert.True(stats.VisibleTriangles > 0);
        Assert.All(buffers.DepthBuffer, d => Assert.False(float.IsNaN(d) || float.IsInfinity(d)));
    }

    [Fact]
    public void DeformationScale_DoesNotMutateBaseDisplacementsAndAltersRenderOutput()
    {
        var mesh = SyntheticSectionFactory.Create(
            SectionKind.CSection,
            SyntheticModeKind.DistortionalBuckling,
            BoundaryConditionKind.SimplySupported,
            MeshDensityTier.Coarse2k);

        var originalSnapshot = mesh.BaseDisplacements.ToArray();

        var camera = new Camera3D();
        camera.FitToMesh(mesh, CameraPreset.Isometric);

        var rasterizer = new CpuSoftwareRasterizer();
        var bufZero = new FrameBuffers();
        var bufScaled = new FrameBuffers();

        rasterizer.Render(mesh, camera, new RenderOptions { DeformationScale = 0.0f, ShowUndeformedOverlay = false }, bufZero, 400, 300);
        rasterizer.Render(mesh, camera, new RenderOptions { DeformationScale = 2.5f, ShowUndeformedOverlay = false }, bufScaled, 400, 300);

        // Base displacements remain byte-for-byte immutable
        Assert.Equal(originalSnapshot, mesh.BaseDisplacements);

        // Visual buffers differ substantially when deformation scale changes from 0x to 2.5x
        int diffPixels = 0;
        for (int i = 0; i < bufZero.ColorBuffer.Length; i++)
        {
            if (bufZero.ColorBuffer[i] != bufScaled.ColorBuffer[i]) diffPixels++;
        }
        Assert.True(diffPixels > 500, $"Expected >500 differing pixels, got {diffPixels}.");
    }

    [Fact]
    public void SlicePlaneAndOrthographicProjection_WorkAsExpected()
    {
        var mesh = SyntheticSectionFactory.Create(
            SectionKind.HatSection,
            SyntheticModeKind.LocalBuckling,
            BoundaryConditionKind.SimplyClamped,
            MeshDensityTier.Coarse2k);

        var camera = new Camera3D { Projection = ProjectionKind.Orthographic };
        camera.FitToMesh(mesh, CameraPreset.Isometric);

        var rasterizer = new CpuSoftwareRasterizer();
        var buffers = new FrameBuffers();

        var fullStats = rasterizer.Render(mesh, camera, new RenderOptions { ShowSlicePlane = false }, buffers, 400, 300);
        var sliceStats = rasterizer.Render(mesh, camera, new RenderOptions { ShowSlicePlane = true, SliceRatioY = 0.45f }, buffers, 400, 300);

        Assert.True(sliceStats.VisibleTriangles > 0);
        Assert.True(sliceStats.VisibleTriangles < fullStats.VisibleTriangles);
    }

    [Fact]
    public void PngWriter_ProducesValidPngWithExpectedHeaderAndDimensions()
    {
        var mesh = SyntheticSectionFactory.Create(
            SectionKind.CSection,
            SyntheticModeKind.LocalBuckling,
            BoundaryConditionKind.SimplySupported,
            MeshDensityTier.Coarse2k);

        var camera = new Camera3D();
        camera.FitToMesh(mesh, CameraPreset.Isometric);

        var rasterizer = new CpuSoftwareRasterizer();
        var buffers = new FrameBuffers();
        rasterizer.Render(mesh, camera, new RenderOptions(), buffers, 320, 180);

        byte[] png = PngWriter.EncodeBgra(buffers.ColorBuffer, buffers.Width, buffers.Height);

        Assert.True(png.Length > 100);
        // Verify 8-byte PNG signature
        Assert.Equal([137, 80, 78, 71, 13, 10, 26, 10], png[..8]);
        // Verify IHDR chunk width and height
        Assert.Equal(320, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)));
        Assert.Equal(180, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
    }

    private static SyntheticMeshData CreateTwoOverlappingPlatesMesh(bool nearFirst)
    {
        var positions = new Vector3[]
        {
            // Plate 0 (nearer to camera at y=200)
            new(-100, 200, -100), new(100, 200, -100), new(100, 200, 100), new(-100, 200, 100),
            // Plate 1 (farther from camera at y=800)
            new(-100, 800, -100), new(100, 800, -100), new(100, 800, 100), new(-100, 800, 100)
        };

        var displacements = new Vector3[8];
        var magnitudes = new float[] { 0.9f, 0.9f, 0.9f, 0.9f, 0.1f, 0.1f, 0.1f, 0.1f };

        var nearTris = new[]
        {
            new MeshTriangle(0, 1, 2, StripId: 0, AxialSliceIndex: 0),
            new MeshTriangle(0, 2, 3, StripId: 0, AxialSliceIndex: 0)
        };
        var farTris = new[]
        {
            new MeshTriangle(4, 5, 6, StripId: 1, AxialSliceIndex: 1),
            new MeshTriangle(4, 6, 7, StripId: 1, AxialSliceIndex: 1)
        };

        var triangles = nearFirst
            ? nearTris.Concat(farTris).ToArray()
            : farTris.Concat(nearTris).ToArray();

        return new SyntheticMeshData
        {
            CaseId = "OcclusionTest",
            DisplayName = "Depth Occlusion Test (Synthetic)",
            SectionDescription = "Two overlapping plates",
            ModeDescription = "Synthetic Z-buffer verification",
            SectionKind = SectionKind.CSection,
            ModeKind = SyntheticModeKind.LocalBuckling,
            BoundaryCondition = BoundaryConditionKind.SimplySupported,
            DensityTier = MeshDensityTier.Coarse2k,
            IsClosedSection = false,
            MemberLengthMm = 800f,
            NominalThicknessMm = 2f,
            CharacteristicSectionSizeMm = 200f,
            VisualReferenceAmplitudeMm = 10f,
            SectionNodeCount = 4,
            SectionStripCount = 2,
            AxialStationCount = 2,
            BasePositions = positions,
            BaseDisplacements = displacements,
            DisplacementMagnitudes = magnitudes,
            Triangles = triangles,
            WireframeEdges = Array.Empty<MeshEdge>(),
            UndeformedOverlayEdges = Array.Empty<MeshEdge>(),
            Strips =
            [
                new SectionStripInfo(0, 0, 1, 2f, StripRegionKind.Flat, "Near Plate (y=200)"),
                new SectionStripInfo(1, 4, 5, 2f, StripRegionKind.Flat, "Far Plate (y=800)")
            ],
            BoundsMin = new Vector3(-100, 200, -100),
            BoundsMax = new Vector3(100, 800, 100)
        };
    }
}
