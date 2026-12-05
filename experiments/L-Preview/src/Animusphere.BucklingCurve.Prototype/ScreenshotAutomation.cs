using Animusphere.BucklingCurve.Prototype.Model;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Animusphere.BucklingCurve.Prototype;

/// <summary>Drives the real window through several states and writes PNG screenshots of the window.</summary>
internal static class ScreenshotAutomation
{
    public static async Task RunAsync(MainWindow window, string dir)
    {
        Directory.CreateDirectory(dir);
        var plot = window.PlotControl;
        var vm = window.ViewModel;
        var ds = vm.Datasets;

        await Settle();
        Capture(window, Path.Combine(dir, "01-signature-log-x-linear-y.png"));

        // Mode 1 local minimum candidate: select it and hover for the tooltip.
        var cand = CriticalCandidateFinder.Find(ds[0]).First(c => c.ModeNumber == 1);
        plot.SelectPoint(1, cand.PointIndex);
        await Settle();
        if (plot.TryGetPointPosition(1, cand.PointIndex) is { } at)
            plot.HoverAt(at);
        await Settle();
        Capture(window, Path.Combine(dir, "02-selected-candidate-tooltip.png"));

        vm.LogY = true;
        await Settle();
        Capture(window, Path.Combine(dir, "03-log-log.png"));

        vm.LogY = false;
        await Settle();
        plot.ClearSelection();
        plot.ZoomTo(30, 400, 0.5, 2.5);
        await Settle();
        Capture(window, Path.Combine(dir, "04-zoomed.png"));

        vm.SelectedDataset = ds[2];
        await Settle();
        plot.SelectPoint(1, 12);
        await Settle();
        if (plot.TryGetPointPosition(1, 12) is { } failAt)
            plot.HoverAt(failAt);
        await Settle();
        Capture(window, Path.Combine(dir, "05-failed-missing-notconverged.png"));

        vm.SelectedDataset = ds[1];
        await Settle();
        plot.SelectPoint(1, 20);
        await Settle();
        Capture(window, Path.Combine(dir, "06-member-length.png"));

        var exported = plot.SavePng(Path.Combine(dir, "07-export-png.png"));
        Console.WriteLine($"Exported plot PNG {exported.Width}x{exported.Height}");
    }

    private static async Task Settle()
    {
        await Task.Delay(350);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Capture(MainWindow window, string path)
    {
        var size = PixelSize.FromSize(window.ClientSize, 1);
        using var rtb = new RenderTargetBitmap(size, new Vector(96, 96));
        rtb.Render(window);
        rtb.Save(path, new PngBitmapEncoderOptions());
        Console.WriteLine($"Saved {path} ({size.Width}x{size.Height})");
    }
}
