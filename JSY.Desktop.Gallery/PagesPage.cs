using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>Whole pages and panels that every application needs: an answer, a guide in a panel, instructions, settings, help, about and the search for commands. All data is made up.</summary>
public sealed class PagesPage
{
    private readonly AppShell shell;
    private readonly HelpPanel help;
    private readonly ResultHeader answer = new(), small = new() { IsSmall = true };
    private readonly Command check;
    private Guide? guide;
    private SidePanel? guidePanel, settings, phone;

    public PagesPage(AppShell shell)
    {
        this.shell = shell;
        help = new HelpPanel(Subjects());
        check = new Command(Lang.Say("Check again"), Check, "refresh");
        var states = new Cluster();
        foreach (var state in Enum.GetValues<Answer>())
        {
            var show = new Button { Content = Lang.Say(state switch { Answer.NeedsYou => "Something needs you", Answer.Yes => "All is well", Answer.Partly => "Only a part is done", Answer.No => "It is wrong", Answer.Outdated => "The answer is old", Answer.Running => "It is looking", _ => "It can't tell" }) };
            show.Click += (_, _) => Show(state);
            states.Children.Add(show);
        }
        Show(Answer.NeedsYou);
        var sign = Choice.Switch(Lang.Say("Sign beside the clock"), Lang.Say("Closing the window then only hides it."));
        sign.Checked += (_, _) => Sign(true);
        sign.Unchecked += (_, _) => Sign(false);
        Page = new ListPage(new Stack(
            answer,
            Words.Section(Lang.Say("The same place with other answers")),
            states,
            Words.Heading(Lang.Say("Above a list")),
            small,
            Words.Heading(Lang.Say("Beside a page")),
            new Cluster(
                new Command(Lang.Say("Guide in a panel"), OpenGuide, "checklist").Button(symbol: true),
                new Command(Lang.Say("Steps on a phone"), OpenPhone, "article").Button(symbol: true),
                new Command(Lang.Say("Settings"), OpenSettings, "adjustments").Button(symbol: true),
                new Command(Lang.Say("Help"), () => help.Show(shell, "start"), "help").Button(symbol: true),
                new Command(Lang.Say("Search commands"), () => CommandSearch.Open(shell), "search").Button(symbol: true)),
            Words.Heading(Lang.Say("What is open")),
            Words.Body(Lang.Say("It stands beside the name in the title bar. Without enough room there it gets a row of its own, whole and with the same menu."), muted: true),
            new Cluster(new Command(Lang.Say("Open a document"), OpenDocument, "file").Button(symbol: true)),
            Words.Heading(Lang.Say("Outside the window")),
            Words.Body(Lang.Say("Another program asks, and the application goes on working without its window."), muted: true),
            sign,
            new Cluster(
                new Command(Lang.Say("Let Git ask"), () => Outside(false), "key").Button(symbol: true),
                new Command(Lang.Say("Let Git ask with a password"), () => Outside(true), "lock").Button(symbol: true),
                new Command(Lang.Say("Send a message of Windows"), () => { if (!Tell()) shell.Tell(Outcome.Information, Lang.Say("Messages from Windows are off. Turn them on in the settings first.")); }, "notifications").Button(symbol: true)),
            Words.Heading(Lang.Say("Movement")),
            new Fact(Lang.Say("Now"), Lang.Say(Motion.IsOn ? "On" : "Off, because of Windows, remote desktop or the graphics card")),
            Moving()));
    }

    public UIElement Page { get; }

    private void Show(Answer state)
    {
        var time = DateTime.Today.Add(new(14, 2, 0));
        string seen = Lang.Say("Checked {0}", Lang.When(time));
        var renew = new Command(Lang.Say("Renew 2 certificates"), () => { shell.Tell(Outcome.Verified, Lang.Say("Two certificates were renewed. This is an example.")); }, "renew");
        switch (state)
        {
            case Answer.Yes: answer.Show(state, Lang.Say("All 8 certificates are valid"), Lang.Say("The next one ends on 2 January."), null, check, seen); break;
            case Answer.No: answer.Show(state, Lang.Say("This certificate is not trusted"), Lang.Say("The authority that signed it is not known on this computer."), new Command(Lang.Say("Add the authority"), () => { }, "add"), check, seen); break;
            case Answer.NeedsYou: answer.Show(state, Lang.Say("2 of 8 certificates need you"), Lang.Say("They end within 14 days, and nothing renews them."), renew, check, seen); break;
            case Answer.Partly: answer.Show(state, Lang.Say("3 of 8 certificates are renewed"), Lang.Say("Then the server stopped answering. The other five are as they were."), new Command(Lang.Say("Renew the other 5"), () => { }, "renew"), check, Lang.When(time, alone: true)); break;
            case Answer.Outdated: answer.Show(state, Lang.Say("This answer is from 12 December"), Lang.Say("Four files changed since then."), check, null, Lang.Say("Checked on 12 December")); break;
            case Answer.Unknown: answer.Show(state, Lang.Say("Can't tell whether it still counts"), "", check, null, Lang.Say("Tried {0}", Lang.When(time)),
                [new(Lang.Say("Known"), Lang.Say("Nobody changed the certificate, and it ends on 2 January.")), new(Lang.Say("Not known"), Lang.Say("Whether the authority withdrew it. Its server did not answer."))]); break;
            default: answer.Run(Lang.Say("Reading 8 certificates")); break;
        }
        if (state == Answer.Running) small.Run();
        else if (state == Answer.Yes) small.Show(state, Lang.Say("All good until 2 January"));
        else if (state == Answer.Partly) small.Show(state, Lang.Say("3 of 8 certificates are renewed"), next: renew);
        else if (state == Answer.No) small.Show(state, Lang.Say("This certificate is not trusted"));
        else if (state == Answer.Outdated) small.Show(state, Lang.Say("This answer is from 12 December"), next: check);
        else if (state == Answer.Unknown) small.Show(state, Lang.Say("Can't tell whether it still counts"), next: check);
        else small.Show(state, Lang.Say("2 certificates need you"), next: renew);
    }

    private async Task Check()
    {
        answer.Run(Lang.Say("Reading 8 certificates"));
        small.Run();
        await Task.Delay(2500);
        Show(Answer.Yes);
    }

    private void OpenDocument()
    {
        MenuButton? document = null;
        document = new MenuButton(Lang.Say("Document"), () => new Command?[]
        {
            new(Lang.Say("Give it a short name"), () => { document!.Content = new SymbolText("file", Lang.Say("Contract.pdf")); }, "edit"), null,
            new(Lang.Say("Close it"), () => { shell.Header.Context = null; }, "close")
        }) { Content = new SymbolText("file", Lang.Say("Rental contract for Harbour Street 2026, signed by both sides.pdf")) };
        shell.Header.Context = document;
    }

    /// <summary>What a backup does that runs without a window. A press on the message opens the Gallery at this page, also after it was closed.</summary>
    internal static bool Tell() => new WindowsMessages("JSY Desktop Gallery").Show(new("backup", Lang.Say("Letters has no new backup"), Lang.Say("The last 3 attempts failed, because the drive D: is missing."), Lang.Say("A backup needs you."), Destination));

    internal const string Destination = "answers";

    /// <summary>A small window comes to the front, as it does when the application has no window open.</summary>
    private async Task Outside(bool locked)
    {
        string[] answers = [Lang.Say("Deny"), Lang.Say("Allow until locked"), Lang.Say("Allow once")];
        int answer = await new Question(Lang.Say("Git wants to use the key GitHub"), Lang.Say("It asked for a connection to github.example."), answers)
        {
            Glyph = "key", Part = () => new Fact(Lang.Say("Program"), @"C:\Program Files\Git\git.exe"),
            Secret = locked ? () => new SecretField(Lang.Say("_Password"), help: Lang.Say("Example only. Every password is right but \"wrong\".")) : null,
            Check = locked ? (_, secret, _) => Task.FromResult(secret.Text == Lang.Say("wrong") ? "" : null) : null
        }.Ask();
        shell.Tell(Outcome.Information, Lang.Say("The answer was \"{0}\". Nothing was asked for in reality.", answers[answer]));
    }

    private void Sign(bool on) => shell.Sign = !on ? null : new TraySign("JSY Desktop Gallery", null, () =>
    [
        new Command(Lang.Say("Open the Gallery"), shell.BringBack, "openFolder"),
        null,
        new Command(Lang.Say("Quit"), shell.Quit, "shutDown")
    ]) { Words = Lang.Say("Open (state)"), State = State.Active };

    private void OpenGuide()
    {
        if (guidePanel is null)
        {
            guide = Guides.Plan(shell, () => shell.ClosePanel());
            guidePanel = new SidePanel { Title = Lang.Say("New backup plan"), HelpSubject = "backup" };
            guide.PutInto(guidePanel);
        }
        shell.Open(guidePanel);
    }

    private void OpenPhone() => shell.Open(phone ??= new SidePanel
    {
        Title = Lang.Say("Connect a phone"),
        Body = new Instructions()
            .Add(Lang.Say("Open the application on your phone."), Lang.Say("Version 4 or newer."))
            .Add(Lang.Say("Choose \"Add computer\" and enter this address."), copy: "https://192.0.2.10:8443", what: Lang.Say("Address"))
            .Add(Lang.Say("Compare the numbers."), Lang.Say("Both screens show the same six digits."))
            .Add(Lang.Say("Press Allow on the phone."))
    });

    private void OpenSettings()
    {
        if (AppStart.Current is not { } app) return;
        bool start = app.Data.Get("galleryStart", false);
        shell.Open(settings ??= new SidePanel
        {
            Title = Lang.Say("Settings"),
            HelpSubject = "settings",
            Body = new SettingsPage(app)
                .AddAppearance(SettingsPage.Compact(app))
                .Add(Lang.Say("Start"), SettingLine.Switch("start", Lang.Say("Example of a switch"), Lang.Say("It is kept and does nothing."), () => app.Data.Get("galleryStart", false), value => app.Data.Set("galleryStart", value)),
                    new SettingLine("processor", Lang.Say("Memory"), "", new TextBox { Text = "8 GB", Width = 90 }) { IsByHand = true })
                .Add("JSY Desktop", SettingsPage.Kept(app), SettingsPage.About(app))
        });
        // The words of this one show only after a change.
        foreach (var line in Lines(settings)) line.Later = Lang.Say("Counts after the next start");
    }

    private static IEnumerable<SettingLine> Lines(SidePanel panel) => LogicalLines(panel.Body!).Where(line => line.Title == Lang.Say("Example of a switch"));

    private static IEnumerable<SettingLine> LogicalLines(DependencyObject part) =>
        LogicalTreeHelper.GetChildren(part).OfType<DependencyObject>().SelectMany(child => child is SettingLine line ? [line] : LogicalLines(child));

    private static Cluster Moving()
    {
        var card = new Border { Child = Words.Body(Lang.Say("A finished picture")), Padding = new Thickness(15, 11, 15, 11), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
        card.SetResourceReference(Border.BorderBrushProperty, "border");
        card.SetResourceReference(Border.BackgroundProperty, "raised");
        return new Cluster(new Command(Lang.Say("Slide"), () => Motion.Slide(card)).Button(), new Command(Lang.Say("Fade"), () => Motion.Fade(card)).Button(), card);
    }

    /// <summary>An application has these as files, one for each subject and language.</summary>
    public static HelpSubjects Subjects() => new HelpSubjects()
        .Add("en", "start", """
            # First steps
            The Gallery shows every part of the library. Nothing here changes your files.

            ## Look around
            1. Open a page with its tab, or with `Ctrl+1`.
            2. Choose a record. Its panel opens beside the list.
            3. Press `F1` anywhere. Help opens for what you see.

            ## Go on
            - [Make a backup plan](backup)
            - [Change the look](settings)
            - [Kinds of copies, and how they came](copies)
            - [All shortcuts](keyboard)
            """)
        .Add("en", "copies", """
            # Kinds of copies
            A full copy has every file. The kinds below save time or room, and all of them give back the same files.
            > An example for a long subject of the help. [The project](https://github.com/24vlh/jsy-desktop)

            ## The three kinds
            | What you compare | Full | What changed | Mirror |
            | --- | --- | --- | --- |
            | Time each day | long | short | short |
            | Room | much | little | as much as the folder |
            | Older versions | yes | yes | no |

            ## How they came
            * 1951 | Tape | Whole tapes were copied by hand and kept in another building.
            * 1987 | Only what changed | Programs copied only new files at night. **Coming back took every tape.**
            * 2005 | Mirrors | A second drive always had the same files, and the same mistakes.
            *> Next year | Copies that nobody can change | Even a virus can't write to them.

            ## Which one to choose
            - For photos and letters, what changed is enough.
            - For a whole disk, make a full copy each month too.
            - A mirror alone is no copy. A file that you delete is gone there as well.

            ## Words
            **Version.** The file as it was on one day.

            **Mirror.** A second place with the same files.
            """)
        .Add("en", "backup", """
            # Backup plans
            A plan copies a folder **every day** or every week. It keeps the last ten copies.

            ## When a copy fails
            The page says so, and the copies before it stay. Check the drive and press `F5`.

            More is on [the page of the project](https://github.com/24vlh/jsy-desktop).
            """)
        .Add("en", "settings", """
            # Settings
            Changes count at once. **Reset** brings everything back as it was at first, and Undo takes that back.

            - The language changes the whole window.
            - Text can be up to 225 % of its usual size.
            """)
        .Add("ro", "start", """
            # Primii pași
            Galeria arată toate părțile bibliotecii. Nimic de aici nu îți schimbă fișierele.

            ## Privește în jur
            1. Deschide o pagină din fila ei sau cu `Ctrl+1`.
            2. Alege un rând. Panoul lui se deschide lângă listă.
            3. Apasă `F1` oriunde. Se deschide ajutorul pentru ce vezi.

            ## Mai departe
            - [Fă un plan de copii de siguranță](backup)
            - [Schimbă aspectul](settings)
            - [Felurile de copii de siguranță și cum au apărut](copies)
            - [Toate scurtăturile](keyboard)
            """)
        .Add("ro", "copies", """
            # Feluri de copii de siguranță
            O copie completă are toate fișierele. Felurile de mai jos economisesc timp sau loc și toate îți dau înapoi aceleași fișiere.
            > Un exemplu de subiect lung din ajutor. [Proiectul](https://github.com/24vlh/jsy-desktop)

            ## Cele trei feluri
            | Ce compari | Completă | Ce s-a schimbat | Oglindă |
            | --- | --- | --- | --- |
            | Timp în fiecare zi | mult | puțin | puțin |
            | Loc | mult | puțin | cât folderul |
            | Versiuni mai vechi | da | da | nu |

            ## Cum au apărut
            * 1951 | Banda | Benzi întregi erau copiate de mână și păstrate în altă clădire.
            * 1987 | Doar ce s-a schimbat | Noaptea, programele copiau doar fișierele noi. **Pentru recuperare trebuiau toate benzile.**
            * 2005 | Oglinzi | Un al doilea disc avea mereu aceleași fișiere și aceleași greșeli.
            *> Anul viitor | Copii pe care nu le poate schimba nimeni | Nici măcar un virus nu poate scrie peste ele.

            ## Pe care o alegi
            - Pentru fotografii și scrisori ajunge să copiezi ce s-a schimbat.
            - Pentru un disc întreg, fă și o copie completă în fiecare lună.
            - Doar o oglindă nu este o copie de siguranță. Un fișier pe care îl ștergi dispare și de acolo.

            ## Cuvinte
            **Versiune.** Fișierul așa cum era într-o anumită zi.

            **Oglindă.** Un al doilea loc cu aceleași fișiere.
            """)
        .Add("ro", "backup", """
            # Planuri de copii de siguranță
            Un plan copiază un folder **în fiecare zi** sau în fiecare săptămână. Păstrează ultimele zece copii.

            ## Când o copie nu reușește
            Pagina o spune, iar copiile dinainte rămân. Verifică discul și apasă `F5`.

            Mai multe găsești pe [pagina proiectului](https://github.com/24vlh/jsy-desktop).
            """)
        .Add("ro", "settings", """
            # Setări
            Schimbările se aplică imediat. **Resetează** aduce totul ca la început, iar Anulează revine la setările tale.

            - Limba schimbă toată fereastra.
            - Textul poate avea până la 225 % din mărimea obișnuită.
            """);
}
