using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Curves.Views;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Editor.Views;
using Animusphere.Desktop.Modes;
using Animusphere.Desktop.Modes.Views;
using Animusphere.Desktop.Shell;
using Animusphere.Desktop.Shell.Settings;
using Animusphere.Desktop.Shell.Views;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

/// <summary>
/// Full real-window UI redesign verification harness:
/// validates customizable toolbar persistence, responsive sizes, numerical consistency on Octagon B/C/F,
/// mesh editing undo/redo, exports, and renders all acceptance screenshots from the live desktop app.
/// </summary>
internal static class UiRedesignCheck
{
    private sealed class AutoDiscardDirtyPrompt : IDirtyProjectPrompt
    {
        public Task<DirtyProjectDecision> ConfirmAsync(
            DirtyProjectPromptRequest request,
            CancellationToken cancellationToken = default)
            => Task.FromResult(DirtyProjectDecision.Discard);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height, IntPtr hdcSrc, int xSrc, int ySrc, int rop);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, byte[] lpvBits, ref BITMAPINFO lpbi, uint uUsage);

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
    }

    private static bool TryCaptureScreenRegionPng(Window target, string outputPath)
    {
        if (!OperatingSystem.IsWindows()) return false;
        double scale = target.RenderScaling > 0 ? target.RenderScaling : 1.0;
        int x = target.Position.X;
        int y = target.Position.Y;
        int w = Math.Max(64, (int)Math.Round(target.ClientSize.Width * scale));
        int h = Math.Max(64, (int)Math.Round(target.ClientSize.Height * scale));

        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return false;
        IntPtr memDc = IntPtr.Zero;
        IntPtr bmp = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;
        try
        {
            memDc = CreateCompatibleDC(screenDc);
            bmp = CreateCompatibleBitmap(screenDc, w, h);
            oldObj = SelectObject(memDc, bmp);
            const int srccopy = 0x00CC0020;
            if (!BitBlt(memDc, 0, 0, w, h, screenDc, x, y, srccopy)) return false;

            var bi = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = w,
                    biHeight = -h, // top-down BGRA
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0
                }
            };
            byte[] pixels = new byte[w * h * 4];
            if (GetDIBits(memDc, bmp, 0, (uint)h, pixels, ref bi, 0) == 0) return false;
            // Ensure opaque alpha for PNG
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;

            using var wb = new WriteableBitmap(new PixelSize(w, h), new Vector(96 * scale, 96 * scale), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (ILockedFramebuffer fb = wb.Lock())
            {
                Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
            }
            wb.Save(outputPath, new PngBitmapEncoderOptions());
            return true;
        }
        finally
        {
            if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldObj);
            if (bmp != IntPtr.Zero) DeleteObject(bmp);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("UI Redesign Check failed: " + message);
    }

    public static int Run(string outputDir, string examplesDir)
    {
        try
        {
            Program.BuildAvaloniaApp().SetupWithoutStarting();
            Task work = VerifyAsync(Path.GetFullPath(outputDir), Path.GetFullPath(examplesDir));
            var frame = new DispatcherFrame();
            _ = work.ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
            work.GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory(outputDir);
            File.WriteAllText(Path.Combine(outputDir, "failure.txt"), ex.ToString());
            return 1;
        }
    }

    private static async Task VerifyAsync(string outputDir, string examplesDir)
    {
        Directory.CreateDirectory(outputDir);
        string temp = Directory.CreateTempSubdirectory("Animusphere-ui-check-").FullName;
        string uiPrefsPath = Path.Combine(temp, "ui-preferences.json");
        string settingsPath = Path.Combine(temp, "shell-settings.json");

        // 1. Verify Toolbar & Layout Persistence Round-Trip across separate ViewModel instances
        var prefStore = new JsonUiPreferencesStore(uiPrefsPath);
        ToolbarConfiguration customTb = ToolbarConfiguration.CreateDefault() with
        {
            DisplayMode = ToolbarDisplayMode.IconAndText,
            IconSize = ToolbarIconSize.Compact
        };
        customTb.GroupVisibility[ToolbarGroupId.Result] = false;
        customTb.Entries.Insert(1, ToolbarEntryConfig.Separator());
        Require(prefStore.Save(new UiPreferencesSnapshot(customTb, WorkspaceLayoutSettings.Default with
        {
            EditorLeftPanelWidth = 340,
            IsEditorRightPanelVisible = false
        })), "Save UI preferences");

        UiPreferencesSnapshot reloaded = prefStore.Load();
        Require(reloaded.Toolbar.DisplayMode == ToolbarDisplayMode.IconAndText, "Restore toolbar DisplayMode");
        Require(reloaded.Toolbar.IconSize == ToolbarIconSize.Compact, "Restore toolbar IconSize");
        Require(reloaded.Toolbar.GroupVisibility[ToolbarGroupId.Result] == false, "Restore toolbar group visibility");
        Require(reloaded.Toolbar.Entries[1].IsSeparator, "Restore toolbar separator order");
        Require(Math.Abs(reloaded.Layout.EditorLeftPanelWidth - 340) < 1e-6 && !reloaded.Layout.IsEditorRightPanelVisible,
            "Restore layout width & panel visibility");

        // Reset back to clean default for live UI screenshots
        Require(prefStore.Save(new UiPreferencesSnapshot(ToolbarConfiguration.CreateDefault(), WorkspaceLayoutSettings.Default)),
            "Reset default UI preferences");

        // 2. Build live Desktop host with isolated settings
        var services = new ServiceCollection();
        services.AddSingleton<IShellSettingsStore>(new JsonShellSettingsStore(settingsPath));
        services.AddSingleton<IUiPreferencesStore>(prefStore);
        services.AddSingleton<IDirtyProjectPrompt>(new AutoDiscardDirtyPrompt());
        DesktopCompositionRoot.ConfigureServices(services);
        services.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = temp });
        using ServiceProvider provider = services.BuildServiceProvider();

        var shell = provider.GetRequiredService<ShellViewModel>();
        var workspace = shell.Workspace;
        var win = provider.GetRequiredService<MainWindow>();
        win.WindowStartupLocation = WindowStartupLocation.Manual;
        win.Position = new PixelPoint(40, 40);
        win.Width = 1360;
        win.Height = 840;
        win.Topmost = true;
        win.Show();
        win.Activate();

        async Task SettleAsync(int delayMs = 80)
        {
            await Task.Delay(delayMs);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                win.UpdateLayout();
            }, DispatcherPriority.Background);
            await Task.Delay(40);
        }

        async Task CaptureWindowAsync(Window target, string fileName)
        {
            await Dispatcher.UIThread.InvokeAsync(target.UpdateLayout, DispatcherPriority.Background);
            await Task.Delay(40);
            int w = Math.Max(64, (int)Math.Round(target.ClientSize.Width));
            int h = Math.Max(64, (int)Math.Round(target.ClientSize.Height));
            using var rtb = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
            rtb.Render(target);
            rtb.Save(Path.Combine(outputDir, fileName), new PngBitmapEncoderOptions());
        }

        // Open Octagon-B for primary screenshots
        string pathB = Path.Combine(examplesDir, "Octagon-B.animusphere");
        string pathC = Path.Combine(examplesDir, "Octagon-C.animusphere");
        string pathF = Path.Combine(examplesDir, "Octagon-F.animusphere");
        Require(File.Exists(pathB) && File.Exists(pathC) && File.Exists(pathF),
            $"Missing RC1 Octagon examples in '{examplesDir}'");

        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        await shell.SetThemeLightCommand.ExecuteAsync();
        Require((await workspace.OpenProjectAsync(pathB)).IsSuccess, "Open Octagon-B");
        await SettleAsync(120);

        // Screenshot 1: Light Theme Main Interface (Regular Octagon B)
        await CaptureWindowAsync(win, "01-light-main.png");

        // Screenshot 2: Dark Theme Main Interface (Regular Octagon B)
        await shell.SetThemeDarkCommand.ExecuteAsync();
        await SettleAsync(120);
        await CaptureWindowAsync(win, "02-dark-main.png");
        await CaptureWindowAsync(win, "06-octagon-regular.png");

        // Screenshot 3: Titlebar & Expanded Main Menu (uses live screen capture to include native popup!)
        var shellView = (ShellWorkspaceView)win.Content!;
        Menu? mainMenu = shellView.GetLogicalDescendants().OfType<Menu>().FirstOrDefault();
        if (mainMenu?.Items.OfType<MenuItem>().FirstOrDefault() is { } fileMenu)
        {
            win.Activate();
            fileMenu.IsSubMenuOpen = true;
            await SettleAsync(220);
            string menuPath = Path.Combine(outputDir, "03-titlebar-menu.png");
            if (!TryCaptureScreenRegionPng(win, menuPath))
                await CaptureWindowAsync(win, "03-titlebar-menu.png");
            fileMenu.IsSubMenuOpen = false;
            await SettleAsync(80);
        }

        // Screenshot 4: Customize Toolbar Dialog
        var customizeDlg = new ToolbarCustomizeWindow(shell.ToolbarConfiguration, shell.IsEnglish);
        customizeDlg.Show(win);
        await SettleAsync(100);
        await CaptureWindowAsync(customizeDlg, "04-toolbar-customize.png");
        customizeDlg.Close();
        await SettleAsync(60);

        // Screenshot 5: Hover ToolTip on Toolbar Icon Button (live screen capture includes native ToolTip popup!)
        StackPanel? tbPanel = shellView.FindControl<StackPanel>("ToolbarItemsPanel");
        Button? targetTbBtn = tbPanel?.Children.OfType<Button>().Skip(2).FirstOrDefault();
        if (targetTbBtn is not null)
        {
            win.Activate();
            ToolTip.SetIsOpen(targetTbBtn, true);
            await SettleAsync(240);
            string tipPath = Path.Combine(outputDir, "05-tooltip-hover.png");
            if (!TryCaptureScreenRegionPng(win, tipPath))
                await CaptureWindowAsync(win, "05-tooltip-hover.png");
            ToolTip.SetIsOpen(targetTbBtn, false);
            await SettleAsync(60);
        }
        win.Topmost = false;

        // Verify Mesh Edit (+1, Undo, Redo, Restore) & 256-order refusal
        shell.Editor.IsMeshEditing = true;
        int baseStrips = shell.Editor.ActiveStripCount;
        shell.Editor.AdjustMeshSubdivision(1, +1);
        Require(shell.Editor.ActiveStripCount > baseStrips, "Mesh edit +1 increases strips");
        Require(shell.Editor.UndoMeshEditCommand.CanExecute(null), "Mesh undo enabled");
        shell.Editor.UndoMeshEditCommand.Execute(null);
        Require(shell.Editor.ActiveStripCount == baseStrips, "Mesh undo restores count");
        shell.Editor.RedoMeshEditCommand.Execute(null);
        Require(shell.Editor.ActiveStripCount > baseStrips, "Mesh redo re-applies count");
        shell.Editor.RestoreMeshDefaultsCommand.Execute(null);
        Require(shell.Editor.ActiveStripCount == baseStrips, "Mesh restore returns default count");
        shell.Editor.IsMeshEditing = false;

        shell.Editor.Section.StraightSubdivisionsText = "6";
        Require(shell.Editor.IsMatrixOrderExceeded && !shell.Editor.InternalAnalysis.CanRunInternalAnalysis,
            "256-DOF order limit refused");
        shell.Editor.Section.StraightSubdivisionsText = "4";
        Require(!shell.Editor.IsMatrixOrderExceeded && shell.Editor.InternalAnalysis.CanRunInternalAnalysis,
            "192-DOF restored");

        // Responsive Window Size Verification (1280x720, 1366x768, 1600x900) + narrow overflow test
        var responsiveChecks = new List<object>();
        foreach (var (rw, rh) in new[] { (980, 680), (1280, 720), (1366, 768), (1600, 900) })
        {
            win.Width = rw;
            win.Height = rh;
            await SettleAsync(90);
            Button? overflowBtn = shellView.FindControl<Button>("ToolbarOverflowButton");
            responsiveChecks.Add(new { width = rw, height = rh, overflowVisible = overflowBtn?.IsVisible == true });
        }

        win.Width = 1360;
        win.Height = 840;
        await SettleAsync(100);

        // Numerical Consistency Verification on Octagon B, C, F
        var consistencyRecords = new List<object>();

        async Task<AnalysisResult> SolveAndRecordAsync(string label, string projectPath)
        {
            Require((await workspace.OpenProjectAsync(projectPath)).IsSuccess, $"Open {label}");
            await SettleAsync(80);
            var input = shell.Editor.ValidateAndFreeze().FrozenSnapshot!.AnalysisInput;
            var sw = Stopwatch.StartNew();
            ExecutionStatus status = await shell.Editor.InternalAnalysis.RunInternalAnalysisAsync();
            sw.Stop();
            Require(status == ExecutionStatus.Completed && workspace.HasCurrentUsableResult, $"Solve {label}: {status}");
            AnalysisResult res = workspace.ActiveResult!.AnalysisResult!;
            int certifiedPts = res.Points.Count(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes);
            int totalModes = res.Points.Sum(p => p.Modes.Count);
            var minPt = res.Points
                .Where(p => p.BucklingStatus == FsmBucklingPointStatus.CertifiedModes && p.Modes.Count > 0)
                .OrderBy(p => p.Modes[0].LoadFactorLambda)
                .First();
            BucklingMode minMode = minPt.Modes[0];

            consistencyRecords.Add(new
            {
                project = label,
                order = input.Mesh.Nodes.Count * 4,
                inputHash = input.InputHash,
                certifiedPoints = certifiedPts,
                totalPoints = res.Points.Count,
                totalModes,
                elapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 3),
                lowestHalfWaveMm = Math.Round(minPt.LengthMm, 3),
                lowestLambda = Math.Round(minMode.LoadFactorLambda, 5),
                criticalAxialForceN = Math.Round(minMode.CriticalAxialForceN, 2),
                criticalMomentXMxKnm = Math.Round(minMode.CriticalMomentXMxNmm / 1_000_000.0, 5),
                criticalMomentZMzKnm = Math.Round(minMode.CriticalMomentZMzNmm / 1_000_000.0, 5)
            });
            return res;
        }

        // Solve C first, then F (capture Chamfered + Loading + English), then B (capture Curve + 3D + Details)
        _ = await SolveAndRecordAsync("Octagon-C", pathC);

        // Open & inspect Octagon-F (Chamfered Octagonal Tube, Tension+Bending)
        _ = await SolveAndRecordAsync("Octagon-F", pathF);
        await shell.ShowEditorCommand.ExecuteAsync();
        await SettleAsync(100);
        // Screenshot 7: Chamfered Octagonal Tube editing view
        await CaptureWindowAsync(win, "07-octagon-chamfered.png");

        // Screenshot 8: Material & Loading tab with live stress preview on canvas
        shell.Editor.ShowStressPreview = true;
        if (shell.ActiveHostedControl is EditorWorkspaceView edView)
        {
            TabControl? leftTabs = edView.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
            if (leftTabs is not null) leftTabs.SelectedIndex = 1;
            TabControl? rightTabs = edView.GetLogicalDescendants().OfType<TabControl>().Skip(1).FirstOrDefault();
            if (rightTabs is not null) rightTabs.SelectedIndex = 2; // Properties tab!
        }
        await SettleAsync(100);
        await CaptureWindowAsync(win, "08-loading-analysis.png");

        // Screenshot 12: English UI on Octagon-F
        if (shell.ActiveHostedControl is EditorWorkspaceView edViewEn)
        {
            TabControl? leftTabs = edViewEn.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
            if (leftTabs is not null) leftTabs.SelectedIndex = 0;
        }
        shell.Editor.ShowStressPreview = false;
        await shell.SetLanguageEnCommand.ExecuteAsync();
        await SettleAsync(120);
        await CaptureWindowAsync(win, "12-english-ui.png");

        // Switch back to Chinese and solve Octagon-B for Curve, 3D Mode, and Calculation Details screenshots
        await shell.SetLanguageZhCnCommand.ExecuteAsync();
        _ = await SolveAndRecordAsync("Octagon-B", pathB);

        // Screenshot 9: Buckling Curve (Dark & Light)
        await shell.ShowCurvesCommand.ExecuteAsync();
        var curvesView = (CurvesWorkspaceView)shell.ActiveHostedControl!;
        var curvesVm = (CurveWorkspaceViewModel)curvesView.DataContext!;
        Require(curvesVm.TrySelectByOriginalIndices(2, 1), "Select point on Octagon-B curve");
        await SettleAsync(120);
        await CaptureWindowAsync(win, "09-buckling-curve-dark.png");

        // Test CSV, JSON, PNG exports on solved Octagon-B
        Require(curvesView.ExportCsvTo(Path.Combine(temp, "octagon-b.csv")), "Export curve CSV");
        Require(curvesView.ExportJsonTo(Path.Combine(temp, "octagon-b.json")), "Export curve JSON");
        Require(curvesView.ExportPngTo(Path.Combine(temp, "octagon-b-curve.png")), "Export curve PNG");

        await shell.SetThemeLightCommand.ExecuteAsync();
        await SettleAsync(120);
        await CaptureWindowAsync(win, "09b-buckling-curve-light.png");

        // Screenshot 10: 3D Buckling Mode (Light & Dark)
        await shell.ShowMode3DCommand.ExecuteAsync();
        var modeView = (Mode3DWorkspaceView)shell.ActiveHostedControl!;
        var modeVm = (Mode3DViewModel)modeView.DataContext!;
        modeVm.SynchronizeFromWorkspace();
        modeVm.DeformationScale = 1.15;
        await SettleAsync(140);
        await CaptureWindowAsync(win, "10b-mode3d-light.png");

        await shell.SetThemeDarkCommand.ExecuteAsync();
        await SettleAsync(140);
        await CaptureWindowAsync(win, "10-mode3d-dark.png");
        Require(File.Exists(modeView.ExportViewportPng(temp)), "Export 3D viewport PNG");

        // Test Prev/Next Mode stepping in 3D view
        int initialModeNum = workspace.ActiveSelection!.OriginalModeNumber;
        if (modeVm.CanStepNextMode)
        {
            modeVm.StepMode(+1);
            await SettleAsync(80);
            Require(workspace.ActiveSelection!.OriginalModeNumber == initialModeNum + 1, "Next mode step works");
            modeVm.StepMode(-1);
            await SettleAsync(80);
            Require(workspace.ActiveSelection!.OriginalModeNumber == initialModeNum, "Previous mode step works");
        }

        // Screenshot 11: Calculation Details Window
        var detailsDlg = new CalculationDetailsWindow(shell);
        detailsDlg.Show(win);
        await SettleAsync(100);
        await CaptureWindowAsync(detailsDlg, "11-calculation-details.png");
        detailsDlg.Close();

        // Save summary JSON
        string summaryJson = JsonSerializer.Serialize(new
        {
            verifiedAtUtc = DateTimeOffset.UtcNow,
            toolbarPersistenceRoundTrip = "Passed",
            meshEditUndoRedoRestore = "Passed",
            orderLimitRefusal256 = "Passed",
            exportsCsvJsonPngModePng = "Passed",
            responsiveChecks,
            numericalConsistency = consistencyRecords
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(outputDir, "ui-redesign-verification.json"), summaryJson);

        win.Hide();
    }
}
