using System.Windows.Controls;
using Jsy.Desktop;

namespace JsyApp;

/// <summary>An example. Put your own records here.</summary>
public sealed record Item(string Id, string Name, string Note);

/// <summary>The window: a list, the details of one item beside it, a form for a new one, settings and help.</summary>
public sealed class MainWindow : AppShell
{
    private readonly AppStarted app;
    private readonly List<Item> items;
    private readonly RecordList<Item> list = new(Lang.Say("items.title"), item => item.Id, item => item.Name);
    private readonly SearchField search = new(Lang.Say("items.search"));
    private readonly Fact note = new(Lang.Say("item.note"));
    private readonly SidePanel details = new();
    // A panel is made when somebody opens it for the first time, so the window shows sooner.
    private SidePanel? adding;
    private readonly Command add;
    private Item? shown;

    public MainWindow(AppStarted app) : base("JSY Desktop Gallery")
    {
        this.app = app;
        items = app.Data.Get("items", new List<Item>());

        list.AddColumn(Lang.Say("item.name"), _ => new RecordTitle("article"), (cell, item) => (cell.Title, cell.Detail) = (item.Name, item.Note)).SortBy(item => item.Name).Width = 2;
        list.AddColumn(Lang.Say("item.checked"), _ => new RowState(), (cell, item) =>
        {
            (cell.State, cell.Label) = Jobs.Find(item.Id)?.State == JobState.Done ? (State.Active, Lang.Say("item.good")) : (State.Inactive, Lang.Say("item.notChecked"));
            cell.Follow(Jobs.Find(item.Id), Lang.Say("item.checking"));
        });
        list.AddStep(item => Jobs.IsHeld(item.Id) || Jobs.Find(item.Id)?.State == JobState.Done ? null : new NextStep(Lang.Say("item.check"), () => Check(item)), Lang.Say("item.check")).HideBelow = 560;
        list.AddMenu(item => Lang.Say("item.more", item.Name), item =>
        [
            new(Lang.Say("item.check"), () => Check(item), "check"),
            null,
            new(Lang.Say("item.remove"), () => Remove(item), "delete", "Delete") { IsDanger = true }
        ]);
        list.Chosen += item => { if (Show(details)) Fill(item); };
        list.Activated += item => { if (Open(details)) Fill(item); };
        details.Body = note;
        details.SetCommands(new Command(Lang.Say("item.check"), () => Check(shown!)));

        add = new Command(Lang.Say("item.add"), () => { Open(adding ??= NewItem()); }, "add", "Ctrl+N");
        var page = AddPage(Lang.Say("items.title"), () => new ListPage(list) { Tools = new Ends(search, add.Button(Look.Main)) });
        page.HelpSubject = "start";
        page.Commands.Add(add);
        search.TextChanged += (_, _) => Refresh();
        Jobs.StateChanged += Refresh;

        Help = () => new HelpSubjects(app.Options.From);
        SetCommands(Settings);
        Refresh();
    }

    private void Refresh()
    {
        list.Empty = items.Count == 0
            ? new EmptyPage("article", Lang.Say("items.none"), Lang.Say("items.first"), add.Button(Look.Main))
            : new EmptyPage("search", Lang.Say("items.notFound"));
        list.SetItems(items, item => item.Name.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase));
    }

    private void Fill(Item item) => (shown, details.Title, note.Value) = (item, item.Name, item.Note);

    private SidePanel Settings() => new()
    {
        Title = Lang.Say("settings.title"),
        Body = new SettingsPage(app)
            .AddAppearance()
            .Add(app.Options.Name, SettingsPage.Kept(app), SettingsPage.About(app))
    };

    private SidePanel NewItem()
    {
        var panel = new SidePanel { Title = Lang.Say("item.add"), HelpSubject = "start" };
        var name = new TextBox();
        var text = new TextBox();
        var nameField = new Field(Lang.Say("item.name.key"), name);
        var form = new Form(nameField, new Field(Lang.Say("item.note.key"), text));
        form.Check(nameField, () => name.Text.Trim().Length == 0 ? Lang.Say("item.nameMissing")
            : items.Any(item => item.Name.Equals(name.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)) ? Lang.Say("item.nameUsed") : null);
        var save = form.Submit(Lang.Say("item.add"), () =>
        {
            items.Add(new Item(Guid.NewGuid().ToString("N"), name.Text.Trim(), text.Text.Trim()));
            Save();
            form.Forget();
            ClosePanel();
        });
        panel.Body = form;
        panel.SetCommands(save);
        return panel;
    }

    private void Save()
    {
        app.Data.Set("items", items);
        Refresh();
    }

    /// <summary>Long work runs beside the window, with progress in the row and in the panel.</summary>
    private void Check(Item item) => Jobs.Start(new Job(Lang.Say("item.checkOne", item.Name), async (job, stop) =>
    {
        for (int part = 0; part <= 20; part++)
        {
            job.Report(part, 20);
            await Task.Delay(100, stop); // Your own work goes here.
        }
    }) { Records = [item.Id], StopWords = Lang.Say("item.stop") });

    private async Task Remove(Item item)
    {
        if (!await Ask(new ConfirmPanel(Lang.Say("item.removeOne", item.Name), Lang.Say("item.removeNow"), Lang.Say("item.removeWhat")))) return;
        items.RemoveAll(other => other.Id == item.Id);
        Save();
        Tell(Outcome.Verified, Lang.Say("item.removed", item.Name));
    }
}
