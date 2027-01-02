using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
/// A list of records with columns, a chosen row, actions in the rows and, if wanted, tick boxes.
/// Only the visible rows exist, so it opens at once with thousands of records. A row is never used again for another record.
/// Changed records keep their row, so the chosen row, the ticks, the keyboard and the scroll position stay.
/// With <see cref="RecordColumn{T}.SortBy{TKey}"/> the names of the columns sort it. <see cref="GroupBy"/> puts headings between the rows,
/// and <see cref="IsSmall"/> makes it fit a panel.
/// </summary>
/// <remarks>Use C# records for <typeparamref name="T"/>. The list compares old and new ones and touches only those that differ.</remarks>
public sealed class RecordList<T> : Grid where T : notnull
{
    private readonly Func<T, string> id, title;
    private readonly ListBody body;
    private readonly ListHeader header;
    private readonly ColumnSamples samples = new();
    private readonly ContentPresenter nothing = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer pause = Clocks.New(TimeSpan.FromMilliseconds(200));
    private Func<T, string>? heading;
    private Func<T, string?>? hint;
    private (RecordColumn<T> Column, Func<T, NextStep?> Of)? steps;
    private (RecordColumn<T> Column, RowAction<T>[] All)? symbols;
    private Comparison<T>? groupOrder;
    private int maxRows = 6;
    private double lastWidth;
    private bool setting, isNew = true;

    /// <param name="name">What a screen reader calls the list, for example "Keys".</param>
    /// <param name="id">The identity of a record. It must not change and must differ between records.</param>
    /// <param name="title">The name of a record. Typing its first letters in the list jumps to it.</param>
    public RecordList(string name, Func<T, string> id, Func<T, string> title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.id = id ?? throw new ArgumentNullException(nameof(id));
        this.title = title ?? throw new ArgumentNullException(nameof(title));
        body = new ListBody(samples.Read);
        header = new ListHeader(body);
        AutomationProperties.SetName(body, name);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        SetRow(body, 1);
        SetRowSpan(nothing, 2);
        foreach (var part in (UIElement[])[samples, header, body, nothing]) Children.Add(part);
        body.SelectionChanged += (_, e) =>
        {
            if (setting || e.OriginalSource != body || e.AddedItems is not [ListEntry]) return;
            pause.Stop();
            // A held arrow key passes over many rows. Only the one where it stops is wanted.
            if (body.IsKeyHeld) pause.Start();
            else Choose();
        };
        pause.Tick += (_, _) => Choose();
        body.PreviewKeyUp += (_, _) => { if (pause.IsEnabled) Choose(); };
        body.Pressed += _ => Choose();
        body.Entered += entry =>
        {
            if (pause.IsEnabled) Choose();
            Activated?.Invoke((T)entry.Record);
        };
        body.TicksChanged += () =>
        {
            // The last tick is gone, for example because the work with these records is done.
            if (body.IsOnly && !body.Ticked.Any()) body.ShowOnly(false);
            header.Refresh();
            TickedChanged?.Invoke();
        };
        body.OnlyChanged += Arrange;
        header.Pressed += column =>
        {
            Order(column, body.Sorted == column ? !body.IsDescending : column.LargestFirst);
            // Who chooses an order wants to see what is first in it.
            body.ShowTop();
            Sorted?.Invoke();
        };
        Refresh();
    }

    /// <summary>
    /// Add a column. Do this before the first records.
    /// Without <paramref name="update"/> the cell is made again when its record changed. With it the cell stays and only changes,
    /// which a cell with buttons, a menu or progress needs. It also runs once after <paramref name="create"/>.
    /// </summary>
    public RecordColumn<T> AddColumn<TCell>(string name, Func<T, TCell> create, Action<TCell, T>? update = null) where TCell : FrameworkElement
    {
        ArgumentNullException.ThrowIfNull(create);
        FrameworkElement Create(object record)
        {
            var cell = create((T)record);
            update?.Invoke(cell, (T)record);
            return cell;
        }
        return Add(name, Create, update is null ? null : (cell, record) => update((TCell)cell, (T)record), typeof(TCell) == typeof(RowState));
    }

    /// <summary>
    /// Add a column with a text. A long one goes on in the next line. A path stays in one line, and without room folders in its middle give way to dots.
    /// Numbers have <see cref="AddNumber"/>.
    /// </summary>
    public RecordColumn<T> AddText(string name, Func<T, string> text, bool muted = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        // As large as the states beside it. Only the title of a row is larger.
        var column = AddColumn(name, _ => new LineText("SmallText", muted) { VerticalAlignment = VerticalAlignment.Center }, (cell, record) => cell.Whole = text(record));
        column.Text = record => text((T)record);
        return column;
    }

    /// <summary>
    /// Add a column with an amount, for example a size or a number of files. All of them end at the same edge with the name of the column above, so they can be compared at a glance.
    /// A date is no amount. Give it <see cref="AddText"/>.
    /// </summary>
    public RecordColumn<T> AddNumber(string name, Func<T, string> text, bool muted = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var column = Add(name, record =>
        {
            var cell = Words.Small(text((T)record), muted);
            (cell.TextAlignment, cell.VerticalAlignment) = (TextAlignment.Right, VerticalAlignment.Center);
            return cell;
        }, (cell, record) => ((TextBlock)cell).Text = text((T)record), state: false, number: true);
        column.Text = record => text((T)record);
        return column;
    }

    /// <summary>
    /// Add a column with a <see cref="MenuButton"/>. The menu is made from the record as it is when the menu opens,
    /// and stays open while the record changes. The same menu opens with a right click on the row, Shift+F10 and the menu key.
    /// The right click does not choose the row, so it leaves the open panel alone. The row is marked while its menu is open, and the menu begins with the name of the record.
    /// </summary>
    /// <param name="name">What a screen reader calls the button, for example "More for Photos".</param>
    public RecordColumn<T> AddMenu(Func<T, string> name, Func<T, IEnumerable<Control>> items)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(items);
        var column = AddColumn("", record =>
        {
            string key = id(record);
            return new MenuButton(name(record), () => body.Find(key) is { } entry ? Named((T)entry.Record) : [])
            {
                Margin = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Right, Work = EntryOf(key)?.Menu ?? new()
            };
        }, (cell, record) => AutomationProperties.SetName(cell, name(record)));
        (column.Pixels, column.Before) = (36, 4);
        body.RowMenu ??= entry => Named((T)entry.Record);
        return column;

        // The menu covers its row and others too, so it says first whose it is.
        IEnumerable<Control> Named(T record)
        {
            Control[] all = [.. items(record)];
            // A narrow list has no room for the button of the next step and for the symbols. They are the first things here then, unless the menu has them anyway.
            Command?[] lost = [steps is { Column.IsHidden: true } ? Step(record) : null, .. symbols is { Column.IsHidden: true } && body.Find(id(record)) is { } entry ? Symbols(entry, record) : []];
            Control[] first = [.. lost.OfType<Command>().Where(command => !command.IsHidden && !all.Any(item => AutomationProperties.GetName(item) == command.Words)).Select(command => MenuButton.Item(command, body.Find(id(record))?.Row, body.Find(id(record))?.Menu))];
            if (first.Length > 0)
            {
                if (all.Length > 0) first = [.. first, new Separator()];
                all = all is [MenuHeading heading, ..] ? [heading, .. first, .. all[1..]] : [.. first, .. all];
            }
            return all is [] or [MenuHeading, ..] || string.IsNullOrWhiteSpace(title(record)) ? all : [MenuButton.Heading(title(record)), .. all];
        }
    }

    /// <summary>
    /// The same with commands. While the keyboard is on a row, the shortcuts of its commands work too, for example Delete or F2.
    /// They act on this row only, also when others are ticked.
    /// </summary>
    /// <param name="commands">What can be done with a record. A null is a line between two groups.</param>
    [OverloadResolutionPriority(1)]
    public RecordColumn<T> AddMenu(Func<T, string> name, Func<T, IEnumerable<Command?>> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        Func<T, IEnumerable<Control>> items = record => MenuButton.Items(commands(record), body.Find(id(record))?.Row, body.Find(id(record))?.Menu);
        var column = AddMenu(name, items);
        body.RowCommands ??= entry => commands((T)entry.Record);
        return column;
    }

    /// <summary>
    /// Add a column with the one thing that the person most likely wants to do with each record now, as a button. It is as wide as the widest of the words, so nothing moves when the step of a row changes.
    /// While the work runs, the button shows it and takes no second press, also when the row scrolls away and comes back. When a row shows something new, call <see cref="Update"/> or give the list its records again.
    /// The button chooses no row, like the menu. When its panel is about the record, set <see cref="ChosenId"/> too. Where the list is narrower than <see cref="RecordColumn.HideBelow"/>, the step is the first thing in the menu of the row, unless the menu has a command with the same words. So give such a list an <see cref="AddMenu(Func{T, string}, Func{T, IEnumerable{Command}})"/>.
    /// </summary>
    /// <param name="step">What fits the record as it is now, or null when there is nothing. It is asked again at the press, so the work gets the record of that moment.</param>
    /// <param name="words">All words that a step can have here. They give the column its width.</param>
    public RecordColumn<T> AddStep(Func<T, NextStep?> step, params string[] words)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(words);
        if (steps is not null) throw new InvalidOperationException("A row has one next step.");
        var column = AddColumn("", record => new StepCell(CommandOf(EntryOf(id(record))!, record, step(record))), (cell, record) =>
        {
            var now = step(record);
            CommandOf(EntryOf(id(record))!, record, now);
            cell.Show(now, title(record));
        });
        column.Key = "step";
        column.FitTo([.. words.Select(StepCell.Sample)]);
        steps = (column, step);
        return column;
    }

    /// <summary>
    /// Add a column with a choice in every row, for example what happens to each file whose name is already there. The application keeps the answers, so they stay while the person searches, orders and scrolls.
    /// It is as wide as the widest of the words. A press on it chooses no row, and the wheel over it moves the list and not the choice.
    /// To answer for many at once, set the values and call <see cref="Update"/> for each, or give the list its records again.
    /// </summary>
    /// <param name="name">What is chosen, for example "When the name is there". A screen reader says it with the name of the record.</param>
    /// <param name="get">The present answer. One that is not among the choices leaves the field empty, so it shows that an answer is missing.</param>
    /// <param name="set">Keep the answer of the person. The field shows afterwards what <paramref name="get"/> says.</param>
    public RecordColumn<T> AddChoice<TValue>(string name, Func<T, TValue> get, Action<T, TValue> set, params (TValue Value, string Words)[] choices)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.Length < 2) throw new ArgumentException("A choice needs two values or more.", nameof(choices));
        string[] words = [.. choices.Select(choice => choice.Words)];
        int At(T record) => Array.FindIndex(choices, choice => Equals(choice.Value, get(record)));
        var column = AddColumn(name, record =>
        {
            string key = id(record);
            var box = new RowChoice(words);
            box.SelectionChanged += (_, _) =>
            {
                // The list shows an answer the same way, and then it is known already.
                if (box.SelectedIndex < 0 || EntryOf(key) is not { } entry || box.SelectedIndex == At((T)entry.Record)) return;
                set((T)entry.Record, choices[box.SelectedIndex].Value);
                if (EntryOf(key) is { } now) box.SelectedIndex = At((T)now.Record);
            };
            return box;
        }, (box, record) =>
        {
            AutomationProperties.SetName(box, $"{name} · {title(record)}");
            box.SelectedIndex = At(record);
        });
        column.FitTo([.. words.Select(each => new RowChoice([each]) { SelectedIndex = 0 })]);
        column.Text = record => At((T)record) is >= 0 and var at ? words[at] : "";
        return column;
    }

    /// <summary>
    /// The next step of a record as a <see cref="Command"/>, the same that the button in its row has. So a double click or Enter can do it with <c>list.Activated += row => list.Step(row)?.Run()</c>, and a panel can show it too.
    /// Null when the list does not know the record or has no <see cref="AddStep"/>. The command is hidden while there is nothing to do.
    /// </summary>
    public Command? Step(T record) => steps is { } known && EntryOf(id(record)) is { } entry ? CommandOf(entry, (T)entry.Record, known.Of((T)entry.Record)) : null;

    /// <summary>The entry of a record, also when its row does not show. The cells of such a record are made too, for example to copy it with the other ticked ones.</summary>
    private ListEntry? EntryOf(string key) => body.Find(key) ?? body.FindAway(key);

    private Command CommandOf(ListEntry entry, T record, NextStep? now)
    {
        // Nobody sees the first words. A record without a name and without a step has no others.
        var command = entry.Step ??= new Command("-", () => steps?.Of((T)entry.Record) is { IsText: false, Off: null } step ? step.Run() : Task.CompletedTask);
        command.IsHidden = now is null or { IsText: true };
        if (!command.IsHidden) (command.Words, command.Off) = (now!.Words, now.Off);
        return command;
    }

    /// <summary>
    /// Add a column with symbols that do something with one press, for example "Open the folder" and "Check now". Every action has the same place in all rows. While one works, its symbol turns and takes no second press, also when the row scrolls away and comes back.
    /// The button chooses no row. Where the list is narrower than <see cref="RecordColumn.HideBelow"/>, the actions are the first things in the menu of the row, unless the menu has commands with the same words. So give such a list an <see cref="AddMenu(Func{T, string}, Func{T, IEnumerable{Command}})"/>.
    /// </summary>
    /// <param name="actions">Two or three. The symbols of more have to be learned, and a menu has words.</param>
    public RecordColumn<T> AddActions(params RowAction<T>[] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        if (actions.Length == 0) throw new ArgumentException("Supply at least one action.", nameof(actions));
        if (symbols is not null) throw new InvalidOperationException("A row has its symbols in one place.");
        var column = AddColumn("", record => new ActionCell(Symbols(EntryOf(id(record))!, record)), (cell, record) => Symbols(EntryOf(id(record))!, record));
        column.Key = "actions";
        (column.Pixels, column.Before) = (actions.Length * ActionCell.Place, 4);
        symbols = (column, actions);
        return column;
    }

    /// <summary>The symbols of a record as they are now. They stay the same commands, so work that runs shows in every row that is made for this record.</summary>
    private Command[] Symbols(ListEntry entry, T record)
    {
        var actions = symbols!.Value.All;
        var commands = entry.Symbols ??= [.. actions.Select(action => action.For(() => (T)entry.Record))];
        for (int i = 0; i < actions.Length; i++) actions[i].Tell(commands[i], record, title(record));
        return commands;
    }

    private RecordColumn<T> Add(string name, Func<object, FrameworkElement> create, Action<FrameworkElement, object>? update, bool state, bool number = false)
    {
        var column = new RecordColumn<T>(name ?? "", create, update) { IsState = state, IsNumber = number };
        samples.Add(column);
        column.Changed += Fit;
        body.Columns.Add(column);
        header.Rebuild();
        body.Items.Refresh();
        return column;
    }

    /// <summary>
    /// A few more words about a record that its row has no room for, such as the whole path or why it is here. They come with the pointer and the keyboard, and a screen reader reads them after the row.
    /// Null or an empty text for a row without any. What the person needs for a decision belongs into the row itself or its panel.
    /// </summary>
    public Func<T, string?>? Hint
    {
        get => hint;
        set
        {
            hint = value;
            body.Hint = value is null ? null : record => value((T)record) ?? "";
            foreach (var entry in body.Entries) entry.Row?.Explain(body);
        }
    }

    /// <summary>
    /// Show a tick box in every row and one in the header for all rows. Shift with a click, Space or the arrow keys ticks all rows
    /// from the last one, Ctrl with a click ticks one more, and Ctrl+A ticks all. None of them chooses a row.
    /// </summary>
    public bool CanTick
    {
        get => body.CanTick;
        set
        {
            if (body.CanTick == value) return;
            body.CanTick = value;
            header.Rebuild();
            body.Items.Refresh();
        }
    }

    /// <summary>
    /// For a panel: no names above the columns, each row as high as its content, and the list as high as its rows up to <see cref="MaxRows"/>.
    /// A <see cref="PanelLine"/> as the only cell gives it the look of the lines in a panel.
    /// </summary>
    public bool IsSmall
    {
        get => body.IsSmall;
        set
        {
            if (body.IsSmall == value) return;
            body.IsSmall = value;
            // The words stand in line with those around the list. The tint of a row reaches a little further.
            body.Margin = value ? new Thickness(-body.Edge, 0, -body.Edge, 0) : default;
            body.MaxHeight = double.PositiveInfinity;
            isNew = true;
            header.Rebuild();
            body.Items.Refresh();
            Refresh();
        }
    }

    /// <summary>How many rows a small list shows at most before it scrolls. Half of the next row then shows that there are more.</summary>
    public int MaxRows
    {
        get => maxRows;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            maxRows = value;
            isNew = true;
            InvalidateMeasure();
        }
    }

    /// <summary>What a screen reader calls the tick box in the header.</summary>
    public string TickAllText { get => header.TickAllText; set => header.TickAllText = value; }

    /// <summary>What shows in place of the list while it has no records. An <see cref="EmptyPage"/> scrolls when it has no room.</summary>
    public UIElement? Empty
    {
        get;
        set
        {
            if (nothing.Content is ScrollViewer before && field is EmptyPage) before.Content = null;
            field = value;
            nothing.Content = value is EmptyPage ? ListPage.Scrolling(value) : value;
            Refresh();
        }
    }

    /// <summary>
    /// The records that the search and the filters let through, in their present order. The person can look only at the ticked ones for a while. That changes nothing here,
    /// so an application can always tell from this whether something was found.
    /// </summary>
    public IReadOnlyList<T> Items =>
    [
        .. (body.IsOnly ? InOrder([.. body.All.Where(entry => entry.Fits)]).Where(entry => !entry.IsHeading) : body.Records).Select(entry => (T)entry.Record)
    ];

    /// <summary>
    /// The column that orders the list. Null keeps the order of <see cref="SetItems(IEnumerable{T})"/>. Set it after the columns were added.
    /// An order from the settings whose column no longer exists changes nothing.
    /// </summary>
    public RecordSort? Sort
    {
        get => body.Sorted is { } column ? new(column.Key, body.IsDescending) : null;
        set
        {
            var column = value is null ? null : body.Columns.Find(each => each.Order is not null && each.Key == value.Column);
            if (value is null || column is not null) Order(column, value?.Descending ?? false);
        }
    }

    /// <summary>The person chose another order with the name of a column. <see cref="Sort"/> has it, for example to save it.</summary>
    public event Action? Sorted;

    /// <summary>
    /// Put a heading with the number of its records above those that belong together, for example "Expires soon". Null takes the headings away.
    /// The groups come in the order in which their first records were given. A column sorts the records inside each group.
    /// Records with an empty heading stand without one.
    /// </summary>
    /// <param name="order">Compares two records of different groups, when the groups have an order of their own.</param>
    public void GroupBy(Func<T, string>? heading, Comparison<T>? order = null)
    {
        (this.heading, groupOrder, body.IsGrouped) = (heading, order, heading is not null);
        Arrange();
    }

    /// <summary>
    /// Show these records in this order, or in that of <see cref="Sort"/>. A record that is not among them loses its tick.
    /// With a search or filters use <see cref="SetItems(IEnumerable{T}, Func{T, bool})"/>, so the ticks stay while the person looks for the next record.
    /// </summary>
    public void SetItems(IEnumerable<T> records) => SetItems(records, static _ => true);

    /// <summary>
    /// All records, and which of them the search and the filters let through. Only those show. The others keep their ticks, so a person can search, tick, and search again.
    /// <see cref="Ticked"/> has them too, so tell the person about them: a <see cref="SelectionBar"/> does. A record that is not given at all loses its tick.
    /// </summary>
    public void SetItems(IEnumerable<T> records, Func<T, bool> shows)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(shows);
        var next = new List<ListEntry>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            string key = id(record);
            if (!ids.Add(key)) throw new ArgumentException($"Two records have the identity \"{key}\".", nameof(records));
            next.Add(new ListEntry(key, record, title(record)) { Place = next.Count, Fits = shows(record) });
        }
        Put(next);
    }

    /// <param name="all">In the order of the application.</param>
    private void Put(List<ListEntry> all)
    {
        bool held = body.IsKeyboardFocusWithin || header.IsKeyboardFocusWithin;
        Setting(() => body.Take(InOrder(all.FindAll(body.Shows)), all.FindAll(entry => !body.Shows(entry))));
        if (IsSmall)
        {
            isNew = true;
            InvalidateMeasure();
        }
        Refresh(held);
    }

    /// <summary>
    /// Change one record in its place, or draw its row again: a row can show more than its record, such as the work that runs with it. False when the list does not know it.
    /// The row stays where it is, also when the list is sorted by a value that changed, so nothing moves away from the pointer.
    /// The next <see cref="SetItems(IEnumerable{T})"/> or another order puts it in its place. Only a record that changes its group moves at once.
    /// </summary>
    public bool Update(T record)
    {
        string key = id(record);
        var entry = body.Find(key);
        if ((entry ?? body.FindAway(key)) is not { } known) return false;
        body.Change(known, record, title(record), whole: true);
        if (entry is not null && heading is not null && Heading(entry) != entry.Heading) Arrange();
        return true;
    }

    /// <summary>
    /// The identity of the chosen record, or null. Setting it brings its row into view and does not raise <see cref="Chosen"/>.
    /// A record that a search or a filter hides stays chosen, because its panel is still open. Its row is marked again as soon as it shows.
    /// When the keyboard is on another row, it moves along, so Enter opens the row that is marked.
    /// </summary>
    public string? ChosenId
    {
        get => body.ChosenId;
        set
        {
            var entry = value is null ? null : body.Find(value);
            // The list shows only the ticked records now, and this is another one, for example a new one.
            if (entry is null && value is not null && body.IsOnly && body.FindAway(value) is { Fits: true })
            {
                body.ShowOnly(false);
                entry = body.Find(value);
            }
            pause.Stop();
            Setting(() => body.Choose(entry, value));
        }
    }

    /// <summary>
    /// The person moved to a row with the arrow keys or pressed it. Pressing the chosen row again raises it again.
    /// While an arrow key is held down it waits for the row where the movement ends.
    /// </summary>
    public event Action<T>? Chosen;

    /// <summary>Enter on a row, or a double click.</summary>
    public event Action<T>? Activated;

    /// <summary>The identities of the ticked records: those that show in the order of the list, then those that the search or a filter hides.</summary>
    public IReadOnlyList<string> Ticked => [.. body.Ticked.Select(entry => entry.Id)];

    /// <summary>How many of the ticked records the search or a filter hides.</summary>
    public int TickedAway => body.Away.Count(entry => entry.IsTicked);

    /// <summary>Tick exactly these records, also hidden ones. An empty list clears all.</summary>
    public void SetTicked(IEnumerable<string> identities)
    {
        ArgumentNullException.ThrowIfNull(identities);
        var wanted = identities.ToHashSet(StringComparer.Ordinal);
        body.Tick(entry => wanted.Contains(entry.Id), away: true);
    }

    /// <summary>
    /// The line that shows below the rows while some are ticked: how many, how many of them the search or a filter hides, and what can be done with all of them.
    /// Give it to <see cref="ListPage.Selection"/>.
    /// </summary>
    /// <param name="count">The words for a number of records, for example "3 keys selected". Hidden ones count too.</param>
    /// <param name="commands">What can be done with all ticked records, the most usual first. Up to three are buttons. Of more than three the first two are buttons and the others stand in a menu.</param>
    public SelectionBar SelectionBar(Func<int, string> count, params Command[] commands) => new(body, count, commands);

    /// <summary>The ticks changed, by the person, by <see cref="SetTicked"/> or because a ticked record left the list.</summary>
    public event Action? TickedChanged;

    private void Choose()
    {
        pause.Stop();
        if (body.Chosen is { } entry) Chosen?.Invoke((T)entry.Record);
    }

    private string Heading(ListEntry entry) => heading?.Invoke((T)entry.Record) ?? "";

    private void Order(RecordColumn? column, bool descending)
    {
        if (body.Sorted == column && body.IsDescending == descending) return;
        (body.Sorted, body.IsDescending) = (column, descending);
        header.ShowOrder();
        Arrange();
    }

    /// <summary>Put the present records in order again.</summary>
    private void Arrange()
    {
        if (body.All.ToList() is { Count: > 0 } given) Put(given);
    }

    /// <param name="given">In the order of the application. Records with the same value keep it.</param>
    private List<ListEntry> InOrder(List<ListEntry> given)
    {
        var sorted = body.Sorted?.Order is { } order ? [.. order(given, body.IsDescending)] : given;
        if (heading is null) return sorted;
        var groups = new List<(ListEntry First, List<ListEntry> Entries)>();
        var known = new Dictionary<string, List<ListEntry>>(StringComparer.Ordinal);
        foreach (var entry in given)
        {
            entry.Heading = Heading(entry);
            if (known.ContainsKey(entry.Heading)) continue;
            var entries = known[entry.Heading] = [];
            groups.Add((entry, entries));
        }
        foreach (var entry in sorted) known[entry.Heading].Add(entry);
        if (groupOrder is not null) groups = [.. groups.OrderBy(group => (T)group.First.Record, Comparer<T>.Create(groupOrder))];
        var all = new List<ListEntry>(given.Count + groups.Count);
        foreach (var (first, entries) in groups)
        {
            // No record has such an identity.
            if (first.Heading.Length > 0) all.Add(new ListEntry("\0" + first.Heading, entries.Count, first.Heading) { IsHeading = true });
            all.AddRange(entries);
        }
        return all;
    }

    private void Setting(Action change)
    {
        setting = true;
        try { change(); }
        finally { setting = false; }
    }

    /// <param name="held">The keyboard was in the list. It must not stay there when the list goes away.</param>
    private void Refresh(bool held = false)
    {
        bool none = body.Entries.Count == 0;
        nothing.Visibility = none && nothing.Content is not null ? Visibility.Visible : Visibility.Collapsed;
        if (none && held)
        {
            // Shown for the first time, the message has no parts yet that could take the keyboard.
            nothing.UpdateLayout();
            if (!Accessibility.FocusFirst(nothing)) Accessibility.Rest(this);
        }
        body.Visibility = none ? Visibility.Hidden : Visibility.Visible;
        header.Visibility = IsSmall ? Visibility.Collapsed : body.Visibility;
        header.Refresh();
    }

    private void Fit()
    {
        header.Rebuild();
        body.Fit(ActualWidth);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        // The widths are decided once for the header and all rows, before they are measured.
        samples.Measure(constraint);
        if (!double.IsInfinity(constraint.Width)) body.Fit(constraint.Width, samples.HaveChanged());
        header.Fit();
        if (!IsSmall) return base.MeasureOverride(constraint);
        // While the person scrolls, the height stays. The first rows, which decide about it, are not there then.
        isNew |= constraint.Width != lastWidth;
        lastWidth = constraint.Width;
        if (!isNew || body.IsScrolled) return base.MeasureOverride(constraint);
        isNew = false;
        // Without a limit WPF would make all rows. This one is enough for the first of them, also when each has several lines.
        body.MaxHeight = body.Entries.Count <= maxRows ? double.PositiveInfinity : maxRows * 120;
        var size = base.MeasureOverride(constraint);
        if (double.IsInfinity(body.MaxHeight) || body.HeightOf(maxRows) is not { } height) return size;
        body.MaxHeight = height;
        return base.MeasureOverride(constraint);
    }
}

/// <summary>One column of a <see cref="RecordList{T}"/>.</summary>
public abstract class RecordColumn
{
    private double width = 1, hideBelow, stackBelow;
    private string help = "";
    private string? key;

    private protected RecordColumn(string name, Func<object, FrameworkElement> create, Action<FrameworkElement, object>? update) =>
        (Name, Create, Update) = (name, create, update);

    public string Name { get; }

    /// <summary>What <see cref="RecordSort"/> calls the column. That is its name, unless you set another word. Do that when the names are translated.</summary>
    public string Key { get => key ?? Name; set => key = value; }

    /// <summary>The share of the width that the fixed columns leave over.</summary>
    public double Width { get => width; set => Set(ref width, value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value))); }

    /// <summary>
    /// Make the column as wide as the widest of these samples in place of a share, for example the longest text that can occur
    /// or a button with its longest words. The name of the column fits too.
    /// </summary>
    /// <param name="samples">Texts, or cells like those that the column makes. They never show.</param>
    public void FitTo(params object[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        Samples = [.. samples.Select(sample => sample switch
        {
            string text => new RunningText { Text = text },
            FrameworkElement cell => cell,
            _ => throw new ArgumentException("Supply texts or elements.", nameof(samples))
        })];
        Changed?.Invoke();
    }

    internal IReadOnlyList<FrameworkElement> Samples { get; private set; } = [];

    /// <summary>The width in place of a share.</summary>
    internal double? Pixels { get; set; }

    /// <summary>The width of the widest sample, without the name of the column, or 0 without samples. A value below the row has this room, so the same values stand below each other in all rows.</summary>
    internal double Fits { get; set; }

    /// <summary>Leave the column out while the list is narrower than this, also when a side panel makes it narrower.</summary>
    public double HideBelow { get => hideBelow; set => Set(ref hideBelow, value); }

    /// <summary>
    /// While the list is narrower than this, the value stands in a line below the row, after the name of the column, and the column takes no room. So nothing is lost in a narrow window.
    /// Use it for the values that people compare or need before they press, and <see cref="HideBelow"/> for those that the panel of the record shows well enough. Both can be set, <see cref="HideBelow"/> for the narrower list.
    /// </summary>
    public double StackBelow { get => stackBelow; set => Set(ref stackBelow, value); }

    /// <summary>An explanation at the name of the column.</summary>
    public string Help { get => help; set => Set(ref help, value ?? ""); }

    internal Func<object, FrameworkElement> Create { get; }
    internal Action<FrameworkElement, object>? Update { get; }

    /// <summary>The column is not there. Its values are gone, or they stand below the row.</summary>
    internal bool IsHidden { get; set; }

    /// <summary>Its values stand below the row.</summary>
    internal bool IsBelow { get; set; }

    /// <summary>Sorts the entries. True puts the largest first. Null when the column cannot sort.</summary>
    internal Func<IEnumerable<ListEntry>, bool, IEnumerable<ListEntry>>? Order { get; private set; }

    /// <summary>The first press on the name puts the largest value first.</summary>
    internal bool LargestFirst { get; private set; }

    /// <summary>The text of a cell, when the column has nothing else.</summary>
    internal Func<object, string>? Text { get; set; }

    private protected void SortWith(Func<IEnumerable<ListEntry>, bool, IEnumerable<ListEntry>> order, bool largestFirst)
    {
        (Order, LargestFirst) = (order, largestFirst);
        Changed?.Invoke();
    }

    /// <summary>The name stands above the words of the state, not above its sign.</summary>
    internal bool IsState { get; init; }

    /// <summary>The cells and the name end at the right edge of the column.</summary>
    internal bool IsNumber { get; init; }

    /// <summary>The room between this column and the one before it.</summary>
    internal double Before { get; set; } = 12;

    /// <summary>More room to the next column. A number ends right before it, while a text usually leaves some room.</summary>
    internal double After => IsNumber ? 12 : 0;
    internal event Action? Changed;

    private void Set<TValue>(ref TValue field, TValue value)
    {
        if (EqualityComparer<TValue>.Default.Equals(field, value)) return;
        field = value;
        Changed?.Invoke();
    }
}

/// <summary>One column of a <see cref="RecordList{T}"/>, which can sort its records.</summary>
public sealed class RecordColumn<T> : RecordColumn where T : notnull
{
    internal RecordColumn(string name, Func<object, FrameworkElement> create, Action<FrameworkElement, object>? update) : base(name, create, update) { }

    /// <summary>
    /// Make the name of the column a button that sorts the list by this value, and pressed again the other way round.
    /// Texts follow <see cref="NaturalOrder"/>. Records without a value stand at the end in both directions, and equal ones keep the order they were given in.
    /// </summary>
    /// <param name="value">What decides, for example the size in bytes and not its words.</param>
    /// <param name="largestFirst">Begin with the largest or newest one, which most people look for in sizes and dates.</param>
    public RecordColumn<T> SortBy<TKey>(Func<T, TKey> value, bool largestFirst = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value is Func<T, string?> text) By(record => NaturalOrder.Key(text(record)), (one, other) => SortKey.Compare(one!, other!), largestFirst);
        else By(value, Comparer<TKey>.Default.Compare, largestFirst);
        return this;
    }

    /// <summary>The same with your own comparison, for example of versions.</summary>
    public RecordColumn<T> SortBy(Comparison<T> compare, bool largestFirst = false)
    {
        ArgumentNullException.ThrowIfNull(compare);
        By(record => record, compare, largestFirst);
        return this;
    }

    private void By<TKey>(Func<T, TKey> value, Comparison<TKey> compare, bool largestFirst) => SortWith((entries, descending) =>
        entries.OrderBy(entry => value((T)entry.Record), Comparer<TKey>.Create((one, other) =>
            one is null || other is null ? (one is null).CompareTo(other is null) : descending ? compare(other, one) : compare(one, other))), largestFirst);
}

/// <summary>
/// Measures the samples of the columns in the text and the styles of the list, and reads rows that are out of view.
/// Nothing of it shows or takes the keyboard.
/// </summary>
internal sealed class ColumnSamples : Panel
{
    private readonly List<RecordColumn> columns = [];
    private bool changed;

    public ColumnSamples()
    {
        Visibility = Visibility.Hidden;
        ClipToBounds = true;
    }

    public void Add(RecordColumn column)
    {
        columns.Add(column);
        column.Changed += () =>
        {
            Children.Clear();
            foreach (var each in columns.Where(each => each.Samples.Count > 0))
            {
                foreach (var sample in each.Samples) Children.Add(sample);
                Children.Add(ListHeader.Sample(each));
            }
            InvalidateMeasure();
        };
    }

    /// <summary>The widths differ from those at the last call.</summary>
    public bool HaveChanged()
    {
        bool before = changed;
        changed = false;
        return before;
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement child in InternalChildren) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        int next = 0;
        foreach (var column in columns.Where(column => column.Samples.Count > 0))
        {
            double wide = 0;
            for (int i = 0; i < column.Samples.Count; i++) wide = Math.Max(wide, Bare.Size(InternalChildren[next++]).Width);
            double fits = Math.Ceiling(wide) + 1;
            changed |= column.Fits != fits;
            column.Fits = fits;
            // The room before a name belongs to it.
            wide = Math.Max(wide, InternalChildren[next++].DesiredSize.Width);
            // One more, because WPF can round the room of a text down.
            wide = Math.Ceiling(wide) + 1;
            if (column.Pixels == wide) continue;
            column.Pixels = wide;
            changed = true;
        }
        return default;
    }

    protected override Size ArrangeOverride(Size size)
    {
        foreach (UIElement child in InternalChildren) child.Arrange(new Rect(child.DesiredSize));
        return size;
    }

    /// <summary>These records as lines of text, their cells separated by tabs. A column without a name and words, such as one with buttons, is left out.</summary>
    public string Read(IReadOnlyList<ListEntry> entries)
    {
        var table = new List<List<string>>();
        for (int i = 0; i < columns.Count; i++)
        {
            var cells = Read(columns[i], i, entries);
            if (columns[i].Name.Length > 0 || cells.Any(cell => cell.Length > 0)) table.Add(cells);
        }
        return string.Join("\r\n", entries.Select((_, line) => string.Join('\t', table.Select(cells => cells[line]))));
    }

    private List<string> Read(RecordColumn column, int place, IReadOnlyList<ListEntry> entries)
    {
        var result = new List<string>(entries.Count);
        FrameworkElement? own = null;
        foreach (var entry in entries)
        {
            if (column.Text is { } text)
            {
                result.Add(OneLine(text(entry.Record)));
                continue;
            }
            UIElement? cell = column.IsHidden ? null : entry.Row?.Cell(place);
            if (cell is null)
            {
                if (own is null || column.Update is null)
                {
                    if (own is not null) Children.Remove(own);
                    Children.Add(own = column.Create(entry.Record));
                }
                else column.Update(own, entry.Record);
                // Controls have their words only after they were measured.
                own.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                cell = own;
            }
            var words = new List<string>();
            ListRow.Collect(cell, words);
            result.Add(OneLine(string.Join(" · ", words)));
        }
        if (own is not null) Children.Remove(own);
        return result;
    }

    private static string OneLine(string? text) => (text ?? "").ReplaceLineEndings(" ").Replace('\t', ' ');
}

/// <summary>
/// The usual first cell of a row: a symbol, the name of the record with a small mark beside it if wanted, and a second line.
/// That line has a muted text, your own element such as a <see cref="RowState"/>, or both beside each other.
/// </summary>
public sealed class RecordTitle : Grid
{
    private readonly Symbol symbol = new() { Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) };
    private readonly LineText title = new("BodyText", strong: true), detail = new("SmallText", muted: true) { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock mark = Words.Small("");
    private readonly SmallLabel tag;
    private Action? pressed;

    public RecordTitle(string glyph = "", string title = "", string detail = "") : this(null) => (Glyph, Title, Detail) = (glyph, title, detail);

    /// <summary>With your own element in the second line, for example a <see cref="RowState"/>.</summary>
    public RecordTitle(string glyph, string title, FrameworkElement below) : this(below ?? throw new ArgumentNullException(nameof(below))) => (Glyph, Title) = (glyph, title);

    private RecordTitle(FrameworkElement? below)
    {
        tag = new SmallLabel(mark) { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        mark.TextWrapping = TextWrapping.NoWrap;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
        symbol.SetResourceReference(StyleProperty, "JsyRowSymbol");
        symbol.VerticalAlignment = VerticalAlignment.Center;
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new Beside(title, tag, 8, () => title.Longest), below is null ? detail : new Beside(detail, below, 12) } };
        SetColumn(lines, 1);
        Children.Add(symbol);
        Children.Add(lines);
    }

    /// <summary>The width that keeps every word of the name in one piece, with the sign before it.</summary>
    internal double Least => Indent + title.Longest;

    /// <summary>Where its words begin.</summary>
    internal double Indent => symbol.Visibility == Visibility.Visible ? symbol.Width + symbol.Margin.Right : 0;

    public string Glyph
    {
        get => symbol.Glyph;
        set
        {
            symbol.Glyph = value;
            symbol.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>It is never cut. A long one goes on in the next line.</summary>
    public string Title { get => title.Whole; set => title.Whole = value; }

    /// <summary>One or two words beside the name, for example "Default". Empty shows none.</summary>
    public string Mark
    {
        get => mark.Said();
        set
        {
            mark.Text = value;
            tag.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>
    /// The muted text in the second line. Without any second line the name stands in the middle of the row.
    /// A path stays in one line, and without room folders in its middle give way to dots.
    /// </summary>
    public string Detail { get => detail.Whole; set => detail.Whole = value; }

    /// <summary>Begin the second line with a link, for example "/data" before the Detail "in Ubuntu-24.04". An empty text removes it.</summary>
    /// <param name="name">What a screen reader calls the link, for example "Open /data".</param>
    public void SetLink(string text, Action pressed, string name = "")
    {
        this.pressed = pressed ?? throw new ArgumentNullException(nameof(pressed));
        detail.SetLink(text ?? "", name ?? "", () => this.pressed());
    }
}

/// <summary>Two parts in one line. The second follows the first and gets the width it needs. The first gives way.</summary>
internal sealed class Beside : Panel
{
    private readonly UIElement first, second;
    private readonly double gap;
    private readonly Func<double>? least;
    private bool below;

    /// <param name="least">The width that the first one needs at least. Without it the second one goes under the first, so a mark never parts a short name in the middle of a word.</param>
    public Beside(UIElement first, UIElement second, double gap, Func<double>? least = null)
    {
        (this.first, this.second, this.gap, this.least) = (first, second, gap, least);
        Children.Add(first);
        Children.Add(second);
    }

    /// <summary>Between the two when one stands under the other.</summary>
    private const double Between = 2;

    private double Gap => first.Visibility == Visibility.Collapsed || second.Visibility == Visibility.Collapsed ? 0 : gap;

    protected override Size MeasureOverride(Size available)
    {
        second.Measure(available);
        double rest = Math.Max(0, available.Width - second.DesiredSize.Width - Gap);
        below = Gap > 0 && least is not null && rest < least();
        if (below)
        {
            first.Measure(available);
            return new Size(Math.Max(first.DesiredSize.Width, second.DesiredSize.Width), first.DesiredSize.Height + Between + second.DesiredSize.Height);
        }
        first.Measure(new Size(rest, available.Height));
        return new Size(first.DesiredSize.Width + Gap + second.DesiredSize.Width, Math.Max(first.DesiredSize.Height, second.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (below)
        {
            first.Arrange(new Rect(0, 0, size.Width, first.DesiredSize.Height));
            second.Arrange(new Rect(0, first.DesiredSize.Height + Between, Math.Min(size.Width, second.DesiredSize.Width), second.DesiredSize.Height));
            return size;
        }
        double width = Math.Min(first.DesiredSize.Width, Math.Max(0, size.Width - second.DesiredSize.Width - Gap));
        first.Arrange(new Rect(0, 0, width, size.Height));
        second.Arrange(new Rect(width + Gap, 0, Math.Max(0, size.Width - width - Gap), size.Height));
        return size;
    }
}

/// <summary>Text that does not fit shows in full below the pointer.</summary>
internal static class Trimmed
{
    public static TextBlock Explain(TextBlock text)
    {
        text.MouseEnter += Look;
        return text;
    }

    private static void Look(object sender, MouseEventArgs e)
    {
        var text = (TextBlock)sender;
        text.ToolTip = IsCut(text) ? Whole(text) : null;
    }

    private static bool IsCut(TextBlock text) => Width(text) > text.ActualWidth + .5;

    /// <summary>A line with a link has its words as its name.</summary>
    private static string Whole(TextBlock text) => AutomationProperties.GetName(text) is { Length: > 0 } name ? name : text.Said();

    /// <summary>The width of the whole text in one line.</summary>
    public static double Width(TextBlock text) => Width(text, Whole(text));

    /// <summary>The width that these words would have in it in one line.</summary>
    public static double Width(TextBlock text, string words)
    {
        var whole = new TextBlock { Text = words, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
        TextOptions.SetTextFormattingMode(whole, TextOptions.GetTextFormattingMode(text));
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return whole.DesiredSize.Width;
    }
}

/// <summary>A record in the list. It outlives the row that shows it.</summary>
internal sealed class ListEntry(string id, object record, string title)
{
    public string Id => id;
    public object Record { get; set; } = record;
    public string Title { get; set; } = title;
    public bool IsTicked { get; set; }

    /// <summary>The search and the filters let it through.</summary>
    public bool Fits { get; set; } = true;

    /// <summary>Its place in the order of the application.</summary>
    public int Place { get; set; }

    /// <summary>The heading above it.</summary>
    public string Heading { get; set; } = "";

    /// <summary>This one is a heading itself. Its title has the words and its record is the number of records below it.</summary>
    public bool IsHeading { get; init; }

    /// <summary>The row, while it exists.</summary>
    public ListRow? Row { get; set; }

    /// <summary>Its next step. It stays the same one, so work that runs shows in every row that is made for this record.</summary>
    public Command? Step { get; set; }

    /// <summary>The same for its symbols.</summary>
    public Command[]? Symbols { get; set; }

    /// <summary>The same for what was chosen in its menu, or with a shortcut on the row.</summary>
    public MenuWork Menu => field ??= new();

    /// <summary>Typing the first letters looks here. It must not lead to a heading.</summary>
    public override string ToString() => IsHeading ? "" : Title;
}

internal sealed class ListEntries : ObservableCollection<ListEntry>
{
    /// <summary>Another list in one step.</summary>
    public void Replace(IEnumerable<ListEntry> next)
    {
        Items.Clear();
        foreach (var entry in next) Items.Add(entry);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

/// <summary>The cells of one line, in the columns that the list and its header share.</summary>
/// <param name="isRow">A row has values below it, a header has none.</param>
internal sealed class ListLine(ListBody body, bool ticks, bool isRow = false) : Panel
{
    private const double Gap = 12, Box = 20, AfterName = 6, AfterValue = 16, Under = 2;
    private static readonly Size Endless = new(double.PositiveInfinity, double.PositiveInfinity);
    private readonly Dictionary<int, TextBlock> names = [];
    private readonly List<(UIElement Part, Rect Place)> under = [];
    private double[] widths = [];
    private double high, below;

    private int First => ticks ? 1 : 0;

    /// <summary>The name of the column whose value stands below, for this cell. Empty for every other one.</summary>
    public string NameOf(int cell) => cell >= First && cell < First + body.Columns.Count && body.Columns[cell - First] is { IsBelow: true } column ? column.Name : "";

    /// <summary>Make the names of the columns whose values stand below now. They come after all cells.</summary>
    public void Prepare()
    {
        for (int i = 0; i < body.Columns.Count; i++)
        {
            if (!body.Columns[i].IsBelow || names.ContainsKey(i)) continue;
            var name = names[i] = Words.Small(body.Columns[i].Name);
            name.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(name);
        }
    }

    /// <summary>The room above and below the cells, also when a long name makes the row higher. A <see cref="PanelLine"/> brings its own.</summary>
    private double Air => InternalChildren.OfType<Slot>().Any(slot => slot.Child is PanelLine) ? 0 : body.IsSmall ? 5 : 3.5;

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 600 : available.Width;
        widths = Widths(width);
        high = 0;
        under.Clear();
        for (int i = 0; i < widths.Length; i++)
        {
            var child = InternalChildren[i];
            bool stacked = isRow && i >= First && body.Columns[i - First].IsBelow;
            Show(child, widths[i] >= 0 || stacked);
            if (stacked) continue;
            child.Measure(new Size(Math.Max(0, widths[i]), available.Height));
            high = Math.Max(high, child.DesiredSize.Height);
        }
        below = Stack(width);
        return new Size(width, high + below + 2 * Air);
    }

    private static void Show(UIElement part, bool on, Visibility off = Visibility.Collapsed)
    {
        var wanted = on ? Visibility.Visible : off;
        if (part.Visibility != wanted) part.Visibility = wanted;
    }

    /// <summary>
    /// The values without a column, in lines below the others. They begin where the words of the first column do.
    /// One whose column has samples takes their width in every row, so the rows can still be compared. A longer value takes the room it needs.
    /// </summary>
    private double Stack(double width)
    {
        if (names.Count == 0) return 0;
        double start = (ticks ? widths[0] : body.Edge) + (((InternalChildren[First] as Slot)?.Child as RecordTitle)?.Indent ?? 0), end = width - body.Edge, left = start, top = 0, line = 0;
        bool any = false;
        for (int i = 0; i < body.Columns.Count; i++)
        {
            if (!names.TryGetValue(i, out var name)) continue;
            var cell = InternalChildren[First + i];
            bool shows = body.Columns[i].IsBelow;
            double fits = shows ? body.Columns[i].Fits : 0;
            if (shows)
            {
                cell.Measure(Endless);
                // Nothing to say about this record, so the name stays away too.
                shows = cell.DesiredSize.Width > 0;
            }
            any |= shows;
            // Its place stays free then, as in a column.
            Show(name, shows, fits > 0 ? Visibility.Hidden : Visibility.Collapsed);
            if (!shows && fits == 0) continue;
            name.Measure(Endless);
            double label = name.DesiredSize.Width > 0 ? name.DesiredSize.Width + AfterName : 0, wanted = Math.Max(cell.DesiredSize.Width, fits);
            if (left > start && left + label + wanted > end) (left, top, line) = (start, top + line + Under, 0);
            double room = Math.Max(0, end - left - label);
            if (cell.DesiredSize.Width > room) cell.Measure(new Size(room, double.PositiveInfinity));
            wanted = Math.Min(wanted, room);
            double tall = Math.Max(name.DesiredSize.Height, cell.DesiredSize.Height);
            under.Add((name, new Rect(left, top, name.DesiredSize.Width, tall)));
            under.Add((cell, new Rect(left + label, top, wanted, tall)));
            left += label + wanted + AfterValue;
            line = Math.Max(line, tall);
        }
        return any ? Under + top + line : 0;
    }

    protected override Size ArrangeOverride(Size size)
    {
        double left = ticks ? 0 : body.Edge, after = 0, over = below > 0 ? Math.Max(0, size.Height - high - below - 2 * Air) / 2 : 0, tall = below > 0 ? high + 2 * Air : size.Height;
        int first = First;
        bool begun = false;
        for (int i = 0; i < widths.Length; i++)
        {
            if (widths[i] < 0) continue;
            if (i >= first)
            {
                if (begun) left += body.Columns[i - first].Before + after;
                (begun, after) = (true, body.Columns[i - first].After);
            }
            InternalChildren[i].Arrange(new Rect(left, over, widths[i], tall));
            left += widths[i];
        }
        double down = over + Air + high + Under;
        for (int i = 0; i < under.Count; i += 2)
        {
            var ((name, named), (cell, valued)) = (under[i], under[i + 1]);
            cell.Arrange(new Rect(valued.X, down + valued.Y, valued.Width, valued.Height));
            name.Arrange(new Rect(named.X, down + named.Y + Beginning((TextBlock)name, cell, named.Height), named.Width, name.DesiredSize.Height));
        }
        return size;
    }

    /// <summary>How far below the upper edge the name of a value begins. Beside one line it stands in the middle. Beside several it stands on the first of them, because there the value begins.</summary>
    private double Beginning(TextBlock name, UIElement cell, double tall)
    {
        double middle = Math.Max(0, (tall - name.DesiredSize.Height) / 2);
        if (tall < 1.6 * name.DesiredSize.Height || First(cell) is not { } words) return middle;
        // WPF counts to the last line of a text, so the lines before it are taken off. Their places are not known yet when a row is laid out for the first time, but their height is.
        double line = double.IsNaN(words.LineHeight) ? words.FontSize * words.FontFamily.LineSpacing : words.LineHeight;
        double lines = Math.Max(0, words.ActualHeight - words.Padding.Top - words.Padding.Bottom - line);
        return Math.Clamp(words.TranslatePoint(new Point(0, words.BaselineOffset - lines), this).Y - cell.TranslatePoint(default, this).Y - name.BaselineOffset, 0, middle);

        static TextBlock? First(DependencyObject part)
        {
            if (part is UIElement { Visibility: not Visibility.Visible }) return null;
            if (part is TextBlock { ActualHeight: > 0 } text) return text;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
                if (First(VisualTreeHelper.GetChild(part, i)) is { } found) return found;
            return null;
        }
    }

    /// <summary>A hidden column has the width -1.</summary>
    private double[] Widths(double all)
    {
        var columns = body.Columns;
        int first = First;
        var result = new double[columns.Count + first];
        // The box with the room around it, so a press beside it also counts.
        if (ticks) result[0] = body.Edge + Box + Gap;
        RecordColumn[] shown = [.. columns.Where(column => !column.IsHidden)];
        double left = all - (ticks ? result[0] : body.Edge) - (body.IsSmall ? body.Edge : 0) - shown.Skip(1).Sum(column => column.Before) - shown.SkipLast(1).Sum(column => column.After) - shown.Sum(column => column.Pixels ?? 0);
        double shares = shown.Where(column => column.Pixels is null).Sum(column => column.Width);
        // The names of the records keep their words whole. What that takes, the other columns with a share give, and never more than half of theirs.
        double more = 0;
        if (columns.Count > 0 && columns[0] is { IsHidden: false, Pixels: null } names)
        {
            double own = left * names.Width / shares;
            if (own > 0 && left > own && body.Least(own) is var least && least > own) more = Math.Min(least - own, (left - own) / 2);
            if (more > 0) (result[first], left, shares) = (own + more, left - own - more, shares - names.Width);
        }
        for (int i = 0; i < columns.Count; i++)
        {
            if (i == 0 && more > 0) continue;
            result[i + first] = columns[i].IsHidden ? -1 : columns[i].Pixels ?? Math.Max(0, left * columns[i].Width / shares);
        }
        return result;
    }
}

/// <summary>
/// The names of the columns and the box for all rows. The names of sorted columns are buttons.
/// For the keyboard all of it is one stop before the rows, and the arrow keys move inside.
/// </summary>
internal sealed class ListHeader : Border
{
    private readonly ListBody body;
    private readonly OwnedTick all;
    private readonly List<ColumnName> buttons = [];
    private string tickAllText = Lang.Say("list.selectAll");
    private bool isOld = true, named = true;

    public ListHeader(ListBody body)
    {
        this.body = body;
        BorderThickness = new Thickness(0, 0, 0, 1);
        MinHeight = 29;
        SetResourceReference(BorderBrushProperty, "border");
        // Some or none ticked: tick all. All ticked: clear.
        all = new OwnedTick(() =>
        {
            bool tick = body.Records.Any(entry => !entry.IsTicked);
            body.Tick(_ => tick);
            Refresh();
        }) { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        body.BarChanged += Fit;
    }

    /// <summary>The person pressed the name of a column.</summary>
    public event Action<RecordColumn>? Pressed;

    public string TickAllText
    {
        get => tickAllText;
        set
        {
            tickAllText = value;
            Refresh();
        }
    }

    /// <summary>The columns are others now. A list gets several of them one after the other, so the line is made once, when it is laid out. A small list never shows one.</summary>
    public void Rebuild()
    {
        isOld = true;
        InvalidateMeasure();
        // The keyboard stays on its name.
        if (buttons.Find(button => button.IsKeyboardFocused)?.Column is not { } held) return;
        Build();
        buttons.Find(button => button.Column == held)?.Focus();
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (isOld) Build();
        return base.MeasureOverride(constraint);
    }

    private void Build()
    {
        isOld = false;
        if (Child is ListLine old) old.Children.Clear();
        buttons.Clear();
        var line = new ListLine(body, body.CanTick) { Visibility = named ? Visibility.Visible : Visibility.Collapsed };
        KeyboardNavigation.SetTabNavigation(line, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(line, KeyboardNavigationMode.Contained);
        if (body.CanTick) line.Children.Add(all);
        foreach (var column in body.Columns) line.Children.Add(column.Order is null ? Caption(column) : Button(column));
        for (int i = 0; i < buttons.Count; i++)
        {
            AutomationProperties.SetPositionInSet(buttons[i], i + 1);
            AutomationProperties.SetSizeOfSet(buttons[i], buttons.Count);
        }
        Child = line;
        ShowOrder();
        Refresh();
    }

    private ColumnName Button(RecordColumn column)
    {
        var button = new ColumnName(column);
        button.Click += (_, _) => Pressed?.Invoke(column);
        buttons.Add(button);
        return button;
    }

    /// <summary>The name above a column that does not sort.</summary>
    private static TextBlock Caption(RecordColumn column)
    {
        var name = Words(column);
        name.Margin = new Thickness(Before(column), 0, 0, 0);
        if (column.IsNumber) name.TextAlignment = TextAlignment.Right;
        name.SetResourceReference(TextBlock.ForegroundProperty, "text-muted");
        ContextHelp.Set(name, column.Help);
        return name;
    }

    public static TextBlock Words(RecordColumn column)
    {
        var words = new TextBlock
        {
            Text = column.Name, FontSize = 14, LineHeight = 20, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
        };
        return column.Help.Length > 0 ? words : Trimmed.Explain(words);
    }

    /// <summary>The room before a name. That of a state stands above its words.</summary>
    public static double Before(RecordColumn column) => column.IsState ? 26 : 0;

    /// <summary>The name with all that can stand beside it, to find the width of the column.</summary>
    public static FrameworkElement Sample(RecordColumn column)
    {
        if (column.Order is null) return Caption(column);
        var name = new ColumnName(column);
        name.Show(false);
        return name;
    }

    /// <summary>Show which column orders the list and in which direction.</summary>
    public void ShowOrder()
    {
        foreach (var button in buttons) button.Show(button.Column == body.Sorted ? body.IsDescending : null);
    }

    public void Refresh()
    {
        int ticked = 0, records = 0;
        foreach (var entry in body.Records)
        {
            records++;
            if (entry.IsTicked) ticked++;
        }
        all.IsChecked = ticked == 0 ? false : ticked == records ? true : null;
        // It never reaches a record that does not show, and it says so.
        AutomationProperties.SetName(all, body.Away.Count == 0 ? tickAllText : Lang.Say("list.selectShown"));
    }

    /// <summary>
    /// The columns end where those of the rows end, left of the scroll bar.
    /// A narrow list with one column left needs no name above it, only the line, unless the name sorts.
    /// </summary>
    public void Fit()
    {
        named = body.CanTick || !body.Columns.Any(column => column.IsHidden) || body.Columns.Any(column => column is { IsHidden: false, Order: not null })
            || body.Columns.Count(column => !column.IsHidden && column.Name.Length > 0) > 1;
        MinHeight = named ? 29 : 0;
        if (Child is not null) Child.Visibility = named ? Visibility.Visible : Visibility.Collapsed;
        var room = new Thickness(0, 0, body.BarWidth, 0);
        if (Padding != room) Padding = room;
        (Child as ListLine)?.InvalidateMeasure();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // From the names down into the rows.
        if (!e.Handled && e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.None) e.Handled = body.FocusCurrent();
    }
}

/// <summary>The rows. WPF makes only those in view and the ones next to them.</summary>
internal sealed partial class ListBody : ListBox
{
    private readonly Func<IReadOnlyList<ListEntry>, string> read;
    private Dictionary<string, ListEntry> table = new(StringComparer.Ordinal);
    private ScrollViewer? scroll;
    private double barWidth;

    // Ticking several rows: the row where it began, what its tick became, the last row and which rows were ticked before.
    private ListEntry? first, last;

    // The row whose tick the person changed last. It stays known when all ticks go.
    private ListEntry? touched;
    private bool ticking;
    private HashSet<ListEntry> before = [];

    /// <param name="read">Gives rows as text for the clipboard.</param>
    public ListBody(Func<IReadOnlyList<ListEntry>, string> read)
    {
        this.read = read;
        SetResourceReference(StyleProperty, "JsyRecords");
        SelectionMode = SelectionMode.Single;
        ItemsSource = Entries;
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Standard);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
        AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => MeasureBar()));
    }

    /// <summary>All lines, with the headings of groups between the records.</summary>
    public ListEntries Entries { get; } = [];
    public IEnumerable<ListEntry> Records => Entries.Where(entry => !entry.IsHeading);

    /// <summary>The records that do not show now. They keep their ticks.</summary>
    public IReadOnlyList<ListEntry> Away { get; private set; } = [];

    /// <summary>All records in the order of the application, also those that do not show.</summary>
    public IEnumerable<ListEntry> All => Records.Concat(Away).OrderBy(entry => entry.Place);

    /// <summary>All ticked records, first those that show.</summary>
    public IEnumerable<ListEntry> Ticked => Records.Concat(Away).Where(entry => entry.IsTicked);

    // Only these show, whatever the search says. A record whose tick is taken away meanwhile stays where it is.
    private HashSet<string>? only;

    /// <summary>The list shows only the records that were ticked when the person asked for that.</summary>
    public bool IsOnly => only is not null;
    public event Action? OnlyChanged;

    public bool Shows(ListEntry entry) => only?.Contains(entry.Id) ?? entry.Fits;

    public void ShowOnly(bool on)
    {
        if (on == IsOnly) return;
        only = on ? Ticked.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal) : null;
        OnlyChanged?.Invoke();
        if (on) ShowTop();
    }

    public List<RecordColumn> Columns { get; } = [];
    public bool CanTick { get; set; }
    public bool IsSmall { get; set; }
    public bool IsGrouped { get; set; }

    /// <summary>The column that orders the list.</summary>
    public RecordColumn? Sorted { get; set; }
    public bool IsDescending { get; set; }

    /// <summary>The menu of a row, made when it opens.</summary>
    public Func<ListEntry, IEnumerable<Control>>? RowMenu { get; set; }

    /// <summary>More words about a record.</summary>
    public Func<object, string>? Hint { get; set; }

    /// <summary>The same as commands, whose shortcuts work on the row with the keyboard.</summary>
    public Func<ListEntry, IEnumerable<Command?>>? RowCommands { get; set; }

    /// <summary>The room at the start of a line.</summary>
    public double Edge => IsSmall ? 8 : 12;

    /// <summary>The chosen row.</summary>
    public ListEntry? Chosen => SelectedItem is ListEntry { IsHeading: false } entry ? entry : null;

    /// <summary>The chosen record whose row a search or a filter hides now.</summary>
    private string? hidden;
    public string? ChosenId => Chosen?.Id ?? hidden;

    protected override void OnSelectionChanged(SelectionChangedEventArgs e)
    {
        if (Chosen is not null) hidden = null;
        base.OnSelectionChanged(e);
    }

    public bool IsScrolled => scroll is { VerticalOffset: > 0 };
    public void ShowTop() => scroll?.ScrollToTop();

    /// <summary>The movement comes from a key that is held down.</summary>
    public bool IsKeyHeld { get; private set; }

    /// <summary>The keyboard moves on and the chosen row stays.</summary>
    public bool KeepsChoice { get; private set; }

    public double BarWidth => barWidth;
    public event Action? TicksChanged, BarChanged;

    /// <summary>The list has other rows, or the same in another order.</summary>
    public event Action? Taken;
    public event Action<ListEntry>? Pressed, Entered;

    /// <summary>A record that shows.</summary>
    public ListEntry? Find(string id) => table.GetValueOrDefault(id);
    public ListEntry? FindAway(string id) => Away.FirstOrDefault(entry => entry.Id == id);

    /// <summary>The height of the first rows and half of the next one. Null when not all of them are there.</summary>
    public double? HeightOf(int rows)
    {
        double height = 0;
        for (int i = 0; i <= rows && i < Entries.Count; i++)
        {
            if (Entries[i].Row is not { IsMeasureValid: true } row) return null;
            height += i < rows ? row.DesiredSize.Height : Math.Round(row.DesiredSize.Height / 2);
        }
        return height;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        scroll = GetTemplateChild("PART_Scroll") as ScrollViewer;
    }

    /// <summary>The records whose names have the longest words, and what the widest of these words needs.</summary>
    private (ListEntry[] Of, double Letters)? longest;
    private (string Titles, double Width)? least;

    /// <summary>The names changed, so another word can be the longest.</summary>
    private void Renamed() => longest = null;

    /// <summary>
    /// The width that the first column needs to keep the longest word of all names in one piece. It counts every record, also those out of view, so nothing moves while the person scrolls.
    /// </summary>
    /// <param name="has">What the column has anyway. Where that is plenty nothing is measured, so a wide list costs nothing.</param>
    public double Least(double has)
    {
        if (longest is null)
        {
            static int Letters(string title)
            {
                int most = 0, now = 0;
                foreach (char letter in title)
                {
                    now = char.IsWhiteSpace(letter) ? 0 : now + 1;
                    most = Math.Max(most, now);
                }
                return most;
            }
            var found = Entries.Where(entry => !entry.IsHeading).Select(entry => (Entry: entry, Letters: Letters(entry.Title))).OrderByDescending(each => each.Letters).Take(4).ToArray();
            longest = ([.. found.Select(each => each.Entry)], found.Length == 0 ? 0 : found[0].Letters);
        }
        var (of, letters) = longest.Value;
        // No letter is wider than the size of its text, and a sign can stand before the name.
        if (of.Length == 0 || letters * 16 + 40 <= has) return 0;
        string titles = string.Join('\n', of.Select(entry => entry.Title));
        if (least is { } known && known.Titles == titles) return known.Width;
        double width = 0;
        foreach (var entry in of)
        {
            if (entry.Row?.Cell(0) is not { } cell)
            {
                var made = Columns[0].Create(entry.Record);
                Columns[0].Update?.Invoke(made, entry.Record);
                cell = made;
            }
            if (cell is not RecordTitle title) continue;
            width = Math.Max(width, title.Least);
        }
        least = (titles, width);
        return width;
    }

    private void MeasureBar()
    {
        double now = scroll is { ComputedVerticalScrollBarVisibility: Visibility.Visible } ? Math.Max(0, scroll.ActualWidth - scroll.ViewportWidth) : 0;
        if (Math.Abs(now - barWidth) < .01) return;
        barWidth = now;
        BarChanged?.Invoke();
    }

    /// <summary>Decide which columns fit.</summary>
    public void Fit(double width, bool changed = false)
    {
        foreach (var column in Columns)
        {
            bool below = width < column.StackBelow && width >= column.HideBelow, hidden = below || width < column.HideBelow;
            changed |= hidden != column.IsHidden || below != column.IsBelow;
            (column.IsHidden, column.IsBelow) = (hidden, below);
        }
        if (!changed && IsArrangeValid) return;
        foreach (var entry in Entries)
        {
            if (entry.Row?.Content is not ListLine line) continue;
            line.Prepare();
            line.InvalidateMeasure();
        }
    }

    /// <summary>Show these entries. Those with a known identity keep their row, tick and place of the keyboard.</summary>
    /// <param name="away">Records that do not show. They only keep their ticks.</param>
    public void Take(IReadOnlyList<ListEntry> next, IReadOnlyList<ListEntry> away)
    {
        var known = Entries.Concat(Away).ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        List<ListEntry> Same(IReadOnlyList<ListEntry> entries)
        {
            var result = new List<ListEntry>(entries.Count);
            foreach (var entry in entries)
            {
                if (known.Remove(entry.Id, out var same))
                {
                    Change(same, entry.Record, entry.Title, whole: false);
                    (same.Place, same.Heading, same.Fits) = (entry.Place, entry.Heading, entry.Fits);
                    result.Add(same);
                }
                else result.Add(entry);
            }
            return result;
        }
        var wanted = Same(next);
        Away = Same(away);
        table = new(wanted.Count, StringComparer.Ordinal);
        foreach (var entry in wanted)
            if (!entry.IsHeading) table.Add(entry.Id, entry);
        bool lostTick = known.Values.Any(entry => entry.IsTicked);
        var focused = FocusedEntry();
        int place = focused is null ? -1 : Entries.IndexOf(focused);
        var chosen = SelectedItem;
        string? wasChosen = ChosenId;

        // A few changes move single rows. After a new sort order or another filter it is quicker to lay out the list once.
        var stays = wanted.ToHashSet();
        var rest = Entries.Where(stays.Contains).ToList();
        int steps = Entries.Count - rest.Count;
        for (int i = 0; i < wanted.Count && steps <= 40; i++)
        {
            if (i < rest.Count && rest[i] == wanted[i]) continue;
            steps++;
            int from = rest.IndexOf(wanted[i], Math.Min(i, rest.Count));
            if (from >= 0) rest.RemoveAt(from);
            rest.Insert(i, wanted[i]);
        }
        if (steps > 40)
        {
            Entries.Replace(wanted);
            SelectedItem = chosen is ListEntry entry && Entries.Contains(entry) ? entry : null;
        }
        else
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
                if (!stays.Contains(Entries[i])) Entries.RemoveAt(i);
            for (int i = 0; i < wanted.Count; i++)
            {
                if (i < Entries.Count && Entries[i] == wanted[i]) continue;
                int from = Entries.IndexOf(wanted[i]);
                if (from < 0) Entries.Insert(i, wanted[i]);
                else Entries.Move(from, i);
            }
            if (chosen is ListEntry entry && SelectedItem != chosen && Entries.Contains(entry)) SelectedItem = entry;
        }
        foreach (var gone in known.Values) gone.IsTicked = false;
        if (focused is not null && table.Count > 0 && focused.Row is not { IsKeyboardFocusWithin: true })
            FocusRow(Find(focused.Id) == focused ? focused : Near(Math.Min(place, Entries.Count - 1), 1)!);
        // The row that takes the keyboard from a removed one is not chosen by that.
        if (chosen is ListEntry left && !Entries.Contains(left)) UnselectAll();
        if (Chosen is null && wasChosen is not null)
        {
            SelectedItem = Find(wasChosen);
            hidden = SelectedItem is null ? FindAway(wasChosen)?.Id : null;
        }
        Renamed();
        Taken?.Invoke();
        if (lostTick) TicksChanged?.Invoke();
    }

    /// <summary>
    /// Another version of the same record. An equal record does not mean that the row is the same, because a row can show more than its record, such as running work.
    /// So its cells are set again every time. That is quick, since only the rows in view exist. Cells that would have to be made anew stay, unless the whole row is asked for.
    /// </summary>
    public void Change(ListEntry entry, object record, string title, bool whole)
    {
        whole |= !Equals(entry.Record, record);
        entry.Record = record;
        if (entry.Title != title) Renamed();
        entry.Title = title;
        entry.Row?.Refresh(this, whole);
    }

    private ListEntry? FocusedEntry() => IsKeyboardFocusWithin ? Entries.FirstOrDefault(entry => entry.Row is { IsKeyboardFocusWithin: true }) : null;

    private void FocusRow(ListEntry entry)
    {
        UpdateLayout();
        ScrollIntoView(entry);
        UpdateLayout();
        if (entry.Row is null || !entry.Row.Focus()) Focus();
    }

    /// <summary>The application chooses a row. The keyboard moves along from another row, but not from a button in a row.</summary>
    /// <param name="wanted">The record, also when its row does not show.</param>
    public void Choose(ListEntry? entry, string? wanted)
    {
        hidden = entry is null && wanted is not null ? FindAway(wanted)?.Id : null;
        bool held = Keyboard.FocusedElement is ListRow row && IsAncestorOf(row);
        SelectedItem = entry;
        if (entry is null) return;
        if (held) FocusRow(entry);
        else ScrollIntoView(entry);
    }

    /// <summary>Tick one row or take its tick away. The next range begins here.</summary>
    public void Toggle(ListEntry entry)
    {
        Begin(entry, !entry.IsTicked);
        Show(each => each == entry ? ticking : each.IsTicked);
        before = [.. Ticked];
    }

    /// <summary>
    /// Give all rows from the last ticked one to this one the same tick. A row that was in the range before and is not any more
    /// has its earlier tick again, so the person can come back.
    /// </summary>
    /// <param name="from">The row that an arrow key left. When it has nothing to do with the last range, a new one begins there.</param>
    public void TickTo(ListEntry to, ListEntry? from)
    {
        if (first is null || Find(first.Id) != first || from is not null && from != first && from != last) Begin(from ?? FocusedEntry() ?? Chosen ?? to, true);
        int start = Entries.IndexOf(first!), end = Entries.IndexOf(to), old = last is null ? -1 : Entries.IndexOf(last);
        HashSet<ListEntry> now = Between(start, end), was = old < 0 ? [] : Between(start, old);
        last = touched = to;
        Show(entry => now.Contains(entry) ? ticking : was.Contains(entry) ? before.Contains(entry) : entry.IsTicked);
    }

    private void Begin(ListEntry entry, bool tick)
    {
        (first, last, ticking) = (entry, null, tick);
        touched = entry;
        // Also those that do not show. The search can end before the range does, and then they stand in it.
        before = [.. Ticked];
    }

    private HashSet<ListEntry> Between(int one, int other)
    {
        var rows = new HashSet<ListEntry>();
        for (int i = Math.Min(one, other); i <= Math.Max(one, other); i++) rows.Add(Entries[i]);
        return rows;
    }

    /// <summary>Tick these rows and no others.</summary>
    /// <param name="away">Also those that do not show. The person never does that with one press.</param>
    public void Tick(Func<ListEntry, bool> wanted, bool away = false)
    {
        (first, last) = (null, null);
        Show(wanted, away);
    }

    private void Show(Func<ListEntry, bool> wanted, bool away = false)
    {
        bool changed = false;
        foreach (var entry in away ? Records.Concat(Away) : Records)
        {
            bool tick = wanted(entry);
            if (entry.IsTicked == tick) continue;
            entry.IsTicked = tick;
            changed = true;
            entry.Row?.ShowTick(tick);
            if (AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged) && UIElementAutomationPeer.FromElement(this) is ListBodyPeer peer)
                peer.Told(entry, tick);
        }
        if (changed) TicksChanged?.Invoke();
    }

    public void Press(ListEntry entry) => Pressed?.Invoke(entry);

    public void Enter(ListEntry entry)
    {
        // Enter on a row that has the keyboard and is not chosen yet chooses it too.
        if (SelectedItem != entry) SelectedItem = entry;
        Entered?.Invoke(entry);
    }

    /// <summary>Move the keyboard to the chosen row, or to the first one.</summary>
    public bool FocusCurrent()
    {
        if (!IsVisible || (Chosen ?? Records.FirstOrDefault()) is not { } entry) return false;
        FocusRow(entry);
        return IsKeyboardFocusWithin;
    }

    /// <summary>
    /// The keyboard comes back into the list while the person looks at it, for example because the line of the ticked records went away. The list does not move:
    /// the row that was ticked last takes it, or the first one in view.
    /// </summary>
    public bool FocusInView()
    {
        var entry = touched is not null && IsInView(touched) ? touched : Entries.FirstOrDefault(each => !each.IsHeading && IsInView(each));
        return entry?.Row?.Focus() == true || FocusCurrent();
    }

    private bool IsInView(ListEntry entry)
    {
        if (scroll is null || entry.Row is not { IsVisible: true } row || !scroll.IsAncestorOf(row)) return false;
        double top = row.TranslatePoint(default, scroll).Y;
        return top >= -.5 && top + row.ActualHeight <= scroll.ActualHeight + .5;
    }

    /// <summary>The list got less room. The row that was ticked last, or the one with the keyboard, stays in view.</summary>
    public void KeepInView()
    {
        if ((last ?? first ?? FocusedEntry()) is { } entry && Find(entry.Id) == entry) ScrollIntoView(entry);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        IsKeyHeld = e.IsRepeat;
        try { Respond(e); }
        finally { IsKeyHeld = false; }
    }

    private void Respond(KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        bool shift = modifiers == ModifierKeys.Shift, control = modifiers == ModifierKeys.Control, plain = modifiers == ModifierKeys.None;
        if (e.OriginalSource is ListRow { Entry: { IsHeading: false } entry } && (e.Key == Key.Enter && plain || e.Key == Key.Space && CanTick && (plain || shift || control)))
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (e.Key == Key.Enter) Enter(entry);
            else if (shift) TickTo(entry, null);
            else Toggle(entry);
            return;
        }
        if (e.OriginalSource is not (TextBoxBase or PasswordBox) && FocusedEntry() is { } from)
        {
            if (e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End)
            {
                bool range = CanTick && shift && e.OriginalSource is ListRow;
                // WPF knows nothing of headings and ranges.
                if (range || IsGrouped && (plain || control && e.Key is Key.Home or Key.End))
                {
                    e.Handled = true;
                    Move(from, e.Key, range);
                    return;
                }
            }
            else if (e.Key is not (Key.Left or Key.Right or Key.Tab) && RowCommands?.Invoke(from).FirstOrDefault(command => command?.Fits(e) == true) is { } command)
            {
                e.Handled = true;
                if (!e.IsRepeat) _ = from.Menu.Run(command, from.Row);
                return;
            }
            else if (e.Key == Key.C && control)
            {
                e.Handled = true;
                if (!e.IsRepeat) Copy(from);
                return;
            }
        }
        base.OnKeyDown(e);
    }

    /// <summary>Move the keyboard past the headings. With a range the rows on the way get their ticks and the chosen row stays.</summary>
    private void Move(ListEntry from, Key key, bool range)
    {
        int at = Entries.IndexOf(from), step = key is Key.Up or Key.PageUp or Key.End ? -1 : 1;
        int rows = key is Key.PageUp or Key.PageDown ? Math.Max(1, (int)((scroll?.ViewportHeight ?? 0) / Math.Max(1, from.Row?.ActualHeight ?? 1)) - 1) : 1;
        int place = key switch { Key.Home => 0, Key.End => Entries.Count - 1, _ => Math.Clamp(at + step * rows, 0, Entries.Count - 1) };
        if (Near(place, step) is not { } to) return;
        // The heading of a group comes into view with its first row.
        int next = Entries.IndexOf(to);
        if (next > 0 && Entries[next - 1].IsHeading) ScrollIntoView(Entries[next - 1]);
        KeepsChoice = range;
        try { FocusRow(to); }
        finally { KeepsChoice = false; }
        if (range) TickTo(to, from);
        else if (to != from) SelectedItem = to;
    }

    /// <summary>The record at this place, or the next one in this direction, or else in the other.</summary>
    private ListEntry? Near(int place, int step)
    {
        for (int i = place; i >= 0 && i < Entries.Count; i += step)
            if (!Entries[i].IsHeading) return Entries[i];
        for (int i = place; i >= 0 && i < Entries.Count; i -= step)
            if (!Entries[i].IsHeading) return Entries[i];
        return null;
    }

    /// <summary>The ticked records as text, also hidden ones, or this one when none is ticked.</summary>
    private void Copy(ListEntry entry)
    {
        List<ListEntry> rows = [.. Ticked];
        if (rows.Count == 0) rows.Add(entry);
        string words;
        try
        {
            Clipboard.SetDataObject(read(rows), true);
            words = Lang.Count("list.copied", rows.Count);
        }
        catch (ExternalException)
        {
            words = Lang.Say("list.notCopied");
        }
        if (AutomationPeer.ListenerExists(AutomationEvents.Notification))
            UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, words, "list.copy");
    }

    /// <summary>The menu of a row, at the pointer, or for the keyboard at its button. The row is marked while it is open.</summary>
    public bool OpenMenu(ListRow row, bool pointer)
    {
        if (RowMenu is null || row.Entry is not { IsHeading: false } entry) return false;
        if (!pointer && row.MenuButton is { IsVisible: true } button)
        {
            button.Open();
            return true;
        }
        var menu = new ContextMenu { PlacementTarget = row, Placement = pointer ? PlacementMode.MousePoint : PlacementMode.Bottom, MinWidth = 220 + 24 };
        foreach (var item in RowMenu(entry)) menu.Items.Add(item);
        if (menu.Items.Count == 0) return false;
        // WPF marks nothing when a menu opens. With the keyboard the first action should be ready.
        if (!pointer) menu.Opened += (_, _) => menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsEnabled)?.Focus();
        menu.Closed += (_, _) => row.Mark(false);
        row.Mark(true);
        menu.IsOpen = true;
        return true;
    }

    /// <summary>A small list stands in a panel that scrolls too. At its end the wheel moves the panel.</summary>
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (!IsSmall || e.Handled || scroll is null || VisualTreeHelper.GetParent(this) is not UIElement parent) return;
        if (e.Delta > 0 ? scroll.VerticalOffset > 0 : scroll.VerticalOffset < scroll.ScrollableHeight) return;
        Wheel.Pass(e, this, parent);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // Before WPF, which would choose all rows with the same keys. A text field in a row keeps them.
        if (CanTick && e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && e.OriginalSource is not TextBoxBase)
        {
            e.Handled = true;
            Tick(_ => true);
        }
        else base.OnPreviewKeyDown(e);
    }

    protected override DependencyObject GetContainerForItemOverride() => new ListRow();

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        // WPF first: from then on the content of a row is no logical child of it. Filled before, the content named a row that no longer counted it, and whatever spreads later, such as Theme.IsBehind, passed the cells by.
        base.PrepareContainerForItemOverride(element, item);
        if (element is ListRow row && item is ListEntry entry) row.Fill(this, entry);
    }

    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        base.ClearContainerForItemOverride(element, item);
        if (item is ListEntry entry && entry.Row == element) entry.Row = null;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ListBodyPeer(this);
}

/// <summary>A drop-down in a row.</summary>
internal sealed class RowChoice : ComboBox
{
    public RowChoice(string[] words)
    {
        SetResourceReference(StyleProperty, typeof(ComboBox));
        (ItemsSource, Margin) = (words, new Thickness(0));
    }
}

/// <summary>The row of a record, or the heading of a group.</summary>
internal sealed class ListRow : ListBoxItem
{
    private static readonly ControlTemplate HeadingLook = Plain();
    private CheckBox? tick;
    private LineText? words;
    private TextBlock? number;
    private ListBody? body;

    /// <summary>A row has its style before it gets into the list. WPF gives the style of a list to a row that is already in it, and until then reads the looks of Windows for it.</summary>
    public ListRow() => SetResourceReference(StyleProperty, "JsyRecordRow");

    public ListEntry? Entry { get; private set; }

    public void Fill(ListBody owner, ListEntry entry)
    {
        body = owner;
        Entry = entry;
        entry.Row = this;
        if (owner.IsSmall) (MinHeight, BorderThickness) = (0, default);
        if (entry.IsHeading)
        {
            Head(owner, entry);
            return;
        }
        var line = new ListLine(owner, owner.CanTick, isRow: true);
        if (owner.CanTick) line.Children.Add(TickCell(entry));
        foreach (var column in owner.Columns) line.Children.Add(new Slot { Child = Make(column, entry) });
        line.Prepare();
        Content = line;
        Explain(owner);
    }

    public void Explain(ListBody owner)
    {
        if (Entry is { IsHeading: false }) ContextHelp.Set(this, owner.Hint?.Invoke(Entry.Record) ?? "");
    }

    /// <summary>The words and the number of a group. Neither the pointer nor the keyboard can choose it.</summary>
    private void Head(ListBody owner, ListEntry entry)
    {
        (Focusable, MinHeight, Template) = (false, 0, HeadingLook);
        words = new LineText("SmallText", strong: true);
        number = Jsy.Desktop.Words.Small("");
        number.TextWrapping = TextWrapping.NoWrap;
        Content = new Slot(owner.Edge, 14, 12, 6) { Child = new Beside(words, number, 8) };
        (words.Whole, number.Text) = (entry.Title, Number(entry));
    }

    private static string Number(ListEntry entry) => ((int)entry.Record).ToString(Lang.Culture);

    private static ControlTemplate Plain()
    {
        var frame = new FrameworkElementFactory(typeof(Border));
        // The wheel works above it too.
        frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
        frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentProperty));
        frame.AppendChild(content);
        var look = new ControlTemplate(typeof(ListRow)) { VisualTree = frame };
        look.Seal();
        return look;
    }

    /// <summary>The cell of a column.</summary>
    public UIElement? Cell(int column) => Content is ListLine line && body is not null ? (line.Children[column + (body.CanTick ? 1 : 0)] as Slot)?.Child : null;

    /// <summary>The button of the menu that this row has too.</summary>
    public MenuButton? MenuButton => (Content as ListLine)?.Children.OfType<Slot>().Select(slot => slot.Child).OfType<MenuButton>().FirstOrDefault();

    /// <summary>Show that the open menu belongs to this row.</summary>
    public void Mark(bool on)
    {
        var edge = GetTemplateChild("Edge") as Border;
        if (on)
        {
            SetResourceReference(BackgroundProperty, "pressed");
            // High contrast shows a line in place of the grey.
            edge?.SetResourceReference(Border.BorderBrushProperty, "outline");
            return;
        }
        ClearValue(BackgroundProperty);
        edge?.ClearValue(Border.BorderBrushProperty);
    }

    private static FrameworkElement Make(RecordColumn column, ListEntry entry)
    {
        var cell = column.Create(entry.Record);
        // A button keeps its own width in a wide column. In a column that fits its buttons all of them are equally wide.
        if (cell is Button && column.Pixels is null && cell.ReadLocalValue(HorizontalAlignmentProperty) == DependencyProperty.UnsetValue) cell.HorizontalAlignment = HorizontalAlignment.Left;
        if (cell.ReadLocalValue(VerticalAlignmentProperty) == DependencyProperty.UnsetValue) cell.VerticalAlignment = VerticalAlignment.Center;
        return cell;
    }

    private Border TickCell(ListEntry entry)
    {
        tick = new OwnedTick(() => Tick(entry)) { IsChecked = entry.IsTicked, Focusable = false, Margin = new Thickness(body!.Edge, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(tick, entry.Title);
        // The whole height of the row before the name ticks it.
        var cell = new Border { Background = Brushes.Transparent, Child = tick };
        cell.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Tick(entry);
        };
        return cell;
    }

    private void Tick(ListEntry entry)
    {
        if (Keyboard.Modifiers == ModifierKeys.Shift) body!.TickTo(entry, null);
        else body!.Toggle(entry);
    }

    public void ShowTick(bool ticked)
    {
        if (tick is not null) tick.IsChecked = ticked;
    }

    /// <summary>The record changed. Cells stay when their column can change them.</summary>
    /// <param name="whole">Also make the cells anew that cannot be set.</param>
    public void Refresh(ListBody owner, bool whole)
    {
        if (Entry is { IsHeading: true } && words is not null && number is not null) (words.Whole, number.Text) = (Entry.Title, Number(Entry));
        if (Content is not ListLine line || Entry is null) return;
        if (tick is not null) AutomationProperties.SetName(tick, Entry.Title);
        Explain(owner);
        int first = owner.CanTick ? 1 : 0;
        for (int i = 0; i < owner.Columns.Count; i++)
        {
            var column = owner.Columns[i];
            var place = (Decorator)line.Children[i + first];
            if (column.Update is { } update) update((FrameworkElement)place.Child, Entry.Record);
            else if (whole)
            {
                bool held = place.IsKeyboardFocusWithin;
                place.Child = Make(column, Entry);
                if (held && !Accessibility.FocusFirst(place)) Focus();
            }
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        // The list of WPF would choose every row that the keyboard reaches. A row also gets it from its own button, when that has done its work and goes away, and nobody chose the row by that.
        if (body is { KeepsChoice: true } || e.OldFocus is Visual old && IsAncestorOf(old)) e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Entry is { IsHeading: true })
        {
            e.Handled = true;
            return;
        }
        if (body is { CanTick: true } && Entry is not null && Keyboard.Modifiers is ModifierKeys.Shift or ModifierKeys.Control)
        {
            // Only the ticks change. The chosen row and what a panel shows of it stay.
            e.Handled = true;
            Tick(Entry);
            Focus();
            return;
        }
        bool chosen = IsSelected;
        base.OnMouseLeftButtonDown(e);
        if (body is null || Entry is null || !chosen || !IsSelected) return;
        if (e.ClickCount == 2) body.Enter(Entry);
        else body.Press(Entry);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if (Entry is { IsHeading: true }) e.Handled = true;
        else if (body?.RowMenu is null || HasOwnMenu(e.OriginalSource)) base.OnMouseRightButtonDown(e);
        else
        {
            // WPF would choose the row, and that opens its details.
            e.Handled = true;
            if (!IsKeyboardFocusWithin) Focus();
        }
    }

    /// <summary>With the pointer pressed, WPF chooses each row that it reaches. A heading cannot be one.</summary>
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        if (Entry is not { IsHeading: true }) base.OnMouseEnter(e);
    }

    /// <summary>A right click, Shift+F10 or the menu key.</summary>
    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        // The keyboard gives no place.
        if (body is not null && !HasOwnMenu(e.OriginalSource) && body.OpenMenu(this, e.CursorLeft >= 0)) e.Handled = true;
        else base.OnContextMenuOpening(e);
    }

    /// <summary>A field in the row has the menu of its text.</summary>
    private bool HasOwnMenu(object source)
    {
        for (var part = source as DependencyObject; part is not null && part != this; part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part))
            if (part is TextBoxBase or PasswordBox or FrameworkElement { ContextMenu: not null }) return true;
        return false;
    }

    /// <summary>What a screen reader reads: the words of the cells without the buttons, or those of the heading.</summary>
    public string Reading()
    {
        if (Entry is { IsHeading: true }) return Lang.Count("list.group", (int)Entry.Record, Entry.Title);
        var words = new List<string>();
        if (Content is ListLine line)
            for (int i = 0; i < line.Children.Count; i++)
            {
                if (line.Children[i] is not Slot { Visibility: Visibility.Visible, Child: { } child }) continue;
                int before = words.Count;
                Collect(child, words);
                // Without its column a number alone says nothing.
                if (words.Count > before && line.NameOf(i) is { Length: > 0 } name) words[before] = $"{name} {words[before]}";
            }
        return words.Count == 0 ? Entry?.Title ?? "" : string.Join(" · ", words);
    }

    /// <summary>The words of a cell.</summary>
    public static void Collect(UIElement cell, List<string> words)
    {
        if (cell is not PanelLine line)
        {
            Accessibility.Collect(cell, words);
            return;
        }
        // Its name is only the title.
        words.AddRange(((string[])[line.Title, line.Detail, line.End as string ?? ""]).Where(text => text.Length > 0));
        if (line.End is UIElement end) Accessibility.Collect(end, words);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(ListRow row) : ListBoxItemWrapperAutomationPeer(row)
    {
        protected override string GetNameCore() => row.Reading();
    }
}

internal sealed class ListBodyPeer(ListBody body) : ListBoxAutomationPeer(body)
{
    protected override string GetClassNameCore() => "RecordList";
    protected override ItemAutomationPeer CreateItemAutomationPeer(object item) => ((ListEntry)item).IsHeading ? new Heading(item, this) : new Row(item, this, body);

    public void Told(ListEntry entry, bool ticked) => (FindOrCreateItemAutomationPeer(entry) as Row)?.Told(ticked);

    /// <summary>The heading of a group. It can be read and reached as a heading, not chosen.</summary>
    private sealed class Heading(object item, ListBodyPeer list) : ListBoxItemAutomationPeer(item, list)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override AutomationHeadingLevel GetHeadingLevelCore() => AutomationHeadingLevel.Level3;
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.SelectionItem ? null : base.GetPattern(pattern);
    }

    /// <summary>A row can be ticked and opened without the keyboard.</summary>
    private sealed class Row(object item, ListBodyPeer list, ListBody body) : ListBoxItemAutomationPeer(item, list), IToggleProvider, IInvokeProvider
    {
        private readonly ListEntry entry = (ListEntry)item;

        public override object? GetPattern(PatternInterface pattern) =>
            pattern == PatternInterface.Toggle ? body.CanTick ? this : null : pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);

        /// <summary>"3 of 12" counts the rows of the group without the headings.</summary>
        protected override int GetPositionInSetCore() => body.IsGrouped ? 1 + Group().TakeWhile(each => each != entry).Count() : base.GetPositionInSetCore();
        protected override int GetSizeOfSetCore() => body.IsGrouped ? Group().Count() : base.GetSizeOfSetCore();
        private IEnumerable<ListEntry> Group() => body.Records.Where(each => each.Heading == entry.Heading);

        public ToggleState ToggleState => entry.IsTicked ? ToggleState.On : ToggleState.Off;
        public void Toggle() => body.Toggle(entry);
        public void Invoke() => body.Dispatcher.BeginInvoke(() => body.Enter(entry));

        public void Told(bool ticked) => RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty,
            ticked ? ToggleState.Off : ToggleState.On, ticked ? ToggleState.On : ToggleState.Off);
    }
}
