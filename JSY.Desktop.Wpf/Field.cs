using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// A label above an input, and one line below it. The line helps, or says that the answer is good, or what is wrong and how to correct it.
/// Checks come from the <see cref="Form"/> around it: a field is checked when the person leaves it after a change, never while they only pass it.
/// </summary>
public class Field : StackPanel
{
    private readonly FieldNote note;
    private readonly LabelText words;
    private readonly List<(Func<string?> Check, Func<string>? Good)> checks = [];
    private Func<CancellationToken, Task<string?>>? slow;
    private Func<string>? slowGood;
    private Func<CancellationToken, Task<string?>>? tell;
    private CancellationTokenSource? running;
    private Task<bool>? asked;
    private int askedAt;
    private object? errorFor;
    private bool edited, ours;

    /// <param name="label">The visible name. An underscore marks the letter that reaches the input with Alt.</param>
    /// <param name="input">Your TextBox, PasswordBox, ComboBox or other control.</param>
    public Field(string label, FrameworkElement input, string help = "") : this(label, input, help, input) { }

    /// <param name="place">What stands below the label, with the input in it.</param>
    private protected Field(string label, FrameworkElement input, string help, FrameworkElement place)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        Input = input ?? throw new ArgumentNullException(nameof(input));
        Label = Plain(label);
        words = new LabelText(label);
        if (AutomationProperties.GetName(input).Length == 0) AutomationProperties.SetName(input, Label);
        note = new FieldNote(input) { Help = help };
        Margin = new Thickness(0, 0, 0, 14);
        if (place != input) input.Margin = default;
        place.Margin = new Thickness(0, 4, 0, 0);
        Children.Add(new Label { Content = words, Target = input, Padding = new Thickness(0) });
        Children.Add(place);
        Children.Add(note);
        Inputs.Watch(this, Edited);
        Accessibility.ShowsWhole(this);
    }

    public FrameworkElement Input { get; }

    /// <summary>The name without the underscore.</summary>
    internal string Label { get; private set; }

    /// <summary>Another name for the same input.</summary>
    internal void Rename(string label)
    {
        string before = Label;
        (words.Label, Label) = (label, Plain(label));
        if (AutomationProperties.GetName(Input) == before) AutomationProperties.SetName(Input, Label);
    }

    internal static string Plain(string label) => label.Replace("__", "\n").Replace("_", "").Replace('\n', '_');

    /// <summary>What to enter, or what happens with it. Empty shows no line.</summary>
    public string Help { get => note.Help; set => note.Help = value; }

    /// <summary>
    /// What is wrong and how to correct it. Empty when all is well. It takes the place of every other line and marks the input.
    /// In a <see cref="Form"/> it goes away when the person changes the value.
    /// </summary>
    public string Error { get => note.Error; set => Fail(value, true, false); }

    /// <summary>
    /// What is right with the value, for example "Both fingerprints are the same". It takes the place of the help and goes away when the value changes.
    /// An error wins over it.
    /// </summary>
    public string Good { get => note.Good; set => note.Good = value; }

    /// <summary>Something about the present value, in place of the help. The field itself says it while the person types.</summary>
    private protected string Hint { set => note.Hint = value; }
    private protected string Warning { set => note.Warning = value; }

    /// <summary>The field sets <see cref="Good"/> new after every change, so the line does not go away and come back.</summary>
    private protected bool KeepsGood { set => note.KeepsGood = value; }

    /// <summary>The error is about the input itself and marks it. A list can have an error in one of its rows.</summary>
    private protected bool MarksInput { set => note.MarksInput = value; }

    /// <summary>What the field itself finds wrong with its value.</summary>
    /// <param name="typing">The person is about to correct it. What can still become right is not wrong yet.</param>
    private protected virtual string? Own(bool typing) => null;

    /// <summary>The value takes its final form before it is checked, for example "007" becomes "7".</summary>
    private protected virtual void Settle() { }

    /// <summary>The value changed.</summary>
    private protected virtual void Typed() { }

    /// <summary>The person has left the field and it was checked.</summary>
    private protected virtual void Left() { }

    private protected virtual bool ChecksItself => false;
    private protected virtual object? Present => Inputs.Value(Input);

    /// <summary>Somebody checks this field, so an error is taken back when it is corrected. Otherwise that is up to the application.</summary>
    private bool IsChecked => ChecksItself || checks.Count > 0 || slow is not null || Form.Around(this) is not null;

    internal void Add(Func<string?> check, Func<string>? good) => checks.Add((check, good));
    internal void Add(Func<CancellationToken, Task<string?>> check, Func<string>? good) => (slow, slowGood) = (check, good);

    /// <summary>What <see cref="Form.TellLater"/> says about the value.</summary>
    internal void Tells(Func<CancellationToken, Task<string?>> look) => tell = look;

    private void Fail(string? words, bool aloud, bool ours)
    {
        (errorFor, this.ours) = (Present, ours);
        note.Fail(words ?? "", aloud);
    }

    /// <summary>Change the words of an error that shows, for example the seconds in it. Nobody reads them out.</summary>
    private protected void Say(string words) => Fail(words, false, false);

    private string Wrong(bool typing)
    {
        if (Own(typing) is { Length: > 0 } own) return own;
        foreach (var (check, _) in checks)
            if (check() is { Length: > 0 } wrong) return wrong;
        return "";
    }

    private void Edited()
    {
        if (IsKeyboardFocusWithin) edited = true;
        Stop();
        if (tell is not null) note.Found = "";
        // An application that sets an error while the value changes means this value.
        if (Error.Length > 0 && IsChecked && !Inputs.IsSame(errorFor, Present)) Fail(Wrong(true), false, true);
        Typed();
    }

    /// <summary>The program took the value or removed it. The person has entered nothing since, so there is nothing to check when they leave the field.</summary>
    private protected void Untouched() => edited = false;

    /// <summary>Another field changed. An error that was about both can be gone.</summary>
    internal void Again()
    {
        if (ours && Error.Length > 0) Fail(Wrong(true), false, true);
    }

    /// <summary>Check what can be checked at once. True when nothing is wrong.</summary>
    /// <param name="leaving">The person only leaves the field. What the application said about this very value stays.</param>
    internal bool Test(bool leaving)
    {
        Settle();
        edited = false;
        string wrong = Wrong(false);
        if (leaving && wrong.Length == 0 && Error.Length > 0 && !ours) return false;
        Fail(wrong, leaving, true);
        if (wrong.Length == 0)
            foreach (var (_, good) in checks)
                if (good?.Invoke() is { Length: > 0 } words) Good = words;
        return wrong.Length == 0;
    }

    /// <summary>Ask the slow check. The same question is not asked twice when it is still running or was answered well.</summary>
    /// <param name="round">It changes with every change in the form.</param>
    internal Task<bool> Ask(int round, bool aloud)
    {
        if (slow is null) return Task.FromResult(true);
        if (asked is not null && askedAt == round && (!asked.IsCompleted || asked is { IsCompletedSuccessfully: true, Result: true })) return asked;
        Stop();
        askedAt = round;
        return asked = Ask(slow, running = new CancellationTokenSource(), aloud);
    }

    private async Task<bool> Ask(Func<CancellationToken, Task<string?>> check, CancellationTokenSource mine, bool aloud)
    {
        if (await Answer(check, mine, Lang.Say("form.tooLong")) is not { } wrong) return false;
        Fail(wrong, aloud, false);
        if (wrong.Length == 0 && slowGood?.Invoke() is { Length: > 0 } words) Good = words;
        return wrong.Length == 0;
    }

    /// <summary>Say what there is to know about the value, once every check was good. Nothing waits for it.</summary>
    private async Task Tell(int round)
    {
        if (!await Ask(round, true) || tell is null) return;
        // An earlier look at the same value. The good answer of the check stays, so the main button does not ask again.
        running?.Cancel();
        // It holds nothing back, so nobody has to try again.
        if (await Answer(tell, running = new CancellationTokenSource(), Lang.Say("form.notChecked", "").TrimEnd()) is not { } words) return;
        Good = "";
        note.Found = words;
    }

    /// <summary>The words that some slow work found, with a ring until then. Null when the value changed meanwhile, because it is the answer to an old question.</summary>
    /// <param name="late">What to say when the work gave up by itself.</param>
    private async Task<string?> Answer(Func<CancellationToken, Task<string?>> ask, CancellationTokenSource mine, string late)
    {
        string words;
        try
        {
            var work = ask(mine.Token);
            // An answer that comes at once needs no ring.
            if (await Task.WhenAny(work, Task.Delay(200)) != work && running == mine) note.Busy = Lang.Say("form.checking");
            words = await work ?? "";
        }
        catch (Exception) when (running != mine) { return null; }
        catch (OperationCanceledException) { words = late; }
        catch (Exception problem)
        {
            Mistake.Look(problem);
            words = Lang.Say("form.notChecked", problem.Message);
        }
        if (running != mine) return null;
        running = null;
        note.Busy = "";
        return words;
    }

    /// <summary>Give up the slow work. Its answer no longer counts.</summary>
    internal void Stop()
    {
        asked = null;
        if (running is not { } old) return;
        running = null;
        note.Busy = "";
        old.Cancel();
    }

    /// <summary>Without any answer, as at the start.</summary>
    internal void Clean()
    {
        Stop();
        Fail("", false, false);
        Good = "";
        if (tell is not null) note.Found = "";
        edited = false;
        Typed();
    }

    protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusWithinChanged(e);
        // The whole window can lose the keyboard and give it back, and the menu of a text field takes it for a moment.
        if ((bool)e.NewValue || !IsChecked || Keyboard.FocusedElement is null or System.Windows.Controls.ContextMenu or MenuItem) return;
        if (Mouse.LeftButton != MouseButtonState.Pressed || Window.GetWindow(this) is not { } window)
        {
            Dispatcher.BeginInvoke(Leave, DispatcherPriority.Input);
            return;
        }
        // A new line below the field would move the button away from under the pointer.
        void Released(object sender, MouseButtonEventArgs released)
        {
            window.PreviewMouseLeftButtonUp -= Released;
            Dispatcher.BeginInvoke(Leave, Clocks.Late);
        }
        window.PreviewMouseLeftButtonUp += Released;
    }

    private void Leave()
    {
        // What the application said about the present value stays until the person changes it.
        if (IsKeyboardFocusWithin || !IsVisible || !edited && (Error.Length == 0 || !ours)) return;
        if (Test(true)) _ = Tell(Form.Around(this)?.Round ?? 0);
        Left();
    }

    /// <summary>Take the keyboard to what is wrong and bring the whole field into view.</summary>
    internal virtual void Go()
    {
        UpdateLayout();
        if (IsKeyboardFocusWithin) note.SayAgain();
        else if (!Accessibility.FocusField(this)) Input.Focus();
        Accessibility.Show(this);
    }
}

/// <summary>The line below an input: what is wrong, a check that runs, what is right, a warning, or help.</summary>
internal sealed class FieldNote : DockPanel
{
    private readonly FrameworkElement? input;
    private readonly Symbol sign = new("error", 18);
    private readonly Slot mark = new(0, 1, 6, 0) { VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock text = Words.Small("");
    private readonly string own;
    private string help = "", error = "", good = "", hint = "", warning = "", busy = "";
    private object? goodFor;
    private bool marksInput = true;

    /// <param name="input">Null for a line that belongs to no single input.</param>
    public FieldNote(FrameworkElement? input)
    {
        this.input = input;
        own = input is null ? "" : AutomationProperties.GetHelpText(input);
        Margin = new Thickness(0, 6, 0, 0);
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        Children.Add(mark);
        Children.Add(text);
        if (input is not null) Inputs.Watch(input, () => { if (!KeepsGood && good.Length > 0 && !Inputs.IsSame(goodFor, Inputs.Value(input))) Good = ""; });
        Draw();
    }

    public string Help { get => help; set => Set(ref help, value, false); }

    /// <summary>What is wrong. It takes the place of everything else.</summary>
    public string Error { get => error; set => Fail(value, true); }

    /// <summary>What is right with the value. It goes away when the value changes.</summary>
    public string Good
    {
        get => good;
        set
        {
            if (input is not null) goodFor = Inputs.Value(input);
            Set(ref good, value, error.Length == 0);
        }
    }

    public string Hint { set => Set(ref hint, value, false); }
    public string Warning { set => Set(ref warning, value, error.Length == 0); }

    /// <summary>What a slow look found out about the value. It informs, so it has no sign.</summary>
    public string Found { set => Set(ref hint, value, error.Length == 0); }

    /// <summary>A check runs. A ring turns beside these words.</summary>
    public string Busy { set => Set(ref busy, value, false); }

    public bool KeepsGood { get; set; }

    public bool MarksInput
    {
        set
        {
            marksInput = value;
            Draw();
        }
    }

    public void Fail(string? words, bool aloud) => Set(ref error, words, aloud);

    /// <summary>The person is in the field already, so a screen reader has no other reason to read the line.</summary>
    public void SayAgain() => Accessibility.Announce(text);

    private void Set(ref string line, string? words, bool aloud)
    {
        if (line == (words ?? "")) return;
        bool warned = error.Length > 0 || warning.Length > 0;
        line = words ?? "";
        Draw();
        // The reason comes into view once, when it first stands there, and not again with each letter.
        if (!warned && (error.Length > 0 || warning.Length > 0) && input is { IsKeyboardFocusWithin: true })
            Dispatcher.BeginInvoke(() => { if (IsVisible) Accessibility.ShowEnd(VisualTreeHelper.GetParent(this) as FrameworkElement ?? this); }, DispatcherPriority.Loaded);
        if (aloud && line.Length > 0) Accessibility.Announce(text);
    }

    private void Draw()
    {
        var (words, glyph, colour) = error.Length > 0 ? (error, "error", "negative") : busy.Length > 0 ? (busy, "", "text-muted") : good.Length > 0 ? (good, "check", "positive")
            : warning.Length > 0 ? (warning, "warning", "warning") : (hint.Length > 0 ? hint : help, "", "text-muted");
        text.Text = words;
        // Only what needs attention has coloured words.
        text.SetResourceReference(TextBlock.ForegroundProperty, colour == "positive" ? "text" : colour);
        if (error.Length == 0 && busy.Length > 0)
        {
            if (mark.Child is not Spinner)
            {
                var ring = new Spinner { Width = 18, Height = 18 };
                ring.SetResourceReference(Control.ForegroundProperty, "accent");
                mark.Child = ring;
            }
        }
        else if (glyph.Length > 0)
        {
            sign.Glyph = glyph;
            sign.SetResourceReference(Control.ForegroundProperty, colour);
            mark.Child = sign;
        }
        else mark.Child = null;
        mark.Visibility = mark.Child is null ? Visibility.Collapsed : Visibility.Visible;
        Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (input is null) return;
        Theme.SetIsInvalid(input, error.Length > 0 && marksInput);
        AutomationProperties.SetHelpText(input, words.Length > 0 ? words : own);
    }
}

/// <summary>What the person can enter or choose, whatever control it is.</summary>
internal static class Inputs
{
    /// <summary>A part that is made of several controls changed its value.</summary>
    public static readonly RoutedEvent EditedEvent = EventManager.RegisterRoutedEvent("Edited", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Inputs));

    /// <summary>Enter was pressed at the end of a line, where it means "go on". A field with several lines, an open list and a button take it themselves before.</summary>
    public static bool IsEnter(KeyEventArgs e) =>
        e is { Handled: false, Key: Key.Enter, IsRepeat: false, OriginalSource: TextBox { IsReadOnly: false } or PasswordBox } && Keyboard.Modifiers == ModifierKeys.None;

    /// <summary>Hear about every change in this element or below it.</summary>
    public static void Watch(UIElement part, Action changed)
    {
        void Tell(object sender, RoutedEventArgs e)
        {
            if (Counts(e.OriginalSource)) changed();
        }
        part.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(Tell), true);
        part.AddHandler(PasswordBox.PasswordChangedEvent, new RoutedEventHandler(Tell), true);
        part.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(Tell), true);
        part.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(Tell), true);
        part.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(Tell), true);
        part.AddHandler(ToggleButton.IndeterminateEvent, new RoutedEventHandler(Tell), true);
        part.AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>(Tell), true);
        part.AddHandler(EditedEvent, new RoutedEventHandler(Tell), true);
    }

    /// <summary>Scroll bars, the arrow of a list and texts that only show something send the same events.</summary>
    private static bool Counts(object source) => source switch
    {
        ToggleButton toggle => toggle.TemplatedParent is null,
        RangeBase range => range is Slider,
        TextBoxBase { IsReadOnly: true } text => Around<Field>(text) is not null,
        _ => true
    };

    /// <summary>The value to compare with a later one. A secret gives only whether there is one, and never the same twice.</summary>
    public static object? Value(DependencyObject input) => input switch
    {
        ListEditor list => list.State,
        GroupRow => Around<PaperCodeField>(input) is { IsEmpty: false } ? new object() : null,
        TextBox text => text.Text,
        PasswordBox secret => SecretField.LengthOf(secret) > 0 ? new object() : null,
        ComboBox choice => (choice.SelectedItem, choice.IsEditable ? choice.Text : ""),
        ListBox list => (list.SelectedItem, list.SelectedItems.Count),
        Selector choice => choice.SelectedItem,
        ToggleButton toggle => toggle.IsChecked,
        DatePicker date => date.SelectedDate,
        Slider slider => slider.Value,
        _ => null
    };

    /// <summary>Both are the same value. An input that nobody knows never has the same one.</summary>
    public static bool IsSame(object? one, object? other) => one is not null && Equals(one, other);

    /// <summary>It holds something that the person entered, although nobody knows how it was before.</summary>
    public static bool IsFilled(object? value) => value is not (null or "" or false or (null, "") or (null, 0) or EditedList { IsEmpty: true });

    public static void Put(DependencyObject input, object? value)
    {
        switch (input)
        {
            case ListEditor list: list.State = value as EditedList; break;
            case GroupRow: Around<PaperCodeField>(input)?.Clear(); break;
            case TextBox text: text.SetCurrentValue(TextBox.TextProperty, value as string ?? ""); break;
            case PasswordBox secret: secret.Clear(); break;
            case ComboBox choice:
                var (item, words) = value is ValueTuple<object?, string> pair ? pair : (null, "");
                choice.SetCurrentValue(Selector.SelectedItemProperty, item);
                if (choice.IsEditable) choice.SetCurrentValue(ComboBox.TextProperty, words);
                break;
            case ListBox list: list.SetCurrentValue(Selector.SelectedItemProperty, value is ValueTuple<object?, int> chosen ? chosen.Item1 : null); break;
            case ToggleButton toggle: toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, value); break;
            case DatePicker date: date.SetCurrentValue(DatePicker.SelectedDateProperty, value); break;
            case Slider slider when value is double place: slider.SetCurrentValue(RangeBase.ValueProperty, place); break;
        }
    }

    /// <summary>Every input below this element, from the top.</summary>
    public static IEnumerable<FrameworkElement> Of(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>())
            if (child is ListEditor or GroupRow or TextBox { IsReadOnly: false } or PasswordBox or Selector and not TabControl or DatePicker or Slider || child is ToggleButton || child is TextBox && Around<Field>(child) is not null) yield return child;
            else foreach (var deeper in Of(child)) yield return deeper;
    }

    /// <summary>Every <see cref="Field"/> and <see cref="PathField"/> below this element, from the top.</summary>
    /// <param name="shown">Only those that the person can see and use. A part that is folded away counts, because its values are used.</param>
    public static IEnumerable<FrameworkElement> Parts(DependencyObject parent, bool shown)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>())
        {
            if (shown && (child.Visibility != Visibility.Visible && parent is not Summary || !child.IsEnabled)) continue;
            if (child is Field or PathField) yield return child;
            else foreach (var deeper in Parts(child, shown)) yield return deeper;
        }
    }

    /// <summary>Everything in this element that holds a secret, also in the steps of a guide that do not show now.</summary>
    public static IEnumerable<IHoldsSecret> Secrets(DependencyObject part)
    {
        if (part is Field field)
        {
            if (field is IHoldsSecret secret) yield return secret;
            yield break;
        }
        var inside = LogicalTreeHelper.GetChildren(part).OfType<DependencyObject>();
        foreach (var child in part is Guide guide ? inside.Concat(guide.Away) : inside)
            foreach (var secret in Secrets(child)) yield return secret;
    }

    public static T? Around<T>(DependencyObject part) where T : DependencyObject
    {
        for (DependencyObject? parent = part; parent is not null; parent = LogicalTreeHelper.GetParent(parent) ?? (parent is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(parent) : null))
            if (parent is T found) return found;
        return null;
    }
}
