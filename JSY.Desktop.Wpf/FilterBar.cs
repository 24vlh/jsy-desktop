using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>One button of a <see cref="FilterBar"/>, for example "Expires soon 3".</summary>
public sealed class Filter
{
    private readonly Func<int>? count;
    private bool isOn;

    /// <param name="words">What it shows, in one to three words.</param>
    /// <param name="count">How many records it would show now. Count them after the search, so the number says what a press gives.</param>
    /// <param name="state">Gives the number a sign and a colour while there is something to count, for example Error for "Expired".</param>
    public Filter(string words, Func<int>? count = null, State state = State.Normal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(words);
        (Words, this.count, State) = (words, count, state);
        Recount();
    }

    public string Words { get; }
    public State State { get; }

    /// <summary>The number at the last <see cref="FilterBar.Refresh"/>. Null without a count.</summary>
    public int? Count { get; private set; }

    /// <summary>The person sees only what this filter lets through.</summary>
    public bool IsOn
    {
        get => isOn;
        set
        {
            if (isOn == value) return;
            isOn = value;
            Changed?.Invoke(this);
        }
    }

    internal event Action<Filter>? Changed;

    internal void Set(bool on) => isOn = on;
    internal void Recount() => Count = count?.Invoke();

    /// <summary>The state counts only while something has it. Nothing expired is no reason for red.</summary>
    internal State Shown => Count == 0 ? State.Normal : State;
    internal string Name => Count is { } number ? $"{Words}, {number.ToString("N0", Lang.Culture)}" : Words;
}

/// <summary>
/// Small buttons with a count above a list. Several can be on, and "Clear all" ends them. With <see cref="OneOf"/> exactly one is on.
/// For the keyboard the bar is one stop and the arrow keys move inside it. Where the buttons do not fit, one button with a menu takes their place.
/// </summary>
/// <remarks>Give it to <see cref="ListPage.Filters"/>. After every search and every change of the records call <see cref="Refresh"/>.</remarks>
public sealed class FilterBar : Panel
{
    private readonly bool one;
    private readonly Chip[] chips;
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button clear = new() { Content = Lang.Say("filter.clear"), Visibility = Visibility.Hidden, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
    private readonly SymbolText menuWords = new("filter", Lang.Say("filter.menu"));
    private readonly MenuButton menu;
    private bool isNarrow, setting;

    /// <summary>Several filters can be on. What they mean together is up to the application. Usually a record has to pass one of them.</summary>
    public FilterBar(params Filter[] filters) : this(false, filters) { }

    /// <summary>One choice of a few, for example "All", "Active" and "Expired". The first one is on at the start, and the arrow keys move the choice.</summary>
    public static FilterBar OneOf(params Filter[] filters) => new(true, filters);

    private FilterBar(bool one, Filter[] filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.Length == 0) throw new ArgumentException("Supply at least one filter.", nameof(filters));
        this.one = one;
        Filters = [.. filters];
        chips = [.. filters.Select(filter => new Chip(this, filter))];
        for (int i = 0; i < chips.Length; i++)
        {
            chips[i].Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0);
            AutomationProperties.SetPositionInSet(chips[i], i + 1);
            AutomationProperties.SetSizeOfSet(chips[i], chips.Length);
            row.Children.Add(chips[i]);
            filters[i].Changed += Turned;
        }
        if (one)
        {
            var first = filters.FirstOrDefault(filter => filter.IsOn) ?? filters[0];
            foreach (var filter in filters) filter.Set(filter == first);
        }
        else
        {
            Fact.SmallLink(clear);
            clear.Click += (_, _) => Clear();
            clear.IsTabStop = false;
            row.Children.Add(clear);
        }
        menu = new MenuButton(Lang.Say("filter.menu"), (Func<IEnumerable<Control>>)Items) { Content = menuWords, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Hidden };
        Children.Add(row);
        Children.Add(menu);
        AutomationProperties.SetName(this, Lang.Say("filter.menu"));
        row.PreviewKeyDown += Move;
        Lead(chips.FirstOrDefault(chip => chip.Filter.IsOn) ?? chips[0]);
        Draw();
    }

    public IReadOnlyList<Filter> Filters { get; }

    /// <summary>The filters that are on, in their order.</summary>
    public IReadOnlyList<Filter> On => [.. Filters.Where(filter => filter.IsOn)];

    /// <summary>The list shows less than everything. In a bar with one choice the first filter is the one that shows all.</summary>
    public bool IsFiltering => one ? !Filters[0].IsOn : Filters.Any(filter => filter.IsOn);

    /// <summary>Another filter is on or off, by the person or by the application. Show the records again and call <see cref="Refresh"/>.</summary>
    public event Action? Changed;

    /// <summary>Count again. Do it after every search and whenever the records changed.</summary>
    public void Refresh()
    {
        foreach (var filter in Filters) filter.Recount();
        Draw();
    }

    /// <summary>Show everything again.</summary>
    public void Clear()
    {
        if (!IsFiltering) return;
        bool held = clear.IsKeyboardFocusWithin;
        Set(filter => one && filter == Filters[0]);
        if (!held) return;
        Lead(chips[0]);
        chips[0].Focus();
    }

    private void Turned(Filter filter)
    {
        if (setting) return;
        // Of one choice the one that is on cannot be taken away, only another one can take its place.
        if (one) Set(each => each == filter);
        else Tell();
    }

    private void Set(Func<Filter, bool> wanted)
    {
        setting = true;
        foreach (var filter in Filters) filter.IsOn = wanted(filter);
        setting = false;
        if (one) Lead(chips.First(chip => chip.Filter.IsOn));
        Tell();
    }

    private void Tell()
    {
        Draw();
        Changed?.Invoke();
    }

    private void Draw()
    {
        foreach (var chip in chips) chip.Draw();
        int on = Filters.Count(filter => filter.IsOn);
        clear.Visibility = on > 0 ? Visibility.Visible : Visibility.Hidden;
        var chosen = one ? On[0] : null;
        menuWords.Text = chosen is not null ? Short(chosen) : on == 0 ? Lang.Say("filter.menu") : Lang.Count("filter.menuOn", on);
        if (chosen is not null) Accessibility.Name(menu, Lang.Say("filter.menu"), chosen.Name);
        else AutomationProperties.SetName(menu, menuWords.Text);
    }

    private static string Short(Filter filter) => filter.Count is { } number ? $"{filter.Words} {number.ToString("N0", Lang.Culture)}" : filter.Words;

    /// <summary>The Tab key comes to this button.</summary>
    private void Lead(Chip to)
    {
        foreach (var chip in chips) chip.IsTabStop = chip == to;
    }

    private void Move(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        List<ButtonBase> stops = [.. chips];
        if (clear.IsVisible) stops.Add(clear);
        int at = stops.FindIndex(stop => stop.IsKeyboardFocused);
        int to = e.Key switch
        {
            Key.Left or Key.Up => Math.Max(0, at - 1),
            Key.Right or Key.Down => Math.Min(stops.Count - 1, at + 1),
            Key.Home => 0,
            Key.End => stops.Count - 1,
            _ => -1
        };
        if (at < 0 || to < 0) return;
        e.Handled = true;
        if (to == at) return;
        if (stops[to] is Chip chip)
        {
            Lead(chip);
            if (one) chip.Filter.IsOn = true;
        }
        stops[to].Focus();
    }

    private IEnumerable<Control> Items()
    {
        var entries = Filters.Select(filter => (Filter: filter, Item: MenuButton.Item("", filter.Words, static () => { }))).ToArray();
        bool showing = false;
        void Show()
        {
            showing = true;
            foreach (var (filter, item) in entries)
            {
                item.IsChecked = filter.IsOn;
                item.Icon = filter.IsOn ? new Symbol("check", 18) : null;
                item.InputGestureText = filter.Count?.ToString("N0", Lang.Culture) ?? "";
            }
            showing = false;
        }
        foreach (var (filter, item) in entries)
        {
            (item.StaysOpenOnClick, item.IsCheckable) = (!one, true);
            // Not the click: a screen reader sets the tick without one.
            item.Checked += Chosen;
            item.Unchecked += Chosen;
            void Chosen(object sender, RoutedEventArgs e)
            {
                if (showing) return;
                filter.IsOn = one || item.IsChecked;
                Show();
            }
        }
        Show();
        foreach (var (_, item) in entries) yield return item;
        if (one || !IsFiltering) yield break;
        yield return new Separator();
        yield return MenuButton.Item("", Lang.Say("filter.clear"), Clear);
    }

    protected override Size MeasureOverride(Size available)
    {
        var endless = new Size(double.PositiveInfinity, double.PositiveInfinity);
        row.Measure(endless);
        menu.Measure(available);
        bool narrow = row.DesiredSize.Width > available.Width + .01;
        if (narrow != isNarrow || row.Visibility == menu.Visibility)
        {
            bool held = IsKeyboardFocusWithin;
            isNarrow = narrow;
            (row.Visibility, menu.Visibility) = narrow ? (Visibility.Hidden, Visibility.Visible) : (Visibility.Visible, Visibility.Hidden);
            if (held) Dispatcher.BeginInvoke(() => Accessibility.FocusFirst(this), DispatcherPriority.Input);
        }
        return narrow ? menu.DesiredSize : row.DesiredSize;
    }

    protected override Size ArrangeOverride(Size size)
    {
        row.Arrange(new Rect(new Point(), isNarrow ? new Size() : row.DesiredSize));
        menu.Arrange(new Rect(new Point(), menu.DesiredSize));
        return size;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);

    /// <summary>One filter as a button. Its words have the same room in both weights, so the others stay where they are.</summary>
    private sealed class Chip : ChipButton
    {
        private readonly FilterBar bar;
        private readonly TextBlock words = Line(), room = Line(), count = Line();
        private readonly Symbol sign = new() { Width = 16, Height = 16, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

        public Chip(FilterBar bar, Filter filter)
        {
            (this.bar, Filter) = (bar, filter);
            (words.Text, room.Text) = (filter.Words, filter.Words);
            (room.FontWeight, room.Visibility) = (FontWeights.SemiBold, Visibility.Hidden);
            words.HorizontalAlignment = HorizontalAlignment.Center;
            count.Margin = new Thickness(6, 0, 0, 0);
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Grid { Children = { room, words } }, sign, count } };
        }

        public Filter Filter { get; }

        private static TextBlock Line() => new() { LineHeight = 20, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, VerticalAlignment = VerticalAlignment.Center };

        public void Draw()
        {
            Draw(Filter.IsOn);
            words.FontWeight = Filter.IsOn ? FontWeights.SemiBold : FontWeights.Normal;
            count.Text = Filter.Count?.ToString("N0", Lang.Culture) ?? "";
            count.Visibility = Filter.Count is null ? Visibility.Collapsed : Visibility.Visible;
            bool plain = Filter.Shown == State.Normal;
            var (colour, glyph) = Tone.Of(Filter.Shown);
            count.SetResourceReference(TextBlock.ForegroundProperty, plain ? "text-muted" : colour);
            count.FontWeight = plain ? FontWeights.Normal : FontWeights.SemiBold;
            sign.SetResourceReference(ForegroundProperty, colour);
            sign.Glyph = plain ? "" : glyph;
            sign.Visibility = plain ? Visibility.Collapsed : Visibility.Visible;
            count.Margin = new Thickness(plain ? 6 : 4, 0, 0, 0);
            AutomationProperties.SetName(this, Filter.Name);
        }

        protected override void OnToggle()
        {
            bar.Lead(this);
            Filter.IsOn = bar.one || !Filter.IsOn;
            // Pressed again, the one choice stays.
            Draw();
        }

        protected override AutomationPeer OnCreateAutomationPeer() => bar.one ? new ChoicePeer(this) : new ToggleButtonAutomationPeer(this);

        private sealed class ChoicePeer(Chip owner) : FrameworkElementAutomationPeer(owner), ISelectionItemProvider
        {
            public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.SelectionItem ? this : base.GetPattern(pattern);
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.RadioButton;
            protected override string GetClassNameCore() => nameof(Filter);
            protected override List<AutomationPeer>? GetChildrenCore() => null;
            public bool IsSelected => owner.Filter.IsOn;
            public IRawElementProviderSimple SelectionContainer => null!;
            public void Select() => owner.Dispatcher.BeginInvoke(owner.OnToggle, DispatcherPriority.Input);
            public void AddToSelection() => Select();
            public void RemoveFromSelection() => throw new InvalidOperationException();
        }
    }
}

/// <summary>A small button that stays on until it is pressed again. While it is on it has the soft app colour with a line around it.</summary>
/// <remarks>What it does belongs into OnToggle and not into the click, because a screen reader turns it on and off without one.</remarks>
internal abstract class ChipButton : ToggleButton
{
    protected ChipButton()
    {
        SetResourceReference(StyleProperty, typeof(ToggleButton));
        SetResourceReference(ForegroundProperty, "text");
        (FontSize, MinHeight, Padding, BorderThickness, Cursor) = (14, 28, new Thickness(9, 3, 9, 3), new Thickness(1), Cursors.Hand);
    }

    protected void Draw(bool on)
    {
        IsChecked = on;
        SetResourceReference(BackgroundProperty, on ? "accent-soft" : "raised");
        SetResourceReference(BorderBrushProperty, on ? "accent" : "border");
    }
}
