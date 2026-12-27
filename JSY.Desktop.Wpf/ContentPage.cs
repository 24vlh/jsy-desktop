using System.Windows;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>
/// A page of sections, for example the state of one thing with its details. It begins at the top left like a <see cref="ListPage"/>.
/// A wide window shows the second part beside the first one, a narrow one below it. In a very wide one both grow. The words in a <see cref="Stack"/> never get too long to read.
/// </summary>
public sealed class ContentPage : Grid, IHasNotices
{
    private readonly Slot tools = new() { Room = new Thickness(0, 16, 0, 0), KeepsEdge = true }, notice = new() { Room = new Thickness(0, 12, 0, 0), KeepsEdge = true };
    private readonly Slot place = new(0, 16, 0, 24) { KeepsEdge = true };
    private readonly ScrollViewer scroll;
    private readonly PageRows page;

    /// <param name="main">Usually a <see cref="Stack"/> with Gap.Wide.</param>
    /// <param name="aside">What goes with it: facts, or things to do. Usually a <see cref="Stack"/> too.</param>
    public ContentPage(UIElement main, UIElement? aside = null)
    {
        ArgumentNullException.ThrowIfNull(main);
        tools.Content = null;
        SearchField.SetRoom(tools, 360);
        notice.Child = Notices;
        place.Child = new Columns(this, main, aside);
        scroll = ListPage.Scrolling(place);
        page = new PageRows([tools, notice], [scroll]);
        Children.Add(page.Page);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        page.View = constraint.Height;
        return base.MeasureOverride(constraint);
    }

    /// <summary>What stands above the sections and does not scroll, usually <see cref="Ends"/> or the answer that the page gives.</summary>
    public UIElement? Tools { get => tools.Child; set => Accessibility.Swap(this, tools, () => tools.Content = value); }

    /// <summary>
    /// The first part gets all the room of a wide window, for example two files to compare, a wide table or a drawing. Without it a line ends where the eye would lose it.
    /// Words and fields in a <see cref="Stack"/> keep their reading width also then.
    /// </summary>
    public bool FillsWidth
    {
        get;
        set
        {
            field = value;
            (place.Child as Columns)?.InvalidateMeasure();
        }
    }

    /// <summary>The messages of the page.</summary>
    public NoticeBar Notices { get; } = new();

    /// <summary>Show other sections, for example of another thing. The page begins at its top again.</summary>
    public void Show(UIElement main, UIElement? aside = null)
    {
        ArgumentNullException.ThrowIfNull(main);
        bool held = scroll.IsKeyboardFocusWithin;
        ((Columns)place.Child).Children.Clear();
        place.Child = new Columns(this, main, aside);
        Accessibility.Open(this, held ? () => { if (!Accessibility.Holds(this)) Accessibility.Rest(this); } : null);
    }

    /// <summary>One or two columns from the left. Up to the reading width only the first one grows, then both, until a line of a list gets too long to follow.</summary>
    private sealed class Columns : Panel
    {
        private const double Longest = 1120, Aside = 320, MostAside = 420, Room = 40, Below = 32, Two = 900 - 2 * 24;
        private readonly ContentPage page;

        private double Most => page.FillsWidth ? double.PositiveInfinity : Longest;

        public Columns(ContentPage page, UIElement main, UIElement? aside)
        {
            this.page = page;
            Children.Add(main);
            if (aside is not null) Children.Add(aside);
        }

        private (double Main, double Aside) Widths(double width)
        {
            if (Children.Count < 2 || width < Two) return (Math.Min(Most, width), 0);
            double more = width - Stack.Reading - Room - Aside, aside = Math.Clamp(Aside + more / 4, Aside, MostAside);
            return (Math.Min(Most, width - aside - Room), aside);
        }

        protected override Size MeasureOverride(Size available)
        {
            var (first, second) = Widths(available.Width);
            double high = 0, wide = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                var size = Bare.Measure(Children[i], new Size(i == 1 && second > 0 ? second : first, double.PositiveInfinity));
                high = second > 0 ? Math.Max(high, size.Height) : high + size.Height + (i > 0 ? Below : 0);
                wide = Math.Max(wide, size.Width);
            }
            return new Size(second > 0 ? first + Room + second : wide, high);
        }

        protected override Size ArrangeOverride(Size size)
        {
            var (first, second) = Widths(size.Width);
            double top = 0;
            for (int i = 0; i < Children.Count; i++)
            {
                double high = Bare.Size(Children[i]).Height;
                Bare.Arrange(Children[i], i == 1 && second > 0 ? new Rect(first + Room, 0, second, high) : new Rect(0, top, first, high));
                if (second == 0) top += high + Below;
            }
            return size;
        }
    }
}
