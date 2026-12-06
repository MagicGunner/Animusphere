using System.Text.RegularExpressions;
using Xunit;

namespace Animusphere.Desktop.Localization.Tests;

internal static class SourceLocator
{
    public static string RepositoryRoot { get; } = Locate();

    public static string DesktopRoot => Path.Combine(RepositoryRoot, "src", "Animusphere.Desktop");

    private static string Locate()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Animusphere.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (Animusphere.slnx) not found above the test output.");
    }
}

public sealed class LocalizationSourceGuardTests
{
    private static string[] LocalizationSources =>
        Directory.GetFiles(Path.Combine(SourceLocator.DesktopRoot, "Localization"), "*.cs");

    [Fact]
    public void LocalizationSources_AreIndependentOfAvaloniaAndCore()
    {
        Assert.NotEmpty(LocalizationSources);
        foreach (string file in LocalizationSources)
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("Avalonia", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Animusphere.Cufsm", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LocalizationSources_NeverChangeProcessOrThreadCulture()
    {
        var forbidden = new Regex(
            @"CurrentCulture\s*=[^=]|CurrentUICulture\s*=[^=]|DefaultThreadCurrent(UI)?Culture\s*=[^=]",
            RegexOptions.CultureInvariant);
        foreach (string file in LocalizationSources)
        {
            Assert.False(forbidden.IsMatch(File.ReadAllText(file)), $"{Path.GetFileName(file)} assigns a process culture.");
        }
    }

    [Fact]
    public void LocalizationDirectory_ContainsOnlySourceFiles()
    {
        string dir = Path.Combine(SourceLocator.DesktopRoot, "Localization");
        Assert.All(Directory.GetFiles(dir, "*", SearchOption.AllDirectories), f => Assert.EndsWith(".cs", f, StringComparison.Ordinal));
    }

}
