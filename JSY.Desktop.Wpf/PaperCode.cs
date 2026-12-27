using System.Printing;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Jsy.Desktop;

/// <summary>
/// A code that a person writes down or prints, such as the way back into a vault. It is covered until they ask for it. While it shows, screen pictures, screen sharing
/// and remote control see a black window. It covers itself again after <see cref="ShowFor"/> and at once when it is out of sight.
/// The other side is <see cref="PaperCodeField"/>, with the same numbers above the groups.
/// </summary>
public sealed class PaperCode : Border
{
    private static readonly TimeSpan CopyTime = TimeSpan.FromMinutes(1);
    private readonly PaperSheet sheet;
    private readonly Func<Secret> code;
    private readonly int size;
    private readonly GroupRow row = new();
    private readonly TextBlock note = Words.Small("");
    private readonly FieldNote result = new(null);
    private readonly Command show, print, copy;
    private System.Windows.Threading.DispatcherTimer? clock;

    /// <param name="code">Gives the code when the person wants to see, print or copy it. It is wiped right after. Spaces and hyphens in it only part the groups.</param>
    /// <param name="groups">How many groups it has, for the covered form.</param>
    /// <param name="size">How many signs a group has.</param>
    public PaperCode(PaperSheet sheet, Func<Secret> code, int groups = 8, int size = 4)
    {
        this.sheet = sheet ?? throw new ArgumentNullException(nameof(sheet));
        this.code = code ?? throw new ArgumentNullException(nameof(code));
        ArgumentOutOfRangeException.ThrowIfLessThan(groups, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        this.size = size;
        for (int i = 0; i < groups; i++) row.Children.Add(new Group(i + 1));
        show = new Command(Lang.Say("paper.show"), () => Reveal(!IsShown), "eye");
        print = new Command(Lang.Say("paper.print"), Print);
        copy = new Command(Lang.Say("copy.copy"), Copy, "copy");
        Padding = new Thickness(15, 13, 15, 15);
        Tile.Group(this);
        note.Text = Lang.Say("shield.before");
        Child = new Stack(row, note, new Cluster(show.Button(symbol: true), print.Button(), copy.Button(Look.Quiet)), result);
        AutomationProperties.SetName(this, sheet.Title);
        IsVisibleChanged += (_, _) => { if (!IsVisible) Reveal(false); };
        Cover();
    }

    /// <summary>How long the code stays in view. The usual time is 5 minutes, enough to write it down.</summary>
    public TimeSpan ShowFor { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Offer to copy it, for example into a password manager. The copy stays out of the clipboard history and is taken back after a minute.</summary>
    public bool CanCopy { get => !copy.IsHidden; set => copy.IsHidden = !value; }

    /// <summary>The person can read the code now.</summary>
    public bool IsShown { get; private set; }

    /// <summary>The person has seen the code, printed it or copied it, so a next step makes sense.</summary>
    public event Action? Used;

    /// <summary>Cover the code now.</summary>
    public void Hide() => Reveal(false);

    private void Reveal(bool on)
    {
        clock?.Stop();
        if (IsShown == on) return;
        if (on)
        {
            bool dark = ScreenShield.Raise(this);
            using (var secret = code()) Fill(secret);
            note.Text = Lang.Say(dark ? "shield.now" : "shield.not");
            if (clock is null)
            {
                clock = Clocks.New();
                clock.Tick += (_, _) => Reveal(false);
            }
            clock.Interval = ShowFor;
            clock.Start();
        }
        else
        {
            Cover();
            ScreenShield.Lower(this);
            note.Text = Lang.Say("shield.before");
        }
        IsShown = on;
        (show.Words, show.Glyph) = on ? (Lang.Say("paper.hide"), "eyeOff") : (Lang.Say("paper.show"), "eye");
        if (on) Used?.Invoke();
    }

    private void Fill(Secret secret)
    {
        string[] parts = Split(secret);
        while (row.Children.Count < parts.Length) row.Children.Add(new Group(row.Children.Count + 1));
        while (row.Children.Count > parts.Length) row.Children.RemoveAt(row.Children.Count - 1);
        for (int i = 0; i < parts.Length; i++) ((Group)row.Children[i]).Show(parts[i]);
    }

    private void Cover()
    {
        foreach (Group group in row.Children) group.Cover(size);
    }

    /// <summary>With marks between the groups they part there, otherwise after every few signs.</summary>
    private string[] Split(Secret secret)
    {
        string text = secret.ToText();
        string[] parts = text.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length > 1 ? parts : [.. text.Chunk(size).Select(part => new string(part))];
    }

    private void Copy()
    {
        using var secret = code();
        bool copied = SafeClipboard.Copy(secret.ToText(), CopyTime);
        result.Good = copied ? Lang.Say("paper.copied", Lang.Duration(CopyTime)) : "";
        result.Warning = copied ? "" : Lang.Say("copy.failed");
        if (copied) Used?.Invoke();
    }

    // ---- The paper

    private void Print()
    {
        (result.Good, result.Warning) = ("", "");
        try
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            dialog.PrintDocument(Paper(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight).DocumentPaginator, sheet.Title);
            // These "printers" make a file, a note or a fax.
            bool paper = dialog.PrintQueue.QueuePort?.Name is not { } port || !(port.StartsWith("PORTPROMPT", StringComparison.OrdinalIgnoreCase) || port.StartsWith("SHRFAX", StringComparison.OrdinalIgnoreCase) || port.Contains("OneNote", StringComparison.OrdinalIgnoreCase));
            if (paper) result.Good = Lang.Say("paper.printed", dialog.PrintQueue.Name);
            else result.Warning = Lang.Say("paper.file", dialog.PrintQueue.Name);
            Used?.Invoke();
        }
        catch (Exception problem) when (problem is PrintSystemException or PrintDialogException or System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException(Lang.Say("paper.notPrinted"), problem);
        }
    }

    /// <summary>The page that Print sends to the printer: black on white in every look. It holds the code.</summary>
    /// <param name="width">In units of 1/96 inch. A4 is 794 by 1123.</param>
    public FixedDocument Paper(double width, double height)
    {
        using var secret = code();
        return PaperPage.Make(sheet, Split(secret), width, height);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);

    private sealed class Group : StackPanel
    {
        private readonly int number;
        private readonly TextBlock text = new() { FontFamily = EvenText.Font, FontSize = 22, LineHeight = 28, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };

        public Group(int number)
        {
            this.number = number;
            Children.Add(Words.Small(number.ToString(Lang.Culture)));
            Children.Add(text);
        }

        public void Show(string part)
        {
            text.Text = part;
            // A screen reader says the signs one by one.
            AutomationProperties.SetName(text, $"{Lang.Say("paper.group", number)}: {string.Join(' ', part.AsEnumerable())}");
        }

        public void Cover(int size)
        {
            text.Text = new string('•', size);
            AutomationProperties.SetName(text, $"{Lang.Say("paper.group", number)}: {Lang.Say("fact.hidden")}");
        }
    }
}

/// <summary>
/// The other side of <see cref="PaperCode"/>: a box for each group, with the same numbers. A group that cannot be right is marked as soon as it is complete, so the person looks at four signs and not at all of them.
/// A right group turns into dots until the person comes back to it. So nobody ever sees the whole code, not in a screen picture either.
/// Take the code with <see cref="Take"/>, which empties the boxes. A <see cref="Form"/> empties them when its panel closes.
/// </summary>
public sealed class PaperCodeField : Field, IHoldsSecret
{
    private readonly Box[] boxes;
    private readonly int size;
    private bool filling;

    /// <param name="label">The visible name, for example "_Recovery code".</param>
    public PaperCodeField(string label, int groups = 8, int size = 4, string help = "") : base(label, new GroupRow { Between = 8 }, help)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(groups, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        this.size = size;
        (MarksInput, KeepsGood) = (false, true);
        var row = (GroupRow)Input;
        boxes = [.. Enumerable.Range(0, groups).Select(i => new Box(i + 1, size))];
        foreach (var box in boxes)
        {
            row.Children.Add(box);
            AutomationProperties.SetName(box.Text, $"{Label}, {Lang.Say("paper.groupOf", box.Number, groups)}");
            box.Text.PreviewTextInput += (_, e) => e.Handled = Type(box, e.Text);
            box.Text.PreviewKeyDown += (_, e) => e.Handled = Move(box, e);
            box.Text.TextChanged += (_, _) => { if (!filling) Judge(); };
            box.Text.IsKeyboardFocusedChanged += (_, _) => box.Draw();
            DataObject.AddPastingHandler(box.Text, (_, e) =>
            {
                e.CancelCommand();
                if (e.DataObject.GetData(DataFormats.UnicodeText) is string text) Paste(box, text);
            });
        }
        ((Label)Children[0]).Target = boxes[0].Text;
        WipeAtTheEnd();
    }

    /// <summary>
    /// Can this group be right? The first number is its place from 0. It works when each group carries a sign that checks the others.
    /// Without it only a missing sign is noticed.
    /// </summary>
    public Func<int, string, bool>? IsGroupGood { get; set; }

    /// <summary>
    /// The signs that a code can have. At first the 32 that nobody confuses: without i, l, o and u. What is typed as o counts as 0, and i and l count as 1.
    /// Capitals count like small letters, unless both are in here.
    /// </summary>
    public string Signs { get; set; } = "0123456789abcdefghjkmnpqrstvwxyz";

    public bool IsEmpty => boxes.All(box => box.Text.Text.Length == 0);

    /// <summary>Every group is there, and none is known to be wrong.</summary>
    public bool IsComplete => boxes.All(box => box.Text.Text.Length == size && !box.IsWrong);

    /// <summary>
    /// The code without anything between its groups, for the try to open something with it. Write "using var", then this copy is wiped when you are done.
    /// The boxes keep the code, because after one wrong sign the person corrects one group and not all of them. They are wiped when the form was accepted, when the panel or the page closes, and with <see cref="Clear"/>.
    /// </summary>
    public Secret Take() => new(string.Concat(boxes.Select(box => box.Text.Text)));

    /// <summary>
    /// What closes is the panel around it, without one the guide, and otherwise the page. A step of a guide keeps the code while another step shows, because the last one checks all of them again.
    /// A panel keeps it while the person looks at another page.
    /// </summary>
    private void WipeAtTheEnd()
    {
        SidePanel? panel = null;
        Guide? guide = null;
        void Closed(object? sender, EventArgs e) => Clear();
        Loaded += (_, _) =>
        {
            if (panel is not null) panel.Closed -= Closed;
            if (guide is not null) guide.Unloaded -= Closed;
            (panel, guide) = (null, null);
            for (var around = Accessibility.Parent(this); around is not null && panel is null; around = Accessibility.Parent(around))
            {
                guide ??= around as Guide;
                panel = around as SidePanel;
            }
            if (panel is not null) panel.Closed += Closed;
            else if (guide is not null) guide.Unloaded += Closed;
        };
        Unloaded += (_, _) => { if (panel is null && guide is null) Clear(); };
    }

    /// <summary>The code is well formed but opens nothing. The boxes stay as they are, so the person can compare them.</summary>
    /// <param name="words">For example "This code is from an older sheet." Without them it says that the code does not fit.</param>
    public void Wrong(string words = "")
    {
        Error = string.IsNullOrEmpty(words) ? Lang.Say("paper.refused") : words;
        if (Form.Around(this) is null && IsVisible) Go();
    }

    public void Clear()
    {
        filling = true;
        foreach (var box in boxes) box.Text.Clear();
        filling = false;
        Untouched();
        Judge();
    }

    void IHoldsSecret.Accepted() => Clear();
    void IHoldsSecret.Forget()
    {
        Clear();
        Clean();
    }

    private protected override bool ChecksItself => true;
    private protected override object? Present => IsEmpty ? null : new object();

    private protected override string? Own(bool typing)
    {
        int[] wrong = [.. boxes.Where(box => box.IsWrong).Select(box => box.Number)];
        if (wrong.Length > 0) return Lang.Count("paper.wrong", wrong.Length, string.Join(", ", wrong));
        if (typing) return null;
        if (IsEmpty) return Lang.Say("secret.empty");
        int[] part = [.. boxes.Where(box => box.Text.Text.Length < size).Select(box => box.Number)];
        return part.Length > 0 ? Lang.Count("paper.short", part.Length, string.Join(", ", part)) : null;
    }

    private protected override void Typed()
    {
        // The person should hear it at this group and not at the end.
        if (Error.Length == 0 && Own(true) is { } wrong) Error = wrong;
    }

    private void Judge()
    {
        for (int i = 0; i < boxes.Length; i++)
        {
            string text = boxes[i].Text.Text;
            boxes[i].IsWrong = text.Length == size && IsGroupGood?.Invoke(i, text) == false;
            boxes[i].Draw();
        }
        Good = IsGroupGood is not null && IsComplete ? Lang.Say("paper.right") : "";
    }

    private char? Read(char typed)
    {
        foreach (char sign in (char[])[typed, char.ToLowerInvariant(typed), char.ToUpperInvariant(typed)])
            if (Signs.Contains(sign)) return sign;
        char alike = char.ToLowerInvariant(typed) switch { 'o' => '0', 'i' or 'l' => '1', _ => ' ' };
        return alike != ' ' && Signs.Contains(alike) ? alike : null;
    }

    private static bool Parts(char sign) => char.IsWhiteSpace(sign) || sign is '-' or '–' or '.';

    /// <summary>True when the box does not have to do anything itself.</summary>
    private bool Type(Box box, string typed)
    {
        if (typed.Length != 1) return false;
        if (Parts(typed[0]))
        {
            if (box.Text.Text.Length == size) Step(box, 1);
            return true;
        }
        if (Read(typed[0]) is not { } sign)
        {
            if (!char.IsControl(typed[0])) Hint = Lang.Say("paper.noSign", typed);
            return true;
        }
        Hint = "";
        if (box.Text.Text.Length == size && box.Text.SelectionLength == 0)
        {
            // A full group before the last one: the person goes on typing in the next.
            if (box.Text.CaretIndex < size || Step(box, 1) is not { } next) return true;
            box = next;
            box.Text.SelectAll();
        }
        int at = box.Text.SelectionStart;
        box.Text.Text = box.Text.Text.Remove(at, box.Text.SelectionLength).Insert(at, sign.ToString());
        box.Text.CaretIndex = at + 1;
        if (box.Text.Text.Length == size && at + 1 == size && !box.IsWrong) Step(box, 1);
        return true;
    }

    private bool Move(Box box, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return false;
        var text = box.Text;
        switch (e.Key)
        {
            case Key.Space:
                return Type(box, " ");
            case Key.Left when text.CaretIndex == 0 && text.SelectionLength == 0:
                return Step(box, -1) is not null;
            case Key.Right when text.CaretIndex == text.Text.Length && text.SelectionLength == 0:
                if (Step(box, 1) is not { } right) return false;
                right.Text.CaretIndex = 0;
                return true;
            case Key.Back when text.CaretIndex == 0 && text.SelectionLength == 0:
                if (Step(box, -1) is not { } left) return false;
                if (left.Text.Text.Length > 0) left.Text.Text = left.Text.Text[..^1];
                left.Text.CaretIndex = left.Text.Text.Length;
                return true;
            default:
                return false;
        }
    }

    private Box? Step(Box from, int way)
    {
        int to = from.Number - 1 + way;
        if (to < 0 || to >= boxes.Length) return null;
        boxes[to].Text.Focus();
        boxes[to].Text.CaretIndex = boxes[to].Text.Text.Length;
        return boxes[to];
    }

    /// <summary>A whole code that was copied fills all boxes from the first, a part of it goes on from here.</summary>
    private void Paste(Box from, string text)
    {
        char[] signs = [.. text.Where(sign => !Parts(sign)).Select(Read).OfType<char>()];
        if (signs.Length == 0) return;
        int first = signs.Length >= size * boxes.Length ? 0 : from.Number - 1;
        filling = true;
        int last = first;
        foreach (char[] part in signs.Chunk(size))
        {
            if (first >= boxes.Length) break;
            boxes[last = first++].Text.Text = new string(part);
        }
        filling = false;
        Judge();
        RaiseEvent(new RoutedEventArgs(Inputs.EditedEvent, this));
        var next = boxes.FirstOrDefault(box => box.IsWrong) ?? boxes[last];
        next.Text.Focus();
        next.Text.CaretIndex = next.Text.Text.Length;
    }

    internal override void Go()
    {
        UpdateLayout();
        (boxes.FirstOrDefault(box => box.IsWrong) ?? boxes.FirstOrDefault(box => box.Text.Text.Length < size) ?? boxes[0]).Text.Focus();
        Accessibility.Show(this);
    }

    private sealed class Box : StackPanel
    {
        private readonly TextBlock dots = new() { IsHitTestVisible = false, FontFamily = EvenText.Font, FontSize = 18, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
        private readonly int size;

        public Box(int number, int size)
        {
            (Number, this.size) = (number, size);
            Text = new TextBox { FontFamily = EvenText.Font, FontSize = 18, MinWidth = 28 + 11 * size, IsUndoEnabled = false, HorizontalContentAlignment = HorizontalAlignment.Center, Padding = new Thickness(4, 0, 4, 0) };
            InputMethod.SetIsInputMethodEnabled(Text, false);
            dots.SetResourceReference(TextBlock.ForegroundProperty, "text");
            dots.Text = new string('•', size);
            Children.Add(Words.Small(number.ToString(Lang.Culture)));
            Children.Add(new Grid { Children = { Text, dots } });
        }

        public int Number { get; }
        public TextBox Text { get; }
        public bool IsWrong { get; set; }

        public void Draw()
        {
            bool covered = Text.Text.Length == size && !IsWrong && !Text.IsKeyboardFocused;
            dots.Visibility = covered ? Visibility.Visible : Visibility.Collapsed;
            if (covered) Text.Foreground = Brushes.Transparent;
            else Text.ClearValue(Control.ForegroundProperty);
            Theme.SetIsInvalid(Text, IsWrong);
        }
    }
}

/// <summary>Something that holds a secret until it is taken. Its <see cref="SidePanel"/> empties it when it closes.</summary>
internal interface IHoldsSecret
{
    bool IsEmpty { get; }

    /// <summary>The work with the secret went well.</summary>
    void Accepted();

    /// <summary>The panel closed before that.</summary>
    void Forget();
}

/// <summary>Groups of a code in even columns: as many as fit, so that every line has the same number of them.</summary>
internal sealed class GroupRow : Panel
{
    public double Between { get; init; } = 16;

    private int Columns(double width, double each)
    {
        int count = InternalChildren.Count, most = Math.Min(count == 5 ? 5 : 4, count);
        int fits = double.IsInfinity(width) ? most : Math.Clamp((int)((width + Between) / (each + Between)), 1, most);
        for (int even = fits; even > 1; even--) if (count % even == 0) return even;
        return fits;
    }

    protected override Size MeasureOverride(Size available)
    {
        double wide = 0, high = 0;
        foreach (UIElement part in InternalChildren)
        {
            part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            (wide, high) = (Math.Max(wide, part.DesiredSize.Width), Math.Max(high, part.DesiredSize.Height));
        }
        if (InternalChildren.Count == 0) return default;
        int columns = Columns(available.Width, wide), lines = (InternalChildren.Count + columns - 1) / columns;
        return new Size(columns * (wide + Between) - Between, lines * (high + 12) - 12);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double wide = 0, high = 0;
        foreach (UIElement part in InternalChildren) (wide, high) = (Math.Max(wide, part.DesiredSize.Width), Math.Max(high, part.DesiredSize.Height));
        if (InternalChildren.Count == 0) return size;
        int columns = Columns(size.Width, wide);
        for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Arrange(new Rect(i % columns * (wide + Between), i / columns * (high + 12), wide, high));
        return size;
    }
}
