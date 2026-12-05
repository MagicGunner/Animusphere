using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.ModePreview3D.Contracts;

namespace Animusphere.ModePreview3D.DataSources;

/// <summary>
/// Read-only loader for archived frozen MATLAB CUFSM benchmark modal data
/// (<c>benchmarks/fixtures/official_batchcufsm5</c>).
/// Converts lengths and translational DOFs from inches to canonical mm (25.4 mm/in) while preserving
/// dimensionless slope rotations R (rad) for exact Task F Hermite reconstruction.
/// Never invokes any Animusphere eigenvalue solver.
/// </summary>
public sealed class FrozenMatlabFixtureLoader
{
    public const double InchesToMillimeters = 25.4;
    private const string RelativeFixtureDir = "benchmarks/fixtures/official_batchcufsm5";

    private sealed record FrozenStationPreset(
        string CaseKey,
        string DisplayName,
        string ShortDescription,
        int LengthIndexZeroBased);

    private static readonly FrozenStationPreset[] Presets =
    [
        new("frozen-official-c-local",
            "冻结基准 · 官方 C 截面 (局部屈曲区, a≈95.6 mm)",
            "official_batchcufsm5 冻结 MATLAB 基准振型 (len_020, 19节点/18条带, 开口卷边槽钢)",
            19),
        new("frozen-official-c-distortional",
            "冻结基准 · 官方 C 截面 (畸变屈曲区, a≈674.6 mm)",
            "official_batchcufsm5 冻结 MATLAB 基准振型 (len_048, 19节点/18条带, 开口卷边槽钢)",
            47),
        new("frozen-official-c-global",
            "冻结基准 · 官方 C 截面 (整体弯扭区, a≈5867.7 mm)",
            "official_batchcufsm5 冻结 MATLAB 基准振型 (len_084, 19节点/18条带, 开口卷边槽钢)",
            83)
    ];

    private readonly string? _fixtureDirectory;
    private SectionMesh? _cachedMesh;
    private double[]? _cachedHalfWavelengthsIn;
    private double[][]? _cachedLoadFactors;
    private double[]? _cachedShapes;
    private int _dofCount;
    private int _modeCount;
    private int _lengthCount;
    private string? _shapesSha256;

    public FrozenMatlabFixtureLoader(string? repoRootOrFixtureDir = null)
    {
        _fixtureDirectory = ResolveFixtureDirectory(repoRootOrFixtureDir);
    }

    public bool IsAvailable => _fixtureDirectory is not null;

    public IReadOnlyList<ModePreviewCaseDescriptor> GetDescriptors()
    {
        if (!IsAvailable)
        {
            return [];
        }

        return Presets.Select(p => new ModePreviewCaseDescriptor(
            CaseKey: p.CaseKey,
            DisplayName: p.DisplayName,
            GroupLabel: "冻结 MATLAB 官方基准 (只读)",
            ProvenanceKind: PreviewDataProvenanceKind.FrozenBenchmarkFixture,
            TopologyKind: SectionTopologyKind.Open,
            ShortDescription: p.ShortDescription)).ToArray();
    }

    public bool CanHandle(string caseKey)
        => IsAvailable && Presets.Any(p => string.Equals(p.CaseKey, caseKey, StringComparison.Ordinal));

    public ModePreviewInputPackage LoadPreset(
        string caseKey,
        int modeIndex,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip,
        CancellationToken cancellationToken = default)
    {
        FrozenStationPreset preset = Presets.FirstOrDefault(p => string.Equals(p.CaseKey, caseKey, StringComparison.Ordinal))
            ?? throw new KeyNotFoundException($"Unknown frozen fixture case key '{caseKey}'.");

        return LoadByLengthIndex(
            caseKey,
            preset.DisplayName,
            preset.LengthIndexZeroBased,
            modeIndex,
            longitudinalSegmentsPerHalfWave,
            transverseSegmentsPerStrip,
            cancellationToken);
    }

    public ModePreviewInputPackage LoadByLengthIndex(
        string caseId,
        string displayTitle,
        int lengthIndexZeroBased,
        int modeIndex,
        int longitudinalSegmentsPerHalfWave,
        int transverseSegmentsPerStrip,
        CancellationToken cancellationToken = default)
    {
        EnsureLoaded(cancellationToken);

        int clampedLengthIdx = Math.Clamp(lengthIndexZeroBased, 0, _lengthCount - 1);
        int clampedModeIdx = Math.Clamp(modeIndex, 1, _modeCount);
        int modeZero = clampedModeIdx - 1;

        SectionMesh mesh = _cachedMesh!;
        double halfWaveMm = _cachedHalfWavelengthsIn![clampedLengthIdx] * InchesToMillimeters;
        double loadFactor = _cachedLoadFactors![clampedLengthIdx][modeZero];

        // Column-major shape [dofCount, modeCount, lengthCount] = [76, 10, 100].
        // Index = dof + dofCount * (modeZero + modeCount * clampedLengthIdx).
        int offset = _dofCount * (modeZero + _modeCount * clampedLengthIdx);
        int nodeCount = mesh.Nodes.Count;
        var rawMm = new double[_dofCount];
        int halfBlock = 2 * nodeCount;

        for (int i = 0; i < _dofCount; i++)
        {
            double val = _cachedShapes![offset + i];
            // Within single term:
            //   [0 .. 2n-1]  : U_0, V_0, ..., U_{n-1}, V_{n-1} (length -> scale by 25.4 mm/in)
            //   [2n .. 4n-1] : W_0, R_0, ..., W_{n-1}, R_{n-1} (W length -> scale by 25.4; R slope rad -> keep 1.0)
            bool isRotationR = i >= halfBlock && ((i - halfBlock) % 2 == 1);
            rawMm[i] = isRotationR ? val : val * InchesToMillimeters;
        }

        double maxAbs = 0.0;
        for (int i = 0; i < rawMm.Length; i++)
        {
            double a = Math.Abs(rawMm[i]);
            if (a > maxAbs) maxAbs = a;
        }

        var dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), [1]);
        var classification = ModeClassificationResult.CreateUnclassified(
            "冻结 MATLAB 官方基准振型（仅用于 M-Preview 三维重构与显示验证，非 Animusphere 求解结果且未执行分类认证）。");

        var mode = new BucklingMode(
            modeIndex: clampedModeIdx,
            loadFactorLambda: loadFactor,
            criticalAxialForceN: 0.0,
            criticalMomentXMxNmm: 0.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: rawMm,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.Custom,
            preNormalizationScale: maxAbs > 1e-15 ? maxAbs : 1.0,
            normalizedResidual: 0.0,
            clusterId: 0,
            classification: classification);

        var request = new ModeSamplingRequest(
            caseId: caseId,
            mesh: mesh,
            mode: mode,
            lengthKind: LengthParameterKind.HalfWavelength,
            lengthMm: halfWaveMm,
            endCondition: EndConditionKind.SimplySupported,
            longitudinalSegmentsPerHalfWave: Math.Max(2, longitudinalSegmentsPerHalfWave),
            transverseSegmentsPerStrip: Math.Max(1, transverseSegmentsPerStrip),
            crossSectionSlicePositionsXi: [0.5]);

        var provenance = new ModePreviewProvenance(
            ProvenanceKind: PreviewDataProvenanceKind.FrozenBenchmarkFixture,
            ProvenanceTag: ModePreviewProvenance.FrozenBenchmarkTag,
            BannerText: $"冻结基准模态数据 · official_batchcufsm5 (len_{clampedLengthIdx + 1:D3}, Mode #{clampedModeIdx}) — 非本程序求解结果",
            CaseId: caseId,
            DisplayTitle: displayTitle,
            SectionSummary: $"开口卷边槽钢 (official_batchcufsm5, {mesh.Nodes.Count} 节点 / {mesh.Strips.Count} 条带, t=2.54 mm, 半波长 a={halfWaveMm:F1} mm)",
            TopologyKind: mesh.TopologyKind,
            LengthKind: LengthParameterKind.HalfWavelength,
            LengthMm: halfWaveMm,
            EndCondition: EndConditionKind.SimplySupported,
            LongitudinalTerms: [1],
            ModeIndex: clampedModeIdx,
            ReferenceLoadFactorLambda: loadFactor,
            ClassificationNote: "未分类（冻结参考基准，不作为正式工程设计依据）",
            IsLongitudinalDisplayReversed: false,
            SourceFixtureRelativePath: $"{RelativeFixtureDir}/shapes.bin",
            SourceFixtureSha256: _shapesSha256);

        return new ModePreviewInputPackage(
            SectionMesh: mesh,
            Mode: mode,
            SamplingRequest: request,
            Provenance: provenance,
            ReverseLongitudinalDisplay: false);
    }

    private void EnsureLoaded(CancellationToken cancellationToken)
    {
        if (_cachedMesh is not null)
        {
            return;
        }

        if (_fixtureDirectory is null)
        {
            throw new DirectoryNotFoundException("Frozen benchmark fixture directory 'benchmarks/fixtures/official_batchcufsm5' was not found.");
        }

        string metaPath = Path.Combine(_fixtureDirectory, "metadata.json");
        string curvePath = Path.Combine(_fixtureDirectory, "curve.json");
        string shapesMetaPath = Path.Combine(_fixtureDirectory, "shapes.meta.json");
        string shapesBinPath = Path.Combine(_fixtureDirectory, "shapes.bin");

        // 1. Parse nodes & strips from metadata.json (convert in -> mm)
        using (JsonDocument metaDoc = JsonDocument.Parse(File.ReadAllText(metaPath)))
        {
            JsonElement root = metaDoc.RootElement;
            JsonElement nodesJson = root.GetProperty("nodeBeforeStripmain");
            JsonElement elemsJson = root.GetProperty("elemAfterDoubler");

            var nodes = new List<SectionNode>(nodesJson.GetArrayLength());
            foreach (JsonElement row in nodesJson.EnumerateArray())
            {
                int id = row[0].GetInt32();
                double xMm = row[1].GetDouble() * InchesToMillimeters;
                double zMm = row[2].GetDouble() * InchesToMillimeters;
                nodes.Add(new SectionNode(id, xMm, zMm, NodeDofFlags.AllFree));
            }

            var strips = new List<SectionStrip>(elemsJson.GetArrayLength());
            foreach (JsonElement row in elemsJson.EnumerateArray())
            {
                int id = row[0].GetInt32();
                int n1 = row[1].GetInt32();
                int n2 = row[2].GetInt32();
                double tMm = row[3].GetDouble() * InchesToMillimeters;
                (string regionId, SectionRegionKind regionKind) = ClassifyOfficialCStrip(id);
                strips.Add(new SectionStrip(id, n1, n2, tMm, "MAT-OFFICIAL-REF", regionId, regionKind));
            }

            var customDef = new CustomSectionDefinition(
                nodes,
                strips,
                declaredTopology: SectionTopologyKind.Open,
                preserveInputOrdering: true,
                sourceNote: "Frozen official_batchcufsm5 MATLAB benchmark section converted from inches to mm.");

            var sectionDef = SectionDefinition.FromCustomMesh("official_batchcufsm5_section", "Official CUFSM5 C-Section", customDef);
            var buildResult = SectionMeshBuilder.BuildMesh(sectionDef, cancellationToken);
            if (!buildResult.IsSuccess || buildResult.Value is null)
            {
                throw new InvalidOperationException("Failed to build SectionMesh from official_batchcufsm5 metadata.");
            }

            _cachedMesh = buildResult.Value;
        }

        // 2. Parse curve.json (half-wavelengths & load factors)
        using (JsonDocument curveDoc = JsonDocument.Parse(File.ReadAllText(curvePath)))
        {
            JsonElement root = curveDoc.RootElement;
            JsonElement hwJson = root.GetProperty("halfWavelengths");
            _cachedHalfWavelengthsIn = hwJson.EnumerateArray().Select(e => e.GetDouble()).ToArray();

            JsonElement lfJson = root.GetProperty("loadFactors");
            var lfList = new List<double[]>(lfJson.GetArrayLength());
            foreach (JsonElement row in lfJson.EnumerateArray())
            {
                lfList.Add(row.EnumerateArray().Select(v => v.GetDouble()).ToArray());
            }

            _cachedLoadFactors = lfList.ToArray();
        }

        // 3. Parse shapes.meta.json & shapes.bin
        using (JsonDocument shapesMetaDoc = JsonDocument.Parse(File.ReadAllText(shapesMetaPath)))
        {
            JsonElement shapeArr = shapesMetaDoc.RootElement.GetProperty("shape");
            _dofCount = shapeArr[0].GetInt32();
            _modeCount = shapeArr[1].GetInt32();
            _lengthCount = shapeArr[2].GetInt32();
        }

        byte[] rawBytes = File.ReadAllBytes(shapesBinPath);
        int expectedCount = checked(_dofCount * _modeCount * _lengthCount);
        if (rawBytes.Length != expectedCount * sizeof(double))
        {
            throw new InvalidDataException($"Unexpected shapes.bin byte length: got {rawBytes.Length}, expected {expectedCount * sizeof(double)}.");
        }

        _shapesSha256 = Convert.ToHexStringLower(SHA256.HashData(rawBytes));

        var values = new double[expectedCount];
        ReadOnlySpan<byte> span = rawBytes;
        for (int i = 0; i < expectedCount; i++)
        {
            values[i] = BinaryPrimitives.ReadDoubleLittleEndian(span.Slice(i * sizeof(double), sizeof(double)));
        }

        _cachedShapes = values;
    }

    private static (string RegionId, SectionRegionKind Kind) ClassifyOfficialCStrip(int stripId) => stripId switch
    {
        <= 2 => ("lip-bottom", SectionRegionKind.Lip),
        <= 6 => ("flange-bottom", SectionRegionKind.Flange),
        <= 12 => ("web", SectionRegionKind.Web),
        <= 16 => ("flange-top", SectionRegionKind.Flange),
        _ => ("lip-top", SectionRegionKind.Lip)
    };

    private static string? ResolveFixtureDirectory(string? hintPath)
    {
        if (!string.IsNullOrWhiteSpace(hintPath))
        {
            if (File.Exists(Path.Combine(hintPath, "shapes.bin")))
            {
                return hintPath;
            }

            string underHint = Path.Combine(hintPath, "benchmarks", "fixtures", "official_batchcufsm5");
            if (File.Exists(Path.Combine(underHint, "shapes.bin")))
            {
                return underHint;
            }
        }

        string[] startDirs = [AppContext.BaseDirectory, Environment.CurrentDirectory];
        foreach (string start in startDirs)
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                string candidate = Path.Combine(dir.FullName, "benchmarks", "fixtures", "official_batchcufsm5");
                if (File.Exists(Path.Combine(candidate, "shapes.bin")))
                {
                    return candidate;
                }

                dir = dir.Parent;
            }
        }

        return null;
    }
}
