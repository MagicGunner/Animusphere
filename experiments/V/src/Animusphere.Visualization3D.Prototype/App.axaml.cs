using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Animusphere.Visualization3D.Prototype.Benchmarking;

namespace Animusphere.Visualization3D.Prototype;

public sealed class App : Application
{
    public static UiVerifyConfig? PendingUiVerify { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow();
            desktop.MainWindow = mainWindow;

            if (PendingUiVerify is { } verifyConfig)
            {
                mainWindow.Opened += async (_, _) =>
                {
                    try
                    {
                        await ScreenshotAutomation.RunLiveUiVerificationAsync(mainWindow, verifyConfig);
                        desktop.Shutdown(0);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"UI verification failed: {ex}");
                        desktop.Shutdown(1);
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
