using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// A button with three dots that opens a menu, for the less common actions of a row or a page.
/// The menu is made each time it opens, so it shows the present state and costs nothing while it is closed.
/// While a command that was chosen in it is at work, the button shows a turning ring, because the menu is closed by then. It goes on opening the menu.
/// With a word or a <see cref="SymbolText"/> as its Content, for example "Add", it is an ordinary button with an arrow after the words.
/// </summary>
public sealed class MenuButton : Button
{
    private readonly Func<IEnumerable<Control>> items = () => [];
    private readonly Symbol dots = new("more");
    private readonly BusyRing ring;
    private ContextMenu? menu;
    private int? closedBy;

    /// <param name="name">What a screen reader calls the button, for example "More for Photos".</param>
    /// <param name="items">The menu, made with <see cref="Item(string, string, Action, string?, bool)"/> and Separator.</param>
    public MenuButton(string name, Func<IEnumerable<Control>> items)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.items = items ?? throw new ArgumentNullException(nameof(items));
        ring = new BusyRing(this);
        Content = dots;
        AutomationProperties.SetName(this, name);
        // Only while it is on the screen: the work of a row lives longer than the button that the list made for it.
        Loaded += (_, _) =>
        {
            Work.Changed -= Turn;
            Work.Changed += Turn;
            Turn();
        };
        Unloaded += (_, _) => Work.Changed -= Turn;
    }

    /// <param name="commands">The menu as commands. A null is a line between two groups.</param>
    [OverloadResolutionPriority(1)]
    public MenuButton(string name, Func<IEnumerable<Command?>> commands) : this(name, (Func<IEnumerable<Control>>)(() => []))
    {
        ArgumentNullException.ThrowIfNull(commands);
        items = () => Items(commands(), this);
    }

    /// <summary>What was chosen in this menu and has not ended.</summary>
    internal MenuWork Work { get; init; } = new();

    private void Turn() => ring?.Show(Work.IsBusy);

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        ring.Take(GetTemplateChild("PART_Busy") as Decorator, GetTemplateChild("PART_Content") as UIElement);
        Turn();
    }

    /// <summary>One action in the menu.</summary>
    /// <param name="off">Why the action is not possible now. The item is switched off and shows the reason below its name.</param>
    /// <param name="danger">Show the action in red, for example when it removes something.</param>
    public static MenuItem Item(string glyph, string text, Action run, string? off = null, bool danger = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(run);
        // A single underscore would turn the next letter into an access key.
        var item = new MenuItem { Header = text.Replace("_", "__"), Icon = string.IsNullOrEmpty(glyph) ? null : new Symbol(glyph, 18) };
        AutomationProperties.SetName(item, text);
        item.Click += (_, _) => run();
        if (!string.IsNullOrWhiteSpace(off))
        {
            var reason = new RunningText { Text = off, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, MaxWidth = 260 };
            item.Header = new StackPanel { Margin = new Thickness(0, 4, 0, 4), Children = { new TextBlock { Text = text }, reason } };
            item.IsEnabled = false;
            AutomationProperties.SetHelpText(item, off);
        }
        else Theme.SetIsDanger(item, danger);
        return item;
    }

    /// <summary>The menu item of a command, with its shortcut. While the command is off it says why.</summary>
    /// <param name="from">The control that the menu belongs to. It tells where an error belongs.</param>
    public static MenuItem Item(Command command, UIElement? from = null) => Item(command, from, (from as MenuButton)?.Work);

    /// <param name="work">Tells the button of the menu that the command works. Without it nobody hears of it.</param>
    internal static MenuItem Item(Command command, UIElement? from, MenuWork? work)
    {
        ArgumentNullException.ThrowIfNull(command);
        var item = Item(command.Glyph, command.Words, () => _ = work is null ? command.Run(from) : work.Run(command, from), command.IsBusy ? Lang.Say("command.busy") : command.Off, command.IsDanger);
        item.InputGestureText = command.Keys;
        return item;
    }

    /// <summary>The items of several commands. A null is a line between two groups. Hidden commands are left out.</summary>
    public static IEnumerable<Control> Items(IEnumerable<Command?> commands, UIElement? from = null) => Items(commands, from, (from as MenuButton)?.Work);

    internal static IEnumerable<Control> Items(IEnumerable<Command?> commands, UIElement? from, MenuWork? work)
    {
        ArgumentNullException.ThrowIfNull(commands);
        bool line = false, any = false;
        foreach (var command in commands)
        {
            if (command is null) line = any;
            if (command is null or { IsHidden: true }) continue;
            if (line) yield return new Separator();
            (line, any) = (false, true);
            yield return Item(command, from, work);
        }
    }

    /// <summary>A heading between the actions. The arrow keys pass over it, and a screen reader can read it.</summary>
    /// <param name="detail">A second line, for example when the open file was last saved. Empty shows none.</param>
    /// <param name="state">The colour of the second line. Only Caution and Error differ from normal text.</param>
    public static Control Heading(string text, string detail = "", State state = State.Normal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return new MenuHeading(text, detail ?? "", state);
    }

    /// <summary>The frame that this button is a part of. The menu stands in line with it.</summary>
    internal FrameworkElement? Around { get; set; }

    /// <summary>It shows three points and no words.</summary>
    internal bool IsOnlySymbol => Content == dots;

    /// <summary>The menu is open.</summary>
    public bool IsOpen => menu is { IsOpen: true };

    /// <summary>Open the menu below the button, or above it when there is no room.</summary>
    public void Open()
    {
        if (IsOpen || !IsEnabled || !IsVisible) return;
        var made = new ContextMenu
        {
            PlacementTarget = Around ?? this, Placement = PlacementMode.Custom, CustomPopupPlacementCallback = Place, HorizontalOffset = 0, VerticalOffset = 0, MinWidth = 220 + 24
        };
        foreach (var item in items()) made.Items.Add(item);
        if (made.Items.Count == 0) return;
        bool keyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
        made.Opened += (_, _) =>
        {
            Tell(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
            // WPF marks nothing when a menu opens. With the keyboard the first action should be ready.
            if (keyboard) made.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEnabled)?.Focus();
        };
        // A press beside the menu closes it. It can be a press on this button.
        made.AddHandler(Mouse.PreviewMouseDownOutsideCapturedElementEvent, new MouseButtonEventHandler((_, e) => closedBy = e.Timestamp), true);
        made.Closed += (_, _) =>
        {
            if (menu == made) menu = null;
            if (Content == dots) foreach (var property in (DependencyProperty[])[BackgroundProperty, BorderBrushProperty, BorderThicknessProperty]) ClearValue(property);
            Tell(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
        };
        menu = made;
        if (Content == dots)
        {
            SetResourceReference(BackgroundProperty, "pressed");
            // High contrast shows a line in place of the grey.
            SetResourceReference(BorderBrushProperty, "outline");
            BorderThickness = new Thickness(2);
        }
        made.IsOpen = true;
    }

    /// <summary>Close the menu without an action.</summary>
    public void Close()
    {
        if (menu is not null) menu.IsOpen = false;
    }

    protected override void OnClick()
    {
        base.OnClick();
        Open();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        // The press that closed the menu is no press on the button, so it can't open the menu again.
        if (e.Timestamp == closedBy) e.Handled = true;
        else base.OnMouseLeftButtonDown(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // The arrow opens the menu here, also inside a list that would move to the next row.
        if ((e.Key == Key.System ? e.SystemKey : e.Key) == Key.Down && !e.IsRepeat)
        {
            e.Handled = true;
            Open();
        }
        base.OnKeyDown(e);
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        // The style comes first. With its first content WPF takes a button for finished, and one without a style makes it read the looks of Windows for every control.
        if (newContent == dots)
        {
            SetResourceReference(StyleProperty, "JsyBareButton");
            SetResourceReference(MinWidthProperty, "target");
            Padding = new Thickness(0);
        }
        // Other words later keep the look that somebody chose for the button.
        else if (oldContent == dots)
        {
            SetResourceReference(StyleProperty, typeof(Button));
            ClearValue(MinWidthProperty);
            ClearValue(PaddingProperty);
        }
        if (newContent != dots) Show(newContent);
        base.OnContentChanged(oldContent, newContent);
        Turn();
    }

    private void Show(object content)
    {
        if (content is SymbolText words) (words.HasArrow, words.IsWhole) = (true, IsWhole);
        if (content is string) SetResourceReference(ContentTemplateProperty, IsWhole ? "JsyMenuWordsWhole" : "JsyMenuWords");
        else ClearValue(ContentTemplateProperty);
    }

    /// <summary>Its words are never cut. Without room they go on in the next line.</summary>
    internal bool IsWhole
    {
        get;
        set
        {
            field = value;
            if (Content != dots) Show(Content);
        }
    }

    /// <summary>The menu as it would open now, for a menu that has this button in it.</summary>
    internal IEnumerable<Control> Make() => items();

    /// <summary>The menu and the button end at the same side, 4 apart. The size includes the room for the shadow, in pixels of the screen.</summary>
    private CustomPopupPlacement[] Place(Size popup, Size target, Point offset)
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.TextZoom;
        double left = -12 * scale, right = target.Width - popup.Width + 12 * scale;
        double below = target.Height - 2 * scale, above = -popup.Height + 16 * scale;
        var (first, second) = Content == dots ? (right, left) : (left, right);
        // The menu stays in the window. At its edge the other sides of both meet.
        if (Window.GetWindow(this) is { } window)
        {
            double at = (Around ?? this).PointToScreen(default).X, from = window.PointToScreen(default).X, to = window.PointToScreen(new Point(window.ActualWidth, 0)).X;
            bool Leaves(double place) => at + place + 12 * scale < from || at + place + popup.Width - 12 * scale > to;
            if (Leaves(first) && !Leaves(second)) (first, second) = (second, first);
        }
        return
        [
            new(new Point(first, below), PopupPrimaryAxis.Horizontal), new(new Point(first, above), PopupPrimaryAxis.Horizontal),
            new(new Point(second, below), PopupPrimaryAxis.Horizontal), new(new Point(second, above), PopupPrimaryAxis.Horizontal)
        ];
    }

    private void Tell(ExpandCollapseState before, ExpandCollapseState now)
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged))
            UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, before, now);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(MenuButton owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.ExpandCollapse ? this : base.GetPattern(pattern);
        protected override string GetClassNameCore() => nameof(MenuButton);
        public ExpandCollapseState ExpandCollapseState => owner.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public void Expand()
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            owner.Dispatcher.BeginInvoke(owner.Open, DispatcherPriority.Input);
        }

        public void Collapse() => owner.Close();
    }
}

/// <summary>
/// The commands of one menu that are at work. A row of a list keeps it, so the ring is there again when the row scrolls away and comes back.
/// While a command waits for an answer of the person it is not at work: the question shows that.
/// </summary>
internal sealed class MenuWork : DispatcherObject
{
    private readonly HashSet<Command> busy = [];

    public bool IsBusy => busy.Count > 0;
    public event Action? Changed;

    public async Task Run(Command command, UIElement? from)
    {
        command.Changed += Look;
        try { await command.Run(from); }
        finally
        {
            command.Changed -= Look;
            Look();
        }

        void Look()
        {
            // Words or a reason can change on another thread.
            if (!CheckAccess())
            {
                Dispatcher.BeginInvoke(Look);
                return;
            }
            if (command.IsBusy ? busy.Add(command) : busy.Remove(command)) Changed?.Invoke();
        }
    }
}

/// <summary>WPF puts everything into a menu item that can be pressed, only not a separator. So a heading is a separator with words.</summary>
internal sealed class MenuHeading : Separator
{
    public MenuHeading(string text, string detail, State state)
    {
        (Text, Detail) = (text, detail);
        Focusable = false;
        AutomationProperties.SetName(this, detail.Length > 0 ? $"{text} · {detail}" : text);
        SetResourceReference(StyleProperty, "JsyMenuHeading");
        SetResourceReference(ForegroundProperty, Tone.Words(state, "text-muted"));
    }

    public string Text { get; }
    public string Detail { get; }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Text, whole: true);
}
