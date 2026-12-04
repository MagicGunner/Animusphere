using Avalonia;
using Animusphere.Visualization3D.Prototype.Benchmarking;

namespace Animusphere.Visualization3D.Prototype;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (HasFlag(args, "--benchmark"))
        {
            string outDir = GetArgValue(args, "--out") ?? Path.Combine(Environment.CurrentDirectory, "benchmark-results");
            int frames = int.TryParse(GetArgValue(args, "--frames"), out int f) && f > 5 ? f : 40;
            BenchmarkRunner.RunFullSuite(outDir, frames);
            return 0;
        }

        if (HasFlag(args, "--ui-verify"))
        {
            string outDir = GetArgValue(args, "--out") ?? Path.Combine(Environment.CurrentDirectory, "benchmark-results");
            string shotDir = GetArgValue(args, "--screenshots") ?? Path.Combine(Environment.CurrentDirectory, "screenshots");
            App.PendingUiVerify = new UiVerifyConfig(outDir, shotDir);
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static bool HasFlag(string[] args, string flag)
        => args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? GetArgValue(string[] args, string key)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }
}
