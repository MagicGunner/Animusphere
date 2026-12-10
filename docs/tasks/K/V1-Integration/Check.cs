using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Reconstruction;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class V1IntegrationCheck
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] != "--verify-v1-integration")
            return Program.Main(args);
        if (args.Length != 3)
            throw new ArgumentException("Expected <new output directory> <General-Core examples directory>.");

        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string output = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(output);
        try
        {
            Run(output, Path.GetFullPath(args[2]));
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), error.ToString());
            return 2;
        }
    }

    private static void Run(string output, string examples)
    {
        var registration = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(registration);
        registration.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
        using var services = registration.BuildServiceProvider();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        var production = services.GetRequiredService<IFsmAnalysisService>();
        Require(production is LockedFsmAnalysisService, "Public production service registration");

        // These two frozen examples are distinct from the legacy C/ST170 domains.
        foreach (string shape in new[] { "Z", "Rect" })
        {
            string id = "general-" + shape;
            var opened = workspace.OpenProjectAsync(Path.Combine(examples, shape + ".animusphere")).GetAwaiter().GetResult();
            Require(opened.IsSuccess, id + " open: " + Describe(opened.Diagnostics));
            var input = Freeze(editor, id);
            var response = Execute(id, input);
            var point = response.Result!.Points.Single(p => p.LengthMm == 300);
            Require(point.LengthKind == LengthParameterKind.HalfWavelength &&
                point.BucklingStatus == FsmBucklingPointStatus.CertifiedModes && point.Modes.Count >= 10,
                id + " independently benchmarked 300 mm point");
        }

        // Comparisons use the independent CUFSM first roots from Boundary-Core points.csv.
        foreach (var (id, boundary, root) in new[]
        {
            ("member-ss", EndConditionKind.SimplySupported, 108.485172028522),
            ("member-cc", EndConditionKind.ClampedClamped, 99.8014530028421),
            ("member-sc", EndConditionKind.SimplySupportedClamped, 94.161519089909)
        })
        {
            var input = ConfigureMember(id, 3, 600, boundary, "1, 2, 3");
            var response = Execute(id, input);
            CheckMember(response.Result!, input, root);
        }

        var oversized = ConfigureMember("member-256", 3, 600, EndConditionKind.SimplySupportedClamped, "1, 2, 3, 4");
        Require(4 * oversized.Mesh.Nodes.Count * oversized.MemberAnalysis!.LongitudinalTerms.Count == 256,
            "Full order witness");
        var refusal = service.EvaluateAdmission(oversized);
        var refused = service.RunSingleAnalysisAsync(oversized).GetAwaiter().GetResult();
        Write(output, "member-256", new { refusal, refused.ExecutionStatus, refused.Diagnostics });
        Require(!refusal.IsAllowed && refusal.Code == "K2.NotSupported" &&
            refusal.Reason.Contains("256", StringComparison.Ordinal) && refusal.Reason.Contains("240", StringComparison.Ordinal) &&
            refused.Result is null && refused.Diagnostics.Any(d => d.Code == "K2.NotSupported"), "256 versus 240 guard");

        const string fixedId = "member-sc-fixed-z";
        var fixedInput = ConfigureMember(fixedId, 4, 1200, EndConditionKind.SimplySupportedClamped, "1, 2", fixedAxial: true);
        Require(fixedInput.FixedAxialForceN == 1000, fixedId + " frozen axial preload");
        var fixedResponse = Execute(fixedId, fixedInput);
        var fixedResult = fixedResponse.Result!;
        var originalPoint = CheckMember(fixedResult, fixedInput, 1006.6048000851);
        Require(fixedResult.FixedStress?.ReferenceAxialForceN == 1000 && originalPoint.Modes.All(m => m.CriticalAxialForceN == 1000),
            fixedId + " fixed preload carried by certified output");

        var published = workspace.TryPublishInternalResult(workspace.BeginAsyncOperation(fixedId), fixedInput, fixedResponse);
        Require(published.IsSuccess && workspace.HasCurrentUsableResult, fixedId + " publish: " + Describe(published.Diagnostics));
        string project = Path.Combine(output, fixedId + ".animusphere");
        var saved = workspace.SaveProjectAsync(project, overwriteExisting: false).GetAwaiter().GetResult();
        Require(saved.IsSuccess, fixedId + " save: " + Describe(saved.Diagnostics));
        Require(workspace.CloseProjectAsync().GetAwaiter().GetResult().IsSuccess, fixedId + " close");

        using var reopenedServices = registration.BuildServiceProvider();
        var reopenedWorkspace = reopenedServices.GetRequiredService<IActiveProjectWorkspace>();
        var reopenedEditor = reopenedServices.GetRequiredService<DesktopEditorViewModel>();
        var restored = reopenedWorkspace.OpenProjectAsync(project).GetAwaiter().GetResult();
        Require(restored.IsSuccess, fixedId + " reopen: " + Describe(restored.Diagnostics));
        var reopenedInput = Freeze(reopenedEditor, fixedId);
        Require(reopenedInput.InputHash == fixedInput.InputHash && reopenedInput.FixedAxialForceN == 1000,
            fixedId + " reopened frozen input and fixed axial preload");
        var descriptor = reopenedWorkspace.ActiveResult;
        Require(reopenedWorkspace.HasCurrentUsableResult && descriptor is { IsRestoredFromProject: true } &&
            descriptor.ResultId == fixedResult.Manifest.EvidenceId &&
            descriptor.Provenance.ResultDigestSha256 == published.Value!.Provenance.ResultDigestSha256 &&
            descriptor.AnalysisResult is not null, fixedId + " result identity and provenance after reopen");
        var reopenedResult = descriptor!.AnalysisResult!;
        var reopenedPoint = CheckMember(reopenedResult, reopenedInput, 1006.6048000851);
        Require(reopenedResult.FixedStress?.ReferenceAxialForceN == 1000 && reopenedResult.Manifest == fixedResult.Manifest &&
            reopenedPoint.Modes.Count == originalPoint.Modes.Count &&
            reopenedPoint.Modes.Zip(originalPoint.Modes).All(pair =>
                pair.First.CriticalAxialForceN == 1000 &&
                pair.First.RawEigenvector.Span.SequenceEqual(pair.Second.RawEigenvector.Span)),
            fixedId + " restored preload, manifest and complete vectors");
        Write(output, "roundtrip", new { reopenedInput.InputHash, reopenedInput.FixedAxialForceN,
            descriptor.ResultId, descriptor.IsRestoredFromProject, descriptor.Provenance.ResultDigestSha256,
            reopenedResult.Manifest, modeCount = reopenedPoint.Modes.Count });

        AnalysisExecutionResponse Execute(string id, AnalysisInput input)
        {
            var publicAdmission = production.EvaluateAdmission(AnalysisInvocationOrigin.DirectServiceCall, input);
            var publicResult = production.RunSingleAnalysisAsync(input, AnalysisInvocationOrigin.DirectServiceCall).GetAwaiter().GetResult();
            Require(!publicAdmission.IsAllowed && publicResult.Result is null, id + " public production lock");
            var admission = service.EvaluateAdmission(input);
            Require(admission.IsAllowed, id + " internal admission: " + admission.Reason);
            var response = service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            var result = response.Result;
            Write(output, id, new { admission, publicAdmission, response.ExecutionStatus, response.Diagnostics,
                manifest = result?.Manifest,
                points = result?.Points.Select(p => new { p.LengthKind, p.LengthMm, p.EndCondition, p.LongitudinalTerms,
                    p.BucklingStatus, p.Diagnostics, modes = p.Modes.Select(m => new { m.LoadFactorLambda,
                        m.CriticalAxialForceN, m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm, m.NormalizedResidual }) }) });
            Require(response.IsSuccess && result is not null, id + " calculation: " + Describe(response.Diagnostics));
            Require(result!.Manifest.InputHash == input.InputHash && result.Manifest.MeshHash == input.Mesh.ContentHash &&
                !string.IsNullOrWhiteSpace(result.Manifest.EvidenceId), id + " run identity");
            return response;
        }

        AnalysisInput ConfigureMember(string id, int divisions, int length, EndConditionKind boundary,
            string terms, bool fixedAxial = false)
        {
            K2R3SignatureCheck.ConfigurePreset(editor);
            editor.CaseId = id;
            editor.Section.PrimaryHeightOrSideText = "121";
            editor.Section.SecondaryWidthText = "81";
            editor.Section.LipLengthText = "15.5";
            editor.Section.ThicknessText = "1";
            editor.Section.StraightSubdivisionsText = divisions.ToString(CultureInfo.InvariantCulture);
            editor.AnalysisMode.SelectedAnalysisType = AnalysisType.GeneralBoundaryMember;
            editor.AnalysisMode.SetMemberLengthMm(length);
            editor.AnalysisMode.MemberEndCondition = boundary;
            editor.AnalysisMode.LongitudinalTermsText = terms;
            editor.AnalysisMode.RequestedModeCountText = "3";
            editor.Loading.ForceUnit = ForceDisplayUnit.Newton;
            editor.Loading.MomentUnit = MomentDisplayUnit.NewtonMillimeter;
            editor.Loading.SelectedLoadCase = fixedAxial ? FsmLoadCase.CompressionBending : FsmLoadCase.PureCompression;
            editor.Loading.SelectedLoadingPath = fixedAxial ? FsmLoadingPath.FixedAxialForce : FsmLoadingPath.Proportional;
            editor.Loading.SelectedBendingAxis = CoordinateAxis.SectionVerticalZ;
            editor.Loading.K2AxialForceText = "1000";
            editor.Loading.K2ReferenceMomentMagnitudeText = "50000";
            return Freeze(editor, id);
        }
    }

    private static AnalysisInput Freeze(DesktopEditorViewModel editor, string id)
    {
        var validation = editor.ValidateAndFreeze();
        return validation.FrozenSnapshot?.AnalysisInput ??
            throw new InvalidDataException(id + " freeze: " + Describe(validation.Diagnostics));
    }

    private static LengthAnalysisPointResult CheckMember(AnalysisResult result, AnalysisInput input, double expectedRoot)
    {
        var member = input.MemberAnalysis!;
        var point = result.Points.Single();
        Require(result.AnalysisType == AnalysisType.GeneralBoundaryMember && result.SignatureScan is null &&
            point.LengthKind == LengthParameterKind.PhysicalMemberLength && point.LengthMm == member.MemberLengthMm &&
            point.EndCondition == member.EndCondition && point.LongitudinalTerms.SequenceEqual(member.LongitudinalTerms) &&
            point.BucklingStatus == FsmBucklingPointStatus.CertifiedModes && point.Modes.Count >= 3,
            input.CaseId + " physical point and certified modes");
        Require(Math.Abs(point.Modes[0].LoadFactorLambda / expectedRoot - 1) <= 0.001, input.CaseId + " CUFSM first root");
        foreach (var mode in point.Modes)
        {
            var field = ModeShapeSampler.SampleMode(new(input.CaseId, input.Mesh, mode, point.LengthKind, point.LengthMm, point.EndCondition));
            Require(field.IsValid && field.LongitudinalTerms.SequenceEqual(member.LongitudinalTerms) &&
                field.Vertices.Count > 0, input.CaseId + " physical mode reconstruction");
        }
        return point;
    }

    private static void Write(string folder, string id, object data) =>
        File.WriteAllText(Path.Combine(folder, id + ".json"), JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));

    private static string Describe(IEnumerable<Diagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Select(d => d.Code + " " + d.Reason));

    private static void Require(bool condition, string detail)
    {
        if (!condition) throw new InvalidDataException(detail);
    }
}
