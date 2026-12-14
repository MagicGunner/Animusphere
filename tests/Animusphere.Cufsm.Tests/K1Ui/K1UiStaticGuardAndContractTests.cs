using System.Text.RegularExpressions;
using System.Xml.Linq;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.K1Ui;

/// <summary>
/// Headless-safe static architectural guards, bilingual catalog parity checks, and core K1
/// open/closed/custom section modeling contract tests backing the K1-UI desktop editor.
/// Keeps <c>Animusphere.Cufsm.Tests</c> strictly independent of Avalonia and <c>Animusphere.Desktop</c>.
/// </summary>
public sealed class K1UiStaticGuardAndContractTests
{
    [Fact]
    public void K1UiEditorFiles_ExistAndSatisfyCompiledXamlAndThreePaneStructure()
    {
        string repoRoot = LocateRepositoryRoot();
        string editorRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Editor");

        string[] requiredK1Files =
        [
            "K1SectionModelingContracts.cs",
            "CustomSectionEditorViewModel.cs",
            "DesktopEditorViewModel.cs",
            "PresetSectionEditorViewModel.cs",
            "EditorCatalog.cs",
            "EditorLabels.cs",
            "EditorServiceCollectionExtensions.cs",
            Path.Combine("Views", "SectionCanvasControl.cs"),
            Path.Combine("Views", "EditorWorkspaceView.axaml"),
            Path.Combine("Views", "EditorWorkspaceView.axaml.cs"),
            Path.Combine("Views", "MeshPreview.cs")
        ];

        foreach (string rel in requiredK1Files)
        {
            Assert.True(File.Exists(Path.Combine(editorRoot, rel)), $"Missing K1-UI file: '{rel}'.");
        }

        string axamlPath = Path.Combine(editorRoot, "Views", "EditorWorkspaceView.axaml");
        string axamlText = File.ReadAllText(axamlPath);
        XDocument doc = XDocument.Load(axamlPath);
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

        Assert.Equal("editor:DesktopEditorViewModel", (string?)doc.Root?.Attribute(xNs + "DataType"));

        XElement[] templates = doc.Descendants().Where(e => e.Name.LocalName == "DataTemplate").ToArray();
        Assert.True(templates.Length >= 5, "Expected compiled DataTemplates for nodes, strips, diagnostics and loading.");
        foreach (XElement template in templates)
        {
            Assert.False(string.IsNullOrWhiteSpace((string?)template.Attribute(xNs + "DataType")));
        }

        // Verify key K1-UI functional elements are present in the 3-pane workstation XAML
        Assert.Contains("SectionCanvasControl", axamlText, StringComparison.Ordinal);
        Assert.Contains("K1ModeOpenBtn", axamlText, StringComparison.Ordinal);
        Assert.Contains("K1ModeClosedBtn", axamlText, StringComparison.Ordinal);
        Assert.Contains("K1ModeCustomBtn", axamlText, StringComparison.Ordinal);
        var shell = XDocument.Load(Path.Combine(editorRoot, "..", "Shell", "Views", "ShellWorkspaceView.axaml"));
        foreach (var action in new[] { "New", "Open", "Save", "SaveAs" })
        {
            string id = $"K1Project{action}Btn";
            Assert.DoesNotContain(id, axamlText, StringComparison.Ordinal);
            var menu = Assert.Single(shell.Descendants().Where(e =>
                (string?)e.Attribute("AutomationProperties.AutomationId") == id));
            Assert.Equal("MenuItem", menu.Name.LocalName);
            Assert.Equal("{Binding MenuFileHeader}", (string?)menu.Parent?.Attribute("Header"));
            if (action == "New") Assert.Equal("{Binding FileNewCommand}", (string?)menu.Attribute("Command"));
            else Assert.Equal(action, (string?)menu.Attribute("Tag"));
        }
        Assert.Contains("ShowNodeIds", axamlText, StringComparison.Ordinal);
        Assert.Contains("ShowStripIds", axamlText, StringComparison.Ordinal);
        Assert.Contains("DiagnosticItems", axamlText, StringComparison.Ordinal);
        Assert.Contains("LiveTopologySummary", axamlText, StringComparison.Ordinal);
    }

    [Fact]
    public void K1UiSources_StayDecoupledFromK2SolverAndUseCoreDiagnostics()
    {
        string repoRoot = LocateRepositoryRoot();
        string editorRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Editor");

        string[] csFiles = Directory.GetFiles(editorRoot, "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(csFiles);

        string[] forbiddenK2Tokens =
        [
            "IGeneralizedEigenSolver",
            "WindowsG3Backend",
            "GlobalMatrixAssembler",
            "StripLocalStiffnessCalculator",
            "IsSolverExecutionUnlocked => true"
        ];

        foreach (string file in csFiles)
        {
            string source = File.ReadAllText(file);
            foreach (string forbidden in forbiddenK2Tokens)
            {
                Assert.DoesNotContain(forbidden, source, StringComparison.Ordinal);
            }
        }

        string contractsSource = File.ReadAllText(Path.Combine(editorRoot, "K1SectionModelingContracts.cs"));
        Assert.Contains("interface IK1SectionModelingPort", contractsSource, StringComparison.Ordinal);
        Assert.Contains("SectionMeshBuilder.BuildMesh", contractsSource, StringComparison.Ordinal);
        Assert.Contains("SectionGeometryValidator.Analyze", contractsSource, StringComparison.Ordinal);
        Assert.DoesNotContain("BuildMockQualityPreview", contractsSource, StringComparison.Ordinal);

        string desktopVmSource = File.ReadAllText(Path.Combine(editorRoot, "DesktopEditorViewModel.cs"));
        Assert.Contains("IsSolverExecutionUnlocked => false;", desktopVmSource, StringComparison.Ordinal);
        Assert.Contains("EditorDiagnosticCodes.SolverEntryLocked", desktopVmSource, StringComparison.Ordinal);
    }

    [Fact]
    public void EditorCatalog_EveryKeyHasBilingualZhCnAndEnEntryWithNoDuplicates()
    {
        string repoRoot = LocateRepositoryRoot();
        string catalogPath = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Editor", "EditorCatalog.cs");
        string source = File.ReadAllText(catalogPath);

        var keyMatches = Regex.Matches(source, @"public const string (\w+)\s*=\s*""([^""]+)"";");
        Assert.NotEmpty(keyMatches);

        var keyNames = new List<string>();
        var keyValues = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in keyMatches)
        {
            string name = m.Groups[1].Value;
            string value = m.Groups[2].Value;
            Assert.True(keyValues.Add(value), $"Duplicate EditorKeys string literal: '{value}'.");
            keyNames.Add(name);
        }

        var entryMatches = Regex.Matches(source, @"\(EditorKeys\.(\w+)\s*,");
        var registeredNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in entryMatches)
        {
            string name = m.Groups[1].Value;
            Assert.True(registeredNames.Add(name), $"Duplicate EditorCatalog entry for EditorKeys.{name}.");
        }

        foreach (string keyName in keyNames)
        {
            Assert.True(registeredNames.Contains(keyName), $"Missing EditorCatalog bilingual entry for EditorKeys.{keyName}.");
        }
    }

    [Fact]
    public void CoreGeometryContracts_OpenAndClosedPresetsAndThicknessChangeProduceLiveDeterministicMeshes()
    {
        string matId = "steel-default";

        var openLipped = SectionDefinition.FromPreset(
            "sec-open-c",
            "Open Lipped Channel",
            new LippedChannelSectionParameters(200, 75, 20, 2.5, matId, outerCornerRadiusMm: 5, straightSubdivisions: 4, cornerSubdivisions: 4));
        OperationResult<SectionMesh> openResult = SectionMeshBuilder.BuildMesh(openLipped);
        Assert.True(openResult.IsSuccess);
        Assert.NotNull(openResult.Value);
        Assert.Equal(SectionTopologyKind.Open, openResult.Value!.TopologyKind);

        var closedSt170Thin = SectionDefinition.FromPreset(
            "sec-st170-t30",
            "ST170 t=3.0",
            RoundedCornerSquareTubeParameters.CreateStandardSt170(30, matId, 8, 8));
        var closedSt170Thick = SectionDefinition.FromPreset(
            "sec-st170-t50",
            "ST170 t=5.0",
            RoundedCornerSquareTubeParameters.CreateStandardSt170(50, matId, 8, 8));

        OperationResult<SectionMesh> thinRes = SectionMeshBuilder.BuildMesh(closedSt170Thin);
        OperationResult<SectionMesh> thickRes = SectionMeshBuilder.BuildMesh(closedSt170Thick);
        Assert.True(thinRes.IsSuccess && thickRes.IsSuccess);
        Assert.Equal(SectionTopologyKind.ClosedSingleLoop, thinRes.Value!.TopologyKind);
        Assert.Equal(SectionTopologyKind.ClosedSingleLoop, thickRes.Value!.TopologyKind);
        Assert.NotEqual(thinRes.Value.ContentHash, thickRes.Value.ContentHash);

        OperationResult<SectionPropertiesResult> thinProps = SectionPropertiesCalculator.ComputeProperties(thinRes.Value);
        OperationResult<SectionPropertiesResult> thickProps = SectionPropertiesCalculator.ComputeProperties(thickRes.Value);
        Assert.True(thinProps.IsSuccess && thickProps.IsSuccess);
        Assert.True(thickProps.Value!.AreaMm2 > thinProps.Value!.AreaMm2);
    }

    [Fact]
    public void CoreGeometryContracts_CustomStartersBuildValidMeshesAndInvalidDemoTriggersCoreDiagnostics()
    {
        const string matId = "steel-default";

        // 1. Valid Custom Open Z-Section (matching K1-UI starter)
        SectionNode[] zNodes =
        [
            new(1, -65, 20), new(2, -65, 0), new(3, -32.5, 0), new(4, 0, 0),
            new(5, 0, 60), new(6, 0, 120), new(7, 0, 180),
            new(8, 32.5, 180), new(9, 65, 180), new(10, 65, 160)
        ];
        SectionStrip[] zStrips =
        [
            new(1, 1, 2, 2.0, matId, "bottom-lip", SectionRegionKind.Lip),
            new(2, 2, 3, 2.0, matId, "bottom-flange", SectionRegionKind.Flange),
            new(3, 3, 4, 2.0, matId, "bottom-flange", SectionRegionKind.Flange),
            new(4, 4, 5, 2.0, matId, "web", SectionRegionKind.Web),
            new(5, 5, 6, 2.0, matId, "web", SectionRegionKind.Web),
            new(6, 6, 7, 2.0, matId, "web", SectionRegionKind.Web),
            new(7, 7, 8, 2.0, matId, "top-flange", SectionRegionKind.Flange),
            new(8, 8, 9, 2.0, matId, "top-flange", SectionRegionKind.Flange),
            new(9, 9, 10, 2.0, matId, "top-lip", SectionRegionKind.Lip)
        ];

        SectionDefinition zDef = SectionDefinition.FromCustomMesh(
            "sec-custom-z180",
            "Custom Open Z-Section",
            new CustomSectionDefinition(zNodes, zStrips, SectionTopologyKind.Open));
        OperationResult<SectionMesh> zMeshRes = SectionMeshBuilder.BuildMesh(zDef);
        Assert.True(zMeshRes.IsSuccess);
        Assert.Equal(SectionTopologyKind.Open, zMeshRes.Value!.TopologyKind);

        OperationResult<SectionPropertiesResult> zProps = SectionPropertiesCalculator.ComputeProperties(zMeshRes.Value);
        Assert.True(zProps.IsSuccess);
        var loading = LoadingDefinition.FromCentroidalResultants(
            "load-1",
            CentroidalLoadingInput.FromGeometricAxes(axialForceN: 1000.0, momentMxNmm: 1_000_000.0, momentMzNmm: 0.0),
            "K1UiTest");
        OperationResult<ReferenceStressResult> zStress = ReferenceStressBuilder.BuildReferenceStress(zMeshRes.Value, loading, zProps.Value!);
        Assert.True(zStress.IsSuccess);

        // 2. Invalid Self-Intersecting + Broken Closed Loop demo (matching K1-UI diagnostic demo)
        SectionNode[] badNodes =
        [
            new(1, 0, 0), new(2, 100, 100), new(3, 100, 0), new(4, 0, 100)
        ];
        SectionStrip[] badStrips =
        [
            new(1, 1, 2, 2.5, matId, "diag-1", SectionRegionKind.Web),
            new(2, 2, 3, 2.5, matId, "side-1", SectionRegionKind.Flange),
            new(3, 3, 4, 2.5, matId, "diag-2", SectionRegionKind.Web)
        ];

        SectionMeshTopologyReport badReport = SectionGeometryValidator.Analyze(
            badNodes,
            badStrips,
            SectionTopologyKind.ClosedSingleLoop);
        Assert.True(badReport.HasErrors);
        Assert.Contains(badReport.Diagnostics, d => d.Code == GeometryDiagnosticCodes.StripIntersection);
        Assert.Contains(badReport.Diagnostics, d => d.Code == GeometryDiagnosticCodes.BrokenClosedLoop);

        SectionDefinition badDef = SectionDefinition.FromCustomMesh(
            "sec-custom-invalid-demo",
            "Invalid Demo",
            new CustomSectionDefinition(badNodes, badStrips, SectionTopologyKind.ClosedSingleLoop));
        OperationResult<SectionMesh> badMeshRes = SectionMeshBuilder.BuildMesh(badDef);
        Assert.False(badMeshRes.IsSuccess);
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
