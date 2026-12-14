using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Animusphere.Experiments.G3;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2R3IntegrationCheck
{
    public static int Run(string output, string? examples = null)
    {
        Directory.CreateDirectory(output);
        try
        {
            Verify(output, examples);
            return 0;
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), e.ToString());
            return 2;
        }
    }

    private static void Verify(string output, string? examples)
    {
        var collection = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(collection);
        collection.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
        using var services = collection.BuildServiceProvider();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var load = editor.Loading;
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        var production = services.GetRequiredService<IFsmAnalysisService>();
        var curves = services.GetRequiredService<CurveWorkspaceViewModel>();
        Require(service is InternalFsmAnalysisService and IInternalFsmLoadingPreviewService &&
            production is LockedFsmAnalysisService, "Product registrations");
        if (examples is not null)
        {
            foreach (var (file, order, initial) in new[] { ("卷边C型钢_纯压", 84, 60), ("ST170_纯压", 192, 48) })
            {
                Require(workspace.OpenProjectAsync(Path.Combine(examples, file + ".animusphere")).GetAwaiter().GetResult().IsSuccess &&
                    workspace.ActiveResult is null, file + " input-only project");
                var input = Freeze(editor);
                Require(input.Mesh.Nodes.Count * 4 == order && input.SignatureSweep?.HalfWavelengthsMm.Count == initial &&
                    input.Precision.RequestedModeCount == 10 && input.Precision.IncludeClusterCompletion, file + " scan");
                var op = workspace.BeginAsyncOperation(file);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var response = service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
                clock.Stop();
                Require(response.Result is { } scan && scan.Points.Count >= initial &&
                    scan.Points.All(p => p.BucklingStatus == Certified && p.Modes.Count >= 10) &&
                    workspace.TryPublishInternalResult(op, input, response).IsSuccess, file + " certified scan");
                var result = response.Result!;
                int index = order == 192 ? 19 : 0;
                Require(curves.TrySelectByOriginalIndices(index, 1) &&
                    workspace.TryResolveSelectedEigenpair().Value?.Mode == result.Points[index].Modes[0],
                    file + " selected curve point and eigenpair");
                File.WriteAllText(Path.Combine(output, order + ".json"), JsonSerializer.Serialize(new
                {
                    input.InputHash, input.Mesh.ContentHash, scanMs = clock.Elapsed.TotalMilliseconds,
                    points = result.Points.Select(p => new { p.LengthMm, modes = p.Modes.Select(m =>
                        new { m.LoadFactorLambda, m.NormalizedResidual, m.ClusterId }) })
                }));
                Require(workspace.CloseProjectAsync().GetAwaiter().GetResult().IsSuccess, file + " close");
            }
            return;
        }

        K2R3SignatureCheck.ConfigurePreset(editor);
        editor.AnalysisMode.LogSweepMinText = "40";
        editor.AnalysisMode.LogSweepMaxText = "6000";
        editor.AnalysisMode.LogSweepPointCountText = "16";
        editor.AnalysisMode.GenerateLogHalfWavelengths();
        editor.CaseId = "K2-R3-Signature";
        var signatureSample = workspace.SaveProjectAsync(Path.Combine(output, "K2-R3-Signature.animusphere"),
            overwriteExisting: false).GetAwaiter().GetResult();
        Require(signatureSample.IsSuccess, "Save signature-curve sample");
        K2R3AdaptiveCheck.SetSweep(editor, 48);
        editor.CaseId = "K2-R3-Adaptive";
        var adaptiveSample = workspace.SaveProjectAsync(Path.Combine(output, "K2-R3-Adaptive.animusphere"),
            overwriteExisting: false).GetAwaiter().GetResult();
        Require(adaptiveSample.IsSuccess, "Save adaptive signature-curve sample");
        editor.AnalysisMode.HalfWavelengthsText = "40, 375";
        load.UseK2LoadCaseMode = true;
        load.ForceUnit = ForceDisplayUnit.Newton;
        load.MomentUnit = MomentDisplayUnit.NewtonMillimeter;
        var x = CoordinateAxis.SectionHorizontalX;
        var z = CoordinateAxis.SectionVerticalZ;
        var fixedPath = FsmLoadingPath.FixedAxialForce;
        var prop = FsmLoadingPath.Proportional;
        var bending = FsmLoadCase.PureBending;
        var compression = FsmLoadCase.CompressionBending;
        var tension = FsmLoadCase.TensionBending;
        (string Name, FsmLoadCase Case, FsmLoadingPath Path, CoordinateAxis Axis, int Direction,
            string N, string M, FsmBucklingPointStatus First, FsmBucklingPointStatus Second)[] cases =
        [
            ("axial", FsmLoadCase.PureCompression, prop, x, 1, "0", "1", Certified, Certified),
            ("mx", bending, prop, x, 1, "0", "1", Certified, Certified),
            ("mxMinus", bending, prop, x, -1, "0", "1", Certified, Certified),
            ("fixedZero", compression, fixedPath, x, 1, "0", "1", Certified, Certified),
            ("fixedCompression", compression, fixedPath, x, 1, "500", "1", Certified, Certified),
            ("fixedTension", tension, fixedPath, z, -1, "-500", "1", Certified, Certified),
            ("proportional", compression, prop, z, 1, "500", "20000", Certified, Certified),
            ("proportionalTension", tension, prop, x, -1, "-500", "100000", Certified, Certified),
            ("mixedLength", compression, fixedPath, x, 1, "25000", "1", FsmBucklingPointStatus.InitialUnstable, Certified),
            ("nearCritical", compression, fixedPath, x, 1, "20842.9069893592", "1", FsmBucklingPointStatus.InitialIndeterminate, Certified),
            ("allTension", tension, prop, z, 1, "-500", "1", FsmBucklingPointStatus.NoPositiveRoot, FsmBucklingPointStatus.NoPositiveRoot)
        ];

        foreach (var test in cases)
        {
            load.SelectedLoadCase = test.Case;
            load.SelectedLoadingPath = test.Path;
            load.SelectedBendingAxis = test.Axis;
            load.BendingDirection = test.Direction;
            load.K2AxialForceText = test.N;
            load.K2ReferenceMomentMagnitudeText = test.M;
            editor.CaseId = test.Name;
            Require(!workspace.HasCurrentUsableResult, test.Name + " invalidated previous result");
            AnalysisInput input = Freeze(editor);
            if (test.Name == "axial")
            {
                var shortTimeout = ((InternalFsmAnalysisService)service).Run(input, null, default,
                    desktopDeadline: TimeSpan.FromMilliseconds(1));
                Require(shortTimeout.Diagnostics.Any(d => d.Code == "K2.FailureLog"), "Timeout archive");
                Require(shortTimeout.Result is null && shortTimeout.Diagnostics.Any(d => d.Code == "K2.BatchTimeout"),
                    "Short open scan must honor the desktop deadline");
                var inFlight = ((InternalFsmAnalysisService)service).Run(input, new DelaySecondPoint(), default,
                    desktopDeadline: TimeSpan.FromSeconds(2));
                Require(inFlight.Result is null && inFlight.Diagnostics.Any(d => d.Code == "K2.BatchTimeout") &&
                    inFlight.Diagnostics.Any(d => d.Code == "K2.FailureLog"), "In-flight timeout archive");
                var sample = workspace.SaveProjectAsync(Path.Combine(output, "K2-R3-Channel.animusphere"),
                    overwriteExisting: false).GetAwaiter().GetResult();
                Require(sample.IsSuccess, "Save blank-result sample input");
            }

            if (test.Name == "fixedCompression")
            {
                editor.AnalysisMode.NormalizedResidualToleranceText = "1e-30";
                var strict = Freeze(editor);
                editor.AnalysisMode.NormalizedResidualToleranceText = "1e-8";
                var failed = ((InternalFsmAnalysisService)service).Run(strict, null, default);
                Require(failed.ExecutionStatus == ExecutionStatus.Failed && failed.Result is null &&
                    failed.Diagnostics[0].Reason.Contains("residual", StringComparison.OrdinalIgnoreCase) &&
                    failed.Diagnostics.Any(d => d.Code == "K2.FailureLog"), "Fixed-load residual failure archive");

                // Use an existing file as parent to exercise a real I/O error even as administrator.
                var blocked = new InternalFsmAnalysisService(new WindowsG3Backend(), new ProjectStorageOptions
                    { RecentFilesDirectory = Path.Combine(output, "K2-R3-Channel.animusphere") }).Run(strict, null, default);
                Require(blocked.ExecutionStatus == failed.ExecutionStatus && blocked.Result is null &&
                    blocked.Diagnostics[0].Code == failed.Diagnostics[0].Code &&
                    blocked.Diagnostics.Any(d => d.Code == "K2.FailureLogUnavailable"), "Retain failure on log write error");
            }

            var operation = workspace.BeginAsyncOperation(test.Name);
            var response = service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            Require(response.Result is not null && response.IsSuccess, test.Name + ": " + string.Join(" | ", response.Diagnostics));
            var result = response.Result!;
            Require(result.Points.Select(p => p.BucklingStatus).SequenceEqual(new FsmBucklingPointStatus?[] { test.First, test.Second }),
                test.Name + ": " + string.Join(", ", result.Points.Select(p => p.BucklingStatus)));
            Require(response.Diagnostics.Any(d => d.Code == "K2.FailureLog") == (test.First != Certified),
                test.Name + " log only incomplete coverage");
            if (test.First != Certified)
            {
                string expected = test.Second == Certified ? "K2.Partial" : "K2.NoPositiveRoot";
                Require(response.Diagnostics.Any(d => d.Code == expected) &&
                    response.CapabilitySnapshot.CertificationStatus != VerificationStatus.Passed, test.Name + " coverage");
                if (test.First == FsmBucklingPointStatus.NoPositiveRoot)
                    Require(result.Points.All(p => p.ValidPositiveRootCount == 0 && p.Modes.Count == 0 &&
                        p.Diagnostics.Any(d => d.Code == "K2.RejectedColumns" &&
                            d.Reason.Contains($"1..{input.Mesh.Nodes.Count * 4}=Negative", StringComparison.Ordinal))),
                        "No-root spectrum must account for every rejected column");
            }
            var publication = workspace.TryPublishInternalResult(operation, input, response);
            Require(publication.IsSuccess && workspace.HasCurrentUsableResult, test.Name + " publication");
            var reference = result.ReferenceStress!;
            var fixedStress = result.FixedStress;
            Require(reference.NodalStresses.Select(s => s.NodeId).SequenceEqual(input.Mesh.Nodes.Select(n => n.Id)) &&
                fixedStress?.ReferenceAxialForceN == input.FixedAxialForceN, test.Name + " reference stress and preload");
            foreach (var mode in result.Points.SelectMany(p => p.Modes))
            {
                Require(mode.CriticalAxialForceN == (input.FixedAxialForceN ?? mode.LoadFactorLambda * reference.ReferenceAxialForceN) &&
                    mode.CriticalMomentXMxNmm == mode.LoadFactorLambda * reference.ReferenceMomentXMxNmm &&
                    mode.CriticalMomentZMzNmm == mode.LoadFactorLambda * reference.ReferenceMomentZMzNmm &&
                    mode.NormalizedResidual <= 1e-8, test.Name + " physical load and residual");
            }

            if (test.Second == Certified)
            {
                Require(curves.ActiveVerticalAxis == (test.Case == FsmLoadCase.PureCompression
                    ? Animusphere.Desktop.Curves.Model.CurveVerticalAxisKind.CriticalCompressiveStressMpa
                    : Animusphere.Desktop.Curves.Model.CurveVerticalAxisKind.CriticalMomentMagnitudeKnm),
                    test.Name + " default display quantity");
                Require(!curves.LogY, test.Name + " default linear vertical scale");
                Require(curves.TrySelectByOriginalIndices(1, 2), test.Name + " select exact curve sample");
                Require(workspace.TryResolveSelectedEigenpair().Value?.Mode == result.Points[1].Modes[1],
                    test.Name + " resolved same-run eigenpair");
            }
            else
            {
                Require(workspace.ActiveSelection is null && !curves.TrySelectByOriginalIndices(1, 1),
                    test.Name + " empty curve point and no mode");
            }

            if (test.Name is "fixedTension" or "proportional" or "allTension")
                VerifyProject(output, test.Name, workspace, editor, input, publication.Value!, result);

            if (test.Name == "fixedTension")
            {
                editor.Section.ThicknessText = "0.81";
                Require(!workspace.HasCurrentUsableResult && Freeze(editor).FixedAxialForceN == -500,
                    "Editing thickness invalidates result and retains N0");
                Require(!workspace.TryPublishInternalResult(operation, input, response).IsSuccess,
                    "Late result rejected after edit");
                editor.Section.ThicknessText = "0.8";
            }

            File.WriteAllText(Path.Combine(output, test.Name + ".json"), JsonSerializer.Serialize(new
            {
                result.Manifest, result.ReferenceStress, result.FixedStress,
                response.CapabilitySnapshot, response.HasPointwiseOutcomes,
                points = result.Points.Select(p => new
                {
                    p.LengthMm, status = p.BucklingStatus?.ToString(), p.Diagnostics,
                    modes = p.Modes.Select(m => new
                    {
                        m.ModeIndex, m.ClusterId, m.LoadFactorLambda, m.CriticalAxialForceN,
                        m.CriticalMomentXMxNmm, m.CriticalMomentZMzNmm, m.NormalizedResidual
                    })
                })
            }));
        }

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var cancellation = service.RunSingleAnalysisAsync(Freeze(editor), cancellationToken: cancelled.Token).GetAwaiter().GetResult();
        Require(cancellation.ExecutionStatus == ExecutionStatus.Cancelled && cancellation.Result is null, "Cancellation");
        Require(!cancellation.Diagnostics.Any(d => d.Stage == AnalysisStage.Storage), "No cancellation archive");
        VerifyExactlyCritical(Freeze(editor));
        VerifyMemberLog((InternalFsmAnalysisService)service, Freeze(editor).Material);
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        {
            service = service.GetType().FullName, production = production.GetType().FullName,
            caseCount = cases.Length, exactCritical = true, cancelled = true
        }));
    }

    private const FsmBucklingPointStatus Certified = FsmBucklingPointStatus.CertifiedModes;

    private static void VerifyProject(string output, string name, IActiveProjectWorkspace workspace,
        DesktopEditorViewModel editor, AnalysisInput input, WorkspaceResultDescriptor published, AnalysisResult result)
    {
        string path = Path.Combine(output, name + ".animusphere");
        var draft = editor.CaptureK2LoadingDraft();
        var selection = workspace.ActiveSelection;
        var saved = workspace.SaveProjectAsync(path, overwriteExisting: false).GetAwaiter().GetResult();
        Require(saved.IsSuccess, name + " save: " + string.Join(" | ", saved.Diagnostics));
        Require(workspace.CloseProjectAsync().GetAwaiter().GetResult().IsSuccess, name + " close");
        var open = workspace.OpenProjectAsync(path).GetAwaiter().GetResult();
        Require(open.IsSuccess && editor.CaptureK2LoadingDraft() == draft &&
            Freeze(editor).InputHash == input.InputHash && workspace.HasCurrentUsableResult &&
            workspace.ActiveResult is { IsRestoredFromProject: true } restored &&
            restored.Provenance.ResultDigestSha256 == published.Provenance.ResultDigestSha256 &&
            restored.AnalysisResult?.FixedStress?.ReferenceAxialForceN == result.FixedStress?.ReferenceAxialForceN,
            name + " reopen: " + string.Join(" | ", open.Diagnostics));
        Require(workspace.ActiveSelection?.OriginalLengthIndex == selection?.OriginalLengthIndex &&
            workspace.ActiveSelection?.OriginalModeNumber == selection?.OriginalModeNumber,
            name + " reopened selection");
        if (selection is not null)
            Require(workspace.TryResolveSelectedEigenpair().Value?.Mode.RawEigenvector.Span.SequenceEqual(
                result.Points[1].Modes[1].RawEigenvector.Span) == true, name + " reopened exact vector");
    }

    private sealed class DelaySecondPoint : IProgress<AnalysisProgressReport>
    {
        private int _count;

        public void Report(AnalysisProgressReport report)
        {
            // Cross the actual guarded timer after assembly, without changing solver code or budgets.
            if (report.StatusKey == "K2.EigenSolve" && ++_count == 2)
                Thread.Sleep(TimeSpan.FromMilliseconds(2200));
        }
    }

    private static void VerifyMemberLog(InternalFsmAnalysisService service, MaterialDefinition material)
    {
        var preset = new LippedChannelSectionParameters(121, 81, 15.5, 1, material.Id, straightSubdivisions: 2);
        var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("member", "Member", preset)).Value!;
        var load = K2LoadingPreparation.Prepare(mesh, new(FsmLoadCase.CompressionBending, FsmLoadingPath.FixedAxialForce,
            CoordinateAxis.SectionHorizontalX, 1, 1e9, null)).Value!.VariableLoading;
        var spec = new MemberAnalysisSpecification(600, EndConditionKind.SimplySupported, [1, 2, 3]);
        var precision = new SolverPrecisionOptions(requestedModeCount: 3);
        string hash = EditorInputFingerprint.Compute("member", CaseOriginKind.Derived, material, mesh, load,
            AnalysisType.GeneralBoundaryMember, null, spec, precision, "Check", 1e9);
        var input = AnalysisInput.CreateMemberAnalysis("member", CaseOriginKind.Derived, material, mesh, load,
            spec, precision, "Check", hash, 1e9);
        var outcome = service.Run(input, null, default);
        Require(outcome.Result?.Points.Single().BucklingStatus == FsmBucklingPointStatus.InitialUnstable &&
            outcome.Diagnostics.Any(d => d.Code == "K2.FailureLog"), "Physical length preload archive");
    }

    private static void VerifyExactlyCritical(AnalysisInput input)
    {
        var system = GlobalMatrixAssembler.Assemble(input.Mesh, input.Material, input.Loading,
            LongitudinalExpansionSpec.ForHalfWavelength(40)).Value!;
        int order = system.ReducedSystem.ReducedElasticStiffness.RowCount;
        var values = new double[order * order];
        for (int i = 0; i < order; i++)
            values[i * order + i] = i + 1;
        var diagonal = DenseMatrixBuffer.Create(order, order, values);
        var fixture = system with
        {
            ReducedSystem = system.ReducedSystem with
            {
                ReducedElasticStiffness = diagonal,
                ReducedGeometricStiffness = diagonal
            }
        };
        using var session = new WindowsG3Backend().Open();
        var solver = new G3GeneralizedEigenSolverAdapter(session.Certifier, session.Budget);
        var response = K2CertifiedPoint.Solve(fixture, 40, input.Precision, solver, default, fixture);
        Require(response.Value is { BucklingStatus: FsmBucklingPointStatus.InitialCritical, Modes.Count: 0 },
            "Analytical exact-critical preload guard");
    }

    private static AnalysisInput Freeze(DesktopEditorViewModel editor) =>
        editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput ?? throw new InvalidDataException(
            "Could not freeze desktop editor input: " + string.Join(" | ", editor.ValidationSummary.Diagnostics));

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
