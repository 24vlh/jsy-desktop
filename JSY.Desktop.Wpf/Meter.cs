using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>How full something is, for example a disk: a text with a thin bar below. It is not progress, and a screen reader reads it as one text.</summary>
public sealed class Meter : StackPanel
{
    private readonly TextBlock text = Words.Small("", muted: false), wrong = Words.Small("");
    private readonly ProgressBar bar = new() { Minimum = 0, Maximum = 1, Margin = new Thickness(0, 4, 0, 2) };
    private readonly Stripes stripes = new() { Margin = new Thickness(0, 4, 0, 2) };
    private double warnAt = .9, more;
    private string name = "";

    /// <param name="share">From 0 for empty to 1 for full.</param>
    /// <param name="text">For example "42.1 of 64 GB".</param>
    public Meter(double share = 0, string text = "")
    {
        VerticalAlignment = VerticalAlignment.Center;
        this.text.SetResourceReference(TextBlock.ForegroundProperty, "text");
        wrong.SetResourceReference(TextBlock.ForegroundProperty, "negative");
        Children.Add(this.text);
        Children.Add(new Grid { Children = { bar, stripes } });
        Children.Add(wrong);
        (Share, Text) = (share, text);
    }

    public double Share
    {
        get => bar.Value;
        set
        {
            if (value is not (>= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(value));
            bar.Value = value;
            Draw();
        }
    }

    /// <summary>
    /// A second share, drawn with stripes: what is about to come, such as a copy of 42 GB, or below zero what can be freed.
    /// When both together are more than all there is, the bar is red and a line below says that there is not enough room. Name the amounts in <see cref="Text"/>.
    /// </summary>
    public double More
    {
        get => more;
        set
        {
            more = double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
            Draw();
        }
    }

    /// <summary>What is used and what comes is more than all there is.</summary>
    public bool IsTooMuch => Share + more > 1;

    /// <summary>The words above the bar. Without them the bar says "42 % full".</summary>
    public string Text
    {
        get;
        set
        {
            field = value ?? "";
            Draw();
        }
    } = "";

    /// <summary>From this share on the bar has the colour of a warning.</summary>
    public double WarnAt { get => warnAt; set { warnAt = value; Draw(); } }

    private void Draw()
    {
        string colour = IsTooMuch ? "negative" : Share + Math.Max(0, more) >= warnAt ? "warning" : "accent";
        bar.SetResourceReference(Control.ForegroundProperty, colour);
        stripes.Show(Math.Min(Share, Share + more), Math.Min(1, Math.Max(Share, Share + more)), colour, freed: more < 0);
        wrong.Text = IsTooMuch ? Lang.Say("meter.tooMuch") : "";
        wrong.Visibility = IsTooMuch ? Visibility.Visible : Visibility.Collapsed;
        string full = Lang.Say("meter.full", (int)Math.Round(Share * 100));
        // The empty part of the bar is faint, so the amount always stands beside it in words.
        text.Text = Text.Length > 0 ? Text : full;
        Accessibility.Name(this, ref name, string.Join(", ", new[] { Text, full, wrong.Text }.Where(part => part.Length > 0)));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Text, whole: true);
}

/// <summary>The part of a bar that comes or goes. Stripes tell it from the solid part without colour.</summary>
internal sealed class Stripes : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = Brush("Ink"), GroundProperty = Brush("Ground");
    private double from, to;
    private bool freed;

    private static DependencyProperty Brush(string name) =>
        DependencyProperty.Register(name, typeof(Brush), typeof(Stripes), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Stripes()
    {
        IsHitTestVisible = false;
        SetResourceReference(GroundProperty, "raised");
    }

    public void Show(double from, double to, string colour, bool freed)
    {
        (this.from, this.to, this.freed) = (Math.Max(0, from), to, freed);
        SetResourceReference(InkProperty, colour);
        Visibility = to > from ? Visibility.Visible : Visibility.Collapsed;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (GetValue(InkProperty) is not Brush ink || GetValue(GroundProperty) is not Brush ground) return;
        double left = from * ActualWidth, right = to * ActualWidth, high = ActualHeight;
        if (right - left < 1) return;
        // The bar itself has round ends, and the stripes stay inside them.
        dc.PushClip(new RectangleGeometry(new Rect(RenderSize), high / 2, high / 2));
        dc.PushClip(new RectangleGeometry(new Rect(left, 0, right - left, high)));
        dc.DrawRectangle(ground, null, new Rect(left, 0, right - left, high));
        var pen = new Pen(ink, freed ? 1 : 2);
        for (double x = left - high; x < right; x += 5) dc.DrawLine(pen, new Point(x, high), new Point(x + high, 0));
        dc.DrawLine(new Pen(ink, 1), new Point(left, .5), new Point(right, .5));
        dc.DrawLine(new Pen(ink, 1), new Point(left, high - .5), new Point(right, high - .5));
        dc.Pop();
        dc.Pop();
    }
}
