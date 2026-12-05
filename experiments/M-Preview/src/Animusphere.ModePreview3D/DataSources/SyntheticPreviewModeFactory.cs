using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.ModePreview3D.Contracts;
using Animusphere.ModePreview3D.Scene;

namespace Animusphere.ModePreview3D.DataSources;

/// <summary>
/// Generates explicitly labeled SYNTHETIC preview modal DOF vectors on genuine Task D <see cref="SectionMesh"/>es
/// and reconstructs all 3D shapes through Task F <see cref="ModeShapeSampler"/>.
/// Strictly for UI/rendering/interaction/performance verification — never represents real FSM solver output.
/// </summary>
public sealed class SyntheticPreviewModeFactory
{
    private const string MaterialId = "MAT-SYNTHETIC-PREVIEW";

    private sealed record SyntheticCaseSpec(
        string CaseKey,
        string DisplayName,
        string ShortDescription,
        SectionTopologyKind TopologyKind,
        EndConditionKind DefaultEndCondition,
        double MemberLengthMm,
        int[] DefaultTerms,
        Func<int, int, SectionMesh> BuildSectionMesh,
        Func<SectionMesh, DofMap, int, double[]> BuildSyntheticEigenvector);

    private static readonly SyntheticCaseSpec[] Specs =
    [
        new("synthetic-open-lipped-c",
            "合成预览 · 开口卷边槽钢 C200×75×20×2.0",
            "Task D 预设开口截面 + 合成 DOF 模态向量 + Task F 完整三分量 Hermite 采样 (非求解结果)",
            SectionTopologyKind.Open,
            EndConditionKind.SimplySupported,
            3000.0,
            [1, 3],
            (straightSub, cornerSub) => BuildPresetMesh(
                "synthetic-c200",
                "Synthetic Lipped Channel C200x75x20x2.0",
                new LippedChannelSectionParameters(
                    outerDepthMm: 200.0,
                    outerFlangeWidthMm: 75.0,
                    outerLipLengthMm: 20.0,
                    thicknessMm: 2.0,
                    materialId: MaterialId,
                    outerCornerRadiusMm: 4.0,
                    straightSubdivisions: straightSub,
                    cornerSubdivisions: cornerSub)),
            BuildOpenChannelSyntheticVector),

        new("synthetic-open-plain-u",
            "合成预览 · 开口普通槽钢 U160×60×2.5",
            "Task D 预设开口槽钢 + 合成弯扭/畸变 DOF 向量 + Task F 三维模态采样 (非求解结果)",
            SectionTopologyKind.Open,
            EndConditionKind.SimplySupportedClamped,
            3000.0,
            [1, 2],
            (straightSub, cornerSub) => BuildPresetMesh(
                "synthetic-u160",
                "Synthetic Plain Channel U160x60x2.5",
                new ChannelSectionParameters(
                    outerDepthMm: 160.0,
                    outerFlangeWidthMm: 60.0,
                    thicknessMm: 2.5,
                    materialId: MaterialId,
                    outerCornerRadiusMm: 4.0,
                    straightSubdivisions: straightSub,
                    cornerSubdivisions: cornerSub)),
            BuildOpenChannelSyntheticVector),

        new("synthetic-closed-st170-local",
            "合成预览 · 闭口大圆角方管 ST170×170 R40 (壁板屈曲)",
            "Task D 标准化 ST170 闭口方管 + 多项合成壁板模态 + Task F 采样 (验证闭口接缝与前后壁遮挡)",
            SectionTopologyKind.ClosedSingleLoop,
            EndConditionKind.ClampedClamped,
            4000.0,
            [1, 3, 5],
            (straightSub, cornerSub) => BuildPresetMesh(
                "synthetic-st170-r40",
                "Synthetic ST170x170 R40 t=3.0",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(
                    thicknessTenthsMm: 30,
                    materialId: MaterialId,
                    straightSubdivisions: straightSub,
                    cornerSubdivisions: Math.Max(2, cornerSub))),
            BuildClosedTubeLocalSyntheticVector),

        new("synthetic-closed-st170-global",
            "合成预览 · 闭口大圆角方管 ST170×170 R40 (整体弯曲)",
            "Task D 标准化 ST170 闭口方管 + 合成整体弯曲 DOF 向量 + Task F S-C 端部采样 (非求解结果)",
            SectionTopologyKind.ClosedSingleLoop,
            EndConditionKind.SimplySupportedClamped,
            6000.0,
            [1, 2],
            (straightSub, cornerSub) => BuildPresetMesh(
                "synthetic-st170-global",
                "Synthetic ST170x170 R40 t=3.0 Global",
                RoundedCornerSquareTubeParameters.CreateStandardSt170(
                    thicknessTenthsMm: 30,
                    materialId: MaterialId,
                    straightSubdivisions: straightSub,
                    cornerSubdivisions: Math.Max(2, cornerSub))),
            BuildClosedTubeGlobalSyntheticVector),

        new("synthetic-closed-rhs-160x100",
            "合成预览 · 闭口矩形管 RHS 160×100×3.0 R12",
            "Task D 闭口矩形管 + 合成壁板交替失稳 DOF 向量 + Task F 采样 (非求解结果)",
            SectionTopologyKind.ClosedSingleLoop,
            EndConditionKind.SimplySupported,
            3500.0,
            [1, 2, 3],
            (straightSub, cornerSub) => BuildPresetMesh(
                "synthetic-rhs-160x100",
                "Synthetic RHS 160x100x3.0 R12",
                new RectangularTubeSectionParameters(
                    outerWidthMm: 100.0,
                    outerHeightMm: 160.0,
                    thicknessMm: 3.0,
                    materialId: MaterialId,
                    cornerRadiusMm: 12.0,
                    cornerRadiusBasis: CornerRadiusBasis.OuterRadius,
                    straightSubdivisions: straightSub,
                    cornerSubdivisions: Math.Max(2, cornerSub))),
            BuildClosedTubeLocalSyntheticVector)
    ];

    public IReadOnlyList<ModePreviewCaseDescriptor> GetDescriptors()
        => Specs.Select(s => new ModePreviewCaseDescriptor(
            CaseKey: s.CaseKey,
            DisplayName: s.DisplayName,
            GroupLabel: "合成测试模态 (Task D + Task F, 非求解结果)",
            ProvenanceKind: PreviewDataProvenanceKind.SyntheticPreview,
            TopologyKind: s.TopologyKind,
            ShortDescription: s.ShortDescription)).ToArray();

    public bool CanHandle(string caseKey)
        => Specs.Any(s => string.Equals(s.CaseKey, caseKey, StringComparison.Ordinal));

    public ModePreviewInputPackage CreateCase(
        string caseKey,
        int modeIndex,
        EndConditionKind? overrideEndCondition,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip,
        bool reverseLongitudinalDisplay,
        int straightSubdivisions = 4,
        int cornerSubdivisions = 3)
    {
        SyntheticCaseSpec spec = Specs.FirstOrDefault(s => string.Equals(s.CaseKey, caseKey, StringComparison.Ordinal))
            ?? throw new KeyNotFoundException($"Unknown synthetic preview case '{caseKey}'.");

        EndConditionKind endCondition = overrideEndCondition ?? spec.DefaultEndCondition;
        SectionMesh mesh = spec.BuildSectionMesh(Math.Max(2, straightSubdivisions), Math.Max(1, cornerSubdivisions));
        int clampedMode = Math.Clamp(modeIndex, 1, 4);

        var dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), spec.DefaultTerms);
        double[] rawVec = spec.BuildSyntheticEigenvector(mesh, dofMap, clampedMode);
        double maxAbs = rawVec.Max(v => Math.Abs(v));

        var classification = ModeClassificationResult.CreateUnclassified(
            "合成预览数据 (SYNTHETIC_PREVIEW_DATA_NOT_SOLVER_RESULT)，仅用于三维重构与渲染验证，严禁冒充真实工程分析结果。");

        var mode = new BucklingMode(
            modeIndex: clampedMode,
            loadFactorLambda: 1.0, // Synthetic placeholder; provenance explicitly marks non-solver preview data.
            criticalAxialForceN: 0.0,
            criticalMomentXMxNmm: 0.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: rawVec,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: maxAbs > 1e-15 ? maxAbs : 1.0,
            normalizedResidual: 0.0,
            clusterId: 0,
            classification: classification);

        var request = new ModeSamplingRequest(
            caseId: spec.CaseKey,
            mesh: mesh,
            mode: mode,
            lengthKind: LengthParameterKind.PhysicalMemberLength,
            lengthMm: spec.MemberLengthMm,
            endCondition: endCondition,
            longitudinalSegmentsPerHalfWave: Math.Max(2, longitudinalSegmentsPerHalfWave),
            transverseSegmentsPerStrip: Math.Max(1, transverseSegmentsPerStrip),
            crossSectionSlicePositionsXi: [0.5]);

        string bcLabel = FormatEndCondition(endCondition, reverseLongitudinalDisplay);
        string termsText = string.Join(",", spec.DefaultTerms);
        var provenance = new ModePreviewProvenance(
            ProvenanceKind: PreviewDataProvenanceKind.SyntheticPreview,
            ProvenanceTag: ModePreviewProvenance.SyntheticPreviewTag,
            BannerText: $"合成预览数据 (SYNTHETIC_PREVIEW_DATA) · {spec.TopologyKind} · {bcLabel} · 项集 [{termsText}] — 非真实工程求解结果",
            CaseId: spec.CaseKey,
            DisplayTitle: spec.DisplayName,
            SectionSummary: $"{(spec.TopologyKind == SectionTopologyKind.Open ? "开口" : "闭口")}薄壁构件 ({mesh.Nodes.Count} 节点 / {mesh.Strips.Count} 条带, L={spec.MemberLengthMm:F0} mm, {bcLabel})",
            TopologyKind: mesh.TopologyKind,
            LengthKind: LengthParameterKind.PhysicalMemberLength,
            LengthMm: spec.MemberLengthMm,
            EndCondition: endCondition,
            LongitudinalTerms: spec.DefaultTerms,
            ModeIndex: clampedMode,
            ReferenceLoadFactorLambda: null,
            ClassificationNote: "未分类（合成预览测试数据 — 禁止作为工程分析结论）",
            IsLongitudinalDisplayReversed: reverseLongitudinalDisplay);

        return new ModePreviewInputPackage(
            SectionMesh: mesh,
            Mode: mode,
            SamplingRequest: request,
            Provenance: provenance,
            ReverseLongitudinalDisplay: reverseLongitudinalDisplay);
    }

    /// <summary>
    /// Builds a genuine Task D + Task F sampled scene tuned to a requested triangle count tier
    /// (e.g., 2k / 10k / 30k / 50k / 100k / 200k) for deterministic CPU rendering benchmarks.
    /// </summary>
    public BucklingRenderScene CreateBenchmarkScene(
        string caseKey,
        int targetTriangles,
        EndConditionKind endCondition = EndConditionKind.SimplySupported)
    {
        // Choose clean Task D strip subdivisions and Task F sampling parameters to hit target triangle tiers cleanly.
        (int straightSub, int cornerSub, int transPerStrip, int longPerHalfWave) = targetTriangles switch
        {
            <= 3_000 => (4, 2, 1, 12),
            <= 12_000 => (6, 4, 2, 16),
            <= 35_000 => (8, 4, 3, 28),
            <= 60_000 => (8, 6, 4, 32),
            <= 120_000 => (10, 6, 4, 48),
            _ => (12, 8, 5, 64)
        };

        var pkg = CreateCase(
            caseKey: caseKey,
            modeIndex: 1,
            overrideEndCondition: endCondition,
            longitudinalSegmentsPerHalfWave: longPerHalfWave,
            transverseSegmentsPerStrip: transPerStrip,
            reverseLongitudinalDisplay: false,
            straightSubdivisions: straightSub,
            cornerSubdivisions: cornerSub);

        return SampledModeRenderAdapter.SampleAndBuild(pkg);
    }

    private static SectionMesh BuildPresetMesh(string id, string name, PresetSectionParameters parameters)
    {
        var def = SectionDefinition.FromPreset(id, name, parameters);
        var result = SectionMeshBuilder.BuildMesh(def);
        if (!result.IsSuccess || result.Value is null)
        {
            throw new InvalidOperationException($"Preset section '{id}' failed to build: {string.Join("; ", result.Diagnostics.Select(d => d.Reason))}");
        }

        return result.Value;
    }

    private static double[] BuildOpenChannelSyntheticVector(SectionMesh mesh, DofMap dofMap, int modeIndex)
    {
        var vec = new double[dofMap.TotalDofCount];
        double minX = mesh.Nodes.Min(n => n.XMm);
        double maxX = mesh.Nodes.Max(n => n.XMm);
        double minZ = mesh.Nodes.Min(n => n.ZMm);
        double maxZ = mesh.Nodes.Max(n => n.ZMm);
        double midX = 0.5 * (minX + maxX);
        double midZ = 0.5 * (minZ + maxZ);
        double halfH = Math.Max(1.0, 0.5 * (maxZ - minZ));
        double width = Math.Max(1.0, maxX - minX);

        for (int t = 0; t < dofMap.TermCount; t++)
        {
            double termWeight = t == 0 ? 1.0 : (t == 1 ? 0.42 : 0.25);
            for (int n = 0; n < mesh.Nodes.Count; n++)
            {
                SectionNode node = mesh.Nodes[n];
                double xn = (node.XMm - minX) / width;         // 0 at web, 1 at lip
                double zn = (node.ZMm - midZ) / halfH;         // -1..+1

                double u, v, w, r;
                if (modeIndex == 1)
                {
                    // Synthetic local buckling pattern: web out-of-plane bulge + flange breathing
                    double webBulge = Math.Cos(0.5 * Math.PI * zn) * Math.Exp(-3.0 * xn);
                    double flangeWave = Math.Sin(Math.PI * xn) * (zn >= 0 ? 1.0 : -0.75);
                    u = 1.0 * webBulge + 0.18 * xn * zn;
                    w = 0.65 * flangeWave;
                    v = 0.14 * zn * (0.5 - xn);
                    r = (0.012 * Math.Sin(Math.PI * zn) * (1.0 - xn)) + (0.010 * Math.Cos(Math.PI * xn));
                }
                else if (modeIndex == 2)
                {
                    // Synthetic distortional buckling pattern: flange-lip rotation opening/closing
                    u = 0.45 * zn * xn + 0.22 * (1.0 - Math.Abs(zn));
                    w = 1.0 * xn * (zn >= 0 ? 1.0 : -0.85);
                    v = 0.20 * xn * zn;
                    r = 0.018 * (zn >= 0 ? 1.0 : -1.0) * xn;
                }
                else
                {
                    // Synthetic global flexural-torsional pattern
                    double twist = 0.0085 * (modeIndex == 3 ? 1.0 : -1.0);
                    u = 0.95 - twist * (node.ZMm - midZ);
                    w = 0.35 + twist * (node.XMm - midX);
                    v = 0.18 * zn;
                    r = twist;
                }

                vec[dofMap.GetIndexBySlot(t, n, DofKind.U)] = u * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.V)] = v * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.W)] = w * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.R)] = r * termWeight;
            }
        }

        NormalizeMaxAbs(vec);
        return vec;
    }

    private static double[] BuildClosedTubeLocalSyntheticVector(SectionMesh mesh, DofMap dofMap, int modeIndex)
    {
        var vec = new double[dofMap.TotalDofCount];
        double cx = 0.5 * (mesh.Nodes.Min(n => n.XMm) + mesh.Nodes.Max(n => n.XMm));
        double cz = 0.5 * (mesh.Nodes.Min(n => n.ZMm) + mesh.Nodes.Max(n => n.ZMm));
        double halfW = Math.Max(1.0, 0.5 * (mesh.Nodes.Max(n => n.XMm) - mesh.Nodes.Min(n => n.XMm)));
        double halfH = Math.Max(1.0, 0.5 * (mesh.Nodes.Max(n => n.ZMm) - mesh.Nodes.Min(n => n.ZMm)));

        int angularLobes = modeIndex switch
        {
            1 => 2, // Classic 4-wall alternating in/out local plate buckling (cos(2*theta))
            2 => 3, // Asymmetric 3-lobe wall pattern
            _ => 4
        };

        for (int t = 0; t < dofMap.TermCount; t++)
        {
            double termWeight = t == 0 ? 0.35 : (t == 1 ? 1.0 : 0.45);
            for (int n = 0; n < mesh.Nodes.Count; n++)
            {
                SectionNode node = mesh.Nodes[n];
                double dx = node.XMm - cx;
                double dz = node.ZMm - cz;
                double rad = Math.Max(1e-6, double.Hypot(dx, dz));
                double nx = dx / rad;
                double nz = dz / rad;
                double theta = Math.Atan2(dz, dx);

                // Smooth wall-centered bulge peaking on flat walls and attenuating gently at rounded corners
                double lobe = Math.Cos(angularLobes * theta + (t * 0.35));
                double cornerDamp = 0.25 + 0.75 * Math.Pow(Math.Max(Math.Abs(dx / halfW), Math.Abs(dz / halfH)), 2.0);
                double radialAmp = lobe * cornerDamp;

                double u = radialAmp * nx;
                double w = radialAmp * nz;
                double v = 0.14 * Math.Sin(angularLobes * theta);
                double r = -0.012 * angularLobes * Math.Sin(angularLobes * theta) * cornerDamp;

                vec[dofMap.GetIndexBySlot(t, n, DofKind.U)] = u * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.V)] = v * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.W)] = w * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.R)] = r * termWeight;
            }
        }

        NormalizeMaxAbs(vec);
        return vec;
    }

    private static double[] BuildClosedTubeGlobalSyntheticVector(SectionMesh mesh, DofMap dofMap, int modeIndex)
    {
        var vec = new double[dofMap.TotalDofCount];
        double cx = 0.5 * (mesh.Nodes.Min(n => n.XMm) + mesh.Nodes.Max(n => n.XMm));
        double cz = 0.5 * (mesh.Nodes.Min(n => n.ZMm) + mesh.Nodes.Max(n => n.ZMm));
        double halfH = Math.Max(1.0, 0.5 * (mesh.Nodes.Max(n => n.ZMm) - mesh.Nodes.Min(n => n.ZMm)));

        for (int t = 0; t < dofMap.TermCount; t++)
        {
            double termWeight = t == 0 ? 1.0 : 0.28;
            for (int n = 0; n < mesh.Nodes.Count; n++)
            {
                SectionNode node = mesh.Nodes[n];
                double dx = node.XMm - cx;
                double dz = node.ZMm - cz;

                double u = modeIndex == 1 ? 1.0 : 0.65;
                double w = modeIndex == 1 ? 0.22 : 0.85;
                double v = -0.18 * (dx / halfH) - 0.12 * (dz / halfH);
                double r = 0.0025 * (modeIndex == 2 ? 1.0 : 0.35);

                vec[dofMap.GetIndexBySlot(t, n, DofKind.U)] = u * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.V)] = v * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.W)] = w * termWeight;
                vec[dofMap.GetIndexBySlot(t, n, DofKind.R)] = r * termWeight;
            }
        }

        NormalizeMaxAbs(vec);
        return vec;
    }

    private static void NormalizeMaxAbs(double[] vec)
    {
        double maxAbs = 0.0;
        for (int i = 0; i < vec.Length; i++)
        {
            double a = Math.Abs(vec[i]);
            if (a > maxAbs) maxAbs = a;
        }

        if (maxAbs > 1e-15)
        {
            double inv = 1.0 / maxAbs;
            for (int i = 0; i < vec.Length; i++)
            {
                vec[i] *= inv;
            }
        }
    }

    private static string FormatEndCondition(EndConditionKind bc, bool reversed) => bc switch
    {
        EndConditionKind.SimplySupported => "S-S (简支-简支)",
        EndConditionKind.ClampedClamped => "C-C (固支-固支)",
        EndConditionKind.SimplySupportedClamped => reversed ? "C-S (S-C 反向显示映射)" : "S-C (y=0 简支 / y=L 固支)",
        _ => bc.ToString()
    };
}
