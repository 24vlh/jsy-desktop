using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// What can be done with the ticked records of a list, in a line of its own at the lower edge of the page: "5 keys selected, 2 not shown", a button that shows only these, "Clear", and the commands.
/// It is there only while something is ticked. The search and the filters stay in use meanwhile, so a person can tick, search for the next record and tick that too.
/// <see cref="RecordList{T}.SelectionBar"/> makes it, and <see cref="ListPage.Selection"/> takes it. It counts by itself.
/// A list of another kind, for example pictures beside each other, gives it an <see cref="ITickedRecords"/> and gets the same line.
/// </summary>
public sealed class SelectionBar : Border
{
    /// <summary>More commands than this go into a menu.</summary>
    private const int Most = 3;
    private readonly ITickedRecords records;
    private readonly Func<int, string> words;
    private readonly TextBlock text = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    // What is done with the ticked records reaches the hidden ones too, so their number is a warning, with its sign and not only by its colour.
    private readonly StateLabel away = new("", State.Caution);
    private readonly Only only;
    // Ticks often come one after the other. Only the last number is read.
    private readonly DispatcherTimer rest = Clocks.New(TimeSpan.FromMilliseconds(500));

    internal SelectionBar(ListBody body, Func<int, string> words, Command[] commands) : this(new OfList(body), words, commands) { }

    /// <param name="records">The list whose ticks it counts. For a <see cref="RecordList{T}"/> use <see cref="RecordList{T}.SelectionBar"/>.</param>
    /// <param name="words">The words for a number of records, for example "3 pictures selected". Hidden ones count too.</param>
    /// <param name="commands">What can be done with all ticked records, the most usual first. Up to three are buttons. Of more than three the first two are buttons and the others stand in a menu.</param>
    public SelectionBar(ITickedRecords records, Func<int, string> words, params Command[] commands)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(commands);
        (this.records, this.words) = (records, words);
        SetResourceReference(BackgroundProperty, "raised");
        SetResourceReference(BorderBrushProperty, "border-strong");
        (BorderThickness, CornerRadius, Padding, Visibility) = (new Thickness(1), new CornerRadius(12), new Thickness(12, 7, 8, 7), Visibility.Collapsed);
        text.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        only = new Only(records);
        var clear = new Command(Lang.Say("list.clear"), records.Clear).Button(Look.Quiet);
        AutomationProperties.SetName(clear, Lang.Say("list.clearTicks"));
        bool menu = commands.Length > Most;
        UIElement[] buttons = [.. commands.Take(menu ? Most - 1 : Most).Select(command => command.Button(command.IsDanger ? Look.Danger : Look.Usual))];
        var acts = new Cluster([.. buttons, menu ? new MenuButton(Lang.Say("list.moreActs"), () => commands.Skip(Most - 1)) { Content = Lang.Say("list.more") } : null]) { HorizontalAlignment = HorizontalAlignment.Right };
        // What changes the choice stays together, also in the next line of a narrow window.
        Child = new Ends(new Cluster(text, away, new Cluster(only, clear)), acts);
        rest.Tick += (_, _) =>
        {
            rest.Stop();
            if (IsVisible) Accessibility.Announce(text);
        };
        records.Changed += Count;
        Count();
    }

    /// <summary>All ticked records.</summary>
    public int Ticked { get; private set; }

    /// <summary>Those among them that the search or a filter hides now.</summary>
    public int Away { get; private set; }

    /// <summary>The page has another place for the keyboard, for example when the list itself is not there.</summary>
    internal event Action? Left;

    private void Count()
    {
        int ticked = records.Ticked, hidden = records.TickedAway;
        bool news = ticked != Ticked || hidden != Away;
        (Ticked, Away) = (ticked, hidden);
        only.Show(hidden > 0 || records.ShowsOthers);
        if (ticked > 0 && news)
        {
            text.Text = words(ticked);
            away.Label = hidden == 0 ? "" : Lang.Count("list.notShown", hidden);
            away.Visibility = hidden == 0 ? Visibility.Collapsed : Visibility.Visible;
            string both = hidden == 0 ? text.Text : $"{text.Text}, {away.Label}";
            AutomationProperties.SetName(text, both);
            AutomationProperties.SetName(this, both);
            // What the person ticks is read by the row itself. The number follows when they rest.
            rest.Stop();
            rest.Start();
        }
        bool shows = ticked > 0;
        if (shows == (Visibility == Visibility.Visible)) return;
        bool held = IsKeyboardFocusWithin;
        Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        if (shows)
        {
            Motion.Fade(this);
            // The list has less room from now on. The row that was ticked must not go behind its edge.
            if (IsLoaded) Dispatcher.BeginInvoke(records.KeepInView, DispatcherPriority.Loaded);
            return;
        }
        rest.Stop();
        if (held && !records.TakeKeyboard()) Left?.Invoke();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.ToolBar);

    /// <summary>The list shows only the ticked records while this is on. Its words stay the same, because a screen reader says whether it is on.</summary>
    private sealed class Only : ChipButton
    {
        private readonly ITickedRecords records;

        public Only(ITickedRecords records)
        {
            this.records = records;
            Content = new TextBlock { Text = Lang.Say("list.onlyTicked"), LineHeight = 20, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            records.Changed += Draw;
            Draw();
        }

        /// <param name="useful">It would change what shows.</param>
        public void Show(bool useful) => Visibility = useful || records.ShowsOnlyTicked ? Visibility.Visible : Visibility.Collapsed;

        private void Draw() => Draw(records.ShowsOnlyTicked);

        // Not the click: a screen reader turns it on and off without one.
        protected override void OnToggle() => records.ShowOnlyTicked(!records.ShowsOnlyTicked);
    }

    /// <summary>The ticks of a <see cref="RecordList{T}"/>.</summary>
    private sealed class OfList(ListBody body) : ITickedRecords
    {
        public int Ticked => body.Ticked.Count();
        public int TickedAway => body.Away.Count(entry => entry.IsTicked);
        public bool ShowsOthers => body.Records.Any(entry => !entry.IsTicked);
        public bool ShowsOnlyTicked => body.IsOnly;

        public event Action? Changed
        {
            add
            {
                body.TicksChanged += value;
                body.Taken += value;
                body.OnlyChanged += value;
            }
            remove
            {
                body.TicksChanged -= value;
                body.Taken -= value;
                body.OnlyChanged -= value;
            }
        }

        public void ShowOnlyTicked(bool on) => body.ShowOnly(on);
        public void Clear() => body.Tick(static _ => false, away: true);
        public void KeepInView() => body.KeepInView();
        public bool TakeKeyboard() => body.FocusInView();
    }
}

/// <summary>
/// What a <see cref="SelectionBar"/> has to know of a list in which a person ticks records. <see cref="RecordList{T}"/> has all of it. Only a list of another kind, for example pictures beside each other, gives it by itself.
/// Records that a search or a filter hides keep their ticks, so nothing is done with less than the person chose, and the line says how many of them do not show.
/// </summary>
public interface ITickedRecords
{
    /// <summary>All ticked records, also those that do not show.</summary>
    int Ticked { get; }

    /// <summary>The ticked ones among those that the search or a filter hides.</summary>
    int TickedAway { get; }

    /// <summary>A record without a tick shows now, so showing only the ticked ones would change something.</summary>
    bool ShowsOthers { get; }

    /// <summary>The list shows only the ticked records, whatever the search says.</summary>
    bool ShowsOnlyTicked { get; }

    /// <summary>One of the answers above is another one now.</summary>
    event Action? Changed;

    /// <summary>Show only the ticked records, or again what the search lets through.</summary>
    void ShowOnlyTicked(bool on);

    /// <summary>Take all ticks away, also those of hidden records.</summary>
    void Clear();

    /// <summary>The line takes some room from the list. Scroll so that the record with the keyboard still shows.</summary>
    void KeepInView() { }

    /// <summary>The line goes while it has the keyboard. Take it, best on the record where the person was. False when nothing here can.</summary>
    bool TakeKeyboard() => false;
}
