using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Jsy.Desktop;

/// <summary>The room between the parts of a <see cref="Stack"/>.</summary>
public enum Gap
{
    /// <summary>For parts that belong together, such as a word and its button.</summary>
    Tight,
    /// <summary>For the fields of a form and the content of a panel.</summary>
    Usual,
    /// <summary>For separate parts of a page.</summary>
    Wide
}

/// <summary>
/// Parts below each other with an even room between them, for example the content of a <see cref="SidePanel"/>.
/// A heading gets more room above it, small text stays with the part above it, and lines such as <see cref="PanelLine"/> stand directly below each other.
/// Margins of the parts are left out, and a button keeps its own width. So a page needs no numbers.
/// On a wide page a list or an answer takes the whole width. Words and fields end where a line gets too long to read.
/// </summary>
public sealed class Stack : Panel
{
    /// <summary>The longest line that is still easy to read.</summary>
    internal const double Reading = 760;

    private static readonly DependencyProperty RoomProperty = DependencyProperty.Register(
        "Room", typeof(double), typeof(Stack), new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    private static readonly DependencyProperty SectionProperty = DependencyProperty.Register(
        "Section", typeof(double), typeof(Stack), new FrameworkPropertyMetadata(32d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(Gap), typeof(Stack), new PropertyMetadata(Gap.Usual, (d, _) => ((Stack)d).Follow()));

    public Gap Gap { get => (Gap)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    public Stack()
    {
        SetResourceReference(SectionProperty, "section");
        Follow();
    }

    /// <param name="parts">What stands below each other, from the top. A null is left out.</param>
    public Stack(params UIElement?[] parts) : this()
    {
        ArgumentNullException.ThrowIfNull(parts);
        foreach (var part in parts.OfType<UIElement>()) Children.Add(part);
    }

    private void Follow() => SetResourceReference(RoomProperty, Gap switch { Gap.Tight => "inline", Gap.Wide => "section", _ => "gap" });

    private IEnumerable<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(part => part.Visibility != Visibility.Collapsed);

    private double Between(UIElement above, UIElement below)
    {
        // Between the parts of a form there is a little more than between two controls in a row.
        double room = (double)GetValue(RoomProperty) + (Gap == Gap.Usual ? 2 : 0), near = Math.Min(room, 8);
        if (IsLine(above) && IsLine(below)) return 0;
        if (above is Fact && below is Fact || above is ProgressBar || below is ProgressBar) return 10;
        if (above is Separator) return room;
        if (IsHeading(below)) return Math.Max(room, (double)GetValue(SectionProperty));
        if (IsHeading(above)) return IsLine(below) ? 2 : near;
        if (above is PageTitle || below is Separator) return Math.Max(room, 16);
        if (below is TextBlock { FontSize: < 16 }) return 4;
        if (below is ProgressStep or StepList) return Math.Min(room, 6);
        if (below is ChoiceGroup) return room + 4;
        if (above is ChoiceGroup) return room + 2;
        if (IsChoice(above) && IsChoice(below)) return 6;
        return above is TextBlock && below is TextBlock ? near : room;
    }

    private static bool IsLine(UIElement part) => part is ILine and not PanelLine { IsBoxed: true };
    /// <summary>A heading, also one with a button at the other end of its line.</summary>
    private static bool IsHeading(UIElement part) => AutomationProperties.GetHeadingLevel(part is Ends { Start: { } start } ? start : part) != AutomationHeadingLevel.None;
    private static bool IsChoice(UIElement part) => part is CheckBox or RadioButton or ChoiceField;
    private static bool IsRead(UIElement part) => part is TextBlock or Field or FieldPair or PathField or Fact or Fingerprint or FingerprintComparison or ChoiceGroup || IsChoice(part);
    private static double Wide(UIElement part, double width) => IsRead(part) ? Math.Min(width, Reading) : width;

    protected override Size MeasureOverride(Size available)
    {
        double width = 0, height = 0;
        UIElement? above = null;
        foreach (UIElement part in InternalChildren)
        {
            var size = Bare.Measure(part, new Size(Wide(part, available.Width), double.PositiveInfinity));
            if (part.Visibility == Visibility.Collapsed) continue;
            width = Math.Max(width, size.Width);
            height += size.Height + (above is null ? 0 : Between(above, part));
            above = part;
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double top = 0;
        UIElement? above = null;
        foreach (var part in Shown)
        {
            if (above is not null) top += Between(above, part);
            var wanted = Bare.Size(part);
            bool whole = part is not ButtonBase button || part is ILine || button.HorizontalAlignment != HorizontalAlignment.Stretch;
            Bare.Arrange(part, new Rect(0, top, whole ? Wide(part, size.Width) : Math.Min(size.Width, wanted.Width), wanted.Height));
            top += wanted.Height;
            above = part;
        }
        return size;
    }
}

/// <summary>Parts beside each other with an even room between them, for example buttons. What does not fit goes to the next line. Margins of the parts are left out.</summary>
public sealed class Cluster : Panel
{
    private const double Room = 8;

    public Cluster() { }

    /// <param name="parts">What stands beside each other, from the left. A null is left out.</param>
    public Cluster(params UIElement?[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        foreach (var part in parts.OfType<UIElement>()) Children.Add(part);
    }

    private IEnumerable<List<UIElement>> Lines(double width)
    {
        var line = new List<UIElement>();
        double used = 0;
        foreach (UIElement part in InternalChildren)
        {
            if (part.Visibility == Visibility.Collapsed) continue;
            double wanted = Bare.Size(part).Width;
            if (line.Count > 0 && used + Room + wanted > width + .01)
            {
                yield return line;
                (line, used) = ([], 0);
            }
            used += wanted + (line.Count > 0 ? Room : 0);
            line.Add(part);
        }
        if (line.Count > 0) yield return line;
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement part in InternalChildren) Bare.Measure(part, new Size(available.Width, double.PositiveInfinity));
        double width = 0, height = 0;
        foreach (var line in Lines(available.Width))
        {
            width = Math.Max(width, line.Sum(part => Bare.Size(part).Width) + (line.Count - 1) * Room);
            height += line.Max(part => Bare.Size(part).Height) + (height > 0 ? Room : 0);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double top = 0;
        foreach (var line in Lines(size.Width))
        {
            double tall = line.Max(part => Bare.Size(part).Height);
            // At the right the last button of every line is there, also when they need two lines.
            double left = HorizontalAlignment == HorizontalAlignment.Right ? Math.Max(0, size.Width - line.Sum(part => Bare.Size(part).Width) - (line.Count - 1) * Room) : 0;
            foreach (var part in line)
            {
                var wanted = Bare.Size(part);
                double width = Math.Min(wanted.Width, size.Width);
                Bare.Arrange(part, new Rect(left, top + (tall - wanted.Height) / 2, width, wanted.Height));
                left += width + Room;
            }
            top += tall + Room;
        }
        return size;
    }
}

/// <summary>
/// The two ends of a row: the first part at the left and the second at the right, for example a search and the main button.
/// When a wide second part would leave too little room for the first, it goes below. Margins of the parts are left out.
/// </summary>
public sealed class Ends : Panel
{
    private readonly UIElement start, end;
    private readonly double gap;
    private bool below;

    public Ends(UIElement start, UIElement end) : this(start, end, 12) { }

    internal Ends(UIElement start, UIElement end, double gap)
    {
        this.start = start ?? throw new ArgumentNullException(nameof(start));
        this.end = end ?? throw new ArgumentNullException(nameof(end));
        this.gap = gap;
        Children.Add(start);
        Children.Add(end);
    }

    /// <summary>The first part inside the row, for something that stands beside its first line.</summary>
    internal double StartTop => below ? 0 : Math.Max(0, (DesiredSize.Height - StartHeight) / 2);
    internal UIElement Start => start;
    internal double StartHeight => Bare.Size(start).Height;

    /// <summary>The room above the second part when it stands below.</summary>
    private const double Under = 8;

    /// <summary>The second part would leave too little room for the first.</summary>
    private bool GoesBelow(double width)
    {
        var endless = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double last = Bare.Measure(end, endless).Width, first = Bare.Measure(start, endless).Width;
        // A short second part keeps its place and the words beside it wrap.
        double least = start is SearchField ? Math.Min(first, SearchField.Least) : first;
        return first > 0 && last > 0 && least + gap + last > width + .01 && last > width * .4;
    }

    protected override Size MeasureOverride(Size available)
    {
        bool wide = GoesBelow(available.Width);
        double last = Bare.Size(end).Width, room = Bare.Size(start).Width > 0 && last > 0 ? gap : 0;
        below = room > 0 && wide;
        // The limit is the room that there is, never the width that the part has now. With that, words that get longer later could not ask for more, and they would be cut.
        var ends = Bare.Measure(end, new Size(available.Width, double.PositiveInfinity));
        // Some parts take all the room they get. Their own width is enough here.
        if (ends.Width > last + .01) ends = Bare.Measure(end, new Size(last, double.PositiveInfinity));
        var starts = Bare.Measure(start, new Size(below ? available.Width : Math.Max(0, available.Width - room - ends.Width), double.PositiveInfinity));
        return below
            ? new Size(Math.Max(starts.Width, ends.Width), starts.Height + Under + ends.Height)
            : new Size(starts.Width + room + ends.Width, Math.Max(starts.Height, ends.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        Size starts = Bare.Size(start), ends = Bare.Size(end);
        if (below)
        {
            Bare.Arrange(start, new Rect(0, 0, size.Width, starts.Height));
            Bare.Arrange(end, new Rect(0, starts.Height + Under, Math.Min(ends.Width, size.Width), ends.Height));
            return size;
        }
        double left = Math.Max(0, size.Width - ends.Width);
        Bare.Arrange(start, new Rect(0, (size.Height - starts.Height) / 2, Math.Max(0, ends.Width > 0 ? left - gap : left), starts.Height));
        Bare.Arrange(end, new Rect(left, (size.Height - ends.Height) / 2, ends.Width, ends.Height));
        return size;
    }
}

/// <summary>The strip at the lower end of a panel or a guide, for its messages and buttons, with a line above. While nothing in it shows there is no strip and no line.</summary>
internal sealed class Strip : Border
{
    public Strip()
    {
        BorderThickness = new Thickness(0, 1, 0, 0);
        SetResourceReference(BorderBrushProperty, "border");
    }

    protected override Size MeasureOverride(Size available)
    {
        var size = base.MeasureOverride(available);
        return Child is { DesiredSize.Height: > 0 } ? size : default;
    }

    protected override void OnRender(System.Windows.Media.DrawingContext dc)
    {
        if (ActualHeight > 0) base.OnRender(dc);
    }
}

/// <summary>A part that spans the width and has its own room above and below. Between two of them there is no other room.</summary>
internal interface ILine;

/// <summary>Room around one part, which goes away together with the part. The margin of the part is left out.</summary>
internal sealed class Slot : Decorator
{
    private Thickness room;

    public Slot() { }
    public Slot(double left, double top, double right, double bottom) => room = new Thickness(left, top, right, bottom);

    public Thickness Room
    {
        set
        {
            if (room == value) return;
            room = value;
            InvalidateMeasure();
        }
    }

    /// <summary>A text, an element or nothing.</summary>
    public object? Content
    {
        get => Child is TextBlock { Tag: Slot } text ? text.Said() : Child;
        set
        {
            Child = value switch
            {
                null or "" => null,
                string words => Text(words),
                UIElement element => element,
                _ => throw new ArgumentException("Supply a text or an element.", nameof(value))
            };
            Visibility = Child is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private TextBlock Text(string words)
    {
        var text = Words.Small(words);
        text.Tag = this;
        return text;
    }

    /// <summary>The child also stays away from the edges of the sheet, at the left and at the right.</summary>
    public bool KeepsEdge
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateMeasure();
        }
    }

    private double Left => room.Left + (KeepsEdge ? Sheet.GetEdge(this) : 0);
    private double Across => room.Left + room.Right + (KeepsEdge ? 2 * Sheet.GetEdge(this) : 0);

    protected override Size MeasureOverride(Size available)
    {
        if (Child is null) return default;
        double across = Across, along = room.Top + room.Bottom;
        var size = Bare.Measure(Child, new Size(Math.Max(0, available.Width - across), Math.Max(0, available.Height - along)));
        return Child.Visibility == Visibility.Collapsed ? default : new Size(size.Width + across, size.Height + along);
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (Child is not null)
            Bare.Arrange(Child, new Rect(Left, room.Top, Math.Max(0, size.Width - Across), Math.Max(0, size.Height - room.Top - room.Bottom)));
        return size;
    }
}

/// <summary>A child without its margin, so that only the panel around it decides about the room.</summary>
internal static class Bare
{
    public static Size Measure(UIElement part, Size room)
    {
        var margin = Margin(part);
        part.Measure(new Size(Math.Max(0, room.Width + margin.Left + margin.Right), Math.Max(0, room.Height + margin.Top + margin.Bottom)));
        return Size(part);
    }

    public static Size Size(UIElement part)
    {
        var margin = Margin(part);
        return new Size(Math.Max(0, part.DesiredSize.Width - margin.Left - margin.Right), Math.Max(0, part.DesiredSize.Height - margin.Top - margin.Bottom));
    }

    public static void Arrange(UIElement part, Rect place)
    {
        var margin = Margin(part);
        part.Arrange(new Rect(place.X - margin.Left, place.Y - margin.Top,
            Math.Max(0, place.Width + margin.Left + margin.Right), Math.Max(0, place.Height + margin.Top + margin.Bottom)));
    }

    private static Thickness Margin(UIElement part) => part is FrameworkElement { Visibility: not Visibility.Collapsed } element ? element.Margin : default;
}
