using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Curves.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Animusphere.Desktop.Curves.Plot;

/// <summary>
/// Buckling load-factor curve plot. Draws only what the dataset states and never infers a buckling mode type
/// from the curve shape; "local minimum" markers are plain curve-shape markers. All state (zoom/pan window,
/// scales, hidden series, selection) lives in <see cref="CurveWorkspaceViewModel"/>, so replacing the labels
/// (language switch) only redraws.
/// </summary>
public sealed class CurvePlotControl : Control
{
    public static readonly StyledProperty<CurveWorkspaceViewModel?> ViewModelProperty =
        AvaloniaProperty.Register<CurvePlotControl, CurveWorkspaceViewModel?>(nameof(ViewModel));

    private static readonly Color[] Palette =
    [
        Color.Parse("#1F77B4"), Color.Parse("#D62728"), Color.Parse("#2CA02C"), Color.Parse("#9467BD"),
        Color.Parse("#8C564B"), Color.Parse("#17BECF"), Color.Parse("#E377C2"), Color.Parse("#7F7F7F")
    ];

    private const double MarginLeft = 76;
    private const double MarginTop = 64;
    private const double MarginRight = 196;
    private const double MarginBottom = 60;

    private readonly List<(Rect Rect, int Mode)> _legendHits = [];
    private PlotHit? _hover;
    private Point _hoverPoint;
    private Point _pressPoint;
    private Point _lastDragPoint;
    private bool _pressed;
    private bool _dragged;
    private bool _exporting;

    static CurvePlotControl()
    {
        AffectsRender<CurvePlotControl>(ViewModelProperty);
        FocusableProperty.OverrideDefaultValue<CurvePlotControl>(true);
    }

    public CurveWorkspaceViewModel? ViewModel
    {
        get => GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static Color ColorForMode(int modeNumber) => Palette[(modeNumber - 1) % Palette.Length];

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewModelProperty)
        {
            if (change.OldValue is CurveWorkspaceViewModel old)
            {
                old.Changed -= OnViewModelChanged;
            }

            if (change.NewValue is CurveWorkspaceViewModel current)
            {
                current.Changed += OnViewModelChanged;
            }

            _hover = null;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (ViewModel is { } vm)
        {
            vm.Changed -= OnViewModelChanged;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (ViewModel is { } vm)
        {
            vm.Changed -= OnViewModelChanged;
            vm.Changed += OnViewModelChanged;
        }
    }

    private void OnViewModelChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            _hover = null;
            InvalidateVisual();
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                _hover = null;
                InvalidateVisual();
            });
        }
    }

    /// <summary>Control-relative position of a sample as currently drawn; null if it is not drawable.</summary>
    public Point? TryGetSamplePosition(int originalLengthIndex, int originalModeNumber)
    {
        if (ViewModel?.Dataset?.FindSample(originalLengthIndex, originalModeNumber) is not { } sample)
        {
            return null;
        }

        PlotLayout layout = ComputeLayout(Bounds.Size);
        CurveVerticalAxisKind yAxis = ViewModel.ActiveVerticalAxis;
        if (sample.IsValid)
        {
            return TryScreen(layout, sample, yAxis, out Point at) ? at : null;
        }

        return PlotView.IsPlottable(layout.View.XScale, sample.LengthMm)
            ? new Point(layout.ScreenX(sample.LengthMm), layout.StripY(originalModeNumber))
            : null;
    }

    /// <summary>Simulates pointer hover at a control-relative position (used by the screenshot harness).</summary>
    public void HoverAt(Point position)
    {
        _hoverPoint = position;
        _hover = ViewModel?.Dataset is { } ds
            ? PlotHitTester.Find(ComputeLayout(Bounds.Size), ds, ViewModel.HiddenModes, position, verticalAxis: ViewModel.ActiveVerticalAxis, signatureOnly: ViewModel.SignatureOnly)
            : null;
        InvalidateVisual();
    }

    /// <summary>Renders the control (without hover tooltip) into a PNG file. Returns the pixel size written.</summary>
    public PixelSize SavePng(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        int w = Math.Max(1, (int)Math.Round(Bounds.Width));
        int h = Math.Max(1, (int)Math.Round(Bounds.Height));
        var size = new PixelSize(w, h);
        bool previous = _exporting;
        _exporting = true;
        try
        {
            using var rtb = new RenderTargetBitmap(size, new Vector(96, 96));
            rtb.Render(this);
            rtb.Save(path, new PngBitmapEncoderOptions());
        }
        finally
        {
            _exporting = previous;
            InvalidateVisual();
        }

        return size;
    }

    private PlotLayout ComputeLayout(Size size)
    {
        var rows = new Dictionary<int, int>();
        if (ViewModel?.Dataset is { } ds)
        {
            foreach (CurveSeries s in ds.PlotSeries(ViewModel?.SignatureOnly == true))
            {
                if (s.Samples.Any(p => !p.IsValid))
                {
                    rows[s.OriginalModeNumber] = rows.Count;
                }
            }
        }

        double stripH = rows.Count * PlotLayout.StripRowHeight;
        double w = Math.Max(size.Width - MarginLeft - MarginRight, 10);
        double h = Math.Max(size.Height - MarginTop - MarginBottom - stripH, 10);
        var plot = new Rect(MarginLeft, MarginTop, w, h);
        var strip = new Rect(MarginLeft, plot.Bottom + 2, w, stripH);
        return new PlotLayout(plot, strip, ViewModel?.View ?? new PlotView(), rows);
    }

    #region Input

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (ViewModel is not { IsReady: true } vm)
        {
            return;
        }

        PlotLayout layout = ComputeLayout(Bounds.Size);
        Point pos = e.GetPosition(this);
        if (!layout.PlotRect.Contains(pos) || e.Delta.Y == 0)
        {
            return;
        }

        double factor = Math.Pow(1.2, e.Delta.Y);
        double fx = (pos.X - layout.PlotRect.X) / layout.PlotRect.Width;
        double fy = (pos.Y - layout.PlotRect.Y) / layout.PlotRect.Height;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        // Shift = Y only, Ctrl = X only, neither (or both) = both axes.
        bool zoomX = !shift || ctrl;
        bool zoomY = !ctrl || shift;
        vm.View.Zoom(factor, fx, fy, zoomX: zoomX, zoomY: zoomY);
        vm.NotifyViewChanged();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (ViewModel is not { IsReady: true } vm || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Point pos = e.GetPosition(this);
        foreach ((Rect rect, int mode) in _legendHits)
        {
            if (rect.Contains(pos))
            {
                vm.ToggleSeries(mode);
                e.Handled = true;
                return;
            }
        }

        PlotLayout layout = ComputeLayout(Bounds.Size);
        if (!layout.PlotRect.Union(layout.StripRect).Contains(pos))
        {
            return;
        }

        if (e.ClickCount >= 2)
        {
            vm.ResetView();
            e.Handled = true;
            return;
        }

        _pressed = true;
        _dragged = false;
        _pressPoint = _lastDragPoint = pos;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (ViewModel is not { IsReady: true } vm)
        {
            return;
        }

        Point pos = e.GetPosition(this);
        PlotLayout layout = ComputeLayout(Bounds.Size);
        if (_pressed)
        {
            if (!_dragged && Math.Abs(pos.X - _pressPoint.X) + Math.Abs(pos.Y - _pressPoint.Y) > 6)
            {
                _dragged = true;
            }

            if (_dragged)
            {
                vm.View.Pan((pos.X - _lastDragPoint.X) / layout.PlotRect.Width, (pos.Y - _lastDragPoint.Y) / layout.PlotRect.Height);
                _lastDragPoint = pos;
                vm.NotifyViewChanged();
            }

            return;
        }

        _hoverPoint = pos;
        PlotHit? hit = vm.Dataset is { } ds ? PlotHitTester.Find(layout, ds, vm.HiddenModes, pos, verticalAxis: vm.ActiveVerticalAxis, signatureOnly: vm.SignatureOnly) : null;
        if (!Equals(hit, _hover))
        {
            _hover = hit;
            Cursor = hit is null ? null : new Cursor(StandardCursorType.Hand);
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pressed)
        {
            return;
        }

        _pressed = false;
        e.Pointer.Capture(null);
        if (_dragged || ViewModel is not { IsReady: true } vm || vm.Dataset is not { } ds)
        {
            return;
        }

        PlotHit? hit = PlotHitTester.Find(ComputeLayout(Bounds.Size), ds, vm.HiddenModes, e.GetPosition(this), verticalAxis: vm.ActiveVerticalAxis, signatureOnly: vm.SignatureOnly);
        if (hit is not null)
        {
            vm.TrySelect(hit.Sample);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover is not null)
        {
            _hover = null;
            InvalidateVisual();
        }
    }

    #endregion

    #region Rendering

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        Size size = Bounds.Size;
        context.DrawRectangle(Brushes.White, null, new Rect(size));
        _legendHits.Clear();

        PlotLayout layout = ComputeLayout(size);
        Rect plot = layout.PlotRect;
        if (ViewModel is not { IsReady: true, Dataset: { } ds } vm)
        {
            string message = ViewModel?.AvailabilityText is { Length: > 0 } text
                ? text
                : (ViewModel?.Labels.Text(CurveKeys.PlotNoDataset) ?? "—");
            DrawText(context, message, 14, Brushes.Gray, new Point(plot.X + 10, plot.Y + 10));
            return;
        }

        CurveLabels labels = vm.Labels;
        DrawHeader(context, vm, ds, plot);
        DrawGrid(context, layout, vm, ds);

        using (context.PushClip(plot))
        {
            DrawSeries(context, layout, vm, ds);
        }

        using (context.PushClip(plot.Inflate(9)))
        {
            if (vm.ShowMinima)
            {
                DrawMinima(context, layout, vm);
            }

            DrawSelection(context, layout, vm);
        }

        DrawStatusStrip(context, layout, vm, ds);
        context.DrawRectangle(null, new Pen(Brushes.Black, 1), plot);
        DrawLegend(context, layout, vm, ds, labels);
        if (!_exporting)
        {
            DrawTooltip(context, vm, ds);
        }
    }

    private static void DrawHeader(DrawingContext ctx, CurveWorkspaceViewModel vm, CurveDataset ds, Rect plot)
    {
        CurveLabels labels = vm.Labels;
        DrawText(ctx, labels.Title + " — " + labels.LengthKindName(ds.LengthKind), 13, Brushes.Black, new Point(plot.X, 6), bold: true);
        string banner = ds.IsSynthetic
            ? labels.Text(CurveKeys.BannerSynthetic)
            : labels.SourceKindName(ds.Provenance.SourceKind);
        if (!ds.IsSynthetic && ds.Provenance.UnderlyingFrozenSourceKind is { } underlying)
        {
            banner += $" ({labels.SourceKindName(underlying)})";
        }
        if (!string.IsNullOrWhiteSpace(ds.Provenance.ImportChannel))
        {
            banner += $" [{ds.Provenance.ImportChannel}]";
        }

        string shortDigest = ds.Identity.ResultDigestSha256.Length <= 12
            ? ds.Identity.ResultDigestSha256
            : ds.Identity.ResultDigestSha256[..12];
        string line = $"{banner} · {ds.Identity.DatasetId} · {ds.Identity.ModelId} · sha256:{shortDigest} · {labels.Text(CurveKeys.UnitsFixed)} · {labels.Text(CurveKeys.PlotHeaderUnclassified)}";
        using (ctx.PushClip(new Rect(plot.X, 22, Math.Max(plot.Width + MarginRight - 16, 40), 18)))
        {
            DrawText(ctx, line, 10.5, ds.IsSynthetic ? Brushes.Firebrick : Brushes.DimGray, new Point(plot.X, 24), bold: ds.IsSynthetic);
        }
    }

    private static void DrawGrid(DrawingContext ctx, PlotLayout layout, CurveWorkspaceViewModel vm, CurveDataset ds)
    {
        CurveLabels labels = vm.Labels;
        Rect plot = layout.PlotRect;
        var major = new Pen(new SolidColorBrush(Color.Parse("#C8C8C8")), 1);
        var minor = new Pen(new SolidColorBrush(Color.Parse("#E8E8E8")), 1);
        PlotView v = layout.View;

        using (ctx.PushClip(plot))
        {
            foreach (AxisTick t in AxisTicks.Generate(v.XScale, v.TXMin, v.TXMax, 8))
            {
                double x = layout.ScreenX(t.Value);
                ctx.DrawLine(t.IsMajor ? major : minor, new Point(x, plot.Top), new Point(x, plot.Bottom));
            }

            foreach (AxisTick t in AxisTicks.Generate(v.YScale, v.TYMin, v.TYMax, 6))
            {
                double y = v.MapY(t.Value, plot.Y, plot.Height);
                ctx.DrawLine(t.IsMajor ? major : minor, new Point(plot.Left, y), new Point(plot.Right, y));
            }
        }

        double labelY = layout.StripRect.Bottom + 3;
        foreach (AxisTick t in AxisTicks.Generate(v.XScale, v.TXMin, v.TXMax, 8).Where(t => t.IsMajor))
        {
            double x = layout.ScreenX(t.Value);
            if (x < plot.Left - 1 || x > plot.Right + 1)
            {
                continue;
            }

            FormattedText ft = MakeText(t.Label!, 11, Brushes.Black);
            ctx.DrawText(ft, new Point(x - ft.Width / 2, labelY));
        }

        foreach (AxisTick t in AxisTicks.Generate(v.YScale, v.TYMin, v.TYMax, 6).Where(t => t.IsMajor))
        {
            double y = v.MapY(t.Value, plot.Y, plot.Height);
            if (y < plot.Top - 1 || y > plot.Bottom + 1)
            {
                continue;
            }

            FormattedText ft = MakeText(t.Label!, 11, Brushes.Black);
            ctx.DrawText(ft, new Point(plot.Left - 6 - ft.Width, y - ft.Height / 2));
        }

        string xTitle = labels.AxisTitle(ds.LengthKind) + "  " + labels.Text(vm.LogX ? CurveKeys.AxisLog : CurveKeys.AxisLinear);
        FormattedText xt = MakeText(xTitle, 12, Brushes.Black, bold: true);
        ctx.DrawText(xt, new Point(plot.X + plot.Width / 2 - xt.Width / 2, labelY + 17));

        string yTitle = labels.VerticalAxisTitle(vm.ActiveVerticalAxis) + "  " + labels.Text(vm.LogY ? CurveKeys.AxisLog : CurveKeys.AxisLinear);
        FormattedText yt = MakeText(yTitle, 11.5, Brushes.Black, bold: true);
        ctx.DrawText(yt, new Point(plot.Right - yt.Width, plot.Y - 19));
    }

    private static void DrawSeries(DrawingContext ctx, PlotLayout layout, CurveWorkspaceViewModel vm, CurveDataset ds)
    {
        int? selectedMode = vm.SelectedSample?.OriginalModeNumber;
        foreach (CurveSeries s in ds.PlotSeries(vm.SignatureOnly))
        {
            if (!s.IsSignature && vm.HiddenModes.Contains(s.OriginalModeNumber))
            {
                continue;
            }

            Color color = ColorForMode(s.OriginalModeNumber);
            var pen = new Pen(new SolidColorBrush(color), selectedMode == s.OriginalModeNumber ? 3.2 : 1.8, lineJoin: PenLineJoin.Round);
            var fill = new SolidColorBrush(color);
            IReadOnlyList<CurveSample> pts = s.Samples;
            for (int i = 0; i < pts.Count; i++)
            {
                if (!TryScreen(layout, pts[i], vm.ActiveVerticalAxis, out Point a))
                {
                    continue;
                }

                // Only consecutive original indices are joined; an invalid, skipped, or missing sample breaks the line.
                if (i + 1 < pts.Count
                    && pts[i + 1].OriginalLengthIndex == pts[i].OriginalLengthIndex + 1
                    && TryScreen(layout, pts[i + 1], vm.ActiveVerticalAxis, out Point b))
                {
                    ctx.DrawLine(pen, a, b);
                }

                if (vm.ShowMarkers)
                {
                    ctx.DrawEllipse(fill, null, a, 2.6, 2.6);
                }
            }
        }
    }

    private static bool TryScreen(PlotLayout layout, CurveSample p, CurveVerticalAxisKind verticalAxis, out Point screen)
    {
        screen = default;
        if (!p.IsValid)
        {
            return false;
        }

        if (p.GetPlottedY(verticalAxis) is not { } y)
        {
            return false;
        }

        if (!PlotView.IsPlottable(layout.View.XScale, p.LengthMm) || !PlotView.IsPlottable(layout.View.YScale, y))
        {
            return false;
        }

        screen = layout.ToScreen(p.LengthMm, y);
        return true;
    }

    private static void DrawMinima(DrawingContext ctx, PlotLayout layout, CurveWorkspaceViewModel vm)
    {
        Rect visibleBounds = layout.PlotRect.Inflate(1);
        var interiorPen = new Pen(Brushes.DarkOrange, 2);
        if (vm.HasLongWavelengthTrace)
        {
            foreach (CurveLongWavelengthMinimumItem m in vm.LongWavelengthInteriorMinima)
            {
                if (!m.IsValidContractRecord
                    || m.PlottedY is not { } y
                    || (!vm.SignatureOnly && vm.HiddenModes.Contains(m.OriginalModeNumber))
                    || !PlotView.IsPlottable(layout.View.XScale, m.LengthMm)
                    || !PlotView.IsPlottable(layout.View.YScale, y))
                {
                    continue;
                }

                Point at = layout.ToScreen(m.LengthMm, y);
                if (visibleBounds.Contains(at))
                {
                    ctx.DrawGeometry(Brushes.White, interiorPen, Diamond(at, 7));
                }
            }

            var boundaryFill = new SolidColorBrush(Color.Parse("#CCFBF1"));
            var boundaryPen = new Pen(new SolidColorBrush(Color.Parse("#0F766E")), 2);
            foreach (CurveLongWavelengthMinimumItem m in vm.LongWavelengthBoundaryMinima)
            {
                if (!m.IsValidContractRecord
                    || m.PlottedY is not { } y
                    || (!vm.SignatureOnly && vm.HiddenModes.Contains(m.OriginalModeNumber))
                    || !PlotView.IsPlottable(layout.View.XScale, m.LengthMm)
                    || !PlotView.IsPlottable(layout.View.YScale, y))
                {
                    continue;
                }

                Point at = layout.ToScreen(m.LengthMm, y);
                if (visibleBounds.Contains(at))
                {
                    ctx.DrawGeometry(boundaryFill, boundaryPen, DownTriangle(at, 7));
                }
            }

            return;
        }

        foreach (CurveLocalMinimum m in vm.LocalMinima)
        {
            if ((!vm.SignatureOnly && vm.HiddenModes.Contains(m.OriginalModeNumber))
                || !PlotView.IsPlottable(layout.View.XScale, m.LengthMm)
                || !PlotView.IsPlottable(layout.View.YScale, m.LoadFactor))
            {
                continue;
            }

            Point at = layout.ToScreen(m.LengthMm, m.LoadFactor);
            if (visibleBounds.Contains(at))
            {
                ctx.DrawGeometry(Brushes.White, interiorPen, Diamond(at, 7));
            }
        }
    }

    private static void DrawSelection(DrawingContext ctx, PlotLayout layout, CurveWorkspaceViewModel vm)
    {
        if (vm.SelectedSample is not { } sel || (vm.SignatureOnly && vm.Dataset!.SignatureSeries.Count > 0 &&
            !vm.Dataset.SignatureSeries[0].Samples.Contains(sel)) || !TryScreen(layout, sel, vm.ActiveVerticalAxis, out Point at)
            || !layout.PlotRect.Inflate(1).Contains(at))
        {
            return;
        }

        var guide = new Pen(Brushes.Black, 1, new DashStyle([4, 3], 0));
        ctx.DrawLine(guide, new Point(layout.PlotRect.Left, at.Y), new Point(layout.PlotRect.Right, at.Y));
        ctx.DrawLine(guide, new Point(at.X, layout.PlotRect.Top), new Point(at.X, layout.PlotRect.Bottom));
        ctx.DrawEllipse(null, new Pen(Brushes.White, 5), at, 8, 8);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(ColorForMode(sel.OriginalModeNumber)), 3), at, 8, 8);
    }

    private static void DrawStatusStrip(DrawingContext ctx, PlotLayout layout, CurveWorkspaceViewModel vm, CurveDataset ds)
    {
        if (layout.StripRect.Height <= 0)
        {
            return;
        }

        Rect strip = layout.StripRect;
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#F4F4F4")), new Pen(Brushes.Gray, 1), strip);
        using (ctx.PushClip(strip))
        {
            foreach (CurveSeries s in ds.PlotSeries(vm.SignatureOnly))
            {
                if (!layout.StripRowByMode.ContainsKey(s.OriginalModeNumber))
                {
                    continue;
                }

                double y = layout.StripY(s.OriginalModeNumber);
                FormattedText tag = MakeText(s.IsSignature ? "λ1" : "M" + s.OriginalModeNumber, 9, new SolidColorBrush(ColorForMode(s.OriginalModeNumber)), bold: true);
                ctx.DrawText(tag, new Point(strip.X + 2, y - tag.Height / 2));
                if (!s.IsSignature && vm.HiddenModes.Contains(s.OriginalModeNumber))
                {
                    continue;
                }

                foreach (CurveSample p in s.Samples)
                {
                    if (p.IsValid || !PlotView.IsPlottable(layout.View.XScale, p.LengthMm))
                    {
                        continue;
                    }

                    double x = layout.ScreenX(p.LengthMm);
                    if (x < strip.Left || x > strip.Right)
                    {
                        continue;
                    }

                    DrawStatusGlyph(ctx, p.Status, new Point(x, y));
                }
            }
        }
    }

    private static void DrawStatusGlyph(DrawingContext ctx, CurveSampleStatus status, Point c)
    {
        switch (status)
        {
            case CurveSampleStatus.Failed:
            {
                var pen = new Pen(Brushes.Red, 2);
                ctx.DrawLine(pen, new Point(c.X - 3.5, c.Y - 3.5), new Point(c.X + 3.5, c.Y + 3.5));
                ctx.DrawLine(pen, new Point(c.X - 3.5, c.Y + 3.5), new Point(c.X + 3.5, c.Y - 3.5));
                break;
            }

            case CurveSampleStatus.NotConverged:
                ctx.DrawGeometry(Brushes.Orange, new Pen(Brushes.DarkOrange, 1),
                    new PolylineGeometry([new Point(c.X, c.Y - 4.5), new Point(c.X + 4.5, c.Y + 4), new Point(c.X - 4.5, c.Y + 4)], true));
                break;
            case CurveSampleStatus.Missing:
                ctx.DrawEllipse(null, new Pen(Brushes.Gray, 1.5), c, 3.5, 3.5);
                ctx.DrawLine(new Pen(Brushes.Gray, 1.5), new Point(c.X - 3.5, c.Y), new Point(c.X + 3.5, c.Y));
                break;
        }
    }

    private void DrawLegend(DrawingContext ctx, PlotLayout layout, CurveWorkspaceViewModel vm, CurveDataset ds, CurveLabels labels)
    {
        double x = layout.PlotRect.Right + 16;
        double y = layout.PlotRect.Top;
        DrawText(ctx, labels.Text(CurveKeys.LegendHeading), 10, Brushes.DimGray, new Point(x, y - 2));
        y += 16;
        foreach (CurveSeries s in ds.PlotSeries(vm.SignatureOnly))
        {
            bool hidden = !s.IsSignature && vm.HiddenModes.Contains(s.OriginalModeNumber);
            Color c = ColorForMode(s.OriginalModeNumber);
            var brush = new SolidColorBrush(hidden ? Color.Parse("#BBBBBB") : c);
            ctx.DrawLine(new Pen(brush, 2.5), new Point(x, y + 8), new Point(x + 24, y + 8));
            ctx.DrawEllipse(brush, null, new Point(x + 12, y + 8), 3, 3);
            DrawText(ctx, s.IsSignature ? labels.SignatureOnly : labels.Format(CurveKeys.LegendMode, s.OriginalModeNumber), 12, hidden ? Brushes.LightGray : Brushes.Black, new Point(x + 30, y), strike: hidden);
            if (!s.IsSignature)
                _legendHits.Add((new Rect(x - 2, y - 1, 120, 18), s.OriginalModeNumber));
            y += 20;
        }

        y += 6;
        ctx.DrawGeometry(Brushes.White, new Pen(Brushes.DarkOrange, 2), Diamond(new Point(x + 12, y + 8), 6));
        DrawText(ctx, labels.Text(CurveKeys.LegendLocalMinimum), 11, Brushes.Black, new Point(x + 30, y));
        DrawText(ctx, labels.Text(CurveKeys.LegendLocalMinimumHint), 10, Brushes.DimGray, new Point(x + 30, y + 13));
        y += 32;
        if (vm.HasLongWavelengthBoundaryMinima)
        {
            ctx.DrawGeometry(new SolidColorBrush(Color.Parse("#CCFBF1")), new Pen(new SolidColorBrush(Color.Parse("#0F766E")), 2), DownTriangle(new Point(x + 12, y + 8), 6));
            DrawText(ctx, labels.Text(CurveKeys.LegendBoundaryMinimum), 11, Brushes.Black, new Point(x + 30, y));
            DrawText(ctx, labels.Text(CurveKeys.LegendBoundaryMinimumHint), 10, Brushes.DimGray, new Point(x + 30, y + 13));
            y += 32;
        }
        DrawStatusGlyph(ctx, CurveSampleStatus.Failed, new Point(x + 12, y + 8));
        DrawText(ctx, labels.StatusName(CurveSampleStatus.Failed), 11, Brushes.Black, new Point(x + 30, y));
        y += 18;
        DrawStatusGlyph(ctx, CurveSampleStatus.NotConverged, new Point(x + 12, y + 8));
        DrawText(ctx, labels.StatusName(CurveSampleStatus.NotConverged), 11, Brushes.Black, new Point(x + 30, y));
        y += 18;
        DrawStatusGlyph(ctx, CurveSampleStatus.Missing, new Point(x + 12, y + 8));
        DrawText(ctx, labels.StatusName(CurveSampleStatus.Missing), 11, Brushes.Black, new Point(x + 30, y));
        y += 26;
        DrawText(ctx, labels.Text(CurveKeys.LegendDisclaimer), 10, Brushes.Firebrick, new Point(x, y));
    }

    private void DrawTooltip(DrawingContext ctx, CurveWorkspaceViewModel vm, CurveDataset ds)
    {
        if (_hover is not { } h)
        {
            return;
        }

        CurveLabels labels = vm.Labels;
        CurveSample p = h.Sample;
        string length = CurveDataset.FormatNumber(Math.Round(p.LengthMm, 4));
        string lengthLine = labels.Format(
            ds.LengthKind == LengthParameterKind.HalfWavelength ? CurveKeys.TooltipLengthHalf : CurveKeys.TooltipLengthMember,
            length);
        string valueLine = p.LoadFactor is { } v
            ? (p.IsValid
                ? labels.Format(CurveKeys.TooltipLoadFactor, v.ToString("G6", CultureInfo.InvariantCulture))
                : labels.Format(CurveKeys.TooltipLoadFactorUntrusted, v.ToString("G6", CultureInfo.InvariantCulture)))
            : labels.Text(CurveKeys.TooltipLoadFactorNa);
        string cluster = p.ClusterOrBasisId is { } id
            ? labels.Format(CurveKeys.TooltipCluster, id)
            : labels.Text(CurveKeys.TooltipClusterUnknown);
        string text = labels.Format(CurveKeys.TooltipPoint, p.OriginalModeNumber, p.OriginalLengthIndex + 1, p.OriginalLengthIndex)
            + "\n" + lengthLine
            + "\n" + valueLine;
        if (p.CriticalMomentMagnitudeKnm is { } mcrMag)
        {
            string signedM = p.CriticalMomentXMxNmm is { } mx && Math.Abs(mx) >= Math.Abs(p.CriticalMomentZMzNmm ?? 0.0)
                ? string.Create(CultureInfo.InvariantCulture, $"Mcr,x = {mx / 1_000_000.0:+0.####;-0.####;0} kN·m")
                : p.CriticalMomentZMzNmm is { } mz
                    ? string.Create(CultureInfo.InvariantCulture, $"Mcr,z = {mz / 1_000_000.0:+0.####;-0.####;0} kN·m")
                    : string.Empty;
            text += "\n" + labels.Format(CurveKeys.TooltipCriticalMoment, mcrMag.ToString("G6", CultureInfo.InvariantCulture), signedM);
        }

        if (p.CriticalCompressiveStressMpa is { } stress)
            text += "\n" + labels.PlotStress + " = " + stress.ToString("G6", CultureInfo.InvariantCulture);

        text += "\n" + labels.Format(CurveKeys.TooltipStatus, labels.SampleStatusName(p))
            + "\n" + cluster;
        if (vm.HasLongWavelengthTrace)
        {
            if (vm.LongWavelength.FindMinimum(p.OriginalLengthIndex, p.OriginalModeNumber) is { } minItem)
            {
                text += "\n" + labels.Format(
                    minItem.IsBoundaryMinimum ? CurveKeys.TooltipBoundaryMinimum : CurveKeys.TooltipInteriorValley,
                    minItem.IsBoundaryMinimum ? minItem.StatusLabel : minItem.DetailLine);
            }

            foreach ((CurveLongWavelengthBranchItem branch, CurveLongWavelengthObservationItem obs) in
                vm.LongWavelength.FindBranchesForSample(p.OriginalLengthIndex, p.OriginalModeNumber))
            {
                text += "\n" + labels.Format(
                    CurveKeys.TooltipBranchEvidence,
                    branch.TrackId,
                    branch.BehaviorLabel,
                    obs.ContinuityLabel,
                    string.IsNullOrWhiteSpace(branch.EvidenceReference) ? "—" : branch.EvidenceReference);
            }
        }

        if (!string.IsNullOrEmpty(p.Note))
        {
            text += "\n" + p.Note;
        }

        if (ds.IsSynthetic)
        {
            text += "\n" + labels.Text(CurveKeys.TooltipSynthetic);
        }

        FormattedText ft = MakeText(text, 11, Brushes.Black);
        var box = new Rect(_hoverPoint.X + 14, _hoverPoint.Y + 14, ft.Width + 16, ft.Height + 12);
        if (box.Right > Bounds.Width - 4)
        {
            box = box.WithX(_hoverPoint.X - 14 - box.Width);
        }

        if (box.Bottom > Bounds.Height - 4)
        {
            box = box.WithY(_hoverPoint.Y - 14 - box.Height);
        }

        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#FFFFE8")), new Pen(Brushes.Black, 1), box, 3, 3);
        ctx.DrawText(ft, new Point(box.X + 8, box.Y + 6));
    }

    private static PolylineGeometry Diamond(Point c, double r)
        => new([new Point(c.X, c.Y - r), new Point(c.X + r, c.Y), new Point(c.X, c.Y + r), new Point(c.X - r, c.Y)], true);

    private static PolylineGeometry DownTriangle(Point c, double r)
        => new([new Point(c.X - r, c.Y - r * 0.65), new Point(c.X + r, c.Y - r * 0.65), new Point(c.X, c.Y + r)], true);

    private static FormattedText MakeText(string text, double size, IBrush brush, bool bold = false)
        => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), size, brush);

    private static void DrawText(DrawingContext ctx, string text, double size, IBrush brush, Point at, bool bold = false, bool strike = false)
    {
        FormattedText ft = MakeText(text, size, brush, bold);
        ctx.DrawText(ft, at);
        if (strike)
        {
            ctx.DrawLine(new Pen(brush, 1), new Point(at.X, at.Y + ft.Height / 2), new Point(at.X + ft.Width, at.Y + ft.Height / 2));
        }
    }

    #endregion
}
