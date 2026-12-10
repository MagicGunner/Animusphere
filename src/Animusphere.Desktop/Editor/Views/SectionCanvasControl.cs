using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Animusphere.Desktop.Editor.Views;

/// <summary>
/// Interactive 2D thin-walled section and plate-strip mesh canvas (+x right, +z up, canonical mm).
/// Supports zoom/pan, node and strip ID badges, wall-thickness ribbons, centroid &amp; dimension overlays,
/// boundary restraint markers, geometry-error highlighting, and interactive custom drawing/editing.
/// </summary>
public sealed class SectionCanvasControl : Control
{
    public static readonly StyledProperty<SectionMesh?> MeshProperty =
        AvaloniaProperty.Register<SectionCanvasControl, SectionMesh?>(nameof(Mesh));

    public static readonly StyledProperty<IReadOnlyList<SectionCanvasDraftNode>?> DraftNodesProperty =
        AvaloniaProperty.Register<SectionCanvasControl, IReadOnlyList<SectionCanvasDraftNode>?>(nameof(DraftNodes));

    public static readonly StyledProperty<IReadOnlyList<SectionCanvasDraftStrip>?> DraftStripsProperty =
        AvaloniaProperty.Register<SectionCanvasControl, IReadOnlyList<SectionCanvasDraftStrip>?>(nameof(DraftStrips));

    public static readonly StyledProperty<bool> IsCustomEditableProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(IsCustomEditable));

    public static readonly StyledProperty<bool> IsMeshEditingProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(IsMeshEditing));

    public static readonly StyledProperty<IReadOnlyList<int>?> MeshHighlightStripIdsProperty =
        AvaloniaProperty.Register<SectionCanvasControl, IReadOnlyList<int>?>(nameof(MeshHighlightStripIds));

    public static readonly StyledProperty<SectionCanvasTool> ActiveToolProperty =
        AvaloniaProperty.Register<SectionCanvasControl, SectionCanvasTool>(nameof(ActiveTool), SectionCanvasTool.Select);

    public static readonly StyledProperty<bool> ShowNodeIdsProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(ShowNodeIds), true);

    public static readonly StyledProperty<bool> ShowStripIdsProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(ShowStripIds), true);

    public static readonly StyledProperty<bool> ShowThicknessProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(ShowThickness), true);

    public static readonly StyledProperty<bool> ShowGridProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(ShowGrid), true);

    public static readonly StyledProperty<bool> ShowCentroidAndDimsProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(ShowCentroidAndDims), true);

    public static readonly StyledProperty<bool> ShowRestraintsProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(ShowRestraints), true);

    public static readonly StyledProperty<int?> SelectedNodeIdProperty =
        AvaloniaProperty.Register<SectionCanvasControl, int?>(nameof(SelectedNodeId));

    public static readonly StyledProperty<int?> SelectedStripIdProperty =
        AvaloniaProperty.Register<SectionCanvasControl, int?>(nameof(SelectedStripId));

    public static readonly StyledProperty<double?> CentroidXMmProperty =
        AvaloniaProperty.Register<SectionCanvasControl, double?>(nameof(CentroidXMm));

    public static readonly StyledProperty<double?> CentroidZMmProperty =
        AvaloniaProperty.Register<SectionCanvasControl, double?>(nameof(CentroidZMm));

    public static readonly StyledProperty<double> SnapStepMmProperty =
        AvaloniaProperty.Register<SectionCanvasControl, double>(nameof(SnapStepMm), 5.0);

    public static readonly StyledProperty<int> FitRequestTokenProperty =
        AvaloniaProperty.Register<SectionCanvasControl, int>(nameof(FitRequestToken));

    public static readonly StyledProperty<bool> ShowStressPreviewProperty =
        AvaloniaProperty.Register<SectionCanvasControl, bool>(nameof(ShowStressPreview));

    public static readonly StyledProperty<ReferenceStressResult?> PreviewVariableStressProperty =
        AvaloniaProperty.Register<SectionCanvasControl, ReferenceStressResult?>(nameof(PreviewVariableStress));

    public static readonly StyledProperty<ReferenceStressResult?> PreviewFixedStressProperty =
        AvaloniaProperty.Register<SectionCanvasControl, ReferenceStressResult?>(nameof(PreviewFixedStress));

    private static readonly IBrush CanvasBackground = new SolidColorBrush(Color.Parse("#0E1520"));
    private static readonly IPen MinorGridPen = new Pen(new SolidColorBrush(Color.Parse("#172233")), 1.0);
    private static readonly IPen MajorGridPen = new Pen(new SolidColorBrush(Color.Parse("#23334B")), 1.0);
    private static readonly IPen AxisXPen = new Pen(new SolidColorBrush(Color.Parse("#EF4444")), 1.2);
    private static readonly IPen AxisZPen = new Pen(new SolidColorBrush(Color.Parse("#22C55E")), 1.2);
    private static readonly IPen DimLinePen = new Pen(new SolidColorBrush(Color.Parse("#64748B")), 1.0, new DashStyle([4, 3], 0));
    private static readonly IPen MeshHighlightPen = new Pen(Brushes.Gold, 4.0);
    private static readonly IPen RubberBandPen = new Pen(new SolidColorBrush(Color.Parse("#38BDF8")), 1.8, new DashStyle([5, 3], 0));
    private static readonly IBrush GridTextBrush = new SolidColorBrush(Color.Parse("#7B93B2"));
    private static readonly IBrush DimTextBrush = new SolidColorBrush(Color.Parse("#CBD5E1"));
    private static readonly IBrush CentroidBrush = new SolidColorBrush(Color.Parse("#34D399"));
    private static readonly IBrush NodeFillBrush = new SolidColorBrush(Color.Parse("#F97316"));
    private static readonly IBrush NodeSelectedBrush = new SolidColorBrush(Color.Parse("#FDE047"));
    private static readonly IBrush NodeErrorBrush = new SolidColorBrush(Color.Parse("#EF4444"));
    private static readonly IBrush NodeOutlineBrush = new SolidColorBrush(Color.Parse("#0B111A"));
    private static readonly IBrush RestraintBrush = new SolidColorBrush(Color.Parse("#22D3EE"));
    private static readonly IBrush NodeLabelBg = new SolidColorBrush(Color.Parse("#D0121C2C"));
    private static readonly IBrush NodeLabelFg = new SolidColorBrush(Color.Parse("#F8FAFC"));
    private static readonly IBrush StripLabelBg = new SolidColorBrush(Color.Parse("#D016243A"));
    private static readonly IBrush StripLabelFg = new SolidColorBrush(Color.Parse("#93C5FD"));
    private static readonly IBrush ErrorLabelBg = new SolidColorBrush(Color.Parse("#E67F1D1D"));
    private static readonly IBrush SelectedLabelBg = new SolidColorBrush(Color.Parse("#E6713F12"));

    private static readonly Typeface MonoTypeface = new("Consolas, Cascadia Mono, Segoe UI, sans-serif");
    private static readonly Typeface LabelTypeface = new("Segoe UI, Inter, sans-serif", FontStyle.Normal, FontWeight.SemiBold);

    private double _zoom = 1.0;
    private double _panX;
    private double _panY;
    private bool _hasManualCamera;
    private const double RightDragThreshold = 4.0;
    private bool _isPanning;
    private (Point Origin, int? StripId)? _meshRightPress;
    private Point _lastPointerPos;
    private Point? _hoverScreenPos;
    private int? _draggingNodeId;
    private int? _pendingStripStartNodeId;

    static SectionCanvasControl()
    {
        AffectsRender<SectionCanvasControl>(
            MeshProperty,
            DraftNodesProperty,
            DraftStripsProperty,
            IsCustomEditableProperty,
            ActiveToolProperty,
            IsMeshEditingProperty,
            MeshHighlightStripIdsProperty,
            ShowNodeIdsProperty,
            ShowStripIdsProperty,
            ShowThicknessProperty,
            ShowGridProperty,
            ShowCentroidAndDimsProperty,
            ShowRestraintsProperty,
            SelectedNodeIdProperty,
            SelectedStripIdProperty,
            CentroidXMmProperty,
            CentroidZMmProperty,
            SnapStepMmProperty,
            FitRequestTokenProperty,
            ShowStressPreviewProperty,
            PreviewVariableStressProperty,
            PreviewFixedStressProperty);
    }

    public SectionCanvasControl()
    {
        ClipToBounds = true;
        Focusable = true;
        ContextRequested += (_, args) => args.Handled |= IsMeshEditing;
    }

    public event Action<int?>? NodeSelected;
    public event Action<int?>? StripSelected;
    public event Action<int?>? MeshStripHovered;
    public event Action<int, int>? MeshSubdivisionRequested;
    public event Action<double, double>? CustomNodeRequested;
    public event Action<int, double, double>? CustomNodeMoved;
    public event Action<int, int>? CustomStripRequested;
    public event Action<int>? CustomNodeDeleteRequested;
    public event Action<int>? CustomStripDeleteRequested;
    public event Action<double?, double?, double>? TelemetryUpdated;

    public SectionMesh? Mesh
    {
        get => GetValue(MeshProperty);
        set => SetValue(MeshProperty, value);
    }

    public IReadOnlyList<SectionCanvasDraftNode>? DraftNodes
    {
        get => GetValue(DraftNodesProperty);
        set => SetValue(DraftNodesProperty, value);
    }

    public IReadOnlyList<SectionCanvasDraftStrip>? DraftStrips
    {
        get => GetValue(DraftStripsProperty);
        set => SetValue(DraftStripsProperty, value);
    }

    public bool IsCustomEditable
    {
        get => GetValue(IsCustomEditableProperty);
        set => SetValue(IsCustomEditableProperty, value);
    }

    public bool IsMeshEditing
    {
        get => GetValue(IsMeshEditingProperty);
        set => SetValue(IsMeshEditingProperty, value);
    }

    public IReadOnlyList<int>? MeshHighlightStripIds
    {
        get => GetValue(MeshHighlightStripIdsProperty);
        set => SetValue(MeshHighlightStripIdsProperty, value);
    }

    public SectionCanvasTool ActiveTool
    {
        get => GetValue(ActiveToolProperty);
        set => SetValue(ActiveToolProperty, value);
    }

    public bool ShowNodeIds
    {
        get => GetValue(ShowNodeIdsProperty);
        set => SetValue(ShowNodeIdsProperty, value);
    }

    public bool ShowStripIds
    {
        get => GetValue(ShowStripIdsProperty);
        set => SetValue(ShowStripIdsProperty, value);
    }

    public bool ShowThickness
    {
        get => GetValue(ShowThicknessProperty);
        set => SetValue(ShowThicknessProperty, value);
    }

    public bool ShowGrid
    {
        get => GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public bool ShowCentroidAndDims
    {
        get => GetValue(ShowCentroidAndDimsProperty);
        set => SetValue(ShowCentroidAndDimsProperty, value);
    }

    public bool ShowRestraints
    {
        get => GetValue(ShowRestraintsProperty);
        set => SetValue(ShowRestraintsProperty, value);
    }

    public int? SelectedNodeId
    {
        get => GetValue(SelectedNodeIdProperty);
        set => SetValue(SelectedNodeIdProperty, value);
    }

    public int? SelectedStripId
    {
        get => GetValue(SelectedStripIdProperty);
        set => SetValue(SelectedStripIdProperty, value);
    }

    public double? CentroidXMm
    {
        get => GetValue(CentroidXMmProperty);
        set => SetValue(CentroidXMmProperty, value);
    }

    public double? CentroidZMm
    {
        get => GetValue(CentroidZMmProperty);
        set => SetValue(CentroidZMmProperty, value);
    }

    public double SnapStepMm
    {
        get => GetValue(SnapStepMmProperty);
        set => SetValue(SnapStepMmProperty, value);
    }

    public int FitRequestToken
    {
        get => GetValue(FitRequestTokenProperty);
        set => SetValue(FitRequestTokenProperty, value);
    }

    public bool ShowStressPreview
    {
        get => GetValue(ShowStressPreviewProperty);
        set => SetValue(ShowStressPreviewProperty, value);
    }

    public ReferenceStressResult? PreviewVariableStress
    {
        get => GetValue(PreviewVariableStressProperty);
        set => SetValue(PreviewVariableStressProperty, value);
    }

    public ReferenceStressResult? PreviewFixedStress
    {
        get => GetValue(PreviewFixedStressProperty);
        set => SetValue(PreviewFixedStressProperty, value);
    }

    public void FitToView()
    {
        _hasManualCamera = false;
        _zoom = 1.0;
        _panX = 0.0;
        _panY = 0.0;
        _pendingStripStartNodeId = null;
        InvalidateVisual();
        TelemetryUpdated?.Invoke(null, null, 100.0);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FitRequestTokenProperty)
        {
            FitToView();
        }
        else if (change.Property == ActiveToolProperty || change.Property == IsCustomEditableProperty ||
            change.Property == IsMeshEditingProperty)
        {
            _pendingStripStartNodeId = null;
            _draggingNodeId = null;
        }
    }

    private (IReadOnlyList<SectionCanvasDraftNode> Nodes, IReadOnlyList<SectionCanvasDraftStrip> Strips) GetActiveGeometry()
    {
        if (IsCustomEditable && DraftNodes is not null && DraftStrips is not null)
        {
            return (DraftNodes, DraftStrips);
        }

        if (Mesh is { } mesh)
        {
            int? selNode = SelectedNodeId;
            int? selStrip = SelectedStripId;
            var nodes = mesh.Nodes.Select(n => new SectionCanvasDraftNode(
                n.Id, n.XMm, n.ZMm, n.DofFlags, selNode == n.Id, false)).ToArray();
            var strips = mesh.Strips.Select(s => new SectionCanvasDraftStrip(
                s.Id, s.StartNodeId, s.EndNodeId, s.ThicknessMm, s.RegionKind, s.RegionId, selStrip == s.Id, false)).ToArray();
            return (nodes, strips);
        }

        if (DraftNodes is not null && DraftStrips is not null)
        {
            return (DraftNodes, DraftStrips);
        }

        return ([], []);
    }

    private (double Scale, double CenterX, double CenterZ, double MinX, double MaxX, double MinZ, double MaxZ) ComputeTransform(
        IReadOnlyList<SectionCanvasDraftNode> nodes)
    {
        double w = Math.Max(Bounds.Width, 100.0);
        double h = Math.Max(Bounds.Height, 100.0);

        double minX, maxX, minZ, maxZ;
        if (nodes.Count == 0)
        {
            minX = -100.0;
            maxX = 100.0;
            minZ = -100.0;
            maxZ = 100.0;
        }
        else
        {
            minX = nodes.Min(n => n.XMm);
            maxX = nodes.Max(n => n.XMm);
            minZ = nodes.Min(n => n.ZMm);
            maxZ = nodes.Max(n => n.ZMm);
        }

        double spanX = Math.Max(maxX - minX, 40.0);
        double spanZ = Math.Max(maxZ - minZ, 40.0);
        double padX = Math.Min(w * 0.22, 92.0);
        double padZ = Math.Min(h * 0.22, 82.0);
        double baseScale = Math.Min((w - (2.0 * padX)) / spanX, (h - (2.0 * padZ)) / spanZ);
        if (!double.IsFinite(baseScale) || baseScale <= 0.0)
        {
            baseScale = 1.0;
        }

        double scale = baseScale * _zoom;
        double cx = 0.5 * (minX + maxX);
        double cz = 0.5 * (minZ + maxZ);
        return (scale, cx, cz, minX, maxX, minZ, maxZ);
    }

    private Point WorldToScreen(double xMm, double zMm, double scale, double centerX, double centerZ)
    {
        double sx = (Bounds.Width * 0.5) + _panX + ((xMm - centerX) * scale);
        double sy = (Bounds.Height * 0.5) + _panY - ((zMm - centerZ) * scale);
        return new Point(sx, sy);
    }

    private (double XMm, double ZMm) ScreenToWorld(Point screen, double scale, double centerX, double centerZ)
    {
        double x = centerX + ((screen.X - (Bounds.Width * 0.5) - _panX) / scale);
        double z = centerZ - ((screen.Y - (Bounds.Height * 0.5) - _panY) / scale);
        return (x, z);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Bounds.Width <= 10 || Bounds.Height <= 10)
        {
            return;
        }

        context.FillRectangle(CanvasBackground, new Rect(Bounds.Size));

        (IReadOnlyList<SectionCanvasDraftNode> nodes, IReadOnlyList<SectionCanvasDraftStrip> strips) = GetActiveGeometry();
        (double scale, double centerX, double centerZ, double minX, double maxX, double minZ, double maxZ) = ComputeTransform(nodes);

        if (ShowGrid)
        {
            DrawGridAndAxes(context, scale, centerX, centerZ);
        }

        var nodeMap = new Dictionary<int, (SectionCanvasDraftNode Node, Point Screen)>(nodes.Count);
        foreach (SectionCanvasDraftNode node in nodes)
        {
            nodeMap[node.NodeId] = (node, WorldToScreen(node.XMm, node.ZMm, scale, centerX, centerZ));
        }

        // 1. Plate wall thickness ribbons
        if (ShowThickness)
        {
            foreach (SectionCanvasDraftStrip strip in strips)
            {
                if (!nodeMap.TryGetValue(strip.StartNodeId, out var a) || !nodeMap.TryGetValue(strip.EndNodeId, out var b))
                {
                    continue;
                }

                DrawThicknessRibbon(context, a.Screen, b.Screen, strip, scale);
            }
        }

        // 2. Plate strip midlines
        foreach (SectionCanvasDraftStrip strip in strips)
        {
            if (!nodeMap.TryGetValue(strip.StartNodeId, out var a) || !nodeMap.TryGetValue(strip.EndNodeId, out var b))
            {
                continue;
            }

            DrawStripMidline(context, a.Screen, b.Screen, strip);
            if (IsMeshEditing && MeshHighlightStripIds?.Contains(strip.StripId) == true)
            {
                context.DrawLine(MeshHighlightPen, a.Screen, b.Screen);
            }
        }

        // Generated Core mesh nodes are drawn without becoming editable joints.
        if (IsCustomEditable && Mesh is { } builtMesh)
        {
            foreach (SectionNode node in builtMesh.Nodes)
            {
                if (!nodeMap.ContainsKey(node.Id))
                {
                    Point pt = WorldToScreen(node.XMm, node.ZMm, scale, centerX, centerZ);
                    context.DrawEllipse(Brushes.DeepSkyBlue, null, pt, 2.5, 2.5);
                }
            }
        }

        // 3. Centroid & bounding box dimensions
        if (ShowCentroidAndDims && nodes.Count >= 2)
        {
            DrawBoundingDimensions(context, minX, maxX, minZ, maxZ, scale, centerX, centerZ);
            if (CentroidXMm is double gx && CentroidZMm is double gz && double.IsFinite(gx) && double.IsFinite(gz))
            {
                DrawCentroidMarker(context, WorldToScreen(gx, gz, scale, centerX, centerZ), gx, gz);
            }
        }

        // 3b. Optional K2-R3 Nodal Reference Stress Preview Overlay (+compression warm, -tension cool)
        if (ShowStressPreview && PreviewVariableStress is { NodalStresses.Count: > 0 } varStress)
        {
            DrawStressPreviewOverlay(context, nodeMap, varStress, PreviewFixedStress);
        }

        // 4. Strip ID labels
        if (ShowStripIds && strips.Count > 0)
        {
            int stripStep = ComputeLabelStride(strips.Count, scale);
            for (int i = 0; i < strips.Count; i++)
            {
                SectionCanvasDraftStrip strip = strips[i];
                bool alwaysShow = strip.IsSelected || strip.HasError;
                if (!alwaysShow && i % stripStep != 0)
                {
                    continue;
                }

                if (!nodeMap.TryGetValue(strip.StartNodeId, out var a) || !nodeMap.TryGetValue(strip.EndNodeId, out var b))
                {
                    continue;
                }

                DrawStripLabel(context, a.Screen, b.Screen, strip);
            }
        }

        // 5. Nodes, restraints, and Node ID labels
        if (nodes.Count > 0)
        {
            Point geomCenter = WorldToScreen(centerX, centerZ, scale, centerX, centerZ);
            int nodeStep = ComputeLabelStride(nodes.Count, scale);

            for (int i = 0; i < nodes.Count; i++)
            {
                SectionCanvasDraftNode node = nodes[i];
                Point pt = nodeMap[node.NodeId].Screen;

                if (ShowRestraints && (!node.DofFlags.FreeU || !node.DofFlags.FreeV || !node.DofFlags.FreeW || !node.DofFlags.FreeR))
                {
                    DrawRestraintIndicator(context, pt, node.DofFlags);
                }

                bool isPendingStart = _pendingStripStartNodeId == node.NodeId;
                double radius = node.IsSelected || node.HasError || isPendingStart ? 5.5 : 3.8;

                if (node.HasError)
                {
                    context.DrawEllipse(null, new Pen(NodeErrorBrush, 2.0), pt, radius + 4.5, radius + 4.5);
                }
                else if (node.IsSelected || isPendingStart)
                {
                    context.DrawEllipse(null, new Pen(NodeSelectedBrush, 2.0), pt, radius + 3.5, radius + 3.5);
                }

                IBrush fill = node.HasError ? NodeErrorBrush : node.IsSelected || isPendingStart ? NodeSelectedBrush : NodeFillBrush;
                context.DrawEllipse(fill, new Pen(NodeOutlineBrush, 1.3), pt, radius, radius);

                bool alwaysShow = node.IsSelected || node.HasError || isPendingStart;
                if (ShowNodeIds && (alwaysShow || i % nodeStep == 0))
                {
                    DrawNodeLabel(context, pt, geomCenter, node);
                }
            }
        }

        // 6. Interactive Custom Drawing Ghost Preview
        if (IsCustomEditable && _hoverScreenPos is Point hover)
        {
            DrawInteractivePreview(context, hover, nodeMap, scale, centerX, centerZ);
        }

        // 7. Bottom-Left Coordinate Triad (+x right, +z up)
        DrawOrientationTriad(context);

        // 8. Empty hint when no nodes exist
        if (nodes.Count == 0)
        {
            var hint = CreateText("Empty custom canvas — click with [Add Node] or load a starter template.", 13, DimTextBrush, LabelTypeface);
            context.DrawText(hint, new Point((Bounds.Width - hint.Width) * 0.5, (Bounds.Height - hint.Height) * 0.5));
        }
    }

    private void DrawGridAndAxes(DrawingContext context, double scale, double centerX, double centerZ)
    {
        double targetPx = 64.0;
        double rawStep = targetPx / Math.Max(scale, 1e-6);
        double majorStep = ChooseNiceStep(rawStep);
        double minorStep = majorStep / 5.0;

        (double worldLeft, double worldTop) = ScreenToWorld(new Point(0, 0), scale, centerX, centerZ);
        (double worldRight, double worldBottom) = ScreenToWorld(new Point(Bounds.Width, Bounds.Height), scale, centerX, centerZ);

        // Minor grid
        if (minorStep * scale >= 10.0)
        {
            double startX = Math.Floor(worldLeft / minorStep) * minorStep;
            for (double x = startX; x <= worldRight; x += minorStep)
            {
                double sx = WorldToScreen(x, 0, scale, centerX, centerZ).X;
                context.DrawLine(MinorGridPen, new Point(sx, 0), new Point(sx, Bounds.Height));
            }

            double startZ = Math.Floor(worldBottom / minorStep) * minorStep;
            for (double z = startZ; z <= worldTop; z += minorStep)
            {
                double sy = WorldToScreen(0, z, scale, centerX, centerZ).Y;
                context.DrawLine(MinorGridPen, new Point(0, sy), new Point(Bounds.Width, sy));
            }
        }

        // Major grid & coordinate ticks
        double startMajorX = Math.Floor(worldLeft / majorStep) * majorStep;
        for (double x = startMajorX; x <= worldRight; x += majorStep)
        {
            double sx = WorldToScreen(x, 0, scale, centerX, centerZ).X;
            context.DrawLine(MajorGridPen, new Point(sx, 0), new Point(sx, Bounds.Height));
            if (sx > 44 && sx < Bounds.Width - 24)
            {
                var ft = CreateText(FormatTick(x), 10, GridTextBrush, MonoTypeface);
                context.DrawText(ft, new Point(sx + 3, Bounds.Height - ft.Height - 4));
            }
        }

        double startMajorZ = Math.Floor(worldBottom / majorStep) * majorStep;
        for (double z = startMajorZ; z <= worldTop; z += majorStep)
        {
            double sy = WorldToScreen(0, z, scale, centerX, centerZ).Y;
            context.DrawLine(MajorGridPen, new Point(0, sy), new Point(Bounds.Width, sy));
            if (sy > 12 && sy < Bounds.Height - 24)
            {
                var ft = CreateText(FormatTick(z), 10, GridTextBrush, MonoTypeface);
                context.DrawText(ft, new Point(6, sy - ft.Height - 2));
            }
        }

        // Origin axes (x = 0, z = 0)
        Point origin = WorldToScreen(0, 0, scale, centerX, centerZ);
        if (origin.Y >= 0 && origin.Y <= Bounds.Height)
        {
            context.DrawLine(AxisXPen, new Point(0, origin.Y), new Point(Bounds.Width, origin.Y));
        }

        if (origin.X >= 0 && origin.X <= Bounds.Width)
        {
            context.DrawLine(AxisZPen, new Point(origin.X, 0), new Point(origin.X, Bounds.Height));
        }
    }

    private static void DrawThicknessRibbon(
        DrawingContext context,
        Point a,
        Point b,
        SectionCanvasDraftStrip strip,
        double scale)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double len = double.Hypot(dx, dy);
        if (len < 1e-3)
        {
            return;
        }

        double nx = -dy / len;
        double ny = dx / len;
        double halfThicknessPx = Math.Clamp(0.5 * strip.ThicknessMm * scale, 2.0, 26.0);

        var geom = new StreamGeometry();
        using (StreamGeometryContext ctx = geom.Open())
        {
            ctx.BeginFigure(new Point(a.X + (nx * halfThicknessPx), a.Y + (ny * halfThicknessPx)), isFilled: true);
            ctx.LineTo(new Point(b.X + (nx * halfThicknessPx), b.Y + (ny * halfThicknessPx)));
            ctx.LineTo(new Point(b.X - (nx * halfThicknessPx), b.Y - (ny * halfThicknessPx)));
            ctx.LineTo(new Point(a.X - (nx * halfThicknessPx), a.Y - (ny * halfThicknessPx)));
            ctx.EndFigure(isClosed: true);
        }

        Color baseColor = GetRegionColor(strip);
        byte alpha = strip.HasError ? (byte)110 : strip.IsSelected ? (byte)115 : (byte)58;
        var fill = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
        var outline = new Pen(new SolidColorBrush(Color.FromArgb(140, baseColor.R, baseColor.G, baseColor.B)), 0.8);
        context.DrawGeometry(fill, outline, geom);
    }

    private static void DrawStripMidline(
        DrawingContext context,
        Point a,
        Point b,
        SectionCanvasDraftStrip strip)
    {
        Color color = GetRegionColor(strip);
        double stroke = strip.HasError ? 3.5 : strip.IsSelected ? 3.4 : 2.1;
        IPen pen = strip.HasError
            ? new Pen(new SolidColorBrush(color), stroke, new DashStyle([5, 2], 0))
            : new Pen(new SolidColorBrush(color), stroke);
        context.DrawLine(pen, a, b);

        // Tiny midpoint direction chevron when segment is long enough
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double len = double.Hypot(dx, dy);
        if (len >= 28.0)
        {
            double ux = dx / len;
            double uy = dy / len;
            double nx = -uy;
            double ny = ux;
            Point mid = new((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);
            Point tip = new(mid.X + (ux * 4.5), mid.Y + (uy * 4.5));
            Point wing1 = new(mid.X - (ux * 3.0) + (nx * 3.2), mid.Y - (uy * 3.0) + (ny * 3.2));
            Point wing2 = new(mid.X - (ux * 3.0) - (nx * 3.2), mid.Y - (uy * 3.0) - (ny * 3.2));
            var arrowPen = new Pen(new SolidColorBrush(color), 1.4);
            context.DrawLine(arrowPen, wing1, tip);
            context.DrawLine(arrowPen, wing2, tip);
        }
    }

    private static void DrawNodeLabel(
        DrawingContext context,
        Point pt,
        Point geomCenter,
        SectionCanvasDraftNode node)
    {
        double ox = pt.X - geomCenter.X;
        double oy = pt.Y - geomCenter.Y;
        double dist = double.Hypot(ox, oy);
        double ux = dist > 1.0 ? ox / dist : 0.7;
        double uy = dist > 1.0 ? oy / dist : -0.7;

        var ft = CreateText($"N{node.NodeId}", 10, NodeLabelFg, LabelTypeface);
        double lx = pt.X + (ux * 13.0) - (ft.Width * 0.5);
        double ly = pt.Y + (uy * 13.0) - (ft.Height * 0.5);
        IBrush bg = node.HasError ? ErrorLabelBg : node.IsSelected ? SelectedLabelBg : NodeLabelBg;
        var rect = new Rect(lx - 3, ly - 1, ft.Width + 6, ft.Height + 2);
        context.FillRectangle(bg, rect, 3);
        context.DrawText(ft, new Point(lx, ly));
    }

    private static void DrawStripLabel(
        DrawingContext context,
        Point a,
        Point b,
        SectionCanvasDraftStrip strip)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double len = double.Hypot(dx, dy);
        if (len < 12.0 && !strip.IsSelected && !strip.HasError)
        {
            return;
        }

        double nx = len > 1e-3 ? -dy / len : 0.0;
        double ny = len > 1e-3 ? dx / len : -1.0;
        Point mid = new((a.X + b.X) * 0.5 + (nx * 12.0), (a.Y + b.Y) * 0.5 + (ny * 12.0));

        var ft = CreateText($"S{strip.StripId}", 9.5, strip.HasError ? NodeLabelFg : StripLabelFg, MonoTypeface);
        IBrush bg = strip.HasError ? ErrorLabelBg : strip.IsSelected ? SelectedLabelBg : StripLabelBg;
        var rect = new Rect(mid.X - (ft.Width * 0.5) - 3, mid.Y - (ft.Height * 0.5) - 1, ft.Width + 6, ft.Height + 2);
        context.FillRectangle(bg, rect, 3);
        context.DrawText(ft, new Point(rect.X + 3, rect.Y + 1));
    }

    private static void DrawRestraintIndicator(DrawingContext context, Point pt, NodeDofFlags dof)
    {
        // Diamond outline around restrained node
        var geom = new StreamGeometry();
        using (StreamGeometryContext ctx = geom.Open())
        {
            const double r = 9.0;
            ctx.BeginFigure(new Point(pt.X, pt.Y - r), isFilled: false);
            ctx.LineTo(new Point(pt.X + r, pt.Y));
            ctx.LineTo(new Point(pt.X, pt.Y + r));
            ctx.LineTo(new Point(pt.X - r, pt.Y));
            ctx.EndFigure(isClosed: true);
        }

        context.DrawGeometry(null, new Pen(RestraintBrush, 1.5), geom);

        var fixedTags = new List<string>(4);
        if (!dof.FreeU) fixedTags.Add("u");
        if (!dof.FreeV) fixedTags.Add("v");
        if (!dof.FreeW) fixedTags.Add("w");
        if (!dof.FreeR) fixedTags.Add("r");
        if (fixedTags.Count > 0)
        {
            var ft = CreateText(string.Join(",", fixedTags), 9, RestraintBrush, MonoTypeface);
            context.DrawText(ft, new Point(pt.X + 10, pt.Y + 6));
        }
    }

    private void DrawCentroidMarker(DrawingContext context, Point pt, double xMm, double zMm)
    {
        var pen = new Pen(CentroidBrush, 1.6);
        context.DrawLine(pen, new Point(pt.X - 7, pt.Y), new Point(pt.X + 7, pt.Y));
        context.DrawLine(pen, new Point(pt.X, pt.Y - 7), new Point(pt.X, pt.Y + 7));
        context.DrawEllipse(null, pen, pt, 4.5, 4.5);

        string label = $"C({xMm.ToString("F1", CultureInfo.InvariantCulture)}, {zMm.ToString("F1", CultureInfo.InvariantCulture)})";
        var ft = CreateText(label, 10, CentroidBrush, MonoTypeface);
        context.FillRectangle(NodeLabelBg, new Rect(pt.X + 8, pt.Y - ft.Height - 4, ft.Width + 6, ft.Height + 2), 3);
        context.DrawText(ft, new Point(pt.X + 11, pt.Y - ft.Height - 3));
    }

    private void DrawBoundingDimensions(
        DrawingContext context,
        double minX,
        double maxX,
        double minZ,
        double maxZ,
        double scale,
        double centerX,
        double centerZ)
    {
        double widthMm = maxX - minX;
        double heightMm = maxZ - minZ;
        if (widthMm <= 1e-6 && heightMm <= 1e-6)
        {
            return;
        }

        Point bl = WorldToScreen(minX, minZ, scale, centerX, centerZ);
        Point tr = WorldToScreen(maxX, maxZ, scale, centerX, centerZ);

        // Width annotation along top
        if (widthMm > 1e-6)
        {
            double dimY = Math.Max(18.0, tr.Y - 26.0);
            context.DrawLine(DimLinePen, new Point(bl.X, dimY), new Point(tr.X, dimY));
            context.DrawLine(DimLinePen, new Point(bl.X, dimY - 4), new Point(bl.X, dimY + 4));
            context.DrawLine(DimLinePen, new Point(tr.X, dimY - 4), new Point(tr.X, dimY + 4));
            var ft = CreateText($"Δx = {widthMm.ToString("F1", CultureInfo.InvariantCulture)} mm", 10.5, DimTextBrush, MonoTypeface);
            double tx = (0.5 * (bl.X + tr.X)) - (ft.Width * 0.5);
            context.FillRectangle(NodeLabelBg, new Rect(tx - 4, dimY - ft.Height - 3, ft.Width + 8, ft.Height + 2), 3);
            context.DrawText(ft, new Point(tx, dimY - ft.Height - 2));
        }

        // Height annotation along right
        if (heightMm > 1e-6)
        {
            double dimX = Math.Min(Bounds.Width - 88.0, tr.X + 26.0);
            context.DrawLine(DimLinePen, new Point(dimX, tr.Y), new Point(dimX, bl.Y));
            context.DrawLine(DimLinePen, new Point(dimX - 4, tr.Y), new Point(dimX + 4, tr.Y));
            context.DrawLine(DimLinePen, new Point(dimX - 4, bl.Y), new Point(dimX + 4, bl.Y));
            var ft = CreateText($"Δz = {heightMm.ToString("F1", CultureInfo.InvariantCulture)} mm", 10.5, DimTextBrush, MonoTypeface);
            double ty = (0.5 * (tr.Y + bl.Y)) - (ft.Height * 0.5);
            context.FillRectangle(NodeLabelBg, new Rect(dimX + 6, ty - 1, ft.Width + 8, ft.Height + 2), 3);
            context.DrawText(ft, new Point(dimX + 10, ty));
        }
    }

    private void DrawInteractivePreview(
        DrawingContext context,
        Point hover,
        Dictionary<int, (SectionCanvasDraftNode Node, Point Screen)> nodeMap,
        double scale,
        double centerX,
        double centerZ)
    {
        if (ActiveTool == SectionCanvasTool.AddNode)
        {
            (double wx, double wz) = ScreenToWorld(hover, scale, centerX, centerZ);
            double sx = SnapValue(wx);
            double sz = SnapValue(wz);
            Point snapped = WorldToScreen(sx, sz, scale, centerX, centerZ);
            context.DrawEllipse(null, RubberBandPen, snapped, 6, 6);
            var ft = CreateText($"+N ({sx.ToString("F1", CultureInfo.InvariantCulture)}, {sz.ToString("F1", CultureInfo.InvariantCulture)})", 10, NodeSelectedBrush, MonoTypeface);
            context.FillRectangle(NodeLabelBg, new Rect(snapped.X + 10, snapped.Y - ft.Height - 4, ft.Width + 6, ft.Height + 2), 3);
            context.DrawText(ft, new Point(snapped.X + 13, snapped.Y - ft.Height - 3));
        }
        else if (ActiveTool == SectionCanvasTool.AddStrip &&
                 _pendingStripStartNodeId is int startId &&
                 nodeMap.TryGetValue(startId, out var startEntry))
        {
            context.DrawLine(RubberBandPen, startEntry.Screen, hover);
        }
    }

    private void DrawOrientationTriad(DrawingContext context)
    {
        const double ox = 36.0;
        double oy = Bounds.Height - 34.0;
        context.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#F87171")), 2.0), new Point(ox, oy), new Point(ox + 26, oy));
        context.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#4ADE80")), 2.0), new Point(ox, oy), new Point(ox, oy - 26));
        context.DrawText(CreateText("+x", 10, new SolidColorBrush(Color.Parse("#FCA5A5")), MonoTypeface), new Point(ox + 29, oy - 7));
        context.DrawText(CreateText("+z", 10, new SolidColorBrush(Color.Parse("#86EFAC")), MonoTypeface), new Point(ox - 7, oy - 40));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Bounds.Width <= 10 || Bounds.Height <= 10)
        {
            return;
        }

        Point cursor = e.GetPosition(this);
        double factor = e.Delta.Y > 0 ? 1.15 : 1.0 / 1.15;
        double newZoom = Math.Clamp(_zoom * factor, 0.15, 25.0);
        double ratio = newZoom / _zoom;

        // Zoom anchored at cursor position
        double cx = Bounds.Width * 0.5;
        double cy = Bounds.Height * 0.5;
        _panX = (cursor.X - cx) - ((cursor.X - cx - _panX) * ratio);
        _panY = (cursor.Y - cy) - ((cursor.Y - cy - _panY) * ratio);
        _zoom = newZoom;
        _hasManualCamera = true;
        InvalidateVisual();
        ReportTelemetry(cursor);
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Point pos = e.GetPosition(this);
        PointerPointProperties props = e.GetCurrentPoint(this).Properties;

        if (IsMeshEditing && props.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
        {
            int? hit = HitTestMeshStrip(pos);
            MeshStripHovered?.Invoke(hit);
            _meshRightPress = (pos, hit);
            _lastPointerPos = pos;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (IsMeshEditing && props.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed && _meshRightPress is null)
        {
            int? hit = HitTestMeshStrip(pos);
            MeshStripHovered?.Invoke(hit);
            if (hit is int stripId)
            {
                MeshSubdivisionRequested?.Invoke(stripId, 1);
            }
            e.Handled = true;
            return;
        }

        if (props.IsRightButtonPressed || props.IsMiddleButtonPressed)
        {
            if (props.IsRightButtonPressed && _pendingStripStartNodeId is not null)
            {
                _pendingStripStartNodeId = null;
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            _isPanning = true;
            if (IsMeshEditing)
            {
                MeshStripHovered?.Invoke(null);
            }
            _lastPointerPos = pos;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount == 2 && ActiveTool == SectionCanvasTool.Select)
        {
            FitToView();
            e.Handled = true;
            return;
        }

        (IReadOnlyList<SectionCanvasDraftNode> nodes, IReadOnlyList<SectionCanvasDraftStrip> strips) = GetActiveGeometry();
        (double scale, double centerX, double centerZ, _, _, _, _) = ComputeTransform(nodes);

        int? hitNode = HitTestNode(pos, nodes, scale, centerX, centerZ);
        int? hitStrip = hitNode is null ? HitTestStrip(pos, nodes, strips, scale, centerX, centerZ) : null;

        if (!IsCustomEditable || ActiveTool == SectionCanvasTool.Select)
        {
            NodeSelected?.Invoke(hitNode);
            StripSelected?.Invoke(hitStrip);

            if (IsCustomEditable && hitNode is int dragId)
            {
                _draggingNodeId = dragId;
                e.Pointer.Capture(this);
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        switch (ActiveTool)
        {
            case SectionCanvasTool.AddNode:
            {
                (double wx, double wz) = ScreenToWorld(pos, scale, centerX, centerZ);
                CustomNodeRequested?.Invoke(wx, wz);
                InvalidateVisual();
                e.Handled = true;
                break;
            }

            case SectionCanvasTool.AddStrip:
            {
                if (hitNode is int clickedNodeId)
                {
                    if (_pendingStripStartNodeId is null)
                    {
                        _pendingStripStartNodeId = clickedNodeId;
                        NodeSelected?.Invoke(clickedNodeId);
                    }
                    else if (_pendingStripStartNodeId.Value != clickedNodeId)
                    {
                        CustomStripRequested?.Invoke(_pendingStripStartNodeId.Value, clickedNodeId);
                        _pendingStripStartNodeId = clickedNodeId;
                        NodeSelected?.Invoke(clickedNodeId);
                    }
                    else
                    {
                        _pendingStripStartNodeId = null;
                    }
                }
                else
                {
                    _pendingStripStartNodeId = null;
                }

                InvalidateVisual();
                e.Handled = true;
                break;
            }

            case SectionCanvasTool.Delete:
            {
                if (hitNode is int delNodeId)
                {
                    CustomNodeDeleteRequested?.Invoke(delNodeId);
                }
                else if (hitStrip is int delStripId)
                {
                    CustomStripDeleteRequested?.Invoke(delStripId);
                }

                InvalidateVisual();
                e.Handled = true;
                break;
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point pos = e.GetPosition(this);
        _hoverScreenPos = pos;

        if (_meshRightPress is { } press && HasRightDragDistance(press.Origin, pos))
        {
            _meshRightPress = null;
            _isPanning = true;
            MeshStripHovered?.Invoke(null);
        }

        if (_isPanning)
        {
            PanTo(pos);
        }
        else if (IsMeshEditing)
        {
            MeshStripHovered?.Invoke(HitTestMeshStrip(pos));
        }
        else if (_draggingNodeId is int dragId && IsCustomEditable)
        {
            (IReadOnlyList<SectionCanvasDraftNode> nodes, _) = GetActiveGeometry();
            (double scale, double centerX, double centerZ, _, _, _, _) = ComputeTransform(nodes);
            (double wx, double wz) = ScreenToWorld(pos, scale, centerX, centerZ);
            CustomNodeMoved?.Invoke(dragId, wx, wz);
            InvalidateVisual();
        }
        else if (IsCustomEditable && ActiveTool is SectionCanvasTool.AddNode or SectionCanvasTool.AddStrip)
        {
            InvalidateVisual();
        }

        ReportTelemetry(pos);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        bool rightReleased = e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.RightButtonReleased;
        if (_meshRightPress is { } press)
        {
            if (!rightReleased)
            {
                return;
            }

            _meshRightPress = null;
            Point pos = e.GetPosition(this);
            if (HasRightDragDistance(press.Origin, pos))
            {
                PanTo(pos);
            }
            else if (IsMeshEditing && press.StripId is int stripId)
            {
                MeshSubdivisionRequested?.Invoke(stripId, -1);
            }
            e.Handled = true;
        }
        else if (_isPanning && IsMeshEditing && rightReleased)
        {
            e.Handled = true;
        }

        if (_isPanning || _draggingNodeId is not null || rightReleased && Equals(e.Pointer.Captured, this))
        {
            _isPanning = false;
            _draggingNodeId = null;
            if (Equals(e.Pointer.Captured, this))
            {
                e.Pointer.Capture(null);
            }
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _meshRightPress = null;
        _isPanning = false;
        _draggingNodeId = null;
    }

    private static bool HasRightDragDistance(Point origin, Point pos) =>
        Math.Abs(pos.X - origin.X) >= RightDragThreshold || Math.Abs(pos.Y - origin.Y) >= RightDragThreshold;

    private void PanTo(Point pos)
    {
        _panX += pos.X - _lastPointerPos.X;
        _panY += pos.Y - _lastPointerPos.Y;
        _lastPointerPos = pos;
        _hasManualCamera = true;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverScreenPos = null;
        TelemetryUpdated?.Invoke(null, null, _zoom * 100.0);
        if (IsMeshEditing)
        {
            MeshStripHovered?.Invoke(null);
        }
        if (IsCustomEditable)
        {
            InvalidateVisual();
        }
    }

    private int? HitTestMeshStrip(Point screenPos)
    {
        var (nodes, strips) = GetActiveGeometry();
        (double scale, double centerX, double centerZ, _, _, _, _) = ComputeTransform(nodes);
        return HitTestStrip(screenPos, nodes, strips, scale, centerX, centerZ);
    }

    private void ReportTelemetry(Point screenPos)
    {
        (IReadOnlyList<SectionCanvasDraftNode> nodes, _) = GetActiveGeometry();
        (double scale, double centerX, double centerZ, _, _, _, _) = ComputeTransform(nodes);
        (double wx, double wz) = ScreenToWorld(screenPos, scale, centerX, centerZ);
        TelemetryUpdated?.Invoke(wx, wz, _zoom * 100.0);
    }

    private int? HitTestNode(
        Point screenPos,
        IReadOnlyList<SectionCanvasDraftNode> nodes,
        double scale,
        double centerX,
        double centerZ)
    {
        const double thresholdSq = 11.0 * 11.0;
        int? bestId = null;
        double bestDistSq = thresholdSq;
        foreach (SectionCanvasDraftNode node in nodes)
        {
            Point pt = WorldToScreen(node.XMm, node.ZMm, scale, centerX, centerZ);
            double dx = pt.X - screenPos.X;
            double dy = pt.Y - screenPos.Y;
            double dSq = (dx * dx) + (dy * dy);
            if (dSq <= bestDistSq)
            {
                bestDistSq = dSq;
                bestId = node.NodeId;
            }
        }

        return bestId;
    }

    private int? HitTestStrip(
        Point screenPos,
        IReadOnlyList<SectionCanvasDraftNode> nodes,
        IReadOnlyList<SectionCanvasDraftStrip> strips,
        double scale,
        double centerX,
        double centerZ)
    {
        var map = nodes.ToDictionary(n => n.NodeId, n => WorldToScreen(n.XMm, n.ZMm, scale, centerX, centerZ));
        const double threshold = 8.5;
        int? bestId = null;
        double bestDist = threshold;

        foreach (SectionCanvasDraftStrip strip in strips)
        {
            if (!map.TryGetValue(strip.StartNodeId, out Point a) || !map.TryGetValue(strip.EndNodeId, out Point b))
            {
                continue;
            }

            double d = DistanceToSegment(screenPos, a, b);
            if (d <= bestDist)
            {
                bestDist = d;
                bestId = strip.StripId;
            }
        }

        return bestId;
    }

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        double vx = b.X - a.X;
        double vy = b.Y - a.Y;
        double lenSq = (vx * vx) + (vy * vy);
        if (lenSq <= 1e-9)
        {
            return double.Hypot(p.X - a.X, p.Y - a.Y);
        }

        double t = Math.Clamp((((p.X - a.X) * vx) + ((p.Y - a.Y) * vy)) / lenSq, 0.0, 1.0);
        double px = a.X + (t * vx);
        double py = a.Y + (t * vy);
        return double.Hypot(p.X - px, p.Y - py);
    }

    private double SnapValue(double valueMm)
    {
        double step = SnapStepMm;
        if (step <= 0.0 || !double.IsFinite(step))
        {
            return Math.Round(valueMm, 2);
        }

        return Math.Round(valueMm / step) * step;
    }

    private static Color GetRegionColor(SectionCanvasDraftStrip strip)
    {
        if (strip.HasError) return Color.Parse("#F87171");
        if (strip.IsSelected) return Color.Parse("#FDE047");

        return strip.RegionKind switch
        {
            SectionRegionKind.Web => Color.Parse("#38BDF8"),
            SectionRegionKind.Flange => Color.Parse("#2DD4BF"),
            SectionRegionKind.Lip => Color.Parse("#FBBF24"),
            SectionRegionKind.Corner => Color.Parse("#A78BFA"),
            _ => Color.Parse("#60A5FA")
        };
    }

    private static int ComputeLabelStride(int count, double scale)
    {
        if (count <= 24 || scale >= 3.5) return 1;
        if (count <= 48 || scale >= 2.2) return 2;
        if (count <= 96) return 4;
        return Math.Max(4, count / 24);
    }

    private static double ChooseNiceStep(double rawStep)
    {
        if (!double.IsFinite(rawStep) || rawStep <= 0.0)
        {
            return 10.0;
        }

        double exp = Math.Floor(Math.Log10(rawStep));
        double magnitude = Math.Pow(10.0, exp);
        double norm = rawStep / magnitude;
        double nice = norm <= 1.5 ? 1.0 : norm <= 3.5 ? 2.0 : norm <= 7.5 ? 5.0 : 10.0;
        return nice * magnitude;
    }

    private static string FormatTick(double value)
    {
        double normalized = Math.Abs(value) < 1e-9 ? 0.0 : value;
        return normalized.ToString("G5", CultureInfo.InvariantCulture);
    }

    private static void DrawStressPreviewOverlay(
        DrawingContext context,
        Dictionary<int, (SectionCanvasDraftNode Node, Point Screen)> nodeMap,
        ReferenceStressResult variableStress,
        ReferenceStressResult? fixedStress)
    {
        double maxAbsVar = 0.0;
        foreach (NodalStressEntry e in variableStress.NodalStresses)
        {
            if (double.IsFinite(e.LongitudinalStressMpa))
            {
                maxAbsVar = Math.Max(maxAbsVar, Math.Abs(e.LongitudinalStressMpa));
            }
        }

        if (maxAbsVar <= 1e-12)
        {
            maxAbsVar = 1.0;
        }

        Dictionary<int, double>? fixedByNode = null;
        if (fixedStress is { NodalStresses.Count: > 0 })
        {
            fixedByNode = new Dictionary<int, double>(fixedStress.NodalStresses.Count);
            foreach (NodalStressEntry e in fixedStress.NodalStresses)
            {
                fixedByNode[e.NodeId] = e.LongitudinalStressMpa;
            }
        }

        int stride = Math.Max(1, variableStress.NodalStresses.Count / 16);
        int idx = 0;
        foreach (NodalStressEntry e in variableStress.NodalStresses)
        {
            if (!nodeMap.TryGetValue(e.NodeId, out var entry) || !double.IsFinite(e.LongitudinalStressMpa))
            {
                idx++;
                continue;
            }

            double sigma = e.LongitudinalStressMpa;
            double frac = Math.Clamp(Math.Abs(sigma) / maxAbsVar, 0.15, 1.0);
            Color fillColor = sigma > 1e-9
                ? Color.FromArgb((byte)(120 + (120 * frac)), 239, 68, 68)   // warm red = +compression
                : sigma < -1e-9
                    ? Color.FromArgb((byte)(120 + (120 * frac)), 56, 189, 248) // cool cyan = -tension
                    : Color.FromArgb(140, 148, 163, 184);

            double radius = 4.0 + (6.0 * frac);
            context.DrawEllipse(new SolidColorBrush(fillColor), new Pen(Brushes.White, 0.8), entry.Screen, radius, radius);

            bool isExtreme = Math.Abs(Math.Abs(sigma) - maxAbsVar) <= 1e-6 * maxAbsVar;
            if (isExtreme || idx % stride == 0)
            {
                string text = fixedByNode is not null && fixedByNode.TryGetValue(e.NodeId, out double sf)
                    ? string.Create(CultureInfo.InvariantCulture, $"σf={sf:+0.##;-0.##;0}, σv={sigma:+0.##;-0.##;0}")
                    : string.Create(CultureInfo.InvariantCulture, $"{sigma:+0.##;-0.##;0} MPa");
                FormattedText ft = CreateText(text, 9.5, Brushes.White, MonoTypeface);
                var box = new Rect(entry.Screen.X + 8, entry.Screen.Y - ft.Height - 4, ft.Width + 6, ft.Height + 2);
                context.FillRectangle(new SolidColorBrush(Color.FromArgb(200, 15, 23, 42)), box, 2);
                context.DrawText(ft, new Point(box.X + 3, box.Y + 1));
            }

            idx++;
        }
    }

    private static FormattedText CreateText(string text, double size, IBrush brush, Typeface typeface)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush);

    // Keeps field used cleanly for future auto-fit policies.
    internal bool HasManualCamera => _hasManualCamera;
}
