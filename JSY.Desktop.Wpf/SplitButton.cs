using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>
/// A main action and what belongs to it in one frame, for example "Save" and behind the arrow "Save a copy". One press on the words does the usual thing, so nobody opens a menu for it.
/// With <see cref="Pair"/> the second part does one other thing at once and shows its symbol in place of the arrow.
/// Both parts are stops of the keyboard with a name of their own. Alt with the down arrow, or F4, opens the menu from the words too.
/// </summary>
/// <remarks>Use it where the others are ways to do the same thing. What has nothing to do with the main action stands in a button of its own or in a <see cref="MenuButton"/>.</remarks>
public sealed class SplitButton : Panel
{
    /// <summary>The room between the parts. What is behind them shows there, or the seam.</summary>
    private const double Line = 1;
    /// <summary>One line between two parts that have a line of their own, not the edge of each beside the other.</summary>
    private readonly Border? seam;
    private readonly Command main;
    private readonly Command?[]? known;
    private readonly Button side;

    /// <param name="main">What most people want most of the time.</param>
    /// <param name="others">The menu behind the arrow. A null is a line between two groups. While all of them are hidden the arrow goes too.</param>
    /// <param name="look">Usual, Main or Danger. Both parts have it.</param>
    /// <param name="symbol">Show the symbol of the main action before its words.</param>
    public SplitButton(Command main, Command?[] others, Look look = Look.Usual, bool symbol = false) : this(main, look, symbol, others ?? throw new ArgumentNullException(nameof(others)), Menu(() => others)) { }

    /// <param name="others">The menu, asked for each time it opens, for example the places that were used last. It has at least one entry.</param>
    public SplitButton(Command main, Func<IEnumerable<Command?>> others, Look look = Look.Usual, bool symbol = false) : this(main, look, symbol, null, Menu(others ?? throw new ArgumentNullException(nameof(others)))) { }

    private SplitButton(Command main, Look look, bool symbol, Command?[]? known, Button side)
    {
        ArgumentNullException.ThrowIfNull(main);
        if (look is not (Look.Usual or Look.Main or Look.Danger)) throw new ArgumentException("Both parts stand in one frame, so the look needs one: Usual, Main or Danger.", nameof(look));
        (this.main, this.known, this.side) = (main, known, side);
        Main = main.Button(look, symbol);
        ButtonLook.Put(side, look, named: side is MenuButton);
        side.SetResourceReference(MinWidthProperty, "target");
        side.Padding = new Thickness(0);
        if (side is MenuButton menu) menu.Around = this;
        SetResourceReference(MarginProperty, "space");
        HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(Main);
        Children.Add(side);
        if (look == Look.Usual)
        {
            seam = new Border();
            seam.SetResourceReference(Border.BackgroundProperty, "button-line");
            Children.Add(seam);
            Main.IsEnabledChanged += (_, _) => Join();
            side.IsEnabledChanged += (_, _) => Join();
        }
        // Only while it is on the screen, so commands that live long keep no old buttons.
        Loaded += (_, _) =>
        {
            Listen(false);
            Listen(true);
            Follow();
        };
        Unloaded += (_, _) => Listen(false);
        Follow();
    }

    /// <summary>Two actions that belong together, each with one press: the main one with its words, the second one with its symbol, for example "Open" and beside it "Open the folder".</summary>
    /// <param name="second">It needs a symbol that is understood without words. Its words are its name and its hint.</param>
    public static SplitButton Pair(Command main, Command second, Look look = Look.Usual)
    {
        ArgumentNullException.ThrowIfNull(second);
        if (second.Glyph.Length == 0) throw new ArgumentException("The second action shows only its symbol, so it needs one.", nameof(second));
        return new SplitButton(main, look, false, [second], second.SymbolButton(look));
    }

    private static MenuButton Menu(Func<IEnumerable<Command?>> others) => new(Lang.Say("split.others", "…"), others) { Content = new Symbol("chevronDown", 18) };

    /// <summary>The part with the words.</summary>
    public BusyButton Main { get; }

    /// <summary>The words of the other part, for a screen reader and the hint. Without them it is "Other ways: Save".</summary>
    public string SideName
    {
        get;
        set
        {
            field = value ?? "";
            Follow();
        }
    } = "";

    /// <summary>The main button among these parts of a page or a panel, also when it stands in a frame with others.</summary>
    internal static Button? Lead(UIElement part) => part is SplitButton split ? split.Main : part as Button;

    private void Listen(bool on)
    {
        foreach (var command in (Command?[])[main, .. known ?? []])
        {
            if (command is null) continue;
            if (on) command.Changed += Follow;
            else command.Changed -= Follow;
        }
    }

    private void Follow()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(Follow);
            return;
        }
        bool both = known is null || known.Any(command => command is { IsHidden: false });
        Visibility = main.IsHidden ? Visibility.Collapsed : Visibility.Visible;
        if (!both && side.IsKeyboardFocusWithin) Main.Focus();
        side.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
        Theme.SetCorners(Main, both ? new CornerRadius(8, 0, 0, 8) : new CornerRadius(8));
        Theme.SetCorners(side, new CornerRadius(0, 8, 8, 0));
        Join();
        if (side is not MenuButton && SideName.Length == 0) return;
        string name = SideName.Length > 0 ? SideName : Lang.Say("split.others", main.Words);
        AutomationProperties.SetName(side, name);
        side.ToolTip = name;
    }

    /// <summary>A part that is off has no line, so the seam stays while one of them can be pressed.</summary>
    private void Join()
    {
        if (seam is null) return;
        bool both = side.Visibility == Visibility.Visible;
        (Main.BorderThickness, side.BorderThickness) = (new Thickness(1, 1, both ? 0 : 1, 1), new Thickness(0, 1, 1, 1));
        seam.Visibility = both && (Main.IsEnabled || side.IsEnabled) ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        bool opens = Keyboard.Modifiers == ModifierKeys.Alt && e.Key == Key.System && e.SystemKey == Key.Down || Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.F4;
        if (!opens || e.IsRepeat || side is not MenuButton { IsVisible: true } menu) return;
        e.Handled = true;
        menu.Open();
    }

    protected override Size MeasureOverride(Size available)
    {
        var second = side.Visibility == Visibility.Collapsed ? default : Bare.Measure(side, new Size(double.PositiveInfinity, available.Height));
        double beside = second.Width > 0 ? second.Width + Line : 0;
        seam?.Measure(new Size(Line, available.Height));
        var first = Bare.Measure(Main, new Size(Math.Max(0, available.Width - beside), available.Height));
        return new Size(first.Width + beside, Math.Max(first.Height, second.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        double second = side.Visibility == Visibility.Collapsed ? 0 : Bare.Size(side).Width, beside = second > 0 ? second + Line : 0;
        Bare.Arrange(Main, new Rect(0, 0, Math.Max(0, size.Width - beside), size.Height));
        if (second > 0) Bare.Arrange(side, new Rect(size.Width - second, 0, second, size.Height));
        seam?.Arrange(new Rect(Math.Max(0, size.Width - beside), 0, second > 0 ? Line : 0, size.Height));
        return size;
    }
}
