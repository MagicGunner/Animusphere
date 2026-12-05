using Animusphere.Cufsm.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Animusphere.Desktop.Editor.Views;

/// <summary>Midline mesh in mm, viewed along +y with +z up. Connectivity uses external IDs.</summary>
public sealed class MeshPreview : Control
{
    public static readonly StyledProperty<SectionMesh?> MeshProperty =
        AvaloniaProperty.Register<MeshPreview, SectionMesh?>(nameof(Mesh));

    static MeshPreview() => AffectsRender<MeshPreview>(MeshProperty);

    public SectionMesh? Mesh
    {
        get => GetValue(MeshProperty);
        set => SetValue(MeshProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Mesh is not { } mesh || mesh.Nodes.Count == 0 || Bounds.Width <= 32 || Bounds.Height <= 32)
            return;

        double left = mesh.Nodes.Min(n => n.XMm);
        double bottom = mesh.Nodes.Min(n => n.ZMm);
        double width = mesh.Nodes.Max(n => n.XMm) - left;
        double height = mesh.Nodes.Max(n => n.ZMm) - bottom;
        double scale = Math.Min((Bounds.Width - 32) / width, (Bounds.Height - 32) / height);
        if (!double.IsFinite(scale) || scale <= 0)
            return;

        var points = mesh.Nodes.Select(n => new Point(
            Bounds.Width / 2 + (n.XMm - left - width / 2) * scale,
            Bounds.Height / 2 - (n.ZMm - bottom - height / 2) * scale)).ToArray();
        var line = new Pen(Brushes.SteelBlue, 2);
        foreach (var strip in mesh.Strips)
            context.DrawLine(line, points[mesh.ExternalNodeIdToIndex[strip.StartNodeId]],
                points[mesh.ExternalNodeIdToIndex[strip.EndNodeId]]);
        foreach (var point in points)
            context.DrawEllipse(Brushes.DarkOrange, null, point, 2.5, 2.5);
    }
}
