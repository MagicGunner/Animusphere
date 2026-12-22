using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Animusphere.Cufsm.Tests.UiRedesign;

/// <summary>
/// Headless static and structural regression tests for the V1.1 UI Redesign:
/// verifies unified theme design tokens, offline vector icon catalog, custom titlebar integration,
/// customizable persistent toolbar infrastructure, rich tooltips, bilingual shell catalog parity,
/// compiled XAML bindings, and absence of R&amp;D debug clutter on primary workspace surfaces.
/// </summary>
public sealed class UiRedesignRegressionTests
{
    [Fact]
    public void DesignSystemAndIconCatalog_ExistAndDefineLightAndDarkTokensAndOfflineIcons()
    {
        string desktopRoot = LocateDesktopRoot();

        string tokensPath = Path.Combine(desktopRoot, "Themes", "DesignTokens.axaml");
        string iconsPath = Path.Combine(desktopRoot, "Themes", "Icons.axaml");
        string stylesPath = Path.Combine(desktopRoot, "Themes", "ControlStyles.axaml");
        string appPath = Path.Combine(desktopRoot, "Bootstrap", "App.axaml");

        Assert.True(File.Exists(tokensPath), "Missing Themes/DesignTokens.axaml");
        Assert.True(File.Exists(iconsPath), "Missing Themes/Icons.axaml");
        Assert.True(File.Exists(stylesPath), "Missing Themes/ControlStyles.axaml");

        string tokensText = File.ReadAllText(tokensPath);
        Assert.Contains("x:Key=\"Light\"", tokensText, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"Dark\"", tokensText, StringComparison.Ordinal);
        foreach (string brush in new[] { "AppChromeBrush", "ToolbarBgBrush", "WorkspaceBgBrush", "PanelBgBrush", "SurfaceBgBrush", "AccentBrush", "SuccessBrush", "WarningBrush", "DangerBrush", "StatusBarBgBrush" })
        {
            Assert.Contains($"x:Key=\"{brush}\"", tokensText, StringComparison.Ordinal);
        }

        string iconsText = File.ReadAllText(iconsPath);
        XDocument iconsDoc = XDocument.Load(iconsPath);
        int geometryCount = iconsDoc.Descendants().Count(e => e.Name.LocalName == "StreamGeometry");
        Assert.True(geometryCount >= 40, $"Expected at least 40 offline vector icons; found {geometryCount}.");
        Assert.DoesNotContain("http://", iconsText.Replace("https://github.com/avaloniaui", "").Replace("http://schemas.microsoft.com/winfx/2006/xaml", ""), StringComparison.OrdinalIgnoreCase);

        string appText = File.ReadAllText(appPath);
        Assert.Contains("Themes/DesignTokens.axaml", appText, StringComparison.Ordinal);
        Assert.Contains("Themes/Icons.axaml", appText, StringComparison.Ordinal);
        Assert.Contains("Themes/ControlStyles.axaml", appText, StringComparison.Ordinal);
    }

    [Fact]
    public void CustomTitleBarAndMenus_AreIntegratedInMainWindowAndShell()
    {
        string desktopRoot = LocateDesktopRoot();

        string mainWinXaml = File.ReadAllText(Path.Combine(desktopRoot, "Bootstrap", "MainWindow.axaml"));
        Assert.Contains("ExtendClientAreaToDecorationsHint=\"True\"", mainWinXaml, StringComparison.Ordinal);
        Assert.Contains("ExtendClientAreaTitleBarHeightHint=", mainWinXaml, StringComparison.Ordinal);

        string shellXaml = File.ReadAllText(Path.Combine(desktopRoot, "Shell", "Views", "ShellWorkspaceView.axaml"));
        Assert.Contains("Classes=\"TitleBarMenu\"", shellXaml, StringComparison.Ordinal);
        Assert.Contains("MinimizeButton", shellXaml, StringComparison.Ordinal);
        Assert.Contains("MaxRestoreButton", shellXaml, StringComparison.Ordinal);
        Assert.Contains("CloseButton", shellXaml, StringComparison.Ordinal);
        Assert.Contains("MenuHelpHeader", shellXaml, StringComparison.Ordinal);
        Assert.Contains("MenuToolsHeader", shellXaml, StringComparison.Ordinal);
        Assert.Contains("MenuEditHeader", shellXaml, StringComparison.Ordinal);
        Assert.Contains("AboutSoftware", shellXaml, StringComparison.Ordinal);
        Assert.Contains("OpenLogMenu", shellXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void CustomizableToolbarAndDialogs_ExistWithCompiledXamlDataTypes()
    {
        string desktopRoot = LocateDesktopRoot();

        string[] requiredFiles =
        [
            Path.Combine("Controls", "RichToolTip.cs"),
            Path.Combine("Shell", "Settings", "UiLayoutSettingsStore.cs"),
            Path.Combine("Shell", "Toolbar", "ToolbarCommandCatalog.cs"),
            Path.Combine("Shell", "Views", "ToolbarCustomizeWindow.axaml"),
            Path.Combine("Shell", "Views", "ToolbarCustomizeWindow.axaml.cs"),
            Path.Combine("Shell", "Views", "CalculationDetailsWindow.axaml"),
            Path.Combine("Shell", "Views", "CalculationDetailsWindow.axaml.cs"),
            Path.Combine("Shell", "Views", "ProjectPropertiesWindow.axaml"),
            Path.Combine("Shell", "Views", "ProjectPropertiesWindow.axaml.cs"),
            Path.Combine("Shell", "Views", "ShortcutsWindow.axaml"),
            Path.Combine("Shell", "Views", "ShortcutsWindow.axaml.cs")
        ];

        foreach (string rel in requiredFiles)
        {
            Assert.True(File.Exists(Path.Combine(desktopRoot, rel)), $"Missing UI redesign file: {rel}");
        }

        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (string axaml in Directory.GetFiles(desktopRoot, "*.axaml", SearchOption.AllDirectories))
        {
            XDocument doc = XDocument.Load(axaml);
            foreach (XElement template in doc.Descendants().Where(e => e.Name.LocalName == "DataTemplate"))
            {
                Assert.False(string.IsNullOrWhiteSpace((string?)template.Attribute(xNs + "DataType")),
                    $"DataTemplate in '{Path.GetFileName(axaml)}' must specify x:DataType.");
            }
        }
    }

    [Fact]
    public void StatusBarAndWorkspaces_DoNotExposeRawHashesOrDevBadgesOnPrimarySurface()
    {
        string desktopRoot = LocateDesktopRoot();

        string shellXaml = File.ReadAllText(Path.Combine(desktopRoot, "Shell", "Views", "ShellWorkspaceView.axaml"));
        Assert.DoesNotContain("HashStatusBarText", shellXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("StaleAsyncStatusBarText", shellXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("PreferencesStatusBarText", shellXaml, StringComparison.Ordinal);
        Assert.Contains("CleanStatusText", shellXaml, StringComparison.Ordinal);
        Assert.Contains("StatusNodesText", shellXaml, StringComparison.Ordinal);
        Assert.Contains("StatusStripsText", shellXaml, StringComparison.Ordinal);
        Assert.Contains("StatusOrderText", shellXaml, StringComparison.Ordinal);

        string editorXaml = File.ReadAllText(Path.Combine(desktopRoot, "Editor", "Views", "EditorWorkspaceView.axaml"));
        Assert.DoesNotContain("CORE · LIVE", editorXaml, StringComparison.Ordinal);

        string mode3dXaml = File.ReadAllText(Path.Combine(desktopRoot, "Modes", "Views", "Mode3DWorkspaceView.axaml"));
        Assert.DoesNotContain("TelemetrySummary", mode3dXaml, StringComparison.Ordinal);
        Assert.Contains("CompactOverlayHeadline", mode3dXaml, StringComparison.Ordinal);
        Assert.Contains("PrevModeBtn", mode3dXaml, StringComparison.Ordinal);
        Assert.Contains("NextModeBtn", mode3dXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void ShellStringResources_HasExactZhCnAndEnKeyParity()
    {
        string path = Path.Combine(LocateDesktopRoot(), "Shell", "Localization", "ShellStringResources.cs");
        string source = File.ReadAllText(path);

        int enIdx = source.IndexOf("EnStrings =", StringComparison.Ordinal);
        Assert.True(enIdx > 0);

        string zhPart = source[..enIdx];
        string enPart = source[enIdx..];

        var rx = new Regex(@"\[""([^""]+)""\]\s*=", RegexOptions.Compiled);
        var zhKeys = rx.Matches(zhPart).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var enKeys = rx.Matches(enPart).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(zhKeys);
        Assert.Equal(zhKeys.OrderBy(k => k), enKeys.OrderBy(k => k));
    }

    private static string LocateDesktopRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Animusphere.slnx")))
            {
                return Path.Combine(current.FullName, "src", "Animusphere.Desktop");
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Could not locate Animusphere.slnx.");
    }
}
