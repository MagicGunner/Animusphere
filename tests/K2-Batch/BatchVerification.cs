using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Batch;
using Animusphere.Desktop.Bootstrap;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Export;
using Animusphere.Desktop.Workspace;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualBasic.FileIO;

namespace Animusphere.Desktop.K2BatchVerification;

internal static class BatchVerification
{
    public static async Task<int> Main(string[] args)
    {
        if (args is ["--worker", "--native-path", _])
            return Program.Main(args);

        bool memberService = args.Contains("--require-members");
        string output = args[0];
        Directory.CreateDirectory(output);
        using var services = DesktopCompositionRoot.BuildServiceProvider();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        var publicService = services.GetRequiredService<IFsmAnalysisService>();
        var runner = services.GetRequiredService<InternalBatchRunner>();
        var thicknesses = BatchInputRange.LinearMillimeters(1, 1.25, 2);
        var signatures = thicknesses.Select(t => Freeze(editor, "C", t, null)).ToArray();
        var lengths = BatchInputRange.LinearMillimeters(600, 1800, 3);
        var members = BatchInputRange.Members<(string Shape, double Thickness)>(
            [("C", 1), ("ST170", 4)], lengths,
            (variant, length) => Freeze(editor, variant.Shape, variant.Thickness, length));
        var ordered = new[] { signatures[0] }.Concat(members.Cases).Append(signatures[1]).ToArray();
        Require(ordered.All(input => !publicService.EvaluateAdmission(AnalysisInvocationOrigin.BatchQueue, input).IsAllowed),
            "Public batch gate must remain locked.");
        Require(ordered.Select(input => input.InputHash).Distinct().Count() == ordered.Length,
            "Unique frozen identities.");

        var progress = new List<BatchProgressReport>();
        var run = await runner.RunAsync(new BatchAnalysisRequest(ordered), new CallbackProgress(progress.Add));
        var passed = run.Cases.Where(item => item.Status == ExecutionStatus.Completed).ToArray();
        var rejected = run.Cases.Where(item => item.Status == ExecutionStatus.Failed).ToArray();
        Require(run.Summary.CompletedCount == (memberService ? 6 : 2)
            && run.Summary.FailedCount == (memberService ? 2 : 6)
            && run.Summary.CancelledCount == 0 && run.Summary.ExecutionStatus == ExecutionStatus.Failed,
            "Unexpected batch tallies: " + string.Join(" | ", run.Cases.Select(c =>
                $"{c.Input.CaseId} {c.Status}: {string.Join(", ", c.Diagnostics.Select(d => d.Reason))}")));
        Require(rejected.All(item => item.Response?.Result is null &&
            item.Diagnostics.Any(d => d.Code == "K2.NotSupported" && d.CaseId == item.Input.CaseId)),
            "Rejected work retained its case-attributed service diagnosis.");
        Require(passed.All(item => item.Response is { HasPointwiseOutcomes: true,
            CapabilitySnapshot.CertificationStatus: VerificationStatus.Passed, Result.ReferenceStress: not null } &&
            item.Response.Result.Manifest.InputHash == item.Input.InputHash &&
            item.Response.Result.Points.All(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes)),
            "Every completed case was solved and certified against its frozen input.");
        Require(passed.Select(item => item.Input.CaseId).SequenceEqual(run.Summary.ResultsOrderedByCaseId.Select(r => r.CaseId))
            && progress[^1] == new BatchProgressReport(8, passed.Length, rejected.Length, 0, null, AnalysisStage.Batch),
            "Deterministic aggregation and cumulative progress.");
        Require(run.Curves.Count() == passed.Length && run.Curves.All(series =>
            series.Samples.All(s => s.LowestCertifiedMode is { LoadFactorLambda: > 0 }) &&
            series.Samples.All(s => s.LengthKind == (series.AnalysisType == AnalysisType.SignatureCurve
                ? LengthParameterKind.HalfWavelength : LengthParameterKind.PhysicalMemberLength))),
            "Comparable curve samples use certified roots and preserve their length kind.");

        using var cancel = new CancellationTokenSource();
        var cancellationProgress = new List<BatchProgressReport>();
        var interrupted = await runner.RunAsync(new BatchAnalysisRequest([signatures[0], signatures[1], members.Cases[0]]),
            new CallbackProgress(p =>
            {
                cancellationProgress.Add(p);
                if (p.CurrentCaseId == signatures[1].CaseId && p.CurrentStage == AnalysisStage.EigenSolve)
                    cancel.Cancel();
            }), cancel.Token);
        Require(interrupted.Summary is { ExecutionStatus: ExecutionStatus.Cancelled, CompletedCount: 1, CancelledCount: 2 }
            && interrupted.Cases.Single(item => item.Input == signatures[1]).Response?.ExecutionStatus == ExecutionStatus.Cancelled
            && interrupted.Cases.Single(item => item.Input == members.Cases[0]).Response is null,
            "The real in-flight solve was cancelled, queued work was not started, and prior results survived.");
        var recovered = await runner.RunAsync(new BatchAnalysisRequest([signatures[1]]));
        Require(recovered.Summary.ExecutionStatus == ExecutionStatus.Completed, "A new run works after cancellation.");

        await CheckExport(run, output, "mixed");
        await CheckExport(interrupted, output, "cancelled");
        var json = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        File.WriteAllText(Path.Combine(output, "evidence.json"), JsonSerializer.Serialize(new
        {
            Runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            Platform = Environment.OSVersion.ToString(),
            MemberService = memberService,
            Cases = run.Cases.Select(item => new
            {
                item.Input.CaseId, item.Input.InputHash, item.Input.Mesh.ContentHash, item.Status, item.Diagnostics,
                item.Response?.CapabilitySnapshot.CertificationStatus,
                Manifest = item.Response?.Result?.Manifest,
                Stations = item.Response?.Result?.Points.Select(p => new
                {
                    p.LengthKind, p.LengthMm, p.EndCondition, p.BucklingStatus, p.ValidPositiveRootCount, p.MissingRootCount,
                    Lambda = p.Modes.FirstOrDefault()?.LoadFactorLambda
                })
            }),
            Progress = progress,
            CancellationProgress = cancellationProgress,
            OpenXmlFormatErrors = 0,
            CsvExcelParity = true,
            RecoveredAfterCancellation = true
        }, json));
        Console.WriteLine($"K2-BATCH passed: {passed.Length} certified cases, {rejected.Length} rejections; cancellation, retry and exports verified.");
        return 0;
    }

    private static AnalysisInput Freeze(DesktopEditorViewModel editor, string shape, double thickness, double? memberLength)
    {
        if (shape == "ST170")
        {
            editor.SwitchToClosedPresetCommand.Execute(null);
            Require(editor.Section.ApplyStandardSt170((int)(10 * thickness), 3, 2), "ST170 geometry");
        }
        else
        {
            editor.SwitchToOpenPresetCommand.Execute(null);
            editor.Section.SelectedPreset = PresetSectionKind.LippedChannel;
            editor.Section.CornerRadiusText = "0";
            editor.Section.StraightSubdivisionsText = "3";
            editor.Section.PrimaryHeightOrSideText = "121";
            editor.Section.SecondaryWidthText = "81";
            editor.Section.LipLengthText = "15.5";
            editor.Section.ThicknessText = Number(thickness);
        }

        editor.CaseId = $"{shape}-t{Number(thickness)}/{(memberLength.HasValue ? "L" + Number(memberLength.Value) : "half-wave")}";
        // The reference load for normalized pure compression is one MPa times the actual strip area.
        var mesh = editor.ActiveBuiltMesh ?? throw new InvalidDataException("No preset mesh");
        double area = mesh.Strips.Sum(strip =>
        {
            var a = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.StartNodeId]];
            var b = mesh.Nodes[mesh.ExternalNodeIdToIndex[strip.EndNodeId]];
            return strip.ThicknessMm * double.Hypot(a.XMm - b.XMm, a.ZMm - b.ZMm);
        });
        editor.Loading.ForceUnit = ForceDisplayUnit.Newton;
        editor.Loading.AxialForceText = Number(area);
        editor.Loading.MomentXText = editor.Loading.MomentZText = "0";
        editor.AnalysisMode.SelectedAnalysisType = memberLength.HasValue
            ? AnalysisType.GeneralBoundaryMember : AnalysisType.SignatureCurve;
        editor.AnalysisMode.RequestedModeCountText = memberLength.HasValue ? "3" : "10";
        editor.AnalysisMode.HalfWavelengthsText = "60, 100, 140";
        editor.AnalysisMode.MemberEndCondition = EndConditionKind.SimplySupportedClamped;
        editor.AnalysisMode.LongitudinalTermsText = "1, 2, 3";
        editor.AnalysisMode.MemberLengthText = Number(memberLength ?? 600);
        var frozen = editor.ValidateAndFreeze();
        return frozen.FrozenSnapshot?.AnalysisInput ??
            throw new InvalidDataException(string.Join(" | ", frozen.Diagnostics.Select(d => d.Reason)));
    }

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static async Task CheckExport(InternalBatchRun run, string directory, string file)
    {
        string csv = Path.Combine(directory, file + ".csv");
        string xlsx = Path.Combine(directory, file + ".xlsx");
        await BatchResultExporter.ExportAsync(run, csv);
        await BatchResultExporter.ExportAsync(run, xlsx);
        using var workbook = SpreadsheetDocument.Open(xlsx, false);
        var errors = new OpenXmlValidator().Validate(workbook).ToArray();
        Require(errors.Length == 0, string.Join(" | ", errors.Select(e => e.Description)));
        var rows = workbook.WorkbookPart!.WorksheetParts.Single().Worksheet!.Descendants<Row>().ToArray();
        using var parser = new TextFieldParser(csv) { HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        parser.SetDelimiters(",");
        foreach (var row in rows)
        {
            var cells = row.Elements<Cell>().ToArray();
            var values = cells.Select(cell => cell.DataType?.Value == CellValues.Boolean
                ? (cell.InnerText == "1").ToString() : cell.InnerText);
            Require(parser.ReadFields()?.SequenceEqual(values) == true && cells.All(c => c.CellFormula is null),
                "CSV and Excel row values differ or contain a formula.");
        }

        Require(parser.EndOfData && rows.Length > run.Cases.Count, "Both exports include their full long table.");
        var header = rows[0].Elements<Cell>().Select(cell => cell.InnerText).ToArray();
        int caseId = Array.IndexOf(header, "CaseId");
        int length = Array.IndexOf(header, "PhysicalMemberLengthMm");
        int halfWave = Array.IndexOf(header, "HalfWavelengthMm");
        int lambda = Array.IndexOf(header, "LoadFactorLambda");
        foreach (var item in run.Cases)
        {
            var matching = rows.Skip(1).Select(row => row.Elements<Cell>().ToArray())
                .Where(cells => cells[caseId].InnerText == item.Input.CaseId).ToArray();
            Require(matching.Length > 0 && matching.All(cells =>
                (item.Input.MemberAnalysis is null || cells[length].DataType?.Value == CellValues.Number) &&
                (item.Input.MemberAnalysis is null ? cells[length].InnerText == "" : cells[halfWave].InnerText == "") &&
                (item.Status == ExecutionStatus.Completed ? cells[lambda].DataType?.Value == CellValues.Number
                    : cells[lambda].InnerText == "")), "Every case was exported with its own units, status and numeric cells.");
        }
    }

    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidDataException(detail);
    }

    private sealed class CallbackProgress(Action<BatchProgressReport> report) : IProgress<BatchProgressReport>
    {
        public void Report(BatchProgressReport value) => report(value);
    }
}
