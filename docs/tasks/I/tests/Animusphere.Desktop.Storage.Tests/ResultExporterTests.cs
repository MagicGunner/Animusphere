using System.Globalization;
using System.Text;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Export;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Xunit;

namespace Animusphere.Desktop.Storage.Tests;

public sealed class ResultExporterTests
{
    [Fact]
    public async Task ExportCsvAndJson_PreservesProvenanceChannelUnitsStatusUnclassifiedAndExactNumbers()
    {
        using var dir = new TempDir();
        (_, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor baseDesc = Fixtures.Result(frozen, source: ResultSourceKind.ExternalImport);
        var provenance = new ResultProvenanceDescriptor(
            ResultSourceKind.ExternalImport, "=EvilDataset", "model-x", Fixtures.Digest,
            ProjectPackageFormat.UnitsLabel, isReadOnlyReference: true,
            isSyntheticDevelopmentOnly: false, isVerifiedTrustedManifest: true,
            underlyingFrozenSourceKind: ResultSourceKind.FrozenMatlab,
            importChannel: "ExternalDirectory");
        var descriptor = new WorkspaceResultDescriptor(
            baseDesc.ResultId, provenance, baseDesc.BoundProjectVersion, ResultStalenessState.StaleRequiresRecompute,
            ModeClassificationStatus.Unclassified, "ST170 unclassified.", false,
            baseDesc.BoundInputHash, baseDesc.BoundMeshHash, baseDesc.ResultSectionMesh,
            baseDesc.AnalysisResult, baseDesc.LengthCount, baseDesc.ModeCountPerLength);

        // Run under comma-decimal culture to prove culture independence.
        CultureInfo orig = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            string csvPath = dir.File("result.csv");
            OperationResult<ResultExportReceipt> csvReceipt = await ResultExporter.ExportToFileAsync(
                descriptor, ResultExportFormat.Csv, csvPath, overwriteExisting: false);
            Assert.True(csvReceipt.IsSuccess, string.Join("; ", csvReceipt.Diagnostics.Select(d => d.Reason)));

            byte[] csvRaw = await File.ReadAllBytesAsync(csvPath);
            // UTF-8 BOM present for CSV
            Assert.Equal(Encoding.UTF8.GetPreamble(), csvRaw[..3]);
            string csvText = Encoding.UTF8.GetString(csvRaw[3..]);

            Assert.Contains("UnderlyingFrozenSourceKind", csvText, StringComparison.Ordinal);
            Assert.Contains("ImportChannel", csvText, StringComparison.Ordinal);
            Assert.Contains("ExternalImport,FrozenMatlab,ExternalDirectory", csvText, StringComparison.Ordinal);
            Assert.Contains("'=EvilDataset", csvText, StringComparison.Ordinal); // formula injection neutralized
            Assert.Contains("VerifiedTrustedManifest", csvText, StringComparison.Ordinal);
            Assert.Contains("StaleRequiresRecompute", csvText, StringComparison.Ordinal);
            Assert.Contains(ResultExporter.UnclassifiedMarker, csvText, StringComparison.Ordinal);
            Assert.Contains("no mode was produced at this length", csvText, StringComparison.Ordinal);
            Assert.Contains("7500.5", csvText, StringComparison.Ordinal); // invariant decimal dot, not comma
            Assert.Contains((1.0 / 7.0).ToString("R", CultureInfo.InvariantCulture), csvText, StringComparison.Ordinal);

            string jsonPath = dir.File("result.json");
            OperationResult<ResultExportReceipt> jsonReceipt = await ResultExporter.ExportToFileAsync(
                descriptor, ResultExportFormat.Json, jsonPath, overwriteExisting: false);
            Assert.True(jsonReceipt.IsSuccess, string.Join("; ", jsonReceipt.Diagnostics.Select(d => d.Reason)));

            byte[] jsonRaw = await File.ReadAllBytesAsync(jsonPath);
            // No UTF-8 BOM for JSON
            Assert.NotEqual((byte)0xEF, jsonRaw[0]);
            using JsonDocument doc = JsonDocument.Parse(jsonRaw);
            JsonElement root = doc.RootElement;
            Assert.Equal("animusphere-result-export", root.GetProperty("Format").GetString());
            Assert.Equal(ProjectPackageFormat.UnitsLabel, root.GetProperty("Units").GetString());

            JsonElement prov = root.GetProperty("Provenance");
            Assert.Equal("ExternalImport", prov.GetProperty("SourceKind").GetString());
            Assert.Equal("FrozenMatlab", prov.GetProperty("UnderlyingFrozenSourceKind").GetString());
            Assert.Equal("ExternalDirectory", prov.GetProperty("ImportChannel").GetString());
            Assert.Equal("StaleRequiresRecompute", prov.GetProperty("Staleness").GetString());
            Assert.False(prov.GetProperty("IsEligibleForDesignCodeInput").GetBoolean());

            double jsonLambda = root.GetProperty("Points")[0].GetProperty("Modes")[0].GetProperty("LoadFactorLambda").GetDouble();
            Assert.Equal(BitConverter.DoubleToInt64Bits(1.0 / 7.0), BitConverter.DoubleToInt64Bits(jsonLambda));
        }
        finally
        {
            CultureInfo.CurrentCulture = orig;
        }
    }

    [Fact]
    public async Task ExportToFileAsync_EnforcesOverwriteExtensionAndSummaryOnlyGuards()
    {
        using var dir = new TempDir();
        (_, FrozenEditorInputSnapshot frozen) = Fixtures.FrozenDefault();
        WorkspaceResultDescriptor descriptor = Fixtures.Result(frozen);

        // 1. Summary-only result (AnalysisResult == null) -> ExportDiagnosticCodes.NoResultData
        var summaryOnly = new WorkspaceResultDescriptor(
            "summary-1", descriptor.Provenance, 1, ResultStalenessState.Current,
            ModeClassificationStatus.Unclassified, "Summary only.", false, analysisResult: null);
        OperationResult<string> noData = ResultExporter.ToCsv(summaryOnly);
        Assert.False(noData.IsSuccess);
        Assert.Contains(noData.Diagnostics, d => d.Code == ExportDiagnosticCodes.NoResultData);

        // 2. Wrong extension -> ExportDiagnosticCodes.PathExtensionInvalid
        OperationResult<ResultExportReceipt> badExt = await ResultExporter.ExportToFileAsync(
            descriptor, ResultExportFormat.Csv, dir.File("wrong.xlsx"), overwriteExisting: false);
        Assert.False(badExt.IsSuccess);
        Assert.Contains(badExt.Diagnostics, d => d.Code == ExportDiagnosticCodes.PathExtensionInvalid);

        // 3. Overwrite confirmation guard leaves existing file untouched
        string csvPath = dir.File("guarded.csv");
        Assert.True((await ResultExporter.ExportToFileAsync(descriptor, ResultExportFormat.Csv, csvPath, overwriteExisting: false)).IsSuccess);
        byte[] original = await File.ReadAllBytesAsync(csvPath);

        OperationResult<ResultExportReceipt> blocked = await ResultExporter.ExportToFileAsync(
            descriptor, ResultExportFormat.Csv, csvPath, overwriteExisting: false);
        Assert.False(blocked.IsSuccess);
        Assert.Contains(blocked.Diagnostics, d => d.Code == ExportDiagnosticCodes.OverwriteNotConfirmed);
        Assert.Equal(original, await File.ReadAllBytesAsync(csvPath));

        // 4. Overwrite confirmed replaces cleanly
        OperationResult<ResultExportReceipt> replaced = await ResultExporter.ExportToFileAsync(
            descriptor, ResultExportFormat.Csv, csvPath, overwriteExisting: true);
        Assert.True(replaced.IsSuccess);
        Assert.Empty(Directory.GetFiles(dir.Path, "*.tmp-*"));
    }
}
