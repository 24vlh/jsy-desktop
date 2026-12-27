using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// The parts of a page below each other: what stands above the work, the work, and a line at the foot. Usually only the work scrolls, and the rest stays where it is.
/// When too little of the work would show, for example with the largest text or below two messages, the whole page scrolls, and a list in it is as high as the page.
/// What stands around the work decides about that before the work is measured, so both forms can't take turns.
/// </summary>
internal sealed class PageRows : Panel
{
    /// <summary>The names of the columns and three rows, also when every name in them needs two lines.</summary>
    private const double Least = 264;
    /// <summary>The names and one row, with a name in two lines. With less a list shows no record at all.</summary>
    public const double Fewest = 132;
    private readonly UIElement[] above, work;
    private readonly UIElement? foot;
    private double view = double.PositiveInfinity, lent;
    private bool isList;

    /// <param name="above">From the top.</param>
    /// <param name="work">What shares the place between them, for example the list and what says that it is empty.</param>
    public PageRows(UIElement[] above, UIElement[] work, UIElement? foot = null)
    {
        (this.above, this.work, this.foot) = (above, work, foot);
        foreach (var part in above.Concat(work)) Children.Add(part);
        if (foot is not null) Children.Add(foot);
        Page = ListPage.Scrolling(this);
    }

    /// <summary>What goes into the page. It scrolls everything when there is too little room for the work.</summary>
    public ScrollViewer Page { get; }

    /// <summary>How high the page is. The page says it before it measures.</summary>
    public double View
    {
        set
        {
            if (view == value) return;
            view = value;
            InvalidateMeasure();
        }
    }

    /// <summary>
    /// How much of the page a line below it takes for a while. It counts as room for the decision who scrolls, so that line can come and go and nothing else moves.
    /// Only where the parts above would then leave no record in view, the page scrolls as long as it is there. The page says it before it measures.
    /// </summary>
    public double Lent
    {
        set
        {
            if (lent == value) return;
            lent = value;
            InvalidateMeasure();
        }
    }

    /// <summary>
    /// The same line where the page would keep no room for a record beside it, with the largest text in a low window. It then comes last in what scrolls, and what the person looks at stays where it is.
    /// </summary>
    public UIElement? Last
    {
        get;
        set
        {
            if (field == value) return;
            if (field is not null) Children.Remove(field);
            field = value;
            if (field is not null) Children.Add(field);
        }
    }

    /// <summary>The line in <see cref="Last"/> has another height or is empty now. Whoever put it there decides again about its place.</summary>
    public event Action? LastChanged;

    protected override void OnChildDesiredSizeChanged(UIElement child)
    {
        base.OnChildDesiredSizeChanged(child);
        if (child == Last) LastChanged?.Invoke();
    }

    /// <summary>The work makes only the rows that show and scrolls them itself. Everything else, also a short list, gets its whole height when the page scrolls.</summary>
    public bool IsList
    {
        get => isList;
        set
        {
            if (isList == value) return;
            isList = value;
            InvalidateMeasure();
        }
    }

    /// <summary>The usual height, or more when the parts around the work would then leave no room for three rows, for example with the largest text.</summary>
    public double Enough(double width, double usual)
    {
        double rest = Least;
        foreach (var part in foot is null ? above : [.. above, foot])
        {
            part.Measure(new Size(width, double.PositiveInfinity));
            rest += part.DesiredSize.Height;
        }
        return Math.Max(usual, rest);
    }

    /// <summary>The whole page scrolls now.</summary>
    public bool Moves { get; private set; }

    /// <summary>It changed, and the work has not been measured yet.</summary>
    public event Action? Turned;

    protected override Size MeasureOverride(Size available)
    {
        var endless = new Size(available.Width, double.PositiveInfinity);
        double head = 0, wide = 0;
        foreach (var part in above)
        {
            part.Measure(endless);
            (head, wide) = (head + part.DesiredSize.Height, Math.Max(wide, part.DesiredSize.Width));
        }
        foot?.Measure(endless);
        Last?.Measure(endless);
        double end = foot?.DesiredSize.Height ?? 0, room = view - head - end;
        bool moves = Last is not null || head > 0 && (room + lent < Least || room < Fewest);
        if (moves != Moves)
        {
            KeepPlace(moves, head);
            Moves = moves;
            Turned?.Invoke();
        }
        // At its end the page shows the list with the line at the foot, so the list leaves room for that.
        double most = !moves ? Math.Max(0, room) : IsList ? Math.Max(Least, view - end) : double.PositiveInfinity, high = 0;
        foreach (var part in work)
        {
            part.Measure(new Size(available.Width, most));
            // A hidden one keeps its place and has no say.
            if (part.Visibility == Visibility.Visible) (high, wide) = (Math.Max(high, part.DesiredSize.Height), Math.Max(wide, part.DesiredSize.Width));
        }
        double all = head + high + end + (Last?.DesiredSize.Height ?? 0);
        return new Size(wide, double.IsInfinity(view) ? all : Math.Max(view, all));
    }

    protected override Size ArrangeOverride(Size size)
    {
        double top = 0, end = foot?.DesiredSize.Height ?? 0, tail = Last?.DesiredSize.Height ?? 0;
        foreach (var part in above)
        {
            part.Arrange(new Rect(0, top, size.Width, part.DesiredSize.Height));
            top += part.DesiredSize.Height;
        }
        double room = Math.Max(0, size.Height - top - end - tail);
        foreach (var part in work) part.Arrange(new Rect(0, top, size.Width, room));
        foot?.Arrange(new Rect(0, top + room, size.Width, end));
        Last?.Arrange(new Rect(0, top + room + end, size.Width, tail));
        return size;
    }

    /// <summary>What scrolls is another part from now on. The person keeps the place where they read. A list keeps its own.</summary>
    private void KeepPlace(bool moves, double head)
    {
        if (IsList || work.Where(part => part.IsVisible).SelectMany(Accessibility.Scrolling).FirstOrDefault() is not { } inside) return;
        double place = moves ? inside.VerticalOffset > 0 ? inside.VerticalOffset + head : 0 : Page.VerticalOffset - head;
        // It takes the place at the end of this layout. Later it could undo what was shown meanwhile.
        if (place > 0) (moves ? Page : inside).ScrollToVerticalOffset(place);
    }

    /// <summary>Down, the wheel moves the page until the list fills it, and then the list. Up, it is the other way round.</summary>
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (e.Handled || !Moves || Page.ScrollableHeight < 1) return;
        if (e.Delta < 0 ? Page.VerticalOffset > Page.ScrollableHeight - 1 : IsScrolled(e.OriginalSource as DependencyObject)) return;
        Wheel.Pass(e, this, Page);
    }

    /// <summary>Something between the pointer and the page is scrolled itself.</summary>
    private bool IsScrolled(DependencyObject? part)
    {
        for (; part is not null && part != this; part = Accessibility.Parent(part))
            if (part is ScrollViewer { VerticalOffset: > 0 }) return true;
        return false;
    }
}
