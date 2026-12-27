using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Jsy.Desktop;

public enum LogKind { Usual, Warning, Error }

/// <summary>One line of a <see cref="LogView"/>.</summary>
public sealed class LogLine(string text, LogKind kind = LogKind.Usual, DateTime? time = null)
{
    public string Text { get; } = text ?? throw new ArgumentNullException(nameof(text));
    public LogKind Kind { get; } = kind;
    public DateTime Time { get; } = time ?? DateTime.Now;

    /// <summary>Its place among all lines that ever came.</summary>
    internal long Number { get; set; }

    /// <summary>What a screen reader reads.</summary>
    public override string ToString() => Kind == LogKind.Usual ? Text : $"{Lang.Say(Kind == LogKind.Error ? "log.error" : "log.warning")} · {Text}";
}

/// <summary>
/// The log of some work, also a very long one: warnings and errors with a sign and a colour, a search with next and previous, only the problems, copy and save.
/// It follows the end until the person scrolls up or chooses a line. Whole lines can be chosen and copied, also with Shift, Ctrl+A and Ctrl+C.
/// Give it a height or a place that fills. For a few plain lines <see cref="OutputText"/> is enough.
/// </summary>
public sealed class LogView : Border
{
    private const double UsualHeight = 320, NarrowBelow = 480;
    private const int OneByOne = 100;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    private readonly LogLines all = new(), problems = new();
    private readonly LogList list = new();
    private readonly SearchField search = new(Lang.Say("log.find")) { Width = 220 };
    private readonly TextBlock found = Words.Small(""), count = Words.Small("");
    private readonly CheckBox only = Choice.Tick(Lang.Say("log.only"));
    private readonly Command previous, next, toEnd, save;
    private readonly BusyButton saveButton;
    private readonly DispatcherTimer pulse;

    private readonly Lock gate = new();
    private List<LogLine> waiting = [];
    private bool queued, following = true;
    private long written, dropped, flushed;

    private readonly List<LogLine> hits = [];
    private ScrollViewer? scroll;

    public LogView()
    {
        previous = new Command(Lang.Say("log.previous"), () => Go(-1), "chevronUp", "Shift+F3");
        next = new Command(Lang.Say("log.next"), () => Go(1), "chevronDown", "F3");
        toEnd = new Command(Lang.Say("log.end"), GoToEnd) { IsHidden = true };
        save = new Command(Lang.Say("log.save"), Save);
        var copy = new CopyButton(Lang.Say("log.name"), Text, Lang.Say("log.copy"));
        BusyButton end = toEnd.Button(Look.Link);
        saveButton = save.Button(Look.Link);
        foreach (var button in (Button[])[end, saveButton]) Fact.SmallLink(button);
        pulse = new DispatcherTimer(Clocks.Late);
        pulse.Tick += (_, _) => Flush();

        list.ItemsSource = all;
        AutomationProperties.SetName(list, Lang.Say("log.name"));
        list.SelectionChanged += (_, _) => Say();
        list.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) => CopyChosen(), (_, e) => e.CanExecute = list.SelectedItems.Count > 0));
        list.ContextMenu = new ContextMenu
        {
            Items = { new MenuItem { Header = Lang.Say("copy.copy"), Command = ApplicationCommands.Copy }, new MenuItem { Header = Lang.Say("log.all"), Command = ApplicationCommands.SelectAll } }
        };
        list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Scrolled));
        AutomationProperties.SetLiveSetting(found, AutomationLiveSetting.Polite);
        found.VerticalAlignment = VerticalAlignment.Center;
        search.TextChanged += (_, _) => Seek();
        only.Checked += (_, _) => Choose();
        only.Unchecked += (_, _) => Choose();

        var tools = new Ends(new Cluster(search, previous.SymbolButton(), next.SymbolButton(), found), only);
        var foot = new Ends(count, new Cluster(end, copy, saveButton));
        var grid = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition(), new RowDefinition { Height = GridLength.Auto } }, Children = { tools, list, foot } };
        list.Margin = new Thickness(0, 8, 0, 6);
        Grid.SetRow(list, 1);
        Grid.SetRow(foot, 2);
        Child = grid;
        SizeChanged += (_, _) => Draw();
        Draw();
        Seek();
    }

    /// <summary>The log of a job, with the lines that it already has. It follows the job while it is in a window.</summary>
    public LogView(Job job) : this()
    {
        ArgumentNullException.ThrowIfNull(job);
        long seen = 0;
        void Take()
        {
            foreach (var line in job.LogAfter(ref seen)) Add(new LogLine(line.Text, line.IsError ? LogKind.Error : LogKind.Usual, line.Time));
        }
        Loaded += (_, _) =>
        {
            job.Changed -= Take;
            job.Changed += Take;
            Take();
        };
        Unloaded += (_, _) => job.Changed -= Take;
        FileName = job.Title + ".txt";
    }

    /// <summary>How many lines stay. When there are a tenth more, the oldest go. What the person reads stays in its place.</summary>
    public int LineLimit { get; set; } = 100000;

    /// <summary>Show the time before every line. A narrow view leaves it out, but the saved text has it.</summary>
    public bool HasTime { get; set { field = value; Draw(); } } = true;

    /// <summary>Offer to save the lines as a text file.</summary>
    public bool CanSave { get => !save.IsHidden; set => save.IsHidden = !value; }

    /// <summary>The name that the save window suggests.</summary>
    public string FileName { get; set; } = "log.txt";

    /// <summary>Show only warnings and errors.</summary>
    public bool OnlyProblems { get => only.IsChecked == true; set => only.IsChecked = value; }

    /// <summary>What to look for, as the person enters it in the search.</summary>
    public string Sought { get => search.Text; set => search.Text = value ?? ""; }

    /// <summary>All lines that are kept.</summary>
    public IReadOnlyList<LogLine> Lines => all;

    /// <summary>Add a line at the end, from any thread and as often as you like.</summary>
    public void AddLine(string text, LogKind kind = LogKind.Usual) => Add(new LogLine(text, kind));

    /// <summary>The same with a line of your own, for example with the time when it was written.</summary>
    public void Add(LogLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        lock (gate)
        {
            line.Number = ++written;
            waiting.Add(line);
            // A flood brings more than it may keep, so the first ones never show.
            if (LineLimit > 0 && waiting.Count > 2 * LineLimit) waiting.RemoveRange(0, waiting.Count - LineLimit);
            if (queued) return;
            queued = true;
        }
        Dispatcher.BeginInvoke(Soon, Clocks.Late);
    }

    public void Clear()
    {
        lock (gate) waiting.Clear();
        dropped = 0;
        all.Reset([]);
        problems.Reset([]);
        GoToEnd();
        Seek();
    }

    /// <summary>All kept lines as text.</summary>
    public string Text()
    {
        Flush();
        var text = new StringBuilder();
        foreach (var line in all) Write(text, line);
        return text.ToString();
    }

    private void Write(StringBuilder text, LogLine line)
    {
        if (HasTime) text.Append(line.Time.ToString("yyyy-MM-dd HH:mm:ss.fff  ", CultureInfo.InvariantCulture));
        if (line.Kind != LogKind.Usual) text.Append(Lang.Say(line.Kind == LogKind.Error ? "log.error" : "log.warning")).Append(": ");
        text.Append(line.Text).AppendLine();
    }

    /// <summary>At most ten times a second.</summary>
    private void Soon()
    {
        var left = Pause - TimeSpan.FromMilliseconds(Environment.TickCount64 - flushed);
        if (left <= TimeSpan.Zero) Flush();
        else
        {
            pulse.Interval = left;
            pulse.Start();
        }
    }

    private void Flush()
    {
        pulse.Stop();
        List<LogLine> lines;
        lock (gate)
        {
            queued = false;
            if (waiting.Count == 0) return;
            (lines, waiting) = (waiting, []);
        }
        bool held = list.IsKeyboardFocusWithin, follows = Follows;
        double place = scroll?.VerticalOffset ?? 0;
        List<LogLine> bad = lines.FindAll(line => line.Kind != LogKind.Usual);
        all.Add(lines, lines.Count <= OneByOne);
        if (bad.Count > 0) problems.Add(bad, bad.Count <= OneByOne);
        int gone = 0;
        long first = 0;
        if (LineLimit > 0 && all.Count > LineLimit + LineLimit / 10)
        {
            int extra = all.Count - LineLimit;
            first = all[extra].Number;
            dropped += extra;
            int old = problems.TakeWhile(line => line.Number < first).Count();
            all.Forget(extra);
            if (old > 0) problems.Forget(old);
            hits.RemoveAll(line => line.Number < first);
            gone = OnlyProblems ? old : extra;
        }
        hits.AddRange((OnlyProblems ? bad : lines).Where(line => line.Number >= first && Fits(line)));
        if (follows) scroll?.ScrollToEnd();
        else if (gone > 0) scroll?.ScrollToVerticalOffset(Math.Max(0, place - gone));
        if (held && !Accessibility.Holds(list)) list.Focus();
        flushed = Environment.TickCount64;
        Say();
    }

    /// <summary>A person who chose a line reads it.</summary>
    private bool Follows => following && list.SelectedItems.Count == 0;

    private void Scrolled(object sender, ScrollChangedEventArgs e)
    {
        scroll ??= e.OriginalSource as ScrollViewer;
        bool end = e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 1;
        if (e.ExtentHeightChange == 0 && e.VerticalChange != 0)
        {
            // Only the person moves up. Long lines can change how many fit at the same time.
            if (end || e.VerticalChange < 0) following = end;
            Say();
        }
        else if (Follows && !end) scroll?.ScrollToEnd();
    }

    /// <summary>Show the last line and follow the new ones again.</summary>
    public void GoToEnd()
    {
        following = true;
        list.UnselectAll();
        scroll?.ScrollToEnd();
        Say();
    }

    private void Choose()
    {
        var line = list.SelectedItem as LogLine;
        list.ItemsSource = OnlyProblems ? problems : all;
        Seek();
        // The line that the person found among the problems shows with everything around it.
        if (line is not null && list.Items.Contains(line)) Show(line);
        else GoToEnd();
    }

    private bool Fits(LogLine line) => Sought.Length > 0 && line.Text.Contains(Sought, StringComparison.CurrentCultureIgnoreCase);

    private void Seek()
    {
        hits.Clear();
        if (Sought.Length > 0) hits.AddRange((OnlyProblems ? problems : all).Where(Fits));
        Draw();
        Say();
        if (search.IsKeyboardFocusWithin) Accessibility.Announce(found);
    }

    /// <summary>To the next or the previous line that fits. After the last one comes the first.</summary>
    private void Go(int step)
    {
        if (hits.Count == 0) return;
        int now = Present;
        Show(hits[now >= 0 ? (now + step + hits.Count) % hits.Count : Beside(step)]);
        Accessibility.Announce(found);
    }

    /// <summary>The chosen line among those that fit, or -1.</summary>
    private int Present => list.SelectedItem is LogLine line ? hits.BinarySearch(line, LogLines.InOrder) is >= 0 and var at ? at : -1 : -1;

    /// <summary>The nearest one after or before the chosen line. Without a line the search begins with the last, which is the newest.</summary>
    private int Beside(int step)
    {
        if (list.SelectedItem is not LogLine line) return step > 0 ? 0 : hits.Count - 1;
        int after = ~hits.BinarySearch(line, LogLines.InOrder);
        return step > 0 ? after % hits.Count : (after - 1 + hits.Count) % hits.Count;
    }

    private void Show(LogLine line)
    {
        following = false;
        list.SelectedItem = line;
        list.ScrollIntoView(line);
    }

    private void Draw() => LogWords.SetLook(list, new LogLook(Sought, HasTime && (ActualWidth == 0 || ActualWidth >= NarrowBelow)));

    private void Say()
    {
        int now = Present;
        found.Text = Sought.Length == 0 ? "" : hits.Count == 0 ? Lang.Say("log.none") : now >= 0 ? Lang.Say("log.at", now + 1, hits.Count) : Lang.Count("log.found", hits.Count);
        found.Visibility = found.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        previous.IsHidden = next.IsHidden = Sought.Length == 0;
        previous.Off = next.Off = hits.Count == 0 ? Lang.Say("log.none") : null;
        string words = Lang.Count("log.lines", all.Count);
        if (problems.Count > 0) words += " · " + Lang.Count("log.problems", problems.Count);
        if (dropped > 0) words += " · " + Lang.Count("log.dropped", dropped);
        count.Text = words;
        Accessibility.Offer(only, on: problems.Count > 0 || OnlyProblems, shows: true);
        toEnd.IsHidden = Follows || all.Count == 0;
    }

    private void CopyChosen()
    {
        var text = new StringBuilder();
        // The list gives them in the order in which they were chosen.
        foreach (var line in list.SelectedItems.Cast<LogLine>().OrderBy(line => line.Number)) Write(text, line);
        try { Clipboard.SetDataObject(text.ToString(), true); }
        catch (ExternalException) { System.Media.SystemSounds.Beep.Play(); }
    }

    private async Task Save()
    {
        var window = new SaveFileDialog { FileName = string.Join("_", FileName.Split(Path.GetInvalidFileNameChars())), DefaultExt = ".txt", Filter = Lang.Say("log.file") + "|*.txt" };
        if (window.ShowDialog(Window.GetWindow(this)) != true) return;
        await File.WriteAllTextAsync(window.FileName, Text(), new UTF8Encoding(false));
    }

    /// <summary>In a place without an end, such as a page that scrolls, it would make every line at once.</summary>
    protected override Size MeasureOverride(Size available) =>
        base.MeasureOverride(double.IsInfinity(available.Height) ? new Size(available.Width, Math.Max(MinHeight, UsualHeight)) : available);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            search.Focus();
            search.SelectAll();
        }
        else if (previous.Fits(e) || e.Key == Key.Enter && search.IsKeyboardFocusWithin && Keyboard.Modifiers == ModifierKeys.Shift) Go(-1);
        else if (next.Fits(e) || e.Key == Key.Enter && search.IsKeyboardFocused && Keyboard.Modifiers == ModifierKeys.None) Go(1);
        else return;
        e.Handled = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}

/// <summary>The lines in their order. Many at once are one change for the list.</summary>
internal sealed class LogLines : ObservableCollection<LogLine>
{
    public static IComparer<LogLine> InOrder { get; } = Comparer<LogLine>.Create((a, b) => a.Number.CompareTo(b.Number));
    private List<LogLine> Kept => (List<LogLine>)Items;

    public void Add(List<LogLine> lines, bool oneByOne)
    {
        if (oneByOne)
        {
            foreach (var line in lines) Add(line);
            return;
        }
        Kept.AddRange(lines);
        Changed();
    }

    public void Forget(int first)
    {
        Kept.RemoveRange(0, first);
        Changed();
    }

    public void Reset(IEnumerable<LogLine> lines)
    {
        Kept.Clear();
        Kept.AddRange(lines);
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

/// <summary>A list that makes only the lines that show.</summary>
internal sealed class LogList : ListBox
{
    public LogList()
    {
        SetResourceReference(StyleProperty, typeof(ListBox));
        SelectionMode = SelectionMode.Extended;
        BorderThickness = new Thickness(1);
        ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(LogWords)) };
        ScrollViewer.SetCanContentScroll(this, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(this, true);
        VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Item);
        // Typing a letter would look through every line.
        IsTextSearchEnabled = false;
    }

    protected override DependencyObject GetContainerForItemOverride() =>
        new ListBoxItem { Padding = new Thickness(6, 1, 6, 1), HorizontalContentAlignment = HorizontalAlignment.Stretch };
}

internal sealed record LogLook(string Sought, bool HasTime);

/// <summary>What one row shows: the time, a sign and the text with the part that was sought.</summary>
internal sealed class LogWords : Grid
{
    /// <summary>Longer text makes a row that is slow to draw. A copy has all of it.</summary>
    private const int Longest = 2000;

    private static readonly DependencyProperty LookProperty = DependencyProperty.RegisterAttached("Look", typeof(LogLook), typeof(LogWords),
        new FrameworkPropertyMetadata(new LogLook("", true), FrameworkPropertyMetadataOptions.Inherits, (d, _) => (d as LogWords)?.Draw()));

    private readonly RunningText time = Make("text-muted"), text = Make("text");
    private readonly Symbol sign = new() { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };

    public LogWords()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        ColumnDefinitions.Add(new ColumnDefinition());
        time.Margin = new Thickness(0, 0, 10, 0);
        text.TextWrapping = TextWrapping.Wrap;
        SetColumn(sign, 1);
        SetColumn(text, 2);
        Children.Add(time);
        Children.Add(sign);
        Children.Add(text);
        DataContextChanged += (_, _) => Draw();
    }

    public static void SetLook(DependencyObject element, LogLook look)
    {
        if (!look.Equals(element.GetValue(LookProperty))) element.SetValue(LookProperty, look);
    }

    private static RunningText Make(string colour)
    {
        var block = new RunningText { FontFamily = EvenText.Font, FontSize = 14, LineHeight = 20, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        block.SetResourceReference(TextBlock.ForegroundProperty, colour);
        return block;
    }

    private void Draw()
    {
        // A row that is kept for later has no line.
        if (DataContext is not LogLine line) return;
        var look = (LogLook)GetValue(LookProperty);
        time.Text = line.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        time.Visibility = look.HasTime ? Visibility.Visible : Visibility.Collapsed;
        var state = line.Kind switch { LogKind.Error => State.Error, LogKind.Warning => State.Caution, _ => State.Normal };
        var (colour, glyph) = Tone.Of(state);
        sign.Visibility = state == State.Normal ? Visibility.Hidden : Visibility.Visible;
        sign.Glyph = glyph;
        sign.SetResourceReference(Control.ForegroundProperty, colour);
        text.SetResourceReference(TextBlock.ForegroundProperty, Tone.Words(state));
        string words = line.Text.Length > Longest ? line.Text[..Longest] + " …" : line.Text;
        int at = look.Sought.Length > 0 ? words.IndexOf(look.Sought, StringComparison.CurrentCultureIgnoreCase) : -1;
        if (at < 0)
        {
            text.Text = words;
            return;
        }
        text.Inlines.Clear();
        int from = 0;
        for (; at >= 0; at = words.IndexOf(look.Sought, from, StringComparison.CurrentCultureIgnoreCase))
        {
            // The language can find a text of another length, for example with a letter that is written with two signs.
            int length = Math.Min(look.Sought.Length, words.Length - at);
            if (at > from) text.Inlines.Add(new Run(RunningText.Hold(words[from..at])));
            text.Inlines.Add(new Run(words.Substring(at, length)) { FontWeight = FontWeights.SemiBold, TextDecorations = TextDecorations.Underline });
            from = at + length;
        }
        if (from < words.Length) text.Inlines.Add(new Run(RunningText.Hold(words[from..])));
    }
}
