using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>A file or a folder inside a backup, a store or a drive.</summary>
/// <param name="Path">Its identity. Reading a folder gets it back.</param>
/// <param name="Name">What the person sees.</param>
/// <param name="Size">In bytes. For a folder that of everything inside, when it is known.</param>
/// <param name="Files">How many files are inside a folder, when it is known. The count of the ticks needs it.</param>
/// <param name="Note">A few words about it in a second line, for example "Changed since" or "Link to 2026". The search finds them too, so one word shows everything that changed.</param>
/// <param name="Glyph">A symbol of its own, for example "link". Empty is a folder or a file.</param>
public sealed record ContentEntry(string Path, string Name, bool IsFolder = false, long? Size = null, DateTime? Date = null, long? Files = null, string Note = "", string Glyph = "");

/// <summary>
/// Looks into a backup, a folder or a store and ticks what is wanted. The path stands at the top as buttons, below it a search and the folders and files.
/// A folder is read when it opens. Only the lines in view exist, so thousands of files are no problem.
/// A tick on a folder counts for everything inside, also for what was never opened.
/// </summary>
/// <remarks>
/// Enter or a double click opens a folder, Backspace or Alt+Up goes back, Space ticks and F5 reads again.
/// The search looks in the open folder. In a <see cref="Stack"/> the picker is 440 high, elsewhere it takes the room it gets.
/// Where that is too low for three lines, for example at 300 %, all of it scrolls and not only the list.
/// </remarks>
public sealed class ContentPicker : Grid
{
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<ContentEntry>>> read;
    private readonly PathBar bar;
    private readonly SearchField search = new(Lang.Say("content.search"));
    private readonly RecordList<Line> list;
    private readonly TextBlock count = Words.Small("");
    private readonly Button clear = new() { Content = Lang.Say("list.clear") };
    private readonly Slot foot, below = new(Across, 0, Across, Along) { Visibility = Visibility.Collapsed };
    private readonly PageRows page;
    /// <summary>What scrolls cuts off the ring of a field at its edge. So it reaches this far beyond the picker, and its bar stands there too.</summary>
    private const double Across = 14, Along = 4;
    private readonly DispatcherTimer pause = Clocks.New(TimeSpan.FromMilliseconds(300));
    /// <summary>The folders from the first one to the open one.</summary>
    private readonly List<ContentEntry> way;
    /// <summary>What was read, so that a tick on a folder can be divided among its parts.</summary>
    private readonly Dictionary<string, IReadOnlyList<ContentEntry>> known = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> parents = new(StringComparer.Ordinal);
    /// <summary>What is ticked itself. Everything inside a ticked folder is ticked without being here.</summary>
    private readonly Dictionary<string, ContentEntry> ticked = new(StringComparer.Ordinal);
    private CancellationTokenSource? reading;
    private bool showing, turning;

    /// <param name="Inside">How many ticks are inside a folder that has none itself.</param>
    private sealed record Line(ContentEntry Entry, int Inside);

    /// <param name="name">What is looked into, for example "Backup of 24 Dec 2026". It is the first button of the path.</param>
    /// <param name="root">The path of the first folder, as your reader knows it.</param>
    /// <param name="read">Gives what is in a folder. It is called from the thread of the window. An UnauthorizedAccessException shows as "no access".</param>
    public ContentPicker(string name, string root, Func<string, CancellationToken, Task<IReadOnlyList<ContentEntry>>> read)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(root);
        this.read = read ?? throw new ArgumentNullException(nameof(read));
        way = [new ContentEntry(root, name, true)];
        bar = new PathBar(Back);
        list = new RecordList<Line>(name, line => line.Entry.Path, line => line.Entry.Name) { CanTick = true };
        // Folders stay in front of the files, in both directions.
        RecordColumn<Line> By(RecordColumn<Line> column, Comparison<ContentEntry> compare, bool largestFirst = false) => column.SortBy((one, other) =>
            one.Entry.IsFolder == other.Entry.IsFolder ? compare(one.Entry, other.Entry) : one.Entry.IsFolder == (list.Sort?.Descending == true) ? 1 : -1, largestFirst);
        var title = By(list.AddColumn(Lang.Say("content.name"), _ => new RecordTitle(), (cell, line) =>
            (cell.Glyph, cell.Title, cell.Mark, cell.Detail) = (line.Entry.Glyph.Length > 0 ? line.Entry.Glyph : line.Entry.IsFolder ? "folder" : "file", line.Entry.Name, line.Inside > 0 ? Lang.Count("content.inside", line.Inside) : "", line.Entry.Note)),
            (one, other) => NaturalOrder.Comparer.Compare(one.Name, other.Name));
        title.Key = "name";
        var size = By(list.AddNumber(Lang.Say("content.size"), line => line.Entry.Size is { } bytes ? Lang.Size(bytes) : "", muted: true), (one, other) => Nullable.Compare(one.Size, other.Size), true);
        size.Key = "size";
        size.FitTo("999.9 MB");
        size.HideBelow = 340;
        var date = By(list.AddText(Lang.Say("content.date"), line => line.Entry.Date is { } day ? Lang.When(day, alone: true) : "", muted: true), (one, other) => Nullable.Compare(one.Date, other.Date), true);
        date.Key = "date";
        date.FitTo(Lang.When(new DateTime(2020, 12, 28, 20, 48, 0), alone: true));
        date.HideBelow = 560;
        list.Activated += line =>
        {
            // The lines of the folder before are still there while the next one is read.
            if (!known.ContainsKey(Folder)) return;
            if (line.Entry.IsFolder) Open(line.Entry);
            else Activated?.Invoke(line.Entry);
        };
        list.TickedChanged += Follow;
        search.TextChanged += (_, _) => { if (!turning) Fill(); };
        Fact.SmallLink(clear);
        clear.Click += (_, _) => Ticked = [];
        AutomationProperties.SetLiveSetting(count, AutomationLiveSetting.Polite);
        foot = new Slot(Across, 8, Across, Along) { Child = new Ends(count, clear) };
        page = new PageRows([new Slot(Across, Along, Across, 0) { Child = bar }, new Slot(Across, 8, Across, 8) { Child = search }], [new Slot(Across, 0, Across, 0) { Child = list }], new StackPanel { Children = { foot, below } });
        page.Page.Margin = new Thickness(-Across, -Along, -Across, -Along);
        Children.Add(page.Page);
        PreviewKeyDown += Keys;
        pause.Tick += (_, _) =>
        {
            pause.Stop();
            Stand(ListState.Loading, "");
        };
        AutomationProperties.SetName(this, name);
        // Nothing is read before somebody can see it.
        Loaded += (_, _) => { if (reading is null) _ = Load(null); };
        Unloaded += (_, _) => pause.Stop();
        Count();
    }

    /// <summary>What stands on a drive, as a reader for this picker. Hidden files and those of the system are left out.</summary>
    public static Task<IReadOnlyList<ContentEntry>> ReadFolder(string path, CancellationToken cancel) => Task.Run<IReadOnlyList<ContentEntry>>(() =>
    {
        var found = new List<ContentEntry>();
        foreach (var each in new DirectoryInfo(path).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false }))
        {
            cancel.ThrowIfCancellationRequested();
            found.Add(new ContentEntry(each.FullName, each.Name, each is DirectoryInfo, (each as FileInfo)?.Length, each.LastWriteTime));
        }
        return found;
    }, cancel);

    /// <summary>
    /// What belongs to the choice and stands below it, for example where the files go. It stays in view. Where it would leave no room for three lines, all of it scrolls together,
    /// so nothing lies out of reach. Put it here and not below the picker, because a panel that fills its height doesn't scroll itself.
    /// </summary>
    public UIElement? Below
    {
        get => below.Child;
        set => (below.Child, below.Visibility) = (value, value is null ? Visibility.Collapsed : Visibility.Visible);
    }

    /// <summary>Show tick boxes. Without them the picker only looks.</summary>
    public bool CanTick
    {
        get => list.CanTick;
        set
        {
            list.CanTick = value;
            Count();
        }
    }

    /// <summary>
    /// What is ticked: files, and folders that stand for everything inside. A folder inside a ticked one is not named again.
    /// </summary>
    public IReadOnlyList<ContentEntry> Ticked
    {
        get => [.. ticked.Values];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ticked.Clear();
            foreach (var entry in value) ticked[entry.Path] = entry;
            Fill();
            Tell();
        }
    }

    /// <summary>Other files or folders are ticked.</summary>
    public event Action? TickedChanged;

    /// <summary>Enter or a double click on a file.</summary>
    public event Action<ContentEntry>? Activated;

    /// <summary>The path of the open folder.</summary>
    public string Folder => way[^1].Path;

    /// <summary>For example "1,204 files, 3.2 GB". Where a folder does not say what is inside, folders and files are counted by themselves.</summary>
    public string Summary
    {
        get
        {
            var all = ticked.Values;
            if (all.Count == 0) return Lang.Say("content.none");
            string words;
            if (all.All(entry => !entry.IsFolder || entry.Files is not null)) words = Lang.Count("files", all.Sum(entry => entry.IsFolder ? entry.Files!.Value : 1));
            else
            {
                int folders = all.Count(entry => entry.IsFolder), files = all.Count - folders;
                words = files == 0 ? Lang.Count("folders", folders) : folders == 0 ? Lang.Count("files", files) : $"{Lang.Count("folders", folders)}, {Lang.Count("files", files)}";
            }
            return all.All(entry => entry.Size is not null) ? $"{words}, {Lang.Size(all.Sum(entry => (double)entry.Size!.Value))}" : words;
        }
    }

    /// <summary>Read the open folder again.</summary>
    public Task Refresh()
    {
        known.Remove(Folder);
        return Load(list.ChosenId);
    }

    // ---- Moving between folders

    private void Open(ContentEntry folder)
    {
        way.Add(folder);
        _ = Load(null);
    }

    /// <param name="to">The place in the path, from 0.</param>
    private void Back(int to)
    {
        if (to < 0 || to >= way.Count - 1) return;
        // The keyboard comes back to the folder that it left.
        string from = way[to + 1].Path;
        way.RemoveRange(to + 1, way.Count - to - 1);
        _ = Load(from);
    }

    private void Keys(object sender, KeyEventArgs e)
    {
        var (key, modifiers) = (e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        if (key == Key.F5 && modifiers == ModifierKeys.None) _ = Refresh();
        else if (key == Key.Up && modifiers == ModifierKeys.Alt || key == Key.Back && modifiers == ModifierKeys.None && !search.IsKeyboardFocusWithin) Back(way.Count - 2);
        else return;
        e.Handled = true;
    }

    /// <summary>Show the open folder. One that was read before is there at once, also on the way back.</summary>
    /// <param name="chosen">The entry that gets the keyboard, or null for the first one.</param>
    private async Task Load(string? chosen)
    {
        reading?.Cancel();
        var now = reading = new CancellationTokenSource();
        string folder = Folder;
        bool held = IsKeyboardFocusWithin && !search.IsKeyboardFocusWithin;
        bar.Show([.. way.Select(entry => entry.Name)]);
        turning = true;
        search.Text = "";
        turning = false;
        // The folder before stays until the next one is there. Only a longer wait shows that it is one.
        pause.Stop();
        (string Words, string Details)? wrong = null;
        if (!known.ContainsKey(folder))
        {
            pause.Start();
            try
            {
                var found = await read(folder, now.Token);
                if (now.IsCancellationRequested) return;
                known[folder] = [.. found.OrderBy(entry => !entry.IsFolder).ThenBy(entry => entry.Name, NaturalOrder.Comparer)];
                foreach (var entry in found) parents[entry.Path] = folder;
            }
            catch (Exception error)
            {
                if (now.IsCancellationRequested) return;
                Mistake.Look(error);
                wrong = error is UnauthorizedAccessException ? (Lang.Say("content.noAccess"), "") : (Job.InWords(error), error.ToString());
            }
            pause.Stop();
        }
        if (wrong is { } problem)
        {
            Stand(ListState.Failed, problem.Words, problem.Details);
            Put([]);
        }
        else Fill();
        // Whoever went to another control in the meantime stays there.
        if (!held || !IsKeyboardFocusWithin) return;
        if (chosen is null)
        {
            // Another folder opens, with the way to it above.
            Accessibility.Open(this, () => Accessibility.Enter(list, this, orButton: true));
            return;
        }
        // Back in a folder that was open before, at the line that the person came from.
        UpdateLayout();
        list.ChosenId = chosen;
        if (!Accessibility.FocusField(list) && !Accessibility.FocusFirst(list)) Accessibility.Rest(this);
    }

    /// <summary>Show what the search lets through, with its ticks.</summary>
    private void Fill()
    {
        var all = known.GetValueOrDefault(Folder) ?? [];
        ContentEntry[] shown = [.. all.Where(entry => search.Finds(entry.Name, entry.Note))];
        if (all.Count > 0 && shown.Length == 0) Stand(ListState.NothingFound, "");
        else if (known.ContainsKey(Folder) && all.Count == 0) Stand(ListState.Empty, "");
        Put(shown);
    }

    private void Put(IReadOnlyList<ContentEntry> shown)
    {
        var inside = Inside();
        showing = true;
        page.IsList = shown.Count > ListPage.Few;
        list.SetItems(shown.Select(entry => new Line(entry, IsTicked(entry) ? 0 : inside.GetValueOrDefault(entry.Path))));
        list.SetTicked(shown.Where(IsTicked).Select(entry => entry.Path));
        showing = false;
    }

    /// <summary>How many ticks are somewhere inside each folder.</summary>
    private Dictionary<string, int> Inside()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string path in ticked.Keys)
            for (string? up = Above(path); up is not null; up = Above(up)) result[up] = result.GetValueOrDefault(up) + 1;
        return result;
    }

    /// <summary>What stands in place of the list.</summary>
    private void Stand(ListState state, string words, string details = "")
    {
        Button? clearSearch = null;
        if (state == ListState.NothingFound)
        {
            clearSearch = new Button { Content = Lang.Say("list.clearSearch") };
            clearSearch.Click += (_, _) => search.Clear();
            words = Lang.Say("content.notHere");
        }
        var page = ListPage.StatePage(state, words, state == ListState.Failed ? new Command(Lang.Say("job.retry"), Refresh, "retry") : null, details, clearSearch);
        if (state == ListState.Empty) (page.Glyph, page.Title) = ("openFolder", Lang.Say("content.empty"));
        if (state == ListState.Loading) page.Title = Lang.Say("content.opening", way[^1].Name);
        if (state == ListState.Failed) page.Title = Lang.Say("content.failed", way[^1].Name);
        list.Empty = ListPage.Scrolling(page);
        if (state == ListState.Loading) Put([]);
        page.Speak();
    }

    // ---- Ticks

    private string? Above(string path) => parents.GetValueOrDefault(path);

    private bool IsInside(string path, string folder)
    {
        for (string? up = Above(path); up is not null; up = Above(up)) if (up == folder) return true;
        return false;
    }

    private bool IsTicked(ContentEntry entry)
    {
        for (string? path = entry.Path; path is not null; path = Above(path)) if (ticked.ContainsKey(path)) return true;
        return false;
    }

    /// <summary>The person changed ticks in the open folder.</summary>
    private void Follow()
    {
        if (showing || !known.TryGetValue(Folder, out var all)) return;
        var now = list.Ticked.ToHashSet(StringComparer.Ordinal);
        ContentEntry[] shown = [.. list.Items.Select(line => line.Entry)];
        // Without a tick on one part, the folders above no longer stand for everything inside. Their other parts do.
        if (shown.Any(entry => !now.Contains(entry.Path)))
            foreach (var folder in way)
            {
                if (!ticked.Remove(folder.Path)) continue;
                foreach (var part in known.GetValueOrDefault(folder.Path) ?? []) ticked[part.Path] = part;
            }
        foreach (var entry in shown)
        {
            if (!now.Contains(entry.Path)) ticked.Remove(entry.Path);
            else if (!IsTicked(entry))
            {
                if (entry.IsFolder) foreach (string inside in ticked.Keys.Where(path => IsInside(path, entry.Path)).ToArray()) ticked.Remove(inside);
                ticked[entry.Path] = entry;
            }
        }
        // All parts of a folder are ticked: then the folder is, up to the first one.
        for (int i = way.Count - 1; i > 0; i--)
        {
            var parts = known.GetValueOrDefault(way[i].Path) ?? [];
            if (parts.Count == 0 || !parts.All(part => ticked.ContainsKey(part.Path))) break;
            foreach (var part in parts) ticked.Remove(part.Path);
            ticked[way[i].Path] = way[i];
        }
        foreach (var line in list.Items.Where(line => line.Inside > 0 && IsTicked(line.Entry)).ToArray()) list.Update(line with { Inside = 0 });
        Tell();
    }

    private void Tell()
    {
        Count();
        TickedChanged?.Invoke();
    }

    private void Count()
    {
        count.Text = CanTick ? Summary : "";
        clear.Visibility = ticked.Count > 0 && CanTick ? Visibility.Visible : Visibility.Hidden;
        foot.Visibility = CanTick ? Visibility.Visible : Visibility.Collapsed;
        Accessibility.Announce(count);
    }

    protected override Size MeasureOverride(Size available)
    {
        // Without an end all rows would exist at once.
        double high = double.IsInfinity(available.Height) ? page.Enough(available.Width + 2 * Across, 440) : available.Height;
        page.View = high + 2 * Along;
        return base.MeasureOverride(new Size(available.Width, high));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>
/// The folders from the first one to the open one. The last is where the person is, the others are buttons.
/// What does not fit in one line goes into a menu after the first one. For the keyboard it is one stop.
/// </summary>
internal sealed class PathBar : Panel
{
    private readonly Action<int> open;
    private readonly MenuButton more;
    private readonly List<UIElement> steps = [];
    private IReadOnlyList<string> names = [];
    private int hidden;

    public PathBar(Action<int> open)
    {
        this.open = open;
        more = new MenuButton(Lang.Say("content.between"), (Func<IEnumerable<Control>>)Hidden);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);
        AutomationProperties.SetName(this, Lang.Say("content.path"));
    }

    public void Show(IReadOnlyList<string> names)
    {
        bool held = IsKeyboardFocusWithin;
        this.names = names;
        Children.Clear();
        steps.Clear();
        for (int i = 0; i < names.Count; i++) steps.Add(Step(i));
        Children.Add(steps[0]);
        (more.Parent as DockPanel)?.Children.Clear();
        Children.Add(new DockPanel { Children = { Arrow(), more } });
        foreach (var step in steps.Skip(1)) Children.Add(step);
        // The list takes the keyboard when the folder is there. Until then it stays in this window.
        if (held) Accessibility.Rest(this);
    }

    private static Symbol Arrow() => new("chevronDown", 14)
    {
        Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(-90)
    };

    private UIElement Step(int at)
    {
        FrameworkElement part;
        if (at == names.Count - 1)
        {
            part = new TextBlock { Text = names[at], FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Trimmed.Explain((TextBlock)part);
        }
        else
        {
            var button = new Button { Content = new TextBlock { Text = names[at], TextTrimming = TextTrimming.CharacterEllipsis }, MaxWidth = 220 };
            button.SetResourceReference(StyleProperty, "Link");
            AutomationProperties.SetName(button, names[at]);
            button.Click += (_, _) => open(at);
            part = button;
        }
        if (at == 0) return part;
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var arrow = Arrow();
        arrow.SetResourceReference(Control.ForegroundProperty, "text-muted");
        row.Children.Add(arrow);
        row.Children.Add(part);
        return row;
    }

    private IEnumerable<Control> Hidden()
    {
        for (int i = 1; i <= hidden; i++)
        {
            int at = i;
            yield return MenuButton.Item("folder", names[at], () => open(at));
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        if (steps.Count == 0) return default;
        var endless = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) child.Visibility = Visibility.Hidden;
            child.Measure(endless);
        }
        double all = steps.Sum(step => step.DesiredSize.Width);
        hidden = 0;
        while (hidden < steps.Count - 2 && all + (hidden > 0 ? InternalChildren[1].DesiredSize.Width : 0) > available.Width) all -= steps[++hidden].DesiredSize.Width;
        if (hidden > 0) all += InternalChildren[1].DesiredSize.Width;
        for (int i = 0; i < steps.Count; i++) steps[i].Visibility = i >= 1 && i <= hidden ? Visibility.Hidden : Visibility.Visible;
        InternalChildren[1].Visibility = hidden > 0 ? Visibility.Visible : Visibility.Hidden;
        // The last name gives way, and only without room. Measured again with exactly its own width it would lose letters to a rounding.
        if (all > available.Width) steps[^1].Measure(new Size(Math.Max(0, steps[^1].DesiredSize.Width - (all - available.Width)), double.PositiveInfinity));
        return new Size(Math.Min(all, available.Width), InternalChildren.Cast<UIElement>().Max(child => child.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        double left = 0;
        foreach (UIElement child in InternalChildren)
        {
            double room = Math.Max(0, size.Width - left);
            double width = child.Visibility != Visibility.Visible ? 0 : child == steps[^1] ? room : Math.Min(child.DesiredSize.Width, room);
            child.Arrange(new Rect(left, 0, width, size.Height));
            left += width;
        }
        return size;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
