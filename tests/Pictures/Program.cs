using System.IO;
using System.Windows;
using System.Windows.Controls;
using Gallery;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>Photographs every screen of the Gallery, or goes through all of them with Tab. Usage: Pictures FOLDER [PART/OF] [LANGUAGES] [LOOKS, tour or widths] [SIZES]</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        string folder = arguments[0], part = arguments.Length > 1 ? arguments[1] : "1/1";
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var started = AppStart.Begin(app, new AppOptions("JSY pictures") { LanguageCode = "en", From = typeof(Program).Assembly, DataFolder = Path.Combine(folder, "data"), ShowError = Checks.Unexpected }, [])!;
        string[] languages = arguments.Length > 2 ? arguments[2].Split(',') : [.. Lang.Known];
        // The way with Tab and the widths take the first one.
        started.LanguageCode = languages[0];
        var pictures = new Pictures(() => new GalleryWindow(started));

        // The same picture on every day.
        Validity.Today = new DateTime(2026, 12, 24, 10, 0, 0);

        foreach (string page in (string[])["Lists and panels", "Details", "Plans", "Answers", "Guide", "Facts and logs", "Forms", "Choosing", "Devices", "One task", "Long tasks", "Controls"]) pictures.Add(Short(page), screen => screen.Page(Say(page)));
        if (arguments.Length > 3 && arguments[3] == "widths")
        {
            // Each page once, and what stands in a panel or beside the name. The other pictures show the same pages in other states.
            foreach (string page in (string[])["Feedback", "Icons", "Typography", "Licences"]) pictures.Add(Short(page), screen => screen.Page(Say(page)));
            return pictures
                .Add("panel", screen => screen.Row(2))
                .Add("settings", screen => screen.Press(Say("Settings")))
                .Add("guide-panel", screen => screen.Page(Say("Answers")).Press(Say("Guide in a panel")))
                .Add("certificate", screen => screen.Page(Say("Forms")).Press(Say("Make certificate")))
                .Add("open", screen => screen.Page(Say("Answers")).Press(Say("Open a document")))
                .Add("contents", screen => screen.Page(Say("Choosing")).Press(Say("Look into a backup…")))
                .Add("equal-names", screen => screen.Page(Say("Long tasks")).Press(Say("Equal names…")))
                .Add("folders", screen => screen.Page(Say("Long tasks")).Press(Say("Copy three folders")))
                .Widths(part);
        }
        foreach (string page in (string[])["Feedback", "Icons", "Typography", "Licences"]) pictures.Add(Short(page), screen => screen.Page(Say(page)), Sizes.Wide | Sizes.Narrow);
        pictures
            .Add("panel", screen => screen.Row(2))
            .Add("form", screen => screen.Press(Say("Add a folder…")))
            .Add("menu", screen => screen.Menu(2))
            .Add("ticks", screen => screen.Tick(0, 1), Sizes.Wide | Sizes.Narrow)
            // The search hides one of the three.
            .Add("ticks-hidden", screen => screen.Tick(0, 1, 3).Type(Say("Find a folder"), "t"), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            // One of the four is hidden, so the question comes before the removal and names both numbers.
            .Add("ticks-question", screen => screen.Tick(0, 1, 3).Type(Say("Find a folder"), "t").Press(Say("Remove from the list")), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("ticks-only", screen => screen.Tick(0, 1, 3).Press(Lang.Say("list.onlyTicked")), Sizes.Wide | Sizes.Narrow)
            .Add("running", screen => screen.Menu(2).Item(Say("Back up now")).Menu(3).Item(Say("Back up now")).Wait(2500), Sizes.Wide | Sizes.Narrow)
            .Add("undo", screen => screen.Menu(2).Item(Say("Remove from the list")), Sizes.Wide | Sizes.Narrow)
            .Add("ask", screen => screen.Menu(2).Item(Say("Delete the backups…")))
            .Add("lock", screen => screen.Page(Say("Forms")).Press(Say("Lock the window")))
            .Add("settings", screen => screen.Press(Say("Settings")))
            .Add("help", screen => screen.Press(Say("Help")))
            .Add("help-long", screen => { screen.Press(Say("Help")); ((HelpPanel)((AppShell)screen.Window).Panel!).Subject = "copies"; }, height: 1000)
            .Add("help-wide", screen => { screen.Press(Say("Help")); ((HelpPanel)((AppShell)screen.Window).Panel!).Subject = "copies"; screen.Wait(200); if (!((AppShell)screen.Window).Layout.IsNarrow) screen.Press(Lang.Say("help.wide")); }, Sizes.Wide, height: 1000)
            .Add("about", screen => screen.Press(Say("Settings")).Press(Lang.Say("about.title")), Sizes.Wide)
            .Add("search", screen => CommandSearch.Open((AppShell)screen.Window), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("guide-panel", screen => screen.Page(Say("Answers")).Press(Say("Guide in a panel")))
            .Add("phone", screen => screen.Page(Say("Answers")).Press(Say("Steps on a phone")), Sizes.Wide | Sizes.Narrow)
            .Add("task", screen => screen.Page(Say("Long tasks")).Press(Say("Start copying")).Wait(6000), height: 900)
            .Add("whole", _ => { }, Sizes.Full)
            .Add("details-end", screen => screen.Page(Say("Details")).End(), Sizes.Wide | Sizes.LargeText)
            .Add("facts-chain", screen => screen.Page(Say("Facts and logs")).To(Say("Who vouches for whom")), Sizes.Wide | Sizes.Narrow)
            .Add("facts-end", screen => screen.Page(Say("Facts and logs")).End(), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("login", screen => screen.Page(Say("Forms")).Press(Say("Add login")))
            .Add("login-wrong", screen => screen.Page(Say("Forms")).Press(Say("Add login")).Press(Say("Add login")), Sizes.Wide | Sizes.Narrow)
            .Add("certificate", screen => screen.Page(Say("Forms")).Press(Say("Make certificate")))
            .Add("plan-backup", screen => screen.Page(Say("Forms")).Press(Say("Plan backup")))
            .Add("unlock", screen => screen.Press(Lang.Say("keys.locked")), Sizes.Wide | Sizes.Narrow)
            .Add("choosing-end", screen => screen.Page(Say("Choosing")).End(), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("devices-work", screen => screen.Page(Say("Devices")).To(Say("A guide that ends with its result")), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("answers-end", screen => screen.Page(Say("Answers")).End(), Sizes.Wide | Sizes.Narrow)
            .Add("plans-end", screen => screen.Page(Say("Plans")).End(), Sizes.Wide | Sizes.LargeText)
            .Add("controls-end", screen => screen.Page(Say("Controls")).End(), Sizes.Wide)
            .Add("controls-consent", screen => screen.Page(Say("Controls")).To(Say("Paths, records and permission")), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("controls-fields", screen => screen.Page(Say("Controls")).To(Say("Fields and choices")), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            // After two updates the switch is turned off, so the list rests while it is photographed.
            .Add("live", screen => screen.Page(Say("Live list")).Wait(2500).Press(Say("Update every second")))
            .Add("live-ticks", screen => screen.Page(Say("Live list")).Wait(2500).Press(Say("Update every second")).Tick(0, 3).Type(Say("Find a computer"), "c"), Sizes.Wide | Sizes.Narrow)
            .Add("choosing-earlier", screen => { screen.Page(Say("Choosing")).Press(Say("Paths…")).All<PathField>().First(field => field.KeepsEarlier).Earlier = [@"D:\Keys\builds-2025.pem"]; screen.Wait(); }, Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("contents", screen => screen.Page(Say("Choosing")).Press(Say("Look into a backup…")))
            .Add("contents-search", screen => screen.Page(Say("Choosing")).Press(Say("Look into a backup…")).Type(Lang.Say("content.search"), Say("Changed since")), Sizes.Wide | Sizes.Narrow)
            .Add("details-disks", screen => screen.Page(Say("Details")).To(Say("Which disks to connect")), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("equal-names", screen => screen.Page(Say("Long tasks")).Press(Say("Equal names…")))
            .Add("folders", screen => screen.Page(Say("Long tasks")).To(Say("Several parts, and two ways to stop")).Press(Say("Copy three folders")).Wait(3000), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("folders-later", screen => screen.Page(Say("Long tasks")).To(Say("Several parts, and two ways to stop")).Press(Say("Copy three folders")).Wait(1500).Press(Lang.Say("Stop after {0}", Say("Documents"))), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("must-finish", screen => screen.Page(Say("Long tasks")).To(Say("Work that has to finish")).Press(Say("Make the disk larger")).Wait(5500), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("folders-stopped", screen => screen.Page(Say("Long tasks")).To(Say("Several parts, and two ways to stop")).Press(Say("Copy three folders")).Wait(8000).Press(Say("Stop now")).Wait(500), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("devices-choice", screen => screen.Page(Say("Devices")).To(Say("Choose a card or drive")), Sizes.Wide | Sizes.Narrow)
            .Add("question", screen => screen.Page(Say("Answers")).Press(Say("Let Git ask")), Sizes.Wide | Sizes.LargeText, 1500, 960)
            .Add("question-password", screen => screen.Page(Say("Answers")).Press(Say("Let Git ask with a password")), Sizes.Wide | Sizes.LargeText, 1500, 960)
            .Add("move", screen => screen.Page(Say("Plans")).Press(Say("Move the disk")).Wait(2000), Sizes.Wide, 1500, 960)
            .Add("paper", screen => screen.Page(Say("Forms")).Press(Say("Keep the code…")))
            .Add("paper-shown", screen => screen.Page(Say("Forms")).Press(Say("Keep the code…")).Press(Lang.Say("paper.show")), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("open", screen => screen.Page(Say("Answers")).Press(Say("Open a document")), Sizes.Usual, 1240)
            .Add("open-short", screen => { screen.Page(Say("Answers")).Press(Say("Open a document")); ((SymbolText)((MenuButton)((AppShell)screen.Window).Header.Context!).Content).Text = "Contract.pdf"; }, Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("paper-entry", screen => Enter(screen.Page(Say("Forms")).Press(Say("Enter the code…"))))
            .Add("devices-end", screen => screen.Page(Say("Devices")).End(), Sizes.Wide | Sizes.Narrow | Sizes.LargeText)
            .Add("leave", screen => { screen.Menu(2).Item(Say("Back up now")); screen.Window.Close(); }, Sizes.Wide);
        // What the printer gets.
        var sheet = new PaperSheet("Recovery code") { Detail = "Vault Example, 24 December 2026", Lines = ["It opens the vault without the password.", "Keep it away from this computer, where nobody else finds it."] };
        var paper = new PaperCode(sheet, () => new Secret(string.Join(' ', FormsPage.Groups))).Paper(794, 1123).Pages[0].GetPageRoot(false);
        var drawn = new System.Windows.Media.Imaging.RenderTargetBitmap(794, 1123, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        drawn.Render(paper);
        using (var file = File.Create(Path.Combine(Directory.CreateDirectory(folder).FullName, "paper-printed.png")))
        {
            var picture = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(drawn) } };
            picture.Save(file);
        }
        string looks = arguments.Length > 3 ? arguments[3] : "All";
        return looks == "tour" ? pictures.Tour(Path.Combine(folder, "tour.txt"), part) : pictures.Run(folder, part, Enum.Parse<Looks>(looks), arguments.Length > 4 ? Enum.Parse<Sizes>(arguments[4]) : Sizes.All, languages);
    }

    /// <summary>The words as the window says them now. The English ones are the key.</summary>
    private static string Say(string words) => Lang.Say(words);

    /// <summary>Two groups are right, the third is wrong, and the rest is still empty.</summary>
    private static void Enter(Screen screen)
    {
        TextBox[] boxes = [.. screen.All<TextBox>().Where(box => Checks.Parts<PaperCodeField>(screen.Window).Any(field => field.IsAncestorOf(box)))];
        string[] groups = [.. FormsPage.Groups];
        (boxes[0].Text, boxes[1].Text, boxes[2].Text) = (groups[0], groups[1], groups[3][..3] + groups[0][3..]);
        boxes[2].Focus();
    }

    private static string Short(string page) => page.ToLowerInvariant().Replace(' ', '-');
}
