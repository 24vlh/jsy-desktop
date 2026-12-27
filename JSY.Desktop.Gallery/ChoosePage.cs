using System.IO;
using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>Everything that chooses: filters and states of a list, a drop-down with details, paths, and what is inside a backup. The records are samples.</summary>
public sealed class ChoosePage
{
    private sealed record Certificate(string Name, bool IsHere, int Days)
    {
        public string Place => Lang.Say(IsHere ? "This PC" : "Camera server");
    }

    private readonly AppShell shell;
    private readonly Certificate[] all = [.. Enumerable.Range(1, 26).Select(i => new Certificate(
        i switch { 1 => "studio.example.net", 2 => "mail.example.net", 3 => Lang.Say("Old files"), _ => $"server-{i:00}.example.net" }, i % 3 == 0, i * 37 % 400 - 24))];
    private readonly RecordList<Certificate> list = new(Lang.Say("Certificates"), each => each.Name, each => each.Name);
    private readonly SearchField search = new(Lang.Say("Find a certificate"));
    private readonly Filter soon, expired, here;
    private readonly Command again;
    private ListState state;

    public ChoosePage(AppShell shell)
    {
        this.shell = shell;
        soon = new Filter(Lang.Say("Expires soon"), () => Found.Count(IsSoon), State.Caution);
        expired = new Filter(Lang.Say("Expired"), () => Found.Count(each => each.Days < 0), State.Error);
        here = new Filter(Lang.Say("On this PC"), () => Found.Count(each => each.IsHere));
        var filters = new FilterBar(soon, expired, here);
        list.AddColumn(Lang.Say("Certificate"), _ => new RecordTitle("certificate"), (cell, each) => (cell.Title, cell.Detail) = (each.Name, each.Place)).SortBy(each => each.Name);
        list.AddColumn(Lang.Say("State"), _ => new RowState(), (cell, each) => (cell.State, cell.Label) =
            each.Days < 0 ? (State.Error, Lang.Say("Expired (state)")) : IsSoon(each) ? (State.Caution, Lang.Count("{0} days left", each.Days)) : (State.Active, Lang.Say("Valid"))).SortBy(each => each.Days);
        again = new Command(Lang.Say("Try again"), async () =>
        {
            Page!.Show(ListState.Loading);
            await Task.Delay(1500);
            state = ListState.Ready;
            Refresh();
        }, "retry");
        search.TextChanged += (_, _) => Refresh();
        filters.Changed += Refresh;

        var paths = new Command(Lang.Say("Paths…"), () => { shell.Open(Paths()); }, "openFolder");
        var pickers = new Command(Lang.Say("Drop-downs…"), () => { shell.Open(Pickers()); }, "checklist");
        var contents = new Command(Lang.Say("Look into a backup…"), () => { shell.Open(Contents()); }, "backup");
        var states = new MenuButton(Lang.Say("States of the list"), () => States()) { Content = Lang.Say("State") };
        Page = new ListPage(list) { Tools = new Ends(search, new Cluster(states, paths.Button(), pickers.Button(), contents.Button())), Filters = filters };
        Refresh();
    }

    public ListPage Page { get; }

    private static bool IsSoon(Certificate each) => each.Days is >= 0 and < 30;

    private IEnumerable<Certificate> Found => all.Where(each => search.Finds(each.Name, each.Place));

    private void Refresh()
    {
        bool filtered = Page.Filters!.IsFiltering;
        Certificate[] shown = state == ListState.Empty ? [] : [.. Found.Where(each => !filtered || soon.IsOn && IsSoon(each) || expired.IsOn && each.Days < 0 || here.IsOn && each.IsHere)];
        list.SetItems(shown);
        Page.Filters.Refresh();
        Page.Foot = shown.Length == all.Length ? Lang.Count("{0} certificates", all.Length) : Lang.Count("{1} of {0} certificates", all.Length, shown.Length);
        if (state == ListState.Empty) Page.Show(state, Lang.Say("Certificates that you make or import stand here."), new Command(Lang.Say("Import a certificate…"), () => Set(ListState.Ready), "importFile"));
        else if (shown.Length == 0) Page.Show(ListState.NothingFound);
        else Say();
    }

    private void Set(ListState next)
    {
        state = next;
        Refresh();
    }

    private void Say()
    {
        if (state == ListState.Failed) Page.Show(state, Lang.Say("The camera server did not send its list. You see the one from this morning."), again, "HTTP 503 Service Unavailable\nGET https://camera.example.net/certificates");
        else if (state == ListState.Offline) Page.Show(state, "", again);
        else Page.Show(state);
    }

    /// <summary>No list came, and none is known from before. So nothing says how many certificates there are.</summary>
    private void Lose(ListState now, string words = "", string details = "")
    {
        list.SetItems([]);
        Page.Foot = "";
        Page.Show(now, words, again, details);
    }

    private IEnumerable<Command?> States()
    {
        foreach (var each in Enum.GetValues<ListState>().Where(each => each != ListState.NothingFound)) yield return new Command(Lang.Say(each.ToString()), () => Set(each), each == state ? "check" : "");
        yield return null;
        yield return new Command(Lang.Say("Failed without a list"), () => Lose(ListState.Failed, Lang.Say("The camera server did not answer."), "HTTP 503 Service Unavailable"));
        yield return new Command(Lang.Say("Offline without a list"), () => Lose(ListState.Offline));
        yield return new Command(Lang.Say("Nothing found"), () => search.Text = Lang.Say("no such name"));
    }

    private SidePanel Paths()
    {
        var keys = new FileKind(Lang.Say("Certificates"), "pem", "crt", "cer");
        var one = new PathField(Lang.Say("_Certificate"), PathMode.File, "gallery.certificate", keys) { KeepsEarlier = true, Help = Lang.Say("Ends with .pem, .crt or .cer. You can drop it here.") };
        var several = new PathField(Lang.Say("_Files to send"), PathMode.Files, "gallery.send") { TakesContent = true, KeepsEarlier = true, Help = Lang.Say("Attachments from a mail program can be dropped here too.") };
        var folder = new PathField(Lang.Say("_Backup folder"), PathMode.Folder, "gallery.backup") { Needs = 42L << 30, IsWritten = true, Help = Lang.Say("The backup needs 42 GB.") };
        var export = new PathField(Lang.Say("_Save as"), PathMode.NewFile, "gallery.export", new FileKind(Lang.Say("Zip files"), "zip")) { UsualName = Lang.Say("Certificates.zip") };
        var needs = new ComboBox { ItemsSource = (string[])["1 GB", "42 GB", "900 TB"], SelectedIndex = 1 };
        needs.SelectionChanged += (_, _) => folder.Needs = needs.SelectedIndex switch { 0 => 1L << 30, 1 => 42L << 30, _ => 900L << 40 };
        var replace = Choice.Tick(Lang.Say("Replace a file with the same name"));
        void Replace(bool may)
        {
            export.MayReplace = may;
            export.Value = export.Editor.Text;
        }
        replace.Checked += (_, _) => Replace(true);
        replace.Unchecked += (_, _) => Replace(false);
        var panel = new SidePanel { Title = Lang.Say("Paths"), Detail = Lang.Say("Nothing is read or written."), Body = new Stack(one, several, new Field(Lang.Say("_Room for the backup"), needs), folder, export, replace) };
        var report = new Command(Lang.Say("Save a report…"), () =>
        {
            FileKind[] kinds = [new(Lang.Say("Document"), "pdf"), new(Lang.Say("Table"), "csv"), new(Lang.Say("Text"), "txt")];
            if (FileChoice.SaveFile("gallery.report", Lang.Say("Report.pdf"), kinds, Lang.Say("Save the report")) is { } file)
                panel.Notices.Tell(Outcome.Information, Lang.Say("You chose {0} as {1}. Nothing was written.", Path.GetFileName(file.Path), file.Kind.Words.ToLowerInvariant()));
        });
        panel.SetCommands(report, new Command(Lang.Say("Check all"), async () =>
        {
            foreach (var field in (PathField[])[one, several, folder, export])
                if (!await field.Check()) return;
            panel.Notices.Tell(Outcome.Verified, Lang.Say("Every path is good."));
        }));
        return panel;
    }

    private SidePanel Pickers()
    {
        var vault = new Picker<string>(Lang.Say("Choose a vault"))
        {
            Options =
            [
                new("work", Lang.Say("Work")) { Glyph = "vault", Detail = Lang.Say(@"D:\Vaults\Work"), State = State.Active, StateWords = Lang.Say("Open (state)") },
                new("home", Lang.Say("Home")) { Glyph = "vault", Detail = Lang.Say(@"D:\Vaults\Home"), State = State.Inactive, StateWords = Lang.Say("Locked") },
                new("old", Lang.Say("Archive 2019")) { Glyph = "vault", Detail = Lang.Say(@"E:\Archive"), Off = Lang.Say("Drive E: is not connected.") }
            ]
        };
        vault.Other = new Command(Picker<string>.OtherWords, () =>
        {
            if (FileChoice.OpenFile("gallery.vault", title: Lang.Say("Choose a vault")) is { } file) shell.Tell(Outcome.Information, Lang.Say("You chose {0}. Nothing was opened.", Path.GetFileName(file)));
        }, "openFolder");
        Option<int>[] servers = [.. Enumerable.Range(1, 40).Select(i => new Option<int>(i, $"server-{i:00}.example.net") { Glyph = "server", Detail = i % 2 == 0 ? Lang.Say("Bucharest") : "Cluj-Napoca" })];
        bool fails = false;
        var server = new Picker<int>(Lang.Say("Choose a server"))
        {
            Source = async cancel =>
            {
                await Task.Delay(1500, cancel);
                return fails ? throw new IOException(Lang.Say("The server list could not be read.")) : servers;
            }
        };
        var broken = Choice.Switch(Lang.Say("Reading the servers fails"));
        broken.Checked += (_, _) => fails = true;
        broken.Unchecked += (_, _) => fails = false;
        var chosen = new Fact(Lang.Say("Shown"), Lang.Say("All"));
        var view = FilterBar.OneOf(new Filter(Lang.Say("All"), () => 26), new Filter(Lang.Say("Active"), () => 21), new Filter(Lang.Say("Expired"), () => 2, State.Error));
        view.Changed += () => chosen.Value = view.On[0].Words;
        var field = new Field(Lang.Say("_Vault"), vault, Lang.Say("Letters open the list, too."));
        vault.Changed += option => field.Error = option.Value == "home" ? Lang.Say("This vault is locked. Open it first.") : "";
        return new SidePanel { Title = Lang.Say("Drop-downs"), Body = new Stack(field, new Field(Lang.Say("_Server"), server, Lang.Say("Forty options with a search. They take a moment.")), broken, Words.Section(Lang.Say("One choice of a few")), view, chosen) };
    }

    private SidePanel Contents()
    {
        var picker = new ContentPicker(Lang.Say("Backup of {0}", Lang.Date(new(2026, 12, 24))), "", Read);
        picker.Activated += entry => shell.Tell(Outcome.Information, Lang.Say("{0} is {1}.", entry.Name, Lang.Size(entry.Size ?? 0)));
        var panel = new SidePanel { Title = Lang.Say("Restore files"), Detail = Lang.Say("Sample files"), IsWide = true, FillsHeight = true, Body = picker };
        panel.SetCommands(new Command(Lang.Say("Restore…"), () => { panel.Notices.Tell(Outcome.Information, Lang.Say("Example only: {0}.", picker.Summary)); }));
        return panel;
    }

    /// <summary>A backup with every case: many files, an empty folder, one without the right to look into it, a slow one and a damaged one.</summary>
    private static async Task<IReadOnlyList<ContentEntry>> Read(string folder, CancellationToken cancel)
    {
        var day = new DateTime(2026, 12, 20, 18, 30, 0);
        if (folder.EndsWith("Slow", StringComparison.Ordinal)) await Task.Delay(2500, cancel);
        return folder switch
        {
            "" =>
            [
                new("Projects", Lang.Say("Projects"), true, 3_400_000_000, day, 1204, Lang.Say("Changed since")), new("Photos", Lang.Say("Photos"), true, 12_600_000_000, day.AddDays(-3), 5000), new("Empty", Lang.Say("Empty"), true, 0, day, 0),
                new("Private", Lang.Say("Private"), true, null, day), new("Slow", Lang.Say("Slow"), true, 96_000_000, day, 40), new("Damaged", Lang.Say("Damaged"), true, null, day),
                new("Letter.docx", Lang.Say("Letter.docx"), false, 48_200, day.AddHours(-5), Note: Lang.Say("Changed since")), new("Plan.pdf", Lang.Say("Plan.pdf"), false, 1_280_000, day.AddDays(-40), Note: Lang.Say("Gone from the original")),
                new("Latest", Lang.Say("Latest"), Date: day, Note: Lang.Say("Link to {0}", Lang.Say("Projects")), Glyph: "link")
            ],
            "Empty" => [],
            "Private" => throw new UnauthorizedAccessException(),
            "Damaged" => throw new InvalidDataException(Lang.Say("The index of this folder is damaged.")),
            _ when folder.Count(letter => letter == '/') < 3 && !folder.StartsWith("Photos", StringComparison.Ordinal) =>
            [
                new(folder + "/Drafts", Lang.Say("Drafts"), true, 88_000_000, day, 40), new(folder + "/Studio building", Lang.Say("Studio building"), true, 640_000_000, day, 310),
                .. Enumerable.Range(1, 30).Select(i => new ContentEntry($"{folder}/Sheet {i}.xlsx", Lang.Say("Sheet {0}.xlsx", i), false, i * 18_400, day.AddDays(-i)))
            ],
            _ => [.. Enumerable.Range(1, 5000).Select(i => new ContentEntry($"{folder}/IMG_{i:0000}.jpg", $"IMG_{i:0000}.jpg", false, 2_000_000 + i * 611 % 900_000, day.AddMinutes(-i * 47)))]
        };
    }
}
