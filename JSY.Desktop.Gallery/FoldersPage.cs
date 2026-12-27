using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>Sample folders in a list, with details, a form, running work, Undo and a question. No file is read or copied.</summary>
public sealed class FoldersPage
{
    private enum Backup { Never, Done, Old, Failed }

    /// <param name="Now">The state of the backup that runs, so the row changes with it.</param>
    /// <param name="More">What the row has no room for. It comes with the pointer and the keyboard.</param>
    /// <param name="InPanel">The panel shows this folder. Then the button that stops its backup is there and not in the row.</param>
    private sealed record Folder(string Id, string Name, string Place, int Files, Backup State, string Note = "", string Mark = "", string More = "", JobState? Now = null, bool InPanel = false);

    private readonly List<Folder> folders =
    [
        new("projects", Lang.Say("Projects"), Lang.Say(@"D:\Work\Projects"), 1284, Backup.Done, Lang.When(DateTime.Today.Add(new(8, 10, 0)), alone: true), Lang.Say("Default")),
        new("photos", Lang.Say("Photos"), Lang.Say(@"D:\Pictures"), 9310, Backup.Done, Lang.FromNow(DateTime.Now.AddDays(-3), alone: true)),
        new("invoices", Lang.Say("Invoices"), Lang.Say(@"D:\Work\Invoices"), 212, Backup.Old, Lang.Count("{0} weeks ago", 9)),
        new("music", Lang.Say("Music"), Lang.Say(@"E:\Music"), 4021, Backup.Never),
        new("sketches", Lang.Say("Sketches and drafts for the new studio building"), Lang.Say(@"D:\Work\Studio\Building\Sketches and drafts"), 96, Backup.Failed, Lang.Say("The drive was full"), More: Lang.Say("The backup needs {0}, and {1} was free.", Lang.Size(3.2 * (1 << 30)), Lang.Size(1.1 * (1 << 30)))),
        new("letters", Lang.Say("Letters"), Lang.Say(@"D:\Letters"), 58, Backup.Done, Lang.When(DateTime.Today.AddHours(-6), alone: true))
    ];
    private readonly AppShell shell;
    private readonly RecordList<Folder> list = new(Lang.Say("Folders"), folder => folder.Id, folder => folder.Name) { CanTick = true, TickAllText = Lang.Say("Select all folders") };
    private readonly SearchField search = new(Lang.Say("Find a folder"));
    private readonly Command add, backUpAll, removeAll;

    // Both panels are made when somebody opens them for the first time, so the window shows sooner.
    private FolderDetails? details;
    private FolderForm? form;
    private string? shown;

    public FoldersPage(AppShell shell)
    {
        this.shell = shell;
        add = new Command(Lang.Say("Add a folder…"), () => { shell.Open(form ??= new FolderForm(Add)); }, "newFolder", "Ctrl+N");
        backUpAll = new Command(Lang.Say("Back up"), () =>
        {
            foreach (string id in list.Ticked) Start(id);
            list.SetTicked([]);
        });
        removeAll = new Command(Lang.Say("Remove from the list"), () => RemoveTicked());
        search.TextChanged += (_, _) => Refresh();
        Fields.OnEnter(search, () =>
        {
            if (list.Items.Count == 0) return false;
            Open(list.Items[0], true);
            return true;
        });

        list.AddColumn(Lang.Say("Folder"), folder => new RecordTitle("folder"), (cell, folder) =>
        {
            (cell.Title, cell.Detail, cell.Mark) = (folder.Name, Lang.Say(folder.Place[0] == 'D' ? "on Studio" : "on Archive"), folder.Mark);
            cell.SetLink(folder.Place, () => shell.Tell(Outcome.Information, Lang.Say("Example only. An application would open {0}.", folder.Place)), Lang.Say("Open {0}", folder.Place));
        }).SortBy(folder => folder.Name).Width = 1.4;
        var files = list.AddNumber(Lang.Say("Files"), folder => folder.Files.ToString("N0", Lang.Culture), muted: true).SortBy(folder => folder.Files);
        files.FitTo("999,999");
        files.StackBelow = 620;
        list.AddColumn(Lang.Say("Backup"), folder => new RowState(), (cell, folder) =>
        {
            Show(cell, folder);
            cell.Follow(shell.Jobs.Find(folder.Id), Lang.Say("Saving"), canStop: !folder.InPanel);
        }).SortBy(folder => folder.State);
        // One press on what most people want here. A folder that is saved needs nothing, and a running backup shows in its own column.
        string save = Lang.Say("Back up now");
        list.AddStep(folder => folder.State == Backup.Done || shell.Jobs.IsHeld(folder.Id) ? null : new NextStep(save, () => Start(folder.Id)), save).HideBelow = 620;
        list.Hint = folder => folder.More;
        list.AddMenu(folder => Lang.Say("More for {0}", folder.Name), Actions);
        list.Chosen += folder => Open(folder, false);
        list.Activated += folder => Open(folder, true);
        list.Empty = new EmptyPage("search", Lang.Say("No folder has this name"), "", new Command(Lang.Say("Clear the search"), search.Clear).Button());

        Command many = null!;
        many = new Command(Lang.Say("Try 1,000 folders"), () =>
        {
            if (folders.RemoveAll(folder => folder.Id.StartsWith('#')) == 0)
                folders.AddRange(Enumerable.Range(1, 1000 - folders.Count).Select(n => new Folder("#" + n, Lang.Say("Sample folder {0:000}", n), Lang.Say(@"E:\Samples\{0:000}", n), n * 7 % 990, (Backup)(n % 4), n % 4 == 0 ? "" : Lang.FromNow(DateTime.Now.AddDays(-(n % 27 + 2))))));
            many.Words = Lang.Say(folders.Count == 1000 ? "Show only a few" : "Try 1,000 folders");
            Refresh();
        });
        Page = new ListPage(list)
        {
            Tools = new Ends(search, add.Button(Look.Main)), FootAction = many.Button(Look.Link),
            Selection = list.SelectionBar(count => Lang.Count("{0} folders selected", count), backUpAll, removeAll)
        };

        shell.Jobs.StateChanged += Refresh;
        Refresh();
    }

    public ListPage Page { get; }

    /// <summary>What a shortcut of the page does.</summary>
    public IEnumerable<Command> Commands => [add];

    private static void Show(RowState cell, Folder folder)
    {
        (cell.State, cell.Label) = folder.State switch
        {
            Backup.Done => (State.Active, Lang.Say("Saved")),
            Backup.Old => (State.Caution, Lang.Say("Out of date")),
            Backup.Failed => (State.Error, Lang.Say("Not saved")),
            _ => (State.Inactive, Lang.Say("Never saved"))
        };
        cell.Detail = folder.State == Backup.Old ? Lang.Say("Saved {0}", folder.Note) : folder.Note;
    }

    /// <summary>The menu of a row. Its shortcuts work while the row has the keyboard.</summary>
    private IEnumerable<Command?> Actions(Folder folder)
    {
        yield return new Command(Lang.Say("Back up now"), () => Start(folder.Id), "backup", "Ctrl+B") { Off = shell.Jobs.IsHeld(folder.Id) ? Lang.Say("It is being saved already.") : null };
        yield return new Command(Lang.Say("Details"), () => Open(folder, true), "information");
        yield return null;
        yield return new Command(Lang.Say("Remove from the list"), () => Remove([folder.Id]), "delete", "Delete");
        yield return new Command(Lang.Say("Delete the backups…"), () => DeleteBackups(folder), "eraseDisk") { IsDanger = true, Off = folder.State == Backup.Never ? Lang.Say("There is no backup yet.") : null };
    }

    /// <summary>A new folder from the form, on top of the list.</summary>
    private void Add(string name, string place)
    {
        folders.Insert(0, new Folder(Guid.NewGuid().ToString(), name, place, 0, Backup.Never));
        shell.Tell(Outcome.Verified, Lang.Say("{0} was added.", name));
        Refresh();
    }

    private FolderDetails Details()
    {
        if (details is not null) return details;
        details = new FolderDetails(new Command(Lang.Say("Stop saving"), () => shell.Jobs.Find(shown!)?.Stop()), new Command(Lang.Say("Back up now"), () => Start(shown!)));
        details.Closed += (_, _) =>
        {
            shown = null;
            list.ChosenId = null;
            Refresh();
        };
        return details;
    }

    private void Open(Folder folder, bool enter)
    {
        string? before = shown;
        shown = folder.Id;
        if (!(enter ? shell.Open(Details()) : shell.Show(Details()))) shown = before;
        Refresh();
    }

    /// <summary>A backup is a job. The row, the panel and the taskbar follow it.</summary>
    private void Start(string id)
    {
        var folder = folders.First(folder => folder.Id == id);
        var job = new Job(Lang.Say("Back up {0}", folder.Name), async (job, stop) =>
        {
            int files = Math.Clamp(folder.Files, 60, 4000);
            for (int done = 0; done <= files; done += Math.Max(1, files / 60))
            {
                job.Report(done, files, "files");
                await Task.Delay(200, stop);
            }
        }) { StopWords = Lang.Say("Stop saving"), Records = [id] };
        job.Changed += () =>
        {
            if (job.IsActive) return;
            Change(id, now => job.State switch
            {
                JobState.Done => now with { State = Backup.Done, Note = Lang.Say("Just now"), More = "" },
                JobState.Stopped => now with { State = Backup.Failed, Note = Lang.Say("Stopped before the end"), More = "" },
                _ => now with { State = Backup.Failed, Note = job.Problem, More = "" }
            });
        };
        shell.Jobs.Start(job);
    }

    private void Change(string id, Func<Folder, Folder> next)
    {
        int at = folders.FindIndex(folder => folder.Id == id);
        if (at < 0) return;
        folders[at] = next(folders[at]);
        Refresh();
    }

    /// <summary>This can be undone, so nothing is asked.</summary>
    private void Remove(IReadOnlyCollection<string> ids)
    {
        var before = folders.ToArray();
        var gone = folders.Where(folder => ids.Contains(folder.Id)).ToArray();
        folders.RemoveAll(gone.Contains);
        if (shown is not null && ids.Contains(shown)) shell.ClosePanel();
        list.SetTicked([]);
        shell.Tell(Outcome.Information, gone.Length == 1 ? Lang.Say("{0} is off the list. Its backups stay.", gone[0].Name) : Lang.Count("{0} folders are off the list. Their backups stay.", gone.Length), new Command(Lang.Say("Undo"), () =>
        {
            folders.Clear();
            folders.AddRange(before);
            Refresh();
        }));
        Refresh();
    }

    /// <summary>
    /// What the person sees goes at once, and Undo brings it back. When a search hides some of the ticked folders, the question names both numbers first.
    /// It acts on the folders that were ticked when it asked.
    /// </summary>
    private async Task RemoveTicked()
    {
        string[] ids = [.. list.Ticked];
        int hidden = list.TickedAway;
        if (hidden > 0 && !await shell.Ask(new ConfirmPanel(Lang.Count("Remove {0} folders from the list?", ids.Length), Lang.Say("Remove from the list"),
            Lang.Say("The backups stay, and Undo brings the folders back."), danger: false).NotShown(hidden, ids.Length))) return;
        Remove(ids);
    }

    /// <summary>This can't be undone, so the person sees first what goes and what stays.</summary>
    private async Task DeleteBackups(Folder folder)
    {
        var question = new ConfirmPanel(Lang.Say("Delete the backups of {0}?", folder.Name), Lang.Say("Delete the backups"), Lang.Say("They will be deleted from the drive, and nobody can bring them back."))
            .Goes(Lang.Say("3 backups, {0}", Lang.Size(12.4 * (1 << 30)))).Stays(Lang.Count("The folder {1} with {0:N0} files", folder.Files, folder.Place)).Type(folder.Name);
        if (!await shell.Ask(question)) return;
        Change(folder.Id, now => now with { State = Backup.Never, Note = "", More = "" });
        shell.Tell(Outcome.Verified, Lang.Say("The backups of {0} are deleted.", folder.Name));
    }

    /// <summary>Give the list all folders and say which the search lets through. It changes only the rows that differ, and hidden folders keep their ticks.</summary>
    private void Refresh()
    {
        string wanted = search.Text.Trim();
        list.SetItems(folders.Select(folder => folder with { InPanel = folder.Id == shown, Now = shell.Jobs.Find(folder.Id)?.State }),
            folder => folder.Name.Contains(wanted, StringComparison.CurrentCultureIgnoreCase));
        Page.Foot = $"{Lang.Count("folders", folders.Count)}, {Lang.Count("files", folders.Sum(folder => (long)folder.Files))}";
        if (folders.Find(folder => folder.Id == shown) is not { } open) return;
        var panel = Details();
        (panel.Title, panel.Detail) = (open.Name, open.Place);
        var job = shell.Jobs.Find(open.Id);
        bool running = job is { IsActive: true };
        Show(panel.State, open);
        panel.State.Follow(job, Lang.Say("Saving"), canStop: false);
        (panel.Start.IsHidden, panel.Stop.IsHidden, panel.Stop.Off) = (running, !running, job?.State == JobState.Stopping ? Lang.Say("It is stopping.") : null);
        (panel.Location.Value, panel.Count.Value) = (open.Place, open.Files.ToString("N0", Lang.Culture));
        (panel.Last.Value, panel.Last.State) = open.State switch
        {
            Backup.Never => (Lang.Say("None"), State.Normal),
            Backup.Old => (open.Note, State.Caution),
            _ => (open.Note, State.Normal)
        };
        ShowEarlier(panel.Earlier, open);
    }

    /// <summary>Only another folder gives other lines. So a line keeps the keyboard while a backup runs.</summary>
    private void ShowEarlier(Stack earlier, Folder folder)
    {
        if (earlier.Tag is (string id, Backup now) && id == folder.Id && now == folder.State) return;
        earlier.Tag = (folder.Id, folder.State);
        earlier.Children.Clear();
        if (folder.State == Backup.Never) earlier.Children.Add(Words.Body(Lang.Say("There is no earlier backup."), muted: true));
        else
            foreach (string day in (string[])[Lang.Say("12 June 2026"), Lang.Say("5 June 2026"), Lang.Say("29 May 2026")])
            {
                var restore = new Command(Lang.Say("Restore…"), () => shell.Tell(Outcome.Information, Lang.Say("Example only. Nothing was restored from {0}.", day))).Button(Look.Link);
                AutomationProperties.SetName(restore, Lang.Say("Restore from {0}", day));
                earlier.Children.Add(new PanelLine("backup", day, Lang.Count("files", folder.Files), restore));
            }
    }
}

/// <summary>The facts of the folder that the person chose, its running backup and its earlier ones.</summary>
internal sealed class FolderDetails : SidePanel
{
    public FolderDetails(Command stop, Command start)
    {
        (Stop, Start, CloseText, BackText) = (stop, start, Lang.Say("Close details"), Lang.Say("Back to folders"));
        AutomationProperties.SetLiveSetting(State, AutomationLiveSetting.Polite);
        var tabs = new TabControl();
        AutomationProperties.SetName(tabs, Lang.Say("About this folder"));
        tabs.Items.Add(new TabItem { Header = Lang.Say("Details"), Content = new Stack(Location, Count, Last, Words.Small(Lang.Say("Sample data. Nothing on this computer is read."))) });
        tabs.Items.Add(new TabItem { Header = Lang.Say("Earlier backups"), Content = Earlier });
        Body = new Stack(State, tabs);
        SetCommands(stop, start);
    }

    public Command Stop { get; }
    public Command Start { get; }
    public RowState State { get; } = new();
    public Fact Location { get; } = new(Lang.Say("Location")) { CanCopy = true };
    public Fact Count { get; } = new(Lang.Say("Files"));
    public Fact Last { get; } = new(Lang.Say("Last backup"));
    public Stack Earlier { get; } = new();
}

/// <summary>The form for a new folder. The panel stays, so what was typed is still there after leaving and coming back. Only the password goes.</summary>
internal sealed class FolderForm : SidePanel
{
    private readonly TextBox place = new(), name = new();
    private readonly PasswordBox password = new();
    private readonly Field placeField, nameField;

    /// <param name="add">Gets the name and the folder when both are there.</param>
    public FolderForm(Action<string, string> add)
    {
        (Title, CloseText, BackText) = (Lang.Say("Add a folder"), Lang.Say("Close form"), Lang.Say("Back to folders"));
        placeField = new Field(Lang.Say("_Folder"), place);
        nameField = new Field(Lang.Say("_Name"), name, Lang.Say("The name in the list. The folder keeps its own."));
        var choose = new Command(Lang.Say("Choose a folder"), () => Take(Lang.Say(@"D:\Work\Reports"))).Button();
        var drop = new DropArea(Lang.Say("Drop a folder here"), Lang.Say("Only its name is used."), choose) { Surface = this, Accepts = paths => paths.Count == 1 };
        drop.Dropped += paths => Take(paths[0]);
        Body = new Stack(drop, placeField, nameField, new Field(Lang.Say("_Password for the backup"), password));
        SetCommands(new Command(Lang.Say("Cancel"), Done), new Command(Lang.Say("Add folder"), () =>
        {
            placeField.Error = place.Text.Trim().Length == 0 ? Lang.Say("Choose a folder or enter its path.") : "";
            nameField.Error = name.Text.Trim().Length == 0 ? Lang.Say("Enter a name.") : "";
            if ((placeField.Error.Length > 0 ? place : nameField.Error.Length > 0 ? name : null) is { } first)
            {
                first.Focus();
                return;
            }
            add(name.Text.Trim(), place.Text.Trim());
            Done();
        }));
        Closed += (_, _) => password.Clear();
    }

    private void Take(string path)
    {
        place.Text = path;
        if (name.Text.Length == 0) name.Text = Path.GetFileName(path.TrimEnd('\\'));
    }

    private void Done()
    {
        AppShell.Current?.ClosePanel();
        name.Clear();
        place.Clear();
        placeField.Error = nameField.Error = "";
    }
}
