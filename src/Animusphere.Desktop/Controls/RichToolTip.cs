using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Animusphere.Desktop.Controls;

/// <summary>
/// Builds structured CAD-grade tooltips:
/// Row 1: Action Title + optional Shortcut badge
/// Row 2: Concise single-sentence description
/// Row 3 (optional): Reason when command is currently unavailable
/// </summary>
public static class RichToolTipBuilder
{
    public const int DefaultShowDelayMs = 420;

    public static Control Create(string title, string? shortcut = null, string? description = null, string? unavailableReason = null)
    {
        var panel = new StackPanel { Spacing = 3, MaxWidth = 268 };

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (!string.IsNullOrWhiteSpace(shortcut))
        {
            var badge = new Border
            {
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = shortcut,
                    FontSize = 10.5,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"),
                    Opacity = 0.85
                }
            };
            badge.Bind(Border.BackgroundProperty, badge.GetResourceObservable("SurfaceSubtleBrush"));
            badge.Bind(Border.BorderBrushProperty, badge.GetResourceObservable("BorderSubtleBrush"));
            Grid.SetColumn(badge, 1);
            header.Children.Add(badge);
        }

        panel.Children.Add(header);

        if (!string.IsNullOrWhiteSpace(description))
        {
            var descBlock = new TextBlock
            {
                Text = description,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.84
            };
            panel.Children.Add(descBlock);
        }

        if (!string.IsNullOrWhiteSpace(unavailableReason))
        {
            var reasonBlock = new TextBlock
            {
                Text = unavailableReason,
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeight.Medium
            };
            reasonBlock.Bind(TextBlock.ForegroundProperty, reasonBlock.GetResourceObservable("WarningBrush"));
            panel.Children.Add(reasonBlock);
        }

        return panel;
    }

    public static void Apply(Control target, string title, string? shortcut = null, string? description = null, string? unavailableReason = null)
    {
        ToolTip.SetShowDelay(target, DefaultShowDelayMs);
        ToolTip.SetShowOnDisabled(target, true);
        ToolTip.SetTip(target, Create(title, shortcut, description, unavailableReason));
    }
}

/// <summary>
/// Renders a crisp 24x24 vector icon path from <c>Themes/Icons.axaml</c> using the inherited foreground brush.
/// </summary>
public static class VectorIconFactory
{
    public static Avalonia.Controls.Shapes.Path CreatePath(string resourceKey, double size = 16.0, double strokeThickness = 1.75)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            StrokeThickness = strokeThickness,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        if (Application.Current is { } app && app.TryFindResource(resourceKey, app.ActualThemeVariant, out object? res) && res is Geometry geom)
        {
            path.Data = geom;
        }

        return path;
    }
}
