using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Jsy.Desktop;

/// <summary>
/// A button for work that takes time. While IsBusy is set it shows progress and ignores every further press,
/// but stays enabled, so it keeps keyboard focus and its place in the tab order.
/// It uses the same styles as an ordinary button.
/// </summary>
public sealed class BusyButton : Button
{
    private const double Size = 18, Gap = 8;

    /// <summary>The room that the ring takes beside the words.</summary>
    internal const double Ring = Size + Gap;

    private Decorator? slot;
    private bool marked;

    public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(
        nameof(IsBusy), typeof(bool), typeof(BusyButton), new PropertyMetadata(false, (d, _) => ((BusyButton)d).Refresh()));

    /// <summary>Set it before the work starts and clear it when the work ends, also after a failure.</summary>
    public bool IsBusy { get => (bool)GetValue(IsBusyProperty); set => SetValue(IsBusyProperty, value); }

    /// <summary>What a screen reader says while the button is busy, for example "Checking". Without it that is "Busy".</summary>
    public string BusyText { get; set; } = "";

    /// <summary>Enter in a field does not press it. See <see cref="Command.IsDeliberate"/>.</summary>
    internal bool IsDeliberate { get; set; }

    public BusyButton() => SetResourceReference(StyleProperty, typeof(Button));

    /// <summary>Every way to press a button ends here: pointer, keyboard, access key, default button and UI Automation.</summary>
    protected override void OnClick()
    {
        if (!IsBusy) base.OnClick();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (slot != null) slot.Child = null;
        slot = GetTemplateChild("PART_Busy") as Decorator;
        Refresh();
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        Refresh();
    }

    private void Refresh()
    {
        if (IsBusy && AutomationProperties.GetItemStatus(this) == "")
        {
            AutomationProperties.SetItemStatus(this, BusyText.Length > 0 ? BusyText : Lang.Say("button.busy"));
            marked = true;
        }
        else if (!IsBusy && marked)
        {
            ClearValue(AutomationProperties.ItemStatusProperty);
            marked = false;
        }
        if (slot is null) return;
        // An icon button shows the spinner in place of its icon, at the same size. A labelled one shows it before the label.
        var icon = IsBusy ? Content as Symbol : null;
        if (!IsBusy) slot.Child = null;
        else
        {
            // The same ring keeps turning while the label changes.
            var ring = slot.Child as Spinner ?? new Spinner();
            (ring.Width, ring.Height, ring.Margin) = (icon?.Width ?? Size, icon?.Height ?? Size, icon?.Margin ?? new Thickness(0, 0, Gap, 0));
            if (Theme.GetIsFilled(this)) ring.Background = null;
            else ring.SetResourceReference(BackgroundProperty, "ring");
            slot.Child = ring;
        }
        slot.Visibility = IsBusy ? Visibility.Visible : Visibility.Collapsed;
        if (GetTemplateChild("PART_Content") is UIElement content)
            content.Visibility = icon is null ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>
/// A turning ring in the inherited foreground. The background is the colour of the rest of the ring. Without it that is a fainter foreground.
/// It stands still when Windows animations are off.
/// </summary>
internal sealed class Spinner : Control
{
    private const double Thick = 2.5;
    private readonly RotateTransform turn = new();

    public Spinner()
    {
        Focusable = false;
        IsHitTestVisible = false;
        VerticalAlignment = VerticalAlignment.Center;
        RenderTransformOrigin = new Point(.5, .5);
        RenderTransform = turn;
        SetResourceReference(BackgroundProperty, "ring");
        IsVisibleChanged += (_, _) =>
        {
            DoubleAnimation? way = null;
            if (IsVisible && SystemParameters.ClientAreaAnimation)
            {
                way = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever };
                System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(way, Clocks.Pictures);
            }
            turn.BeginAnimation(RotateTransform.AngleProperty, way);
        };
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ForegroundProperty || e.Property == BackgroundProperty) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double half = Math.Min(ActualWidth, ActualHeight) / 2, radius = half - Thick / 2;
        if (radius <= 0) return;
        dc.PushOpacity(Background is null ? .35 : 1);
        dc.DrawEllipse(null, new Pen(Background ?? Foreground, Thick), new Point(half, half), radius, radius);
        dc.Pop();
        var arc = new StreamGeometry();
        using (var path = arc.Open())
        {
            path.BeginFigure(new Point(half, half - radius), false, false);
            path.ArcTo(new Point(half + radius, half), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, new Pen(Foreground, Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }
}
