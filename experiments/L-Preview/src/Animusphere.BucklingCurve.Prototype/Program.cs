using Avalonia;

namespace Animusphere.BucklingCurve.Prototype;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--screenshots", StringComparison.OrdinalIgnoreCase))
                App.ScreenshotDirectory = Path.GetFullPath(args[i + 1]);
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
