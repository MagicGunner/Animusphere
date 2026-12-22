using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace Animusphere.Cufsm.Tests.UiRedesign;

/// <summary>
/// True behavioral regression tests that launch the real compiled Animusphere.Desktop executable
/// to verify live Avalonia controls, shortcuts, analysis fault handling, area comparison,
/// 3D PNG export error reporting, cross-process toolbar recovery, overflow execution, and en/zh layout.
/// </summary>
public sealed class UiRedesignBehaviorTests
{
    [Fact]
    public void DesktopLiveBehaviorSuite_PassesAllP1AndP2Regressions()
    {
        string repoRoot = LocateRepoRoot();
        string desktopExe = LocateBuiltDesktopExecutable(repoRoot);
        string examplesDir = LocateOctagonExamplesDir(repoRoot);
        string outDir = Directory.CreateTempSubdirectory("Animusphere-xunit-behavior-").FullName;

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = desktopExe,
                Arguments = $"--verify-ui-behavior \"{outDir}\" \"{examplesDir}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            });

            Assert.NotNull(proc);
            bool exited = proc!.WaitForExit(180_000);
            Assert.True(exited, "Desktop behavioral verification harness timed out after 180s.");

            string failureLogPath = Path.Combine(outDir, "behavior-failure.txt");
            string failureDetails = File.Exists(failureLogPath) ? File.ReadAllText(failureLogPath) : string.Empty;
            Assert.True(proc.ExitCode == 0, $"Desktop behavioral regression failed (exit {proc.ExitCode}): {failureDetails}");

            string jsonPath = Path.Combine(outDir, "ui-behavior-verification.json");
            Assert.True(File.Exists(jsonPath), "Expected ui-behavior-verification.json report.");

            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            JsonElement root = doc.RootElement;
            Assert.Equal("Passed", root.GetProperty("p1_1_deleteAndUndoRedoContextScoping").GetString());
            Assert.Equal("Passed", root.GetProperty("p1_2_failureRejectionCancelPriorStaleRetry").GetString());
            Assert.Equal("Passed", root.GetProperty("p2_1_octagonAnalyticVsMeshArea").GetProperty("status").GetString());
            Assert.Equal("Passed", root.GetProperty("p2_2_export3dAndPrefsSaveFailureFeedback").GetString());
            Assert.Equal("Passed", root.GetProperty("p2_3_customizeDialogCrossProcessOverflowAndTruncation").GetString());
        }
        finally
        {
            try { Directory.Delete(outDir, recursive: true); } catch { }
        }
    }

    private static string LocateRepoRoot()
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

        throw new InvalidOperationException("Could not locate Animusphere.slnx.");
    }

    private static string LocateBuiltDesktopExecutable(string repoRoot)
    {
        string config = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";

        string primary = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "bin", config, "net10.0", "Animusphere.Desktop.exe");
        if (File.Exists(primary)) return primary;

        string fallbackConfig = config == "Release" ? "Debug" : "Release";
        string fallback = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "bin", fallbackConfig, "net10.0", "Animusphere.Desktop.exe");
        if (File.Exists(fallback)) return fallback;

        throw new FileNotFoundException("Built Animusphere.Desktop.exe not found. Build the solution before running tests.", primary);
    }

    private static string LocateOctagonExamplesDir(string repoRoot)
    {
        string[] candidates =
        [
            Path.Combine(repoRoot, "examples"),
            @"D:\00-Code\Animusphere-Evidence\releases\Animusphere-V1.1.0-rc1-Windows-x64\examples",
            @"D:\00-Code\Animusphere-Evidence\releases\Animusphere-V1.1.0-rc2-UI-Windows-x64\examples"
        ];

        foreach (string dir in candidates)
        {
            if (File.Exists(Path.Combine(dir, "Octagon-B.animusphere")) &&
                File.Exists(Path.Combine(dir, "Octagon-F.animusphere")))
            {
                return dir;
            }
        }

        // Fall back to built-in in-memory Octagon presets when running in an isolated archive.
        return "builtin";
    }
}
