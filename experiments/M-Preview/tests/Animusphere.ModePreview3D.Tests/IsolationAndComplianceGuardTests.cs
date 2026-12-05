using System.Reflection;
using Animusphere.ModePreview3D.App;
using Animusphere.ModePreview3D.Controls;
using Xunit;

namespace Animusphere.ModePreview3D.Tests;

/// <summary>
/// Enforces M-Preview scope &amp; governance boundaries:
/// 1. No dependency on production Animusphere.Desktop (main window untouched).
/// 2. No unauthorized external 3D engine introduced.
/// 3. No invocation of unaccepted G-R or G2 production solvers (Animusphere.Cufsm.Numerics).
/// </summary>
public sealed class IsolationAndComplianceGuardTests
{
    private static readonly string[] ForbiddenAssemblies =
    [
        "Animusphere.Desktop",
        "Silk.NET",
        "Veldrid",
        "OpenTK",
        "HelixToolkit",
        "SharpDX",
        "Vortice",
        "AssimpNet"
    ];

    private static readonly string[] ForbiddenSolverTokens =
    [
        "Animusphere.Cufsm.Numerics",
        "ReciprocalEigenSolver",
        "RefinedEigenSolver",
        "ExactInertia"
    ];

    [Fact]
    public void PreviewAssemblies_DoNotReferenceDesktopOrUnauthorized3DEngines()
    {
        Assembly[] assemblies =
        [
            typeof(BucklingModeViewport3D).Assembly,
            typeof(MainWindow).Assembly
        ];

        foreach (Assembly asm in assemblies)
        {
            string[] refNames = asm.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToArray();
            foreach (string forbidden in ForbiddenAssemblies)
            {
                Assert.DoesNotContain(refNames, r => r.StartsWith(forbidden, StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    [Fact]
    public void PreviewSourceFiles_NeverReferenceUnacceptedNumericsSolvers()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? previewSrcDir = null;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "experiments", "M-Preview", "src");
            if (Directory.Exists(candidate))
            {
                previewSrcDir = candidate;
                break;
            }

            dir = dir.Parent;
        }

        Assert.NotNull(previewSrcDir);
        string[] csFiles = Directory.GetFiles(previewSrcDir!, "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(csFiles);

        foreach (string file in csFiles)
        {
            string text = File.ReadAllText(file);
            foreach (string forbidden in ForbiddenSolverTokens)
            {
                Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
            }
        }
    }
}
