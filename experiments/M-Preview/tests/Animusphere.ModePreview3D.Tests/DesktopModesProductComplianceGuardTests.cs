using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Animusphere.ModePreview3D.Tests;

/// <summary>
/// Headless static compliance guards over ALPHA-M product sources (<c>src/Animusphere.Desktop/Modes/</c>).
/// Verifies strict ADR-0008 product-path discipline without coupling M-Preview assemblies to Animusphere.Desktop:
/// 1. No direct fixture/reference file reading or JSON parsing in product Modes/.
/// 2. No index clamping (Math.Clamp on length/mode indices) in product Modes/.
/// 3. No synthetic fallback or unaccepted solver references in product Modes/.
/// 4. No unsafe blocks in product Modes/.
/// 5. Compiled Avalonia XAML with x:DataType on root and every DataTemplate.
/// </summary>
public sealed class DesktopModesProductComplianceGuardTests
{
    private static readonly string[] ForbiddenProductTokens =
    [
        "FrozenMatlabFixtureLoader",
        "SyntheticPreviewModeFactory",
        "benchmarks/fixtures",
        "official_batchcufsm5",
        "shapes.bin",
        "shapes.meta.json",
        "metadata.json",
        "curve.json",
        "File.ReadAllBytes",
        "File.ReadAllText",
        "JsonDocument",
        "Animusphere.Cufsm.Numerics",
        "ReciprocalEigenSolver",
        "RefinedEigenSolver",
        "ExactInertia"
    ];

    [Fact]
    public void DesktopModesDirectory_ContainsExpectedProductFilesAndCompiledXamlBindings()
    {
        string repoRoot = LocateRepositoryRoot();
        string modesRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Modes");
        Assert.True(Directory.Exists(modesRoot), $"Expected Modes directory at '{modesRoot}'.");

        string[] expectedRelativeFiles =
        [
            "ModesDiagnosticCodes.cs",
            "Mode3DViewModel.cs",
            "Mode3DModuleViewProvider.cs",
            "ModesServiceCollectionExtensions.cs",
            Path.Combine("Localization", "ModesKeys.cs"),
            Path.Combine("Localization", "ModesCatalog.cs"),
            Path.Combine("Rendering", "ModeCamera3D.cs"),
            Path.Combine("Rendering", "ModeColorMap.cs"),
            Path.Combine("Rendering", "ModeCpuSoftwareRasterizer.cs"),
            Path.Combine("Rendering", "ModeFrameBuffers.cs"),
            Path.Combine("Rendering", "ModePngExportPathAllocator.cs"),
            Path.Combine("Rendering", "ModeRenderFrameRequestManager.cs"),
            Path.Combine("Rendering", "ModeRenderOptions.cs"),
            Path.Combine("Scene", "ModeRenderScene.cs"),
            Path.Combine("Scene", "ResolvedEigenpairSceneAdapter.cs"),
            Path.Combine("Controls", "ModeViewport3D.cs"),
            Path.Combine("Views", "Mode3DWorkspaceView.axaml"),
            Path.Combine("Views", "Mode3DWorkspaceView.axaml.cs")
        ];

        foreach (string rel in expectedRelativeFiles)
        {
            string fullPath = Path.Combine(modesRoot, rel);
            Assert.True(File.Exists(fullPath), $"Missing expected ALPHA-M product file: '{rel}'.");
        }

        string axamlPath = Path.Combine(modesRoot, "Views", "Mode3DWorkspaceView.axaml");
        XDocument axaml = XDocument.Load(axamlPath);
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
        Assert.Equal("modes:Mode3DViewModel", (string?)axaml.Root?.Attribute(xNs + "DataType"));

        XElement[] templates = axaml.Descendants().Where(e => e.Name.LocalName == "DataTemplate").ToArray();
        Assert.NotEmpty(templates);
        foreach (XElement template in templates)
        {
            string? dt = (string?)template.Attribute(xNs + "DataType");
            Assert.False(string.IsNullOrWhiteSpace(dt), "Every DataTemplate in Mode3DWorkspaceView.axaml must declare x:DataType.");
        }
    }

    [Fact]
    public void DesktopModesProductSources_ForbidDirectFileLoadingSyntheticFallbackIndexClampingAndSolvers()
    {
        string repoRoot = LocateRepositoryRoot();
        string modesRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Modes");
        string[] csFiles = Directory.GetFiles(modesRoot, "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(csFiles);

        var clampIndexRegex = new Regex(@"Math\.Clamp\s*\([^)]*(length|mode|index|Index)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var unsafeCodeRegex = new Regex(@"(?m)^(?!\s*//)\s*.*\bunsafe\s*(\{|static|public|private|internal|protected|sealed|readonly|ref|class|struct|void)", RegexOptions.CultureInvariant);

        foreach (string file in csFiles)
        {
            string text = File.ReadAllText(file);
            string relPath = Path.GetRelativePath(repoRoot, file);

            foreach (string forbidden in ForbiddenProductTokens)
            {
                Assert.False(
                    text.Contains(forbidden, StringComparison.Ordinal),
                    $"Product path '{relPath}' must not contain forbidden token '{forbidden}'.");
            }

            Assert.False(
                clampIndexRegex.IsMatch(text),
                $"Product path '{relPath}' must not clamp length/mode indices (ADR-0008 forbids Math.Clamp index substitution).");

            Assert.False(
                unsafeCodeRegex.IsMatch(text),
                $"Product path '{relPath}' must not use unsafe code blocks.");
        }

        string vmText = File.ReadAllText(Path.Combine(modesRoot, "Mode3DViewModel.cs"));
        Assert.Contains("IWorkspaceResultAccessor", vmText, StringComparison.Ordinal);
        Assert.Contains("TryResolveEigenpair", vmText, StringComparison.Ordinal);
        Assert.Contains("ILocalizationService", vmText, StringComparison.Ordinal);

        string diText = File.ReadAllText(Path.Combine(modesRoot, "ModesServiceCollectionExtensions.cs"));
        Assert.Contains("AddDesktopModes", diText, StringComparison.Ordinal);
        Assert.Contains("ModesCatalog.Create()", diText, StringComparison.Ordinal);
        Assert.Contains("IShellModuleViewProvider", diText, StringComparison.Ordinal);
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
