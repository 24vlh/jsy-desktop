using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// Tick boxes, switches and radio buttons with a second line that explains them. A screen reader reads that line too.
/// Never hear Click of one: a screen reader changes it without a click. A tick box or switch takes what happens then with it.
/// </summary>
public static class Choice
{
    /// <summary>A tick box that somebody reads later, for example when a form is sent.</summary>
    public static CheckBox Tick(string text, string detail = "") => Make(new CheckBox(), text, detail);

    /// <summary>The same with something that follows from it at once, for example whether a button can be pressed.</summary>
    /// <param name="changed">The person changed it, with the pointer, the keyboard or a screen reader. Setting IsChecked in code does not call it.</param>
    public static CheckBox Tick(string text, string detail, Action<bool> changed) => Make(new HeardTick(changed), text, detail);

    /// <summary>
    /// A tick box for something that is kept elsewhere and changes at once, for example a setting of Windows. It shows what <paramref name="get"/> says, whatever was pressed.
    /// </summary>
    /// <param name="get">What counts now. It is asked again after every change, whenever the box comes into view and when the person comes back from another program. After any other change from elsewhere call <see cref="Refresh"/>.</param>
    public static CheckBox Tick(string text, string detail, Func<bool> get, Action<bool> set) => Tick(text, detail, get, KeptValue.AtOnce(set));

    /// <summary>
    /// The same for a change that takes a moment or can be refused. The box shows the wish until the task ends, says so when it takes longer and takes no other wish meanwhile.
    /// The message of an exception then stands below it and the box goes back. After an <see cref="OperationCanceledException"/> it goes back without a word, because the person decided that.
    /// </summary>
    public static CheckBox Tick(string text, string detail, Func<bool> get, Func<bool, Task> set) => Make(new KeptTick(get, set), text, detail);

    /// <summary>A switch, for something that is on or off. It is a tick box with another look.</summary>
    public static CheckBox Switch(string text, string detail = "") => AsSwitch(Tick(text, detail));

    /// <summary>The same with something that follows from it at once. See <see cref="Tick(string, string, Action{bool})"/>.</summary>
    public static CheckBox Switch(string text, string detail, Action<bool> changed) => AsSwitch(Tick(text, detail, changed));

    /// <summary>A switch for something that is kept elsewhere. See <see cref="Tick(string, string, Func{bool}, Action{bool})"/>. A page of settings has <see cref="SettingLine.Switch(string, string, string, Func{bool}, Action{bool}, bool)"/>.</summary>
    public static CheckBox Switch(string text, string detail, Func<bool> get, Action<bool> set) => AsSwitch(Tick(text, detail, get, set));

    /// <summary>The same for a change that takes a moment or can be refused. See <see cref="Tick(string, string, Func{bool}, Func{bool, Task})"/>.</summary>
    public static CheckBox Switch(string text, string detail, Func<bool> get, Func<bool, Task> set) => AsSwitch(Tick(text, detail, get, set));

    /// <summary>Ask again for the value of a choice that is kept elsewhere, because it changed there.</summary>
    public static void Refresh(CheckBox choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        (choice as KeptTick ?? throw new ArgumentException("Only a choice that was made with its value can ask for it.", nameof(choice))).Refresh();
    }

    private static CheckBox AsSwitch(CheckBox box)
    {
        box.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        return box;
    }

    /// <summary>A radio button.</summary>
    /// <param name="group">Only one of the buttons with the same group in a window can be chosen.</param>
    public static RadioButton Pick(string group, string text, string detail = "") => Make(new RadioButton { GroupName = group }, text, detail);

    /// <summary>
    /// A radio button as a card with a symbol, for a choice between a few ways that differ much. Put them into <see cref="Cards"/>.
    /// </summary>
    public static RadioButton Card(string group, string glyph, string text, string detail = "")
    {
        var symbol = new Symbol(glyph, 24);
        return Card(group, symbol, 36, text, detail, (symbol, Control.ForegroundProperty, "accent", "disabled"));
    }

    /// <summary>
    /// The same with a small picture of your own, for example a <see cref="LightSign"/>. When it moves, let it stand still while <see cref="Motion.IsOn"/> is false,
    /// and make sure that it can be told apart from the others then.
    /// </summary>
    public static RadioButton Card(string group, FrameworkElement picture, string text, string detail = "")
    {
        ArgumentNullException.ThrowIfNull(picture);
        picture.VerticalAlignment = VerticalAlignment.Top;
        return Card(group, picture, (double.IsNaN(picture.Width) ? 48 : picture.Width) + 12, text, detail);
    }

    private static RadioButton Card(string group, UIElement lead, double column, string text, string detail, params (FrameworkElement, DependencyProperty, string, string)[] paint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var card = new RadioButton { GroupName = group };
        card.SetResourceReference(FrameworkElement.StyleProperty, "JsyCard");
        var words = new LineWords(text);
        words.First.FontWeight = FontWeights.SemiBold;
        card.Content = new Leading(lead, new Ends(words, new Slot()), column) { Words = words };
        AutomationProperties.SetName(card, text);
        Theme.Paint(card, [.. paint, (words.First, TextBlock.ForegroundProperty, "text", "disabled")]);
        words.Paint(card);
        Explain(card, detail);
        return card;
    }

    /// <summary>Cards beside each other, all equally wide and high. Without the room for that they stand below each other.</summary>
    /// <param name="label">The question that they answer. Empty shows none, for example below a heading that asks it.</param>
    public static FrameworkElement Cards(string label, params RadioButton[] cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        return new ChoiceGroup(label, new CardRow(cards));
    }

    /// <summary>Change the second line of a choice made here. Empty shows none.</summary>
    public static void Explain(ToggleButton choice, string detail)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var words = choice.Content as LineWords ?? (choice.Content as Leading)?.Words ?? throw new ArgumentException("Make the choice with a method of Choice.", nameof(choice));
        words.Detail = detail;
        AutomationProperties.SetHelpText(choice, words.Detail);
    }

    /// <summary>A choice with its own field below it, which is there only while it is chosen.</summary>
    public static FrameworkElement With(ToggleButton choice, FrameworkElement field) => new ChoiceField(choice, choice, field);

    /// <summary>Choices below each other under one label.</summary>
    public static FrameworkElement Group(string label, params UIElement[] choices)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(choices);
        return new ChoiceGroup(label, new Stack(choices));
    }

    private static T Make<T>(T choice, string text, string detail) where T : ToggleButton
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var words = new LineWords(text);
        choice.Content = words;
        // The box stands beside the first line.
        choice.VerticalContentAlignment = VerticalAlignment.Top;
        AutomationProperties.SetName(choice, text);
        Theme.Paint(choice, (words.First, TextBlock.ForegroundProperty, "text", "disabled"));
        words.Paint(choice);
        Explain(choice, detail);
        return choice;
    }
}

/// <summary>
/// A tick box that shows what its owner decided. A press, the Space key and a screen reader all ask the owner, and the box never changes by itself.
/// </summary>
internal sealed class OwnedTick : CheckBox
{
    private readonly Action press;

    public OwnedTick(Action press)
    {
        this.press = press;
        SetResourceReference(StyleProperty, typeof(CheckBox));
    }

    protected override void OnToggle() => press();
}

/// <summary>A tick box that tells what the person made of it. The press, the Space key and a screen reader all come this way, and code that sets the tick does not.</summary>
internal sealed class HeardTick : CheckBox
{
    private readonly Action<bool> changed;

    public HeardTick(Action<bool> changed)
    {
        this.changed = changed ?? throw new ArgumentNullException(nameof(changed));
        SetResourceReference(StyleProperty, typeof(CheckBox));
    }

    protected override void OnToggle()
    {
        base.OnToggle();
        changed(IsChecked == true);
    }
}

/// <summary>A tick box whose value is kept elsewhere.</summary>
internal sealed class KeptTick : CheckBox
{
    /// <summary>Below this a wait is not worth a word, and the lines below would only jump.</summary>
    private static readonly TimeSpan Moment = TimeSpan.FromSeconds(.4);
    private readonly KeptValue<bool> value;
    private readonly DispatcherTimer wait = Clocks.New(Moment);

    public KeptTick(Func<bool> get, Func<bool, Task> set)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        SetResourceReference(StyleProperty, typeof(CheckBox));
        value = new KeptValue<bool>(get, set, on => IsChecked = on);
        value.Show();
        value.Chosen += () => Answer("");
        value.BusyChanged += Work;
        value.Settled += () => Answer(value.Problem);
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            Answer(Lang.Say("button.busy"), busy: true);
        };
        value.Follow(this);
    }

    public void Refresh() => value.Show();

    // The opposite of what the person sees, which can be older than what counts.
    protected override void OnToggle() => value.Choose(IsChecked != true);

    /// <summary>The keyboard stays where it is, so the box isn't switched off.</summary>
    private void Work()
    {
        if (value.IsBusy)
        {
            wait.Start();
            AutomationProperties.SetItemStatus(this, Lang.Say("button.busy"));
            return;
        }
        wait.Stop();
        ClearValue(AutomationProperties.ItemStatusProperty);
    }

    private void Answer(string words, bool busy = false) => (Content as LineWords)?.Answer(words, busy);
}

/// <summary>A choice and its field. The field stands below the words of the choice.</summary>
internal sealed class ChoiceField : StackPanel
{
    /// <param name="row">The choice, or a row that contains it.</param>
    public ChoiceField(ToggleButton choice, UIElement row, FrameworkElement field)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(field);
        // Several choices can have the same fields, such as a folder for each disk. For a screen reader they stand in a group with the name of their choice.
        var place = new Slot(32, 6, 0, 0) { Child = new Fields(field, AutomationProperties.GetName(choice)) };
        Children.Add(new Slot { Child = row });
        Children.Add(place);
        void Show()
        {
            bool chosen = choice.IsChecked == true;
            if (!chosen && place.IsKeyboardFocusWithin) choice.Focus();
            place.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
        }
        choice.Checked += (_, _) => Show();
        choice.Unchecked += (_, _) => Show();
        choice.Indeterminate += (_, _) => Show();
        Show();
    }

    private sealed class Fields : Decorator
    {
        public Fields(UIElement field, string name)
        {
            Child = field;
            AutomationProperties.SetName(this, name);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
    }
}

internal sealed class ChoiceGroup : Decorator
{
    public ChoiceGroup(string label, UIElement choices)
    {
        var words = Words.Body(label);
        words.FontWeight = FontWeights.SemiBold;
        Child = string.IsNullOrEmpty(label) ? choices : new StackPanel { Children = { words, new Slot(0, 4, 0, 0) { Child = choices } } };
        AutomationProperties.SetName(this, label);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>Cards of one width beside each other, or below each other when one of them would be too narrow to read.</summary>
internal sealed class CardRow : Panel
{
    private const double Least = 210, Room = 12;
    private double[] heights = [];
    private int columns = 1;

    /// <summary>The room between two lines. Cards that stand alone in their line need less of it.</summary>
    private double Between => columns == 1 ? 8 : Room;

    public CardRow(IEnumerable<UIElement> cards)
    {
        foreach (var card in cards) Children.Add(card);
    }

    /// <summary>As many as fit, and every line is full. So four cards are four, two or one beside each other, and never three and one.</summary>
    private int Columns(double width) => Enumerable.Range(1, Math.Max(1, Children.Count)).Last(columns => columns == 1 || Children.Count % columns == 0 && (width + Room) / columns - Room >= Least);

    protected override Size MeasureOverride(Size available)
    {
        if (Children.Count == 0) return default;
        double width = double.IsInfinity(available.Width) ? Children.Count * (Least + Room) - Room : available.Width;
        columns = Columns(width);
        double each = (width + Room) / columns - Room;
        heights = [.. Children.Cast<UIElement>().Select(card => Bare.Measure(card, new Size(each, double.PositiveInfinity)).Height).Chunk(columns).Select(line => line.Max())];
        return new Size(width, heights.Sum() + (heights.Length - 1) * Between);
    }

    protected override Size ArrangeOverride(Size size)
    {
        // Windows rounds the width between measuring and placing. The lines stay as they were measured.
        double each = (size.Width + Room) / columns - Room, top = 0;
        for (int i = 0; i < Children.Count; i++)
        {
            if (i > 0 && i % columns == 0) top += heights[i / columns - 1] + Between;
            Bare.Arrange(Children[i], new Rect(i % columns * (each + Room), top, each, heights.Length == 1 ? size.Height : heights[i / columns]));
        }
        return size;
    }
}
