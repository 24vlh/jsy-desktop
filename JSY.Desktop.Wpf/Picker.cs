using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>One option of a <see cref="Picker{T}"/>.</summary>
/// <param name="Value">What the application gets. Two options need different values.</param>
/// <param name="Title">The name that the person sees and types.</param>
public sealed record Option<T>(T Value, string Title) where T : notnull
{
    public string Glyph { get; init; } = "";

    /// <summary>A muted second line, for example where it is. The search finds it too.</summary>
    public string Detail { get; init; } = "";

    /// <summary>A sign with <see cref="StateWords"/> at the end of the line, for example "Locked".</summary>
    public State State { get; init; }
    public string StateWords { get; init; } = "";

    /// <summary>Why it cannot be chosen now, in words for the person. It takes the place of the second line. Null when it can.</summary>
    public string? Off { get; init; }

    /// <summary>Typing the first letters looks here.</summary>
    public override string ToString() => Title;
}

/// <summary>
/// A field that opens a list of options with a symbol, a second line, a state and a reason why one is off.
/// From ten options on there is a search. "Other…" can stand at the end, and a ring turns while options are being read.
/// For a few plain words a ComboBox is enough. Give it to a <see cref="Field"/> for its label.
/// </summary>
/// <remarks>Enter, Space, F4 and the arrow keys open it, and typing goes on in the open list. Escape clears the search first and then closes.</remarks>
public sealed class Picker<T> : Button where T : notnull
{
    private const int SearchFrom = 10;
    private readonly string hint;
    private readonly Symbol symbol = new() { Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly LineText title = new("BodyText") { VerticalAlignment = VerticalAlignment.Center };
    private readonly Symbol arrow = new("chevronDown", 16) { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Spinner ring = new() { Width = 16, Height = 16, Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly DropPopup popup;
    private readonly SearchField search = new(Lang.Say("picker.search")) { Margin = new Thickness(0, 0, 0, 5), HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly OptionList list;
    private readonly TextBlock message = Words.Small("");
    private readonly Button again = new() { Content = Lang.Say("job.retry") };
    private readonly Slot note, last = new();
    private IReadOnlyList<Option<T>> options = [];
    private CancellationTokenSource? reading;
    private Func<CancellationToken, Task<IReadOnlyList<Option<T>>>>? load;
    private Option<T>? chosen;
    private string problem = "";
    private bool isLoading;

    /// <param name="hint">What shows while nothing is chosen, for example "Choose a vault".</param>
    public Picker(string hint = "")
    {
        this.hint = string.IsNullOrWhiteSpace(hint) ? Lang.Say("picker.choose") : hint;
        SetResourceReference(StyleProperty, "JsyPicker");
        MinWidth = 180;
        list = new OptionList { MaxHeight = 320 };
        list.Pressed += Choose;
        list.Up += () => { if (search.IsVisible) search.Focus(); };
        AutomationProperties.SetName(list, this.hint);
        Fact.SmallLink(again);
        again.Click += (_, _) => Load();
        note = new Slot(10, 7, 10, 7) { Child = new Stack(message, again) { Gap = Gap.Tight } };
        search.TextChanged += (_, _) => Fill();
        var content = new DockPanel { Margin = new Thickness(5), LastChildFill = true };
        foreach (var (part, dock) in new (UIElement, Dock)[] { (search, Dock.Top), (last, Dock.Bottom), (note, Dock.Bottom), (list, Dock.Top) })
        {
            DockPanel.SetDock(part, dock);
            content.Children.Add(part);
        }
        // A picker among the tools of a page has a search of its own width.
        SearchField.SetRoom(content, 0);
        var frame = new ContentControl();
        KeyboardNavigation.SetTabNavigation(frame, KeyboardNavigationMode.Cycle);
        frame.SetResourceReference(StyleProperty, "JsyDropDown");
        frame.Content = content;
        // Inside the button it has the scale of its text. The room for the shadow is part of its size.
        popup = new DropPopup { Child = frame, PlacementTarget = this, Focusable = false };
        popup.Opened += (_, _) => Tell(ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded);
        popup.Closed += (_, _) => Closed();
        frame.PreviewKeyDown += Keys;
        frame.PreviewTextInput += Typed;
        // Windows hands on what happens in the list to the button around it. A press in the list is no press on that button.
        frame.AddHandler(ClickEvent, new RoutedEventHandler((_, e) => e.Handled = true));
        frame.MouseLeftButtonDown += (_, e) => e.Handled = true;
        frame.MouseLeftButtonUp += (_, e) => e.Handled = true;
        var face = new DockPanel();
        foreach (var (part, dock) in new (UIElement, Dock)[] { (popup, Dock.Left), (symbol, Dock.Left), (arrow, Dock.Right), (ring, Dock.Right), (title, Dock.Left) })
        {
            DockPanel.SetDock(part, dock);
            face.Children.Add(part);
        }
        Content = face;
        Draw();
    }

    /// <summary>The options in their order. The chosen one stays chosen while its value is among them.</summary>
    public IReadOnlyList<Option<T>> Options
    {
        get => options;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Select(option => option.Value).Distinct().Count() != value.Count) throw new ArgumentException("Two options have the same value.", nameof(value));
            options = [.. value];
            if (chosen is not null) chosen = options.FirstOrDefault(option => option.Value.Equals(chosen.Value));
            Fill();
            Draw();
        }
    }

    /// <summary>Read the options each time the list opens. Those from the last time show meanwhile, with a turning ring.</summary>
    public Func<CancellationToken, Task<IReadOnlyList<Option<T>>>>? Source { get; set => load = field = value; }

    /// <summary>What stands at the end, for example "Other…" to choose a file. It closes the list first.</summary>
    public Command? Other
    {
        get;
        set
        {
            field = value;
            last.Content = null;
            if (value is null) return;
            var button = new Button { Content = value.Glyph.Length > 0 ? new SymbolText(value.Glyph, value.Words) : value.Words.Replace("_", "__"), HorizontalContentAlignment = HorizontalAlignment.Left };
            button.SetResourceReference(StyleProperty, "JsyBareButton");
            button.Click += (_, _) =>
            {
                // The list is closed first, because the command can open a window.
                Close();
                Dispatcher.BeginInvoke(() => value.Run(this));
            };
            var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 0), Margin = new Thickness(0, 5, 0, 0), Child = button };
            line.SetResourceReference(Border.BorderBrushProperty, "border");
            last.Child = line;
            last.Visibility = Visibility.Visible;
        }
    }

    /// <summary>The words "Other…" in the language of the application.</summary>
    public static string OtherWords => Lang.Say("picker.other");

    /// <summary>The chosen option, or null.</summary>
    public Option<T>? Chosen => chosen;

    /// <summary>Choose an option from the application. False when there is none with this value. It does not raise <see cref="Changed"/>.</summary>
    public bool Choose(T value)
    {
        if (options.FirstOrDefault(option => option.Value.Equals(value)) is not { } found) return false;
        chosen = found;
        Draw();
        return true;
    }

    /// <summary>Choose nothing.</summary>
    public void Clear()
    {
        chosen = null;
        Draw();
    }

    /// <summary>The person chose another option.</summary>
    public event Action<Option<T>>? Changed;

    /// <summary>The options are being read. With <see cref="Source"/> the picker sets it itself.</summary>
    public bool IsLoading
    {
        get => isLoading;
        set
        {
            if (isLoading == value) return;
            isLoading = value;
            Fill();
            Draw();
        }
    }

    public bool IsOpen => popup.IsOpen;

    /// <summary>Open the list below the field, or above it when there is no room.</summary>
    public void Open() => Open("");

    private void Open(string typed)
    {
        if (popup.IsOpen || !IsEnabled || !IsVisible) return;
        search.Text = "";
        ((FrameworkElement)popup.Child).MinWidth = ActualWidth + 24;
        ((FrameworkElement)popup.Child).MaxWidth = Math.Max(ActualWidth, 420) + 24;
        Fill();
        popup.IsOpen = true;
        Lead(typed);
        Load();
    }

    /// <summary>Bring the keyboard into the open list. Without an option it stays on the field until there is one.</summary>
    private void Lead(string typed)
    {
        popup.Child.UpdateLayout();
        if (search.Visibility == Visibility.Visible)
        {
            search.Focus();
            search.Text = typed;
            search.CaretIndex = typed.Length;
            list.Show(chosen);
        }
        else list.Take(chosen, typed);
    }

    /// <summary>Close the list and choose nothing.</summary>
    public void Close()
    {
        bool held = Accessibility.Holds(popup.Child);
        popup.Close();
        if (held) Focus();
    }

    private void Closed()
    {
        if (reading is not null)
        {
            reading.Cancel();
            IsLoading = false;
        }
        // A press beside the list closed it.
        if (Accessibility.Holds(popup.Child)) Focus();
        Tell(ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed);
    }

    private void Choose(object option)
    {
        var next = (Option<T>)option;
        if (next.Off is not null) return;
        bool other = !Equals(chosen, next);
        chosen = next;
        Draw();
        Close();
        if (other) Changed?.Invoke(next);
    }

    private async void Load()
    {
        if (load is null) return;
        reading?.Cancel();
        var now = reading = new CancellationTokenSource();
        problem = "";
        IsLoading = true;
        try
        {
            var found = await load(now.Token);
            if (now.IsCancellationRequested) return;
            Options = found;
            if (popup.IsOpen && IsKeyboardFocused) Lead("");
        }
        catch (Exception error)
        {
            if (now.IsCancellationRequested) return;
            Mistake.Look(error);
            problem = Job.InWords(error);
        }
        finally { if (reading == now && !now.IsCancellationRequested) IsLoading = false; }
        Fill();
    }

    /// <summary>Show what fits the search, and say why there is nothing.</summary>
    private void Fill()
    {
        bool searches = options.Count >= SearchFrom;
        search.Visibility = searches ? Visibility.Visible : Visibility.Collapsed;
        string words = searches ? search.Text : "";
        Option<T>[] shown = [.. options.Where(option => SearchField.Finds(words, option.Title, option.Detail))];
        list.Fill(shown, chosen);
        list.Visibility = shown.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        string text = problem.Length > 0 ? problem : shown.Length > 0 ? "" : isLoading ? Lang.Say("list.loading") : options.Count > 0 ? Lang.Say("list.nothingFound") : Lang.Say("picker.none");
        bool changed = message.Said() != text;
        message.Text = text;
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        again.Visibility = problem.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        note.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (changed && text.Length > 0 && popup.IsOpen) Accessibility.Announce(message);
    }

    private void Draw()
    {
        title.Whole = chosen?.Title ?? hint;
        if (chosen is null) title.SetResourceReference(TextBlock.ForegroundProperty, "text-muted");
        else title.ClearValue(TextBlock.ForegroundProperty);
        symbol.Glyph = chosen?.Glyph ?? "";
        symbol.Visibility = symbol.Glyph.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ring.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        arrow.Visibility = isLoading ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetItemStatus(this, isLoading ? Lang.Say("list.loading") : "");
        if (AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged))
            UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, "", chosen?.Title ?? "");
    }

    // ---- Keys and pointer

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (popup.EndsWith(e))
        {
            Close();
            Focus();
            e.Handled = true;
        }
        else base.OnMouseLeftButtonDown(e);
    }

    protected override void OnClick()
    {
        base.OnClick();
        Open();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (!popup.IsOpen && !e.IsRepeat && key is Key.Down or Key.Up or Key.F4 && (Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            // Alt+F4 closes the window.
            if (key == Key.F4 && Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            Open();
        }
        else if (popup.IsOpen && IsKeyboardFocused && key is Key.Escape or Key.F4)
        {
            e.Handled = true;
            Close();
        }
        else base.OnKeyDown(e);
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        if (!popup.IsOpen && e.Text.Length > 0 && !char.IsControl(e.Text[0]) && e.Text != " ")
        {
            e.Handled = true;
            Open(e.Text);
        }
        else base.OnTextInput(e);
    }

    private void Keys(object sender, KeyEventArgs e)
    {
        bool inSearch = search.IsKeyboardFocusWithin;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.Escape when !inSearch || search.Text.Length == 0:
            case Key.F4 when Keyboard.Modifiers == ModifierKeys.None:
            case Key.Up when Keyboard.Modifiers == ModifierKeys.Alt:
                Close();
                break;
            case Key.Down when inSearch:
                list.Take(search.Text.Length == 0 ? chosen : null, "");
                break;
            case Key.Enter when inSearch:
                if (list.First is { } first && (search.Text.Length > 0 || chosen is null)) Choose(first);
                else Close();
                break;
            case Key.Tab when !again.IsVisible && last.Child is null:
                // As in a ComboBox, Tab leaves the list and goes on from the field.
                Close();
                MoveFocus(new TraversalRequest(Keyboard.Modifiers == ModifierKeys.Shift ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Whoever types in the list goes on in the search. In a short list WPF looks for the first letters.</summary>
    private void Typed(object sender, TextCompositionEventArgs e)
    {
        if (!search.IsVisible || !list.IsKeyboardFocusWithin || e.Text.Length == 0 || char.IsControl(e.Text[0]) || e.Text == " ") return;
        e.Handled = true;
        search.Focus();
        search.Text += e.Text;
        search.CaretIndex = search.Text.Length;
    }

    private void Tell(ExpandCollapseState before, ExpandCollapseState now)
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged))
            UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, before, now);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>For a screen reader it is a ComboBox: its name, the chosen option and whether it is open.</summary>
    private sealed class Peer(Picker<T> owner) : FrameworkElementAutomationPeer(owner), IExpandCollapseProvider, IValueProvider
    {
        public override object? GetPattern(PatternInterface pattern) => pattern is PatternInterface.ExpandCollapse or PatternInterface.Value ? this : base.GetPattern(pattern);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ComboBox;
        protected override string GetClassNameCore() => "Picker";
        /// <summary>The open list is a window of its own, and Windows finds it there.</summary>
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        public ExpandCollapseState ExpandCollapseState => owner.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        public void Expand() => owner.Dispatcher.BeginInvoke(owner.Open, DispatcherPriority.Input);
        public void Collapse() => owner.Close();
        public bool IsReadOnly => true;
        public string Value => owner.chosen?.Title ?? "";
        public void SetValue(string value) => throw new InvalidOperationException();
    }

    /// <summary>The options in view. The others are made when they scroll into it.</summary>
    private sealed class OptionList : ListBox
    {
        public OptionList()
        {
            SetResourceReference(StyleProperty, typeof(ListBox));
            (Background, BorderThickness) = (System.Windows.Media.Brushes.Transparent, default);
            VirtualizingPanel.SetIsVirtualizing(this, true);
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Standard);
            VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
            ScrollViewer.SetCanContentScroll(this, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        }

        /// <summary>The person chose this option.</summary>
        public event Action<object>? Pressed;

        /// <summary>The arrow key left the first option.</summary>
        public event Action? Up;

        private IEnumerable<Option<T>> Possible => Items.OfType<Option<T>>().Where(option => option.Off is null);
        public object? First => Possible.FirstOrDefault();

        public void Fill(IReadOnlyList<Option<T>> options, Option<T>? chosen)
        {
            if (ItemsSource is IReadOnlyList<Option<T>> now && now.SequenceEqual(options))
            {
                SelectedItem = chosen;
                return;
            }
            var focused = (Keyboard.FocusedElement as ListBoxItem)?.DataContext as Option<T>;
            bool held = IsKeyboardFocusWithin;
            ItemsSource = options;
            SelectedItem = chosen;
            if (!held) return;
            UpdateLayout();
            Take(options.FirstOrDefault(option => focused is not null && option.Value.Equals(focused.Value)) ?? chosen, "");
        }

        public void Show(Option<T>? option)
        {
            if (option is not null) ScrollIntoView(option);
        }

        /// <summary>Move the keyboard to this option, to the first one with these letters, or to the first one.</summary>
        public bool Take(Option<T>? option, string letters)
        {
            var target = letters.Length > 0 ? Possible.FirstOrDefault(each => each.Title.StartsWith(letters, true, Lang.Culture)) : null;
            target ??= option is { Off: null } && Items.Contains(option) ? option : Possible.FirstOrDefault();
            if (target is null) return false;
            ScrollIntoView(target);
            UpdateLayout();
            return ItemContainerGenerator.ContainerFromItem(target) is ListBoxItem row && row.Focus();
        }

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            var (row, option) = ((ListBoxItem)element, (Option<T>)item);
            row.SetResourceReference(MinHeightProperty, "target");
            row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var line = new RecordTitle(option.Glyph, option.Title, option.Off ?? option.Detail);
            row.Content = option.StateWords.Length == 0 ? line : new Ends(line, new RowState { State = option.State, Label = option.StateWords });
            row.IsEnabled = option.Off is null;
            AutomationProperties.SetName(row, option.Title);
            AutomationProperties.SetHelpText(row, option.Off ?? string.Join(". ", ((string[])[option.Detail, option.StateWords]).Where(words => words.Length > 0)));
        }

        // A press only marks the option. It is chosen when the button is let go on it, or with Enter.
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            if (e.OriginalSource is DependencyObject part && ContainerFromElement(this, part) is ListBoxItem { IsEnabled: true } row) Press(row, e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is ListBoxItem row && row.DataContext is Option<T> option)
            {
                if (e.Key is Key.Enter or Key.Space)
                {
                    Press(row, e);
                    return;
                }
                if (e.Key == Key.Up && ReferenceEquals(option, First))
                {
                    e.Handled = true;
                    Up?.Invoke();
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        private void Press(ListBoxItem row, RoutedEventArgs e)
        {
            if (ItemContainerGenerator.ItemFromContainer(row) is not Option<T> option) return;
            e.Handled = true;
            ReleaseMouseCapture();
            Pressed?.Invoke(option);
        }
    }
}
