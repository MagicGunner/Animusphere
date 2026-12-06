using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;

namespace Animusphere.Experiments.Cert.JExporter;

/// <summary>
/// Exports actual Task J assembled (K, Kg) reduced matrices for CERT online certification.
/// Reads only frozen benchmark JSON definitions; writes binary float64 row-major files and
/// a SHA-256 manifest to the caller-specified external output directory.
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: JExporter <repoRoot> <outDir>");
            return 2;
        }

        string repoRoot = Path.GetFullPath(args[0]);
        string outDir = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(outDir);

        string fixturesDir = Path.Combine(repoRoot, "benchmarks", "fixtures");
        var records = new List<ExportRecord>();

        ExportClosedBoxCases(fixturesDir, outDir, records);
        ExportOfficialProbes(fixturesDir, outDir, records);
        ExportDerivedMultiTermAndPureBending(fixturesDir, outDir, records);

        string manifestPath = Path.Combine(outDir, "j_manifest.json");
        string json = JsonSerializer.Serialize(records, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(manifestPath, json);
        Console.WriteLine($"Exported {records.Count} J-assembled matrix pairs to {outDir}");
        return 0;
    }

    private static void ExportClosedBoxCases(string fixturesDir, string outDir, List<ExportRecord> records)
    {
        string path = Path.Combine(fixturesDir, "derived_small_suite", "closed_box.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement root = doc.RootElement;
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");

        (SectionMesh mesh, NodalStressEntry[] uniformStresses) = ReadMeshAndStresses(
            "derived_closed_box",
            SectionTopologyKind.ClosedSingleLoop,
            root.GetProperty("nodeUniform1MPa"),
            root.GetProperty("elem"),
            steel.Id);

        (_, NodalStressEntry[] frozenPbStresses) = ReadMeshAndStresses(
            "derived_closed_box_pb_frozen",
            SectionTopologyKind.ClosedSingleLoop,
            root.GetProperty("nodePureBending1kNm"),
            root.GetProperty("elem"),
            steel.Id);

        // 1. J-01 primary case: closed box pure bending +1 kN*m via E centroidal stress
        LoadingDefinition pureBending = LoadingDefinition.FromCentroidalResultants(
            "box-pb-1knm",
            new CentroidalLoadingInput(axialForceN: 0.0, momentXMxNmm: 1e6, momentZMzNmm: 0.0),
            "closed_box_benchmark");
        AssembledSystemMatrices pbCentroid = RequireSuccess(
            GlobalMatrixAssembler.Assemble(
                mesh, steel, pureBending,
                LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.SimplySupported, [1, 2, 3])),
            "J01_PB_Centroid");
        records.Add(WriteCase(outDir, "J01_PB_Centroid", pbCentroid, request: 6,
            "J assembled closed_box 170x170x4 S-S L=3000 m=[1,2,3] +1kNm via E centroidal stress"));

        // 2. J-01 variant: same geometry/terms with frozen MATLAB nodal stresses
        AssembledSystemMatrices pbFrozen = RequireSuccess(
            GlobalMatrixAssembler.Assemble(
                mesh, steel, frozenPbStresses,
                LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.SimplySupported, [1, 2, 3])),
            "J01_PB_FrozenStress");
        records.Add(WriteCase(outDir, "J01_PB_FrozenStress", pbFrozen, request: 6,
            "J assembled closed_box 170x170x4 S-S L=3000 m=[1,2,3] +1kNm via frozen MATLAB nodal stresses"));

        // 3. J closed box uniform compression S-S a=200mm (32x32, known 6/7 boundary cluster)
        AssembledSystemMatrices ssComp = RequireSuccess(
            GlobalMatrixAssembler.Assemble(
                mesh, steel, uniformStresses,
                LongitudinalExpansionSpec.ForHalfWavelength(200.0)),
            "J_Box_SS_UniformComp_a200");
        records.Add(WriteCase(outDir, "J_Box_SS_UniformComp_a200", ssComp, request: 6,
            "J assembled closed_box 170x170x4 S-S a=200mm uniform 1 MPa compression"));

        // 4. J closed box uniform compression C-C L=3000mm m=[1,2,3] (96x96, known 6/7 boundary cluster)
        AssembledSystemMatrices ccComp = RequireSuccess(
            GlobalMatrixAssembler.Assemble(
                mesh, steel, uniformStresses,
                LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.ClampedClamped, [1, 2, 3])),
            "J_Box_CC_UniformComp_L3000");
        records.Add(WriteCase(outDir, "J_Box_CC_UniformComp_L3000", ccComp, request: 6,
            "J assembled closed_box 170x170x4 C-C L=3000 m=[1,2,3] uniform 1 MPa compression"));
    }

    private static void ExportOfficialProbes(string fixturesDir, string outDir, List<ExportRecord> records)
    {
        string officialDir = Path.Combine(fixturesDir, "official_batchcufsm5");
        using JsonDocument metaDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(officialDir, "metadata.json")));
        JsonElement meta = metaDoc.RootElement;
        MaterialDefinition mat = ReadMaterial(meta.GetProperty("prop"), "mat-100", UnitSystemId.UpstreamPreserved);
        (SectionMesh mesh, NodalStressEntry[] stresses) = ReadMeshAndStresses(
            "official_batchcufsm5",
            SectionTopologyKind.Open,
            meta.GetProperty("nodeBeforeStripmain"),
            meta.GetProperty("elemAfterDoubler"),
            mat.Id);

        foreach (int idx in new[] { 1, 55, 100 })
        {
            string probePath = Path.Combine(officialDir, "probes", $"len_{idx:D3}", "probe.json");
            using JsonDocument probeDoc = JsonDocument.Parse(File.ReadAllText(probePath));
            double a = probeDoc.RootElement.GetProperty("halfWavelength").GetDouble();
            AssembledSystemMatrices sys = RequireSuccess(
                GlobalMatrixAssembler.Assemble(mesh, mat, stresses, LongitudinalExpansionSpec.ForHalfWavelength(a)),
                $"J_Official_len_{idx:D3}");
            records.Add(WriteCase(outDir, $"J_Official_len_{idx:D3}", sys, request: 10,
                $"J assembled official_batchcufsm5 probe len_{idx:D3} a={a}"));
        }
    }

    private static void ExportDerivedMultiTermAndPureBending(string fixturesDir, string outDir, List<ExportRecord> records)
    {
        string smallDir = Path.Combine(fixturesDir, "derived_small_suite");

        // Multi-term C-C [1,3,5] and S-C [1,2,3]
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "bc_multiterm.json"))))
        {
            JsonElement root = doc.RootElement;
            MaterialDefinition mat = ReadMaterial(root.GetProperty("prop"), "mat-100", UnitSystemId.UpstreamPreserved);
            (SectionMesh mesh, NodalStressEntry[] stresses) = ReadMeshAndStresses(
                "derived_bc_multiterm", SectionTopologyKind.Open,
                root.GetProperty("node"), root.GetProperty("elem"), mat.Id);

            foreach (string subId in new[] { "cc_135", "sc_123" })
            {
                JsonElement sub = root.GetProperty("cases").EnumerateArray()
                    .Single(c => string.Equals(c.GetProperty("subcaseId").GetString(), subId, StringComparison.Ordinal));
                EndConditionKind bc = sub.GetProperty("BC").GetString() switch
                {
                    "S-S" => EndConditionKind.SimplySupported,
                    "C-C" => EndConditionKind.ClampedClamped,
                    "S-C" => EndConditionKind.SimplySupportedClamped,
                    var s => throw new InvalidDataException($"Unknown BC: {s}")
                };
                double length = sub.GetProperty("physicalLength").GetDouble();
                int[] terms = [.. sub.GetProperty("m_a").EnumerateArray().Select(e => e.GetInt32())];
                AssembledSystemMatrices sys = RequireSuccess(
                    GlobalMatrixAssembler.Assemble(mesh, mat, stresses, LongitudinalExpansionSpec.ForPhysicalMember(length, bc, terms)),
                    $"J_Derived_{subId}");
                records.Add(WriteCase(outDir, $"J_Derived_{subId}", sys, request: 6,
                    $"J assembled derived_small_suite {subId} L={length}"));
            }
        }

        // Open-section pure bending indefinite (a=30)
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "pure_bending_indefinite.json"))))
        {
            JsonElement root = doc.RootElement;
            MaterialDefinition mat = ReadMaterial(root.GetProperty("prop"), "mat-100", UnitSystemId.UpstreamPreserved);
            (SectionMesh mesh, NodalStressEntry[] stresses) = ReadMeshAndStresses(
                "derived_pure_bending", SectionTopologyKind.Open,
                root.GetProperty("node"), root.GetProperty("elem"), mat.Id);
            AssembledSystemMatrices sys = RequireSuccess(
                GlobalMatrixAssembler.Assemble(mesh, mat, stresses, LongitudinalExpansionSpec.ForHalfWavelength(30.0)),
                "J_Derived_pb_a30");
            records.Add(WriteCase(outDir, "J_Derived_pb_a30", sys, request: 10,
                "J assembled derived_small_suite pure_bending_indefinite a=30"));
        }
    }

    private static ExportRecord WriteCase(
        string outDir, string name, AssembledSystemMatrices sys, int request, string description)
    {
        DenseMatrixBuffer k = sys.ReducedSystem.ReducedElasticStiffness.ToStorageOrder(MatrixStorageOrder.RowMajor);
        DenseMatrixBuffer kg = sys.ReducedSystem.ReducedGeometricStiffness.ToStorageOrder(MatrixStorageOrder.RowMajor);
        int n = k.RowCount;

        string kFile = $"{name}_K.bin";
        string gFile = $"{name}_Kg.bin";
        string kSha = WriteFloat64RowMajor(Path.Combine(outDir, kFile), k.Values.Span);
        string gSha = WriteFloat64RowMajor(Path.Combine(outDir, gFile), kg.Values.Span);

        return new ExportRecord(
            Name: name,
            Order: n,
            Request: request,
            KFile: kFile,
            KgFile: gFile,
            KSha256RowMajor: kSha,
            KgSha256RowMajor: gSha,
            ElasticAsymRelFro: sys.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry,
            GeometricAsymRelFro: sys.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry,
            Description: description);
    }

    private static string WriteFloat64RowMajor(string path, ReadOnlySpan<double> values)
    {
        byte[] bytes = new byte[values.Length * sizeof(double)];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(i * sizeof(double), sizeof(double)), values[i]);
        }
        File.WriteAllBytes(path, bytes);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private static AssembledSystemMatrices RequireSuccess(OperationResult<AssembledSystemMatrices> res, string name)
    {
        if (!res.IsSuccess || res.Value is null)
            throw new InvalidOperationException($"Assembly failed for {name}");
        return res.Value;
    }

    private static MaterialDefinition ReadMaterial(JsonElement propArray, string id, UnitSystemId unitSystem)
    {
        double[] p = [.. propArray.EnumerateArray().Select(e => e.GetDouble())];
        return MaterialDefinition.CreateUpstreamPreserved(
            id: id,
            name: $"Upstream Material {p[0]}",
            model: MaterialModel.IsotropicLinearElastic,
            ex: p[1],
            ey: p[2],
            nuX: p[3],
            nuY: p[4],
            shearModulus: p[5],
            source: "task-c-frozen-fixture",
            unitSystem: unitSystem);
    }

    private static (SectionMesh Mesh, NodalStressEntry[] Stresses) ReadMeshAndStresses(
        string sectionId,
        SectionTopologyKind topology,
        JsonElement nodeArray,
        JsonElement elemArray,
        string materialId)
    {
        var nodes = new List<SectionNode>();
        var stresses = new List<NodalStressEntry>();

        foreach (JsonElement row in nodeArray.EnumerateArray())
        {
            double[] cols = [.. row.EnumerateArray().Select(e => e.GetDouble())];
            int id = (int)Math.Round(cols[0]);
            var flags = new NodeDofFlags(
                FreeU: cols[3] != 0.0,
                FreeV: cols[5] != 0.0,
                FreeW: cols[4] != 0.0,
                FreeR: cols[6] != 0.0);
            nodes.Add(new SectionNode(id, cols[1], cols[2], flags));
            stresses.Add(new NodalStressEntry(id, cols[7]));
        }

        var strips = new List<SectionStrip>();
        foreach (JsonElement row in elemArray.EnumerateArray())
        {
            double[] cols = [.. row.EnumerateArray().Select(e => e.GetDouble())];
            int id = (int)Math.Round(cols[0]);
            int startId = (int)Math.Round(cols[1]);
            int endId = (int)Math.Round(cols[2]);
            double t = cols[3];
            strips.Add(new SectionStrip(id, startId, endId, t, materialId, "strip", SectionRegionKind.Flat));
        }

        var mesh = new SectionMesh(sectionId, SectionGeometrySourceKind.CustomManualMesh, topology, nodes, strips);
        return (mesh, stresses.ToArray());
    }

    private sealed record ExportRecord(
        string Name,
        int Order,
        int Request,
        string KFile,
        string KgFile,
        string KSha256RowMajor,
        string KgSha256RowMajor,
        double ElasticAsymRelFro,
        double GeometricAsymRelFro,
        string Description);
}
