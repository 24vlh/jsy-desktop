using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>The window of the Gallery. Every page is made when it opens for the first time.</summary>
public sealed class GalleryWindow : AppShell
{
    /// <summary>It is made again in another language, so it takes everything that was chosen from the application.</summary>
    public GalleryWindow(AppStarted app) : base("JSY Desktop Gallery")
    {
        Header.Title = "JSY Desktop";
        var lockAll = new Command(Lang.Say("Lock the window"), Lock, "lock", "Ctrl+L");
        FoldersPage? folders = null;
        var lists = AddPage(Lang.Say("Lists and panels"), () => (folders = new FoldersPage(this)).Page);
        lists.Opened += () =>
        {
            if (lists.Commands.Count == 0) foreach (var command in folders!.Commands) lists.Commands.Add(command);
        };
        AddPage(Lang.Say("Live list"), () => new LivePage(this).Page);
        AddPage(Lang.Say("Details"), () => new DetailsPage());
        AddPage(Lang.Say("Plans"), () => new PlansPage(this).Content);
        var answers = AddPage(Lang.Say("Answers"), () => new PagesPage(this).Page);
        AddPage(Lang.Say("Guide"), () => Guides.Page(this));
        AddPage(Lang.Say("Facts and logs"), () => new FactsPage(this).Page);
        AddPage(Lang.Say("Forms"), () => new FormsPage(this, lockAll).Page);
        AddPage(Lang.Say("Choosing"), () => new ChoosePage(this).Page);
        AddPage(Lang.Say("Devices"), () => new DevicesPage().Page);
        AddPage(Lang.Say("One task"), () => new VaultPage());
        AddPage(Lang.Say("Long tasks"), () => new CopyPage(this).Page);
        AddPage(Lang.Say("Controls"), () => new ContentPage(new ControlsPage()));
        AddPage(Lang.Say("Feedback"), () => new ContentPage(new FeedbackPage()));
        AddPage(Lang.Say("Icons"), () => new ContentPage(new SymbolsPage()));
        AddPage(Lang.Say("Typography"), () => new ContentPage(new TextPage()));
        AddPage(Lang.Say("Licences"), () => new ContentPage(new LicencesPage()));

        Help = PagesPage.Subjects;
        SetCommands(() => Settings(app));
        Commands.Add(lockAll);
        TakeContent(Lang.Say("Drop files anywhere"), Lang.Say("Attachments from a mail program too. They stay in memory."), files => Tell(files.Any(file => file.Problem.Length > 0) ? Outcome.Warning : Outcome.Information,
            files.FirstOrDefault(file => file.Problem.Length > 0) is { } refused ? $"{refused.Name}: {refused.Problem}" : files.Count == 1 ? Lang.Say("1 file was dropped: {0}, {1}", files[0].Name, Lang.Size(files[0].Size)) : Lang.Count("{0} files were dropped.", files.Count)));

        var keys = new KeyTime();
        Header.Keys = new KeyButton(keys, new Command(Lang.Say("Unlock the keys"), () => Unlock(keys)));

        app.Opened += files => Tell(Outcome.Information, Lang.Count("The Gallery was started again with {0} files.", files.Count));
        // A message of Windows leads here, whether the Gallery was open or not. Words from somewhere else lead to the first page.
        void Lead(string place) { if (place == PagesPage.Destination) Page = answers; }
        app.DestinationAsked += Lead;
        Lead(app.Destination);
    }

    private static SidePanel Settings(AppStarted app) => new()
    {
        Title = Lang.Say("Settings"), HelpSubject = "settings",
        Body = new SettingsPage(app)
            .AddAppearance(SettingsPage.Compact(app), SettingsPage.Place(app))
            .Add("Windows", SettingsPage.OpenWith(app, "md"), SettingsPage.StartsWithWindows(app, Lang.Say("An example. The Gallery then opens each time you sign in.")),
                SettingsPage.Messages(app, Lang.Say("For the example on the page Answers, also after you closed the Gallery.")))
            .Add("JSY Desktop", SettingsPage.Kept(app), SettingsPage.About(app.Options.Version, () => About(app)))
    };

    private static AboutPage About(AppStarted app)
    {
        var facts = new AboutPage(app);
        facts.Add(Lang.Say("Symbols"), Symbol.Names.Count().ToString());
        return facts;
    }

    /// <summary>The pages stay readable while the keys are locked. Only what needs a key asks.</summary>
    private void Unlock(KeyTime keys)
    {
        var password = new SecretField(Lang.Say("_Password"), help: Lang.Say("Example only. Any text opens the keys for 15 minutes."));
        var form = new Form(password);
        var open = form.Submit(Lang.Say("Unlock the keys"), () =>
        {
            using var secret = password.Take();
            keys.Open(TimeSpan.FromMinutes(15));
            ClosePanel();
        });
        var panel = new SidePanel { Title = Lang.Say("Unlock the keys"), Body = form };
        panel.SetCommands(open);
        Open(panel);
    }

    /// <summary>Everything stays open behind the lock and comes back as it was.</summary>
    private void Lock()
    {
        foreach (var command in Commands) command.IsHidden = true;
        var open = new Command(Lang.Say("Unlock"), () =>
        {
            foreach (var command in Commands) command.IsHidden = false;
            Front = null;
        }).Button(Look.Main);
        open.IsDefault = true;
        Front = new TaskPage(new Stack(new PageTitle(Lang.Say("The Gallery is locked"), Lang.Say("Example only. Any text opens it.")), new Field(Lang.Say("_Password"), new PasswordBox()), open));
    }
}
