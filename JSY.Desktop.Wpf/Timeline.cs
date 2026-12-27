using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Jsy.Desktop;

/// <summary>
/// What happened and what comes, below each other and joined by a line: the signatures on a document, backups, or the life of a certificate.
/// For running work use <see cref="StepList"/>.
/// </summary>
public sealed class Timeline : StackPanel
{
    /// <param name="points">From the top. Keep one order in the application, usually the newest first for a history and the oldest first for a life.</param>
    public Timeline(params TimelinePoint[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        Set(points);
    }

    /// <summary>Show other points.</summary>
    public void Set(IEnumerable<TimelinePoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        bool held = IsKeyboardFocusWithin;
        Children.Clear();
        var all = points.ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            all[i].Join(i == 0, i == all.Length - 1 ? null : all[i + 1]);
            AutomationProperties.SetPositionInSet(all[i], i + 1);
            AutomationProperties.SetSizeOfSet(all[i], all.Length);
            Children.Add(all[i]);
        }
        if (held && !Accessibility.Holds(this)) Accessibility.Rest(this);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this);

    private sealed class ListPeer(Timeline owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
        protected override string GetClassNameCore() => nameof(Timeline);
    }
}

/// <summary>One point of a <see cref="Timeline"/>: a sign, when, what it is, a second line and an optional button. The time stands above the title, as in JSY CSS, so every text has the whole width.</summary>
public sealed class TimelinePoint : Panel
{
    private readonly Symbol sign = new("", 20);
    // An ordinary point has only a ring. A symbol says that something is well, wrong or worth a look.
    private readonly Ellipse ring = new() { Width = 12, Height = 12, StrokeThickness = 2 };
    private readonly LineWords words = new();
    private readonly TextBlock time = Words.Small("");
    private readonly Slot end = new(), more = new(0, 2, 0, 0) { Visibility = Visibility.Collapsed };
    private readonly Ends row;
    private readonly Joint above = new(), below = new();
    private State state;
    private string glyph = "", name = "";
    private bool ahead;

    /// <param name="time">For example <see cref="Lang.When"/> of a date. It stands above the title.</param>
    /// <param name="end">A button for this point, or null.</param>
    public TimelinePoint(State state, string title, string time = "", string detail = "", object? end = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        words.First.FontWeight = FontWeights.SemiBold;
        words.Children.Insert(0, this.time);
        words.Children.Add(more);
        ring.SetResourceReference(Shape.StrokeProperty, "accent");
        row = new Ends(words, this.end);
        foreach (var part in (UIElement[])[above, below, ring, sign, row]) Children.Add(part);
        (Title, Time, Detail, End, State) = (title, time, detail, end, state);
    }

    public State State { get => state; set { state = value; Draw(); } }

    /// <summary>A symbol in place of the sign that belongs to the state.</summary>
    public string Glyph { get => glyph; set { glyph = value ?? ""; Draw(); } }

    public string Title { get => words.Title; set { words.Title = value; Draw(); } }
    public string Detail { get => words.Detail; set { words.Detail = value; Draw(); } }
    public string Time { get => time.Said(); set { time.Text = value ?? ""; time.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible; Draw(); } }
    public object? End { get => end.Content; set => Accessibility.Swap(this, end, () => end.Content = value); }

    /// <summary>A part of your own below the words, for example a text with links. A screen reader finds it after the point.</summary>
    public object? More { get => more.Content; set => Accessibility.Swap(this, more, () => more.Content = value); }

    /// <summary>It has not happened yet. The point is muted and dashes lead to it.</summary>
    public bool IsAhead { get => ahead; set { ahead = value; Draw(); } }

    private TimelinePoint? next;

    internal void Join(bool first, TimelinePoint? next)
    {
        above.Visibility = first ? Visibility.Collapsed : Visibility.Visible;
        below.Visibility = next is null ? Visibility.Collapsed : Visibility.Visible;
        this.next = next;
        next?.Draw();
        Draw();
    }

    private void Draw()
    {
        var (colour, usual) = state == State.Normal ? ("accent", ahead ? "calendar" : "") : Tone.Of(state);
        sign.Glyph = glyph.Length > 0 ? glyph : usual;
        ring.Visibility = sign.Glyph.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        sign.SetResourceReference(Control.ForegroundProperty, ahead && state == State.Normal ? "text-muted" : colour);
        words.First.SetResourceReference(TextBlock.ForegroundProperty, Tone.Words(state, ahead ? "text-muted" : "text"));
        above.IsBroken = ahead;
        below.IsBroken = next?.ahead == true;
        Accessibility.Name(this, ref name, string.Join(" · ", new[] { Title, Time, ahead ? Lang.Say("timeline.ahead") : "", Detail }.Where(part => !string.IsNullOrEmpty(part))));
    }

    private const double Column = 32, Room = 10;

    protected override Size MeasureOverride(Size available)
    {
        sign.Measure(new Size(20, 20));
        ring.Measure(new Size(20, 20));
        row.Measure(new Size(Math.Max(0, available.Width - Column), double.PositiveInfinity));
        above.Measure(available);
        below.Measure(available);
        return new Size(Column + row.DesiredSize.Width, Math.Max(20, row.DesiredSize.Height) + 2 * Room);
    }

    protected override Size ArrangeOverride(Size size)
    {
        // The sign stands beside the first line, whichever that is.
        double line = (time.Visibility == Visibility.Visible ? time : words.First).LineHeight, top = Room + row.StartTop + (line - 20) / 2;
        sign.Arrange(new Rect(0, top, 20, 20));
        ring.Arrange(new Rect(0, top, 20, 20));
        above.Arrange(new Rect(9, 0, 2, Math.Max(0, top - 4)));
        below.Arrange(new Rect(9, top + 24, 2, Math.Max(0, size.Height - top - 24)));
        row.Arrange(new Rect(Column, Room, Math.Max(0, size.Width - Column), row.DesiredSize.Height));
        return size;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.ListItem);

    /// <summary>The line between two points.</summary>
    private sealed class Joint : FrameworkElement
    {
        private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Joint), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Joint()
        {
            IsHitTestVisible = false;
            // It only leads the eye from one point to the next, so it is as quiet as the lines of a list.
            SetResourceReference(InkProperty, "border");
        }

        public bool IsBroken
        {
            get;
            set
            {
                if (field == value) return;
                field = value;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (GetValue(InkProperty) is not Brush ink || ActualHeight < 1) return;
            var pen = new Pen(ink, 2);
            if (IsBroken) pen.DashStyle = new DashStyle([2, 2], 0);
            dc.DrawLine(pen, new Point(1, 0), new Point(1, ActualHeight));
        }
    }
}
