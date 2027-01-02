using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// WPF gives borders and panels no automation peer, so a name or live setting on them never reaches a screen reader.
/// This peer exposes the name. With <paramref name="whole"/> it stands for its content and hides the parts.
/// </summary>
internal sealed class RegionPeer(FrameworkElement owner, AutomationControlType type, bool whole = false)
    : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => type;
    protected override string GetClassNameCore() => Owner.GetType().Name;
    protected override List<AutomationPeer>? GetChildrenCore() => whole ? null : base.GetChildrenCore();
    protected override bool IsControlElementCore() => base.IsControlElementCore() && GetNameCore().Length > 0;
    protected override bool IsContentElementCore() => base.IsContentElementCore() && GetNameCore().Length > 0;
}

/// <summary>Names, announcements and focus shared by the controls that change in place.</summary>
internal static class Accessibility
{
    private static readonly DependencyProperty QueuedProperty = DependencyProperty.RegisterAttached(
        "Queued", typeof(bool), typeof(Accessibility), new PropertyMetadata(false));

    /// <summary>
    /// Ask a screen reader to read the element once its new content is in place.
    /// Several changes in one go give one announcement. Content that arrives with its page gives none, because the person reads the page.
    /// A part that is new in an open page is not loaded yet. It is read as soon as it is.
    /// </summary>
    /// <param name="news">
    /// The words are a message by themselves, so they are read also when their page is not there yet. Without it a part that nobody can see yet only takes its first values.
    /// </param>
    public static void Announce(FrameworkElement element, bool news = false)
    {
        if (AutomationProperties.GetLiveSetting(element) == AutomationLiveSetting.Off || (bool)element.GetValue(QueuedProperty)) return;
        if (!element.IsLoaded && !news && !IsInOpenPage(element)) return;
        element.SetValue(QueuedProperty, true);
        if (element.IsLoaded) Read();
        else element.Loaded += Arrived;

        void Arrived(object sender, RoutedEventArgs e)
        {
            element.Loaded -= Arrived;
            Read();
        }

        void Read() => element.Dispatcher.BeginInvoke(() =>
        {
            element.ClearValue(QueuedProperty);
            if (!element.IsVisible || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) return;
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Something around the element is on the screen already, so the element is new there and did not come with its page.</summary>
    private static bool IsInOpenPage(DependencyObject element)
    {
        for (var around = Parent(element); around is not null; around = Parent(around))
            if (around is FrameworkElement { IsLoaded: true }) return true;
        return false;
    }

    /// <summary>Keep the accessible name current until the application supplies its own.</summary>
    public static void Name(DependencyObject element, ref string current, string next)
    {
        if (AutomationProperties.GetName(element) == current)
            element.SetCurrentValue(AutomationProperties.NameProperty, next);
        current = next;
    }

    private static readonly DependencyProperty WordProperty = DependencyProperty.RegisterAttached("Word", typeof(string), typeof(Accessibility));

    /// <summary>
    /// The name of a button that has several of its kind beside it, so it goes on with what the button belongs to: "Less, Port". The word itself does not stand on the button, because that shows a symbol
    /// or what was chosen, so it is kept for whoever has to know which button this is.
    /// </summary>
    public static void Name(DependencyObject button, string word, string about)
    {
        AutomationProperties.SetName(button, $"{word}, {about}");
        button.SetValue(WordProperty, word);
    }

    /// <summary>
    /// The words stand on this button, and others like it can stand on the same page. So its name goes on with the title of its line: "Open in the browser, Every version".
    /// It follows the words. A name that the application gives, before or after, takes its place, and a button with a content of its own kind names itself.
    /// </summary>
    public static void BelongsTo(Button button, string title)
    {
        if (button.Content is not (null or string or SymbolText) || AutomationProperties.GetName(button) is { Length: > 0 } given && given != OnButton(button.Content)) return;
        button.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(Button.Content)) { RelativeSource = RelativeSource.Self, Mode = BindingMode.OneWay, Converter = new InLine(title) });
    }

    /// <summary>The words inside the content changed. Nothing happens to a button that belongs to no line.</summary>
    public static void NameAgain(DependencyObject button) => BindingOperations.GetBindingExpression(button, AutomationProperties.NameProperty)?.UpdateTarget();

    /// <summary>Behind a low line stands the letter for the keyboard, and two of them are a real one.</summary>
    private static string OnButton(object? content) => content switch { string text => Regex.Replace(text, "_(.)", "$1"), SymbolText text => text.Text, _ => "" };

    private sealed class InLine(string title) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => OnButton(value) is { Length: > 0 } words ? $"{words}, {title}" : "";
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>"Less" of "Less, Port". Null when the button has no such name.</summary>
    public static string? WordOf(DependencyObject button) =>
        button.GetValue(WordProperty) is string word && AutomationProperties.GetName(button).StartsWith(word + ",", StringComparison.Ordinal) ? word : null;

    /// <summary>The words that show inside the element, part by part and without those of buttons.</summary>
    public static void Collect(DependencyObject part, List<string> words)
    {
        if (part is UIElement { Visibility: not Visibility.Visible } or ButtonBase) return;
        // What is chosen in a drop-down. Its name only says what the choice is about.
        string name = part is ComboBox { SelectedItem: string chosen } ? chosen : AutomationProperties.GetName(part);
        if (name.Length == 0 && part is TextBlock text) name = text.Said();
        if (name.Length > 0) words.Add(name);
        else
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++) Collect(VisualTreeHelper.GetChild(part, i), words);
    }

    /// <summary>Move keyboard focus to the first control inside the element.</summary>
    public static bool FocusFirst(UIElement element) => element.IsVisible &&
        element.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)) && element.IsKeyboardFocusWithin;

    /// <summary>
    /// The keyboard is inside this element now. When its control was taken out a moment ago, IsKeyboardFocusWithin still says yes.
    /// </summary>
    public static bool Holds(UIElement element)
    {
        for (var part = Keyboard.FocusedElement as DependencyObject; part is not null; part = Parent(part))
            if (part == element) return true;
        return false;
    }

    /// <summary>The element with the keyboard. For a link that is the text around it, which can lead back to the link.</summary>
    public static UIElement? Focused()
    {
        var part = Keyboard.FocusedElement as DependencyObject;
        while (part is not null and not UIElement) part = Parent(part);
        return part as UIElement;
    }

    public static DependencyObject? Parent(DependencyObject part) =>
        (part is Visual ? VisualTreeHelper.GetParent(part) : null) ?? LogicalTreeHelper.GetParent(part);

    /// <summary>A control that takes what the person enters or chooses. A button is none: a key that is still held would press it.</summary>
    public static bool IsField(object control) => control is UIElement and (not ButtonBase or ToggleButton { TemplatedParent: null });

    /// <summary>Move keyboard focus to the first field inside the element, past every button. In a row of tabs that is the open one.</summary>
    /// <param name="fits">Whether the first field may have it. No other one takes its place, because Tab goes through them in order.</param>
    public static bool FocusField(DependencyObject parent, Func<FrameworkElement, bool>? fits = null) => Look(parent, fits) == true;

    /// <summary>
    /// Something opens in front of the person: a page, a step, a subject or a result. It shows from its beginning, and the keyboard goes along when it was here.
    /// WPF scrolls to everything that gets the keyboard, with the least movement and counted from where things stood before. So what shows is decided after that, and never only before.
    /// </summary>
    /// <param name="whole">What opened.</param>
    /// <param name="keyboard">Gives the keyboard, usually with <see cref="Enter"/>. Null when the person is elsewhere.</param>
    public static void Open(FrameworkElement whole, Action? keyboard)
    {
        Begin();
        if (keyboard is null) return;
        keyboard();
        Begin();

        void Begin()
        {
            foreach (var view in Scrolling(whole)) view.ScrollToTop();
            Show(whole);
        }
    }

    /// <summary>
    /// Give the keyboard to what just opened: to its first field when that shows, otherwise to the region. A field further down waits for Tab, because going there would hide the words above it.
    /// </summary>
    /// <param name="orButton">Without any field the first button gets it, for example "Try again" where a list was.</param>
    public static void Enter(DependencyObject parent, FrameworkElement region, bool orButton = false)
    {
        bool? given = Look(parent, IsSeen);
        if (given is null && orButton) given = Look(parent, IsSeen, buttons: true);
        if (given != true) Rest(region);
    }

    /// <summary>
    /// Bring an element into view from its top, in everything that scrolls around it, with as much of what follows as there is room for. What shows already does not move.
    /// </summary>
    /// <param name="to">The last element that belongs to it, for example the end of the text below a heading. Without it that is the element itself.</param>
    public static void Show(FrameworkElement from, FrameworkElement? to = null)
    {
        if (PresentationSource.FromVisual(from) is null) return;
        to ??= from;
        from.UpdateLayout();
        foreach (var (view, seen) in Around(from))
        {
            double top = from.TranslatePoint(default, seen).Y - Ring, end = to.TranslatePoint(new Point(0, to.ActualHeight), seen).Y + Ring;
            double move = Math.Min(top, Math.Max(0, end - seen.ActualHeight));
            if (Math.Abs(move) < .5) continue;
            view.ScrollToVerticalOffset(view.VerticalOffset + move);
            view.UpdateLayout();
        }
    }

    /// <summary>Move down just so far that the end of this part shows, and never so far that its beginning goes. What shows already does not move.</summary>
    public static void ShowEnd(FrameworkElement part)
    {
        if (PresentationSource.FromVisual(part) is null) return;
        part.UpdateLayout();
        foreach (var (view, seen) in Around(part))
        {
            double top = part.TranslatePoint(default, seen).Y - Ring, end = part.TranslatePoint(new Point(0, part.ActualHeight), seen).Y + Ring;
            double move = Math.Min(top, end - seen.ActualHeight);
            if (move < .5) continue;
            view.ScrollToVerticalOffset(view.VerticalOffset + move);
            view.UpdateLayout();
        }
    }

    private static readonly DependencyProperty KeptProperty = DependencyProperty.RegisterAttached("Kept", typeof(FrameworkElement), typeof(Accessibility));

    /// <summary>What was just shown stays in view when the room gets smaller, for example because the buttons of a panel come after its result, and when something above it grows, for example because a second warning comes. It ends when the person scrolls.</summary>
    public static void Keep(FrameworkElement part)
    {
        foreach (var (view, _) in Around(part))
        {
            view.SetValue(KeptProperty, part);
            view.ScrollChanged -= RoomChanged;
            view.ScrollChanged += RoomChanged;
        }
    }

    private static void RoomChanged(object sender, ScrollChangedEventArgs e)
    {
        var view = (ScrollViewer)sender;
        if (e.OriginalSource != view) return;
        // What grows while the view also moved can be a list that measures its rows as the person scrolls. That is theirs.
        bool grows = e.ExtentHeightChange > 0 && e.VerticalChange == 0;
        if ((e.ViewportHeightChange < 0 || grows) && view.GetValue(KeptProperty) is FrameworkElement { IsVisible: true } part)
        {
            // Not in the middle of the layout that changed it.
            view.Dispatcher.BeginInvoke(() => Show(part), DispatcherPriority.Loaded);
            return;
        }
        // Without another height it was the person who moved it, or something else that came into view.
        if (e.VerticalChange == 0 || e.ViewportHeightChange != 0 || e.ExtentHeightChange != 0) return;
        if (view.GetValue(KeptProperty) is FrameworkElement { IsVisible: true } still && IsInView(still, view)) return;
        view.ScrollChanged -= RoomChanged;
        view.ClearValue(KeptProperty);
    }

    private static bool IsInView(FrameworkElement part, ScrollViewer view)
    {
        double top = part.TranslatePoint(default, view).Y;
        return top >= 0 && top + Math.Min(part.ActualHeight, view.ViewportHeight) <= view.ViewportHeight + 1;
    }

    /// <summary>How far the ring of the keyboard reaches around a control.</summary>
    private const double Ring = 4;

    /// <summary>
    /// The element shows now, in everything that scrolls around it. An input shows only with its label, its ring and the line below, which says what to enter.
    /// Of a tall one, such as a list, the first lines are enough.
    /// </summary>
    public static bool IsSeen(FrameworkElement part)
    {
        const double lines = 44;
        var whole = Labelled(part);
        return Around(whole).All(place =>
        {
            double top = whole.TranslatePoint(default, place.Seen).Y;
            double end = part.ActualHeight > 2 * lines ? part.TranslatePoint(new Point(0, lines), place.Seen).Y : whole.TranslatePoint(new Point(0, whole.ActualHeight), place.Seen).Y + Ring;
            // Nothing comes after the end of what scrolls, so there the ring needs no room.
            return top > -.5 && Math.Min(end, place.View.ExtentHeight - place.View.VerticalOffset) < place.Seen.ActualHeight + .5;
        });
    }

    /// <summary>The field with its label and the line below it, or the control itself when the application has given it none.</summary>
    public static FrameworkElement Labelled(FrameworkElement control)
    {
        for (DependencyObject? part = control; part is not null; part = VisualTreeHelper.GetParent(part))
            if (part is Field or PathField) return (FrameworkElement)part;
        return control;
    }

    /// <summary>
    /// When the keyboard comes to an input, its field shows whole: the label, the ring and the line below. WPF alone would show only the input, half of it under the buttons.
    /// A field that is higher than its place goes the way of WPF. So does a press of the mouse, because nothing may move away under it.
    /// </summary>
    public static void ShowsWhole(FrameworkElement field) => field.RequestBringIntoView += (_, e) =>
    {
        if (e.TargetObject == field || Mouse.LeftButton == MouseButtonState.Pressed || !Around(field).All(place => field.ActualHeight + 2 * Ring <= place.Seen.ActualHeight)) return;
        e.Handled = true;
        field.BringIntoView(new Rect(-Ring, -Ring, field.ActualWidth + 2 * Ring, field.ActualHeight + 2 * Ring));
    };

    /// <summary>What scrolls around an element, from the inside. A list moves by its rows and decides about them itself.</summary>
    private static IEnumerable<(ScrollViewer View, ScrollContentPresenter Seen)> Around(DependencyObject part)
    {
        for (var parent = VisualTreeHelper.GetParent(part); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is ScrollContentPresenter { ScrollOwner: { CanContentScroll: false } view } seen) yield return (view, seen);
    }

    /// <summary>The parts of an element that scroll its content, from the outside. Lists and texts inside keep their own place.</summary>
    public static IEnumerable<ScrollViewer> Scrolling(DependencyObject part)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
        {
            var child = VisualTreeHelper.GetChild(part, i);
            if (child is ScrollViewer view) yield return view;
            if (child is ItemsControl or TextBoxBase) continue;
            foreach (var inside in Scrolling(child)) yield return inside;
        }
    }

    /// <summary>
    /// Page up and Page down move what does not fit, also when the keyboard is outside of it. Where there are only words, nothing in them could have it.
    /// </summary>
    /// <param name="parts">The first one that shows and does not fit moves.</param>
    public static bool Turn(KeyEventArgs e, params ReadOnlySpan<UIElement?> parts)
    {
        if (e.Handled || e.Key is not (Key.PageUp or Key.PageDown) || Keyboard.Modifiers != ModifierKeys.None) return false;
        foreach (var part in parts)
        {
            if (part is not { IsVisible: true }) continue;
            IEnumerable<ScrollViewer> places = part is ScrollViewer itself ? [itself] : Scrolling(part);
            if (places.FirstOrDefault(place => place is { IsVisible: true, ScrollableHeight: > 0 }) is not { } moving) continue;
            if (e.Key == Key.PageUp) moving.PageUp();
            else moving.PageDown();
            return e.Handled = true;
        }
        return false;
    }

    /// <summary>True when a field has the keyboard, false when the first one may not have it, and null when there is none.</summary>
    /// <param name="buttons">A button counts too.</param>
    private static bool? Look(DependencyObject parent, Func<FrameworkElement, bool>? fits, bool buttons = false)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var part = VisualTreeHelper.GetChild(parent, i);
            if (part is UIElement { IsVisible: false } or TabItem { IsSelected: false } or ListHeader) continue;
            if (part is ListBox rows)
            {
                // To WPF only the rows are stops for Tab, not the list. The chosen row comes first, not the one at the top.
                if (rows.HasItems && fits?.Invoke(rows) == false) return false;
                if (rows is ListBody list ? list.FocusCurrent() : FocusFirst(rows)) return true;
                continue;
            }
            if (part is Control { Focusable: true, IsTabStop: true, IsEnabled: true } field and not ScrollViewer && (buttons || IsField(field)))
            {
                field = Chosen(field);
                if (fits?.Invoke(field) == false) return false;
                if (field.Focus()) return true;
            }
            if (Look(part, fits, buttons) is { } found) return found;
        }
        return null;
    }

    /// <summary>In a group of choices the chosen one comes first, as in a list. From another one the next arrow key would choose something that the person did not look at.</summary>
    private static Control Chosen(Control field)
    {
        if (field is not RadioButton { IsChecked: not true } first) return field;
        DependencyObject? group = first;
        while (group is not null and not ChoiceGroup) group = VisualTreeHelper.GetParent(group);
        return group is null ? field : Within(group).FirstOrDefault(one => one is { IsChecked: true, IsVisible: true, IsEnabled: true, Focusable: true } && one.GroupName == first.GroupName) ?? field;

        static IEnumerable<RadioButton> Within(DependencyObject place)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(place); i++)
            {
                var part = VisualTreeHelper.GetChild(place, i);
                if (part is RadioButton one) yield return one;
                else foreach (var inside in Within(part)) yield return inside;
            }
        }
    }

    /// <summary>The control inside goes away with the keyboard on it. In a list the row takes it, elsewhere the element itself.</summary>
    public static void HandOn(FrameworkElement element)
    {
        for (DependencyObject? parent = element; parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is ListBoxItem row && row.Focus()) return;
        Rest(element);
    }

    /// <summary>
    /// Change whether a control can be used or shows. When the keyboard was on it and it can't stay, what stands around it takes the keyboard, so the next Tab goes on from there.
    /// Without this WPF gives it to the whole window, and the person begins again at the top.
    /// </summary>
    public static void Offer(FrameworkElement control, bool on, bool shows)
    {
        bool held = control.IsKeyboardFocusWithin;
        control.IsEnabled = on;
        control.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        if (held && !(on && shows) && VisualTreeHelper.GetParent(control) is FrameworkElement around) HandOn(around);
    }

    /// <summary>Change a part of the region. When the keyboard was on it and is no longer in the region, the region keeps it.</summary>
    public static void Swap(FrameworkElement region, UIElement part, Action change)
    {
        bool held = part.IsKeyboardFocusWithin;
        change();
        if (held && !Holds(region)) Rest(region);
    }

    /// <summary>Move keyboard focus from inside the element to the next control after it.</summary>
    public static void FocusPast(UIElement element)
    {
        element.MoveFocus(new TraversalRequest(FocusNavigationDirection.Last));
        (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }

    /// <summary>
    /// Keep keyboard focus here after the focused control inside went away. The next Tab continues from this place.
    /// The region takes focus only this once, so it does not become a tab stop.
    /// </summary>
    public static void Rest(FrameworkElement region)
    {
        void Left(object sender, KeyboardFocusChangedEventArgs e)
        {
            // Without a new target the whole window lost focus and will give it back.
            if (e.OriginalSource != region || e.NewFocus is null) return;
            region.LostKeyboardFocus -= Left;
            region.Focusable = false;
        }
        region.SetResourceReference(FrameworkElement.FocusVisualStyleProperty, "JsyKeyboardFocus");
        region.Focusable = true;
        region.LostKeyboardFocus += Left;
        region.Focus();
    }
}
