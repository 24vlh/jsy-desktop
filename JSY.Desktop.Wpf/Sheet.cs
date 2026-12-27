using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// The light sheet that the work lies on. Title bar, tabs and side panels stand on the soft ground around it, so everybody sees at once where the work begins.
/// <see cref="AppShell"/> has one already. A window of your own needs one only when it has something on the ground above it.
/// </summary>
public sealed class Sheet : Border
{
    private const double Corner = 12;

    /// <summary>How far the work stays away from the edge of its sheet, handed down to everything inside. A narrow window keeps less.</summary>
    internal static readonly DependencyProperty EdgeProperty = DependencyProperty.RegisterAttached(
        "Edge", typeof(double), typeof(Sheet), new FrameworkPropertyMetadata(24d, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
    internal static double GetEdge(DependencyObject element) => (double)element.GetValue(EdgeProperty);

    public Sheet() => Lay(this, true);

    /// <summary>Make a border the sheet, or take that away again. Its line lies outside at the edges of the window, where nobody sees it.</summary>
    internal static void Lay(Border border, bool on)
    {
        border.CornerRadius = on ? new CornerRadius(Corner, Corner, 0, 0) : default;
        border.BorderThickness = new Thickness(on ? 1 : 0);
        border.Margin = on ? new Thickness(-1, 0, -1, -1) : default;
        // What scrolls ends a little below the round corners.
        border.Padding = new Thickness(0, on ? 4 : 0, 0, 0);
        border.SetResourceReference(BorderBrushProperty, "border");
        border.SetResourceReference(BackgroundProperty, on ? "canvas" : "surface-soft");
        border.SetResourceReference(Theme.GroupProperty, on ? "surface-soft" : "canvas");
    }
}

/// <summary>A border whose fill also covers the line around it. That line shows only in contrast, and without this the fill would end one pixel earlier than everything else.</summary>
internal class Tile : Border
{
    /// <summary>Make a border a group: a ground of its own, and a frame only in contrast.</summary>
    public static void Group(Border border)
    {
        (border.BorderThickness, border.CornerRadius) = (new Thickness(1), new CornerRadius(12));
        border.SetResourceReference(BorderBrushProperty, "quiet-line");
        border.SetBinding(BackgroundProperty, new Binding { Path = new PropertyPath(Theme.GroupProperty), RelativeSource = RelativeSource.Self });
    }

    public static void Fill(Border border, DrawingContext dc) =>
        dc.DrawRoundedRectangle(border.Background, null, new Rect(border.RenderSize), border.CornerRadius.TopLeft, border.CornerRadius.TopLeft);

    protected override void OnRender(DrawingContext dc)
    {
        Fill(this, dc);
        base.OnRender(dc);
    }
}
