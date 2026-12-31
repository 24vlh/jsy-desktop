using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace FolderGuard;

/// <summary>Keeps a copy of a few folders on a second drive. The first page says whether everything is safe.</summary>
public sealed class MainWindow : AppShell
{
    private readonly AppStarted app;
    private readonly IGuard guard;
    private readonly ResultHeader answer = new();
    private readonly RecordList<Kept> list = new(Lang.Say("Folders"), folder => folder.Id, folder => folder.Name);
    private readonly Meter room = new() { WarnAt = 0.95 };
    private readonly Timeline recent = new();
    private readonly Command save, room1, back, stop, rest, add, clear;
    private readonly SidePanel details = new();
    private Kept? shown;
    private bool showsAll;
    /// <summary>What was started together, so that the answer can speak about all of it.</summary>
    private Job[] round = [];
    /// <summary>What the answer says about the running work.</summary>
    private string heading = "";

    public MainWindow(AppStarted app, IGuard guard, bool first = false) : base("Folder Guard")
    {
        this.app = app;
        this.guard = guard;
        save = new Command(Lang.Say("Save now"), () => Save([.. guard.Folders]), "backup", "Ctrl+S");
        stop = new Command(Lang.Say("Stop saving"), StopAll, "stop");
        rest = new Command(Lang.Say("Save the rest"), () => Save([.. guard.Folders.Where(folder => round.Any(job => job.State == JobState.Stopped && job.Records.Contains(folder.Id)))]));
        room1 = new Command(Lang.Say("Make room…"), () => { Open(MakeRoom()); }, "freeSpace");
        clear = new Command(Lang.Say("Delete old copies…"), () => { Open(MakeRoom()); }) { IsHidden = true };
        back = new Command(Lang.Say("Get files back…"), () => { Open(GetBack()); }, "restore", "Ctrl+B");
        add = new Command(Lang.Say("Add a folder…"), () => { }, "add", "Ctrl+N");

        list.AddColumn(Lang.Say("Folder"), folder => new RecordTitle(folder.Glyph), (cell, folder) => (cell.Title, cell.Detail) = (folder.Name, folder.Place)).Width = 2;
        var size = list.AddNumber(Lang.Say("Size"), folder => Lang.Size(folder.Bytes), muted: true);
        size.FitTo("126.4 GB");
        size.HideBelow = 480;
        list.AddColumn(Lang.Say("Copy"), _ => new RowState(), Draw).Width = 1.3;
        list.AddMenu(folder => Lang.Say("More for {0}", folder.Name), folder =>
        [
            new(Lang.Say("Save this folder"), () => Save(folder), "backup"),
            new(Lang.Say("Get files back…"), () => { Open(GetBack(folder)); }, "restore"),
            new(Lang.Say("Open the folder"), () => { }, "openFolder"),
            null,
            new(Lang.Say("Stop keeping it safe…"), () => { }, "delete", "Delete") { IsDanger = true }
        ]);
        list.Chosen += folder => { if (Show(details)) Fill(folder, true); };
        list.Activated += folder => { if (Open(details)) Fill(folder, true); };

        var home = AddPage(Lang.Say("Folders"), () => new ContentPage(
            new Stack(answer, new Ends(Words.Heading(Lang.Say("Your folders")), add.Button(Look.Quiet, symbol: true)), list),
            new Stack(Words.Heading(Lang.Say("Room for copies")), DriveLine(), room, clear.Button(Look.Link), Words.Heading(Lang.Say("What happened")), recent)));
        home.HelpSubject = "start";
        foreach (var command in (Command[])[save, back, add]) home.Commands.Add(command);
        AddPage(Lang.Say("History"), () => new ContentPage(Past()));

        Help = () => new HelpSubjects(app.Options.From);
        SetCommands(Settings, back);
        Jobs.StateChanged += Refresh;
        Jobs.Changed += Tell;
        guard.Changed += () => Dispatcher.BeginInvoke(Refresh);
        Refresh();
        if (first) Front = FirstStart();
    }

    private PanelLine DriveLine() => new("usbDrive", $"{guard.Drive.Name} ({guard.Drive.Letter})", Lang.Say("Connected")) { DetailState = State.Active };

    private void Draw(RowState cell, Kept folder)
    {
        (cell.State, cell.Label, cell.Detail) = folder.State switch
        {
            CopyState.Saved => (State.Active, Lang.Say("Saved"), Lang.When(folder.Last!.Value, alone: true)),
            CopyState.Failed => (State.Error, Lang.Say("Not saved today"), Lang.Say("Last copy {0}", Lang.When(folder.Last!.Value))),
            _ => (State.Inactive, Lang.Say("Never saved"), "")
        };
        var job = Jobs.Find(folder.Id);
        cell.Follow(job is { IsActive: true } ? job : null, Lang.Say("Saving"), canStop: false);
    }

    private void Refresh()
    {
        list.SetItems(guard.Folders);
        foreach (var folder in guard.Folders) list.Update(folder);
        var drive = guard.Drive;
        (room.Share, room.Text) = ((double)drive.Used / drive.Bytes, Lang.Say("{0} free of {1}", Lang.Size(drive.Free), Lang.Size(drive.Bytes)));
        clear.IsHidden = drive.Used < 0.95 * drive.Bytes || guard.Missing > 0 || guard.Old.Count == 0;
        recent.Set(guard.History.Take(4).Select(Point).Prepend(new TimelinePoint(State.Normal, Lang.Say("Next copy"), Lang.When(guard.Next, alone: true)) { IsAhead = true }));
        Tell();
        if (shown is not null) Fill(guard.Folders.First(folder => folder.Id == shown.Id));
    }

    /// <summary>The first page answers one question: is everything safe?</summary>
    private void Tell()
    {
        var failed = guard.Folders.FirstOrDefault(folder => folder.State == CopyState.Failed);
        var stopped = round.Where(job => job.State == JobState.Stopped).ToArray();
        // Work ends in its own thread, so the list is read once. A second look can find it empty.
        var active = Jobs.Active;
        if (active.Count > 0)
        {
            var now = active.FirstOrDefault(job => job.State == JobState.Running) ?? active[0];
            bool isFirst = guard.Folders.Any(folder => folder.Last is null);
            string what = round.Length == 1 ? Lang.Say("Saving {0}", now.Title) : isFirst ? Lang.Say("Saving your folders for the first time") : Lang.Say("Saving your folders");
            // A second folder can join while the first one is copied. Then the heading is another one.
            if (answer.Answer != Answer.Running || heading != what) answer.Show(Answer.Running, heading = what, isFirst ? Lang.Say("You can go on working. Stopping loses nothing: the next copy goes on with what is missing.") : Lang.Say("You can go on working. Stopping loses nothing: a folder that isn't done keeps its copy from before."), null, stop);
            string share = Together(now.Percent is { } percent ? Lang.Percent(percent) : "", guard.Left);
            answer.Run(round.Length == 1 ? share : Lang.Count("{1} of {0} folders done. Now {2}", round.Length, round.Count(job => !job.IsActive), Together(now.Title, share)));
        }
        else if (stopped.Length > 0)
        {
            int done = round.Length - stopped.Length;
            string left = Join(stopped.Select(job => job.Title)), next = Lang.When(guard.Next);
            answer.Show(Answer.Partly, done == 0 ? Lang.Say("Stopped before a folder was done") : Lang.Count("Stopped. {1} of {0} folders with a new copy", round.Length, done), guard.Folders.Any(folder => folder.Last is null) ? Lang.Say("The next copy, {0}, saves what is missing.", next) : Lang.Count("{1} keep their copies from before. The next copy, {2}, saves what is missing.", stopped.Length, left, next), rest, null, Lang.Say("Stopped {0}", Lang.When(DateTime.Now)));
        }
        else if (failed is not null)
            answer.Show(Answer.NeedsYou, Lang.Say("{0} wasn't saved today", failed.Name), Lang.Count("The backup drive is too full. It needs {1} more room. The copy from yesterday is complete, and your other {0} folders are saved.", guard.Folders.Count - 1, Lang.Size(guard.Missing)), room1, new Command(Lang.Say("Use another drive…"), () => { }), Lang.Say("Tried {0}", Lang.When(guard.History[0].Time)));
        else if (guard.Folders.All(folder => folder.Last is not null))
            answer.Show(Answer.Yes, Lang.Say("Everything is saved"), Lang.Count("{0} folders, {1}. Every file was compared with its copy.", guard.Folders.Count, Lang.Size(guard.Folders.Sum(folder => folder.Bytes))), null, save, Lang.Say("Last copy {0}", Lang.When(guard.Folders.Max(folder => folder.Last)!.Value)));
        else answer.Show(Answer.No, Lang.Say("Nothing is saved yet"), Lang.Say("The first copy takes a few minutes. You can go on working meanwhile."), save);
    }

    /// <summary>What is known already, with a comma between.</summary>
    private static string Together(params string[] parts) => string.Join(", ", parts.Where(part => part.Length > 0));

    private static string Join(IEnumerable<string> names)
    {
        string[] all = [.. names];
        return all.Length < 2 ? string.Concat(all) : Lang.Say("{0} and {1}", string.Join(", ", all[..^1]), all[^1]);
    }

    private static TimelinePoint Point(Happened each) => new(each.State, each.What, Lang.When(each.Time, alone: true), each.Detail);

    private void Save(params Kept[] folders)
    {
        if (Jobs.Active.Count == 0)
        {
            guard.Begin();
            round = [];
        }
        // One drive takes one folder after the other.
        var next = folders.Where(folder => !Jobs.IsHeld(folder.Id)).Select(folder => new Job(folder.Name, (job, stop) => guard.Save(folder, job, stop))
        {
            Records = [folder.Id, "drive"], StopWords = Lang.Say("Stop saving"), StoppedWords = folder.Last is null ? Lang.Say("Stopped. Nothing of it is saved yet.") : Lang.Say("Stopped. The copy from before is complete.")
        }).ToArray();
        round = [.. round, .. next];
        foreach (var job in next) Jobs.Start(job);
    }

    private void Fill(Kept folder, bool chosen = false)
    {
        var job = Jobs.Find(folder.Id);
        // The view of running work follows it by itself.
        if (!chosen && details.Body is JobView && job is { IsActive: true }) return;
        if (shown?.Id != folder.Id) showsAll = false;
        (shown, details.Title, details.Detail) = (folder, folder.Name, folder.Place);
        if (job is { IsActive: true } or { State: JobState.Failed })
        {
            var view = new JobView(job);
            details.Body = view;
            details.SetButtons(view.StopButton());
            return;
        }
        var copies = guard.Copies(folder.Id);
        var body = new List<UIElement>();
        if (folder.State == CopyState.Failed) body.Add(new PanelLine("physicalDrive", Lang.Say("Not saved today"), Lang.Say("The backup drive needs {0} more room for it.", Lang.Size(guard.Missing))) { State = State.Error });
        body.Add(new Fact(Lang.Say("Last copy"), folder.Last is { } last ? Lang.When(last, alone: true) : Lang.Say("Never")));
        body.Add(new Fact(Lang.Say("Content"), Lang.Count("{0:N0} files, {1}", folder.Files, Lang.Size(folder.Bytes))));
        if (copies.Count > 0)
        {
            body.Add(Words.Section(Lang.Count("{0} copies you can go back to", copies.Count)));
            body.Add(new Timeline([.. (showsAll ? copies : copies.Take(5)).Select(copy => new TimelinePoint(State.Active, Lang.When(copy.Time, alone: true), "", New(copy),
                From(folder, copy.Time)))]));
            if (!showsAll && copies.Count > 5) body.Add(new Command(Lang.Count("Show all {0} copies", copies.Count), () => { showsAll = true; Fill(folder); }).Button(Look.Link));
        }
        details.Body = new Stack([.. body]);
        // Going back begins at the copy itself, so the person chooses the day by looking at it.
        if (folder.State == CopyState.Failed) details.SetCommands(room1);
        else details.SetButtons(new Command(Lang.Say("Save this folder"), () => Save(folder)).Button());
    }

    private Button From(Kept folder, DateTime time)
    {
        var button = new Command(Lang.Say("Get files…"), () => { Open(GetBack(folder, time)); }).Button(Look.Link);
        System.Windows.Automation.AutomationProperties.SetName(button, Lang.Say("Get files from the copy of {0}", Lang.When(time)));
        return button;
    }

    private void StopAll()
    {
        var waiting = guard.Folders.Where(folder => Jobs.Find(folder.Id) is { IsActive: true }).ToArray();
        Jobs.StopAll();
        guard.Stopped(waiting);
    }

    private static string New(Copy copy)
    {
        string added = copy.Added > 0 ? Lang.Count("{0} new files", copy.Added) : "", changed = copy.Changed > 0 ? Lang.Count("{0} changed", copy.Changed) : "";
        return added.Length + changed.Length == 0 ? Lang.Say("Nothing new") : Together(added, changed);
    }

    /// <summary>The way out when the drive is full: what goes, what stays, and whether it is enough.</summary>
    private SidePanel MakeRoom()
    {
        var failed = guard.Folders.FirstOrDefault(folder => folder.State == CopyState.Failed);
        long missing = guard.Missing;
        var drive = guard.Drive;
        var meter = new Meter { WarnAt = 1 };
        var enough = new StateLabel();
        var panel = new SidePanel { Title = Lang.Say("Make room on the backup drive"), Detail = Lang.Say("Newer copies have replaced these.") };
        var ticks = guard.Old.Select(each => (Copies: each, Tick: Choice.Tick(each.Name, each.Which))).ToArray();
        var go = new Command(Lang.Say("Delete and save"), async () =>
        {
            await guard.DeleteOld(ticks.Where(each => each.Tick.IsChecked == true).Select(each => each.Copies));
            ClosePanel();
            if (failed is not null) Save(failed);
        }) { IsDanger = true };
        void Count()
        {
            var chosen = ticks.Where(each => each.Tick.IsChecked == true).ToArray();
            long bytes = chosen.Sum(each => each.Copies.Bytes);
            int copies = chosen.Sum(each => each.Copies.Count);
            (meter.Share, meter.More, meter.Text) = ((double)drive.Used / drive.Bytes, -(double)bytes / drive.Bytes, Lang.Say("{0} free now, {1} afterwards", Lang.Size(drive.Free), Lang.Size(drive.Free + bytes)));
            if (failed is not null) (enough.State, enough.Label) = bytes >= missing ? (State.Active, Lang.Say("Enough for {0}", failed.Name)) : (State.Caution, Lang.Say("{0} needs {1} more room", failed.Name, Lang.Size(missing - bytes)));
            go.Words = (copies, failed) switch
            {
                (0, null) => Lang.Say("Delete"),
                (0, _) => Lang.Say("Delete and save"),
                (_, null) => Lang.Count("Delete {0} old copies", copies),
                _ => Lang.Count("Delete {0} old copies and save", copies)
            };
            go.Off = copies == 0 ? Lang.Say("Tick what may go first.") : bytes >= missing ? null : Lang.Say("Tick more copies first.");
        }
        foreach (var (_, tick) in ticks)
        {
            tick.Checked += (_, _) => Count();
            tick.Unchecked += (_, _) => Count();
        }
        Count();
        List<UIElement> body = [meter];
        if (failed is not null) body.Add(enough);
        body.Add(Words.Section(Lang.Say("Old copies that may go")));
        body.AddRange(ticks.Select(each => new PanelLine(each.Tick, Lang.Size(each.Copies.Bytes))));
        body.Add(Words.Small(Lang.Say("Deleted copies can't come back.")));
        body.AddRange([Words.Section(Lang.Say("What stays")), new PanelLine("check", Lang.Say("Every copy that isn't ticked")), new PanelLine("check", Lang.Say("All newer copies of these folders")), new PanelLine("check", Lang.Say("Your files on this PC"))]);
        panel.Body = new Stack([.. body]);
        panel.SetCommands(new Command(Lang.Say("Cancel"), ClosePanel), go);
        return panel;
    }

    /// <param name="folder">Where the person comes from. Without it all folders show.</param>
    /// <param name="time">The copy that the person chose. Without it the newest one counts.</param>
    private SidePanel GetBack(Kept? folder = null, DateTime? time = null)
    {
        string place = Lang.Say(@"Desktop\Brought back");
        DateTime[] times = [.. (folder is null ? guard.Folders.SelectMany(each => guard.Copies(each.Id)) : guard.Copies(folder.Id)).Select(copy => copy.Time).Distinct().OrderDescending()];
        var day = new ComboBox { ItemsSource = times.Select(each => Lang.When(each, alone: true)).ToArray(), SelectedIndex = Math.Max(0, Array.IndexOf(times, time ?? times[0])) };
        var files = new ContentPicker(folder?.Name ?? Lang.Say("All folders"), folder?.Id ?? "", (path, stop) => guard.Look(path, times[day.SelectedIndex], stop));
        day.SelectionChanged += (_, _) => _ = files.Refresh();
        var panel = new SidePanel { Title = folder is null ? Lang.Say("Get files back") : Lang.Say("Get files back from {0}", folder.Name), Detail = Lang.Say("They go into a new folder, {0}. Your files on this PC stay as they are.", place), IsWide = true, HelpSubject = "back" };
        panel.Body = new Stack(new Field(Lang.Say("_Copy from"), day), files);
        var go = new Command(Lang.Say("Get back"), async () =>
        {
            var chosen = files.Ticked;
            long brought = await guard.BringBack(chosen, times[day.SelectedIndex]);
            ClosePanel();
            Tell(Outcome.Verified, chosen.Count == 1 ? Lang.Say("{0} is in {1}.", chosen[0].Name, place) : Lang.Count("{0} files are in {1}.", brought, place), new Command(Lang.Say("Open the folder"), () => { }));
        });
        void Count()
        {
            go.Off = files.Ticked.Count == 0 ? Lang.Say("Tick what you need first.") : null;
            go.Words = files.Ticked.Count == 0 ? Lang.Say("Get back") : files.Ticked.Any(each => each.IsFolder) ? Lang.Say("Get the ticked files back") : Lang.Count("Get {0} files back", files.Ticked.Count);
        }
        files.TickedChanged += Count;
        Count();
        panel.SetCommands(new Command(Lang.Say("Cancel"), ClosePanel), go);
        return panel;
    }

    private UIElement Past()
    {
        var past = new Stack();
        void Fill()
        {
            past.Children.Clear();
            foreach (var day in guard.History.GroupBy(each => each.Time.Date))
            {
                past.Children.Add(Words.Heading(day.Key == DateTime.Today ? Lang.Say("Today") : day.Key == DateTime.Today.AddDays(-1) ? Lang.Say("Yesterday") : Lang.Date(day.Key)));
                past.Children.Add(new Timeline([.. day.Select(each => new TimelinePoint(each.State, each.What, each.Time.ToString("HH:mm"), each.Detail))]));
            }
        }
        guard.Changed += () => Dispatcher.BeginInvoke(Fill);
        Fill();
        return past;
    }

    private SidePanel Settings()
    {
        var data = app.Data;
        return new SidePanel
        {
            Title = Lang.Say("Settings"),
            HelpSubject = "settings",
            Body = new SettingsPage(app)
                .Add(Lang.Say("Saving (settings)"),
                    SettingLine.Choose("calendar", Lang.Say("When"), "", () => data.Get("when", "daily"), value => data.Set("when", value), "daily", ("daily", Lang.Say("Every day, 07:30")), ("plug", Lang.Say("When plugged in")), ("hand", Lang.Say("Only by hand"))),
                    SettingLine.Choose("runHistory", Lang.Say("Keep old copies"), Lang.Say("Every day for a month, then one a month. A shorter time counts from the next copy on."), () => data.Get("keep", 0), value => data.Set("keep", value), 0, (0, Lang.Say("Until I delete them")), (12, Lang.Say("1 year")), (3, Lang.Say("3 months"))),
                    SettingLine.Switch("notifications", Lang.Say("Tell me when it worked"), Lang.Say("Problems are always shown."), () => data.Get("tell", false), value => data.Set("tell", value)))
                .Add(Lang.Say("Backup drive"), new SettingLine("usbDrive", guard.Drive.Name, Lang.Say("{0} · {1} free", guard.Drive.Letter, Lang.Size(guard.Drive.Free)), new Command(Lang.Say("Change…"), () => { }).Button()))
                .AddAppearance()
                .Add("Folder Guard", SettingsPage.Kept(app), SettingsPage.About(app))
        };
    }

    /// <summary>One page, one decision: these folders, this drive.</summary>
    private TaskPage FirstStart()
    {
        var ticks = guard.Folders.Select(folder => (Folder: folder, Tick: Choice.Tick(folder.Name, folder.Place))).ToArray();
        foreach (var (_, tick) in ticks) tick.IsChecked = true;
        var start = new Command(Lang.Say("Start saving"), () =>
        {
            Front = null;
            Save([.. ticks.Where(each => each.Tick.IsChecked == true).Select(each => each.Folder)]);
        });
        void Offer() => start.Off = ticks.Any(each => each.Tick.IsChecked == true) ? null : Lang.Say("Tick a folder first.");
        foreach (var (_, tick) in ticks)
        {
            tick.Checked += (_, _) => Offer();
            tick.Unchecked += (_, _) => Offer();
        }
        return new TaskPage(new Stack([
            new PageTitle(Lang.Say("Keep your folders safe"), Lang.Say("Folder Guard copies them to a second drive now and every day at 07:30. You can change the time later. When a file is lost, the copy is there.")),
            Words.Section(Lang.Say("These folders")),
            .. ticks.Select(each => new PanelLine(each.Tick, Lang.Size(each.Folder.Bytes))),
            new LineButton("newFolder", Lang.Say("Another folder…")),
            Words.Section(Lang.Say("On this drive")),
            new PanelLine("usbDrive", $"{guard.Drive.Name} ({guard.Drive.Letter})", Lang.Say("{0} free, enough for years", Lang.Size(guard.Drive.Free)), new Command(Lang.Say("Change…"), () => { }).Button(Look.Link)) { IsBoxed = true },
            start.Button(Look.Main)]));
    }
}
