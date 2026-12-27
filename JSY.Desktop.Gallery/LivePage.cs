using System.Windows.Controls;
using System.Windows.Threading;
using Jsy.Desktop;

namespace Gallery;

/// <summary>
/// A list that changes every second, as in a program that watches something. Records change, come and go, and the keyboard, the chosen row, the ticks, the order, the search and the filters stay where the person left them.
/// The computers are made up. The page rests while nobody sees it.
/// </summary>
public sealed class LivePage
{
    private enum Health { Ready, Busy, Silent }

    private sealed record Computer(string Id, string Name, string Place, Health State, int Load, double Sent, DateTime Seen, bool IsGuest);

    private const double Megabyte = 1 << 20;
    private readonly AppShell shell;
    // The same changes in the same order every time, so two people who compare what they see look at the same thing.
    private readonly Random chance = new(7);
    private readonly List<Computer> all = [];
    private readonly RecordList<Computer> list = new(Lang.Say("Computers"), each => each.Id, each => each.Name) { CanTick = true, TickAllText = Lang.Say("Select all computers") };
    private readonly SearchField search = new(Lang.Say("Find a computer"));
    private readonly Filter busy, silent;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly CheckBox runs;
    private readonly Command restart, forget;
    private readonly RowState state = new();
    private readonly Fact load = new(Lang.Say("Load (amount)"), ""), sent = new(Lang.Say("Sent"), ""), seen = new(Lang.Say("Last answer"), ""), place = new(Lang.Say("Room"), "");
    private readonly SidePanel panel;
    private int updates, guests;
    private string? shown;

    public LivePage(AppShell shell)
    {
        this.shell = shell;
        foreach (string name in (string[])["archive", "build", "camera", "mail", "media", "office", "print", "scanner", "studio", "workshop"])
            all.Add(new Computer(name, name + ".example", Lang.Say(all.Count % 3 == 0 ? "Studio" : "Office"), all.Count == 7 ? Health.Silent : Health.Ready, 6 + all.Count * 5, all.Count * 38 * Megabyte, DateTime.Now, false));

        busy = new Filter(Lang.Say("Busy"), () => Found.Count(each => each.State == Health.Busy), State.Caution);
        silent = new Filter(Lang.Say("No answer"), () => Found.Count(each => each.State == Health.Silent), State.Error);
        var filters = new FilterBar(busy, silent);
        filters.Changed += Refresh;
        search.TextChanged += (_, _) => Refresh();

        list.AddColumn(Lang.Say("Computer"), _ => new RecordTitle("server"), (cell, each) => (cell.Title, cell.Detail) = (each.Name, each.Place)).SortBy(each => each.Name);
        list.AddColumn(Lang.Say("State"), _ => new RowState(), (cell, each) => Show(cell, each)).SortBy(each => each.State);
        var loads = list.AddNumber(Lang.Say("Load (amount)"), each => Percent(each.Load)).SortBy(each => each.Load);
        var amounts = list.AddNumber(Lang.Say("Sent"), each => Lang.Size(each.Sent), muted: true).SortBy(each => each.Sent);
        var times = list.AddText(Lang.Say("Last answer"), each => Time(each.Seen), muted: true).SortBy(each => each.Seen);
        loads.FitTo("100 %");
        amounts.FitTo("9,999 MB");
        times.FitTo("00:00:00");
        // Without room for the columns the values stand below the row. What a person watches must not go away.
        (loads.StackBelow, amounts.StackBelow, times.StackBelow) = (680, 680, 680);
        list.AddActions(
            new RowAction<Computer>("retry", Lang.Say("Ask now"), async each => { await Task.Delay(1200); Change(each.Id, one => one with { State = Health.Ready, Load = 12, Seen = DateTime.Now }); }),
            new RowAction<Computer>("openFolder", Lang.Say("Open the shared folder"), each => Example(Lang.Say("Open the shared folder"), [each])) { Off = each => each.State == Health.Silent ? Lang.Say("The computer does not answer.") : null }).HideBelow = 460;
        list.AddMenu(each => Lang.Say("More for {0}", each.Name), each => (IEnumerable<Command?>)
        [
            new Command(Lang.Say("Details"), () => Open(each, true), "information"),
            new Command(Lang.Say("Restart"), () => Example(Lang.Say("Restart"), [each]), "restart")
        ]);
        list.Chosen += each => Open(each, false);
        list.Activated += each => Open(each, true);
        list.Empty = new EmptyPage("search", Lang.Say("No computer fits"), Lang.Say("Another update can bring one, or change the search and the filters."));

        restart = new Command(Lang.Say("Restart"), () => Example(Lang.Say("Restart"), Ticked), "restart");
        forget = new Command(Lang.Say("Remove from the list"), async () =>
        {
            var gone = Ticked;
            // The rows go on changing behind the question. It reaches the computers that were ticked when it asked, and no others.
            int hidden = list.TickedAway;
            if (hidden > 0 && !await shell.Ask(new ConfirmPanel(Lang.Count("Remove {0} computers from the list?", gone.Length), Lang.Say("Remove from the list"),
                Lang.Say("Only this example changes, no computer."), danger: false).NotShown(hidden, gone.Length))) return;
            var ids = gone.Select(each => each.Id).ToHashSet();
            all.RemoveAll(each => ids.Contains(each.Id));
            Example(Lang.Say("Remove from the list"), gone);
            Refresh();
        });

        panel = new SidePanel { CloseText = Lang.Say("Close details"), Body = new Stack(state, new FactGrid(load, sent, seen, place)) };
        panel.Closed += (_, _) =>
        {
            shown = null;
            list.ChosenId = null;
        };

        runs = Choice.Switch(Lang.Say("Update every second"));
        runs.IsChecked = true;
        runs.Checked += (_, _) => Run();
        runs.Unchecked += (_, _) => Run();
        var once = new Command(Lang.Say("Update once"), Update, "refresh");
        clock.Tick += (_, _) => Update();
        Page = new ListPage(list)
        {
            Tools = new Ends(search, new Cluster(runs, once.Button())), Filters = filters,
            Selection = list.SelectionBar(count => Lang.Count("{0} computers selected", count), restart, forget)
        };
        Page.IsVisibleChanged += (_, _) => Run();
        Refresh();
    }

    public ListPage Page { get; }

    private Computer[] Ticked => [.. list.Ticked.Select(id => all.Find(each => each.Id == id)).OfType<Computer>()];
    private IEnumerable<Computer> Found => all.Where(each => search.Finds(each.Name, each.Place));

    private void Run() => clock.IsEnabled = Page.IsVisible && runs.IsChecked == true;

    /// <summary>What a second can bring: three computers change, now and then a new one comes and an old guest goes.</summary>
    private void Update()
    {
        updates++;
        for (int i = 0; i < 3; i++)
        {
            int at = chance.Next(all.Count), now = chance.Next(1, 100);
            var next = now > 94 ? Health.Silent : now > 70 ? Health.Busy : Health.Ready;
            all[at] = all[at] with { State = next, Load = next == Health.Silent ? 0 : now, Sent = all[at].Sent + now * Megabyte / 4, Seen = next == Health.Silent ? all[at].Seen : DateTime.Now };
        }
        if (updates % 4 == 0) all.Add(new Computer("guest" + ++guests, $"guest-{guests:00}.example", Lang.Say("Guests"), Health.Ready, chance.Next(5, 60), 0, DateTime.Now, true));
        if (updates % 6 == 0 && all.Find(each => each.IsGuest) is { } oldest) all.Remove(oldest);
        Refresh();
    }

    private void Change(string id, Func<Computer, Computer> change)
    {
        int at = all.FindIndex(each => each.Id == id);
        if (at < 0) return;
        all[at] = change(all[at]);
        Refresh();
    }

    private void Refresh()
    {
        bool filtered = Page?.Filters is { IsFiltering: true };
        list.SetItems(all, each => search.Finds(each.Name, each.Place) && (!filtered || busy.IsOn && each.State == Health.Busy || silent.IsOn && each.State == Health.Silent));
        if (Page is null) return;
        Page.Filters!.Refresh();
        Page.Foot = Lang.Count("{0} computers, update {1}", all.Count, updates);
        if (shown is null) return;
        if (all.Find(each => each.Id == shown) is { } open)
        {
            Show(state, open);
            (load.Value, sent.Value, seen.Value, place.Value) = (Percent(open.Load), Lang.Size(open.Sent), Time(open.Seen), open.Place);
        }
        // The panel keeps what it knew last. A person who reads it is not left with an empty place.
        else (state.State, state.Label, state.Detail) = (State.Inactive, Lang.Say("No longer there"), Lang.Say("These are its last values."));
    }

    private static void Show(RowState cell, Computer each) => (cell.State, cell.Label, cell.Detail) = each.State switch
    {
        Health.Busy => (State.Caution, Lang.Say("Busy"), ""),
        Health.Silent => (State.Error, Lang.Say("No answer"), ""),
        _ => (State.Active, Lang.Say("Ready"), "")
    };

    private void Open(Computer each, bool enter)
    {
        string? before = shown;
        shown = each.Id;
        (panel.Title, panel.Detail) = (each.Name, each.Place);
        if (!(enter ? shell.Open(panel) : shell.Show(panel))) shown = before;
        Refresh();
    }

    /// <summary>Nothing happens to a computer. The words name exactly those that the action would have reached.</summary>
    private void Example(string action, Computer[] which) => shell.Tell(Outcome.Information, Lang.Say("{0} · Example only. It would reach: {1}.", action, string.Join(", ", which.Select(each => each.Name))));

    private static string Percent(int value) => Lang.Say("{0} %", value);
    private static string Time(DateTime time) => time.ToString("T", Lang.Culture);
}
