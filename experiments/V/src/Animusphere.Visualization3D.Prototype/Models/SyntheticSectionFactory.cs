using System.Numerics;

namespace Animusphere.Visualization3D.Prototype.Models;

/// <summary>
/// Generates synthetic thin-walled member geometries (Lipped C-section, Hat/Omega section,
/// and ST170x170 R40 large-radius square tube) and synthetic buckling mode shapes.
/// All generated deformations are explicitly marked as synthetic test data for Task V rendering validation.
/// </summary>
public static class SyntheticSectionFactory
{
    private readonly record struct ProfileNode(
        float X,
        float Z,
        float NormalX,
        float NormalZ,
        float NormalizedArcS,
        StripRegionKind RegionKind,
        string RegionLabel,
        float LocalWallCoordinate);

    public static (int SectionStrips, int AxialSegments) GetGridResolution(MeshDensityTier tier) => tier switch
    {
        MeshDensityTier.Coarse2k => (20, 50),      // 20 * 50 * 2 = 2,000 tris
        MeshDensityTier.Target10k => (40, 125),    // 40 * 125 * 2 = 10,000 tris (exact 04-doc target)
        MeshDensityTier.Medium30k => (60, 250),    // 60 * 250 * 2 = 30,000 tris
        MeshDensityTier.High50k => (80, 312),      // 80 * 312 * 2 = 49,920 tris (~50k)
        MeshDensityTier.Stress100k => (100, 500),  // 100 * 500 * 2 = 100,000 tris (exact 04-doc stress target)
        MeshDensityTier.Extreme200k => (128, 782), // 128 * 782 * 2 = 200,192 tris (~200k)
        _ => (40, 125)
    };

    public static SyntheticMeshData Create(
        SectionKind sectionKind,
        SyntheticModeKind modeKind,
        BoundaryConditionKind boundaryCondition,
        MeshDensityTier densityTier)
    {
        var (sectionStrips, axialSegments) = GetGridResolution(densityTier);

        return sectionKind switch
        {
            SectionKind.CSection => BuildMember(
                sectionKind,
                modeKind,
                boundaryCondition,
                densityTier,
                displayName: "C 型钢 C200×75×20×2.0（模拟数据）",
                sectionDesc: "卷边 C 型钢中线 H=200 mm, B=75 mm, C=20 mm, t=2.0 mm, r=4 mm, L=3000 mm（开口截面）",
                memberLengthMm: 3000f,
                thicknessMm: 2.0f,
                characteristicSizeMm: 200f,
                isClosed: false,
                profile: BuildCSectionProfile(sectionStrips),
                axialSegments: axialSegments),

            SectionKind.HatSection => BuildMember(
                sectionKind,
                modeKind,
                boundaryCondition,
                densityTier,
                displayName: "几字型钢 Hat140×80×30×2.5（模拟数据）",
                sectionDesc: "几字型钢中线 总宽=140 mm, 高=80 mm, 顶宽=60 mm, 外翼缘=30 mm, t=2.5 mm, r=5 mm, L=3000 mm（开口截面）",
                memberLengthMm: 3000f,
                thicknessMm: 2.5f,
                characteristicSizeMm: 140f,
                isClosed: false,
                profile: BuildHatSectionProfile(sectionStrips),
                axialSegments: axialSegments),

            SectionKind.St170Tube => BuildMember(
                sectionKind,
                modeKind,
                boundaryCondition,
                densityTier,
                displayName: "ST170×170 R40 大圆角方管 t=3.0（模拟数据）",
                sectionDesc: "外包 170×170 mm, R_out=40 mm, t=3.0 mm; 中线边长 167 mm, 中线圆角 R_mid=38.5 mm, L=6000 mm（闭口截面）",
                memberLengthMm: 6000f,
                thicknessMm: 3.0f,
                characteristicSizeMm: 170f,
                isClosed: true,
                profile: BuildSt170ClosedProfile(sectionStrips),
                axialSegments: axialSegments),

            _ => throw new ArgumentOutOfRangeException(nameof(sectionKind), sectionKind, null)
        };
    }

    private static SyntheticMeshData BuildMember(
        SectionKind sectionKind,
        SyntheticModeKind modeKind,
        BoundaryConditionKind boundaryCondition,
        MeshDensityTier densityTier,
        string displayName,
        string sectionDesc,
        float memberLengthMm,
        float thicknessMm,
        float characteristicSizeMm,
        bool isClosed,
        ProfileNode[] profile,
        int axialSegments)
    {
        int sectionNodeCount = profile.Length;
        int sectionStripCount = isClosed ? sectionNodeCount : sectionNodeCount - 1;
        int axialStations = axialSegments + 1;
        int vertexCount = sectionNodeCount * axialStations;

        var basePositions = new Vector3[vertexCount];
        var rawDisplacements = new Vector3[vertexCount];

        // Compute strip metadata once on the cross-section
        var strips = new SectionStripInfo[sectionStripCount];
        for (int s = 0; s < sectionStripCount; s++)
        {
            int n0 = s;
            int n1 = isClosed ? (s + 1) % sectionNodeCount : s + 1;
            strips[s] = new SectionStripInfo(
                StripId: s,
                StartNodeIndex: n0,
                EndNodeIndex: n1,
                ThicknessMm: thicknessMm,
                RegionKind: profile[s].RegionKind,
                RegionLabel: profile[s].RegionLabel);
        }

        // Populate 3D vertices and synthetic buckling mode displacements
        var boundsMin = new Vector3(float.PositiveInfinity);
        var boundsMax = new Vector3(float.NegativeInfinity);
        float maxDispMag = 0f;

        for (int iy = 0; iy < axialStations; iy++)
        {
            float xi = (float)iy / axialSegments; // ξ = y / L in [0, 1]
            float y = xi * memberLengthMm;

            for (int ix = 0; ix < sectionNodeCount; ix++)
            {
                int vIdx = iy * sectionNodeCount + ix;
                var p = profile[ix];
                var pos = new Vector3(p.X, y, p.Z);
                basePositions[vIdx] = pos;

                boundsMin = Vector3.Min(boundsMin, pos);
                boundsMax = Vector3.Max(boundsMax, pos);

                var disp = EvaluateSyntheticDisplacement(
                    sectionKind,
                    modeKind,
                    boundaryCondition,
                    p,
                    xi,
                    characteristicSizeMm);

                rawDisplacements[vIdx] = disp;
                float mag = disp.Length();
                if (mag > maxDispMag)
                {
                    maxDispMag = mag;
                }
            }
        }

        // Normalize displacements so max |u| == 1.0 (dimensionless relative mode shape)
        var normalizedDisplacements = new Vector3[vertexCount];
        var magnitudes = new float[vertexCount];
        float invMax = maxDispMag > 1e-6f ? 1f / maxDispMag : 0f;

        for (int i = 0; i < vertexCount; i++)
        {
            var d = rawDisplacements[i] * invMax;
            normalizedDisplacements[i] = d;
            magnitudes[i] = d.Length();
        }

        // Build triangle connectivity (2 triangles per strip x axial quad)
        var triangles = new MeshTriangle[sectionStripCount * axialSegments * 2];
        int tIdx = 0;
        for (int iy = 0; iy < axialSegments; iy++)
        {
            int row0 = iy * sectionNodeCount;
            int row1 = (iy + 1) * sectionNodeCount;
            for (int s = 0; s < sectionStripCount; s++)
            {
                int n0 = s;
                int n1 = isClosed ? (s + 1) % sectionNodeCount : s + 1;

                int v00 = row0 + n0;
                int v10 = row0 + n1;
                int v01 = row1 + n0;
                int v11 = row1 + n1;

                triangles[tIdx++] = new MeshTriangle(v00, v10, v11, s, iy);
                triangles[tIdx++] = new MeshTriangle(v00, v11, v01, s, iy);
            }
        }

        // Build clean quad wireframe edges (subsampled gracefully only for overlay clarity when huge,
        // while keeping full mesh edges accurate to geometry)
        var wireframeEdges = BuildQuadWireframeEdges(sectionNodeCount, sectionStripCount, axialSegments, isClosed, ringStride: 1, stripStride: 1);

        // Coarser undeformed ghost overlay wireframe so original shape reads clearly without visual clutter
        int overlayRingStride = Math.Max(1, axialSegments / 24);
        int overlayStripStride = Math.Max(1, sectionStripCount / 16);
        var overlayEdges = BuildQuadWireframeEdges(sectionNodeCount, sectionStripCount, axialSegments, isClosed, overlayRingStride, overlayStripStride);

        string modeDesc = FormatModeDescription(sectionKind, modeKind, boundaryCondition);
        string caseId = $"{sectionKind}_{modeKind}_{boundaryCondition}_{densityTier}";

        return new SyntheticMeshData
        {
            CaseId = caseId,
            DisplayName = displayName,
            SectionDescription = sectionDesc,
            ModeDescription = modeDesc,
            SectionKind = sectionKind,
            ModeKind = modeKind,
            BoundaryCondition = boundaryCondition,
            DensityTier = densityTier,
            IsSyntheticData = true,
            IsClosedSection = isClosed,
            MemberLengthMm = memberLengthMm,
            NominalThicknessMm = thicknessMm,
            CharacteristicSectionSizeMm = characteristicSizeMm,
            VisualReferenceAmplitudeMm = characteristicSizeMm * 0.16f,
            SectionNodeCount = sectionNodeCount,
            SectionStripCount = sectionStripCount,
            AxialStationCount = axialStations,
            BasePositions = basePositions,
            BaseDisplacements = normalizedDisplacements,
            DisplacementMagnitudes = magnitudes,
            Triangles = triangles,
            WireframeEdges = wireframeEdges,
            UndeformedOverlayEdges = overlayEdges,
            Strips = strips,
            BoundsMin = boundsMin,
            BoundsMax = boundsMax
        };
    }

    private static MeshEdge[] BuildQuadWireframeEdges(
        int sectionNodeCount,
        int sectionStripCount,
        int axialSegments,
        bool isClosed,
        int ringStride,
        int stripStride)
    {
        var edges = new List<MeshEdge>(sectionStripCount * axialSegments * 2);

        // Circumferential rings (always include start y=0 and end y=L)
        for (int iy = 0; iy <= axialSegments; iy += ringStride)
        {
            AddRingEdges(edges, iy, sectionNodeCount, sectionStripCount, isClosed);
        }
        if (axialSegments % ringStride != 0)
        {
            AddRingEdges(edges, axialSegments, sectionNodeCount, sectionStripCount, isClosed);
        }

        // Longitudinal lines (always include open edges / key corners)
        for (int ix = 0; ix < sectionNodeCount; ix += stripStride)
        {
            for (int iy = 0; iy < axialSegments; iy++)
            {
                int v0 = iy * sectionNodeCount + ix;
                int v1 = (iy + 1) * sectionNodeCount + ix;
                edges.Add(new MeshEdge(v0, v1, IsCrossSectionRing: false));
            }
        }
        if (!isClosed && (sectionNodeCount - 1) % stripStride != 0)
        {
            int lastIx = sectionNodeCount - 1;
            for (int iy = 0; iy < axialSegments; iy++)
            {
                edges.Add(new MeshEdge(iy * sectionNodeCount + lastIx, (iy + 1) * sectionNodeCount + lastIx, IsCrossSectionRing: false));
            }
        }

        return edges.ToArray();
    }

    private static void AddRingEdges(
        List<MeshEdge> edges,
        int iy,
        int sectionNodeCount,
        int sectionStripCount,
        bool isClosed)
    {
        int row = iy * sectionNodeCount;
        for (int s = 0; s < sectionStripCount; s++)
        {
            int n0 = s;
            int n1 = isClosed ? (s + 1) % sectionNodeCount : s + 1;
            edges.Add(new MeshEdge(row + n0, row + n1, IsCrossSectionRing: true));
        }
    }

    /// <summary>
    /// Evaluates longitudinal shape function Y_m(xi) and normalized longitudinal derivative Y'_m(xi)/(m*pi)
    /// aligned with docs/04-visualization.md & docs/upstream/modes.md for realistic boundary visualization.
    /// </summary>
    public static (float TransverseY, float LongitudinalDy) EvaluateLongitudinalBasis(
        BoundaryConditionKind bc,
        int m,
        float xi)
    {
        double pi = Math.PI;
        double mPi = m * pi;

        switch (bc)
        {
            case BoundaryConditionKind.SimplySupported:
            {
                // Y(xi) = sin(m*pi*xi), Y'(xi)/(m*pi) = cos(m*pi*xi)
                double y = Math.Sin(mPi * xi);
                double dy = Math.Cos(mPi * xi);
                return ((float)y, (float)dy);
            }
            case BoundaryConditionKind.ClampedClamped:
            {
                // Y(xi) = sin(m*pi*xi) * sin(pi*xi)
                double sinM = Math.Sin(mPi * xi);
                double cosM = Math.Cos(mPi * xi);
                double sin1 = Math.Sin(pi * xi);
                double cos1 = Math.Cos(pi * xi);
                double y = sinM * sin1;
                double dy = (mPi * cosM * sin1 + pi * sinM * cos1) / mPi;
                return ((float)y, (float)dy);
            }
            case BoundaryConditionKind.SimplyClamped:
            {
                // Y(xi) = sin((m+1)*pi*xi) + ((m+1)/m) * sin(m*pi*xi)
                // xi=0: simply supported (Y=0, Y'!=0); xi=1: clamped (Y=0, Y'=0)
                double ratio = (m + 1.0) / m;
                double y = Math.Sin((m + 1) * pi * xi) + ratio * Math.Sin(mPi * xi);
                double dy = ((m + 1) * pi * Math.Cos((m + 1) * pi * xi) + ratio * mPi * Math.Cos(mPi * xi)) / mPi;
                // Scale down slightly to keep peak order ~1
                double norm = 1.0 + ratio;
                return ((float)(y / norm), (float)(dy / norm));
            }
            default:
                return (MathF.Sin(MathF.PI * m * xi), MathF.Cos(MathF.PI * m * xi));
        }
    }

    private static Vector3 EvaluateSyntheticDisplacement(
        SectionKind sectionKind,
        SyntheticModeKind modeKind,
        BoundaryConditionKind bc,
        ProfileNode p,
        float xi,
        float charSize)
    {
        float nx = p.NormalX;
        float nz = p.NormalZ;
        float xNorm = p.X / (charSize * 0.5f);
        float zNorm = p.Z / (charSize * 0.5f);

        switch (modeKind)
        {
            case SyntheticModeKind.LocalBuckling:
            {
                int m = sectionKind == SectionKind.St170Tube ? 11 : 9;
                var (ym, dym) = EvaluateLongitudinalBasis(bc, m, xi);

                // Plate-wall sinusoidal bulge vanishing near corners/junctions, alternating sign on adjacent walls
                float wallWave = MathF.Sin(MathF.PI * p.LocalWallCoordinate);
                float sign = sectionKind switch
                {
                    SectionKind.St170Tube => GetSt170WallSign(p),
                    SectionKind.CSection => p.RegionKind == StripRegionKind.Web ? 1.0f : -0.75f,
                    SectionKind.HatSection => p.RegionKind == StripRegionKind.Web ? 0.9f : -1.0f,
                    _ => 1.0f
                };

                float cornerAttenuation = p.RegionKind == StripRegionKind.Corner ? 0.12f : 1.0f;
                float outOfPlane = sign * wallWave * cornerAttenuation * ym;
                float longitudinalWarp = 0.08f * wallWave * dym;

                return new Vector3(nx * outOfPlane, longitudinalWarp, nz * outOfPlane);
            }

            case SyntheticModeKind.DistortionalBuckling:
            {
                int m = sectionKind == SectionKind.St170Tube ? 4 : 3;
                var (ym, dym) = EvaluateLongitudinalBasis(bc, m, xi);

                if (sectionKind == SectionKind.CSection)
                {
                    // Flange-lip opening/closing distortion about web-flange junctions
                    float flangeFactor = Math.Clamp((p.X + 37.5f) / 75.0f, 0f, 1f);
                    float zSign = p.Z >= 0 ? 1f : -1f;
                    float dx = (0.35f * MathF.Sin(MathF.PI * zNorm) + 0.85f * flangeFactor * zSign) * ym;
                    float dz = (0.65f * flangeFactor * zSign) * ym;
                    float dy = -0.14f * xNorm * zNorm * dym;
                    return new Vector3(dx, dy, dz);
                }

                if (sectionKind == SectionKind.HatSection)
                {
                    // Hat web spreading & outer flange rotation
                    float xSign = p.X >= 0 ? 1f : -1f;
                    float lowerFactor = Math.Clamp((40f - p.Z) / 80f, 0f, 1f);
                    float dx = xSign * (0.25f + 0.85f * lowerFactor) * ym;
                    float dz = (0.55f * MathF.Cos(MathF.PI * 0.5f * xNorm) - 0.35f * lowerFactor * MathF.Abs(xNorm)) * ym;
                    float dy = 0.12f * xNorm * dym;
                    return new Vector3(dx, dy, dz);
                }

                // Closed ST170: synthetic cross-section ovalization / lozenging distortion
                float theta = MathF.Atan2(p.Z, p.X);
                float oval = MathF.Cos(2f * theta) * ym;
                float radialScale = 1.0f;
                float dxTube = MathF.Cos(theta) * oval * radialScale;
                float dzTube = MathF.Sin(theta) * oval * radialScale;
                float dyTube = 0.10f * MathF.Sin(2f * theta) * dym;
                return new Vector3(dxTube, dyTube, dzTube);
            }

            case SyntheticModeKind.GlobalFlexural:
            {
                int m = 1;
                var (ym, dym) = EvaluateLongitudinalBasis(bc, m, xi);

                // Strong-axis / weak-axis coupled synthetic global flexure
                float ux = 0.92f * ym;
                float uz = 0.38f * ym;
                // Euler-Bernoulli cross-section plane rotation longitudinal displacement
                float uy = -0.18f * (xNorm * 0.92f + zNorm * 0.38f) * dym;
                return new Vector3(ux, uy, uz);
            }

            case SyntheticModeKind.GlobalFlexuralTorsional:
            {
                int m = 1;
                var (ym, dym) = EvaluateLongitudinalBasis(bc, m, xi);

                // Rigid-section translation + twist around longitudinal y-axis
                float twistAngle = 0.72f * ym;
                float ux = 0.45f * ym - zNorm * twistAngle;
                float uz = 0.25f * ym + xNorm * twistAngle;
                float uy = 0.16f * (xNorm * zNorm) * dym;
                return new Vector3(ux, uy, uz);
            }

            default:
                return Vector3.Zero;
        }
    }

    private static float GetSt170WallSign(ProfileNode p)
    {
        // Alternate inward/outward signs across Top/Bottom vs Left/Right walls
        if (MathF.Abs(p.NormalZ) >= MathF.Abs(p.NormalX))
        {
            return 1.0f;
        }
        return -1.0f;
    }

    private static string FormatModeDescription(
        SectionKind sectionKind,
        SyntheticModeKind modeKind,
        BoundaryConditionKind bc)
    {
        string modeLabel = modeKind switch
        {
            SyntheticModeKind.LocalBuckling => "模拟局部屈曲 (Local)",
            SyntheticModeKind.DistortionalBuckling => sectionKind == SectionKind.St170Tube
                ? "模拟截面畸变/椭圆化 (Synthetic Wall Distortion)"
                : "模拟畸变屈曲 (Distortional)",
            SyntheticModeKind.GlobalFlexural => "模拟整体弯曲屈曲 (Global Flexural)",
            SyntheticModeKind.GlobalFlexuralTorsional => "模拟整体弯扭屈曲 (Global Flexural-Torsional)",
            _ => "模拟模态"
        };

        string bcLabel = bc switch
        {
            BoundaryConditionKind.SimplySupported => "S-S 两端简支",
            BoundaryConditionKind.ClampedClamped => "C-C 两端固定",
            BoundaryConditionKind.SimplyClamped => "S-C (y=0 简支, y=L 固定)",
            _ => "S-S"
        };

        return $"{modeLabel} · {bcLabel} · 相对振型（非真实 CUFSM 求解）";
    }

    /// <summary>
    /// Builds an open lipped C-section centerline profile with exactly <paramref name="totalStrips"/> strips
    /// (so <paramref name="totalStrips"/> + 1 profile nodes).
    /// </summary>
    private static ProfileNode[] BuildCSectionProfile(int totalStrips)
    {
        // C200x75x20, corner radius r = 4 mm
        const float halfH = 100f;
        const float halfB = 37.5f;
        const float lip = 20f;
        const float r = 4f;

        var segments = new List<ProfileSegment>
        {
            ProfileSegment.Line(new Vector2(halfB, -halfH + lip), new Vector2(halfB, -halfH + r), StripRegionKind.Lip, "下卷边 (Lip)"),
            ProfileSegment.Arc(new Vector2(halfB - r, -halfH + r), r, 0f, -MathF.PI * 0.5f, StripRegionKind.Corner, "右下圆角 (Corner)"),
            ProfileSegment.Line(new Vector2(halfB - r, -halfH), new Vector2(-halfB + r, -halfH), StripRegionKind.Flange, "下翼缘 (Flange)"),
            ProfileSegment.Arc(new Vector2(-halfB + r, -halfH + r), r, -MathF.PI * 0.5f, -MathF.PI, StripRegionKind.Corner, "左下圆角 (Corner)"),
            ProfileSegment.Line(new Vector2(-halfB, -halfH + r), new Vector2(-halfB, halfH - r), StripRegionKind.Web, "腹板 (Web)"),
            ProfileSegment.Arc(new Vector2(-halfB + r, halfH - r), r, MathF.PI, MathF.PI * 0.5f, StripRegionKind.Corner, "左上圆角 (Corner)"),
            ProfileSegment.Line(new Vector2(-halfB + r, halfH), new Vector2(halfB - r, halfH), StripRegionKind.Flange, "上翼缘 (Flange)"),
            ProfileSegment.Arc(new Vector2(halfB - r, halfH - r), r, MathF.PI * 0.5f, 0f, StripRegionKind.Corner, "右上圆角 (Corner)"),
            ProfileSegment.Line(new Vector2(halfB, halfH - r), new Vector2(halfB, halfH - lip), StripRegionKind.Lip, "上卷边 (Lip)")
        };

        return SampleSegments(segments, totalStrips, isClosed: false);
    }

    /// <summary>
    /// Builds an open Hat / Omega (几字型钢) centerline profile with exactly <paramref name="totalStrips"/> strips.
    /// </summary>
    private static ProfileNode[] BuildHatSectionProfile(int totalStrips)
    {
        // Hat 140x80x30 with slightly inclined webs and rounded bends
        var p0 = new Vector2(-70f, -40f);
        var p1 = new Vector2(-42f, -40f);
        var p2 = new Vector2(-38f, -35f);
        var p3 = new Vector2(-31f, 35f);
        var p4 = new Vector2(-26f, 40f);
        var p5 = new Vector2(26f, 40f);
        var p6 = new Vector2(31f, 35f);
        var p7 = new Vector2(38f, -35f);
        var p8 = new Vector2(42f, -40f);
        var p9 = new Vector2(70f, -40f);

        var segments = new List<ProfileSegment>
        {
            ProfileSegment.Line(p0, p1, StripRegionKind.Flange, "左外翼缘 (Outer Flange)"),
            ProfileSegment.QuadBezier(p1, new Vector2(-39f, -40f), p2, StripRegionKind.Corner, "左下圆角 (Corner)"),
            ProfileSegment.Line(p2, p3, StripRegionKind.Web, "左斜腹板 (Web)"),
            ProfileSegment.QuadBezier(p3, new Vector2(-30f, 40f), p4, StripRegionKind.Corner, "左上圆角 (Corner)"),
            ProfileSegment.Line(p4, p5, StripRegionKind.Flat, "顶翼缘 (Top Flange)"),
            ProfileSegment.QuadBezier(p5, new Vector2(30f, 40f), p6, StripRegionKind.Corner, "右上圆角 (Corner)"),
            ProfileSegment.Line(p6, p7, StripRegionKind.Web, "右斜腹板 (Web)"),
            ProfileSegment.QuadBezier(p7, new Vector2(39f, -40f), p8, StripRegionKind.Corner, "右下圆角 (Corner)"),
            ProfileSegment.Line(p8, p9, StripRegionKind.Flange, "右外翼缘 (Outer Flange)")
        };

        return SampleSegments(segments, totalStrips, isClosed: false);
    }

    /// <summary>
    /// Builds the closed ST170x170 R40 (t=3.0 mm) centerline loop per docs/05-contracts.md:
    /// centerline side = 170 - t = 167 mm, centerline radius = 40 - t/2 = 38.5 mm.
    /// Straight walls and corner arcs are discretized separately; loop closes cleanly on node 0.
    /// </summary>
    private static ProfileNode[] BuildSt170ClosedProfile(int totalStrips)
    {
        const float outerWidth = 170f;
        const float thickness = 3.0f;
        const float outerRadius = 40f;

        float halfSide = (outerWidth - thickness) * 0.5f;   // 83.5 mm
        float midRadius = outerRadius - thickness * 0.5f;   // 38.5 mm
        float flatHalf = halfSide - midRadius;              // 45.0 mm (straight length = 90.0 mm)

        // Counter-clockwise closed loop starting at top-right flat/arc transition
        var segments = new List<ProfileSegment>
        {
            // Top-right corner arc (0° -> 90°)
            ProfileSegment.Arc(new Vector2(flatHalf, flatHalf), midRadius, 0f, MathF.PI * 0.5f, StripRegionKind.Corner, "右上大圆角 (Corner R38.5)"),
            // Top flat wall (+flatHalf -> -flatHalf at z = +halfSide)
            ProfileSegment.Line(new Vector2(flatHalf, halfSide), new Vector2(-flatHalf, halfSide), StripRegionKind.Flat, "顶板直段 (Top Flat)"),
            // Top-left corner arc (90° -> 180°)
            ProfileSegment.Arc(new Vector2(-flatHalf, flatHalf), midRadius, MathF.PI * 0.5f, MathF.PI, StripRegionKind.Corner, "左上大圆角 (Corner R38.5)"),
            // Left flat wall (+flatHalf -> -flatHalf at x = -halfSide)
            ProfileSegment.Line(new Vector2(-halfSide, flatHalf), new Vector2(-halfSide, -flatHalf), StripRegionKind.Flat, "左板直段 (Left Flat)"),
            // Bottom-left corner arc (180° -> 270°)
            ProfileSegment.Arc(new Vector2(-flatHalf, -flatHalf), midRadius, MathF.PI, MathF.PI * 1.5f, StripRegionKind.Corner, "左下大圆角 (Corner R38.5)"),
            // Bottom flat wall (-flatHalf -> +flatHalf at z = -halfSide)
            ProfileSegment.Line(new Vector2(-flatHalf, -halfSide), new Vector2(flatHalf, -halfSide), StripRegionKind.Flat, "底板直段 (Bottom Flat)"),
            // Bottom-right corner arc (270° -> 360°)
            ProfileSegment.Arc(new Vector2(flatHalf, -flatHalf), midRadius, MathF.PI * 1.5f, MathF.PI * 2f, StripRegionKind.Corner, "右下大圆角 (Corner R38.5)"),
            // Right flat wall (-flatHalf -> +flatHalf at x = +halfSide), closing back to node 0
            ProfileSegment.Line(new Vector2(halfSide, -flatHalf), new Vector2(halfSide, flatHalf), StripRegionKind.Flat, "右板直段 (Right Flat)")
        };

        return SampleSegments(segments, totalStrips, isClosed: true);
    }

    private static ProfileNode[] SampleSegments(
        List<ProfileSegment> segments,
        int totalStrips,
        bool isClosed)
    {
        // Allocate at least 1 strip per segment proportionally by arc length so sum == totalStrips
        int segCount = segments.Count;
        var counts = new int[segCount];
        float totalLen = 0f;
        for (int i = 0; i < segCount; i++)
        {
            totalLen += segments[i].Length;
            counts[i] = 1;
        }

        int remaining = Math.Max(0, totalStrips - segCount);
        var fractions = new (int Index, float Frac)[segCount];
        int assigned = 0;

        for (int i = 0; i < segCount; i++)
        {
            float ideal = remaining * (segments[i].Length / totalLen);
            int extra = (int)MathF.Floor(ideal);
            counts[i] += extra;
            assigned += extra;
            fractions[i] = (i, ideal - extra);
        }

        int leftover = remaining - assigned;
        Array.Sort(fractions, (a, b) => b.Frac.CompareTo(a.Frac));
        for (int i = 0; i < leftover; i++)
        {
            counts[fractions[i % segCount].Index]++;
        }

        int nodeCount = isClosed ? totalStrips : totalStrips + 1;
        var nodes = new ProfileNode[nodeCount];
        int cursor = 0;
        float runningLen = 0f;

        for (int s = 0; s < segCount; s++)
        {
            var seg = segments[s];
            int nSub = counts[s];
            for (int k = 0; k < nSub; k++)
            {
                float t = (float)k / nSub;
                var pos = seg.EvaluatePosition(t);
                var tan = Vector2.Normalize(seg.EvaluateTangent(t));
                // Right-hand outward normal for CCW loop in (x, z)
                var normal = new Vector2(tan.Y, -tan.X);
                float arcS = (runningLen + seg.Length * t) / totalLen;

                nodes[cursor++] = new ProfileNode(
                    pos.X,
                    pos.Y,
                    normal.X,
                    normal.Y,
                    arcS,
                    seg.RegionKind,
                    seg.RegionLabel,
                    t);
            }
            runningLen += seg.Length;
        }

        if (!isClosed)
        {
            var lastSeg = segments[^1];
            var endPos = lastSeg.EvaluatePosition(1f);
            var endTan = Vector2.Normalize(lastSeg.EvaluateTangent(1f));
            var endNormal = new Vector2(endTan.Y, -endTan.X);
            nodes[cursor] = new ProfileNode(
                endPos.X,
                endPos.Y,
                endNormal.X,
                endNormal.Y,
                1f,
                lastSeg.RegionKind,
                lastSeg.RegionLabel,
                1f);
        }

        return nodes;
    }

    private readonly struct ProfileSegment
    {
        private enum SegmentKind { Line, Arc, QuadBezier }

        private readonly SegmentKind _kind;
        private readonly Vector2 _p0;
        private readonly Vector2 _p1;
        private readonly Vector2 _p2;
        private readonly float _radius;
        private readonly float _startAngle;
        private readonly float _endAngle;

        public StripRegionKind RegionKind { get; }
        public string RegionLabel { get; }
        public float Length { get; }

        private ProfileSegment(
            SegmentKind kind,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            float radius,
            float startAngle,
            float endAngle,
            StripRegionKind regionKind,
            string regionLabel,
            float length)
        {
            _kind = kind;
            _p0 = p0;
            _p1 = p1;
            _p2 = p2;
            _radius = radius;
            _startAngle = startAngle;
            _endAngle = endAngle;
            RegionKind = regionKind;
            RegionLabel = regionLabel;
            Length = MathF.Max(length, 1e-4f);
        }

        public static ProfileSegment Line(Vector2 a, Vector2 b, StripRegionKind kind, string label) =>
            new(SegmentKind.Line, a, b, default, 0f, 0f, 0f, kind, label, Vector2.Distance(a, b));

        public static ProfileSegment Arc(Vector2 center, float radius, float startAngle, float endAngle, StripRegionKind kind, string label) =>
            new(SegmentKind.Arc, center, default, default, radius, startAngle, endAngle, kind, label, MathF.Abs(endAngle - startAngle) * radius);

        public static ProfileSegment QuadBezier(Vector2 p0, Vector2 p1, Vector2 p2, StripRegionKind kind, string label)
        {
            float approxLen = (Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2) + Vector2.Distance(p0, p2)) * 0.5f;
            return new(SegmentKind.QuadBezier, p0, p1, p2, 0f, 0f, 0f, kind, label, approxLen);
        }

        public Vector2 EvaluatePosition(float t) => _kind switch
        {
            SegmentKind.Line => Vector2.Lerp(_p0, _p1, t),
            SegmentKind.Arc => EvaluateArcPosition(t),
            SegmentKind.QuadBezier => EvaluateQuadBezierPosition(t),
            _ => _p0
        };

        public Vector2 EvaluateTangent(float t) => _kind switch
        {
            SegmentKind.Line => _p1 - _p0,
            SegmentKind.Arc => EvaluateArcTangent(t),
            SegmentKind.QuadBezier => 2f * (1f - t) * (_p1 - _p0) + 2f * t * (_p2 - _p1),
            _ => Vector2.UnitX
        };

        private Vector2 EvaluateArcPosition(float t)
        {
            float a = _startAngle + (_endAngle - _startAngle) * t;
            return new Vector2(_p0.X + MathF.Cos(a) * _radius, _p0.Y + MathF.Sin(a) * _radius);
        }

        private Vector2 EvaluateArcTangent(float t)
        {
            float a = _startAngle + (_endAngle - _startAngle) * t;
            float dir = _endAngle >= _startAngle ? 1f : -1f;
            return new Vector2(-MathF.Sin(a) * dir, MathF.Cos(a) * dir);
        }

        private Vector2 EvaluateQuadBezierPosition(float t)
        {
            float u = 1f - t;
            return u * u * _p0 + 2f * u * t * _p1 + t * t * _p2;
        }
    }
}
