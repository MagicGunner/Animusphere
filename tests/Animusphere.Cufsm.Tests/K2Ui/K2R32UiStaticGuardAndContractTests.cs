using System.Xml.Linq;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Reconstruction;
using Xunit;

namespace Animusphere.Cufsm.Tests.K2Ui;

/// <summary>
/// Headless-safe static guards and contract regression tests for K2-R3.2-UI:
/// signed scan upper-limit notices, range boundary prompts, separate scan-boundary vs interior-valley
/// presentation, branch evidence &amp; undetermined state, exact original-index 3D linkage, and
/// preserved <see cref="ModeClassificationStatus.Unclassified"/> semantics.
/// </summary>
public sealed class K2R32UiStaticGuardAndContractTests
{
    [Fact]
    public void K2R32UiSources_SeparateBoundaryMinimaInteriorValleysBranchEvidenceAndReuse3DInterface()
    {
        string repoRoot = LocateRepositoryRoot();
        string desktopRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop");
        string editorRoot = Path.Combine(desktopRoot, "Editor");
        string curvesRoot = Path.Combine(desktopRoot, "Curves");
        string modesRoot = Path.Combine(desktopRoot, "Modes");

        // 1. Dedicated Curves long-wavelength projection enforces boundary vs interior separation & endpoint guards
        string lwModelPath = Path.Combine(curvesRoot, "Model", "CurveLongWavelengthModels.cs");
        Assert.True(File.Exists(lwModelPath), "Missing CurveLongWavelengthModels.cs.");
        string lwModelSource = File.ReadAllText(lwModelPath);
        Assert.Contains("SignatureMinimumLocation.LowerScanBoundary", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("SignatureMinimumLocation.UpperScanBoundary", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("SignatureMinimumLocation.Interior", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("minimum.Bracket is null", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("BracketState: null", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("LongWavelengthBranchBehavior.Undetermined", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("SignatureBranchContinuity.Ambiguous", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("AdjacentMac", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("AdjacentMaxSubspaceAngleRadians", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("OriginalModeNumbers", lwModelSource, StringComparison.Ordinal);
        Assert.Contains("EvidenceReference", lwModelSource, StringComparison.Ordinal);

        // 2. CurveWorkspaceViewModel projects LongWavelength, selects strictly by original indices, and keeps Unclassified banner
        string curveVmSource = File.ReadAllText(Path.Combine(curvesRoot, "CurveWorkspaceViewModel.cs"));
        Assert.Contains("CurveLongWavelengthProjection", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("LongWavelengthBoundaryMinima", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("LongWavelengthInteriorMinima", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("LongWavelengthEndpointNotices", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("LongWavelengthBranches", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("TrySelectByOriginalIndices", curveVmSource, StringComparison.Ordinal);
        Assert.Contains("public bool IsUnclassifiedBannerVisible => _build.IsReady;", curveVmSource, StringComparison.Ordinal);

        // 3. CurvePlotControl visually distinguishes boundary minima from interior valleys and shows branch tooltips
        string plotSource = File.ReadAllText(Path.Combine(curvesRoot, "Plot", "CurvePlotControl.cs"));
        Assert.Contains("LongWavelengthBoundaryMinima", plotSource, StringComparison.Ordinal);
        Assert.Contains("LongWavelengthInteriorMinima", plotSource, StringComparison.Ordinal);
        Assert.Contains("LegendBoundaryMinimum", plotSource, StringComparison.Ordinal);
        Assert.Contains("TooltipBoundaryMinimum", plotSource, StringComparison.Ordinal);
        Assert.Contains("TooltipBranchEvidence", plotSource, StringComparison.Ordinal);

        // 4. CurvesWorkspaceView wires original-index selection for minima and every cluster mode target
        string curvesXamlPath = Path.Combine(curvesRoot, "Views", "CurvesWorkspaceView.axaml");
        string curvesXaml = File.ReadAllText(curvesXamlPath);
        string[] requiredCurvesTokens =
        [
            "CurvesSelectedLongWavePanel",
            "CurvesLongWavelengthMinimaPanel",
            "CurvesBoundaryMinimaSection",
            "CurvesInteriorValleysSection",
            "CurvesLongWavelengthBranchesPanel",
            "OnLongWavelengthMinimumPressed",
            "OnLongWavelengthModeTargetClicked"
        ];
        foreach (string token in requiredCurvesTokens)
        {
            Assert.Contains(token, curvesXaml, StringComparison.Ordinal);
        }

        string curvesCodeBehind = File.ReadAllText(Path.Combine(curvesRoot, "Views", "CurvesWorkspaceView.axaml.cs"));
        Assert.Contains("TrySelectByOriginalIndices(item.OriginalLengthIndex, item.OriginalModeNumber)", curvesCodeBehind, StringComparison.Ordinal);
        Assert.Contains("TrySelectByOriginalIndices(target.OriginalLengthIndex, target.OriginalModeNumber)", curvesCodeBehind, StringComparison.Ordinal);

        // 5. Editor shows signed scan upper limit, live range boundary prompts, and current point status
        string analysisModeSource = File.ReadAllText(Path.Combine(editorRoot, "AnalysisModeEditorViewModel.cs"));
        Assert.Contains("SignatureScanPlanner.MaximumHalfWavelengthMm", analysisModeSource, StringComparison.Ordinal);
        Assert.Contains("SignedScanLimitNotice", analysisModeSource, StringComparison.Ordinal);
        Assert.Contains("ScanRangeBoundaryNotice", analysisModeSource, StringComparison.Ordinal);
        Assert.Contains("HasScanRangeBoundaryAlert", analysisModeSource, StringComparison.Ordinal);

        string k2VmSource = File.ReadAllText(Path.Combine(editorRoot, "K2InternalAnalysisViewModel.cs"));
        Assert.Contains("SignedScanLimitNotice", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("ScanRangeBoundaryNotice", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("CurrentPointStatusSummary", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("CurrentPointLongWaveSummary", k2VmSource, StringComparison.Ordinal);
        Assert.Contains("LongWavelengthEndpointAlertText", k2VmSource, StringComparison.Ordinal);

        string editorXamlPath = Path.Combine(editorRoot, "Views", "EditorWorkspaceView.axaml");
        string editorXaml = File.ReadAllText(editorXamlPath);
        string[] requiredEditorTokens =
        [
            "K2R32SignedScanLimitText",
            "K2R32RangeBoundaryBanner",
            "K2R32CurrentPointStatusCard"
        ];
        foreach (string token in requiredEditorTokens)
        {
            Assert.Contains(token, editorXaml, StringComparison.Ordinal);
        }

        // 6. Verify every DataTemplate in updated XAML files declares x:DataType for compiled bindings
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (string xamlPath in new[] { curvesXamlPath, editorXamlPath })
        {
            XDocument doc = XDocument.Load(xamlPath);
            foreach (XElement template in doc.Descendants().Where(e => e.Name.LocalName == "DataTemplate"))
            {
                Assert.False(
                    string.IsNullOrWhiteSpace((string?)template.Attribute(xNs + "DataType")),
                    $"Every DataTemplate in '{xamlPath}' must declare x:DataType.");
            }
        }

        // 7. Reused 3D adapter preserves ModeClassificationStatus.Unclassified and exact index binding
        string adapterSource = File.ReadAllText(Path.Combine(modesRoot, "Scene", "ResolvedEigenpairSceneAdapter.cs"));
        Assert.Contains("ModeClassificationStatus.Unclassified", adapterSource, StringComparison.Ordinal);
        Assert.Contains("activeAnalysis.Points[expectedKey.OriginalLengthIndex]", adapterSource, StringComparison.Ordinal);
    }

    [Fact]
    public void K2R32Contracts_PreserveUnclassifiedStatusAcrossBoundaryInteriorAndClusterModeSampling()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel-k2-r32");
        SectionDefinition def = SectionDefinition.FromPreset(
            "k2-r32-c120",
            "K2-R3.2 LippedChannel 121x81x15.5 t=1.00",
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

        // Cluster members M2 and M3 at the same length keep distinct raw eigenvectors and Unclassified mode status
        double[] vec2 = Enumerable.Range(0, dofMap.TotalDofCount).Select(i => Math.Sin((i + 1) * 0.29)).ToArray();
        double[] vec3 = Enumerable.Range(0, dofMap.TotalDofCount).Select(i => Math.Cos((i + 1) * 0.41)).ToArray();
        double[] vec2Copy = vec2.ToArray();
        double[] vec3Copy = vec3.ToArray();

        var mode2 = new BucklingMode(
            modeIndex: 2,
            loadFactorLambda: 112.40,
            criticalAxialForceN: 0.0,
            criticalMomentXMxNmm: 112.40 * 1_000_000.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: vec2,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: 1.0,
            normalizedResidual: 2.1e-11,
            clusterId: 7,
            classification: ModeClassificationResult.CreateUnclassified("K2-R3.2 long-wavelength observation; cFSM classification not evaluated"));

        var mode3 = new BucklingMode(
            modeIndex: 3,
            loadFactorLambda: 112.41,
            criticalAxialForceN: 0.0,
            criticalMomentXMxNmm: 112.41 * 1_000_000.0,
            criticalMomentZMzNmm: 0.0,
            rawEigenvector: vec3,
            dofMap: dofMap,
            normalizationRule: ModeNormalizationRule.MaxAbsoluteComponentUnit,
            preNormalizationScale: 1.0,
            normalizedResidual: 3.4e-11,
            clusterId: 7,
            classification: ModeClassificationResult.CreateUnclassified("K2-R3.2 long-wavelength observation; cFSM classification not evaluated"));

        Assert.Equal(ModeClassificationStatus.Unclassified, mode2.Classification.Status);
        Assert.Equal(ModeClassificationStatus.Unclassified, mode3.Classification.Status);

        SampledModeMesh sampled2 = ModeShapeSampler.SampleMode(new ModeSamplingRequest(
            "K2-R32-CLUSTER-M2", mesh, mode2, LengthParameterKind.HalfWavelength, 6000.0, EndConditionKind.SimplySupported));
        SampledModeMesh sampled3 = ModeShapeSampler.SampleMode(new ModeSamplingRequest(
            "K2-R32-CLUSTER-M3", mesh, mode3, LengthParameterKind.HalfWavelength, 6000.0, EndConditionKind.SimplySupported));

        Assert.True(sampled2.IsValid && sampled3.IsValid);
        Assert.True(mode2.RawEigenvector.Span.SequenceEqual(vec2Copy));
        Assert.True(mode3.RawEigenvector.Span.SequenceEqual(vec3Copy));

        // Verify contract distinction between interior valley (bracketed), upper boundary min (Bracket == null),
        // whole-cluster observation, Ambiguous continuity, and Undetermined behavior.
        var interior = new SignatureSampledMinimum(
            new SignatureModeReference(OriginalLengthIndex: 2, OriginalModeNumber: 1),
            SignatureMinimumLocation.Interior,
            new SignatureMinimumBracket(LowerLengthIndex: 1, UpperLengthIndex: 3, SignatureRegionState.Converged));
        var upperBoundary = new SignatureSampledMinimum(
            new SignatureModeReference(OriginalLengthIndex: 5, OriginalModeNumber: 1),
            SignatureMinimumLocation.UpperScanBoundary,
            Bracket: null);
        var trackFlexTors = new SignatureBranchTrack(
            TrackId: "lw-ft-1",
            Behavior: LongWavelengthBranchBehavior.FlexuralTorsional,
            EvidenceReference: "r32-ev-c120-mx-pos",
            Observations:
            [
                new SignatureBranchObservation(3, [1], SignatureBranchContinuity.Matched, AdjacentMac: null, AdjacentMaxSubspaceAngleRadians: null),
                new SignatureBranchObservation(4, [2, 3], SignatureBranchContinuity.Ambiguous, AdjacentMac: null, AdjacentMaxSubspaceAngleRadians: 4.5e-7),
                new SignatureBranchObservation(5, [1], SignatureBranchContinuity.Matched, AdjacentMac: 0.9996, AdjacentMaxSubspaceAngleRadians: null)
            ]);
        var trackUndetermined = new SignatureBranchTrack(
            TrackId: "lw-undetermined-2",
            Behavior: LongWavelengthBranchBehavior.Undetermined,
            EvidenceReference: "r32-ev-crossing",
            Observations:
            [
                new SignatureBranchObservation(4, [2, 3], SignatureBranchContinuity.Ambiguous, AdjacentMac: null, AdjacentMaxSubspaceAngleRadians: 1.8e-2)
            ]);

        var longWave = new LongWavelengthSignatureTrace([interior, upperBoundary], [trackFlexTors, trackUndetermined]);

        Assert.NotNull(interior.Bracket);
        Assert.True(interior.Bracket!.LowerLengthIndex < interior.Mode.OriginalLengthIndex &&
                    interior.Mode.OriginalLengthIndex < interior.Bracket.UpperLengthIndex);
        Assert.Null(upperBoundary.Bracket);
        Assert.Equal(2, longWave.Minima.Count);
        Assert.Equal(2, longWave.Branches.Count);
        Assert.Equal(new[] { 2, 3 }, trackFlexTors.Observations[1].OriginalModeNumbers);
        Assert.Equal(LongWavelengthBranchBehavior.Undetermined, trackUndetermined.Behavior);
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
