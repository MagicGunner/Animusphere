using System.Diagnostics;
using System.Numerics;
using Animusphere.Desktop.Modes.Scene;

namespace Animusphere.Desktop.Modes.Rendering;

/// <summary>
/// Multi-threaded CPU 3D software rasterizer reused from Task V / M-Preview in 100% safe managed code:
/// perspective &amp; orthographic projection, near-plane clipping, Z-buffer occlusion, ID-buffer picking,
/// parallel triangle setup &amp; horizontal band rasterization, strip/fine wireframes, node markers,
/// undeformed overlay, slice plane contour, world axes, and orientation triad.
/// </summary>
public sealed class ModeCpuSoftwareRasterizer
{
    private const int BandHeight = 32;
    private const float WireframeDepthBias = 0.00045f;
    private const float OverlayDepthBias = 0.00025f;
    private const float NodeDepthBias = 0.0009f;
    private const float AxisDepthBias = 0.0006f;

    private struct TransformedVertex
    {
        public Vector3 ViewPos;
        public float Scalar;
        public float WorldY;
    }

    private struct ScreenTriangle
    {
        public float X0, Y0, Z0, S0;
        public float X1, Y1, Z1, S1;
        public float X2, Y2, Z2, S2;
        public float InvArea;
        public float Shade;
        public int MinX, MaxX, MinY, MaxY;
        public int TriangleIndex;
        public int StripId;
    }

    private struct ScreenLine
    {
        public float X0, Y0, Z0;
        public float X1, Y1, Z1;
        public int Color;
        public float DepthBias;
        public bool BlendAlpha;
        public int MinY, MaxY;
    }

    private struct ScreenNodePoint
    {
        public int PixelX;
        public int PixelY;
        public float Depth;
        public int FillColor;
        public int BorderColor;
        public int HalfSize;
    }

    private TransformedVertex[] _deformedVerts = [];
    private Vector3[] _undeformedViewVerts = [];
    private ScreenTriangle[] _screenTriangles = [];
    private int _screenTriangleCount;

    private ScreenTriangle[][] _chunkTriangleBuffers = [];
    private int[] _chunkTriangleCounts = [];
    private int[] _chunkClippedCounts = [];

    private ScreenLine[] _screenLines = [];
    private int _screenLineCount;

    private ScreenNodePoint[] _screenNodes = [];
    private int _screenNodeCount;

    private int[][] _bandTriangleBins = [];
    private int[] _bandTriangleCounts = [];
    private int[][] _bandLineBins = [];
    private int[] _bandLineCounts = [];

    private readonly Lock _renderLock = new();

    public ModeRenderStats Render(
        ModeRenderScene scene,
        ModeCamera3D camera,
        ModeRenderOptions options,
        ModeFrameBuffers buffers,
        int targetWidth,
        int targetHeight,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(buffers);

        lock (_renderLock)
        {
            var totalSw = Stopwatch.StartNew();
            var stageSw = Stopwatch.StartNew();

            int renderWidth = options.EnableInteractiveHalfRes ? Math.Max(64, targetWidth / 2) : Math.Max(64, targetWidth);
            int renderHeight = options.EnableInteractiveHalfRes ? Math.Max(64, targetHeight / 2) : Math.Max(64, targetHeight);
            buffers.EnsureSize(renderWidth, renderHeight);

            camera.BuildViewParameters(
                out Vector3 eye,
                out Vector3 camRight,
                out Vector3 camUp,
                out Vector3 camForward,
                out float nearPlane,
                out float farPlane);

            bool isOrtho = camera.Projection == ModeProjectionKind.Orthographic;
            float focal = isOrtho
                ? renderHeight / MathF.Max(1f, camera.Distance * 0.9f)
                : 0.5f * renderHeight / MathF.Tan(camera.FieldOfViewRadians * 0.5f);
            float halfW = renderWidth * 0.5f;
            float halfH = renderHeight * 0.5f;
            float depthScalePersp = farPlane / MathF.Max(1e-3f, farPlane - nearPlane);
            float invDepthRangeOrtho = 1f / MathF.Max(1e-3f, farPlane - nearPlane);

            EnsureVertexCapacity(scene.VertexCount, options.ShowUndeformedOverlay);
            int sign = options.EffectiveDirectionSign;
            float effectiveAmp = scene.VisualReferenceAmplitudeMm * options.DeformationScale * sign * options.AnimationFactor;
            TransformVertices(
                scene,
                eye,
                camRight,
                camUp,
                camForward,
                effectiveAmp,
                sign,
                options.Component,
                options.ShowUndeformedOverlay,
                options.EnableParallelRasterization);
            double transformMs = stageSw.Elapsed.TotalMilliseconds;
            stageSw.Restart();

            cancellationToken.ThrowIfCancellationRequested();

            float sliceMaxY = options.ShowSlicePlane
                ? Math.Clamp(options.SliceRatioY, 0.02f, 1.0f) * scene.MemberLengthMm
                : float.PositiveInfinity;

            int clippedCount = 0;
            _screenTriangleCount = 0;

            if (options.DisplayMode != ModeSurfaceDisplayMode.WireframeOnly)
            {
                clippedCount = SetupTriangles(
                    scene,
                    nearPlane,
                    isOrtho,
                    focal,
                    halfW,
                    halfH,
                    depthScalePersp,
                    invDepthRangeOrtho,
                    renderWidth,
                    renderHeight,
                    sliceMaxY,
                    options.SelectedStripId,
                    options.EnableParallelRasterization && options.EnableParallelTriangleSetup);
            }

            double setupMs = stageSw.Elapsed.TotalMilliseconds;
            stageSw.Restart();

            cancellationToken.ThrowIfCancellationRequested();

            _screenLineCount = 0;
            _screenNodeCount = 0;

            if (options.DisplayMode is ModeSurfaceDisplayMode.SolidWithStripMesh or ModeSurfaceDisplayMode.SolidWithFineMesh or ModeSurfaceDisplayMode.WireframeOnly)
            {
                ModeRenderEdge[] edges = options.DisplayMode == ModeSurfaceDisplayMode.SolidWithFineMesh
                    ? scene.FineMeshEdges
                    : scene.StripMeshEdges;
                int wireColor = options.DisplayMode == ModeSurfaceDisplayMode.WireframeOnly
                    ? (options.UseLightBackground ? ModeFrameBuffers.PackBgra(24, 102, 180) : ModeFrameBuffers.PackBgra(102, 204, 255))
                    : (options.UseLightBackground ? ModeFrameBuffers.PackBgra(40, 48, 60) : ModeFrameBuffers.PackBgra(18, 24, 34));
                bool blend = options.DisplayMode != ModeSurfaceDisplayMode.WireframeOnly;
                AppendEdges(
                    edges,
                    useUndeformed: false,
                    wireColor,
                    WireframeDepthBias,
                    blend,
                    nearPlane,
                    isOrtho,
                    focal,
                    halfW,
                    halfH,
                    depthScalePersp,
                    invDepthRangeOrtho,
                    renderWidth,
                    renderHeight,
                    sliceMaxY);
            }

            if (options.ShowUndeformedOverlay)
            {
                int ghostColor = options.UseLightBackground
                    ? ModeFrameBuffers.PackBgra(105, 122, 146)
                    : ModeFrameBuffers.PackBgra(175, 214, 245);
                AppendEdges(
                    scene.UndeformedOverlayEdges,
                    useUndeformed: true,
                    ghostColor,
                    OverlayDepthBias,
                    blendAlpha: true,
                    nearPlane,
                    isOrtho,
                    focal,
                    halfW,
                    halfH,
                    depthScalePersp,
                    invDepthRangeOrtho,
                    renderWidth,
                    renderHeight,
                    sliceMaxY);
            }

            if (options.ShowSlicePlane && options.SliceRatioY < 0.995f)
            {
                AppendSliceContourHighlight(
                    scene,
                    sliceMaxY,
                    nearPlane,
                    isOrtho,
                    focal,
                    halfW,
                    halfH,
                    depthScalePersp,
                    invDepthRangeOrtho,
                    renderWidth,
                    renderHeight);
            }

            if (options.ShowWorldAxes)
            {
                AppendWorldAxesLines(
                    scene,
                    eye,
                    camRight,
                    camUp,
                    camForward,
                    nearPlane,
                    isOrtho,
                    focal,
                    halfW,
                    halfH,
                    depthScalePersp,
                    invDepthRangeOrtho,
                    renderWidth,
                    renderHeight);
            }

            if (options.ShowSectionNodes)
            {
                PrepareSectionNodeMarkers(
                    scene,
                    nearPlane,
                    isOrtho,
                    focal,
                    halfW,
                    halfH,
                    depthScalePersp,
                    invDepthRangeOrtho,
                    renderWidth,
                    renderHeight,
                    sliceMaxY);
            }

            double overlaySetupMs = stageSw.Elapsed.TotalMilliseconds;
            stageSw.Restart();

            int bandCount = (renderHeight + BandHeight - 1) / BandHeight;
            BinPrimitivesToBands(bandCount);

            var lut = ModeColorMap.GetLut(options.ColorMap);
            int threadsUsed = options.EnableParallelRasterization ? Environment.ProcessorCount : 1;

            if (options.EnableParallelRasterization && bandCount > 1)
            {
                Parallel.For(0, bandCount, band =>
                {
                    RasterizeBand(band, renderWidth, renderHeight, buffers, lut, options.UseLightBackground);
                });
            }
            else
            {
                for (int band = 0; band < bandCount; band++)
                {
                    RasterizeBand(band, renderWidth, renderHeight, buffers, lut, options.UseLightBackground);
                }
            }

            double rasterMs = stageSw.Elapsed.TotalMilliseconds;
            stageSw.Restart();

            if (_screenNodeCount > 0)
            {
                DrawSectionNodeMarkers(buffers);
            }

            if (options.ShowWorldAxes)
            {
                DrawWorldAxesLabels(
                    scene,
                    buffers,
                    eye,
                    camRight,
                    camUp,
                    camForward,
                    nearPlane,
                    isOrtho,
                    focal,
                    halfW,
                    halfH,
                    depthScalePersp,
                    invDepthRangeOrtho);
            }

            if (options.ShowOrientationTriad)
            {
                DrawOrientationTriad(buffers, camRight, camUp);
            }

            double postOverlayMs = stageSw.Elapsed.TotalMilliseconds;
            totalSw.Stop();

            return new ModeRenderStats(
                TotalMs: totalSw.Elapsed.TotalMilliseconds,
                TransformMs: transformMs,
                SetupMs: setupMs,
                RasterMs: rasterMs,
                OverlayMs: overlaySetupMs + postOverlayMs,
                InputTriangles: scene.TriangleCount,
                VisibleTriangles: _screenTriangleCount,
                ClippedTriangles: clippedCount,
                RenderedNodes: _screenNodeCount,
                RenderedLines: _screenLineCount,
                RenderWidth: renderWidth,
                RenderHeight: renderHeight,
                ThreadCount: threadsUsed);
        }
    }

    public static ModePickHitResult Pick(
        ModeRenderScene scene,
        ModeFrameBuffers buffers,
        int pixelX,
        int pixelY)
    {
        if (pixelX < 0 || pixelX >= buffers.Width || pixelY < 0 || pixelY >= buffers.Height)
        {
            return default;
        }

        int idx = pixelY * buffers.Width + pixelX;
        if ((uint)idx >= (uint)buffers.IdBuffer.Length)
        {
            return default;
        }

        int triIdx = buffers.IdBuffer[idx];
        if (triIdx < 0 || triIdx >= scene.Triangles.Length)
        {
            return default;
        }

        var tri = scene.Triangles[triIdx];
        float avgMag = (scene.DisplacementMagnitudes[tri.V0]
                        + scene.DisplacementMagnitudes[tri.V1]
                        + scene.DisplacementMagnitudes[tri.V2]) / 3f;
        float avgXi = (scene.VertexLongitudinalXi[tri.V0]
                       + scene.VertexLongitudinalXi[tri.V1]
                       + scene.VertexLongitudinalXi[tri.V2]) / 3f;
        float avgEta = (scene.VertexTransverseEta[tri.V0]
                        + scene.VertexTransverseEta[tri.V1]
                        + scene.VertexTransverseEta[tri.V2]) / 3f;

        return new ModePickHitResult(
            Hit: true,
            TriangleIndex: triIdx,
            StripId: tri.StripId,
            RegionId: tri.RegionId,
            RegionKind: tri.RegionKind,
            LongitudinalXi: avgXi,
            TransverseEta: avgEta,
            RelativeDisplacementMagnitude: avgMag,
            Depth: buffers.DepthBuffer[idx]);
    }

    private void EnsureVertexCapacity(int vertexCount, bool needUndeformed)
    {
        if (_deformedVerts.Length < vertexCount)
        {
            _deformedVerts = new TransformedVertex[vertexCount];
        }

        if (needUndeformed && _undeformedViewVerts.Length < vertexCount)
        {
            _undeformedViewVerts = new Vector3[vertexCount];
        }
    }

    private void TransformVertices(
        ModeRenderScene scene,
        Vector3 eye,
        Vector3 right,
        Vector3 up,
        Vector3 forward,
        float effectiveAmp,
        int modeSign,
        ModeDisplacementComponent component,
        bool includeUndeformed,
        bool parallel)
    {
        var refPos = scene.ReferencePositions;
        var normDisp = scene.NormalizedDisplacements;
        var mags = scene.DisplacementMagnitudes;
        var deformedOut = _deformedVerts;
        var undeformedOut = _undeformedViewVerts;
        int count = refPos.Length;

        if (parallel && count >= 2048)
        {
            int chunkSize = Math.Max(1024, count / (Environment.ProcessorCount * 2));
            int chunks = (count + chunkSize - 1) / chunkSize;
            Parallel.For(0, chunks, c =>
            {
                int start = c * chunkSize;
                int end = Math.Min(count, start + chunkSize);
                TransformVertexRange(start, end, refPos, normDisp, mags, deformedOut, undeformedOut,
                    eye, right, up, forward, effectiveAmp, modeSign, component, includeUndeformed);
            });
        }
        else
        {
            TransformVertexRange(0, count, refPos, normDisp, mags, deformedOut, undeformedOut,
                eye, right, up, forward, effectiveAmp, modeSign, component, includeUndeformed);
        }
    }

    private static void TransformVertexRange(
        int start,
        int end,
        Vector3[] refPos,
        Vector3[] normDisp,
        float[] mags,
        TransformedVertex[] deformedOut,
        Vector3[] undeformedOut,
        Vector3 eye,
        Vector3 right,
        Vector3 up,
        Vector3 forward,
        float effectiveAmp,
        int modeSign,
        ModeDisplacementComponent component,
        bool includeUndeformed)
    {
        float signF = modeSign;
        for (int i = start; i < end; i++)
        {
            Vector3 p0 = refPos[i];
            Vector3 d = normDisp[i];
            Vector3 p = p0 + d * effectiveAmp;

            Vector3 rel = p - eye;
            float vx = Vector3.Dot(rel, right);
            float vy = Vector3.Dot(rel, up);
            float vz = -Vector3.Dot(rel, forward);

            float scalar = component switch
            {
                ModeDisplacementComponent.Magnitude => mags[i],
                ModeDisplacementComponent.Ux => Math.Clamp(d.X * signF * 0.5f + 0.5f, 0f, 1f),
                ModeDisplacementComponent.Uy => Math.Clamp(d.Y * signF * 0.5f + 0.5f, 0f, 1f),
                ModeDisplacementComponent.Uz => Math.Clamp(d.Z * signF * 0.5f + 0.5f, 0f, 1f),
                _ => mags[i]
            };

            deformedOut[i] = new TransformedVertex
            {
                ViewPos = new Vector3(vx, vy, vz),
                Scalar = scalar,
                WorldY = p0.Y
            };

            if (includeUndeformed)
            {
                Vector3 rel0 = p0 - eye;
                undeformedOut[i] = new Vector3(
                    Vector3.Dot(rel0, right),
                    Vector3.Dot(rel0, up),
                    -Vector3.Dot(rel0, forward));
            }
        }
    }

    private int SetupTriangles(
        ModeRenderScene scene,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height,
        float sliceMaxY,
        int selectedStripId,
        bool useParallel)
    {
        var tris = scene.Triangles;
        int triCount = tris.Length;
        int maxPossible = triCount * 2;
        if (_screenTriangles.Length < maxPossible)
        {
            _screenTriangles = new ScreenTriangle[maxPossible];
        }

        Vector3 lightKey = Vector3.Normalize(new Vector3(0.45f, 0.55f, 0.70f));
        Vector3 lightFill = Vector3.Normalize(new Vector3(-0.55f, -0.25f, 0.45f));
        float nearViewZ = -nearPlane;

        if (!useParallel || triCount < 4096)
        {
            int outCount = 0;
            int clipped = SetupTriangleRange(
                tris,
                _deformedVerts,
                0,
                triCount,
                lightKey,
                lightFill,
                nearViewZ,
                nearPlane,
                isOrtho,
                focal,
                halfW,
                halfH,
                depthScalePersp,
                invDepthRangeOrtho,
                width,
                height,
                sliceMaxY,
                selectedStripId,
                _screenTriangles,
                ref outCount);
            _screenTriangleCount = outCount;
            return clipped;
        }

        int chunkCount = Math.Clamp(Environment.ProcessorCount, 2, 16);
        int chunkSize = (triCount + chunkCount - 1) / chunkCount;
        int actualChunks = (triCount + chunkSize - 1) / chunkSize;

        if (_chunkTriangleBuffers.Length < actualChunks)
        {
            _chunkTriangleBuffers = new ScreenTriangle[actualChunks][];
            _chunkTriangleCounts = new int[actualChunks];
            _chunkClippedCounts = new int[actualChunks];
        }

        int neededPerChunk = chunkSize * 2;
        for (int c = 0; c < actualChunks; c++)
        {
            if (_chunkTriangleBuffers[c] is null || _chunkTriangleBuffers[c].Length < neededPerChunk)
            {
                _chunkTriangleBuffers[c] = new ScreenTriangle[neededPerChunk];
            }
        }

        Parallel.For(0, actualChunks, c =>
        {
            int start = c * chunkSize;
            int end = Math.Min(triCount, start + chunkSize);
            int localOut = 0;
            int localClipped = SetupTriangleRange(
                tris,
                _deformedVerts,
                start,
                end,
                lightKey,
                lightFill,
                nearViewZ,
                nearPlane,
                isOrtho,
                focal,
                halfW,
                halfH,
                depthScalePersp,
                invDepthRangeOrtho,
                width,
                height,
                sliceMaxY,
                selectedStripId,
                _chunkTriangleBuffers[c],
                ref localOut);
            _chunkTriangleCounts[c] = localOut;
            _chunkClippedCounts[c] = localClipped;
        });

        int totalOut = 0;
        int totalClipped = 0;
        for (int c = 0; c < actualChunks; c++)
        {
            int count = _chunkTriangleCounts[c];
            if (count > 0)
            {
                Array.Copy(_chunkTriangleBuffers[c], 0, _screenTriangles, totalOut, count);
                totalOut += count;
            }

            totalClipped += _chunkClippedCounts[c];
        }

        _screenTriangleCount = totalOut;
        return totalClipped;
    }

    private static int SetupTriangleRange(
        ModeRenderTriangle[] tris,
        TransformedVertex[] verts,
        int start,
        int end,
        Vector3 lightKey,
        Vector3 lightFill,
        float nearViewZ,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height,
        float sliceMaxY,
        int selectedStripId,
        ScreenTriangle[] output,
        ref int outCount)
    {
        int clippedCount = 0;

        for (int t = start; t < end; t++)
        {
            var tri = tris[t];
            var v0 = verts[tri.V0];
            var v1 = verts[tri.V1];
            var v2 = verts[tri.V2];

            if (v0.WorldY > sliceMaxY || v1.WorldY > sliceMaxY || v2.WorldY > sliceMaxY)
            {
                continue;
            }

            Vector3 e1 = v1.ViewPos - v0.ViewPos;
            Vector3 e2 = v2.ViewPos - v0.ViewPos;
            Vector3 normal = Vector3.Cross(e1, e2);
            float nLenSq = normal.LengthSquared();
            if (nLenSq < 1e-12f)
            {
                continue;
            }

            normal *= 1f / MathF.Sqrt(nLenSq);
            float sideDim = 1.0f;
            if (normal.Z < 0f)
            {
                normal = -normal;
                sideDim = 0.84f;
            }

            float keyDot = MathF.Max(0f, Vector3.Dot(normal, lightKey));
            float fillDot = MathF.Max(0f, Vector3.Dot(normal, lightFill));
            float shade = (0.36f + 0.50f * keyDot + 0.16f * fillDot) * sideDim;
            if (selectedStripId == tri.StripId)
            {
                shade = MathF.Min(1.25f, shade * 1.22f);
            }

            bool in0 = v0.ViewPos.Z <= nearViewZ;
            bool in1 = v1.ViewPos.Z <= nearViewZ;
            bool in2 = v2.ViewPos.Z <= nearViewZ;

            if (in0 && in1 && in2)
            {
                if (TryProjectTriangle(
                        v0.ViewPos, v0.Scalar,
                        v1.ViewPos, v1.Scalar,
                        v2.ViewPos, v2.Scalar,
                        shade, t, tri.StripId,
                        nearPlane, isOrtho, focal, halfW, halfH,
                        depthScalePersp, invDepthRangeOrtho, width, height,
                        out ScreenTriangle st))
                {
                    output[outCount++] = st;
                }
            }
            else if (in0 || in1 || in2)
            {
                clippedCount++;
                ClipAndProjectTriangle(
                    v0, v1, v2,
                    in0, in1, in2,
                    nearViewZ, shade, t, tri.StripId,
                    nearPlane, isOrtho, focal, halfW, halfH,
                    depthScalePersp, invDepthRangeOrtho, width, height,
                    output, ref outCount);
            }
        }

        return clippedCount;
    }

    private static void ClipAndProjectTriangle(
        TransformedVertex v0,
        TransformedVertex v1,
        TransformedVertex v2,
        bool in0,
        bool in1,
        bool in2,
        float nearViewZ,
        float shade,
        int triIndex,
        int stripId,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height,
        ScreenTriangle[] output,
        ref int outCount)
    {
        Span<Vector3> polyPos = stackalloc Vector3[4];
        Span<float> polyScalar = stackalloc float[4];
        int polyCount = 0;

        Span<TransformedVertex> input = stackalloc TransformedVertex[3] { v0, v1, v2 };
        Span<bool> inside = stackalloc bool[3] { in0, in1, in2 };

        for (int i = 0; i < 3; i++)
        {
            int next = (i + 1) % 3;
            var a = input[i];
            var b = input[next];
            bool aIn = inside[i];
            bool bIn = inside[next];

            if (aIn)
            {
                polyPos[polyCount] = a.ViewPos;
                polyScalar[polyCount] = a.Scalar;
                polyCount++;
            }

            if (aIn != bIn)
            {
                float denom = b.ViewPos.Z - a.ViewPos.Z;
                float alpha = MathF.Abs(denom) > 1e-6f ? (nearViewZ - a.ViewPos.Z) / denom : 0f;
                alpha = Math.Clamp(alpha, 0f, 1f);
                polyPos[polyCount] = Vector3.Lerp(a.ViewPos, b.ViewPos, alpha);
                polyPos[polyCount].Z = nearViewZ;
                polyScalar[polyCount] = a.Scalar + (b.Scalar - a.Scalar) * alpha;
                polyCount++;
            }
        }

        if (polyCount >= 3 && TryProjectTriangle(
                polyPos[0], polyScalar[0],
                polyPos[1], polyScalar[1],
                polyPos[2], polyScalar[2],
                shade, triIndex, stripId,
                nearPlane, isOrtho, focal, halfW, halfH,
                depthScalePersp, invDepthRangeOrtho, width, height,
                out ScreenTriangle st0))
        {
            output[outCount++] = st0;
        }

        if (polyCount == 4 && TryProjectTriangle(
                polyPos[0], polyScalar[0],
                polyPos[2], polyScalar[2],
                polyPos[3], polyScalar[3],
                shade, triIndex, stripId,
                nearPlane, isOrtho, focal, halfW, halfH,
                depthScalePersp, invDepthRangeOrtho, width, height,
                out ScreenTriangle st1))
        {
            output[outCount++] = st1;
        }
    }

    private static bool TryProjectTriangle(
        Vector3 p0, float s0,
        Vector3 p1, float s1,
        Vector3 p2, float s2,
        float shade,
        int triIndex,
        int stripId,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height,
        out ScreenTriangle tri)
    {
        ProjectPoint(p0, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, out float x0, out float y0, out float z0);
        ProjectPoint(p1, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, out float x1, out float y1, out float z1);
        ProjectPoint(p2, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, out float x2, out float y2, out float z2);

        if ((z0 > 1f && z1 > 1f && z2 > 1f) || (z0 < 0f && z1 < 0f && z2 < 0f))
        {
            tri = default;
            return false;
        }

        float minXf = MathF.Min(x0, MathF.Min(x1, x2));
        float maxXf = MathF.Max(x0, MathF.Max(x1, x2));
        float minYf = MathF.Min(y0, MathF.Min(y1, y2));
        float maxYf = MathF.Max(y0, MathF.Max(y1, y2));

        if (maxXf < 0f || minXf >= width || maxYf < 0f || minYf >= height)
        {
            tri = default;
            return false;
        }

        float area = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0);
        if (MathF.Abs(area) < 1e-4f)
        {
            tri = default;
            return false;
        }

        if (area < 0f)
        {
            (x1, x2) = (x2, x1);
            (y1, y2) = (y2, y1);
            (z1, z2) = (z2, z1);
            (s1, s2) = (s2, s1);
            area = -area;
        }

        int minX = Math.Clamp((int)MathF.Floor(minXf), 0, width - 1);
        int maxX = Math.Clamp((int)MathF.Ceiling(maxXf), 0, width - 1);
        int minY = Math.Clamp((int)MathF.Floor(minYf), 0, height - 1);
        int maxY = Math.Clamp((int)MathF.Ceiling(maxYf), 0, height - 1);

        tri = new ScreenTriangle
        {
            X0 = x0, Y0 = y0, Z0 = z0, S0 = s0,
            X1 = x1, Y1 = y1, Z1 = z1, S1 = s1,
            X2 = x2, Y2 = y2, Z2 = z2, S2 = s2,
            InvArea = 1f / area,
            Shade = shade,
            MinX = minX, MaxX = maxX,
            MinY = minY, MaxY = maxY,
            TriangleIndex = triIndex,
            StripId = stripId
        };
        return true;
    }

    private static void ProjectPoint(
        Vector3 viewPos,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        out float sx,
        out float sy,
        out float ndcZ)
    {
        float d = MathF.Max(nearPlane, -viewPos.Z);
        if (isOrtho)
        {
            sx = halfW + viewPos.X * focal;
            sy = halfH - viewPos.Y * focal;
            ndcZ = (d - nearPlane) * invDepthRangeOrtho;
        }
        else
        {
            float invD = 1f / d;
            sx = halfW + viewPos.X * focal * invD;
            sy = halfH - viewPos.Y * focal * invD;
            ndcZ = depthScalePersp * (1f - nearPlane * invD);
        }
    }

    private void AppendEdges(
        ModeRenderEdge[] edges,
        bool useUndeformed,
        int color,
        float depthBias,
        bool blendAlpha,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height,
        float sliceMaxY)
    {
        EnsureLineCapacity(_screenLineCount + edges.Length);
        float nearViewZ = -nearPlane;

        for (int i = 0; i < edges.Length; i++)
        {
            var e = edges[i];
            if (_deformedVerts[e.V0].WorldY > sliceMaxY || _deformedVerts[e.V1].WorldY > sliceMaxY)
            {
                continue;
            }

            Vector3 a = useUndeformed ? _undeformedViewVerts[e.V0] : _deformedVerts[e.V0].ViewPos;
            Vector3 b = useUndeformed ? _undeformedViewVerts[e.V1] : _deformedVerts[e.V1].ViewPos;

            TryEmitClippedLine(
                a, b, color, depthBias, blendAlpha,
                nearViewZ, nearPlane, isOrtho, focal, halfW, halfH,
                depthScalePersp, invDepthRangeOrtho, width, height);
        }
    }

    private void AppendSliceContourHighlight(
        ModeRenderScene scene,
        float sliceMaxY,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height)
    {
        int longSegments = scene.LongitudinalStationCount - 1;
        int transStations = scene.TransverseStationCount;
        int transSegments = transStations - 1;
        int vertsPerStrip = scene.LongitudinalStationCount * transStations;
        int station = Math.Clamp((int)MathF.Floor((sliceMaxY / MathF.Max(1e-3f, scene.MemberLengthMm)) * longSegments), 0, longSegments);

        EnsureLineCapacity(_screenLineCount + scene.SectionStripCount * transSegments);
        int amber = ModeFrameBuffers.PackBgra(255, 209, 64);
        float nearViewZ = -nearPlane;

        for (int s = 0; s < scene.SectionStripCount; s++)
        {
            int row = s * vertsPerStrip + station * transStations;
            for (int j = 0; j < transSegments; j++)
            {
                Vector3 a = _deformedVerts[row + j].ViewPos;
                Vector3 b = _deformedVerts[row + j + 1].ViewPos;
                TryEmitClippedLine(
                    a, b, amber, 0.0012f, blendAlpha: false,
                    nearViewZ, nearPlane, isOrtho, focal, halfW, halfH,
                    depthScalePersp, invDepthRangeOrtho, width, height);
            }
        }
    }

    private void AppendWorldAxesLines(
        ModeRenderScene scene,
        Vector3 eye,
        Vector3 camRight,
        Vector3 camUp,
        Vector3 camForward,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height)
    {
        EnsureLineCapacity(_screenLineCount + 6);
        float axisLen = MathF.Max(50f, scene.CharacteristicSectionSizeMm * 0.72f);
        float axisLenY = MathF.Min(scene.MemberLengthMm * 0.35f, axisLen * 1.45f);
        Vector3 origin = new(scene.BoundsMin.X - axisLen * 0.18f, 0f, scene.BoundsMin.Z - axisLen * 0.18f);

        Vector3 vO = WorldToView(origin, eye, camRight, camUp, camForward);
        Vector3 vX = WorldToView(origin + new Vector3(axisLen, 0f, 0f), eye, camRight, camUp, camForward);
        Vector3 vY = WorldToView(origin + new Vector3(0f, axisLenY, 0f), eye, camRight, camUp, camForward);
        Vector3 vZ = WorldToView(origin + new Vector3(0f, 0f, axisLen), eye, camRight, camUp, camForward);

        float nearViewZ = -nearPlane;
        TryEmitClippedLine(vO, vX, ModeFrameBuffers.PackBgra(239, 83, 80), AxisDepthBias, false, nearViewZ, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, width, height);
        TryEmitClippedLine(vO, vY, ModeFrameBuffers.PackBgra(102, 187, 106), AxisDepthBias, false, nearViewZ, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, width, height);
        TryEmitClippedLine(vO, vZ, ModeFrameBuffers.PackBgra(66, 165, 245), AxisDepthBias, false, nearViewZ, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, width, height);
    }

    private void PrepareSectionNodeMarkers(
        ModeRenderScene scene,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height,
        float sliceMaxY)
    {
        var markers = scene.SectionNodeMarkers;
        if (_screenNodes.Length < markers.Length)
        {
            _screenNodes = new ScreenNodePoint[markers.Length];
        }

        float nearViewZ = -nearPlane;
        int endFill = ModeFrameBuffers.PackBgra(255, 224, 102);
        int midFill = ModeFrameBuffers.PackBgra(235, 246, 255);
        int border = ModeFrameBuffers.PackBgra(18, 22, 30);

        int count = 0;
        for (int i = 0; i < markers.Length; i++)
        {
            var m = markers[i];
            var v = _deformedVerts[m.VertexIndex];
            if (v.WorldY > sliceMaxY || v.ViewPos.Z > nearViewZ)
            {
                continue;
            }

            ProjectPoint(v.ViewPos, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, out float sx, out float sy, out float sz);
            if (sz < 0f || sz > 1f)
            {
                continue;
            }

            int px = (int)MathF.Round(sx);
            int py = (int)MathF.Round(sy);
            if ((uint)px >= (uint)width || (uint)py >= (uint)height)
            {
                continue;
            }

            _screenNodes[count++] = new ScreenNodePoint
            {
                PixelX = px,
                PixelY = py,
                Depth = MathF.Max(0f, sz - NodeDepthBias),
                FillColor = m.IsEndSectionNode ? endFill : midFill,
                BorderColor = border,
                HalfSize = m.IsEndSectionNode ? 3 : 2
            };
        }

        _screenNodeCount = count;
    }

    private void DrawSectionNodeMarkers(ModeFrameBuffers buffers)
    {
        int w = buffers.Width;
        int h = buffers.Height;
        int[] colorBuf = buffers.ColorBuffer;
        float[] depthBuf = buffers.DepthBuffer;

        for (int i = 0; i < _screenNodeCount; i++)
        {
            ref readonly var pt = ref _screenNodes[i];
            int hs = pt.HalfSize;
            int minX = Math.Max(0, pt.PixelX - hs);
            int maxX = Math.Min(w - 1, pt.PixelX + hs);
            int minY = Math.Max(0, pt.PixelY - hs);
            int maxY = Math.Min(h - 1, pt.PixelY + hs);

            for (int y = minY; y <= maxY; y++)
            {
                int dy = Math.Abs(y - pt.PixelY);
                int row = y * w;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = Math.Abs(x - pt.PixelX);
                    int manhattan = dx + dy;
                    if (manhattan > hs + 1)
                    {
                        continue;
                    }

                    int idx = row + x;
                    if (pt.Depth <= depthBuf[idx])
                    {
                        bool isBorder = dx == hs || dy == hs || manhattan == hs + 1;
                        colorBuf[idx] = isBorder ? pt.BorderColor : pt.FillColor;
                    }
                }
            }
        }
    }

    private static void DrawWorldAxesLabels(
        ModeRenderScene scene,
        ModeFrameBuffers buffers,
        Vector3 eye,
        Vector3 camRight,
        Vector3 camUp,
        Vector3 camForward,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho)
    {
        float axisLen = MathF.Max(50f, scene.CharacteristicSectionSizeMm * 0.72f);
        float axisLenY = MathF.Min(scene.MemberLengthMm * 0.35f, axisLen * 1.45f);
        Vector3 origin = new(scene.BoundsMin.X - axisLen * 0.18f, 0f, scene.BoundsMin.Z - axisLen * 0.18f);

        DrawProjectedAxisLabel(buffers, origin + new Vector3(axisLen * 1.12f, 0f, 0f), 'X', ModeFrameBuffers.PackBgra(255, 118, 114),
            eye, camRight, camUp, camForward, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho);
        DrawProjectedAxisLabel(buffers, origin + new Vector3(0f, axisLenY * 1.10f, 0f), 'Y', ModeFrameBuffers.PackBgra(130, 224, 134),
            eye, camRight, camUp, camForward, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho);
        DrawProjectedAxisLabel(buffers, origin + new Vector3(0f, 0f, axisLen * 1.12f), 'Z', ModeFrameBuffers.PackBgra(106, 192, 255),
            eye, camRight, camUp, camForward, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho);
    }

    private static void DrawProjectedAxisLabel(
        ModeFrameBuffers buffers,
        Vector3 worldPoint,
        char label,
        int color,
        Vector3 eye,
        Vector3 camRight,
        Vector3 camUp,
        Vector3 camForward,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho)
    {
        Vector3 v = WorldToView(worldPoint, eye, camRight, camUp, camForward);
        if (v.Z > -nearPlane)
        {
            return;
        }

        ProjectPoint(v, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, out float sx, out float sy, out float sz);
        if (sz < 0f || sz > 1f)
        {
            return;
        }

        DrawTinyGlyph(buffers, (int)MathF.Round(sx) - 3, (int)MathF.Round(sy) - 3, label, color, scale: 2);
    }

    private static Vector3 WorldToView(Vector3 p, Vector3 eye, Vector3 right, Vector3 up, Vector3 forward)
    {
        Vector3 rel = p - eye;
        return new Vector3(
            Vector3.Dot(rel, right),
            Vector3.Dot(rel, up),
            -Vector3.Dot(rel, forward));
    }

    private void TryEmitClippedLine(
        Vector3 a,
        Vector3 b,
        int color,
        float depthBias,
        bool blendAlpha,
        float nearViewZ,
        float nearPlane,
        bool isOrtho,
        float focal,
        float halfW,
        float halfH,
        float depthScalePersp,
        float invDepthRangeOrtho,
        int width,
        int height)
    {
        bool aIn = a.Z <= nearViewZ;
        bool bIn = b.Z <= nearViewZ;
        if (!aIn && !bIn)
        {
            return;
        }

        if (aIn != bIn)
        {
            float t = (nearViewZ - a.Z) / (b.Z - a.Z);
            Vector3 mid = Vector3.Lerp(a, b, Math.Clamp(t, 0f, 1f));
            mid.Z = nearViewZ;
            if (!aIn) a = mid;
            else b = mid;
        }

        ProjectPoint(a, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, out float x0, out float y0, out float z0);
        ProjectPoint(b, nearPlane, isOrtho, focal, halfW, halfH, depthScalePersp, invDepthRangeOrtho, out float x1, out float y1, out float z1);

        float minX = MathF.Min(x0, x1);
        float maxX = MathF.Max(x0, x1);
        float minY = MathF.Min(y0, y1);
        float maxY = MathF.Max(y0, y1);

        if (maxX < 0f || minX >= width || maxY < 0f || minY >= height)
        {
            return;
        }

        _screenLines[_screenLineCount++] = new ScreenLine
        {
            X0 = x0, Y0 = y0, Z0 = z0,
            X1 = x1, Y1 = y1, Z1 = z1,
            Color = color,
            DepthBias = depthBias,
            BlendAlpha = blendAlpha,
            MinY = Math.Clamp((int)MathF.Floor(minY), 0, height - 1),
            MaxY = Math.Clamp((int)MathF.Ceiling(maxY), 0, height - 1)
        };
    }

    private void EnsureLineCapacity(int needed)
    {
        if (_screenLines.Length >= needed)
        {
            return;
        }

        int nextSize = Math.Max(needed, Math.Max(4096, _screenLines.Length * 2));
        Array.Resize(ref _screenLines, nextSize);
    }

    private void BinPrimitivesToBands(int bandCount)
    {
        if (_bandTriangleBins.Length != bandCount)
        {
            _bandTriangleBins = new int[bandCount][];
            _bandTriangleCounts = new int[bandCount];
            _bandLineBins = new int[bandCount][];
            _bandLineCounts = new int[bandCount];
            for (int b = 0; b < bandCount; b++)
            {
                _bandTriangleBins[b] = new int[2048];
                _bandLineBins[b] = new int[2048];
            }
        }
        else
        {
            Array.Clear(_bandTriangleCounts, 0, bandCount);
            Array.Clear(_bandLineCounts, 0, bandCount);
        }

        for (int i = 0; i < _screenTriangleCount; i++)
        {
            ref readonly var tri = ref _screenTriangles[i];
            int bStart = tri.MinY / BandHeight;
            int bEnd = Math.Min(bandCount - 1, tri.MaxY / BandHeight);
            for (int b = bStart; b <= bEnd; b++)
            {
                int idx = _bandTriangleCounts[b]++;
                var bin = _bandTriangleBins[b];
                if (idx >= bin.Length)
                {
                    Array.Resize(ref bin, bin.Length * 2);
                    _bandTriangleBins[b] = bin;
                }

                bin[idx] = i;
            }
        }

        for (int i = 0; i < _screenLineCount; i++)
        {
            ref readonly var ln = ref _screenLines[i];
            int bStart = ln.MinY / BandHeight;
            int bEnd = Math.Min(bandCount - 1, ln.MaxY / BandHeight);
            for (int b = bStart; b <= bEnd; b++)
            {
                int idx = _bandLineCounts[b]++;
                var bin = _bandLineBins[b];
                if (idx >= bin.Length)
                {
                    Array.Resize(ref bin, bin.Length * 2);
                    _bandLineBins[b] = bin;
                }

                bin[idx] = i;
            }
        }
    }

    private void RasterizeBand(
        int band,
        int width,
        int height,
        ModeFrameBuffers buffers,
        (byte R, byte G, byte B)[] lut,
        bool useLightBackground)
    {
        int yStart = band * BandHeight;
        int yEnd = Math.Min(height, yStart + BandHeight);

        int[] colorBuf = buffers.ColorBuffer;
        float[] depthBuf = buffers.DepthBuffer;
        int[] idBuf = buffers.IdBuffer;

        for (int y = yStart; y < yEnd; y++)
        {
            float gy = (float)y / Math.Max(1, height - 1);
            byte bgR, bgG, bgB;
            if (useLightBackground)
            {
                bgR = (byte)(240 - gy * 14);
                bgG = (byte)(243 - gy * 14);
                bgB = (byte)(248 - gy * 12);
            }
            else
            {
                bgR = (byte)(22 + gy * 10);
                bgG = (byte)(26 + gy * 12);
                bgB = (byte)(35 + gy * 14);
            }
            int bgColor = ModeFrameBuffers.PackBgra(bgR, bgG, bgB);

            int rowOffset = y * width;
            colorBuf.AsSpan(rowOffset, width).Fill(bgColor);
            depthBuf.AsSpan(rowOffset, width).Fill(1.0f);
            idBuf.AsSpan(rowOffset, width).Fill(-1);
        }

        int triCount = _bandTriangleCounts[band];
        int[] triIndices = _bandTriangleBins[band];

        for (int ti = 0; ti < triCount; ti++)
        {
            ref readonly var tri = ref _screenTriangles[triIndices[ti]];

            int minY = Math.Max(tri.MinY, yStart);
            int maxY = Math.Min(tri.MaxY, yEnd - 1);
            int minX = tri.MinX;
            int maxX = tri.MaxX;

            float x0 = tri.X0, y0 = tri.Y0;
            float x1 = tri.X1, y1 = tri.Y1;
            float x2 = tri.X2, y2 = tri.Y2;
            float invArea = tri.InvArea;

            float a12 = y1 - y2, b12 = x2 - x1;
            float a20 = y2 - y0, b20 = x0 - x2;
            float a01 = y0 - y1, b01 = x1 - x0;

            float startPx = minX + 0.5f;
            float startPy = minY + 0.5f;

            float w0Row = (x2 - x1) * (startPy - y1) - (y2 - y1) * (startPx - x1);
            float w1Row = (x0 - x2) * (startPy - y2) - (y0 - y2) * (startPx - x2);
            float w2Row = (x1 - x0) * (startPy - y0) - (y1 - y0) * (startPx - x0);

            float dw0Dx = a12, dw0Dy = b12;
            float dw1Dx = a20, dw1Dy = b20;
            float dw2Dx = a01, dw2Dy = b01;

            float dzDx = (tri.Z0 * dw0Dx + tri.Z1 * dw1Dx + tri.Z2 * dw2Dx) * invArea;
            float dzDy = (tri.Z0 * dw0Dy + tri.Z1 * dw1Dy + tri.Z2 * dw2Dy) * invArea;
            float dsDx = (tri.S0 * dw0Dx + tri.S1 * dw1Dx + tri.S2 * dw2Dx) * invArea;
            float dsDy = (tri.S0 * dw0Dy + tri.S1 * dw1Dy + tri.S2 * dw2Dy) * invArea;

            float zRow = (tri.Z0 * w0Row + tri.Z1 * w1Row + tri.Z2 * w2Row) * invArea;
            float sRow = (tri.S0 * w0Row + tri.S1 * w1Row + tri.S2 * w2Row) * invArea;

            float shade = tri.Shade;
            int triId = tri.TriangleIndex;

            for (int y = minY; y <= maxY; y++)
            {
                float w0 = w0Row;
                float w1 = w1Row;
                float w2 = w2Row;
                float z = zRow;
                float s = sRow;

                int rowOffset = y * width;

                for (int x = minX; x <= maxX; x++)
                {
                    if (w0 >= 0f && w1 >= 0f && w2 >= 0f)
                    {
                        int idx = rowOffset + x;
                        if (z < depthBuf[idx] && z >= 0f)
                        {
                            depthBuf[idx] = z;
                            idBuf[idx] = triId;

                            int lutIdx = (int)(s * 255f);
                            if ((uint)lutIdx > 255u)
                            {
                                lutIdx = lutIdx < 0 ? 0 : 255;
                            }

                            var baseRgb = lut[lutIdx];
                            int r = (int)(baseRgb.R * shade);
                            int g = (int)(baseRgb.G * shade);
                            int b = (int)(baseRgb.B * shade);
                            if (r > 255) r = 255;
                            if (g > 255) g = 255;
                            if (b > 255) b = 255;
                            colorBuf[idx] = unchecked((int)((uint)b | ((uint)g << 8) | ((uint)r << 16) | 0xFF00_0000u));
                        }
                    }

                    w0 += dw0Dx;
                    w1 += dw1Dx;
                    w2 += dw2Dx;
                    z += dzDx;
                    s += dsDx;
                }

                w0Row += dw0Dy;
                w1Row += dw1Dy;
                w2Row += dw2Dy;
                zRow += dzDy;
                sRow += dsDy;
            }
        }

        int lineCount = _bandLineCounts[band];
        int[] lineIndices = _bandLineBins[band];

        for (int li = 0; li < lineCount; li++)
        {
            ref readonly var ln = ref _screenLines[lineIndices[li]];
            RasterizeLineInBand(in ln, yStart, yEnd, width, colorBuf, depthBuf);
        }
    }

    private static void RasterizeLineInBand(
        in ScreenLine ln,
        int yStart,
        int yEnd,
        int width,
        int[] colorBuf,
        float[] depthBuf)
    {
        float dx = ln.X1 - ln.X0;
        float dy = ln.Y1 - ln.Y0;
        float dz = ln.Z1 - ln.Z0;

        float stepsF = MathF.Max(MathF.Abs(dx), MathF.Abs(dy));
        int steps = (int)MathF.Ceiling(stepsF);
        if (steps <= 0)
        {
            return;
        }

        float tMin = 0f;
        float tMax = 1f;
        if (MathF.Abs(dy) > 1e-5f)
        {
            float ta = (yStart - 0.5f - ln.Y0) / dy;
            float tb = (yEnd + 0.5f - ln.Y0) / dy;
            if (ta > tb) (ta, tb) = (tb, ta);
            tMin = MathF.Max(0f, ta);
            tMax = MathF.Min(1f, tb);
            if (tMin > tMax)
            {
                return;
            }
        }
        else if (ln.Y0 < yStart || ln.Y0 >= yEnd)
        {
            return;
        }

        int iStart = Math.Max(0, (int)MathF.Floor(tMin * steps));
        int iEnd = Math.Min(steps, (int)MathF.Ceiling(tMax * steps));
        float invSteps = 1f / steps;

        int color = ln.Color;
        float bias = ln.DepthBias;
        bool blend = ln.BlendAlpha;

        for (int i = iStart; i <= iEnd; i++)
        {
            float t = i * invSteps;
            int px = (int)(ln.X0 + dx * t);
            int py = (int)(ln.Y0 + dy * t);

            if ((uint)px >= (uint)width || py < yStart || py >= yEnd)
            {
                continue;
            }

            float z = ln.Z0 + dz * t - bias;
            int idx = py * width + px;
            if (z <= depthBuf[idx])
            {
                colorBuf[idx] = blend ? BlendOver(colorBuf[idx], color, 0.52f) : color;
            }
        }
    }

    private static int BlendOver(int dstInt, int srcInt, float alpha)
    {
        uint dst = unchecked((uint)dstInt);
        uint src = unchecked((uint)srcInt);
        float inv = 1f - alpha;
        byte db = (byte)(dst & 0xFF);
        byte dg = (byte)((dst >> 8) & 0xFF);
        byte dr = (byte)((dst >> 16) & 0xFF);

        byte sb = (byte)(src & 0xFF);
        byte sg = (byte)((src >> 8) & 0xFF);
        byte sr = (byte)((src >> 16) & 0xFF);

        byte ob = (byte)(db * inv + sb * alpha);
        byte og = (byte)(dg * inv + sg * alpha);
        byte or = (byte)(dr * inv + sr * alpha);
        return unchecked((int)((uint)ob | ((uint)og << 8) | ((uint)or << 16) | 0xFF00_0000u));
    }

    private static void DrawOrientationTriad(
        ModeFrameBuffers buffers,
        Vector3 camRight,
        Vector3 camUp)
    {
        int w = buffers.Width;
        int h = buffers.Height;
        if (w < 160 || h < 160)
        {
            return;
        }

        int cx = 66;
        int cy = h - 66;
        float axisLen = 40f;

        DrawTriadAxis(buffers, cx, cy, axisLen, Vector3.UnitX, camRight, camUp, ModeFrameBuffers.PackBgra(239, 83, 80), 'X');
        DrawTriadAxis(buffers, cx, cy, axisLen, Vector3.UnitY, camRight, camUp, ModeFrameBuffers.PackBgra(102, 187, 106), 'Y');
        DrawTriadAxis(buffers, cx, cy, axisLen, Vector3.UnitZ, camRight, camUp, ModeFrameBuffers.PackBgra(66, 165, 245), 'Z');
    }

    private static void DrawTriadAxis(
        ModeFrameBuffers buffers,
        int cx,
        int cy,
        float len,
        Vector3 worldAxis,
        Vector3 camRight,
        Vector3 camUp,
        int color,
        char label)
    {
        float vx = Vector3.Dot(worldAxis, camRight);
        float vy = Vector3.Dot(worldAxis, camUp);
        int x1 = cx + (int)MathF.Round(vx * len);
        int y1 = cy - (int)MathF.Round(vy * len);

        DrawThick2DLine(buffers, cx, cy, x1, y1, color);

        int lx = cx + (int)MathF.Round(vx * (len + 13f)) - 4;
        int ly = cy - (int)MathF.Round(vy * (len + 13f)) - 4;
        DrawTinyGlyph(buffers, lx, ly, label, color, scale: 2);
    }

    private static void DrawThick2DLine(ModeFrameBuffers buffers, int x0, int y0, int x1, int y1, int color)
    {
        int dx = x1 - x0;
        int dy = y1 - y0;
        int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (steps == 0) return;

        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            int px = (int)MathF.Round(x0 + dx * t);
            int py = (int)MathF.Round(y0 + dy * t);
            for (int oy = 0; oy <= 1; oy++)
            {
                for (int ox = 0; ox <= 1; ox++)
                {
                    int x = px + ox;
                    int y = py + oy;
                    if ((uint)x < (uint)buffers.Width && (uint)y < (uint)buffers.Height)
                    {
                        buffers.ColorBuffer[y * buffers.Width + x] = color;
                    }
                }
            }
        }
    }

    private static void DrawTinyGlyph(ModeFrameBuffers buffers, int x, int y, char c, int color, int scale = 1)
    {
        ReadOnlySpan<byte> rows = c switch
        {
            'X' => [0b10001, 0b01010, 0b00100, 0b01010, 0b10001],
            'Y' => [0b10001, 0b01010, 0b00100, 0b00100, 0b00100],
            'Z' => [0b11111, 0b00010, 0b00100, 0b01000, 0b11111],
            _ => []
        };

        for (int r = 0; r < rows.Length; r++)
        {
            byte mask = rows[r];
            for (int col = 0; col < 5; col++)
            {
                if (((mask >> (4 - col)) & 1) != 0)
                {
                    for (int sy = 0; sy < scale; sy++)
                    {
                        for (int sx = 0; sx < scale; sx++)
                        {
                            int px = x + col * scale + sx;
                            int py = y + r * scale + sy;
                            if ((uint)px < (uint)buffers.Width && (uint)py < (uint)buffers.Height)
                            {
                                buffers.ColorBuffer[py * buffers.Width + px] = color;
                            }
                        }
                    }
                }
            }
        }
    }
}
