using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// One line in a panel: a symbol, a title and a second line, and at the right a small value, a state or a button.
/// A button or text that is too long for that place goes below the words. Several of them in a <see cref="Stack"/> make a small list.
/// With <see cref="IsBoxed"/> it shows the one thing that a form is about.
/// </summary>
public sealed class PanelLine : Border, ILine
{
    private readonly Symbol symbol = new();
    private readonly Decorator sign = new();
    private readonly LineWords words = new();
    private readonly Slot end = new();
    private readonly Leading? line;
    private State state;
    private string name = "";
    private bool isBoxed;

    /// <param name="glyph">Empty shows no symbol.</param>
    /// <param name="end">A text or an element, for example a <see cref="RowState"/> or a button with the style Link.</param>
    public PanelLine(string glyph, string title, string detail = "", object? end = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Child = line = new Leading(sign, new Ends(words, this.end), 30);
        Draw();
        (Glyph, Title, Detail, State, End) = (glyph, title, detail, State.Normal, end);
    }

    /// <summary>With a tick box in place of the symbol and the words. Make it with <see cref="Choice.Tick(string, string)"/>.</summary>
    /// <param name="field">Something of its own below the words, for example a password. It is there only while the box is ticked.</param>
    public PanelLine(CheckBox tick, object? end = null, FrameworkElement? field = null)
    {
        ArgumentNullException.ThrowIfNull(tick);
        var row = new Ends(tick, this.end);
        Child = field is null ? row : new ChoiceField(tick, row, field);
        Draw();
        End = end;
    }

    /// <summary>
    /// In a box of its own, with a larger symbol in the colour of the application and a strong title.
    /// For the one thing that a form is about, such as the file to open. The button at its end can choose another one.
    /// </summary>
    public bool IsBoxed
    {
        get => isBoxed;
        set
        {
            if (isBoxed == value) return;
            isBoxed = value;
            Draw();
        }
    }

    private void Draw()
    {
        // Lines without symbols are often numbers or dates and stand a little closer.
        Padding = isBoxed ? new Thickness(14, 11, 11, 11) : new Thickness(0, Glyph.Length > 0 ? 5 : 4, 0, Glyph.Length > 0 ? 5 : 4);
        if (isBoxed) Tile.Group(this);
        else foreach (var property in (DependencyProperty[])[BorderThicknessProperty, CornerRadiusProperty, BackgroundProperty]) ClearValue(property);
        symbol.Width = symbol.Height = isBoxed ? 24 : 20;
        sign.Child ??= symbol;
        if (line is not null) line.Column = isBoxed ? 36 : 30;
        words.First.FontWeight = isBoxed ? FontWeights.SemiBold : FontWeights.Normal;
        State = state;
    }

    public string Glyph
    {
        get => symbol.Glyph;
        set
        {
            symbol.Glyph = value ?? "";
            sign.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            Draw();
        }
    }

    /// <summary>Something that this line is about takes a moment: a ring turns in place of the symbol, in the same size.</summary>
    internal bool IsBusy
    {
        get => sign.Child is Spinner;
        set
        {
            if (IsBusy == value) return;
            if (!value) sign.Child = symbol;
            else
            {
                var ring = new Spinner { Width = symbol.Width, Height = symbol.Height };
                ring.SetResourceReference(Control.ForegroundProperty, "accent");
                sign.Child = ring;
            }
        }
    }

    public string Title
    {
        get => words.Title;
        set
        {
            words.Title = value;
            Accessibility.Name(this, ref name, value ?? "");
        }
    }

    /// <summary>The muted second line. Empty shows none.</summary>
    public string Detail { get => words.Detail; set => words.Detail = value; }

    /// <summary>The second line says a state: with its sign, and in the colour of a warning or an error. For example "Loaded" with a button Unload at the end. Null shows only words.</summary>
    public State? DetailState { get => words.State; set => words.State = value; }

    /// <summary>The colour of the symbol. Normal is muted, and in a box the colour of the application.</summary>
    public State State
    {
        get => state;
        set
        {
            state = value;
            symbol.SetResourceReference(Control.ForegroundProperty, value != State.Normal ? Tone.Of(value).Colour : isBoxed ? "accent" : "text-muted");
        }
    }

    /// <summary>What stands at the right: a text, an element or nothing.</summary>
    public object? End
    {
        get => end.Content;
        set
        {
            bool held = end.IsKeyboardFocusWithin;
            end.Content = value;
            if (held && !Accessibility.Holds(this)) Accessibility.HandOn(this);
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (isBoxed) Tile.Fill(this, dc);
        base.OnRender(dc);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>A line like <see cref="PanelLine"/> that can be pressed over its full width. An arrow at the end shows that it leads somewhere.</summary>
public sealed class LineButton : Button, ILine
{
    private readonly Symbol symbol = new();
    private readonly LineWords words = new();
    private readonly Slot end = new(), tip = new();
    private readonly Symbol arrow = new("arrowRight", 18);
    private readonly Command? command;
    private string name = "", help = "", detail = "";

    /// <param name="glyph">Empty shows no symbol.</param>
    /// <param name="end">A short text or a <see cref="RowState"/> before the arrow. Not a button.</param>
    public LineButton(string glyph, string title, string detail = "", object? end = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        SetResourceReference(StyleProperty, "JsyLineButton");
        tip.Child = arrow;
        Content = new Leading(symbol, new Ends(words, new Cluster(this.end, tip)), 30);
        Theme.Paint(this, (symbol, ForegroundProperty, "text-muted", "disabled"), (arrow, ForegroundProperty, "text-muted", "disabled"),
            (words.First, TextBlock.ForegroundProperty, "text", "disabled"));
        words.Paint(this);
        (Glyph, Title, Detail, End) = (glyph, title, detail, end);
    }

    /// <summary>
    /// A line that does what this command does, with its words and its symbol. An error is said where the line stands. While the work takes a moment, a ring turns in place of the arrow and a second press does nothing.
    /// While the command is off, the second line says why.
    /// </summary>
    public LineButton(Command command, string detail = "", object? end = null) : this((command ?? throw new ArgumentNullException(nameof(command))).Glyph, command.Words, detail, end)
    {
        this.command = command;
        if (command.Keys.Length > 0) AutomationProperties.SetAcceleratorKey(this, command.Keys);
        Click += (_, _) => _ = command.Run(this);
        // Only while the line is on the screen, so a command that lives long keeps no old lines.
        Loaded += (_, _) =>
        {
            command.Changed -= Follow;
            command.Changed += Follow;
            Follow();
        };
        Unloaded += (_, _) => command.Changed -= Follow;
        Follow();
    }

    private void Follow()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(Follow);
            return;
        }
        (Glyph, Title) = (command!.Glyph, command.Words);
        Accessibility.Offer(this, on: command.Off is null, shows: !command.IsHidden);
        Say();
        if (command.IsBusy == tip.Child is Spinner) return;
        tip.Child = command.IsBusy ? new Spinner { Width = 18, Height = 18 } : arrow;
        AutomationProperties.SetItemStatus(this, command.IsBusy ? Lang.Say("button.busy") : "");
    }

    private void Say()
    {
        string said = command?.Off ?? detail;
        words.Detail = said;
        if (AutomationProperties.GetHelpText(this) == help) AutomationProperties.SetHelpText(this, said);
        help = said;
    }

    /// <summary>The arrow points down or up, because the press unfolds something below. Null leads somewhere else.</summary>
    internal bool? Unfolds
    {
        get;
        set
        {
            var before = field;
            field = value;
            arrow.Glyph = value switch { null => "arrowRight", true => "chevronUp", _ => "chevronDown" };
            if (before is { } was && value is { } now && UIElementAutomationPeer.FromElement(this) is { } peer)
                peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, Peer.Said(was), Peer.Said(now));
        }
    }

    public string Glyph
    {
        get => symbol.Glyph;
        set
        {
            symbol.Glyph = value ?? "";
            symbol.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public string Title
    {
        get => words.Title;
        set
        {
            words.Title = value;
            Accessibility.Name(this, ref name, value ?? "");
        }
    }

    /// <summary>The muted second line. A screen reader reads it after the title. Empty shows none.</summary>
    public string Detail
    {
        get => detail;
        set
        {
            detail = value ?? "";
            Say();
        }
    }

    /// <summary>The second line says a state: with its sign, and in the colour of a warning or an error. Null shows only words.</summary>
    public State? DetailState { get => words.State; set => words.State = value; }

    /// <summary>What stands before the arrow: a short text, an element or nothing. A screen reader reads its words after the title.</summary>
    public object? End { get => end.Content; set => end.Content = value; }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(LineButton owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public static ExpandCollapseState Said(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public ExpandCollapseState ExpandCollapseState => Said(owner.Unfolds == true);

        public void Expand() { if (owner.Unfolds == false) owner.OnClick(); }
        public void Collapse() { if (owner.Unfolds == true) owner.OnClick(); }

        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.ExpandCollapse ? owner.Unfolds is null ? null : this : base.GetPattern(pattern);

        protected override string GetNameCore()
        {
            string name = base.GetNameCore();
            // A name from the application stands for the whole line.
            if (name != owner.Title) return name;
            var words = new List<string> { name };
            Accessibility.Collect(owner.end, words);
            return string.Join(" · ", words);
        }
    }
}

/// <summary>A line like <see cref="LineButton"/> whose explanation or fields unfold directly below it, in place of a panel of their own.</summary>
public sealed class LineDisclosure : StackPanel, ILine
{
    private readonly LineButton line;
    private readonly Slot below;

    /// <param name="content">What unfolds, usually a text or a <see cref="Stack"/>.</param>
    /// <param name="end">A short text or a <see cref="RowState"/> before the arrow. Not a button.</param>
    public LineDisclosure(string glyph, string title, string detail, UIElement content, object? end = null)
    {
        line = new LineButton(glyph, title, detail, end) { Unfolds = false };
        // The content stands below the words, not below the symbol.
        below = new Slot(string.IsNullOrEmpty(glyph) ? 0 : 30, 4, 0, 14) { Child = content ?? throw new ArgumentNullException(nameof(content)), Visibility = Visibility.Collapsed };
        line.Click += (_, _) =>
        {
            IsExpanded = !IsExpanded;
            // Near the lower edge it would unfold where nobody sees it.
            if (IsExpanded) Accessibility.Show(line, below);
        };
        Children.Add(line);
        Children.Add(below);
    }

    public string Title { get => line.Title; set => line.Title = value; }
    public string Detail { get => line.Detail; set => line.Detail = value; }

    /// <summary>The second line says a state: with its sign, and in the colour of a warning or an error. Null shows only words.</summary>
    public State? DetailState { get => line.DetailState; set => line.DetailState = value; }

    public object? End { get => line.End; set => line.End = value; }

    public bool IsExpanded
    {
        get => line.Unfolds == true;
        set
        {
            if (IsExpanded == value) return;
            if (!value && below.IsKeyboardFocusWithin) line.Focus();
            line.Unfolds = value;
            below.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            Expanded?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>It unfolded or folded again. Load what takes time here.</summary>
    public event EventHandler? Expanded;
}

/// <summary>A title and a second line that shows only when it has text: muted words, or a state with its sign.</summary>
internal sealed class LineWords : StackPanel
{
    private readonly Symbol sign = new() { Width = 16, Height = 16, Margin = new Thickness(0, 2, 6, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly DockPanel below = new();
    private DockPanel? answer;
    private ButtonBase? owner;
    private State? state;

    public LineWords(string title = "", string detail = "")
    {
        below.Children.Add(sign);
        below.Children.Add(Second);
        Children.Add(First);
        Children.Add(below);
        (Title, Detail) = (title, detail);
    }

    /// <summary>Null is no state: the words are muted.</summary>
    public State? State
    {
        get => state;
        set
        {
            state = value;
            Draw();
        }
    }

    /// <summary>The words follow this button when it is off.</summary>
    public void Paint(ButtonBase button)
    {
        owner = button;
        button.IsEnabledChanged += (_, _) => Draw();
        Draw();
    }

    private void Draw()
    {
        bool off = owner is { IsEnabled: false };
        sign.Visibility = state is null ? Visibility.Collapsed : Visibility.Visible;
        if (state is { } known)
        {
            sign.Glyph = Tone.Of(known).Glyph;
            sign.SetResourceReference(Control.ForegroundProperty, off ? "disabled" : Tone.Of(known).Colour);
        }
        Second.SetResourceReference(TextBlock.ForegroundProperty, off ? "disabled" : state is { } said ? Tone.Words(said, "text-muted") : "text-muted");
    }

    public TextBlock First { get; } = Words.Body("");
    public TextBlock Second { get; } = Words.Small("");
    public string Title { get => First.Said(); set => First.Text = value ?? ""; }

    public string Detail
    {
        get => Second.Said();
        set
        {
            Second.Text = value ?? "";
            below.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>A last line about what the person just did here: that it takes a moment, or why it did not happen. Empty shows none.</summary>
    /// <param name="busy">A ring turns before the words.</param>
    public void Answer(string words, bool busy = false)
    {
        if (answer is not null) Children.Remove(answer);
        answer = null;
        if (words.Length == 0) return;
        UIElement lead = busy ? new Spinner { Width = 14, Height = 14, Margin = new Thickness(1, 3, 7, 0), VerticalAlignment = VerticalAlignment.Top }
            : new Symbol(Tone.Of(Jsy.Desktop.State.Error).Glyph, 16) { Margin = new Thickness(0, 2, 6, 0), VerticalAlignment = VerticalAlignment.Top };
        var text = Words.Small(words);
        (lead as Control)?.SetResourceReference(Control.ForegroundProperty, busy ? "accent" : Tone.Of(Jsy.Desktop.State.Error).Colour);
        text.SetResourceReference(TextBlock.ForegroundProperty, busy ? "text-muted" : Tone.Words(Jsy.Desktop.State.Error, "text-muted"));
        Children.Add(answer = new DockPanel { Children = { lead, text } });
        if (busy) return;
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        Accessibility.Announce(text);
    }
}

/// <summary>A symbol beside the first line of the rest.</summary>
internal sealed class Leading : Panel
{
    private readonly UIElement lead;
    private readonly Ends rest;
    private double column;

    /// <param name="column">The width of the symbol with the room after it.</param>
    public Leading(UIElement lead, Ends rest, double column)
    {
        (this.lead, this.rest, this.column) = (lead, rest, column);
        Children.Add(lead);
        Children.Add(rest);
    }

    /// <summary>The words inside, when someone needs them again.</summary>
    public LineWords? Words { get; init; }

    public double Column
    {
        set
        {
            if (column == value) return;
            column = value;
            InvalidateMeasure();
        }
    }

    private double Beside => lead.Visibility == Visibility.Collapsed ? 0 : column;

    /// <summary>Where the symbol begins, so that it stands beside the first line of the rest.</summary>
    private double Top
    {
        get
        {
            double height = rest.StartHeight, line = height < 36 ? height : 24;
            return Math.Max(0, rest.StartTop + (line - Math.Min(20, Bare.Size(lead).Height)) / 2);
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        var first = Bare.Measure(lead, new Size(column, double.PositiveInfinity));
        rest.Measure(new Size(Math.Max(0, available.Width - Beside), double.PositiveInfinity));
        return new Size(Beside + rest.DesiredSize.Width, Math.Max(Top + first.Height, rest.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var first = Bare.Size(lead);
        Bare.Arrange(lead, new Rect(0, Top, Math.Min(first.Width, size.Width), first.Height));
        rest.Arrange(new Rect(Beside, 0, Math.Max(0, size.Width - Beside), rest.DesiredSize.Height));
        return size;
    }
}
