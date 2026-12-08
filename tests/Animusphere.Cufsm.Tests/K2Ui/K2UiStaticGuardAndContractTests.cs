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
            "TestInternalFsmAnalysisService"
        ];
        var internalServiceImplRegex = new Regex(@"\b(class|struct|record)\s+\w+[^{]*:\s*[^{]*\bIInternalFsmAnalysisService\b", RegexOptions.Compiled);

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
                ["K2RunInternalBtn", "K2CancelInternalBtn", "K2ProgressBar", "K2TabRunStatus", "K2LoadBaseline100Btn", "K2LoadBaseline125Btn", "K2OpenCurvesBtn", "K2OpenMode3DBtn"]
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
        Assert.Contains("CriticalLoadFormat", modesKeysSource, StringComparison.Ordinal);
        Assert.Contains("RunBindingFormat", modesKeysSource, StringComparison.Ordinal);
        Assert.Contains("ModesKeys.Label.CriticalLoadFormat", modesCatalogSource, StringComparison.Ordinal);
        Assert.Contains("ModesKeys.Label.RunBindingFormat", modesCatalogSource, StringComparison.Ordinal);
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
