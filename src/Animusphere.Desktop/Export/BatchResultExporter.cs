using System.Globalization;
using System.Text;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Batch;
using Animusphere.Desktop.Storage;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Animusphere.Desktop.Export;

/// <summary>Exports the same long table to UTF-8 CSV and an Office-independent Excel workbook.</summary>
public static class BatchResultExporter
{
    private static readonly string[] Headers =
    [
        "CaseId", "CaseOrigin", "InputHash", "MeshHash", "SectionId", "StripThicknessesMm", "AnalysisType",
        "ExecutionStatus", "SourceKind", "NumericalCertification", "HasPointwiseOutcomes", "PointStatus",
        "ConvergenceStatus", "AlgorithmBenchmarkStatus", "EngineeringAcceptanceStatus",
        "PhysicalMemberLengthMm", "HalfWavelengthMm", "SubmittedHalfWavelengthsMm", "EndCondition", "LongitudinalTerms",
        "LoadingKind", "SubmittedAxialN", "SubmittedMxNmm", "SubmittedMzNmm", "SubmittedFixedAxialN",
        "ActualReferenceAxialN", "ActualReferenceMxNmm", "ActualReferenceMzNmm", "ActualFixedAxialN",
        "RequestedModes", "ValidPositiveRoots", "MissingRoots", "ModeIndex", "ClusterId", "LoadFactorLambda",
        "CriticalAxialN", "CriticalMxNmm", "CriticalMzNmm", "NormalizedResidual", "ClassificationStatus",
        "ClassificationReason", "MethodVersion", "ToleranceVersion", "Backend", "BackendVersion",
        "EvidenceId", "ApplicableScope", "Diagnostics"
    ];

    public static async Task ExportAsync(InternalBatchRun run, string filePath, bool overwriteExisting = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        string? full = ProjectPathGuard.TryNormalize(filePath, 260, requireExtension: false, out _, out string? reason);
        if (full is null)
            throw new ArgumentException(reason, nameof(filePath));

        await Task.Run(() =>
        {
            byte[] content = Path.GetExtension(full).ToLowerInvariant() switch
            {
                ".csv" => Csv(run, cancellationToken),
                ".xlsx" => Excel(run, cancellationToken),
                _ => throw new ArgumentException("Use a .csv or .xlsx export path.", nameof(filePath))
            };
            AtomicFileWriter.Write(full, content, overwriteExisting, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);
    }

    private static IEnumerable<object?[]> Rows(InternalBatchRun run)
    {
        yield return Headers;
        foreach (var item in run.Cases)
        {
            var result = item.Status == ExecutionStatus.Completed ? item.Response?.Result : null;
            if (result is not { Points.Count: > 0 })
            {
                yield return BuildRow(item, result, null, null);
                continue;
            }

            foreach (var point in result.Points)
            {
                if (point.Modes.Count == 0)
                    yield return BuildRow(item, result, point, null);
                else
                    foreach (var mode in point.Modes)
                        yield return BuildRow(item, result, point, mode);
            }
        }
    }

    private static object?[] BuildRow(BatchCaseOutcome item, AnalysisResult? result,
        LengthAnalysisPointResult? point, BucklingMode? mode)
    {
        var input = item.Input;
        var member = input.MemberAnalysis;
        var submitted = input.Loading.CentroidalLoading;
        var actual = result?.ReferenceStress;
        var classification = mode?.Classification;
        var diagnostics = item.Diagnostics.Concat(point?.Diagnostics ?? []);
        return
        [
            input.CaseId, input.CaseOrigin, input.InputHash, input.Mesh.ContentHash, input.Mesh.SectionId,
            string.Join(" ", input.Mesh.Strips.Select(strip => strip.ThicknessMm).Distinct().Order().Select(value => Format(value))),
            input.AnalysisType, item.Status, item.Response?.SourceKind, item.Response?.CapabilitySnapshot.CertificationStatus,
            item.Response?.HasPointwiseOutcomes, point?.BucklingStatus,
            result?.ConvergenceStatus, result?.AlgorithmBenchmarkStatus, result?.EngineeringAcceptanceStatus,
            point?.LengthKind == LengthParameterKind.PhysicalMemberLength ? point.LengthMm : member?.MemberLengthMm,
            point?.LengthKind == LengthParameterKind.HalfWavelength ? point.LengthMm : null,
            input.SignatureSweep is { } sweep ? string.Join(" ", sweep.HalfWavelengthsMm.Select(value => Format(value))) : null,
            point?.EndCondition ?? member?.EndCondition ?? input.SignatureSweep?.EndCondition,
            string.Join(" ", (point?.LongitudinalTerms ?? member?.LongitudinalTerms ?? [1]).Select(value => Format(value))),
            input.Loading.InputKind, submitted?.AxialForceN, submitted?.MomentXMxNmm, submitted?.MomentZMzNmm, input.FixedAxialForceN,
            actual?.ReferenceAxialForceN, actual?.ReferenceMomentXMxNmm, actual?.ReferenceMomentZMzNmm,
            result?.FixedStress?.ReferenceAxialForceN,
            point?.RequestedModeCount, point?.ValidPositiveRootCount, point?.MissingRootCount,
            mode?.ModeIndex, mode?.ClusterId, mode?.LoadFactorLambda, mode?.CriticalAxialForceN,
            mode?.CriticalMomentXMxNmm, mode?.CriticalMomentZMzNmm, mode?.NormalizedResidual,
            classification?.Status, classification?.Status == ModeClassificationStatus.Unclassified
                ? $"{ResultExporter.UnclassifiedMarker}: {classification.UnclassifiedReason}" : null,
            result?.Manifest.MethodVersion, result?.Manifest.ToleranceVersion, result?.Manifest.SolverBackendName,
            result?.Manifest.SolverBackendVersion, result?.Manifest.EvidenceId, result?.Manifest.ApplicableScope,
            string.Join("\n", diagnostics.Select(d => $"{d.Severity} {d.Stage} {d.Code}: {d.Reason}"))
        ];
    }

    private static byte[] Csv(InternalBatchRun run, CancellationToken token)
    {
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            leaveOpen: true) { NewLine = "\r\n" })
        {
            foreach (var row in Rows(run))
            {
                token.ThrowIfCancellationRequested();
                writer.WriteLine(string.Join(",", row.Select(CsvCell)));
            }
        }
        return stream.ToArray();
    }

    private static string CsvCell(object? value)
    {
        string text = Format(value);
        string trimmed = text.TrimStart();
        if (value is string && (trimmed.StartsWith('=') || trimmed.StartsWith('+') ||
            trimmed.StartsWith('-') || trimmed.StartsWith('@') ||
            (text.Length > 0 && text[0] is '\t' or '\r' or '\n')))
            text = "'" + text;
        return text.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
    }

    private static byte[] Excel(InternalBatchRun run, CancellationToken token)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var sheets = workbook.Workbook.AppendChild(new Sheets());
            WorksheetPart? sheet = null;
            OpenXmlWriter? writer = null;
            uint rowNumber = 0;
            try
            {
                foreach (var row in Rows(run).Skip(1))
                {
                    token.ThrowIfCancellationRequested();
                    if (sheet is null || rowNumber == 1_048_576)
                    {
                        CloseSheet(writer);
                        writer = null;
                        sheet = workbook.AddNewPart<WorksheetPart>();
                        uint id = (uint)sheets.ChildElements.Count + 1;
                        sheets.Append(new Sheet { Id = workbook.GetIdOfPart(sheet), SheetId = id, Name = $"Batch {id}" });
                        writer = OpenXmlWriter.Create(sheet);
                        writer.WriteStartElement(new Worksheet());
                        writer.WriteStartElement(new SheetData());
                        writer.WriteElement(new Row(Headers.Select(ExcelCell)));
                        rowNumber = 1;
                    }

                    writer!.WriteElement(new Row(row.Select(ExcelCell)));
                    rowNumber++;
                }
                workbook.Workbook.Save();
            }
            finally
            {
                CloseSheet(writer);
            }
        }

        return stream.ToArray();
    }

    private static void CloseSheet(OpenXmlWriter? writer)
    {
        if (writer is null) return;
        using (writer)
        {
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
    }

    private static Cell ExcelCell(object? value)
    {
        string text = Format(value);
        if (text.Length > 32_767)
            throw new InvalidDataException("A batch export cell exceeds Excel's 32,767 character limit.");
        return value switch
        {
            null => new Cell(),
            int or double => new Cell { DataType = CellValues.Number, CellValue = new CellValue(text) },
            bool flag => new Cell { DataType = CellValues.Boolean, CellValue = new CellValue(flag ? "1" : "0") },
            _ => new Cell(new InlineString(new Text(text) { Space = SpaceProcessingModeValues.Preserve }))
                { DataType = CellValues.InlineString }
        };
    }

    private static string Format(object? value) =>
        Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
}
