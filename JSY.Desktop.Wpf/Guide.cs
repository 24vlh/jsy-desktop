using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// A task in steps, for creating or installing something: Next checks a step, Back and the list lead to every step that was open,
/// and a summary shows everything before the last button does it. The same guide opens again as it was left.
/// For work that a person follows, such as writing a card, the steps can stand in one line above the page, and the last page can be the result.
/// </summary>
public sealed class Guide : Grid
{
    private const double Narrow = 640;
    private readonly Command finish, forward, back, later;
    private readonly List<GuideStep> steps = [];
    private readonly GuideStep summary = new(Lang.Say("guide.summary"), new Stack(), null);
    private readonly Rail rail = new();
    private readonly TextBlock where = Words.Small(""), heading = Words.Heading("");
    private readonly Slot place = new();
    private readonly StateLabel warning = new() { State = State.Caution, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) };
    private readonly TextBlock alone = Words.Small(Lang.Say("guide.alone"));
    private readonly Region area = new();
    private readonly ScrollViewer scroll = new() { Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly NoticeBar own = new();
    private readonly Strip foot = new() { Padding = new Thickness(0, 12, 0, 0) };
    private readonly BusyButton backButton, nextButton, laterButton;
    private NoticeBar notices;
    private GuideStep? now;
    private Command? watched;
    private bool returning;
    private int turn;

    /// <param name="finish">What the last button does. Its words say it, for example "Create the distribution".</param>
    public Guide(Command finish)
    {
        this.finish = finish ?? throw new ArgumentNullException(nameof(finish));
        notices = own;
        forward = new Command(Lang.Say("guide.next"), () => now is { GoesOnByItself: true, Command: { } own } ? own.Run(nextButton) : Forward(true));
        back = new Command(Lang.Say("guide.back"), Back);
        (backButton, nextButton) = (back.Button(), forward.Button(Look.Main));
        later = new Command(Lang.Say("guide.later"), () => Later?.Invoke());
        laterButton = later.Button(Look.Quiet);
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        where.Margin = new Thickness(0, 0, 0, 2);
        heading.Margin = new Thickness(0, 0, 0, 12);
        area.Child = new StackPanel { Children = { where, heading, place, warning, alone } };
        alone.Margin = new Thickness(0, 16, 0, 0);
        AutomationProperties.SetLiveSetting(area, AutomationLiveSetting.Polite);
        // The ring of a field needs a little room at the sides.
        (scroll.Margin, area.Margin) = (new Thickness(-6, 0, -6, 0), new Thickness(6, 0, 6, 6));
        scroll.Content = area;
        SetColumn(scroll, 1);
        SetRow(scroll, 1);
        SetRow(foot, 2);
        SetColumnSpan(foot, 2);
        foreach (var part in (UIElement[])[rail, scroll, foot]) Children.Add(part);
        AutomationProperties.SetName(rail, Lang.Say("guide.steps"));
        rail.NameChanged += Head;
        finish.Changed += Draw;
        Loaded += (_, _) => Draw();
        Foot(null);
        Place();
    }

    /// <summary>
    /// Show the steps in one line above the page and not in a list beside it. For few steps that follow each other by themselves. In a narrow window only the open one keeps its name.
    /// </summary>
    public bool StepsAbove
    {
        get => rail.IsLine;
        set
        {
            rail.IsLine = value;
            Place();
            Draw();
        }
    }

    /// <summary>
    /// A summary shows everything before the last button does it. Set it to false when a step already did the work and the last page is its result:
    /// that page then has the last button.
    /// </summary>
    public bool HasSummary
    {
        get;
        set
        {
            field = value;
            Draw();
        }
    } = true;

    /// <summary>
    /// Go to the next step because the work of this one is done, for example when a card was written or a server answered. It checks this step first, as Next does.
    /// The keyboard goes along when it is in the guide. Otherwise the new step is only read out.
    /// </summary>
    public Task GoOn() => now is null || now == Shown[^1] ? Task.CompletedTask : Forward(IsKeyboardFocusWithin);

    private void Place()
    {
        SetRow(rail, rail.IsLine ? 0 : 1);
        SetColumnSpan(rail, rail.IsLine ? 2 : 1);
        (rail.Width, rail.Margin) = rail.IsLine ? (double.NaN, new Thickness(0, 0, 0, 16)) : (200, new Thickness(0, 0, 24, 0));
    }

    /// <summary>Add a step. All its fields stay as they are while the person goes back and forth.</summary>
    /// <param name="content">Usually a <see cref="Stack"/> with fields.</param>
    /// <param name="check">Runs before Next. It returns what is missing or wrong, in words, or null when the step is good.</param>
    /// <returns>The step, for its line in the summary or to leave it out.</returns>
    [OverloadResolutionPriority(1)]
    public GuideStep AddStep(string name, UIElement content, Func<string?>? check = null) =>
        AddStep(name, content, () => Task.FromResult(check?.Invoke()));

    /// <summary>The same with a check that takes a moment, for example whether a server answers.</summary>
    public GuideStep AddStep(string name, UIElement content, Func<Task<string?>> check)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(check);
        var step = new GuideStep(name, content, check);
        step.Changed += Draw;
        steps.Add(step);
        if (now is null) Turn(step, focus: false);
        else Draw();
        return step;
    }

    /// <summary>
    /// The number of the open step, from 0. Keep it, to go on there after a new start, for example while a person waits for a device. Setting it checks nothing,
    /// and what has no way back stays closed.
    /// </summary>
    public int Step
    {
        get => Math.Max(0, Shown.IndexOf(now!));
        set
        {
            var shown = Shown;
            int to = Math.Clamp(value, 0, shown.Count - 1);
            for (int i = 0; i <= to; i++) shown[i].WasOpen = true;
            for (int i = 0; i < to; i++)
            {
                shown[i].IsDone = true;
                shown[i].WentOn = shown[i].GoesOnByItself;
                if (shown[i].NoReturn.Length > 0) Close(shown[i]);
            }
            Turn(shown[to], focus: IsKeyboardFocusWithin);
        }
    }

    /// <summary>
    /// What happens when the person wants to go on later, for example <c>() => shell.ClosePanel()</c>. Without it there is no such button.
    /// Keep the guide and show it again: the step and everything typed are still there.
    /// </summary>
    public Action? Later
    {
        get;
        set
        {
            field = value;
            Draw();
        }
    }

    /// <summary>Put the guide into a panel. Its buttons and messages take the places that the panel has for them.</summary>
    public void PutInto(SidePanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        Foot(panel);
        // It can come from an earlier panel.
        if (Parent is Panel old) old.Children.Remove(this);
        panel.Body = this;
    }

    private void Foot(SidePanel? panel)
    {
        foot.Child = null;
        foreach (var button in (Button[])[laterButton, backButton, nextButton]) (button.Parent as Panel)?.Children.Remove(button);
        foot.Visibility = panel is null ? Visibility.Visible : Visibility.Collapsed;
        notices = panel?.Notices ?? own;
        laterButton.HorizontalAlignment = panel is null ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        if (panel is not null) panel.SetButtons(laterButton, backButton, nextButton);
        else
        {
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { backButton, nextButton } };
            (laterButton.Margin, backButton.Margin, nextButton.Margin) = (default, default, new Thickness(8, 0, 0, 0));
            foot.Child = new StackPanel { Children = { own, new Ends(laterButton, right) } };
        }
    }

    /// <summary>What the other steps contain. Only the open one is in the window, and a panel that closes empties the secrets of all.</summary>
    internal IEnumerable<UIElement> Away => steps.Where(step => step.Content != place.Child).Select(step => step.Content);

    private List<GuideStep> Shown => HasSummary || steps.Count == 0 ? [.. steps.Where(step => !step.IsHidden), summary] : [.. steps.Where(step => !step.IsHidden)];

    private void Back()
    {
        turn++;
        returning = false;
        if (Before is { } before) Turn(before, focus: true);
    }

    /// <summary>The last step before this one where the person did something. One that went on by itself would only do that again.</summary>
    private GuideStep? Before => Shown.Take(Step).LastOrDefault(step => !step.WentOn) is { IsClosed: false } step ? step : null;

    /// <summary>Nobody can go back behind this step any more.</summary>
    private void Close(GuideStep last)
    {
        foreach (var step in Shown)
        {
            step.IsClosed = true;
            if (step == last) return;
        }
    }

    private async Task Forward(bool focus)
    {
        if (now is null) return;
        int mine = ++turn;
        if (now == Shown[^1])
        {
            // An answer that was good can be wrong by now, for example after a change in an earlier step.
            foreach (var step in Shown.Where(step => step != summary && !step.IsClosed))
                if (!await Good(step, mine)) return;
            await finish.Run(nextButton);
            return;
        }
        if (!await Good(now, mine)) return;
        bool home = returning;
        returning = false;
        now.WentOn = now.GoesOnByItself;
        if (now.NoReturn.Length > 0) Close(now);
        Turn(home ? summary : Shown[Step + 1], focus);
    }

    /// <summary>Check a step. When something is wrong it opens, says what, and the keyboard goes to the field.</summary>
    private async Task<bool> Good(GuideStep step, int mine)
    {
        notices.Clear("guide");
        string? wrong = await step.Check!();
        // The person went back meanwhile, so the answer does not matter any more.
        if (mine != turn) return false;
        step.IsDone = string.IsNullOrEmpty(wrong);
        if (string.IsNullOrEmpty(wrong)) return true;
        if (step != now)
        {
            returning = now == summary;
            Turn(step, focus: true);
        }
        notices.Tell(Outcome.Failure, wrong, subject: "guide");
        UpdateLayout();
        if (Invalid(place) is { } field)
        {
            field.Focus();
            // With its label, which says what to enter.
            Accessibility.Show(Accessibility.Labelled(field));
        }
        return false;
    }

    private static Control? Invalid(DependencyObject part)
    {
        if (part is Control { IsVisible: true, Focusable: true } field && Theme.GetIsInvalid(field)) return field;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
            if (Invalid(VisualTreeHelper.GetChild(part, i)) is { } found) return found;
        return null;
    }

    /// <summary>Go to a step that was open before. On the way forward every step between is checked.</summary>
    private async Task Go(GuideStep to)
    {
        if (to == now || !to.IsOpenAgain || finish.IsBusy) return;
        int mine = ++turn;
        returning = now == summary;
        var shown = Shown;
        for (int i = Step; i < shown.IndexOf(to); i++)
            if (!await Good(shown[i], mine)) return;
        Turn(to, focus: true);
    }

    /// <summary>An error of a check reaches the person as with every command.</summary>
    private void Lead(GuideStep to, Button from) => _ = new Command(to.Name, () => Go(to)).Run(from);

    private void Turn(GuideStep to, bool focus)
    {
        if (to == summary)
        {
            returning = false;
            Summarise();
        }
        notices.Clear("guide");
        now = to;
        (to.WasOpen, to.WentOn) = (true, false);
        // What comes after this step has to be done again. Only from the summary the person corrects one step, and all others stay as they are.
        foreach (var step in returning ? [to] : Shown.SkipWhile(step => step != to)) step.IsDone = false;
        place.Child = to.Content;
        Draw();
        to.Open();
        // The page can have gone on already.
        if (now != to) return;
        // In a page or a panel that scrolls, the guide shows with its line of steps, which says where the person is.
        Accessibility.Open(this, focus ? () => Accessibility.Enter(place, area) : null);
        if (!focus) Accessibility.Announce(area);
    }

    /// <summary>Every step with its answer. A line leads back to its step, and from there straight to the summary again.</summary>
    private void Summarise()
    {
        var lines = (Stack)summary.Content;
        lines.Children.Clear();
        lines.Children.Add(Words.Body(Lang.Say("guide.summary.lead"), muted: true));
        foreach (var step in Shown.Where(step => step != summary))
        {
            if (!step.IsOpenAgain)
            {
                lines.Children.Add(new PanelLine("", step.Name, step.Summary?.Invoke() ?? ""));
                continue;
            }
            var line = new LineButton("", step.Name, step.Summary?.Invoke() ?? "");
            line.Click += (_, _) => Lead(step, line);
            lines.Children.Add(line);
        }
    }

    private void Draw()
    {
        if (now is null) return;
        var shown = Shown;
        if (!shown.Contains(now))
        {
            Turn(shown[Math.Min(steps.IndexOf(now), shown.Count - 1)], focus: IsKeyboardFocusWithin);
            return;
        }
        int number = shown.IndexOf(now);
        bool last = now == shown[^1];
        heading.Text = now.Name;
        where.Text = Lang.Say("guide.where", number + 1, shown.Count);
        bool waits = now.GoesOnByItself;
        AutomationProperties.SetName(area, $"{where.Said()} · {now.Name}" + (waits ? " · " + alone.Said() : ""));
        alone.Visibility = waits ? Visibility.Visible : Visibility.Collapsed;
        alone.HorizontalAlignment = now.Content is EmptyPage or Panel { Children: [.., EmptyPage] } ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        back.IsHidden = waits || Before is null;
        warning.Label = now.NoReturn;
        warning.Visibility = now.NoReturn.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        back.Off = finish.IsBusy ? Lang.Say("guide.working") : null;
        if (watched != now.Command)
        {
            if (watched is not null) watched.Changed -= Draw;
            watched = now.Command;
            if (watched is not null) watched.Changed += Draw;
        }
        var own = waits ? watched : null;
        forward.Words = own is not null ? own.Words : last ? finish.Words : now.NextWords.Length > 0 ? now.NextWords : returning ? Lang.Say("guide.toSummary") : Lang.Say("guide.next");
        forward.Off = own is not null ? own.Off : last ? finish.Off : null;
        // Red is only the button that does it, not every Next on the way there. What a person can do while the work goes on is not the main thing.
        nextButton.SetResourceReference(StyleProperty, own is { IsDanger: false } ? typeof(Button) : own is not null || IsRed ? "Danger" : "Primary");
        bool held = nextButton.IsKeyboardFocusWithin;
        // The command decides, because its button follows it whenever it comes onto the screen.
        forward.IsHidden = waits && own is null or { IsHidden: true };
        // The command of a step ends while the keyboard is on it. The page takes it, so that the next step finds it here.
        if (held && nextButton.Visibility != Visibility.Visible) Accessibility.Rest(area);
        later.IsHidden = Later is null;

        // The buttons of the list stay the same objects, so the keyboard stays where it is.
        while (rail.Steps.Count > shown.Count) rail.RemoveLast();
        while (rail.Steps.Count < shown.Count)
        {
            var line = new RailStep(rail.Steps.Count + 1);
            line.Click += (_, _) =>
            {
                if (line.Step is { } to) Lead(to, line);
            };
            rail.Add(line);
        }
        // Work that is not done yet lies on the way there, and a press on a name must not lead past it.
        bool shut = finish.IsBusy || waits;
        for (int i = 0; i < shown.Count; i++)
        {
            rail.Steps[i].Show(shown[i], shown[i] == now, shut, rail.IsLine);
            shut |= i > number && shown[i] is { GoesOnByItself: true, WentOn: false };
        }
        rail.InvalidateMeasure();
        Head();
        InvalidateMeasure();
    }

    private bool IsRed => now is not null && (now.IsDanger || now == Shown[^1] && finish.IsDanger);

    /// <summary>The line of steps names the open one. A heading says it only where the line has no room for that name.</summary>
    private void Head() => heading.Visibility = rail.IsLine && rail.HasName ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// A narrow guide has no room for the list and says "Step 2 of 5". A line above needs little room and shortens itself.
    /// It decides from the room that it gets, before anything inside is measured. Afterwards a page that scrolls could go back and forth for ever,
    /// because the guide is shorter without its list, and then the scroll bar goes and gives the room back.
    /// </summary>
    protected override Size MeasureOverride(Size available)
    {
        bool narrow = available.Width < Narrow && !rail.IsLine;
        if (narrow && rail.IsKeyboardFocusWithin) Dispatcher.BeginInvoke(() => { if (!rail.IsVisible && !IsKeyboardFocusWithin) Accessibility.Rest(area); }, DispatcherPriority.Input);
        rail.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        where.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        return base.MeasureOverride(available);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Inputs.IsEnter(e)) return;
        if (now is { GoesOnByItself: true } or { IsDeliberate: true } || now == Shown[^1] && finish.IsDeliberate)
        {
            // Nothing that Enter could mean here.
            e.Handled = true;
            return;
        }
        // In a panel its main button does this.
        if (IsRed || foot.Visibility != Visibility.Visible) return;
        e.Handled = true;
        _ = forward.Run(nextButton);
    }

    /// <summary>A step in the list. One that was not open yet cannot be pressed.</summary>
    internal sealed class RailStep : Button
    {
        private readonly StepNumber number;
        private readonly Symbol done = new("check", 20);
        private readonly TextBlock name = Words.Body("");
        private readonly Row row;

        public RailStep(int number)
        {
            this.number = new StepNumber(number);
            SetResourceReference(StyleProperty, "JsyBareButton");
            (HorizontalContentAlignment, Padding, Margin) = (HorizontalAlignment.Left, new Thickness(8, 6, 8, 6), new Thickness(0, 0, 0, 2));
            done.SetResourceReference(ForegroundProperty, "positive");
            Content = row = new Row(this.number, done, name);
        }

        public GuideStep? Step { get; private set; }
        public bool IsNow { get; private set; }
        public bool IsDone { get; private set; }

        /// <summary>The room of the name in one line, with the distance before it. It is the same whether the name shows or not.</summary>
        public double NameWidth => row.NameWidth;

        /// <summary>Only the sign, when a line has no room for every name. The name is hidden and keeps its size, so this changes no width by itself.</summary>
        public bool IsShort
        {
            set
            {
                name.Visibility = value ? Visibility.Hidden : Visibility.Visible;
                ToolTip = value ? name.Said() : null;
            }
        }

        public void Show(GuideStep step, bool now, bool busy, bool line)
        {
            Step = step;
            (IsNow, IsDone) = (now, step.IsDone && !now);
            bool opens = step.WasOpen && step.IsOpenAgain;
            name.Text = step.Name;
            name.FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal;
            name.SetResourceReference(TextBlock.ForegroundProperty, now || opens || IsDone ? "text" : "text-muted");
            row.IsLine = line;
            number.Mark(now ? StepMark.Now : StepMark.Later);
            // In a list the open step has the fill of every menu. In one line the filled number says it.
            if (now && !line) SetResourceReference(BackgroundProperty, "chosen");
            else ClearValue(BackgroundProperty);
            (number.Visibility, done.Visibility) = IsDone ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
            IsEnabled = now || opens && !busy;
            AutomationProperties.SetName(this, step.Name);
            AutomationProperties.SetItemStatus(this, Lang.Say(now ? "guide.step.now" : IsDone ? "guide.step.done" : "guide.step.later"));
        }

        /// <summary>The sign and the name. In one line the name is always measured whole, also when it has no room, so everyone can ask how much it needs.</summary>
        private sealed class Row : Panel
        {
            private const double Sign = 22, Room = 12;
            private readonly UIElement number, done, name;

            public Row(UIElement number, UIElement done, UIElement name)
            {
                (this.number, this.done, this.name) = (number, done, name);
                foreach (var part in (UIElement[])[number, done, name]) Children.Add(part);
            }

            public double NameWidth => Room + name.DesiredSize.Width;

            public bool IsLine
            {
                get;
                set
                {
                    if (field == value) return;
                    field = value;
                    InvalidateMeasure();
                }
            }

            protected override Size MeasureOverride(Size available)
            {
                foreach (var sign in (UIElement[])[number, done]) sign.Measure(new Size(Sign, double.PositiveInfinity));
                name.Measure(new Size(IsLine ? double.PositiveInfinity : Math.Max(0, available.Width - Sign - Room), double.PositiveInfinity));
                return new Size(Math.Min(available.Width, Sign + NameWidth), Math.Max(Sign, name.DesiredSize.Height));
            }

            protected override Size ArrangeOverride(Size size)
            {
                foreach (var sign in (UIElement[])[number, done]) sign.Arrange(new Rect(0, 0, Sign, size.Height));
                name.Arrange(new Rect(Sign + Room, 0, Math.Max(IsLine ? name.DesiredSize.Width : 0, size.Width - Sign - Room), size.Height));
                return size;
            }
        }
    }
}

/// <summary>The steps of a guide: below each other, or in one line with a stroke between them.</summary>
internal sealed class Rail : Panel
{
    private const double Least = 20;
    private readonly List<Guide.RailStep> steps = [];
    private readonly List<System.Windows.Shapes.Rectangle> strokes = [];
    private double[] widths = [];

    /// <summary>The line of steps got room for the name of the open one, or lost it.</summary>
    public event Action? NameChanged;

    /// <summary>The open step shows its name.</summary>
    public bool HasName { get; private set; } = true;

    public IReadOnlyList<Guide.RailStep> Steps => steps;

    public bool IsLine
    {
        get;
        set
        {
            field = value;
            InvalidateMeasure();
        }
    }

    public void Add(Guide.RailStep step)
    {
        steps.Add(step);
        Children.Add(step);
        if (steps.Count < 2) return;
        var stroke = new System.Windows.Shapes.Rectangle { Height = 1.5 };
        stroke.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "border-strong");
        strokes.Add(stroke);
        Children.Add(stroke);
    }

    public void RemoveLast()
    {
        Children.Remove(steps[^1]);
        steps.RemoveAt(steps.Count - 1);
        if (strokes.Count == 0) return;
        Children.Remove(strokes[^1]);
        strokes.RemoveAt(strokes.Count - 1);
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var stroke in strokes) stroke.Visibility = IsLine ? Visibility.Visible : Visibility.Collapsed;
        if (!IsLine)
        {
            double high = 0, wide = 0;
            foreach (var step in steps)
            {
                step.IsShort = false;
                step.Measure(new Size(available.Width, double.PositiveInfinity));
                (high, wide) = (high + step.DesiredSize.Height, Math.Max(wide, step.DesiredSize.Width));
            }
            return new Size(wide, high);
        }
        // Every step is asked for its whole width first. What shows now says nothing about it, so the same room always gives the same line.
        foreach (var step in steps) step.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // Every name, then only those from here on, then only the open one, and then none.
        Func<Guide.RailStep, bool>[] ways = [_ => true, step => !step.IsDone, step => step.IsNow, _ => false];
        foreach (var named in ways)
        {
            widths = [.. steps.Select(step => step.DesiredSize.Width - (named(step) ? 0 : step.NameWidth))];
            foreach (var step in steps) step.IsShort = !named(step);
            HasName = steps.Any(step => step.IsNow && named(step));
            if (Whole <= available.Width) break;
        }
        for (int i = 0; i < steps.Count; i++) steps[i].Measure(new Size(widths[i], double.PositiveInfinity));
        foreach (var stroke in strokes) stroke.Measure(new Size(Least, 2));
        NameChanged?.Invoke();
        return new Size(double.IsInfinity(available.Width) ? Whole : available.Width, steps.Count == 0 ? 0 : steps.Max(step => step.DesiredSize.Height));
    }

    private double Whole => widths.Sum() + Least * strokes.Count;

    protected override Size ArrangeOverride(Size size)
    {
        double at = 0;
        if (!IsLine)
        {
            foreach (var step in steps)
            {
                step.Arrange(new Rect(0, at, size.Width, step.DesiredSize.Height));
                at += step.DesiredSize.Height;
            }
            return size;
        }
        // The strokes share the room, but a wide window does not pull the steps apart.
        double between = strokes.Count == 0 ? 0 : Math.Clamp((size.Width - Whole) / strokes.Count + Least, Least, 72);
        for (int i = 0; i < steps.Count; i++)
        {
            steps[i].Arrange(new Rect(at, 0, widths[i], size.Height));
            at += widths[i];
            if (i >= strokes.Count) break;
            strokes[i].Arrange(new Rect(at + 2, size.Height / 2 - 1, between - 4, 1.5));
            at += between;
        }
        return size;
    }
}

/// <summary>One step of a <see cref="Guide"/>.</summary>
public sealed class GuideStep
{

    internal GuideStep(string name, UIElement content, Func<Task<string?>>? check) => (Name, Content, Check) = (name, content, check);

    public string Name { get; }
    public UIElement Content { get; }
    internal Func<Task<string?>>? Check { get; }
    internal bool WasOpen { get; set; }
    internal bool IsClosed { get; set; }

    /// <summary>The person or the work went on from here, and the check found nothing wrong. A step that was only open, or whose work failed, is not done.</summary>
    internal bool IsDone { get; set; }

    /// <summary>The step did its work and went on by itself. The person did nothing there, and opened again it would only go on again.</summary>
    internal bool WentOn { get; set; }

    /// <summary>The person can come back to this step. One that works by itself would begin its work again, and only the button of the step before it may do that.</summary>
    internal bool IsOpenAgain => !IsClosed && !WentOn && !GoesOnByItself;

    /// <summary>
    /// Nobody can go back once this step is done, for example because a card was written. Say so in one sentence: it shows in the step, before the person goes on.
    /// Its check does the work.
    /// </summary>
    public string NoReturn { get; set => Set(ref field, value ?? ""); } = "";

    /// <summary>Own words for Next, for example "Write the card".</summary>
    public string NextWords { get; set => Set(ref field, value ?? ""); } = "";

    /// <summary>The button of this step is red, because it erases something. Enter in a field then does not press it.</summary>
    public bool IsDanger { get; set => Set(ref field, value); }

    /// <summary>Going on from here trusts somebody or cannot be taken back, so Enter in a field does not do it. See <see cref="Command.IsDeliberate"/>.</summary>
    public bool IsDeliberate { get; set; }

    /// <summary>
    /// The step works or waits by itself, for example until a card is written, a server answers or Windows has restarted. It says so and shows neither Next nor Back.
    /// Afterwards Back leads past it, to the last step where the person did something.
    /// Lead on with <see cref="Guide.GoOn"/>, or with <see cref="Guide.Step"/> after a new start. Set it to false when the person has to act after all.
    /// </summary>
    public bool GoesOnByItself { get; set => Set(ref field, value); }

    /// <summary>The one thing that the person can do while the step goes on by itself, for example "Stop writing". Without it there is no button.</summary>
    public Command? Command { get; set => Set(ref field, value); }

    internal event Action? Changed;

    /// <summary>What the person chose here, for the summary, for example "Debian 13, on drive D".</summary>
    public Func<string>? Summary { get; set; }

    /// <summary>The step opens, for example to fill a list that depends on an earlier step.</summary>
    public event Action? Opened;

    /// <summary>The step does not fit what was chosen before, so it is left out and not checked.</summary>
    public bool IsHidden { get; set => Set(ref field, value); }

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke();
    }

    internal void Open() => Opened?.Invoke();
}
