using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Jsy.Desktop;

/// <summary>
/// A line drawing in the colours of the look, for example a device for a <see cref="NumberedPicture"/>. Each part takes a colour by its name, so the drawing fits light, dark and contrast by itself.
/// The parts are written in the short path language of WPF, such as "M 0,0 H 200 V 80 H 0 Z".
/// </summary>
public sealed class LookDrawing : Viewbox
{
    private readonly Canvas parts;

    /// <param name="width">The width of the drawing in its own units.</param>
    /// <param name="height">Its height.</param>
    public LookDrawing(double width, double height)
    {
        Stretch = Stretch.Uniform;
        Child = parts = new Canvas { Width = width, Height = height };
    }

    /// <summary>An area with a colour of the look, for example "surface", and a line around it.</summary>
    public LookDrawing Fill(string colour, string path, string line = "", double thickness = 1.5)
    {
        var part = Add(path);
        part.SetResourceReference(Shape.FillProperty, colour);
        return line.Length > 0 ? Draw(part, line, thickness) : this;
    }

    /// <summary>A line with a colour of the look, for example "border-strong".</summary>
    public LookDrawing Line(string colour, string path, double thickness = 1.5) => Draw(Add(path), colour, thickness);

    /// <summary>A few letters in the drawing, for example the name of a socket.</summary>
    public LookDrawing Text(string words, double left, double top, double size = 11, string colour = "text-muted")
    {
        var text = new TextBlock { Text = words, FontSize = size };
        text.SetResourceReference(TextBlock.ForegroundProperty, colour);
        Canvas.SetLeft(text, left);
        Canvas.SetTop(text, top);
        parts.Children.Add(text);
        return this;
    }

    private Path Add(string path)
    {
        var part = new Path { Data = Geometry.Parse(path), StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        parts.Children.Add(part);
        return part;
    }

    private LookDrawing Draw(Path part, string colour, double thickness)
    {
        part.StrokeThickness = thickness;
        part.SetResourceReference(Shape.StrokeProperty, colour);
        return this;
    }
}

/// <summary>
/// The small light of a device and how it blinks, for a <see cref="Choice.Card(string, FrameworkElement, string, string)"/>. The strip below it shows the same rhythm as a drawing,
/// so it can be read when nothing moves: Windows shows no animations, over remote desktop, or for somebody who looks away from anything that blinks.
/// </summary>
public sealed class LightSign : StackPanel
{
    private const int Beat = 125;
    private readonly Ellipse light = new() { Width = 16, Height = 16, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
    private readonly Ellipse glow = new() { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
    private readonly string rhythm;

    /// <param name="rhythm">On is "#" and off is ".", each for an eighth of a second. "#" is steady, "." is dark, "#.#....." are two beats a second.</param>
    /// <param name="colour">A colour of the look: "negative" for red, "positive" for green, "warning" for yellow.</param>
    public LightSign(string rhythm, string colour = "negative")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rhythm);
        if (rhythm.Any(sign => sign is not ('#' or '.'))) throw new ArgumentException("Write # for on and . for off.", nameof(rhythm));
        this.rhythm = rhythm;
        light.SetResourceReference(Shape.StrokeProperty, "border-strong");
        light.SetResourceReference(Shape.FillProperty, "surface");
        glow.SetResourceReference(Shape.FillProperty, colour);
        Width = 48;
        Children.Add(new Grid { Children = { light, glow } });
        Children.Add(Strip(colour));
        Rest();
        IsVisibleChanged += (_, _) => { if (IsVisible) Blink(); else Rest(); };
    }

    /// <summary>The rhythm of two seconds, as blocks on a line.</summary>
    private Canvas Strip(string colour)
    {
        const int beats = 16;
        double one = Width / beats;
        var strip = new Canvas { Width = Width, Height = 8 };
        var ground = new Rectangle { Width = Width, Height = 1.5 };
        ground.SetResourceReference(Shape.FillProperty, "border-strong");
        Canvas.SetTop(ground, 6.5);
        strip.Children.Add(ground);
        for (int from = 0; from < beats;)
        {
            int to = from;
            while (to < beats && rhythm[to % rhythm.Length] == '#') to++;
            if (to > from)
            {
                var block = new Rectangle { Width = (to - from) * one, Height = 8 };
                block.SetResourceReference(Shape.FillProperty, colour);
                Canvas.SetLeft(block, from * one);
                strip.Children.Add(block);
            }
            from = to + 1;
        }
        return strip;
    }

    private bool IsSteady => !rhythm.Contains('.') || !rhythm.Contains('#');

    private void Rest()
    {
        glow.BeginAnimation(OpacityProperty, null);
        glow.Opacity = rhythm.Contains('#') ? 1 : 0;
    }

    private void Blink()
    {
        if (IsSteady || !Motion.IsOn) return;
        var way = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(Beat * rhythm.Length), RepeatBehavior = RepeatBehavior.Forever };
        for (int i = 0; i < rhythm.Length; i++) way.KeyFrames.Add(new DiscreteDoubleKeyFrame(rhythm[i] == '#' ? 1 : 0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Beat * i))));
        // It changes eight times a second, so more pictures would show nothing new.
        System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(way, 1000 / Beat * 2);
        glow.BeginAnimation(OpacityProperty, way);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Image);
}
