using System.Xml.Linq;
using Xunit;

namespace Animusphere.Cufsm.Tests.H;

/// <summary>
/// Headless-safe static guards over Task H desktop editor source files.
/// Because <c>Animusphere.Cufsm.Tests</c> intentionally does not reference <c>Animusphere.Desktop</c>
/// (to keep Linux headless core CI independent of desktop UI), these tests verify the presence and
/// structural invariants of the desktop editor files, compiled XAML bindings, A-01 lock, solver lock,
/// and absence of a general custom section editor.
/// </summary>
public sealed class DesktopEditorStaticGuardTests
{
    [Fact]
    public void DesktopEditorDirectory_ContainsRequiredModulesAndCompiledXamlView()
    {
        string repoRoot = LocateRepositoryRoot();
        string editorRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Editor");
        Assert.True(Directory.Exists(editorRoot), $"Expected Editor directory at '{editorRoot}'.");

        string[] expectedRelativeFiles =
        [
            "EditorDiagnosticCodes.cs",
            "EditorUnitOptions.cs",
            "EditorInputParsing.cs",
            "EditorInputFingerprint.cs",
            "EditorResultInvalidation.cs",
            "EditorValidationModels.cs",
            "ObservableEditorObject.cs",
            "MaterialEditorViewModel.cs",
            "PresetSectionEditorViewModel.cs",
            "LoadingEditorViewModel.cs",
            "AnalysisModeEditorViewModel.cs",
            "DesktopEditorViewModel.cs",
            "EditorServiceCollectionExtensions.cs",
            Path.Combine("Views", "EditorWorkspaceView.axaml"),
            Path.Combine("Views", "EditorWorkspaceView.axaml.cs")
        ];

        foreach (string rel in expectedRelativeFiles)
        {
            string fullPath = Path.Combine(editorRoot, rel);
            Assert.True(File.Exists(fullPath), $"Missing expected Task H desktop editor file: '{rel}'.");
        }

        // Verify EditorWorkspaceView.axaml parses cleanly as XML and declares x:DataType for compiled bindings.
        string axamlPath = Path.Combine(editorRoot, "Views", "EditorWorkspaceView.axaml");
        XDocument axaml = XDocument.Load(axamlPath);
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
        string? rootDataType = (string?)axaml.Root?.Attribute(xNs + "DataType");
        Assert.Equal("editor:DesktopEditorViewModel", rootDataType);

        // Every DataTemplate in the editor view must also specify x:DataType for compiled bindings.
        XElement[] templates = axaml.Descendants().Where(e => e.Name.LocalName == "DataTemplate").ToArray();
        Assert.NotEmpty(templates);
        foreach (XElement template in templates)
        {
            string? templateDataType = (string?)template.Attribute(xNs + "DataType");
            Assert.False(string.IsNullOrWhiteSpace(templateDataType), "Every DataTemplate must specify x:DataType.");
        }
    }

    [Fact]
    public void DesktopEditorSources_LockSolverAndA01AndExcludeGeneralManualSectionEditor()
    {
        string repoRoot = LocateRepositoryRoot();
        string editorRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Editor");

        string desktopVmSource = File.ReadAllText(Path.Combine(editorRoot, "DesktopEditorViewModel.cs"));
        Assert.Contains("IsSolverExecutionUnlocked => false;", desktopVmSource, StringComparison.Ordinal);
        Assert.Contains("EditorDiagnosticCodes.SolverEntryLocked", desktopVmSource, StringComparison.Ordinal);

        string loadingVmSource = File.ReadAllText(Path.Combine(editorRoot, "LoadingEditorViewModel.cs"));
        Assert.Contains("MomentAxisConvention.CentroidalGeometricAxes", loadingVmSource, StringComparison.Ordinal);
        Assert.Contains("EditorDiagnosticCodes.PrincipalAxesLockedA01", loadingVmSource, StringComparison.Ordinal);

        string presetVmSource = File.ReadAllText(Path.Combine(editorRoot, "PresetSectionEditorViewModel.cs"));
        Assert.Contains("IsCustomSectionEditorAvailable => false;", presetVmSource, StringComparison.Ordinal);
        Assert.DoesNotContain("SectionDefinition.FromCustomMesh", presetVmSource, StringComparison.Ordinal);
        Assert.DoesNotContain("new CustomSectionDefinition", presetVmSource, StringComparison.Ordinal);

        // Verify DI extension point exists for Task B wiring request.
        string diSource = File.ReadAllText(Path.Combine(editorRoot, "EditorServiceCollectionExtensions.cs"));
        Assert.Contains("AddDesktopEditor", diSource, StringComparison.Ordinal);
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
