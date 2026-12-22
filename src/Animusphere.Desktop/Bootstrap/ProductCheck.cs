using System.Text.Json;
using Animusphere.Desktop.Curves.Views;
using Animusphere.Desktop.Modes.Views;
using Animusphere.Desktop.ReferenceData;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static partial class ProductCheck
{
    private static void Require(bool condition, string step)
    {
        if (!condition) throw new InvalidOperationException(step);
    }

    public static int Run(string directory, string? projectFile = null, string suite = "main")
    {
        try
        {
            Program.BuildAvaloniaApp().SetupWithoutStarting();
            var work = Verify(Path.GetFullPath(directory), projectFile, suite);
            var frame = new DispatcherFrame();
            _ = work.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false),
                TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
            work.GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,"failure.txt"),error.ToString());
            return 1;
        }
    }

    private static async Task Verify(string directory, string? projectFile, string suite)
    {
        Directory.CreateDirectory(directory);
        var temp = Directory.CreateTempSubdirectory("Animusphere-verify-").FullName;
        var services = new ServiceCollection();
        services.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(Path.Combine(temp,"settings.json")));
        DesktopCompositionRoot.ConfigureServices(services);
        services.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = temp });
        using var provider = services.BuildServiceProvider();
        var shell = provider.GetRequiredService<ShellViewModel>();
        var w = shell.Workspace;
        var win = provider.GetRequiredService<MainWindow>();
        win.Show();
        async Task Shot(string name)
        {
            await Dispatcher.UIThread.InvokeAsync(win.UpdateLayout, DispatcherPriority.Background);
            var size = win.ClientSize;
            using var image = new RenderTargetBitmap(new PixelSize((int)size.Width,(int)size.Height));
            image.Render(win);
            image.Save(Path.Combine(directory,name+".png"),new PngBitmapEncoderOptions());
        }
        if (suite == "octagons")
        {
            await VerifyOctagons(shell, directory, Shot);
            win.Hide();
            return;
        }
        if (projectFile != null)
        {
            await VerifyBending(shell, projectFile, directory, suite, Shot);
            win.Hide();
            return;
        }
        var first = shell.Editor.ValidateAndFreeze().FrozenSnapshot!.AnalysisInput;
        Require(first.Mesh.Nodes.Count == 48 && first.Loading.CentroidalLoading is { AxialForceN: > 0, MomentXMxNmm: 0 } &&
            Cufsm.Analysis.GeneralSectionDomain.Check(first, new Experiments.G3.G3BudgetV1().MaxOrder).Count == 0,
            "Initial 192-DOF compression scan is within the verified domain");
        shell.Editor.Section.ApplySt170Command.Execute(null);
        var hash = shell.Editor.ValidateAndFreeze().FrozenSnapshot!.CanonicalInputHash;
        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        await Shot("editor-zh");
        var logMenu = ((Shell.Views.ShellWorkspaceView)win.Content!).OpenLogMenu;
        Require(logMenu.Header as string == "打开计算日志文件夹" && logMenu.IsEnabled, "Calculation log menu");
        var about = new Shell.Views.AboutWindow { DataContext = shell };
        about.Show(win);
        await Dispatcher.UIThread.InvokeAsync(about.UpdateLayout, DispatcherPriority.Background);
        Require(about.Title == "关于软件", "localized About window");
        using (var image = new RenderTargetBitmap(new PixelSize((int)about.ClientSize.Width, (int)about.ClientSize.Height)))
        {
            image.Render(about);
            image.Save(Path.Combine(directory, "about.png"), new PngBitmapEncoderOptions());
        }
        about.Close();
        await shell.InspectCapabilitiesCommand.ExecuteAsync();
        Require(!shell.CapabilityReport.IsRunnable, "shell calculation entry locked");
        await Shot("analysis-lock");
        shell.Editor.Section.ThicknessText = "-";
        await shell.SetLanguageEnCommand.ExecuteAsync();
        Require(logMenu.Header as string == "Open calculation logs", "English log menu");
        Require(shell.Editor.Section.ThicknessText=="-" && !shell.Editor.IsInputValid,"draft");
        shell.Editor.Section.ApplySt170Command.Execute(null);
        Require(hash==shell.Editor.ValidateAndFreeze().FrozenSnapshot!.CanonicalInputHash,"input hash");
        var project = Path.Combine(temp,"demo.animusphere");
        Require((await w.SaveProjectAsync(project)).IsSuccess,"save");
        Require((await w.NewProjectAsync()).IsSuccess &&
            shell.Editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput.InputHash == first.InputHash,
            "New project matches startup without silently changing a saved mesh");
        Require((await w.OpenProjectAsync(project)).IsSuccess,"open");
        Require(hash==shell.Editor.ValidateAndFreeze().FrozenSnapshot!.CanonicalInputHash,"reopen hash");
        Require((await w.StoragePort.GetRecentProjectsAsync()).Value!.Any(x=>x.FilePath==project),"recent");
        var fixture = TrustedFrozenManifestCatalog.TryLocateDefaultOfficialFixtureDirectory()!;
        Require((await w.ImportReferenceAsync(fixture)).IsSuccess,"import");
        await shell.ShowCurvesCommand.ExecuteAsync();
        var cv = (CurvesWorkspaceView)shell.ActiveHostedControl!;
        var curves = (Curves.CurveWorkspaceViewModel)cv.DataContext!;
        var ds = curves.Dataset!;
        var prov = ds.Provenance;
        var bytes=File.ReadAllBytes(Path.Combine(fixture,"shapes.bin"));
        using var curve=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixture,"curve.json")));
        var seen=new HashSet<(int,int)>();
        foreach(var series in ds.Series)
        foreach(var s in series.Samples)
        {
            int l=s.OriginalLengthIndex, m=s.OriginalModeNumber;
            Require(seen.Add((l,m)),"duplicate");
            var key=new ModeSelectionKey(prov.SourceKind,prov.DatasetId,prov.ModelId,prov.ResultDigestSha256,
                ds.LengthKind,l,m,s.ClusterOrBasisId,ds.BoundProjectVersion);
            var pair=w.TryResolveEigenpair(key).Value!;
            var lambda=curve.RootElement.GetProperty("loadFactors")[l][m-1].GetDouble();
            Require(s.LoadFactor==lambda && pair.Mode.LoadFactorLambda==lambda,"lambda");
            for(int d=0;d<76;d++)
            {
                var raw=BitConverter.ToDouble(bytes,8*(d+76*(m-1+10*l)));
                var factor=d>=38 && (d-38)%2==1 ? 1 : 25.4;
                Require(pair.Mode.RawEigenvector.Span[d]==raw*factor,"dof");
            }
        }
        Require(seen.Count==1000 && cv.IsEffectivelyEnabled,"curve scope");
        var sample=ds.Series[0].Samples[19];
        Require(curves.TrySelect(sample),"select");
        await Shot("curve-en");
        Require(cv.ExportCsvTo(Path.Combine(directory,"curve.csv")) &&
            cv.ExportJsonTo(Path.Combine(directory,"curve.json")) &&
            cv.ExportPngTo(Path.Combine(directory,"curve-export.png")),"curve export");
        await shell.ShowMode3DCommand.ExecuteAsync();
        var mv=(Mode3DWorkspaceView)shell.ActiveHostedControl!;
        var modes=(Modes.Mode3DViewModel)mv.DataContext!;
        modes.SynchronizeFromWorkspace();
        Require(modes.HasActiveScene && mv.IsEffectivelyEnabled,"mode");
        await Shot("mode-en");
        Require(File.Exists(mv.ExportViewportPng(directory)),"viewport export");
        var refFile=Path.Combine(temp,"reference.animusphere");
        var saved = await w.SaveProjectAsync(refFile);
        Require(saved.IsSuccess,string.Join(" ",saved.Diagnostics));
        var reopened = await w.OpenProjectAsync(refFile);
        Require(reopened.IsSuccess,string.Join(" ",reopened.Diagnostics));
        var restored = w.TryResolveSelectedEigenpair();
        Require(restored.IsSuccess,string.Join(" ",restored.Diagnostics));
        var k=w.ActiveSelection!;
        var wrong=new ModeSelectionKey(k.SourceKind,k.DatasetId,"wrong-model",k.ResultDigestSha256,k.LengthKind,
            k.OriginalLengthIndex,k.OriginalModeNumber,k.ClusterOrBasisId,k.ProjectVersion);
        Require(!w.TrySelectMode(wrong).IsSuccess && w.ActiveSelection is null,"wrong source");
        Require(!w.CopyReferenceToEditableProject().IsSuccess,"unrepresentable preset");
        Require((await w.NewProjectAsync()).IsSuccess,"new editable project");
        Require(!w.IsReadOnlyReference && !w.HasCurrentUsableResult && !shell.Editor.TryRequestSolverExecution().IsSuccess,"invalidate");
        win.Hide();
        File.WriteAllText(Path.Combine(directory,"verified.txt"),"1000 eigenpairs, 76000 DOFs. Product flow passed.");
    }
}
