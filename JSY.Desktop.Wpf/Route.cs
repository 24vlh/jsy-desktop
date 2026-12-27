using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Jsy.Desktop;

/// <summary>How two ends of a <see cref="Route"/> stand to each other.</summary>
public enum RouteState { Ready, Running, Connected, NotConnected, Done, Stopped, Failed }

/// <summary>
/// From here to there: two ends and an arrow between them that shows what is between them. For connecting, copying, moving, exporting and restoring.
/// The ends stand beside each other when there is room, and below each other in a panel. The state is always said in words too.
/// </summary>
public sealed class Route : Panel
{
    private readonly Track track = new();
    private readonly Symbol sign = new("", 20);
    private readonly Spinner ring = new() { Width = 20, Height = 20 };
    private readonly Ellipse round = new();
    private readonly Grid badge;
    private readonly TextBlock words = Words.Small("", muted: false);
    private RouteState state;
    private string said = "", name = "";
    private Job? job;
    private string doing = "";
    private const double Beside = 620, Between = 148, High = 52;

    /// <param name="from">Symbol, title, second line, and at its end a button or menu that chooses another one.</param>
    public Route(PanelLine from, PanelLine to)
    {
        (From, To) = (from ?? throw new ArgumentNullException(nameof(from)), to ?? throw new ArgumentNullException(nameof(to)));
        From.IsBoxed = To.IsBoxed = true;
        ring.SetResourceReference(Control.ForegroundProperty, "accent");
        round.SetResourceReference(Shape.FillProperty, "raised");
        badge = new Grid { Width = 32, Height = 32, Children = { round, sign, ring } };
        sign.HorizontalAlignment = ring.HorizontalAlignment = HorizontalAlignment.Center;
        sign.VerticalAlignment = VerticalAlignment.Center;
        words.TextAlignment = TextAlignment.Center;
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        foreach (var part in (UIElement[])[From, track, badge, words, To]) Children.Add(part);
        Loaded += (_, _) => Hear(job);
        Unloaded += (_, _) => { if (job is not null) job.Changed -= Draw; };
        Refresh();
    }

    public PanelLine From { get; }
    public PanelLine To { get; }

    public RouteState State
    {
        get => state;
        set
        {
            if (state == value) return;
            state = value;
            Refresh();
            Accessibility.Announce(this);
        }
    }

    /// <summary>What to say in place of the usual words of the state, for example "Copying, 42 %". Empty says the usual ones.</summary>
    public string Text { get => said; set { said = value ?? ""; Refresh(); } }

    /// <summary>Show a <see cref="Job"/>: running with its percent, then done, stopped or failed. It changes with the job.</summary>
    /// <param name="doing">One word for what happens, for example "Copying".</param>
    public void Follow(Job? job, string doing = "")
    {
        if (this.job is not null) this.job.Changed -= Draw;
        (this.job, this.doing) = (job, doing);
        if (IsLoaded) Hear(job);
        else Draw();
    }

    private void Hear(Job? job)
    {
        if (job is null) return;
        job.Changed -= Draw;
        job.Changed += Draw;
        Draw();
    }

    private void Draw()
    {
        if (job is null) return;
        State = job.State switch
        {
            JobState.Done => RouteState.Done,
            JobState.Stopped => RouteState.Stopped,
            JobState.Failed or JobState.Partly or JobState.Unknown => RouteState.Failed,
            _ => RouteState.Running
        };
        string what = job.State == JobState.Running && doing.Length > 0 ? doing : job.StateText;
        Text = !job.IsActive ? "" : job.Percent is { } percent ? $"{what}, {Lang.Percent(percent)}" : what;
    }

    private void Refresh()
    {
        bool running = state == RouteState.Running;
        var (glyph, colour) = state switch
        {
            RouteState.Connected => ("connection", "positive"),
            RouteState.Done => ("check", "positive"),
            RouteState.NotConnected => ("offline", "text-muted"),
            RouteState.Stopped => ("pause", "text-muted"),
            RouteState.Failed => ("error", "negative"),
            _ => ("", "text-muted")
        };
        track.Show(state is RouteState.NotConnected or RouteState.Stopped or RouteState.Failed, state is RouteState.Connected or RouteState.Done ? "positive" : running ? "accent" : "border-strong");
        sign.Glyph = glyph;
        sign.SetResourceReference(Control.ForegroundProperty, colour);
        round.SetResourceReference(Shape.StrokeProperty, state is RouteState.Connected or RouteState.Done ? "positive" : running ? "accent" : "border-strong");
        badge.Visibility = state == RouteState.Ready ? Visibility.Collapsed : Visibility.Visible;
        ring.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        sign.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        string usual = Lang.Say("route." + char.ToLowerInvariant(state.ToString()[0]) + state.ToString()[1..]);
        words.Text = said.Length > 0 ? said : state == RouteState.Ready ? "" : usual;
        words.SetResourceReference(TextBlock.ForegroundProperty, state == RouteState.Failed ? "negative" : "text");
        Accessibility.Name(this, ref name, string.Join(" · ", new[] { Lang.Say("route.to", From.Title, To.Title), said.Length > 0 ? said : usual }));
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? Beside : available.Width;
        if (width >= Beside)
        {
            double each = (width - Between) / 2;
            var one = Bare.Measure(From, new Size(each, double.PositiveInfinity));
            var other = Bare.Measure(To, new Size(each, double.PositiveInfinity));
            badge.Measure(new Size(32, 32));
            var text = Bare.Measure(words, new Size(Between - 16, double.PositiveInfinity));
            track.Measure(new Size(Between, 32));
            // The words stand below the arrow, and the arrow in the middle of both ends.
            return new Size(width, Math.Max(Math.Max(one.Height, other.Height), text.Height > 0 ? 2 * (20 + text.Height) : 32));
        }
        var first = Bare.Measure(From, new Size(width, double.PositiveInfinity));
        var last = Bare.Measure(To, new Size(width, double.PositiveInfinity));
        badge.Measure(new Size(32, 32));
        track.Measure(new Size(32, High));
        var beside = Bare.Measure(words, new Size(Math.Max(0, width - 14 - 32 - 10), double.PositiveInfinity));
        return new Size(width, first.Height + Math.Max(High, beside.Height + 12) + last.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        Size first = Bare.Size(From), last = Bare.Size(To), text = Bare.Size(words);
        if (size.Width >= Beside)
        {
            double each = (size.Width - Between) / 2, high = Math.Max(first.Height, last.Height), middle = size.Height / 2;
            // Both ends have one height, so they read as a pair.
            Bare.Arrange(From, new Rect(0, middle - high / 2, each, high));
            Bare.Arrange(To, new Rect(size.Width - each, middle - high / 2, each, high));
            track.Lies = true;
            track.Arrange(new Rect(each + 8, middle - 16, Between - 16, 32));
            badge.Arrange(new Rect(size.Width / 2 - 16, middle - 16, 32, 32));
            Bare.Arrange(words, new Rect(each + 8, middle + 20, Between - 16, text.Height));
            return size;
        }
        double between = Math.Max(High, text.Height + 12);
        Bare.Arrange(From, new Rect(0, 0, size.Width, first.Height));
        Bare.Arrange(To, new Rect(0, first.Height + between, size.Width, last.Height));
        track.Lies = false;
        // Below the symbols of both ends.
        track.Arrange(new Rect(10, first.Height + 4, 32, between - 8));
        badge.Arrange(new Rect(10, first.Height + (between - 32) / 2, 32, 32));
        Bare.Arrange(words, new Rect(52, first.Height + (between - text.Height) / 2, Math.Min(text.Width, size.Width - 52), text.Height));
        return size;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);

    /// <summary>The line with its arrow head. Dashes say that nothing goes through.</summary>
    private sealed class Track : FrameworkElement
    {
        private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Track), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        private bool broken, lies;

        public Track() => IsHitTestVisible = false;

        public bool Lies
        {
            set
            {
                if (lies == value) return;
                lies = value;
                InvalidateVisual();
            }
        }

        public void Show(bool broken, string colour)
        {
            this.broken = broken;
            SetResourceReference(InkProperty, colour);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (GetValue(InkProperty) is not Brush ink) return;
            double length = lies ? ActualWidth : ActualHeight, middle = (lies ? ActualHeight : ActualWidth) / 2;
            if (length < 8) return;
            Point At(double along, double across) => lies ? new Point(along, middle + across) : new Point(middle + across, along);
            var pen = new Pen(ink, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, DashCap = PenLineCap.Flat };
            if (broken) pen.DashStyle = new DashStyle([3, 3], 0);
            dc.DrawLine(pen, At(1, 0), At(length - 2, 0));
            var head = new Pen(ink, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(head, At(length - 7, -5), At(length - 2, 0));
            dc.DrawLine(head, At(length - 7, 5), At(length - 2, 0));
        }
    }
}
