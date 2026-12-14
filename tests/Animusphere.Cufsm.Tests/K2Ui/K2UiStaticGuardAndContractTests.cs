using System.Text.RegularExpressions;
using System.Xml.Linq;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Reconstruction;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Ui;

/// <summary>
/// Headless-safe static architectural guards, production-lock checks, bilingual catalog parity,
/// compiled XAML verification, and core K2-R1 baseline geometry/stress/reconstruction tests
/// backing the K2-UI integration across Editor, Curves, and 3D Modes.
/// Keeps <c>Animusphere.Cufsm.Tests</c> strictly independent of Avalonia and <c>Animusphere.Desktop</c>.
/// </summary>
public sealed class K2UiStaticGuardAndContractTests
{
    [Fact]
    public void K2UiSources_PreserveProductionLockAndContainNoTestDoubles()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        string editorRoot = Path.Combine(desktopRoot, "Editor");
        string curvesRoot = Path.Combine(desktopRoot, "Curves");
        string modesRoot = Path.Combine(desktopRoot, "Modes");

        // 1. Production lock files remain intact
        string boundarySource = File.ReadAllText(Path.Combine(desktopRoot, "Workspace", "FsmAnalysisServiceBoundary.cs"));
        Assert.Contains("public const bool IsRunnableBackendPresent = false;", boundarySource, StringComparison.Ordinal);
        Assert.Contains("public const bool CanUnlockViaSettings = false;", boundarySource, StringComparison.Ordinal);

        string desktopVmSource = File.ReadAllText(Path.Combine(editorRoot, "DesktopEditorViewModel.cs"));
        Assert.Contains("public bool IsSolverExecutionUnlocked => false;", desktopVmSource, StringComparison.Ordinal);
        Assert.Contains("EditorDiagnosticCodes.SolverEntryLocked", desktopVmSource, StringComparison.Ordinal);

        // 2. K2 coordinator strictly targets IInternalFsmAnalysisService and Workspace concurrency contracts
        string k2VmPath = Path.Combine(editorRoot, "K2InternalAnalysisViewModel.cs");
        Assert.True(File.Exists(k2VmPath), "Missing K2InternalAnalysisViewModel.cs.");
        string k2VmSource = File.ReadAllText(k2VmPath);
        Assert.Contains("IInternalFsmAnalysisService", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("WorkspaceAsyncToken", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("TryPublishInternalResult", k2VmSource, StringComparison.Ordinal);
        Assert.DoesNotContain("AttachResultForCurrentProject", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("ResultSourceKind.Autonomous", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("\"K2.NotSupported\"", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("\"K2.Blocked\"", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("ExecutionStatus.Cancelled", k2VmSource, StringComparison.Ordinal);

        // 3. DI resolves IInternalFsmAnalysisService optionally (never registering a fake/stub in production)
        string editorDiSource = File.ReadAllText(Path.Combine(editorRoot, "EditorServiceCollectionExtensions.cs"));
        Assert.Contains("GetService<IInternalFsmAnalysisService>()", editorDiSource, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSingleton<IInternalFsmAnalysisService", editorDiSource, StringComparison.Ordinal);
        Assert.DoesNotContain("TryAddSingleton<IInternalFsmAnalysisService", editorDiSource, StringComparison.Ordinal);

        // 4. Zero test doubles anywhere in production desktop UI modules
        string[] forbiddenTestDoubleTokens =
        [
            "FakeInternalFsmAnalysisService",
            "MockInternalFsmAnalysisService",
            "StubInternalFsmAnalysisService",
            "TestInternalFsmAnalysisService",
            "FakeInternalFsmLoadingPreviewService",
            "MockInternalFsmLoadingPreviewService",
            "StubInternalFsmLoadingPreviewService",
            "TestInternalFsmLoadingPreviewService"
        ];
        var internalServiceImplRegex = new Regex(@"\b(class|struct|record)\s+\w+[^{]*:\s*[^{]*\b(IInternalFsmAnalysisService|IInternalFsmLoadingPreviewService)\b", RegexOptions.Compiled);

        foreach (string dir in new[] { editorRoot, curvesRoot, modesRoot })
        {
            foreach (string csFile in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(csFile);
                foreach (string forbidden in forbiddenTestDoubleTokens)
                {
                    Assert.DoesNotContain(forbidden, source, StringComparison.Ordinal);
                }

                Assert.False(
                    internalServiceImplRegex.IsMatch(source),
                    $"Production UI file '{csFile}' must not implement IInternalFsmAnalysisService.");
            }
        }

        // 5. Same-run binding guards exist in 3D scene adapter
        string adapterSource = File.ReadAllText(Path.Combine(modesRoot, "Scene", "ResolvedEigenpairSceneAdapter.cs"));
        Assert.Contains("BoundMeshHash", adapterSource, StringComparison.Ordinal);
        Assert.Contains("activeAnalysis.Points[expectedKey.OriginalLengthIndex]", adapterSource, StringComparison.Ordinal);
        Assert.Contains("runMode.RawEigenvector.Span.SequenceEqual", adapterSource, StringComparison.Ordinal);
    }

    [Fact]
    public void EditorCurvesModesXaml_CompileCleanlyWithDataTypesAndK2Elements()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

        (string RelativePath, string ExpectedRootDataType, string[] RequiredTokens)[] views =
        [
            (
                Path.Combine("Editor", "Views", "EditorWorkspaceView.axaml"),
                "editor:DesktopEditorViewModel",
                ["K2ProgressBar", "K2TabRunStatus", "K2RunStateBadge", "K2ProgressSummaryText"]
            ),
            (
                Path.Combine("Shell", "Views", "ShellWorkspaceView.axaml"),
                "shell:ShellViewModel",
                ["K2RunInternalBtn", "K2CancelInternalBtn", "K2LoadBaseline100Btn", "K2LoadBaseline125Btn", "K2OpenCurvesBtn", "K2OpenMode3DBtn", "ControlledBatchEntry"]
            ),
            (
                Path.Combine("Curves", "Views", "CurvesWorkspaceView.axaml"),
                "curves:CurveWorkspaceViewModel",
                ["IsAutonomousBannerVisible", "IsInternalRunBannerVisible", "CurvesOpenMode3DBtn", "SelectedLengthModes", "GoverningLengthPoints"]
            ),
            (
                Path.Combine("Modes", "Views", "Mode3DWorkspaceView.axaml"),
                "modes:Mode3DViewModel",
                ["CriticalLoadLineText", "RunBindingLineText", "ProvenanceBadgeText", "ClearedTitleText"]
            )
        ];

        foreach ((string rel, string expectedRoot, string[] tokens) in views)
        {
            string fullPath = Path.Combine(desktopRoot, rel);
            Assert.True(File.Exists(fullPath), $"Missing XAML view '{rel}'.");
            string text = File.ReadAllText(fullPath);
            XDocument doc = XDocument.Load(fullPath);

            Assert.Equal(expectedRoot, (string?)doc.Root?.Attribute(xNs + "DataType"));

            foreach (XElement template in doc.Descendants().Where(e => e.Name.LocalName == "DataTemplate"))
            {
                Assert.False(
                    string.IsNullOrWhiteSpace((string?)template.Attribute(xNs + "DataType")),
                    $"Every DataTemplate in '{rel}' must specify x:DataType for compiled bindings.");
            }

            foreach (string token in tokens)
            {
                Assert.Contains(token, text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void EditorCurvesModesCatalogs_HaveExactBilingualParityWithNoDuplicates()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");

        VerifyFlatCatalogParity(
            Path.Combine(desktopRoot, "Editor", "EditorCatalog.cs"),
            "EditorKeys");

        VerifyFlatCatalogParity(
            Path.Combine(desktopRoot, "Curves", "CurveCatalog.cs"),
            "CurveKeys");

        // Verify ModesKeys.Label new entries are registered in ModesCatalog.cs
        string modesKeysSource = File.ReadAllText(Path.Combine(desktopRoot, "Modes", "Localization", "ModesKeys.cs"));
        string modesCatalogSource = File.ReadAllText(Path.Combine(desktopRoot, "Modes", "Localization", "ModesCatalog.cs"));
        string[] requiredModesKeys =
        [
            "CriticalLoadFormat",
            "CriticalLoadsSignedFormat",
            "LoadPathFixedFormat",
            "LoadPathProportionalFormat",
            "StressFixedFormat",
            "StressFixedNone",
            "StressVariableFormat",
            "StressTotalCriticalFormat",
            "RunBindingFormat"
        ];
        foreach (string key in requiredModesKeys)
        {
            Assert.Contains(key, modesKeysSource, StringComparison.Ordinal);
            Assert.Contains($"ModesKeys.Label.{key}", modesCatalogSource, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void K2R1BaselineGeometry_LippedChannelSharpCorner100And125ProduceDistinctHashesAndUnitStressLoading()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel-k2");
        double[] defaultHalfWavelengths = [60, 100, 300, 600, 1200, 3000, 6000];

        SectionMesh mesh100 = BuildK2R1LippedChannelMesh(1.00, steel.Id);
        SectionMesh mesh125 = BuildK2R1LippedChannelMesh(1.25, steel.Id);

        Assert.Equal(SectionTopologyKind.Open, mesh100.TopologyKind);
        Assert.Equal(SectionTopologyKind.Open, mesh125.TopologyKind);
        Assert.Equal(16, mesh100.Nodes.Count); // 5 straight segments * 3 subdivisions + 1 = 16 nodes
        Assert.Equal(15, mesh100.Strips.Count);
        Assert.NotEqual(mesh100.ContentHash, mesh125.ContentHash);

        // Verify exact midline rule H-t, B-t, D-t/2 for t=1.00 mm (120 x 80 x 15 mm midline)
        double minX = mesh100.Nodes.Min(n => n.XMm);
        double maxX = mesh100.Nodes.Max(n => n.XMm);
        double minZ = mesh100.Nodes.Min(n => n.ZMm);
        double maxZ = mesh100.Nodes.Max(n => n.ZMm);
        Assert.InRange(Math.Abs((maxZ - minZ) - 120.0), 0.0, 1e-9);
        Assert.InRange(Math.Abs((maxX - minX) - 80.0), 0.0, 1e-9);

        // Verify area-scaled Nref = A * 1 MPa yields exact uniform 1.0 MPa nodal reference stress
        OperationResult<SectionPropertiesResult> props100 = SectionPropertiesCalculator.ComputeProperties(mesh100);
        OperationResult<SectionPropertiesResult> props125 = SectionPropertiesCalculator.ComputeProperties(mesh125);
        Assert.True(props100.IsSuccess && props125.IsSuccess);
        Assert.True(props125.Value!.AreaMm2 > props100.Value!.AreaMm2);

        LoadingDefinition load100 = LoadingDefinition.FromCentroidalResultants(
            "k2-load-100",
            CentroidalLoadingInput.FromGeometricAxes(props100.Value.AreaMm2, 0.0, 0.0),
            "K2-R1 test");
        OperationResult<ReferenceStressResult> stress100 = ReferenceStressBuilder.BuildReferenceStress(mesh100, load100, props100.Value);
        Assert.True(stress100.IsSuccess);
        foreach (NodalStressEntry entry in stress100.Value!.NodalStresses)
        {
            Assert.InRange(Math.Abs(entry.LongitudinalStressMpa - 1.0), 0.0, 1e-9);
        }

        // Verify SignatureSweep freezes cleanly and ModeShapeSampler preserves raw eigenvector immutability
        AnalysisInput input100 = AnalysisInput.CreateSignatureSweep(
            "K2-R1-T100",
            CaseOriginKind.Derived,
            steel,
            mesh100,
            load100,
            new SignatureSweepSpecification(defaultHalfWavelengths));

        DofMap dofMap = DofMap.Create(mesh100.Nodes.Select(n => n.Id).ToArray(), [1]);
        double[] rawVec = new double[dofMap.TotalDofCount];
        for (int i = 0; i < rawVec.Length; i++)
        {
            rawVec[i] = Math.Sin((i + 1) * 0.37);
        }

        double[] rawCopy = rawVec.ToArray();
        var mode = new BucklingMode(
            modeIndex: 1,
            loadFactorLambda: 145.25,
            criticalAxialForceN: 145.25 * props100.Value.AreaMm2,
            criticalMomentXMxNmm: 0.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: rawVec,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: 1.0,
            normalizedResidual: 1.2e-11,
            clusterId: 1,
            classification: ModeClassificationResult.CreateUnclassified("K2-R1 internal verification"));

        SampledModeMesh sampled = ModeShapeSampler.SampleMode(new ModeSamplingRequest(
            caseId: input100.CaseId,
            mesh: mesh100,
            mode: mode,
            lengthKind: LengthParameterKind.HalfWavelength,
            lengthMm: 300.0,
            endCondition: EndConditionKind.SimplySupported));

        Assert.True(sampled.IsValid);
        Assert.Equal(300.0, sampled.LengthMm);
        Assert.Equal(LengthParameterKind.HalfWavelength, sampled.LengthKind);
        Assert.True(mode.RawEigenvector.Span.SequenceEqual(rawCopy));
    }

    [Fact]
    public void K2R2UiSources_ReuseExistingDraftFieldsShowScopeAndGuardUnappliedSweepSettings()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        string editorRoot = Path.Combine(desktopRoot, "Editor");

        // 1. Existing EditorDraftSnapshot fields cover start, end, point count, list, and unit
        string draftSource = File.ReadAllText(Path.Combine(desktopRoot, "Workspace", "EditorDraftSnapshot.cs"));
        Assert.Contains("LengthDisplayUnit HalfWavelengthUnit", draftSource, StringComparison.Ordinal);
        Assert.Contains("string HalfWavelengthsText", draftSource, StringComparison.Ordinal);
        Assert.Contains("string LogSweepMinText", draftSource, StringComparison.Ordinal);
        Assert.Contains("string LogSweepMaxText", draftSource, StringComparison.Ordinal);
        Assert.Contains("string LogSweepPointCountText", draftSource, StringComparison.Ordinal);

        // 2. AnalysisModeEditorViewModel guards unapplied sweep generator edits and explains half-wavelength meaning
        string analysisModeSource = File.ReadAllText(Path.Combine(editorRoot, "AnalysisModeEditorViewModel.cs"));
        Assert.Contains("HasUnappliedLogSweepSettings", analysisModeSource, StringComparison.Ordinal);
        Assert.Contains("DoesLogSweepMatchActiveList", analysisModeSource, StringComparison.Ordinal);
        Assert.Contains("UnappliedLogSweepNotice", analysisModeSource, StringComparison.Ordinal);
        Assert.Contains("ApplyExplicitHalfWavelengthListMm", analysisModeSource, StringComparison.Ordinal);
        Assert.Contains("HalfWavelengthMeaningNotice", analysisModeSource, StringComparison.Ordinal);

        // 3. K2 coordinator exposes R2 scope telemetry, preserves R1 examples, and validates length-index alignment
        string k2VmSource = File.ReadAllText(Path.Combine(editorRoot, "K2InternalAnalysisViewModel.cs"));
        Assert.Contains("ApplyK2R1BaselinePreset", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("HasUnappliedLogSweepSettings", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("R2LiveSectionParametersSummary", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("NeedsUnitStressSync", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("ApplyLogSweepCommand", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("submittedInput.SignatureSweep", k2VmSource, StringComparison.Ordinal);

        // 4. XAML binds R2 scope card, half-wavelength meaning, labeled sweep fields, and unapplied warning banners
        string editorXaml = File.ReadAllText(Path.Combine(editorRoot, "Views", "EditorWorkspaceView.axaml"));
        string[] requiredR2Tokens =
        [
            "K2R2ScopeCompactHintText",
            "K2R2ScopeCard",
            "K2HalfWavelengthMeaningText",
            "K2HalfWavelengthUnitCombo",
            "K2HalfWavelengthsBox",
            "K2LogSweepMinBox",
            "K2LogSweepMaxBox",
            "K2LogSweepCountBox",
            "K2GenerateLogSweepBtn",
            "K2UnappliedSweepBanner",
            "K2BarUnappliedSweepBanner",
            "K2BarApplyLogSweepBtn"
        ];
        foreach (string token in requiredR2Tokens)
        {
            Assert.Contains(token, editorXaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void K2R2ParametricLippedChannel_BoundsMidlineSubdivisionsAndSixteenPointSweepContracts()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel-k2-r2");

        // R2 lower and upper reference envelope geometries with n = 3, 4, 6
        (double H, double B, double D, double T, int N)[] cases =
        [
            (100.0, 60.0, 12.0, 0.80, 3),
            (100.0, 60.0, 12.0, 0.80, 4),
            (180.0, 95.0, 25.0, 2.00, 6)
        ];

        var hashes = new HashSet<string>(StringComparer.Ordinal);
        SectionMesh? maxMesh = null;
        SectionPropertiesResult? maxProps = null;

        foreach ((double h, double b, double d, double t, int n) in cases)
        {
            SectionDefinition def = SectionDefinition.FromPreset(
                $"k2-r2-{h:F0}x{b:F0}x{d:F0}-t{t:F2}-n{n}",
                $"K2-R2 {h:F0}x{b:F0}x{d:F0} t={t:F2} n={n}",
                new LippedChannelSectionParameters(
                    outerDepthMm: h,
                    outerFlangeWidthMm: b,
                    outerLipLengthMm: d,
                    thicknessMm: t,
                    materialId: steel.Id,
                    outerCornerRadiusMm: 0.0,
                    straightSubdivisions: n,
                    cornerSubdivisions: 0));

            OperationResult<SectionMesh> meshRes = SectionMeshBuilder.BuildMesh(def);
            Assert.True(meshRes.IsSuccess && meshRes.Value is not null);
            SectionMesh mesh = meshRes.Value!;

            Assert.Equal(SectionTopologyKind.Open, mesh.TopologyKind);
            Assert.Equal(5 * n, mesh.Strips.Count);
            Assert.Equal((5 * n) + 1, mesh.Nodes.Count);
            Assert.True(mesh.Nodes.Count * 4 <= 124);
            Assert.All(mesh.Nodes, node => Assert.Equal(NodeDofFlags.AllFree, node.DofFlags));
            Assert.True(hashes.Add(mesh.ContentHash!));

            // Verify K1/K2-R2 midline rule: Hm = H - t, Bm = B - t, Dm = D - t/2
            double actualHm = mesh.Nodes.Max(nd => nd.ZMm) - mesh.Nodes.Min(nd => nd.ZMm);
            double actualBm = mesh.Nodes.Max(nd => nd.XMm) - mesh.Nodes.Min(nd => nd.XMm);
            Assert.InRange(Math.Abs(actualHm - (h - t)), 0.0, 1e-9);
            Assert.InRange(Math.Abs(actualBm - (b - t)), 0.0, 1e-9);

            OperationResult<SectionPropertiesResult> propsRes = SectionPropertiesCalculator.ComputeProperties(mesh);
            Assert.True(propsRes.IsSuccess && propsRes.Value is not null);

            LoadingDefinition load = LoadingDefinition.FromCentroidalResultants(
                $"k2-r2-load-{n}",
                CentroidalLoadingInput.FromGeometricAxes(propsRes.Value!.AreaMm2, 0.0, 0.0),
                "K2-R2 uniform 1 MPa test");
            OperationResult<ReferenceStressResult> stressRes = ReferenceStressBuilder.BuildReferenceStress(mesh, load, propsRes.Value);
            Assert.True(stressRes.IsSuccess && stressRes.Value is not null);
            foreach (NodalStressEntry entry in stressRes.Value!.NodalStresses)
            {
                Assert.InRange(Math.Abs(entry.LongitudinalStressMpa - 1.0), 0.0, 1e-9);
            }

            if (n == 6)
            {
                maxMesh = mesh;
                maxProps = propsRes.Value;
            }
        }

        // Verify 16-point log sweep [40, 6000] mm with max R2 mesh (31 nodes, 124 DOFs) and ModeShapeSampler immutability
        Assert.NotNull(maxMesh);
        Assert.NotNull(maxProps);

        double[] sweep16 = new double[16];
        double logMin = Math.Log10(40.0);
        double logMax = Math.Log10(6000.0);
        for (int i = 0; i < 16; i++)
        {
            sweep16[i] = i == 0 ? 40.0 : i == 15 ? 6000.0 : Math.Pow(10.0, logMin + ((logMax - logMin) * i / 15.0));
            if (i > 0)
            {
                Assert.True(sweep16[i] > sweep16[i - 1]);
            }
        }

        LoadingDefinition maxLoad = LoadingDefinition.FromCentroidalResultants(
            "k2-r2-max-load",
            CentroidalLoadingInput.FromGeometricAxes(maxProps!.AreaMm2, 0.0, 0.0),
            "K2-R2 max mesh test");
        AnalysisInput maxInput = AnalysisInput.CreateSignatureSweep(
            "K2-R2-180x95x25-T200-N6",
            CaseOriginKind.Derived,
            steel,
            maxMesh!,
            maxLoad,
            new SignatureSweepSpecification(sweep16));
        Assert.Equal(16, maxInput.SignatureSweep!.HalfWavelengthsMm.Count);

        DofMap dofMap = DofMap.Create(maxMesh!.Nodes.Select(nd => nd.Id).ToArray(), [1]);
        Assert.Equal(124, dofMap.TotalDofCount);
        double[] rawVec = Enumerable.Range(0, dofMap.TotalDofCount).Select(i => Math.Cos((i + 1) * 0.23)).ToArray();
        double[] rawCopy = rawVec.ToArray();

        var mode = new BucklingMode(
            modeIndex: 1,
            loadFactorLambda: 218.5,
            criticalAxialForceN: 218.5 * maxProps.AreaMm2,
            criticalMomentXMxNmm: 0.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: rawVec,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: 1.0,
            normalizedResidual: 3.4e-11,
            clusterId: 1,
            classification: ModeClassificationResult.CreateUnclassified("K2-R2 internal verification"));

        SampledModeMesh sampled = ModeShapeSampler.SampleMode(new ModeSamplingRequest(
            caseId: maxInput.CaseId,
            mesh: maxMesh,
            mode: mode,
            lengthKind: LengthParameterKind.HalfWavelength,
            lengthMm: 950.0,
            endCondition: EndConditionKind.SimplySupported));
        Assert.True(sampled.IsValid);
        Assert.Equal(950.0, sampled.LengthMm);
        Assert.Equal(LengthParameterKind.HalfWavelength, sampled.LengthKind);
        Assert.True(mode.RawEigenvector.Span.SequenceEqual(rawCopy));
    }

    [Fact]
    public void K2R3UiSources_ImplementFourLoadCasesCombinedPathsPreviewAndCertifiedLinkageGuards()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        string editorRoot = Path.Combine(desktopRoot, "Editor");
        string curvesRoot = Path.Combine(desktopRoot, "Curves");
        string modesRoot = Path.Combine(desktopRoot, "Modes");

        // 1. LoadingEditorViewModel wires IInternalFsmLoadingPreviewService, 4 load cases, fixed default + proportional, and draft capture/restore
        string loadingSource = File.ReadAllText(Path.Combine(editorRoot, "LoadingEditorViewModel.cs"));
        Assert.Contains("IInternalFsmLoadingPreviewService", loadingSource, StringComparison.Ordinal);
        Assert.Contains("FsmLoadCase.PureCompression", loadingSource, StringComparison.Ordinal);
        Assert.Contains("FsmLoadCase.PureBending", loadingSource, StringComparison.Ordinal);
        Assert.Contains("FsmLoadCase.CompressionBending", loadingSource, StringComparison.Ordinal);
        Assert.Contains("FsmLoadCase.TensionBending", loadingSource, StringComparison.Ordinal);
        Assert.Contains("FsmLoadingPath.FixedAxialForce", loadingSource, StringComparison.Ordinal);
        Assert.Contains("FsmLoadingPath.Proportional", loadingSource, StringComparison.Ordinal);
        Assert.Contains("CoordinateAxis.SectionHorizontalX", loadingSource, StringComparison.Ordinal);
        Assert.Contains("CoordinateAxis.SectionVerticalZ", loadingSource, StringComparison.Ordinal);
        Assert.Contains("PrepareLoading", loadingSource, StringComparison.Ordinal);
        Assert.Contains("ApplyAverageAxialStressHelper", loadingSource, StringComparison.Ordinal);
        Assert.Contains("CaptureK2LoadingDraft", loadingSource, StringComparison.Ordinal);
        Assert.Contains("RestoreK2LoadingDraft", loadingSource, StringComparison.Ordinal);

        // 2. DesktopEditorViewModel passes FixedAxialForceN to both EditorInputFingerprint.Compute and AnalysisInput.CreateSignatureSweep
        string desktopVmSource = File.ReadAllText(Path.Combine(editorRoot, "DesktopEditorViewModel.cs"));
        Assert.Contains("fixedAxialForceN: fixedAxialForceN", desktopVmSource, StringComparison.Ordinal);
        Assert.Contains("CaptureK2LoadingDraft", desktopVmSource, StringComparison.Ordinal);
        Assert.Contains("RestoreK2LoadingDraft", desktopVmSource, StringComparison.Ordinal);

        // 3. DI resolves IInternalFsmLoadingPreviewService optionally without registering any production stub
        string diSource = File.ReadAllText(Path.Combine(editorRoot, "EditorServiceCollectionExtensions.cs"));
        Assert.Contains("GetService<IInternalFsmLoadingPreviewService>()", diSource, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSingleton<IInternalFsmLoadingPreviewService", diSource, StringComparison.Ordinal);
        Assert.DoesNotContain("TryAddSingleton<IInternalFsmLoadingPreviewService", diSource, StringComparison.Ordinal);

        // 4. Curves and 3D Modes enforce FsmBucklingPointStatus certification, |Mcr| plotting, and total stress composition
        string builderSource = File.ReadAllText(Path.Combine(curvesRoot, "Model", "CurveDatasetBuilder.cs"));
        Assert.Contains("FsmBucklingPointStatus.CertifiedModes", builderSource, StringComparison.Ordinal);
        Assert.Contains("CurveVerticalAxisKind.CriticalMomentMagnitudeKnm", builderSource, StringComparison.Ordinal);

        string curveVmSource = File.ReadAllText(Path.Combine(curvesRoot, "CurveWorkspaceViewModel.cs"));
        Assert.Contains("PlotCriticalMomentAxis", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("PointStatusItems", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("SelectedTotalCriticalStressText", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("ComputeCriticalTotalStress", curveVmSource, StringComparison.Ordinal);

        string adapterSource = File.ReadAllText(Path.Combine(modesRoot, "Scene", "ResolvedEigenpairSceneAdapter.cs"));
        Assert.Contains("IsPointCertified(runPoint)", adapterSource, StringComparison.Ordinal);

        string modeVmSource = File.ReadAllText(Path.Combine(modesRoot, "Mode3DViewModel.cs"));
        Assert.Contains("CriticalTotalStressLineText", modeVmSource, StringComparison.Ordinal);
        Assert.Contains("FixedStressLineText", modeVmSource, StringComparison.Ordinal);
        Assert.Contains("VariableStressLineText", modeVmSource, StringComparison.Ordinal);

        // 5. XAML views bind K2-R3 load case, path, sign hint, stress preview, |Mcr| axis, and point diagnostics elements
        string editorXaml = File.ReadAllText(Path.Combine(editorRoot, "Views", "EditorWorkspaceView.axaml"));
        string[] requiredEditorTokens =
        [
            "K2R3StructuredModeBtn",
            "K2R3LegacyModeBtn",
            "K2R3CasePureCompBtn",
            "K2R3CasePureBendBtn",
            "K2R3CaseCompBendBtn",
            "K2R3CaseTensBendBtn",
            "K2R3LoadingPathPanel",
            "K2R3PathFixedBtn",
            "K2R3PathProportionalBtn",
            "K2R3AxisXBtn",
            "K2R3AxisZBtn",
            "K2R3DirPosBtn",
            "K2R3DirNegBtn",
            "K2R3AxialSignHintText",
            "K2R3BendingSignHintText",
            "K2R3AxialForceBox",
            "K2R3AvgStressHelperBox",
            "K2R3ApplyAvgStressBtn",
            "K2R3RefMomentMagBox",
            "K2R3StressPreviewCard"
        ];
        foreach (string token in requiredEditorTokens)
        {
            Assert.Contains(token, editorXaml, StringComparison.Ordinal);
        }

        string curvesXaml = File.ReadAllText(Path.Combine(curvesRoot, "Views", "CurvesWorkspaceView.axaml"));
        Assert.Contains("CurvesPlotMomentCheck", curvesXaml, StringComparison.Ordinal);
        Assert.Contains("CurvesPointDiagnosticsPanel", curvesXaml, StringComparison.Ordinal);
        Assert.Contains("SelectedTotalCriticalStressText", curvesXaml, StringComparison.Ordinal);

        string modesXaml = File.ReadAllText(Path.Combine(modesRoot, "Views", "Mode3DWorkspaceView.axaml"));
        Assert.Contains("CriticalTotalStressLineText", modesXaml, StringComparison.Ordinal);
        Assert.Contains("FixedStressLineText", modesXaml, StringComparison.Ordinal);
        Assert.Contains("VariableStressLineText", modesXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void K2R3Contracts_DistinctFixedZeroPreloadAndCombinedStressComposition()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel-k2-r3");
        SectionMesh mesh = BuildK2R1LippedChannelMesh(1.00, steel.Id);
        OperationResult<SectionPropertiesResult> propsRes = SectionPropertiesCalculator.ComputeProperties(mesh);
        Assert.True(propsRes.IsSuccess && propsRes.Value is not null);
        SectionPropertiesResult props = propsRes.Value!;

        // 1. Verify bending reference stress Mx (+Mx compresses +z on symmetric lipped channel) and Mz (+Mz tensions +x)
        LoadingDefinition mxPosLoad = LoadingDefinition.FromCentroidalResultants(
            "k2-r3-mx-pos",
            CentroidalLoadingInput.FromGeometricAxes(0.0, 1_000_000.0, 0.0),
            "K2-R3 +Mx check");
        OperationResult<ReferenceStressResult> mxPosStress = ReferenceStressBuilder.BuildReferenceStress(mesh, mxPosLoad, props);
        Assert.True(mxPosStress.IsSuccess && mxPosStress.Value is not null);
        double maxZ = mesh.Nodes.Max(n => n.ZMm);
        double minZ = mesh.Nodes.Min(n => n.ZMm);
        int topNodeId = mesh.Nodes.First(n => Math.Abs(n.ZMm - maxZ) < 1e-9).Id;
        int bottomNodeId = mesh.Nodes.First(n => Math.Abs(n.ZMm - minZ) < 1e-9).Id;
        double sigmaTopMx = mxPosStress.Value!.NodalStresses.First(e => e.NodeId == topNodeId).LongitudinalStressMpa;
        double sigmaBotMx = mxPosStress.Value.NodalStresses.First(e => e.NodeId == bottomNodeId).LongitudinalStressMpa;
        Assert.True(sigmaTopMx > 0.0, "+Mx must compress +z side on symmetric section.");
        Assert.True(sigmaBotMx < 0.0, "+Mx must tension -z side on symmetric section.");

        LoadingDefinition mzPosLoad = LoadingDefinition.FromCentroidalResultants(
            "k2-r3-mz-pos",
            CentroidalLoadingInput.FromGeometricAxes(0.0, 0.0, 1_000_000.0),
            "K2-R3 +Mz check");
        OperationResult<ReferenceStressResult> mzPosStress = ReferenceStressBuilder.BuildReferenceStress(mesh, mzPosLoad, props);
        Assert.True(mzPosStress.IsSuccess && mzPosStress.Value is not null);
        double maxX = mesh.Nodes.Max(n => n.XMm);
        int rightNodeId = mesh.Nodes.First(n => Math.Abs(n.XMm - maxX) < 1e-9).Id;
        double sigmaRightMz = mzPosStress.Value!.NodalStresses.First(e => e.NodeId == rightNodeId).LongitudinalStressMpa;
        Assert.True(sigmaRightMz < 0.0, "+Mz must tension +x side on symmetric section.");

        // 2. Verify AnalysisInput distinguishes FixedAxialForceN = null (proportional) vs 0.0 (fixed zero preload)
        var sweep = new SignatureSweepSpecification([100.0, 600.0, 3000.0]);
        AnalysisInput propInput = AnalysisInput.CreateSignatureSweep("R3-PROP", CaseOriginKind.Derived, steel, mesh, mxPosLoad, sweep, fixedAxialForceN: null);
        AnalysisInput fixedZeroInput = AnalysisInput.CreateSignatureSweep("R3-FIX0", CaseOriginKind.Derived, steel, mesh, mxPosLoad, sweep, fixedAxialForceN: 0.0);
        Assert.Null(propInput.FixedAxialForceN);
        Assert.Equal(0.0, fixedZeroInput.FixedAxialForceN);

        // 3. Verify all 6 FsmBucklingPointStatus values are defined
        Assert.Equal(6, Enum.GetValues<FsmBucklingPointStatus>().Length);
        Assert.Equal(4, Enum.GetValues<FsmLoadCase>().Length);
        Assert.Equal(2, Enum.GetValues<FsmLoadingPath>().Length);
    }

    private static SectionMesh BuildK2R1LippedChannelMesh(double thicknessMm, string materialId)
    {
        SectionDefinition def = SectionDefinition.FromPreset(
            $"k2-r1-t{thicknessMm:F2}",
            $"K2-R1 LippedChannel t={thicknessMm:F2}",
            new LippedChannelSectionParameters(
                121.0,
                81.0,
                15.5,
                thicknessMm,
                materialId,
                outerCornerRadiusMm: 0.0,
                straightSubdivisions: 3,
                cornerSubdivisions: 0));
        OperationResult<SectionMesh> res = SectionMeshBuilder.BuildMesh(def);
        Assert.True(res.IsSuccess && res.Value is not null);
        return res.Value!;
    }

    private static void VerifyFlatCatalogParity(string catalogPath, string keysClassName)
    {
        string source = File.ReadAllText(catalogPath);
        MatchCollection keyMatches = Regex.Matches(source, @"public const string (\w+)\s*=\s*""([^""]+)"";");
        Assert.NotEmpty(keyMatches);

        var keyNames = new List<string>();
        var keyLiterals = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in keyMatches)
        {
            string name = m.Groups[1].Value;
            string literal = m.Groups[2].Value;
            Assert.True(keyLiterals.Add(literal), $"Duplicate literal '{literal}' in {keysClassName}.");
            keyNames.Add(name);
        }

        MatchCollection entryMatches = Regex.Matches(source, $@"\({keysClassName}\.(\w+)\s*,");
        var registered = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in entryMatches)
        {
            string name = m.Groups[1].Value;
            Assert.True(registered.Add(name), $"Duplicate catalog registration for {keysClassName}.{name}.");
        }

        foreach (string keyName in keyNames)
        {
            Assert.True(registered.Contains(keyName), $"Missing bilingual catalog entry for {keysClassName}.{keyName}.");
        }
    }

    private static string LocateRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Animusphere.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException($"Could not locate Animusphere.slnx above '{AppContext.BaseDirectory}'.");
    }
}
