using System.Globalization;
using Animusphere.BucklingCurve.Prototype.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Animusphere.BucklingCurve.Prototype.Plot;

/// <summary>
/// Buckling load-factor curve plot. Draws only what the dataset states: it never infers a buckling
/// mode type from the curve shape. Candidate markers are plain local minima.
/// </summary>
public sealed class BucklingCurveControl : Control
{
    public static readonly StyledProperty<BucklingCurveDataset?> DatasetProperty =
        AvaloniaProperty.Register<BucklingCurveControl, BucklingCurveDataset?>(nameof(Dataset));

    public static readonly StyledProperty<bool> LogXProperty =
        AvaloniaProperty.Register<BucklingCurveControl, bool>(nameof(LogX), true);

    public static readonly StyledProperty<bool> LogYProperty =
        AvaloniaProperty.Register<BucklingCurveControl, bool>(nameof(LogY), false);

    public static readonly StyledProperty<bool> ShowCandidatesProperty =
        AvaloniaProperty.Register<BucklingCurveControl, bool>(nameof(ShowCandidates), true);

    public static readonly StyledProperty<bool> ShowMarkersProperty =
        AvaloniaProperty.Register<BucklingCurveControl, bool>(nameof(ShowMarkers), true);

    public static readonly StyledProperty<IModeViewLink?> ModeLinkProperty =
        AvaloniaProperty.Register<BucklingCurveControl, IModeViewLink?>(nameof(ModeLink));

    private static readonly Color[] Palette =
    [
        Color.Parse("#1F77B4"), Color.Parse("#D62728"), Color.Parse("#2CA02C"), Color.Parse("#9467BD"),
        Color.Parse("#8C564B"), Color.Parse("#17BECF"), Color.Parse("#E377C2"), Color.Parse("#7F7F7F")
    ];

    private const double MarginLeft = 76;
    private const double MarginTop = 48;
    private const double MarginRight = 188;
    private const double MarginBottom = 64;

    private readonly PlotView _view = new();
    private readonly HashSet<int> _hiddenModes = [];
    private readonly List<(Rect Rect, int Mode)> _legendHits = [];
    private (int Mode, int Index)? _selected;
    private PlotHit? _hover;
    private Point _hoverPoint;
    private Point _pressPoint;
    private Point _lastDragPoint;
    private bool _pressed;
    private bool _dragged;
    private bool _exporting;

    static BucklingCurveControl()
    {
        AffectsRender<BucklingCurveControl>(
            DatasetProperty, LogXProperty, LogYProperty, ShowCandidatesProperty, ShowMarkersProperty);
        FocusableProperty.OverrideDefaultValue<BucklingCurveControl>(true);
    }

    public BucklingCurveDataset? Dataset
    {
        get => GetValue(DatasetProperty);
        set => SetValue(DatasetProperty, value);
    }

    public bool LogX
    {
        get => GetValue(LogXProperty);
        set => SetValue(LogXProperty, value);
    }

    public bool LogY
    {
        get => GetValue(LogYProperty);
        set => SetValue(LogYProperty, value);
    }

    public bool ShowCandidates
    {
        get => GetValue(ShowCandidatesProperty);
        set => SetValue(ShowCandidatesProperty, value);
    }

    public bool ShowMarkers
    {
        get => GetValue(ShowMarkersProperty);
        set => SetValue(ShowMarkersProperty, value);
    }

    public IModeViewLink? ModeLink
    {
        get => GetValue(ModeLinkProperty);
        set => SetValue(ModeLinkProperty, value);
    }

    public PlotView View => _view;

    public (int Mode, int Index)? Selection => _selected;

    public IReadOnlySet<int> HiddenModes => _hiddenModes;

    public event EventHandler? SelectionChanged;

    public static Color ColorForMode(int modeNumber) => Palette[(modeNumber - 1) % Palette.Length];

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DatasetProperty)
        {
            _hiddenModes.Clear();
            _hover = null;
            SetSelection(null);
            ResetView();
        }
        else if (change.Property == LogXProperty || change.Property == LogYProperty)
        {
            ResetView();
        }
    }

    public void ResetView()
    {
        var xs = LogX ? AxisScale.Log : AxisScale.Linear;
        var ys = LogY ? AxisScale.Log : AxisScale.Linear;
        var b = Dataset?.ValidBounds();
        if (b is { } bb)
            _view.Fit(xs, ys, bb.XMin, bb.XMax, bb.YMin, bb.YMax);
        else
            _view.Fit(xs, ys, 1, 10, 1, 10);
        InvalidateVisual();
    }

    public bool SelectPoint(int modeNumber, int pointIndex)
    {
        var s = Dataset?.FindSeries(modeNumber);
        if (s is null || pointIndex < 0 || pointIndex >= s.Points.Count)
            return false;
        _hiddenModes.Remove(modeNumber);
        SetSelection((modeNumber, pointIndex));
        return true;
    }

    public void ClearSelection() => SetSelection(null);

    /// <summary>Control-relative position of a sampled point as currently drawn; null if not drawable.</summary>
    public Point? TryGetPointPosition(int modeNumber, int pointIndex)
    {
        if (Dataset?.FindSeries(modeNumber) is not { } s || pointIndex < 0 || pointIndex >= s.Points.Count)
            return null;
        var layout = ComputeLayout(Bounds.Size);
        var p = s.Points[pointIndex];
        if (p.IsValid)
            return TryScreen(layout, p, out var at) ? at : null;
        return PlotView.IsPlottable(layout.View.XScale, p.LengthMm)
            ? new Point(layout.ScreenX(p.LengthMm), layout.StripY(modeNumber))
            : null;
    }

    /// <summary>Simulates pointer hover at a control-relative position (used by the screenshot automation).</summary>
    public void HoverAt(Point pos)
    {
        _hoverPoint = pos;
        _hover = Dataset is { } ds ? PlotHitTester.Find(ComputeLayout(Bounds.Size), ds, _hiddenModes, pos) : null;
        InvalidateVisual();
    }

    public void ZoomTo(double xMin, double xMax, double yMin, double yMax)
    {
        _view.Fit(LogX ? AxisScale.Log : AxisScale.Linear, LogY ? AxisScale.Log : AxisScale.Linear, xMin, xMax, yMin, yMax);
        InvalidateVisual();
    }

    /// <summary>Renders the control (without hover tooltip) into a PNG file. Returns the pixel size written.</summary>
    public PixelSize SavePng(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        int w = Math.Max(1, (int)Math.Round(Bounds.Width));
        int h = Math.Max(1, (int)Math.Round(Bounds.Height));
        var size = new PixelSize(w, h);
        bool prev = _exporting;
        _exporting = true;
        try
        {
            using var rtb = new RenderTargetBitmap(size, new Vector(96, 96));
            rtb.Render(this);
            rtb.Save(path, new PngBitmapEncoderOptions());
        }
        finally
        {
            _exporting = prev;
            InvalidateVisual();
        }

        return size;
    }

    private void SetSelection((int Mode, int Index)? value)
    {
        if (_selected == value)
            return;
        _selected = value;
        ModeLink?.OnPointSelected(BuildRequest());
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private ModeLinkRequest? BuildRequest()
    {
        if (_selected is not { } sel || Dataset is not { } ds || ds.FindSeries(sel.Mode) is not { } s)
            return null;
        var p = s.Points[sel.Index];
        return new ModeLinkRequest(ds.Id, ds.IsSynthetic, sel.Mode, sel.Index, ds.LengthKind, p.LengthMm, p.LoadFactor, p.Status, p.Note);
    }

    private PlotLayout ComputeLayout(Size size)
    {
        var rows = new Dictionary<int, int>();
        if (Dataset is { } ds)
        {
            foreach (var s in ds.Series)
            {
                if (s.Points.Any(p => !p.IsValid))
                    rows[s.ModeNumber] = rows.Count;
            }
        }

        double stripH = rows.Count * PlotLayout.StripRowHeight;
        double w = Math.Max(size.Width - MarginLeft - MarginRight, 10);
        double h = Math.Max(size.Height - MarginTop - MarginBottom - stripH, 10);
        var plot = new Rect(MarginLeft, MarginTop, w, h);
        var strip = new Rect(MarginLeft, plot.Bottom + 2, w, stripH);
        return new PlotLayout(plot, strip, _view, rows);
    }

    #region Input

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var layout = ComputeLayout(Bounds.Size);
        var pos = e.GetPosition(this);
        if (!layout.PlotRect.Contains(pos) || e.Delta.Y == 0)
            return;

        double factor = Math.Pow(1.2, e.Delta.Y);
        double fx = (pos.X - layout.PlotRect.X) / layout.PlotRect.Width;
        double fy = (pos.Y - layout.PlotRect.Y) / layout.PlotRect.Height;
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        _view.Zoom(factor, fx, fy, zoomX: !ctrl, zoomY: !shift);
        _hover = null;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var pos = e.GetPosition(this);
        foreach (var (rect, mode) in _legendHits)
        {
            if (rect.Contains(pos))
            {
                if (!_hiddenModes.Remove(mode))
                {
                    _hiddenModes.Add(mode);
                    if (_selected?.Mode == mode)
                        SetSelection(null);
                }

                InvalidateVisual();
                e.Handled = true;
                return;
            }
        }

        var layout = ComputeLayout(Bounds.Size);
        if (!layout.PlotRect.Union(layout.StripRect).Contains(pos))
            return;

        if (e.ClickCount >= 2)
        {
            ResetView();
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
        var pos = e.GetPosition(this);
        var layout = ComputeLayout(Bounds.Size);
        if (_pressed)
        {
            if (!_dragged && Math.Abs(pos.X - _pressPoint.X) + Math.Abs(pos.Y - _pressPoint.Y) > 6)
                _dragged = true;
            if (_dragged)
            {
                _view.Pan((pos.X - _lastDragPoint.X) / layout.PlotRect.Width, (pos.Y - _lastDragPoint.Y) / layout.PlotRect.Height);
                _lastDragPoint = pos;
                _hover = null;
                InvalidateVisual();
            }

            return;
        }

        _hoverPoint = pos;
        var hit = Dataset is { } ds ? PlotHitTester.Find(layout, ds, _hiddenModes, pos) : null;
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
            return;

        _pressed = false;
        e.Pointer.Capture(null);
        if (_dragged || Dataset is not { } ds)
            return;

        var layout = ComputeLayout(Bounds.Size);
        var hit = PlotHitTester.Find(layout, ds, _hiddenModes, e.GetPosition(this));
        SetSelection(hit is null ? null : (hit.ModeNumber, hit.PointIndex));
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
        var size = Bounds.Size;
        context.DrawRectangle(Brushes.White, null, new Rect(size));
        _legendHits.Clear();

        var layout = ComputeLayout(size);
        var plot = layout.PlotRect;
        if (Dataset is not { } ds)
        {
            DrawText(context, "No dataset", 14, Brushes.Gray, new Point(plot.X + 10, plot.Y + 10));
            return;
        }

        DrawHeader(context, ds, plot);
        DrawGrid(context, layout, ds);

        using (context.PushClip(plot))
        {
            DrawSeries(context, layout, ds);
            if (ShowCandidates)
                DrawCandidates(context, layout, ds);
            DrawSelection(context, layout, ds);
        }

        DrawStatusStrip(context, layout, ds);
        context.DrawRectangle(null, new Pen(Brushes.Black, 1), plot);
        DrawLegend(context, layout, ds);
        if (!_exporting)
            DrawTooltip(context, layout, ds);
    }

    private static void DrawHeader(DrawingContext ctx, BucklingCurveDataset ds, Rect plot)
    {
        DrawText(ctx, ds.Title, 13, Brushes.Black, new Point(plot.X, 8), bold: true);
        var banner = ds.IsSynthetic ? Brushes.Firebrick : Brushes.DimGray;
        DrawText(ctx, ds.ProvenanceBanner, 11, banner, new Point(plot.X, 27), bold: ds.IsSynthetic);
    }

    private void DrawGrid(DrawingContext ctx, PlotLayout layout, BucklingCurveDataset ds)
    {
        var plot = layout.PlotRect;
        var major = new Pen(new SolidColorBrush(Color.Parse("#C8C8C8")), 1);
        var minor = new Pen(new SolidColorBrush(Color.Parse("#E8E8E8")), 1);
        var v = layout.View;

        using (ctx.PushClip(plot))
        {
            foreach (var t in AxisTicks.Generate(v.XScale, v.TXMin, v.TXMax, 8))
            {
                double x = layout.ScreenX(t.Value);
                ctx.DrawLine(t.IsMajor ? major : minor, new Point(x, plot.Top), new Point(x, plot.Bottom));
            }

            foreach (var t in AxisTicks.Generate(v.YScale, v.TYMin, v.TYMax, 6))
            {
                double y = v.MapY(t.Value, plot.Y, plot.Height);
                ctx.DrawLine(t.IsMajor ? major : minor, new Point(plot.Left, y), new Point(plot.Right, y));
            }
        }

        double labelY = layout.StripRect.Bottom + 3;
        foreach (var t in AxisTicks.Generate(v.XScale, v.TXMin, v.TXMax, 8).Where(t => t.IsMajor))
        {
            double x = layout.ScreenX(t.Value);
            if (x < plot.Left - 1 || x > plot.Right + 1)
                continue;
            var ft = MakeText(t.Label!, 11, Brushes.Black);
            ctx.DrawText(ft, new Point(x - ft.Width / 2, labelY));
        }

        foreach (var t in AxisTicks.Generate(v.YScale, v.TYMin, v.TYMax, 6).Where(t => t.IsMajor))
        {
            double y = v.MapY(t.Value, plot.Y, plot.Height);
            if (y < plot.Top - 1 || y > plot.Bottom + 1)
                continue;
            var ft = MakeText(t.Label!, 11, Brushes.Black);
            ctx.DrawText(ft, new Point(plot.Left - 6 - ft.Width, y - ft.Height / 2));
        }

        string xTitle = ds.AxisTitle + (LogX ? "  [log]" : "  [linear]");
        var xt = MakeText(xTitle, 12, Brushes.Black, bold: true);
        ctx.DrawText(xt, new Point(plot.X + plot.Width / 2 - xt.Width / 2, labelY + 17));

        string yTitle = "Load factor (dimensionless)" + (LogY ? "  [log]" : "  [linear]");
        var yt = MakeText(yTitle, 12, Brushes.Black, bold: true);
        ctx.DrawText(yt, new Point(plot.Right - yt.Width, plot.Y - 20));
    }

    private void DrawSeries(DrawingContext ctx, PlotLayout layout, BucklingCurveDataset ds)
    {
        foreach (var s in ds.Series)
        {
            if (_hiddenModes.Contains(s.ModeNumber))
                continue;

            var color = ColorForMode(s.ModeNumber);
            bool selectedSeries = _selected?.Mode == s.ModeNumber;
            var pen = new Pen(new SolidColorBrush(color), selectedSeries ? 3.2 : 1.8, lineJoin: PenLineJoin.Round);
            var fill = new SolidColorBrush(color);
            var pts = s.Points;
            for (int i = 0; i < pts.Count; i++)
            {
                if (!TryScreen(layout, pts[i], out var a))
                    continue;

                if (i + 1 < pts.Count && TryScreen(layout, pts[i + 1], out var b))
                    ctx.DrawLine(pen, a, b);
                if (ShowMarkers)
                    ctx.DrawEllipse(fill, null, a, 2.6, 2.6);
            }
        }
    }

    private static bool TryScreen(PlotLayout layout, CurvePoint p, out Point screen)
    {
        screen = default;
        if (!p.IsValid)
            return false;
        double y = p.LoadFactor!.Value;
        if (!PlotView.IsPlottable(layout.View.XScale, p.LengthMm) || !PlotView.IsPlottable(layout.View.YScale, y))
            return false;
        screen = layout.ToScreen(p.LengthMm, y);
        return true;
    }

    private void DrawCandidates(DrawingContext ctx, PlotLayout layout, BucklingCurveDataset ds)
    {
        var pen = new Pen(Brushes.DarkOrange, 2);
        foreach (var c in CriticalCandidateFinder.Find(ds))
        {
            if (_hiddenModes.Contains(c.ModeNumber) || !PlotView.IsPlottable(layout.View.XScale, c.LengthMm) || !PlotView.IsPlottable(layout.View.YScale, c.LoadFactor))
                continue;
            ctx.DrawGeometry(Brushes.White, pen, Diamond(layout.ToScreen(c.LengthMm, c.LoadFactor), 7));
        }
    }

    private void DrawSelection(DrawingContext ctx, PlotLayout layout, BucklingCurveDataset ds)
    {
        if (_selected is not { } sel || ds.FindSeries(sel.Mode) is not { } s)
            return;
        var p = s.Points[sel.Index];
        if (!p.IsValid || !TryScreen(layout, p, out var at))
            return;

        var guide = new Pen(Brushes.Black, 1, new DashStyle([4, 3], 0));
        ctx.DrawLine(guide, new Point(layout.PlotRect.Left, at.Y), new Point(layout.PlotRect.Right, at.Y));
        ctx.DrawLine(guide, new Point(at.X, layout.PlotRect.Top), new Point(at.X, layout.PlotRect.Bottom));
        ctx.DrawEllipse(null, new Pen(Brushes.White, 5), at, 8, 8);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(ColorForMode(sel.Mode)), 3), at, 8, 8);
    }

    private void DrawStatusStrip(DrawingContext ctx, PlotLayout layout, BucklingCurveDataset ds)
    {
        if (layout.StripRect.Height <= 0)
            return;

        var strip = layout.StripRect;
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#F4F4F4")), new Pen(Brushes.Gray, 1), strip);
        using (ctx.PushClip(strip))
        {
            foreach (var s in ds.Series)
            {
                if (!layout.StripRowByMode.ContainsKey(s.ModeNumber))
                    continue;

                double y = layout.StripY(s.ModeNumber);
                var tag = MakeText("M" + s.ModeNumber, 9, new SolidColorBrush(ColorForMode(s.ModeNumber)), bold: true);
                ctx.DrawText(tag, new Point(strip.X + 2, y - tag.Height / 2));
                if (_hiddenModes.Contains(s.ModeNumber))
                    continue;

                for (int i = 0; i < s.Points.Count; i++)
                {
                    var p = s.Points[i];
                    if (p.IsValid || !PlotView.IsPlottable(layout.View.XScale, p.LengthMm))
                        continue;
                    double x = layout.ScreenX(p.LengthMm);
                    if (x < strip.Left || x > strip.Right)
                        continue;
                    DrawStatusGlyph(ctx, p.Status, new Point(x, y));
                }
            }
        }

        if (_selected is { } sel && ds.FindSeries(sel.Mode) is { } ss && !ss.Points[sel.Index].IsValid
            && layout.StripRowByMode.ContainsKey(sel.Mode))
        {
            double x = layout.ScreenX(ss.Points[sel.Index].LengthMm);
            ctx.DrawEllipse(null, new Pen(Brushes.Black, 2), new Point(x, layout.StripY(sel.Mode)), 6, 6);
        }
    }

    private static void DrawStatusGlyph(DrawingContext ctx, PointStatus status, Point c)
    {
        switch (status)
        {
            case PointStatus.Failed:
            {
                var pen = new Pen(Brushes.Red, 2);
                ctx.DrawLine(pen, new Point(c.X - 3.5, c.Y - 3.5), new Point(c.X + 3.5, c.Y + 3.5));
                ctx.DrawLine(pen, new Point(c.X - 3.5, c.Y + 3.5), new Point(c.X + 3.5, c.Y - 3.5));
                break;
            }
            case PointStatus.NotConverged:
                ctx.DrawGeometry(Brushes.Orange, new Pen(Brushes.DarkOrange, 1),
                    new PolylineGeometry([new Point(c.X, c.Y - 4.5), new Point(c.X + 4.5, c.Y + 4), new Point(c.X - 4.5, c.Y + 4)], true));
                break;
            case PointStatus.Missing:
                ctx.DrawEllipse(null, new Pen(Brushes.Gray, 1.5), c, 3.5, 3.5);
                ctx.DrawLine(new Pen(Brushes.Gray, 1.5), new Point(c.X - 3.5, c.Y), new Point(c.X + 3.5, c.Y));
                break;
        }
    }

    private void DrawLegend(DrawingContext ctx, PlotLayout layout, BucklingCurveDataset ds)
    {
        double x = layout.PlotRect.Right + 16;
        double y = layout.PlotRect.Top;
        DrawText(ctx, "Legend (click to hide/show)", 10, Brushes.DimGray, new Point(x, y - 2));
        y += 16;
        foreach (var s in ds.Series)
        {
            bool hidden = _hiddenModes.Contains(s.ModeNumber);
            var c = ColorForMode(s.ModeNumber);
            var brush = new SolidColorBrush(hidden ? Color.Parse("#BBBBBB") : c);
            ctx.DrawLine(new Pen(brush, 2.5), new Point(x, y + 8), new Point(x + 24, y + 8));
            ctx.DrawEllipse(brush, null, new Point(x + 12, y + 8), 3, 3);
            DrawText(ctx, $"Mode {s.ModeNumber}", 12, hidden ? Brushes.LightGray : Brushes.Black, new Point(x + 30, y), strike: hidden);
            _legendHits.Add((new Rect(x - 2, y - 1, 120, 18), s.ModeNumber));
            y += 20;
        }

        y += 6;
        ctx.DrawGeometry(Brushes.White, new Pen(Brushes.DarkOrange, 2), Diamond(new Point(x + 12, y + 8), 6));
        DrawText(ctx, "Candidate", 11, Brushes.Black, new Point(x + 30, y));
        DrawText(ctx, "(local minimum)", 10, Brushes.DimGray, new Point(x + 30, y + 13));
        y += 32;
        DrawStatusGlyph(ctx, PointStatus.Failed, new Point(x + 12, y + 8));
        DrawText(ctx, "Failed", 11, Brushes.Black, new Point(x + 30, y));
        y += 18;
        DrawStatusGlyph(ctx, PointStatus.NotConverged, new Point(x + 12, y + 8));
        DrawText(ctx, "Not converged", 11, Brushes.Black, new Point(x + 30, y));
        y += 18;
        DrawStatusGlyph(ctx, PointStatus.Missing, new Point(x + 12, y + 8));
        DrawText(ctx, "Missing", 11, Brushes.Black, new Point(x + 30, y));
        y += 26;
        DrawText(ctx, "Candidates are not a\nbuckling-mode label.\nCurve shape alone does\nnot identify local,\ndistortional or global\nbuckling.", 10, Brushes.Firebrick, new Point(x, y));
    }

    private void DrawTooltip(DrawingContext ctx, PlotLayout layout, BucklingCurveDataset ds)
    {
        if (_hover is not { } h)
            return;

        var p = h.Point;
        string lengthLine = $"{LengthKindText.Symbol(ds.LengthKind)} = {AxisTicks.FormatLabel(Math.Round(p.LengthMm, 4))} mm"
            + (ds.LengthKind == LengthKind.HalfWavelength ? " (half-wavelength)" : " (member length)");
        string valueLine = p.LoadFactor is { } v
            ? (p.IsValid ? $"Load factor = {v.ToString("G6", CultureInfo.InvariantCulture)}" : $"Reported value {v.ToString("G6", CultureInfo.InvariantCulture)} (untrusted)")
            : "Load factor = n/a";
        string text = $"Mode {h.ModeNumber}  \u00B7  point #{h.PointIndex}\n{lengthLine}\n{valueLine}\nStatus: {p.Status}";
        if (!string.IsNullOrEmpty(p.Note))
            text += "\n" + p.Note;
        if (ds.IsSynthetic)
            text += "\n[Synthetic data]";

        var ft = MakeText(text, 11, Brushes.Black);
        var box = new Rect(_hoverPoint.X + 14, _hoverPoint.Y + 14, ft.Width + 16, ft.Height + 12);
        if (box.Right > Bounds.Width - 4)
            box = box.WithX(_hoverPoint.X - 14 - box.Width);
        if (box.Bottom > Bounds.Height - 4)
            box = box.WithY(_hoverPoint.Y - 14 - box.Height);
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#FFFFE8")), new Pen(Brushes.Black, 1), box, 3, 3);
        ctx.DrawText(ft, new Point(box.X + 8, box.Y + 6));
    }

    private static PolylineGeometry Diamond(Point c, double r)
        => new([new Point(c.X, c.Y - r), new Point(c.X + r, c.Y), new Point(c.X, c.Y + r), new Point(c.X - r, c.Y)], true);

    private static FormattedText MakeText(string text, double size, IBrush brush, bool bold = false)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), size, brush);

    private static void DrawText(DrawingContext ctx, string text, double size, IBrush brush, Point at, bool bold = false, bool strike = false)
    {
        var ft = MakeText(text, size, brush, bold);
        ctx.DrawText(ft, at);
        if (strike)
            ctx.DrawLine(new Pen(brush, 1), new Point(at.X, at.Y + ft.Height / 2), new Point(at.X + ft.Width, at.Y + ft.Height / 2));
    }

    #endregion
}
