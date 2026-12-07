using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Export;

public static class ExportDiagnosticCodes
{
    public const string NoResultData = "EXPORT_NO_RESULT_DATA";
    public const string PathExtensionInvalid = "EXPORT_PATH_EXTENSION_INVALID";
    public const string OverwriteNotConfirmed = "EXPORT_OVERWRITE_NOT_CONFIRMED";

    public static IReadOnlyList<string> All { get; } = [NoResultData, PathExtensionInvalid, OverwriteNotConfirmed];
}

public enum ResultExportFormat
{
    Csv,
    Json
}

public sealed record ResultExportReceipt(string FilePath, ResultExportFormat Format, long ByteCount);

/// <summary>
/// Office-free result export (CSV and JSON). Failure, unverified and unclassified states are written as they are:
/// nothing is upgraded, hidden or rounded (doubles use the shortest round-trip text, invariant culture).
/// The Excel long table and the engineering report are Beta scope and intentionally absent.
/// </summary>
public static class ResultExporter
{
    public const string UnclassifiedMarker = "未分类 / Unclassified";

    private static readonly string[] CsvColumns =
    [
        "ResultId", "SourceKind", "UnderlyingFrozenSourceKind", "ImportChannel", "DatasetId", "ModelId", "ResultDigestSha256", "DataTrust", "Staleness",
        "CaseId", "AnalysisType", "ExecutionStatus", "ConvergenceStatus", "AlgorithmBenchmarkStatus", "EngineeringAcceptanceStatus",
        "LengthKind", "LengthMm", "EndCondition", "ModeIndex", "LoadFactorLambda",
        "CriticalAxialForceN", "CriticalMomentXMxNmm", "CriticalMomentZMzNmm",
        "ClassificationStatus", "ClassificationReason", "ClassificationMethodVersion",
        "MethodVersion", "ToleranceVersion", "Units", "DiagnosticCount", "DiagnosticSummary"
    ];

    public static OperationResult<string> ToCsv(WorkspaceResultDescriptor result)
    {
        if (!TryGetAnalysis(result, out AnalysisResult? analysis, out Diagnostic? failure))
        {
            return OperationResult<string>.Failed([failure!]);
        }

        var sb = new StringBuilder(4096);
        AppendRow(sb, CsvColumns);

        foreach (LengthAnalysisPointResult point in analysis!.Points)
        {
            string diagSummary = DiagnosticSummary(analysis, point);
            int diagCount = analysis.Diagnostics.Count + point.Diagnostics.Count;
            if (point.Modes.Count == 0)
            {
                AppendRow(sb, BuildRow(result, analysis, point, null, diagCount, diagSummary));
                continue;
            }

            foreach (BucklingMode mode in point.Modes)
            {
                AppendRow(sb, BuildRow(result, analysis, point, mode, diagCount, diagSummary));
            }
        }

        if (analysis.Points.Count == 0)
        {
            AppendRow(sb, BuildRow(result, analysis, null, null, analysis.Diagnostics.Count, DiagnosticSummary(analysis, null)));
        }

        return OperationResult<string>.Succeeded(sb.ToString());
    }

    public static OperationResult<string> ToJson(WorkspaceResultDescriptor result)
    {
        if (!TryGetAnalysis(result, out AnalysisResult? analysis, out Diagnostic? failure))
        {
            return OperationResult<string>.Failed([failure!]);
        }

        var doc = new ExportDocument(
            "animusphere-result-export", "1.0.0", ProjectPackageFormat.UnitsLabel,
            new ExportProvenance(
                result.ResultId, result.Provenance.SourceKind, result.Provenance.UnderlyingFrozenSourceKind,
                result.Provenance.ImportChannel, result.Provenance.DatasetId, result.Provenance.ModelId,
                result.Provenance.ResultDigestSha256, DataTrust(result), result.StalenessState,
                result.IsEligibleForDesignCodeInput, result.ClassificationNotice),
            new ExportStatuses(
                analysis!.ExecutionStatus, analysis.ConvergenceStatus, analysis.AlgorithmBenchmarkStatus, analysis.EngineeringAcceptanceStatus),
            new ExportRun(analysis.Manifest.MethodVersion, analysis.Manifest.ToleranceVersion, analysis.Manifest.SolverBackendName,
                analysis.Manifest.SolverBackendVersion, analysis.Manifest.ApplicableScope),
            analysis.CaseId, analysis.AnalysisType,
            analysis.Points.Select(p => new ExportPoint(
                p.LengthKind, p.LengthMm, p.EndCondition, p.RequestedModeCount, p.ValidPositiveRootCount, p.MissingRootCount,
                p.Modes.Select(m => new ExportMode(
                    m.ModeIndex, m.LoadFactorLambda, m.CriticalAxialForceN, m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm,
                    m.Classification.Status, ClassificationReason(m.Classification), m.Classification.MethodVersion)).ToArray(),
                p.Diagnostics.Select(ToExportDiagnostic).ToArray())).ToArray(),
            analysis.Diagnostics.Select(ToExportDiagnostic).ToArray());

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            NumberHandling = JsonNumberHandling.Strict,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter() }
        };
        return OperationResult<string>.Succeeded(JsonSerializer.Serialize(doc, options));
    }

    /// <summary>Exports and writes atomically; the target is only replaced after the full content was written and verified.</summary>
    public static async Task<OperationResult<ResultExportReceipt>> ExportToFileAsync(
        WorkspaceResultDescriptor result,
        ResultExportFormat format,
        string filePath,
        bool overwriteExisting,
        CancellationToken cancellationToken = default)
    {
        OperationResult<string> content = format == ResultExportFormat.Csv ? ToCsv(result) : ToJson(result);
        if (!content.IsSuccess)
        {
            return OperationResult<ResultExportReceipt>.Failed(content.Diagnostics);
        }

        string expected = format == ResultExportFormat.Csv ? ".csv" : ".json";
        string? full = ExportPath(filePath, expected, out Diagnostic? pathProblem);
        if (full is null)
        {
            return OperationResult<ResultExportReceipt>.Failed([pathProblem!]);
        }

        if (File.Exists(full) && !overwriteExisting)
        {
            return OperationResult<ResultExportReceipt>.Failed(
                [Diagnostic.Create(ExportDiagnosticCodes.OverwriteNotConfirmed, DiagnosticSeverity.Error, AnalysisStage.Export,
                    "The target file exists and overwriting was not confirmed.")]);
        }

        // UTF-8 with BOM so spreadsheet tools detect the encoding; the JSON file has no BOM.
        byte[] body = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content.Value!);
        byte[] bytes = format == ResultExportFormat.Csv ? [.. Encoding.UTF8.GetPreamble(), .. body] : body;

        try
        {
            await Task.Run(() => AtomicFileWriter.Write(full, bytes, overwriteExisting, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (StoragePackageException ex)
        {
            string code = ex.Code == StorageDiagnosticCodes.OverwriteNotConfirmed
                ? ExportDiagnosticCodes.OverwriteNotConfirmed
                : ex.Code;
            return OperationResult<ResultExportReceipt>.Failed(
                [Diagnostic.Create(code, DiagnosticSeverity.Error, AnalysisStage.Export, ex.Message)]);
        }
        catch (OperationCanceledException)
        {
            return OperationResult<ResultExportReceipt>.Cancelled(
                [Diagnostic.Create(StorageDiagnosticCodes.Cancelled, DiagnosticSeverity.Info, AnalysisStage.Export, "The export was cancelled; no file was changed.")]);
        }

        return OperationResult<ResultExportReceipt>.Succeeded(new ResultExportReceipt(full, format, bytes.LongLength));
    }

    private static string? ExportPath(string? path, string extension, out Diagnostic? problem)
    {
        problem = null;
        string? full = ProjectPathGuard.TryNormalize(path, 260, requireExtension: false, out string? code, out string? reason);
        if (full is null)
        {
            problem = Diagnostic.Create(code!, DiagnosticSeverity.Error, AnalysisStage.Export, reason!);
            return null;
        }

        if (!string.Equals(Path.GetExtension(full), extension, StringComparison.OrdinalIgnoreCase))
        {
            problem = Diagnostic.Create(ExportDiagnosticCodes.PathExtensionInvalid, DiagnosticSeverity.Error, AnalysisStage.Export,
                $"The export file must use the '{extension}' extension.");
            return null;
        }

        string? directory = Path.GetDirectoryName(full);
        if (directory is null || !Directory.Exists(directory))
        {
            problem = Diagnostic.Create(StorageDiagnosticCodes.PathDirectoryMissing, DiagnosticSeverity.Error, AnalysisStage.Export,
                "The target directory does not exist.");
            return null;
        }

        if (Directory.Exists(full))
        {
            problem = Diagnostic.Create(StorageDiagnosticCodes.PathInvalid, DiagnosticSeverity.Error, AnalysisStage.Export,
                "The export target path is a directory.");
            return null;
        }

        return full;
    }

    private static bool TryGetAnalysis(WorkspaceResultDescriptor result, out AnalysisResult? analysis, out Diagnostic? failure)
    {
        ArgumentNullException.ThrowIfNull(result);
        analysis = result.AnalysisResult;
        failure = analysis is null
            ? Diagnostic.Create(ExportDiagnosticCodes.NoResultData, DiagnosticSeverity.Error, AnalysisStage.Export,
                "The result holds only a summary; there are no per-mode values to export.")
            : null;
        return analysis is not null;
    }

    private static string DataTrust(WorkspaceResultDescriptor result) =>
        result.Provenance.IsSyntheticDevelopmentOnly ? "SyntheticDevelopmentOnly"
        : result.Provenance.IsVerifiedTrustedManifest ? "VerifiedTrustedManifest"
        : "Unverified";

    private static string ClassificationReason(ModeClassificationResult c) => c.Status switch
    {
        ModeClassificationStatus.Unclassified => $"{UnclassifiedMarker}: {c.UnclassifiedReason}",
        ModeClassificationStatus.Classified or ModeClassificationStatus.Mixed =>
            $"G={F(c.GlobalContribution)};D={F(c.DistortionalContribution)};L={F(c.LocalContribution)};Other={F(c.OtherOrEnergyDeviationContribution)}",
        _ => c.Status.ToString()
    };

    private static string DiagnosticSummary(AnalysisResult analysis, LengthAnalysisPointResult? point)
    {
        IEnumerable<Diagnostic> all = point is null ? analysis.Diagnostics : analysis.Diagnostics.Concat(point.Diagnostics);
        return string.Join("; ", all.Take(5).Select(d => $"{d.Severity}:{d.Code}"));
    }

    private static string[] BuildRow(
        WorkspaceResultDescriptor result,
        AnalysisResult analysis,
        LengthAnalysisPointResult? point,
        BucklingMode? mode,
        int diagnosticCount,
        string diagnosticSummary)
    {
        // A point without modes is exported as a status-only row so failed or empty lengths remain visible.
        string classification = mode is null
            ? ModeClassificationStatus.NotRun.ToString()
            : mode.Classification.Status.ToString();
        string reason = mode is null
            ? $"{UnclassifiedMarker}: no mode was produced at this length"
            : ClassificationReason(mode.Classification);

        return
        [
            result.ResultId,
            result.Provenance.SourceKind.ToString(),
            result.Provenance.UnderlyingFrozenSourceKind?.ToString() ?? string.Empty,
            result.Provenance.ImportChannel ?? string.Empty,
            result.Provenance.DatasetId,
            result.Provenance.ModelId,
            result.Provenance.ResultDigestSha256,
            DataTrust(result),
            result.StalenessState.ToString(),
            analysis.CaseId,
            analysis.AnalysisType.ToString(),
            analysis.ExecutionStatus.ToString(),
            analysis.ConvergenceStatus.ToString(),
            analysis.AlgorithmBenchmarkStatus.ToString(),
            analysis.EngineeringAcceptanceStatus.ToString(),
            point?.LengthKind.ToString() ?? string.Empty,
            point is null ? string.Empty : F(point.LengthMm),
            point?.EndCondition.ToString() ?? string.Empty,
            mode is null ? string.Empty : mode.ModeIndex.ToString(CultureInfo.InvariantCulture),
            mode is null ? string.Empty : F(mode.LoadFactorLambda),
            mode is null ? string.Empty : F(mode.CriticalAxialForceN),
            mode is null ? string.Empty : F(mode.CriticalMomentXMxNmm),
            mode is null ? string.Empty : F(mode.CriticalMomentZMzNmm),
            classification,
            reason,
            mode?.Classification.MethodVersion ?? string.Empty,
            analysis.Manifest.MethodVersion,
            analysis.Manifest.ToleranceVersion,
            ProjectPackageFormat.UnitsLabel,
            diagnosticCount.ToString(CultureInfo.InvariantCulture),
            diagnosticSummary
        ];
    }

    private static string F(double? value) => value is { } v ? v.ToString("R", CultureInfo.InvariantCulture) : string.Empty;

    private static void AppendRow(StringBuilder sb, IReadOnlyList<string> cells)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(Escape(cells[i], IsNumericColumn(i)));
        }

        sb.Append("\r\n");
    }

    private static bool IsNumericColumn(int column) => column is 16 or 18 or 19 or 20 or 21 or 22 or 29;

    // RFC 4180 quoting plus a leading apostrophe on text cells that a spreadsheet could execute as a formula.
    private static string Escape(string value, bool numeric)
    {
        if (!numeric && value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        bool quote = value.IndexOfAny([',', '"', '\r', '\n']) >= 0;
        return quote ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private static ExportDiagnostic ToExportDiagnostic(Diagnostic d) =>
        new(d.Code, d.Severity, d.Stage, d.Reason, d.EntityId, d.NumericValue, d.Unit);

    private sealed record ExportDocument(
        string Format, string Version, string Units, ExportProvenance Provenance, ExportStatuses Statuses, ExportRun Run,
        string CaseId, AnalysisType AnalysisType, IReadOnlyList<ExportPoint> Points, IReadOnlyList<ExportDiagnostic> Diagnostics);

    private sealed record ExportProvenance(
        string ResultId, ResultSourceKind SourceKind, ResultSourceKind? UnderlyingFrozenSourceKind, string? ImportChannel,
        string DatasetId, string ModelId, string ResultDigestSha256,
        string DataTrust, ResultStalenessState Staleness, bool IsEligibleForDesignCodeInput, string ClassificationNotice);

    private sealed record ExportStatuses(
        ExecutionStatus Execution, ConvergenceStatus Convergence, VerificationStatus AlgorithmBenchmark, VerificationStatus EngineeringAcceptance);

    private sealed record ExportRun(string MethodVersion, string ToleranceVersion, string SolverBackendName, string SolverBackendVersion, string ApplicableScope);

    private sealed record ExportPoint(
        LengthParameterKind LengthKind, double LengthMm, EndConditionKind EndCondition, int RequestedModeCount,
        int ValidPositiveRootCount, int MissingRootCount, IReadOnlyList<ExportMode> Modes, IReadOnlyList<ExportDiagnostic> Diagnostics);

    private sealed record ExportMode(
        int ModeIndex, double LoadFactorLambda, double CriticalAxialForceN, double CriticalMomentXMxNmm, double CriticalMomentZMzNmm,
        ModeClassificationStatus ClassificationStatus, string ClassificationReason, string? ClassificationMethodVersion);

    private sealed record ExportDiagnostic(
        string Code, DiagnosticSeverity Severity, AnalysisStage Stage, string Reason, string? EntityId, double? NumericValue, string? Unit);
}
