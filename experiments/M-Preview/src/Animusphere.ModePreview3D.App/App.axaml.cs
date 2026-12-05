using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Animusphere.ModePreview3D.App.Benchmarking;

namespace Animusphere.ModePreview3D.App;

public sealed partial class App : Application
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
                        await UiVerificationRunner.RunLiveUiVerificationAsync(mainWindow, verifyConfig);
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"[M-Preview UI Verify] ERROR: {ex}");
                        Environment.ExitCode = 1;
                    }
                    finally
                    {
                        desktop.Shutdown(Environment.ExitCode);
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
