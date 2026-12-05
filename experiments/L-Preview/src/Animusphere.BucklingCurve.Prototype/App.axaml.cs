using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Animusphere.BucklingCurve.Prototype;

public sealed class App : Application
{
    /// <summary>Output folder for the non-interactive screenshot run (--screenshots &lt;dir&gt;).</summary>
    public static string? ScreenshotDirectory { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            if (ScreenshotDirectory is { } dir)
            {
                window.Opened += async (_, _) =>
                {
                    try
                    {
                        await ScreenshotAutomation.RunAsync(window, dir);
                        desktop.Shutdown(0);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"Screenshot run failed: {ex}");
                        desktop.Shutdown(1);
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
