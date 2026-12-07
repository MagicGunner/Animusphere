using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

/// <summary>Builds fixtures from the real editor view-model and core contracts; nothing here mocks a solver result.</summary>
internal static class Fixtures
{
    public const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    public static (EditorDraftSnapshot Draft, FrozenEditorInputSnapshot Frozen) FrozenDefault()
    {
        var editor = new DesktopEditorViewModel(
            new MaterialEditorViewModel(),
            new PresetSectionEditorViewModel(),
            new LoadingEditorViewModel(),
            new AnalysisModeEditorViewModel(),
            new EditorResultStateTracker());
        EditorValidationSummary summary = editor.ValidateAndFreeze();
        Assert.True(summary.IsValid, "The default editor input must validate for the fixtures.");
        return (EditorDraftSnapshot.Capture(editor), summary.FrozenSnapshot!);
    }

    /// <summary>Eigenvector values that stress bit-exact storage: signed zero, subnormal, extreme magnitudes, irrationals.</summary>
    public static double[] AwkwardVector(int length, int seed)
    {
        double[] special =
        [
            -0.0, double.Epsilon, -double.Epsilon, double.MaxValue, -double.MaxValue, double.MinValue / 3.0,
            1.0 / 3.0, Math.PI * 1e-300, -Math.E * 1e200, 0.1, 4.9406564584124654E-324 * 7.0, 123456789.123456789
        ];
        var v = new double[length];
        for (int i = 0; i < length; i++)
        {
            v[i] = special[(i + seed) % special.Length] * (1.0 + (i % 5) * 0.0);
        }

        v[0] = 1.0 + (seed * 1e-16);
        return v;
    }

    public static WorkspaceResultDescriptor Result(
        FrozenEditorInputSnapshot frozen,
        ResultSourceKind source = ResultSourceKind.Autonomous,
        string? boundInputHash = "use-frozen",
        VerificationStatus benchmark = VerificationStatus.NotRun,
        bool synthetic = false,
        bool trusted = false)
    {
        AnalysisInput input = frozen.AnalysisInput;
        IReadOnlyList<int> nodeIds = input.Mesh.Nodes.Select(n => n.Id).ToArray();
        DofMap map = DofMap.Create(nodeIds, [1]);
        int dof = map.TotalDofCount;

        ModeClassificationResult classified = ModeClassificationResult.CreateClassified(
            ModeClassificationStatus.Classified, ModeClassificationMethod.TraditionalCfsm, "cfsm-test-1",
            60.0, 20.0, 15.0, 5.0, "Other is the cFSM basis group share.", "Test basis.");
        ModeClassificationResult unclassified = ModeClassificationResult.CreateUnclassified("Mixed or closed-section mode without evidence.");

        BucklingMode Mode(int index, double lambda, ModeClassificationResult c, int seed) => new(
            index, lambda, 1234.5 * lambda, -0.0 + (lambda * 7.0), lambda / 3.0,
            AwkwardVector(dof, seed), map, ModeNormalizationRule.MaxAbsoluteComponentUnit, 2.5, 1e-12, index - 1, c);

        var point0 = new LengthAnalysisPointResult(
            LengthParameterKind.PhysicalMemberLength, 6000.0, EndConditionKind.SimplySupported, [1],
            [Mode(1, 1.0 / 7.0, classified, 1), Mode(2, 2.0 / 7.0, unclassified, 2), Mode(3, 3.141592653589793, unclassified, 3)],
            3, 3, 0, []);
        var point1 = new LengthAnalysisPointResult(
            LengthParameterKind.PhysicalMemberLength, 7500.5, EndConditionKind.SimplySupported, [1],
            [], 3, 0, 3,
            [Diagnostic.Create("TEST_NO_ROOT", DiagnosticSeverity.Warning, AnalysisStage.EigenSolve, "No positive root; kept as a visible gap.", entityId: "L1")]);

        string? bound = boundInputHash == "use-frozen" ? frozen.CanonicalInputHash : boundInputHash;
        var manifest = new RunManifest(
            "1.0.0", bound ?? frozen.CanonicalInputHash, input.Mesh.ContentHash ?? "mesh-hash", "core-test", "commit-test",
            ContractMetadata.PinnedUpstreamCommit, "method-v1", "tol-v1", "test-platform", "x64", "TestBackend", "0.0",
            1, null, "Storage round-trip fixture; not an engineering result.");

        var analysis = new AnalysisResult(
            input.CaseId, input.CaseOrigin, input.AnalysisType, ExecutionStatus.Completed, ConvergenceStatus.Converged,
            benchmark, VerificationStatus.NotRun, manifest, null, [point0, point1],
            [Diagnostic.Create("TEST_INFO", DiagnosticSeverity.Info, AnalysisStage.Batch, "fixture diagnostic")]);

        var provenance = new ResultProvenanceDescriptor(
            source, "dataset-x", "model-x", Digest, "length=mm;force=N;stress=MPa;moment=N*mm", false,
            isSyntheticDevelopmentOnly: synthetic, isVerifiedTrustedManifest: trusted);

        return new WorkspaceResultDescriptor(
            "result-1", provenance, 7, ResultStalenessState.Current, ModeClassificationStatus.Unclassified,
            "Unclassified: no evidence-backed classification.", false, bound, input.Mesh.ContentHash,
            input.Mesh, analysis, 2, 3);
    }

    public static ModeSelectionKey Selection(int lengthIndex = 0, int mode = 2, long version = 7) => new(
        ResultSourceKind.Autonomous, "dataset-x", "model-x", Digest, LengthParameterKind.PhysicalMemberLength,
        lengthIndex, mode, null, version);

    public static SaveProjectRequest Request(
        string path,
        EditorDraftSnapshot draft,
        FrozenEditorInputSnapshot? frozen,
        WorkspaceResultDescriptor? result = null,
        ModeSelectionKey? selection = null,
        bool overwrite = false,
        Guid? id = null) => new(
        id ?? Guid.Parse("7f3d2c1e-5b6a-4d8e-9f10-112233445566"), "Fixture Project", path, draft,
        frozen?.AnalysisInput, frozen?.CanonicalInputHash, result, selection, overwrite);

    // ---- zip helpers (the "forger" re-signs entry hashes, proving that hashes give integrity but not authenticity) ----

    public static Dictionary<string, byte[]> Unzip(byte[] zip)
    {
        var map = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry e in archive.Entries)
        {
            using var ms = new MemoryStream();
            using Stream s = e.Open();
            s.CopyTo(ms);
            map[e.FullName] = ms.ToArray();
        }

        return map;
    }

    public static byte[] Zip(IEnumerable<KeyValuePair<string, byte[]>> entries, bool manifestFirst = true)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (KeyValuePair<string, byte[]> e in entries.OrderBy(e => manifestFirst && e.Key == ProjectPackageFormat.ManifestEntry ? 0 : 1))
            {
                ZipArchiveEntry entry = archive.CreateEntry(e.Key, CompressionLevel.Optimal);
                using Stream s = entry.Open();
                s.Write(e.Value, 0, e.Value.Length);
            }
        }

        return ms.ToArray();
    }

    /// <summary>Edits entries and re-signs the manifest index so only the intended semantic change remains.</summary>
    public static byte[] Forge(byte[] zip, Action<Dictionary<string, byte[]>> edit, Action<JsonObject>? editManifest = null)
    {
        Dictionary<string, byte[]> entries = Unzip(zip);
        edit(entries);

        JsonObject manifest = JsonNode.Parse(entries[ProjectPackageFormat.ManifestEntry])!.AsObject();
        editManifest?.Invoke(manifest);
        var index = new JsonArray();
        foreach (KeyValuePair<string, byte[]> e in entries.Where(e => e.Key != ProjectPackageFormat.ManifestEntry).OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            index.Add(new JsonObject
            {
                ["Path"] = e.Key,
                ["Length"] = e.Value.LongLength,
                ["Sha256"] = Convert.ToHexStringLower(SHA256.HashData(e.Value))
            });
        }

        manifest["Entries"] = index;
        entries[ProjectPackageFormat.ManifestEntry] = JsonSerializer.SerializeToUtf8Bytes(manifest);
        return Zip(entries);
    }

    public static byte[] EditJson(byte[] json, Action<JsonObject> edit)
    {
        JsonObject o = JsonNode.Parse(json)!.AsObject();
        edit(o);
        return JsonSerializer.SerializeToUtf8Bytes(o);
    }
}

internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "animusphere-i-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public ProjectStorageOptions Options(Func<ProjectStorageOptions, ProjectStorageOptions>? customize = null)
    {
        var baseOptions = new ProjectStorageOptions
        {
            RecentFilesDirectory = System.IO.Path.Combine(Path, "recent")
        };
        return customize is null ? baseOptions : customize(baseOptions);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
