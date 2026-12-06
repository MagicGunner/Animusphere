using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Settings;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class ShellCheck
{
    public static int Run(string output)
    {
        try
        {
            Directory.CreateDirectory(output);
            Program.BuildAvaloniaApp().SetupWithoutStarting();
            var services = new ServiceCollection();
            services.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(
                Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")));
            DesktopCompositionRoot.ConfigureServices(services);
            using var provider = services.BuildServiceProvider();
            var window = provider.GetRequiredService<MainWindow>();
            var shell = provider.GetRequiredService<ShellViewModel>();
            var language = provider.GetRequiredService<ILocalizationService>();
            window.Show();
            void Switch(bool english)
            {
                (english ? shell.SetLanguageEnCommand : shell.SetLanguageZhCnCommand).Execute(null);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                if (language.CurrentLanguage != (english ? AppLanguage.En : AppLanguage.ZhCn)
                    || !language.Audit().IsClean || shell.Editor.TryRequestSolverExecution().IsSuccess)
                    throw new InvalidOperationException("Language, catalog or solver guard");
            }
            var editor = shell.Editor;
            editor.Section.ApplySt170Command.Execute(null);
            var hash = editor.ValidateAndFreeze().FrozenSnapshot!.CanonicalInputHash;
            var dirty = shell.Workspace.IsDirty;
            foreach (var english in new[] { false, true })
            {
                Switch(english);
                if (dirty != shell.Workspace.IsDirty || editor.ValidateAndFreeze().FrozenSnapshot!.CanonicalInputHash != hash)
                    throw new InvalidOperationException("Project changed");
                var size = window.ClientSize;
                using var image = new RenderTargetBitmap(new PixelSize((int)size.Width, (int)size.Height));
                image.Render(window);
                image.Save(Path.Combine(output, english ? "en.png" : "zh.png"), new PngBitmapEncoderOptions());
            }
            editor.Section.ThicknessText = "-";
            dirty = shell.Workspace.IsDirty;
            Switch(false);
            if (editor.Section.ThicknessText != "-" || editor.IsInputValid || dirty != shell.Workspace.IsDirty)
                throw new InvalidOperationException("Draft changed");
            window.Hide();
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
