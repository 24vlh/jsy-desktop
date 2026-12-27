using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Jsy.Desktop;

/// <summary>One value that a <see cref="ListEditor"/> offers.</summary>
/// <param name="Value">What the application stores, for example "digitalSignature".</param>
/// <param name="Name">What the person reads, for example "Digital signature".</param>
/// <param name="Explanation">What it is for. Empty shows no second line.</param>
public sealed record KnownValue(string Value, string Name, string Explanation = "");

/// <summary>
/// Several short values: add, change, remove, and paste many at once. Each is checked on its own, and a pasted one that is wrong stays in the list and says why.
/// With known values it is a list of tick boxes with explanations.
/// </summary>
public sealed class ListEditor : Field
{
    private readonly Func<string, string?>? check;
    private readonly TextBox? box;
    private readonly Stack list;
    private readonly Names region;
    private readonly List<Row> rows = [];
    private bool filling;

    /// <summary>Values that the person writes.</summary>
    /// <param name="label">The visible name, for example "_Other names". An underscore marks the letter that reaches it with Alt.</param>
    /// <param name="check">What is wrong with one value and how to correct it. Null when all is well.</param>
    public ListEditor(string label, Func<string, string?>? check = null, string help = "") : this(label, help, new TextBox(), new Stack { Gap = Gap.Tight }, new Names()) => this.check = check;

    private ListEditor(string label, string help, TextBox box, Stack list, Names region) : base(label, box, help, new StackPanel())
    {
        (this.box, this.list, this.region) = (box, list, region);
        var add = new Command(Lang.Say("values.add"), () =>
        {
            Take(box.Text);
            box.Focus();
        }, "add").SymbolButton(Look.Usual);
        Accessibility.Name(add, Lang.Say("values.add"), Label);
        add.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(add, Dock.Right);
        var place = (StackPanel)Children[1];
        place.Children.Add(new DockPanel { Children = { add, box } });
        // Below the line that helps, so an error stands directly under what was typed.
        region.Child = new Slot(0, 6, 0, 0) { Child = list };
        AutomationProperties.SetLiveSetting(region, AutomationLiveSetting.Polite);
        Children.Add(region);
        box.PreviewKeyDown += (_, e) =>
        {
            // Without text Enter means the main button, as in every other field.
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || string.IsNullOrWhiteSpace(box.Text)) return;
            e.Handled = true;
            Take(box.Text);
        };
        DataObject.AddPastingHandler(box, (_, e) =>
        {
            if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || Split(text).Count < 2) return;
            e.CancelCommand();
            Take(text);
        });
        Count();
    }

    /// <summary>Values that are known. The person ticks them.</summary>
    public ListEditor(string label, IEnumerable<KnownValue> known, string help = "") : this(label, help, new Stack(), new Names())
    {
        ArgumentNullException.ThrowIfNull(known);
        foreach (var value in known) Tick(value);
    }

    private ListEditor(string label, string help, Stack list, Names region) : base(label, region, help, region)
    {
        (this.list, this.region) = (list, region);
        region.Child = list;
        // The line that helps comes before the choices, because they can be many.
        var note = Children[2];
        Children.RemoveAt(2);
        Children.Insert(1, note);
        region.Margin = new Thickness(0, 8, 0, 0);
    }

    /// <summary>
    /// The signs that divide what is pasted or written into several values. At first a new line, a tab, a comma and a semicolon.
    /// Leave out the comma and the semicolon for folders, which can have them in their names.
    /// </summary>
    public string Dividers { get; set; } = "\r\n\t,;";

    /// <summary>The list can stay empty.</summary>
    public bool IsOptional { get; set; }

    /// <summary>The values in their order. A value that is not known gets a tick box of its own, so nothing gets lost.</summary>
    public IReadOnlyList<string> Values
    {
        get => box is null ? [.. Ticks.Where(tick => tick.IsChecked == true).Select(tick => (string)tick.Tag)] : [.. rows.Select(row => row.Value)];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Values.SequenceEqual(value)) return;
            filling = true;
            if (box is null)
            {
                foreach (string added in value.Except(Ticks.Select(tick => (string)tick.Tag)).ToArray()) Tick(new KnownValue(added, added));
                foreach (var tick in Ticks) tick.IsChecked = value.Contains((string)tick.Tag);
            }
            else
            {
                rows.Clear();
                list.Children.Clear();
                foreach (string added in value) Add(added);
                Count();
            }
            filling = false;
            Tell();
        }
    }

    public event Action? ValuesChanged;

    private IEnumerable<CheckBox> Ticks => list.Children.OfType<CheckBox>();

    /// <summary>Everything in it, also what was written and not added yet.</summary>
    internal EditedList? State
    {
        get => new(string.Join('\n', Values), box?.Text ?? "");
        set
        {
            Values = value is null || value.Values.Length == 0 ? [] : value.Values.Split('\n');
            if (box is not null) box.Text = value?.Adding ?? "";
        }
    }

    private void Tick(KnownValue value)
    {
        var tick = Choice.Tick(value.Name, value.Explanation);
        tick.Tag = value.Value;
        tick.Checked += (_, _) => Tell();
        tick.Unchecked += (_, _) => Tell();
        list.Children.Add(tick);
        // The letter of the label leads to the first choice.
        if (Children[0] is Label { Target: Names } label) label.Target = tick;
    }

    private void Tell()
    {
        if (filling) return;
        Good = "";
        // An entry that was there twice is right again when the other one is gone.
        foreach (var row in rows) row.Look();
        RaiseEvent(new RoutedEventArgs(Inputs.EditedEvent, this));
        ValuesChanged?.Invoke();
    }

    private List<string> Split(string text) => [.. text.Split(Dividers.ToCharArray(), StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>Add what was written or pasted. One wrong value stays in the field above, several are all added and the wrong ones say why.</summary>
    private bool Take(string text)
    {
        var values = Split(text);
        if (values.Count == 0) return true;
        if (values.Count == 1 && check?.Invoke(values[0]) is { Length: > 0 } wrong)
        {
            MarksInput = true;
            box!.Text = text;
            Error = wrong;
            box.CaretIndex = box.Text.Length;
            return false;
        }
        var added = values.Distinct(StringComparer.OrdinalIgnoreCase).Where(value => !rows.Any(row => string.Equals(row.Value, value, StringComparison.OrdinalIgnoreCase))).ToArray();
        foreach (string value in added) Add(value);
        box!.Text = "";
        Count();
        if (added.Length > 0) Tell();
        int same = values.Count - added.Length;
        Good = values.Count == 1 ? same == 1 ? Lang.Say("values.same") : ""
            : same == 0 ? Lang.Count("values.added", added.Length) : $"{Lang.Count("values.added", added.Length)} {Lang.Count("values.were", same)}";
        if (added.Length > 0) Accessibility.Announce(region);
        return true;
    }

    private void Add(string value)
    {
        var row = new Row(this, value);
        rows.Add(row);
        list.Children.Add(row.Line);
    }

    private void Remove(Row row)
    {
        rows.Remove(row);
        list.Children.Remove(row.Line);
        // Not the button of the next row: a key that is still held would remove that one too.
        box!.Focus();
        Count();
        Accessibility.Announce(region);
        Tell();
    }

    private void Count()
    {
        AutomationProperties.SetName(region, rows.Count == 0 ? Lang.Say("values.none") : Lang.Count("values.count", rows.Count));
        region.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private protected override bool ChecksItself => true;
    private protected override object? Present => State;

    private protected override string? Own(bool typing)
    {
        if (box is null) return Values.Count > 0 || IsOptional || typing ? null : Lang.Say("values.choose");
        // What was written and not added is meant to count.
        if (!typing && box.Text.Trim() is { Length: > 0 } left && !Take(left)) return Error;
        MarksInput = true;
        if (rows.Any(row => row.IsOpen) && !typing) foreach (var row in rows.ToArray()) row.Close(true);
        int wrong = rows.Count(row => row.IsWrong);
        if (wrong > 0)
        {
            MarksInput = false;
            return Lang.Count("values.wrong", wrong);
        }
        return rows.Count > 0 || IsOptional || typing ? null : Lang.Say("values.empty");
    }

    internal override void Go()
    {
        if (rows.FirstOrDefault(row => row.IsWrong) is { } wrong && box!.Text.Length == 0)
        {
            UpdateLayout();
            wrong.Open();
            Accessibility.Show(wrong.Line);
        }
        else base.Go();
    }

    /// <summary>One value with its buttons. While the person changes it, a field takes its place.</summary>
    private sealed class Row
    {
        private readonly ListEditor owner;
        private readonly Slot place = new();
        private TextBox? editor;
        private FieldNote? note;
        private string shown = "";

        public Row(ListEditor owner, string value)
        {
            (this.owner, Value) = (owner, value);
            Line = new Place { Child = place };
            Show();
        }

        public string Value { get; private set; }
        public Place Line { get; }
        public bool IsOpen => editor is not null;
        public bool IsWrong => Wrong(Value).Length > 0;

        private string Wrong(string value) => value.Length == 0 ? Lang.Say("values.blank")
            : owner.rows.Any(row => row != this && string.Equals(row.Value, value, StringComparison.OrdinalIgnoreCase)) ? Lang.Say("values.same") : owner.check?.Invoke(value) ?? "";

        private void Show()
        {
            string wrong = shown = Wrong(Value);
            var buttons = new Cluster(Button("edit", "values.change", Open), Button("delete", "values.remove", () => owner.Remove(this)));
            place.Child = new PanelLine(wrong.Length > 0 ? "error" : "", Value, wrong, buttons) { State = wrong.Length > 0 ? Desktop.State.Error : Desktop.State.Normal };
        }

        public void Look()
        {
            if (editor is null && shown != Wrong(Value)) Show();
        }

        private Button Button(string glyph, string words, Action press) => new Command(Lang.Say(words, Value), press, glyph).SymbolButton();

        public void Open()
        {
            if (editor is not null) return;
            foreach (var row in owner.rows.ToArray())
                if (row != this) row.Close(true);
            editor = new TextBox { Text = Value, Margin = default };
            AutomationProperties.SetName(editor, Lang.Say("values.change", Value));
            note = new FieldNote(editor) { Error = Wrong(Value) };
            var buttons = new Cluster(
                new Command(Lang.Say("values.save"), () => { if (Close(false)) owner.box!.Focus(); }, "check").SymbolButton(),
                new Command(Lang.Say("values.cancel"), Cancel, "close").SymbolButton()) { Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Right);
            place.Child = new Slot(0, 4, 0, 4) { Child = new StackPanel { Children = { new DockPanel { Children = { buttons, editor } }, note } } };
            var typed = editor;
            typed.TextChanged += (_, _) => { if (note is { Error.Length: > 0 } line) line.Error = Wrong(typed.Text.Trim()); };
            typed.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Enter or Key.Escape)) return;
                e.Handled = true;
                if (e.Key == Key.Escape) Cancel();
                else if (Close(false)) owner.box!.Focus();
            };
            Line.UpdateLayout();
            typed.Focus();
            typed.SelectAll();
        }

        private void Cancel()
        {
            Back();
            owner.box!.Focus();
        }

        private void Back()
        {
            (editor, note) = (null, null);
            Show();
        }

        /// <summary>Take what was written. A wrong value stays open, unless the person has gone on to something else.</summary>
        public bool Close(bool always)
        {
            if (editor is null) return true;
            string next = editor.Text.Trim();
            if (Wrong(next) is { Length: > 0 } wrong && !always)
            {
                note!.Error = wrong;
                return false;
            }
            bool changed = next != Value && next.Length > 0;
            if (changed) Value = next;
            Back();
            if (changed) owner.Tell();
            return true;
        }
    }

    /// <summary>The place of a value. The lines stand directly below each other.</summary>
    private sealed class Place : Decorator, ILine;

    /// <summary>Gives the values a name for a screen reader.</summary>
    private sealed class Names : Decorator
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
    }
}

/// <summary>What a <see cref="ListEditor"/> holds, to compare it with a later moment.</summary>
internal sealed record EditedList(string Values, string Adding)
{
    public bool IsEmpty => Values.Length == 0 && Adding.Length == 0;
}
