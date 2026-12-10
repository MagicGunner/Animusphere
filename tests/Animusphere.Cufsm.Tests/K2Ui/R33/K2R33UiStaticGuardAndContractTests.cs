using System.Text.RegularExpressions;
using System.Xml.Linq;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Reconstruction;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Ui.R33;

/// <summary>
/// Headless-safe static architectural guards, bilingual parity checks, compiled XAML binding checks,
/// and core cFSM contract regression tests for K2-R3.3-UI across Curves and 3D Modes.
/// Keeps <c>Animusphere.Cufsm.Tests</c> strictly independent of Avalonia and <c>Animusphere.Desktop</c>.
/// </summary>
public sealed class K2R33UiStaticGuardAndContractTests
{
    [Fact]
    public void K2R33UiSources_EnforceOptionalDiNoTestDoublesAndExactSelectionKeyRejection()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        string curvesRoot = Path.Combine(desktopRoot, "Curves");
        string modesRoot = Path.Combine(desktopRoot, "Modes");

        // 1. Production locks remain intact
        string boundarySource = File.ReadAllText(Path.Combine(desktopRoot, "Workspace", "FsmAnalysisServiceBoundary.cs"));
        Assert.Contains("public const bool IsRunnableBackendPresent = false;", boundarySource, StringComparison.Ordinal);
        Assert.Contains("public const bool CanUnlockViaSettings = false;", boundarySource, StringComparison.Ordinal);

        string desktopVmSource = File.ReadAllText(Path.Combine(desktopRoot, "Editor", "DesktopEditorViewModel.cs"));
        Assert.Contains("public bool IsSolverExecutionUnlocked => false;", desktopVmSource, StringComparison.Ordinal);

        // 2. Curves & Modes resolve ICfsmModeEvidenceWorkspace optionally and never register stubs in production
        string curvesDi = File.ReadAllText(Path.Combine(curvesRoot, "CurvesModuleViewProvider.cs"));
        Assert.Contains("GetService<ICfsmModeEvidenceWorkspace>()", curvesDi, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSingleton<ICfsmModeEvidenceWorkspace", curvesDi, StringComparison.Ordinal);
        Assert.DoesNotContain("TryAddSingleton<ICfsmModeEvidenceWorkspace", curvesDi, StringComparison.Ordinal);

        string modesDi = File.ReadAllText(Path.Combine(modesRoot, "ModesServiceCollectionExtensions.cs"));
        Assert.Contains("GetService<ICfsmModeEvidenceWorkspace>()", modesDi, StringComparison.Ordinal);
        Assert.DoesNotContain("AddSingleton<ICfsmModeEvidenceWorkspace", modesDi, StringComparison.Ordinal);
        Assert.DoesNotContain("TryAddSingleton<ICfsmModeEvidenceWorkspace", modesDi, StringComparison.Ordinal);

        // 3. Zero production implementations / test doubles of ICfsmModeEvidenceWorkspace or ICfsmDecompositionService in Curves/Modes
        var forbiddenImplRegex = new Regex(
            @"\b(class|struct|record)\s+\w+[^{]*:\s*[^{]*\b(ICfsmModeEvidenceWorkspace|ICfsmDecompositionService)\b",
            RegexOptions.Compiled);
        string[] forbiddenTokens =
        [
            "FakeCfsmModeEvidenceWorkspace",
            "MockCfsmModeEvidenceWorkspace",
            "StubCfsmModeEvidenceWorkspace",
            "TestCfsmModeEvidenceWorkspace",
            "FakeCfsmDecompositionService",
            "MockCfsmDecompositionService",
            "StubCfsmDecompositionService"
        ];

        foreach (string dir in new[] { curvesRoot, modesRoot })
        {
            foreach (string csFile in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(csFile);
                Assert.False(
                    forbiddenImplRegex.IsMatch(source),
                    $"Production UI file '{csFile}' must not implement ICfsmModeEvidenceWorkspace or ICfsmDecompositionService.");
                foreach (string token in forbiddenTokens)
                {
                    Assert.DoesNotContain(token, source, StringComparison.Ordinal);
                }
            }
        }

        // 4. Curves cFSM evidence controller enforces exact key equality, cancellation, stale discard, cluster/unclassified guards, and manual separation
        string curveCfsmPath = Path.Combine(curvesRoot, "Model", "CurveCfsmEvidenceModels.cs");
        Assert.True(File.Exists(curveCfsmPath), "Missing CurveCfsmEvidenceModels.cs.");
        string curveCfsmSource = File.ReadAllText(curveCfsmPath);
        string[] requiredCurveLogicTokens =
        [
            "ICfsmModeEvidenceWorkspace",
            "ReadAsync(requestedKey, ct)",
            "SaveManualAnnotationAsync(requestedKey, judgment, trimmedReason, ct)",
            "Equals(view.Selection, expectedKey)",
            "DiscardedStaleEvidenceCount",
            "CfsmDecompositionStatus.Available",
            "CfsmDecompositionStatus.Unclassified",
            "CfsmDecompositionStatus.NotSupported",
            "OriginalModeNumbers.Count > 1",
            "MaximumSubspaceAngleRadians",
            "RelativeReconstructionResidual",
            "CfsmManualJudgment.Unclassified",
            "CancelInFlightAndBumpGeneration"
        ];
        foreach (string token in requiredCurveLogicTokens)
        {
            Assert.Contains(token, curveCfsmSource, StringComparison.Ordinal);
        }

        // 5. Modes cFSM evidence controller & 3D scene adapter enforce single-root component scaling, cluster forbid, and preserved Unclassified status
        string modeCfsmPath = Path.Combine(modesRoot, "CfsmModeEvidenceViewModel.cs");
        Assert.True(File.Exists(modeCfsmPath), "Missing CfsmModeEvidenceViewModel.cs.");
        string modeCfsmSource = File.ReadAllText(modeCfsmPath);
        string[] requiredModeLogicTokens =
        [
            "ICfsmModeEvidenceWorkspace",
            "ReadAsync(requestedKey, ct)",
            "SaveManualAnnotationAsync(requestedKey, judgment, trimmedReason, ct)",
            "Equals(view.Selection, expectedKey)",
            "DiscardedStaleEvidenceCount",
            "ShapeSourceOptions",
            "IsClusterSubspace",
            "TrySelectClusterMember",
            "MaximumSubspaceAngleRadians",
            "RelativeReconstructionResidual",
            "CfsmManualJudgment.Unclassified"
        ];
        foreach (string token in requiredModeLogicTokens)
        {
            Assert.Contains(token, modeCfsmSource, StringComparison.Ordinal);
        }

        string adapterSource = File.ReadAllText(Path.Combine(modesRoot, "Scene", "ResolvedEigenpairSceneAdapter.cs"));
        Assert.Contains("ValidateAndSampleComponent", adapterSource, StringComparison.Ordinal);
        Assert.Contains("decomposition.OriginalModeNumbers.Count != 1", adapterSource, StringComparison.Ordinal);
        Assert.Contains("ModeClassificationResult.CreateUnclassified", adapterSource, StringComparison.Ordinal);
        Assert.Contains("DisplayedComponentGroup", adapterSource, StringComparison.Ordinal);

        string curveVmSource = File.ReadAllText(Path.Combine(curvesRoot, "CurveWorkspaceViewModel.cs"));
        Assert.Contains("public CurveCfsmEvidenceViewModel CfsmEvidence", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("public bool IsUnclassifiedBannerVisible => _build.IsReady;", curveVmSource, StringComparison.Ordinal);

        string modeVmSource = File.ReadAllText(Path.Combine(modesRoot, "Mode3DViewModel.cs"));
        Assert.Contains("public CfsmModeEvidenceViewModel CfsmEvidence", modeVmSource, StringComparison.Ordinal);
        Assert.Contains("ValidateAndSampleComponent", modeVmSource, StringComparison.Ordinal);
        Assert.Contains("OverlayCfsmShapeLineText", modeVmSource, StringComparison.Ordinal);
    }

    [Fact]
    public void K2R33UiViews_SeparateComputedEvidenceFromManualAnnotationWithCompiledDataTypes()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

        string curvesXamlPath = Path.Combine(desktopRoot, "Curves", "Views", "CurvesWorkspaceView.axaml");
        string modesXamlPath = Path.Combine(desktopRoot, "Modes", "Views", "Mode3DWorkspaceView.axaml");

        string curvesXaml = File.ReadAllText(curvesXamlPath);
        string[] requiredCurvesTokens =
        [
            "CurvesCfsmComputedEvidencePanel",
            "CurvesCfsmStatusBadge",
            "CurvesCfsmClusterPanel",
            "CurvesCfsmContributionsSection",
            "CurvesCfsmProjectionSection",
            "CurvesCfsmDiagnosticsSection",
            "CurvesCfsmManualAnnotationPanel",
            "CurvesCfsmSavedManualBadge",
            "CurvesCfsmManualJudgmentCombo",
            "CurvesCfsmManualReasonBox",
            "CurvesCfsmSaveManualBtn",
            "CurvesCfsmManualSaveStatusText",
            "OnCfsmClusterMemberClicked"
        ];
        foreach (string token in requiredCurvesTokens)
        {
            Assert.Contains(token, curvesXaml, StringComparison.Ordinal);
        }

        string modesXaml = File.ReadAllText(modesXamlPath);
        string[] requiredModesTokens =
        [
            "ModesCfsmComputedEvidencePanel",
            "ModesCfsmStatusBadge",
            "ModesCfsmComponentShapeCombo",
            "ModesCfsmClusterPanel",
            "ModesCfsmContributionsSection",
            "ModesCfsmProjectionSection",
            "ModesCfsmDiagnosticsSection",
            "ModesCfsmManualAnnotationPanel",
            "ModesCfsmSavedManualBadge",
            "ModesCfsmManualJudgmentCombo",
            "ModesCfsmManualReasonBox",
            "ModesCfsmSaveManualBtn",
            "ModesCfsmManualSaveStatusText",
            "OnCfsmClusterMemberClicked",
            "OnSaveCfsmManualAnnotation",
            "OverlayCfsmShapeLineText"
        ];
        foreach (string token in requiredModesTokens)
        {
            Assert.Contains(token, modesXaml, StringComparison.Ordinal);
        }

        foreach (string xamlPath in new[] { curvesXamlPath, modesXamlPath })
        {
            XDocument doc = XDocument.Load(xamlPath);
            foreach (XElement template in doc.Descendants().Where(e => e.Name.LocalName == "DataTemplate"))
            {
                Assert.False(
                    string.IsNullOrWhiteSpace((string?)template.Attribute(xNs + "DataType")),
                    $"Every DataTemplate in '{xamlPath}' must declare x:DataType for compiled bindings.");
            }
        }
    }

    [Fact]
    public void K2R33UiCatalogs_HaveExactBilingualParityAndValidKeyGrammar()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        var keyGrammar = new Regex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*){2,}$", RegexOptions.Compiled);

        // 1. CurveCatalog.cs Cfsm* keys
        string curveCatalogSource = File.ReadAllText(Path.Combine(desktopRoot, "Curves", "CurveCatalog.cs"));
        MatchCollection curveKeyMatches = Regex.Matches(curveCatalogSource, @"public const string (Cfsm\w+)\s*=\s*""([^""]+)"";");
        Assert.True(curveKeyMatches.Count >= 55, "Expected full Curves Cfsm key set.");
        var curveLiterals = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in curveKeyMatches)
        {
            string name = m.Groups[1].Value;
            string literal = m.Groups[2].Value;
            Assert.True(keyGrammar.IsMatch(literal), $"Invalid CurveKeys literal '{literal}'.");
            Assert.StartsWith("curves.cfsm.", literal, StringComparison.Ordinal);
            Assert.True(curveLiterals.Add(literal), $"Duplicate CurveKeys literal '{literal}'.");
            Assert.Contains($"(CurveKeys.{name},", curveCatalogSource, StringComparison.Ordinal);
        }

        // 2. ModesKeys.Cfsm and ModesCatalog.cs parity
        string modesKeysSource = File.ReadAllText(Path.Combine(desktopRoot, "Modes", "Localization", "ModesKeys.cs"));
        string modesCatalogSource = File.ReadAllText(Path.Combine(desktopRoot, "Modes", "Localization", "ModesCatalog.cs"));
        int cfsmClassIdx = modesKeysSource.IndexOf("public static class Cfsm", StringComparison.Ordinal);
        Assert.True(cfsmClassIdx >= 0, "Missing ModesKeys.Cfsm class.");
        string cfsmSection = modesKeysSource[cfsmClassIdx..];
        MatchCollection modeKeyMatches = Regex.Matches(cfsmSection, @"public const string (\w+)\s*=\s*""([^""]+)"";");
        Assert.True(modeKeyMatches.Count >= 60, "Expected full ModesKeys.Cfsm key set.");

        var modeLiterals = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in modeKeyMatches)
        {
            string name = m.Groups[1].Value;
            string literal = m.Groups[2].Value;
            Assert.True(keyGrammar.IsMatch(literal), $"Invalid ModesKeys.Cfsm literal '{literal}'.");
            Assert.StartsWith("modes.cfsm.", literal, StringComparison.Ordinal);
            Assert.True(modeLiterals.Add(literal), $"Duplicate ModesKeys.Cfsm literal '{literal}'.");
            Assert.Contains($"(ModesKeys.Cfsm.{name},", modesCatalogSource, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CfsmContracts_SupportIsolatedRootClusterUnclassifiedNotSupportedAndAbsentSubspaceAngle()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel-k2-r33");
        SectionDefinition def = SectionDefinition.FromPreset(
            "k2-r33-c120",
            "K2-R3.3 Open LippedChannel 121x81x15.5 t=1.00",
            new LippedChannelSectionParameters(
                121.0,
                81.0,
                15.5,
                1.00,
                steel.Id,
                outerCornerRadiusMm: 0.0,
                straightSubdivisions: 3,
                cornerSubdivisions: 0));
        OperationResult<SectionMesh> meshRes = SectionMeshBuilder.BuildMesh(def);
        Assert.True(meshRes.IsSuccess && meshRes.Value is not null);
        SectionMesh mesh = meshRes.Value!;
        DofMap dofMap = DofMap.Create(mesh.Nodes.Select(n => n.Id).ToArray(), [1]);

        // 1. Isolated simple root with raw DofMap-ordered component vector preserves projection scale & Unclassified FSM status
        double[] rawVec = Enumerable.Range(0, dofMap.TotalDofCount).Select(i => Math.Sin((i + 1) * 0.27)).ToArray();
        double[] compLocal = rawVec.Select(v => 0.85 * v).ToArray();
        double[] rawCopy = rawVec.ToArray();
        double[] compCopy = compLocal.ToArray();

        var simpleMode = new BucklingMode(
            modeIndex: 1,
            loadFactorLambda: 145.2,
            criticalAxialForceN: 48000.0,
            criticalMomentXMxNmm: 0.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: rawVec,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: 1.0,
            normalizedResidual: 2.3e-11,
            clusterId: 1,
            classification: ModeClassificationResult.CreateUnclassified("Ordinary FSM result remains Unclassified"));

        var defn = new CfsmProjectionDefinition(
            ReferenceCommit: "ab449cef8d05bb489df591d2e5b4e74571a793f5",
            MethodVersion: "cfsm-r33-v1",
            BasisConfigurationId: "open-c-ss-m1-uncoupled",
            MetricId: "Ke-energy-norm",
            ToleranceVersion: "r33-tol-v1");

        var simpleResult = new CfsmDecompositionResult(
            Status: CfsmDecompositionStatus.Available,
            OriginalLengthIndex: 2,
            OriginalModeNumbers: [1],
            ClusterId: 1,
            Contributions:
            [
                new CfsmGroupContribution(CfsmModalGroup.Local, 86.5, BasisRank: 11, ComponentVector: compLocal),
                new CfsmGroupContribution(CfsmModalGroup.Distortional, 10.2, BasisRank: 2, ComponentVector: null),
                new CfsmGroupContribution(CfsmModalGroup.Global, 3.3, BasisRank: 4, ComponentVector: null)
            ],
            Evidence: new CfsmProjectionEvidence(
                Definition: defn,
                RelativeReconstructionResidual: 1.4e-7,
                MaximumSubspaceAngleRadians: null,
                ReliabilityReason: "Full-rank open C basis; single isolated root"),
            Diagnostics: []);

        Assert.Equal(CfsmDecompositionStatus.Available, simpleResult.Status);
        Assert.Single(simpleResult.OriginalModeNumbers);
        Assert.Null(simpleResult.Evidence!.MaximumSubspaceAngleRadians);
        Assert.Equal(ModeClassificationStatus.Unclassified, simpleMode.Classification.Status);

        SampledModeMesh sampledFull = ModeShapeSampler.SampleMode(new ModeSamplingRequest(
            "R33-SIMPLE-FULL", mesh, simpleMode, LengthParameterKind.HalfWavelength, 120.0, EndConditionKind.SimplySupported));
        var compWrapper = new BucklingMode(
            simpleMode.ModeIndex, simpleMode.LoadFactorLambda, simpleMode.CriticalAxialForceN,
            simpleMode.CriticalMomentXMxNmm, simpleMode.CriticalMomentZMzNmm,
            compLocal, dofMap, simpleMode.NormalizationRule, simpleMode.PreNormalizationScale,
            simpleMode.NormalizedResidual, simpleMode.ClusterId,
            ModeClassificationResult.CreateUnclassified("Component preview preserves Unclassified"));
        SampledModeMesh sampledComp = ModeShapeSampler.SampleMode(new ModeSamplingRequest(
            "R33-SIMPLE-LOCAL", mesh, compWrapper, LengthParameterKind.HalfWavelength, 120.0, EndConditionKind.SimplySupported));

        Assert.True(sampledFull.IsValid && sampledComp.IsValid);
        Assert.True(simpleMode.RawEigenvector.Span.SequenceEqual(rawCopy));
        Assert.True(compLocal.SequenceEqual(compCopy));

        // 2. Repeated/near-root cluster: returns full cluster members, no component vectors, each ordered member reconstructs distinctly
        double[] vec2 = Enumerable.Range(0, dofMap.TotalDofCount).Select(i => Math.Sin((i + 1) * 0.31)).ToArray();
        double[] vec3 = Enumerable.Range(0, dofMap.TotalDofCount).Select(i => Math.Cos((i + 1) * 0.43)).ToArray();

        var clusterResult = new CfsmDecompositionResult(
            Status: CfsmDecompositionStatus.Available,
            OriginalLengthIndex: 4,
            OriginalModeNumbers: [2, 3],
            ClusterId: 7,
            Contributions:
            [
                new CfsmGroupContribution(CfsmModalGroup.Distortional, 64.0, BasisRank: 2, ComponentVector: null),
                new CfsmGroupContribution(CfsmModalGroup.Global, 36.0, BasisRank: 4, ComponentVector: null)
            ],
            Evidence: new CfsmProjectionEvidence(
                Definition: defn,
                RelativeReconstructionResidual: 3.1e-7,
                MaximumSubspaceAngleRadians: 2.5e-7,
                ReliabilityReason: "Basis-rotation-invariant cluster subspace participation for Cluster #7"),
            Diagnostics: []);

        Assert.Equal(new[] { 2, 3 }, clusterResult.OriginalModeNumbers);
        Assert.Equal(7, clusterResult.ClusterId);
        Assert.All(clusterResult.Contributions, c => Assert.Null(c.ComponentVector));

        var mode2 = new BucklingMode(2, 98.10, 32000.0, 0, 0, vec2, dofMap, ModeNormalizationRule.MaxAbsoluteComponentUnit, 1.0, 1.8e-11, 7, ModeClassificationResult.CreateUnclassified("Cluster M2"));
        var mode3 = new BucklingMode(3, 98.11, 32003.0, 0, 0, vec3, dofMap, ModeNormalizationRule.MaxAbsoluteComponentUnit, 1.0, 2.2e-11, 7, ModeClassificationResult.CreateUnclassified("Cluster M3"));
        SampledModeMesh sampled2 = ModeShapeSampler.SampleMode(new ModeSamplingRequest("R33-CLUSTER-M2", mesh, mode2, LengthParameterKind.HalfWavelength, 600.0, EndConditionKind.SimplySupported));
        SampledModeMesh sampled3 = ModeShapeSampler.SampleMode(new ModeSamplingRequest("R33-CLUSTER-M3", mesh, mode3, LengthParameterKind.HalfWavelength, 600.0, EndConditionKind.SimplySupported));
        Assert.True(sampled2.IsValid && sampled3.IsValid);
        Assert.Equal(ModeClassificationStatus.Unclassified, mode2.Classification.Status);
        Assert.Equal(ModeClassificationStatus.Unclassified, mode3.Classification.Status);

        // 3. Unclassified (rank-deficient / ambiguous) and NotSupported carry zero contributions and explicit diagnostics
        var unclassifiedResult = new CfsmDecompositionResult(
            Status: CfsmDecompositionStatus.Unclassified,
            OriginalLengthIndex: 5,
            OriginalModeNumbers: [1],
            ClusterId: null,
            Contributions: [],
            Evidence: null,
            Diagnostics:
            [
                Diagnostic.Create(
                    "CFSM_RANK_DEFICIENT",
                    DiagnosticSeverity.Warning,
                    AnalysisStage.ModeClassification,
                    "Constraint basis rank deficiency detected; mode remains Unclassified.")
            ]);

        var unsupportedResult = new CfsmDecompositionResult(
            Status: CfsmDecompositionStatus.NotSupported,
            OriginalLengthIndex: 0,
            OriginalModeNumbers: [1],
            ClusterId: null,
            Contributions: [],
            Evidence: null,
            Diagnostics:
            [
                Diagnostic.Create(
                    "CFSM_UNSUPPORTED_SCOPE",
                    DiagnosticSeverity.Info,
                    AnalysisStage.ModeClassification,
                    "Closed section or m > 1 is outside the K2-R3.3 open lipped-C S-S m=1 pilot scope.")
            ]);

        Assert.Equal(CfsmDecompositionStatus.Unclassified, unclassifiedResult.Status);
        Assert.Empty(unclassifiedResult.Contributions);
        Assert.Single(unclassifiedResult.Diagnostics);
        Assert.Equal(CfsmDecompositionStatus.NotSupported, unsupportedResult.Status);
        Assert.Empty(unsupportedResult.Contributions);
        Assert.Single(unsupportedResult.Diagnostics);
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
