using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Curves.Plot;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Workspace;
using Avalonia;
using Xunit;

namespace Animusphere.Desktop.AlphaUi.Tests;

public sealed class CurvesIntegrationAndContractTests
{
    private static (ActiveProjectWorkspace Workspace, LocalizationService I18n, CurveWorkspaceViewModel Curves) CreateStack(
        bool syntheticDevMode = false,
        IReferenceDataPort? refPort = null)
    {
        var i18n = new LocalizationService(
            [CommonCatalog.Create(), EditorCatalog.Create(), CurveCatalog.Create()],
            new LocalizationOptions { InitialLanguage = AppLanguage.ZhCn, ThrowOnMissingKey = true });
        var editorLabels = new EditorLabels(i18n);
        var editor = new DesktopEditorViewModel(
            new MaterialEditorViewModel(editorLabels),
            new PresetSectionEditorViewModel(editorLabels),
            new LoadingEditorViewModel(editorLabels),
            new AnalysisModeEditorViewModel(editorLabels),
            new EditorResultStateTracker(),
            editorLabels);
        var analysis = new LockedFsmAnalysisService();
        var workspace = new ActiveProjectWorkspace(
            editor,
            analysis,
            new UnavailableProjectStoragePort(),
            refPort ?? new UnavailableReferenceDataPort(),
            new CancelDefaultDirtyProjectPrompt(),
            syntheticDevelopmentMode: syntheticDevMode);
        var curveLabels = new CurveLabels(i18n);
        var curves = new CurveWorkspaceViewModel(workspace, curveLabels, analysis);
        return (workspace, i18n, curves);
    }

    [Fact]
    public void CurveBuilder_RefusesMixedLengthKindsAndStaleAndSyntheticOutsideDevMode()
    {
        SectionMesh mesh = TestFixtureBuilder.CreateSimpleTestMesh();
        var dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), [1]);

        // 1. Mixed HalfWavelength + PhysicalMemberLength -> MUST be refused
        var mixedPoints = new List<LengthAnalysisPointResult>
        {
            new(LengthParameterKind.HalfWavelength, 100, EndConditionKind.SimplySupported, [1], [TestFixtureBuilder.CreateMode(dofMap, 1, 2.0)], 1, 1, 0, []),
            new(LengthParameterKind.PhysicalMemberLength, 6000, EndConditionKind.SimplySupported, [1], [TestFixtureBuilder.CreateMode(dofMap, 1, 1.5)], 1, 1, 0, [])
        };
        var mixedResult = new AnalysisResult("MIXED", CaseOriginKind.Derived, AnalysisType.SignatureCurve,
            ExecutionStatus.Completed, ConvergenceStatus.Converged, VerificationStatus.NotRun, VerificationStatus.NotRun,
            TestFixtureBuilder.CreateManifest("h", "m"), null, mixedPoints, []);
        var frozenProv = new ResultProvenanceDescriptor(
            ResultSourceKind.FrozenMatlab, "ds-mix", "m-mix", "abc123", "mm; lambda", isReadOnlyReference: true);
        var mixedDesc = new WorkspaceResultDescriptor(
            "r-mix", frozenProv, 1, ResultStalenessState.Current, ModeClassificationStatus.Unclassified, "Unclassified", analysisResult: mixedResult);

        CurveBuildResult mixBuild = CurveDatasetBuilder.Build(mixedDesc, ResultStalenessState.Current, syntheticDevelopmentEnabled: false);
        Assert.Equal(CurveAvailability.MixedLengthKinds, mixBuild.Availability);
        Assert.False(mixBuild.IsReady);

        // 2. Synthetic outside dev mode -> MUST be blocked
        var synthProv = new ResultProvenanceDescriptor(
            ResultSourceKind.Synthetic, "ds-syn", "m-syn", "def456", "mm; lambda", isReadOnlyReference: false, isSyntheticDevelopmentOnly: true);
        var validResult = TestFixtureBuilder.CreateMinimalAnalysisResult("SYN", "h", mesh);
        var synthDesc = new WorkspaceResultDescriptor(
            "r-syn", synthProv, 1, ResultStalenessState.Current, ModeClassificationStatus.Unclassified, "Unclassified", analysisResult: validResult);

        CurveBuildResult synthBlocked = CurveDatasetBuilder.Build(synthDesc, ResultStalenessState.Current, syntheticDevelopmentEnabled: false);
        Assert.Equal(CurveAvailability.SyntheticBlocked, synthBlocked.Availability);
        Assert.False(synthBlocked.IsReady);

        // 3. Synthetic in explicit dev mode -> Ready with IsSynthetic == true
        CurveBuildResult synthAllowed = CurveDatasetBuilder.Build(synthDesc, ResultStalenessState.Current, syntheticDevelopmentEnabled: true);
        Assert.True(synthAllowed.IsReady);
        Assert.True(synthAllowed.Dataset!.IsSynthetic);

        // 4. Stale workspace or stale descriptor -> MUST refuse plotting
        var currentDesc = new WorkspaceResultDescriptor(
            "r-ok", frozenProv, 1, ResultStalenessState.Current, ModeClassificationStatus.Unclassified, "Unclassified", analysisResult: validResult);
        CurveBuildResult staleBuild = CurveDatasetBuilder.Build(currentDesc, ResultStalenessState.StaleRequiresRecompute, syntheticDevelopmentEnabled: false);
        Assert.Equal(CurveAvailability.Stale, staleBuild.Availability);
        Assert.False(staleBuild.IsReady);
    }

    [Fact]
    public void CurveSelection_UsesOriginalIndicesNeverLambda_AndResolvesExactEigenpairForAlphaM()
    {
        var (workspace, i18n, curves) = CreateStack();
        using var _1 = workspace;
        using var _2 = curves;

        SectionMesh mesh = TestFixtureBuilder.CreateSimpleTestMesh();
        var dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), [1]);

        // Deliberately assign IDENTICAL load factor lambda = 2.50 across:
        // - two different lengths (index 1 and index 3)
        // - two degenerate modes at length index 2 (mode 1 and mode 2 both lambda = 2.50, clusterId = 1 vs 0)
        var pts = new List<LengthAnalysisPointResult>
        {
            new(LengthParameterKind.HalfWavelength, 50, EndConditionKind.SimplySupported, [1],
                [TestFixtureBuilder.CreateMode(dofMap, 1, 4.0, clusterId: 0, eigenvectorSeed: 101)], 2, 1, 1, []),
            new(LengthParameterKind.HalfWavelength, 100, EndConditionKind.SimplySupported, [1],
                [TestFixtureBuilder.CreateMode(dofMap, 1, 2.5, clusterId: 0, eigenvectorSeed: 201),
                 TestFixtureBuilder.CreateMode(dofMap, 2, 3.1, clusterId: 0, eigenvectorSeed: 202)], 2, 2, 0, []),
            new(LengthParameterKind.HalfWavelength, 200, EndConditionKind.SimplySupported, [1],
                [TestFixtureBuilder.CreateMode(dofMap, 1, 2.5, clusterId: 1, eigenvectorSeed: 301),
                 TestFixtureBuilder.CreateMode(dofMap, 2, 2.5, clusterId: 1, eigenvectorSeed: 302)], 2, 2, 0, []),
            new(LengthParameterKind.HalfWavelength, 400, EndConditionKind.SimplySupported, [1],
                [TestFixtureBuilder.CreateMode(dofMap, 1, 2.5, clusterId: 0, eigenvectorSeed: 401),
                 TestFixtureBuilder.CreateMode(dofMap, 2, 5.0, clusterId: 0, eigenvectorSeed: 402)], 2, 2, 0, [])
        };

        var analysisResult = new AnalysisResult("DUP-LAMBDA", CaseOriginKind.Derived, AnalysisType.SignatureCurve,
            ExecutionStatus.Completed, ConvergenceStatus.Converged, VerificationStatus.NotRun, VerificationStatus.NotRun,
            TestFixtureBuilder.CreateManifest("in-h", mesh.ContentHash!), null, pts, []);

        var prov = new ResultProvenanceDescriptor(
            ResultSourceKind.ExternalImport,
            datasetId: "ds-ext-frozen",
            modelId: "model-dup-lambda",
            resultDigestSha256: "0123456789abcdef",
            unitsSummary: "mm; lambda dimensionless",
            isReadOnlyReference: true,
            isVerifiedTrustedManifest: true,
            underlyingFrozenSourceKind: ResultSourceKind.FrozenMatlab,
            importChannel: "LocalDirectoryImport");

        var desc = new WorkspaceResultDescriptor(
            "res-dup", prov, workspace.EditVersion, ResultStalenessState.Current,
            ModeClassificationStatus.Unclassified, "Unclassified.",
            resultSectionMesh: mesh, analysisResult: analysisResult, lengthCount: 4, modeCountPerLength: 2);

        Assert.True(workspace.AttachResultForCurrentProject(desc, asReadOnlyReference: true).IsSuccess);
        Assert.True(curves.IsReady);

        // Verify clusterId == 0 maps to null, clusterId == 1 maps to "1"
        CurveSample s11 = curves.Dataset!.FindSample(1, 1)!;
        CurveSample s22 = curves.Dataset!.FindSample(2, 2)!;
        CurveSample s31 = curves.Dataset!.FindSample(3, 1)!;
        CurveSample s02Missing = curves.Dataset!.FindSample(0, 2)!;
        Assert.Null(s11.ClusterOrBasisId);
        Assert.Equal("1", s22.ClusterOrBasisId);
        Assert.Equal(CurveSampleStatus.Missing, s02Missing.Status);

        // Non-valid Missing sample MUST NOT be selectable
        Assert.False(curves.TrySelect(s02Missing));
        Assert.Null(workspace.ActiveSelection);

        // Select (index=2, mode=2) which has identical lambda=2.5 as (1,1), (2,1), (3,1)
        Assert.True(curves.TrySelect(s22));
        Assert.NotNull(workspace.ActiveSelection);
        Assert.Equal(2, workspace.ActiveSelection!.OriginalLengthIndex);
        Assert.Equal(3, workspace.ActiveSelection.DisplayLengthOrdinal);
        Assert.Equal(2, workspace.ActiveSelection.OriginalModeNumber);
        Assert.Equal("1", workspace.ActiveSelection.ClusterOrBasisId);

        // ALPHA-M compatibility: resolving selected eigenpair returns the EXACT eigenvector (seed 302)
        OperationResult<ResolvedEigenpair> resolved = workspace.TryResolveSelectedEigenpair();
        Assert.True(resolved.IsSuccess);
        Assert.Equal(200.0, resolved.Value!.LengthMm, precision: 9);
        Assert.Equal(2.5, resolved.Value.Mode.LoadFactorLambda, precision: 12);
        Assert.Equal(302.0 + 0.02, resolved.Value.Mode.RawEigenvector.Span[0], precision: 9);

        // Select (index=3, mode=1) -> exact eigenvector (seed 401) and null cluster
        Assert.True(curves.TrySelect(s31));
        Assert.Null(workspace.ActiveSelection!.ClusterOrBasisId);
        OperationResult<ResolvedEigenpair> resolved31 = workspace.TryResolveSelectedEigenpair();
        Assert.True(resolved31.IsSuccess);
        Assert.Equal(400.0, resolved31.Value!.LengthMm, precision: 9);
        Assert.Equal(401.0 + 0.01, resolved31.Value.Mode.RawEigenvector.Span[0], precision: 9);

        // Verify verified external frozen provenance retains both import channel and underlying frozen source
        Assert.Contains(curves.ProvenanceRows, r => r.Value.Contains("LocalDirectoryImport", StringComparison.Ordinal));
        Assert.Contains(curves.ProvenanceRows, r => r.Value.Contains("冻结 MATLAB", StringComparison.Ordinal));
    }

    [Fact]
    public void CurveLanguageSwitch_PreservesZoomPanScalesHiddenModesAndSelection()
    {
        var (workspace, i18n, curves) = CreateStack();
        using var _1 = workspace;
        using var _2 = curves;

        SectionMesh mesh = TestFixtureBuilder.CreateSimpleTestMesh();
        AnalysisResult ar = TestFixtureBuilder.CreateMinimalAnalysisResult("LANG-TEST", "h-lang", mesh);
        var prov = new ResultProvenanceDescriptor(
            ResultSourceKind.FrozenMatlab, "ds-lang", "m-lang", "abcdef012345", "mm; lambda", isReadOnlyReference: true);
        var desc = new WorkspaceResultDescriptor(
            "res-lang", prov, workspace.EditVersion, ResultStalenessState.Current,
            ModeClassificationStatus.Unclassified, "Unclassified.",
            resultSectionMesh: mesh, analysisResult: ar, lengthCount: ar.Points.Count, modeCountPerLength: 2);

        Assert.True(workspace.AttachResultForCurrentProject(desc, asReadOnlyReference: true).IsSuccess);
        Assert.True(curves.IsReady);

        // Mutate zoom, pan, axis scale, hidden mode, minima toggle, and select point (index=2, mode=1)
        curves.LogY = true;
        curves.ShowMinima = true;
        curves.View.Zoom(2.2, anchorFx: 0.4, anchorFyFromTop: 0.6, zoomX: true, zoomY: false);
        curves.View.Pan(0.15, -0.10);
        curves.ToggleSeries(2);
        CurveSample target = curves.Dataset!.FindSample(2, 1)!;
        Assert.True(curves.TrySelect(target));

        double txMin = curves.View.TXMin;
        double txMax = curves.View.TXMax;
        double tyMin = curves.View.TYMin;
        double tyMax = curves.View.TYMax;
        AxisScale xScale = curves.View.XScale;
        AxisScale yScale = curves.View.YScale;

        // Switch zh-CN -> en -> zh-CN
        i18n.SetLanguage(AppLanguage.En);
        Assert.Contains("Buckling curve", curves.Labels.Title, StringComparison.Ordinal);
        Assert.Contains("Selected: length #3 (original index 2), mode 1", curves.SelectionText, StringComparison.Ordinal);
        Assert.Equal(txMin, curves.View.TXMin, precision: 12);
        Assert.Equal(txMax, curves.View.TXMax, precision: 12);
        Assert.Equal(tyMin, curves.View.TYMin, precision: 12);
        Assert.Equal(tyMax, curves.View.TYMax, precision: 12);
        Assert.Equal(xScale, curves.View.XScale);
        Assert.Equal(yScale, curves.View.YScale);
        Assert.Contains(2, curves.HiddenModes);
        Assert.Equal(target, curves.SelectedSample);

        i18n.SetLanguage(AppLanguage.ZhCn);
        Assert.Contains("屈曲曲线", curves.Labels.Title, StringComparison.Ordinal);
        Assert.Contains("已选择：长度序号 3（原始索引 2），模态 1", curves.SelectionText, StringComparison.Ordinal);
        Assert.Equal(txMin, curves.View.TXMin, precision: 12);
        Assert.Equal(target, curves.SelectedSample);
        Assert.Contains(2, curves.HiddenModes);
    }

    [Fact]
    public void CurveEditAndCopyToEditable_InvalidatesStaleResultAndClearsSelection()
    {
        var (workspace, _, curves) = CreateStack();
        using var _1 = workspace;
        using var _2 = curves;

        SectionMesh mesh = TestFixtureBuilder.CreateSimpleTestMesh();
        AnalysisResult ar = TestFixtureBuilder.CreateMinimalAnalysisResult("STALE-TEST", "h-stale", mesh);
        var prov = new ResultProvenanceDescriptor(
            ResultSourceKind.FrozenMatlab, "ds-stale", "m-stale", "fedcba987654", "mm; lambda", isReadOnlyReference: true);
        var desc = new WorkspaceResultDescriptor(
            "res-stale", prov, workspace.EditVersion, ResultStalenessState.Current,
            ModeClassificationStatus.Unclassified, "Unclassified.",
            resultSectionMesh: mesh, analysisResult: ar, lengthCount: ar.Points.Count, modeCountPerLength: 2);

        // Attach to editable project and select a point
        Assert.True(workspace.AttachResultForCurrentProject(desc, asReadOnlyReference: false).IsSuccess);
        Assert.True(curves.TrySelect(curves.Dataset!.FindSample(2, 1)!));
        Assert.True(curves.HasSelection);

        // Editing editor thickness marks result Stale and clears selection
        workspace.Editor.Section.ThicknessText = "4.8";
        Assert.Equal(CurveAvailability.Stale, curves.Availability);
        Assert.False(curves.IsReady);
        Assert.False(curves.CanSelect);
        Assert.False(curves.CanExport);
        Assert.Null(curves.SelectedSample);
        Assert.Null(curves.BuildCsv());
        Assert.Null(curves.BuildJson());

        // Attach as ReadOnlyReference, select a point, then CopyReferenceToEditableProject -> clears result completely
        Assert.True(workspace.AttachResultForCurrentProject(desc, asReadOnlyReference: true).IsSuccess);
        Assert.True(curves.TrySelect(curves.Dataset!.FindSample(1, 1)!));
        Assert.True(workspace.CopyReferenceToEditableProject().IsSuccess);
        Assert.Equal(CurveAvailability.NoResult, curves.Availability);
        Assert.False(curves.IsReady);
        Assert.Null(curves.SelectedSample);
    }

    [Fact]
    public void CurveExporter_PreservesProvenanceUnitsIndicesAndNonClassifiedMinimaUnderNonEnglishCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var (workspace, _, curves) = CreateStack();
            using var _1 = workspace;
            using var _2 = curves;

            SectionMesh mesh = TestFixtureBuilder.CreateSimpleTestMesh();
            AnalysisResult ar = TestFixtureBuilder.CreateMinimalAnalysisResult("EXP-TEST", "h-exp", mesh);
            var prov = new ResultProvenanceDescriptor(
                ResultSourceKind.ExternalImport,
                "ds-export",
                "m-export",
                "112233445566",
                "Length: mm; Load factor: dimensionless",
                isReadOnlyReference: true,
                isVerifiedTrustedManifest: true,
                underlyingFrozenSourceKind: ResultSourceKind.FrozenMatlab,
                importChannel: "VerifiedFolderImport",
                upstreamCommit: ContractMetadata.PinnedUpstreamCommit);
            var desc = new WorkspaceResultDescriptor(
                "res-exp", prov, workspace.EditVersion, ResultStalenessState.Current,
                ModeClassificationStatus.Unclassified, "ST170 Unclassified; not for design code input.",
                resultSectionMesh: mesh, analysisResult: ar, lengthCount: ar.Points.Count, modeCountPerLength: 2);

            Assert.True(workspace.AttachResultForCurrentProject(desc, asReadOnlyReference: true).IsSuccess);

            string csv = curves.BuildCsv()!;
            Assert.Contains("# source_kind=ExternalImport", csv, StringComparison.Ordinal);
            Assert.Contains("verified_trusted_manifest=true", csv, StringComparison.Ordinal);
            Assert.Contains("# underlying_frozen_source=FrozenMatlab import_channel=VerifiedFolderImport", csv, StringComparison.Ordinal);
            Assert.Contains("# length_kind=half_wavelength length_unit=mm load_factor_unit=dimensionless", csv, StringComparison.Ordinal);
            Assert.Contains(",2,1,200,1.8,Valid,", csv, StringComparison.Ordinal); // dot decimal even under de-DE
            Assert.DoesNotContain("\"1,8\"", csv, StringComparison.Ordinal);

            string json = curves.BuildJson()!;
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement provEl = doc.RootElement.GetProperty("provenance");
            Assert.Equal("ExternalImport", provEl.GetProperty("sourceKind").GetString());
            Assert.Equal("FrozenMatlab", provEl.GetProperty("underlyingFrozenSourceKind").GetString());
            Assert.Equal("VerifiedFolderImport", provEl.GetProperty("importChannel").GetString());
            Assert.True(provEl.GetProperty("isVerifiedTrustedManifest").GetBoolean());
            Assert.Equal("half_wavelength", doc.RootElement.GetProperty("lengthKind").GetString());

            // Local minimum at length=200 (lambda=1.8) must explicitly carry non-classification disclaimer
            JsonElement minima = doc.RootElement.GetProperty("localMinima");
            Assert.True(minima.GetArrayLength() >= 1);
            string meaning = minima[0].GetProperty("meaning").GetString()!;
            Assert.Contains("not a buckling-mode classification", meaning, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("distortional", meaning, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("global", meaning, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void PlotHitTester_AndPlotView_SupportBreakpointsStatusStripAndAxisSpecificZoom()
    {
        var prov = new ResultProvenanceDescriptor(
            ResultSourceKind.FrozenMatlab, "ds-bp", "m-bp", "999999", "mm; lambda", isReadOnlyReference: true);
        var identity = new CurveDatasetIdentity(
            ResultSourceKind.FrozenMatlab, "r-bp", "ds-bp", "m-bp", "999999", LengthParameterKind.PhysicalMemberLength);

        var samples = new List<CurveSample>
        {
            new(0, 1, 3000, 2.2, CurveSampleStatus.Valid, null, null),
            new(1, 1, 4000, null, CurveSampleStatus.Failed, null, "solver failed"),
            new(2, 1, 5000, 1.9, CurveSampleStatus.NotConverged, null, "not converged"),
            new(3, 1, 6000, 1.7, CurveSampleStatus.Valid, null, null),
            new(4, 1, 7000, null, CurveSampleStatus.Missing, null, "missing root"),
            new(5, 1, 8000, 2.4, CurveSampleStatus.Valid, null, null)
        };
        var ds = new CurveDataset(identity, 1, prov, "Unclassified.", [new CurveSeries(1, samples)]);

        // Gaps prevent false local minima
        Assert.Empty(CurveLocalMinimumFinder.Find(ds));

        var view = new PlotView();
        var bounds = ds.ValidBounds()!.Value;
        view.Fit(AxisScale.Linear, AxisScale.Linear, bounds.XMin, bounds.XMax, bounds.YMin, bounds.YMax);

        // X-only zoom leaves Y span unchanged; Y-only zoom leaves X span unchanged
        double xSpan0 = view.TXMax - view.TXMin;
        double ySpan0 = view.TYMax - view.TYMin;
        view.Zoom(2.0, 0.5, 0.5, zoomX: true, zoomY: false);
        Assert.Equal(xSpan0 / 2.0, view.TXMax - view.TXMin, precision: 9);
        Assert.Equal(ySpan0, view.TYMax - view.TYMin, precision: 9);

        view.Zoom(2.0, 0.5, 0.5, zoomX: false, zoomY: true);
        Assert.Equal(xSpan0 / 2.0, view.TXMax - view.TXMin, precision: 9);
        Assert.Equal(ySpan0 / 2.0, view.TYMax - view.TYMin, precision: 9);

        // Hit tester hits valid point on plot and failed point on status strip with original indices
        view.Fit(AxisScale.Linear, AxisScale.Linear, bounds.XMin, bounds.XMax, bounds.YMin, bounds.YMax);
        var layout = new PlotLayout(
            new Rect(76, 48, 600, 300),
            new Rect(76, 350, 600, PlotLayout.StripRowHeight),
            view,
            new Dictionary<int, int> { [1] = 0 });

        Point validPt = layout.ToScreen(6000, 1.7);
        PlotHit? validHit = PlotHitTester.Find(layout, ds, new HashSet<int>(), validPt);
        Assert.NotNull(validHit);
        Assert.False(validHit!.InStatusStrip);
        Assert.Equal(3, validHit.Sample.OriginalLengthIndex);

        Point failedPt = new(layout.ScreenX(4000), layout.StripY(1));
        PlotHit? failedHit = PlotHitTester.Find(layout, ds, new HashSet<int>(), failedPt);
        Assert.NotNull(failedHit);
        Assert.True(failedHit!.InStatusStrip);
        Assert.Equal(1, failedHit.Sample.OriginalLengthIndex);
        Assert.Equal(CurveSampleStatus.Failed, failedHit.Sample.Status);
    }

    [Fact]
    public async Task OfficialFrozenFixture_EndToEndViaReferencePort_Loads100x10AndSelectsSpotCheckPoints()
    {
        string fixtureDir = Path.Combine(
            TestFixtureBuilder.LocateRepoRoot(),
            "benchmarks", "fixtures", "official_batchcufsm5");
        Assert.True(Directory.Exists(fixtureDir), $"Missing frozen fixture at '{fixtureDir}'.");

        var (workspace, i18n, curves) = CreateStack(refPort: new TestOfficialFrozenReferencePort());
        using var _1 = workspace;
        using var _2 = curves;

        ProjectTransitionResult import = await workspace.ImportReferenceAsync(fixtureDir);
        Assert.True(import.IsSuccess);
        Assert.True(workspace.IsReadOnlyReference);
        Assert.True(curves.IsReady);
        Assert.Equal(10, curves.Dataset!.Series.Count);
        Assert.All(curves.Dataset.Series, s => Assert.Equal(100, s.Samples.Count));
        Assert.Equal(LengthParameterKind.HalfWavelength, curves.Dataset.LengthKind);
        Assert.False(curves.IsSyntheticBannerVisible);
        Assert.True(curves.IsSolverLockedBannerVisible);

        // Spot-check ADR-0008 key indices: first (0), len_020 (19), len_048 (47), len_084 (83), last (99)
        foreach (int idx in new[] { 0, 19, 47, 83, 99 })
        {
            CurveSample sample = curves.Dataset.FindSample(idx, 1)!;
            Assert.True(sample.IsValid);
            Assert.Null(sample.ClusterOrBasisId); // official_batchcufsm5 has no cluster info -> null
            Assert.True(curves.TrySelect(sample));

            OperationResult<ResolvedEigenpair> eigenpair = workspace.TryResolveSelectedEigenpair();
            Assert.True(eigenpair.IsSuccess);
            Assert.Equal(idx, eigenpair.Value!.Key.OriginalLengthIndex);
            Assert.Equal(1, eigenpair.Value.Key.OriginalModeNumber);
            Assert.Equal(sample.LengthMm, eigenpair.Value.LengthMm, precision: 9);
            Assert.Equal(sample.LoadFactor!.Value, eigenpair.Value.Mode.LoadFactorLambda, precision: 12);
            Assert.Equal(76, eigenpair.Value.Mode.RawEigenvector.Length);
        }

        // Loading official frozen reference MUST NEVER unlock solver execution!
        Assert.False(workspace.Editor.IsSolverExecutionUnlocked);
        Assert.False(workspace.AnalysisService.GetCapabilityReport().IsRunnable);
        Assert.False(workspace.AnalysisService.EvaluateAdmission(AnalysisInvocationOrigin.MenuCommand, null, workspace.CurrentSnapshot).IsAllowed);

        // Switch language to English and back: still 100x10 and exact selection (idx 99, mode 1)
        i18n.SetLanguage(AppLanguage.En);
        Assert.Equal(99, curves.SelectedSample!.OriginalLengthIndex);
        Assert.Equal(1, curves.SelectedSample.OriginalModeNumber);
    }
}
