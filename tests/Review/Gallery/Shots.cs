using System.IO;
using System.Windows;
using System.Windows.Controls;
using Gallery;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>Photographs the screens of the Gallery for a review. Usage: Pictures FOLDER [IDS or PART/OF] [LOOKS] [SIZES] [LANGUAGES]</summary>
internal static class Shots
{
    /// <summary>The menu of the third row.</summary>
    private const string Menu = "More for {0}";

    /// <summary>The screens that a reviewer also sees with large text, in English and in light: enough to judge the room.</summary>
    private static readonly HashSet<string> WithLargeText = ["Lists", "Question", "QuestionPassword", "Settings", "Help", "HelpSubject", "Locked", "OneTask", "Folder", "AddFolder", "ListMenu", "ListHidden", "ListAsk", "Ask", "Details", "Disks", "Plans", "PlansEnd", "Open", "Guide", "Facts", "FactsEnd", "Devices", "DevicesEnd", "PlanBackup", "Certificate", "PaperCode", "PaperEntry", "Choosing", "Paths", "Backup", "Buttons", "Fields", "LongTask", "TwoStops", "TwoStopsEnded", "MustFinish", "EqualNames", "Question", "QuestionPassword", "Commands"];

    [STAThread]
    private static int Main(string[] arguments) => Steady.Run(() => Take(arguments));

    private static int Take(string[] arguments)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var started = AppStart.Begin(app, new AppOptions("JSY Desktop") { LanguageCode = "en", From = typeof(Shots).Assembly, DataFolder = @"C:\Apps\JSY Desktop\Data", ShowError = Checks.Unexpected }, [])!;
        string part = arguments.Length > 1 ? arguments[1] : "";
        int wrong = 0, number = 0;
        static string Say(string words) => words == Menu ? Lang.Say(words, Lang.Say("Invoices")) : Lang.Say(words);
        // The tabs of the Gallery that are screens of the review too.
        (string, string)[] tabs = [("Lists and panels", "Lists"), ("Live list", "Live"), ("Details", "Details"), ("Plans", "Plans"), ("Answers", "Answers"), ("Guide", "Guide"), ("Facts and logs", "Keys"), ("Forms", "Login"), ("Choosing", "Choosing"), ("Devices", "Devices"), ("One task", "OneTask"), ("Long tasks", "LongTask"), ("Controls", "Buttons"), ("Feedback", "Messages"), ("Icons", "Symbols"), ("Typography", "Type"), ("Licences", "Licences"), ("Settings", "Settings"), ("Help", "Help")];
        void Shoot(string id, Action<Screen> open, bool withTabs = true, double height = 800, Func<Window>? make = null, params (string, string)[] links)
        {
            if (!Record.IsWanted(id, number++, part)) return;
            (string, string)[] leads = withTabs ? [.. links, .. tabs.Where(tab => tab.Item2 != id)] : links;
            Record New(Sizes sizes) => new Record(make ?? (() => new GalleryWindow(started)), Say).Add(id, open, sizes, leads, height: height, inEveryColour: sizes != Sizes.LargeText && id is "Lists" or "Buttons" or "Settings");
            string[] only = arguments.Length > 2 ? arguments[2..] : [];
            // A question is a window of its own in the middle of the screen. A narrow main window beside it shows nothing of it.
            wrong += New(id.StartsWith("Question", StringComparison.Ordinal) ? Sizes.Wide : Sizes.Wide | Sizes.Narrow).Run(arguments[0], id, only);
            bool asked = only.Length == 0 || Enum.Parse<Looks>(only[0]).HasFlag(Looks.Light) && (only.Length < 2 || Enum.Parse<Sizes>(only[1]).HasFlag(Sizes.LargeText)) && (only.Length < 3 || only[2].Split(',').Contains("en"));
            if (asked && WithLargeText.Contains(id)) wrong += New(Sizes.LargeText).Run(arguments[0], id, "Light", "LargeText", "en");
        }

        // The look
        Shoot("Colours", _ => { }, false, 860, () => new LookWindow(), ("Distances", "Distances"));
        Shoot("Distances", screen => screen.Page(Say("Distances")), false, 860, () => new LookWindow(), ("Colours", "Colours"));
        Shoot("Type", screen => screen.Page(Say("Typography")));
        Shoot("Symbols", screen => screen.Page(Say("Icons")));
        Shoot("Buttons", screen => screen.Page(Say("Controls")), height: 1000);
        Shoot("Messages", screen => screen.Page(Say("Feedback")), height: 900);
        // The window
        Shoot("Settings", screen => screen.Press(Say("Settings")).Wait(300), height: 1000, links: [("Close the panel", "<Lists")]);
        Shoot("Help", screen => screen.Press(Say("Help")).Wait(300), links: [("Close the panel", "<Lists")]);
        Shoot("HelpSubject", screen => { screen.Press(Say("Help")); ((HelpPanel)((AppShell)screen.Window).Panel!).Subject = "copies"; screen.Wait(300); }, links: [("Close the panel", "<Lists")]);
        Shoot("About", screen => screen.Press(Say("Settings")).Press(Lang.Say("about.title")).Wait(300), links: [("Close the panel", "<Settings")]);
        Shoot("Licences", screen => screen.Page(Say("Licences")));
        Shoot("Locked", screen => screen.Page(Say("Forms")).Press(Say("Lock the window")).Wait(300), false);
        Shoot("Unlock", screen => screen.Press(Lang.Say("keys.locked")).Wait(300), links: [("Close the panel", "<Lists")]);
        Shoot("OneTask", screen => screen.Page(Say("One task")));
        // Lists and panels
        Shoot("Lists", _ => { }, links: [(Menu, "ListMenu")]);
        Shoot("ListMenu", screen => screen.Menu(2));
        // What a row has no room for comes with the pointer and the keyboard.
        Shoot("ListHint", screen => screen.Over(screen.All<ListBoxItem>().Where(row => row.Focusable).ElementAt(4)).Wait(800));
        Shoot("ListTicks", screen => screen.Tick(0, 1));
        Shoot("ListHidden", screen => screen.Tick(0, 1, 3).Type(Say("Find a folder"), "t"));
        Shoot("ListAsk", screen => screen.Tick(0, 1, 3).Type(Say("Find a folder"), "t").Press(Say("Remove from the list")), links: [("Close the panel", "<ListHidden")]);
        Shoot("Live", screen => screen.Page(Say("Live list")).Wait(2500).Press(Say("Update every second")).Tick(0, 3).Type(Say("Find a computer"), "c"));
        Shoot("Folder", screen => screen.Row(2).Wait(300), links: [("Close the panel", "<Lists")]);
        Shoot("AddFolder", screen => screen.Press(Say("Add a folder…")).Wait(300), links: [("Close the panel", "<Lists")]);
        Shoot("ListUndo", screen => screen.Menu(2).Item(Say("Remove from the list")));
        Shoot("Ask", screen => screen.Menu(2).Item(Say("Delete the backups…")), links: [("Close the panel", "<Lists")]);
        // What stands on a page
        Shoot("Details", screen => screen.Page(Say("Details")), height: 1000);
        Shoot("Plans", screen => screen.Page(Say("Plans")), height: 1000);
        Shoot("PlansEnd", screen => screen.Page(Say("Plans")).End());
        Shoot("Open", screen => screen.Page(Say("Answers")).Press(Say("Open a document")).Wait(300));
        Shoot("Answers", screen => screen.Page(Say("Answers")));
        Shoot("AnswersEnd", screen => screen.Page(Say("Answers")).End());
        Shoot("Phone", screen => screen.Page(Say("Answers")).Press(Say("Steps on a phone")).Wait(300), links: [("Close the panel", "<Answers")]);
        Shoot("Guide", screen => screen.Page(Say("Guide")));
        Shoot("Facts", screen => screen.Page(Say("Facts and logs")));
        Shoot("FactsSupport", screen => screen.Page(Say("Facts and logs")).To(Say("A file for support")).Press(Say("Make a support file")).Wait(300), links: [("Close the panel", "<Facts")]);
        Shoot("FactsPrints", screen => screen.Page(Say("Facts and logs")).To(Say("Permission from Windows")));
        Shoot("FactsEnd", screen => screen.Page(Say("Facts and logs")).End());
        Shoot("Keys", screen => screen.Page(Say("Facts and logs")).To(Say("Who vouches for whom")));
        // Choosing and entering
        Shoot("Login", screen => screen.Page(Say("Forms")).Press(Say("Add login")).Press(Say("Add login")).Wait(300), links: [("Close the panel", "<Login")]);
        Shoot("PlanBackup", screen => screen.Page(Say("Forms")).Press(Say("Plan backup")).Wait(300), height: 1000, links: [("Close the panel", "<Login")]);
        Shoot("PaperCode", screen => screen.Page(Say("Forms")).Press(Say("Keep the code…")).Press(Lang.Say("paper.show")).Wait(300), links: [("Close the panel", "<Login")]);
        Shoot("PaperEntry", screen => { screen.Page(Say("Forms")).Press(Say("Enter the code…")).Wait(300); PaperEntry.Type(screen); }, links: [("Close the panel", "<Login")]);
        Shoot("Permission", screen => screen.Page(Say("Controls")).To(Say("Paths, records and permission")), links: [("Include file names in the report", "PermissionGiven")]);
        Shoot("PermissionGiven", screen => screen.Page(Say("Controls")).To(Say("Paths, records and permission")).Press(Say("Include file names in the report")), links: [("Include file names in the report", "Permission")]);
        Shoot("Certificate", screen => screen.Page(Say("Forms")).Press(Say("Make certificate")).Wait(300), links: [("Close the panel", "<Login")]);
        Shoot("Fields", screen => screen.Page(Say("Controls")).To(Say("Fields and choices")));
        Shoot("ControlsEnd", screen => screen.Page(Say("Controls")).End());
        Shoot("Choosing", screen => screen.Page(Say("Choosing")), links: [("Paths…", "Paths"), ("Look into a backup…", "Backup")]);
        Shoot("ChoosingFailed", screen => { screen.Page(Say("Choosing")).All<MenuButton>().First(menu => System.Windows.Automation.AutomationProperties.GetName(menu) == Say("States of the list")).Open(); screen.Wait(250).Item(Say("Failed without a list")).Wait(300); });
        Shoot("Calendar", screen =>
        {
            screen.Page(Say("Forms")).Press(Say("Make certificate")).Wait(300);
            screen.Press(screen.All<Button>().Select(System.Windows.Automation.AutomationProperties.GetName).First(name => name.StartsWith(Lang.Say("date.open"), StringComparison.Ordinal))).Wait(400);
        }, links: [("Close the panel", "<Login")]);
        Shoot("DropDowns", screen => { screen.Page(Say("Choosing")).Press(Say("Drop-downs…")).Wait(300).All<Picker<string>>().First().Open(); screen.Wait(400); }, links: [("Close the panel", "<Choosing")]);
        // The servers take a moment to arrive.
        Shoot("DropDownSearch", screen => { screen.Page(Say("Choosing")).Press(Say("Drop-downs…")).Wait(300).All<Picker<int>>().First().Open(); screen.Wait(2500); }, links: [("Close the panel", "<Choosing")]);
        Shoot("Backup", screen => screen.Page(Say("Choosing")).Press(Say("Look into a backup…")).Wait(300), links: [("Close the panel", "<Choosing")]);
        Shoot("Disks", screen => screen.Page(Say("Details")).To(Say("Which disks to connect")));
        Shoot("Paths", screen => { screen.Page(Say("Choosing")).Press(Say("Paths…")).All<PathField>().First(field => field.KeepsEarlier).Earlier = [@"D:\Keys\builds-2025.pem"]; screen.Wait(300); }, links: [("Close the panel", "<Choosing")]);
        Shoot("Devices", screen => screen.Page(Say("Devices")));
        Shoot("Cards", screen => screen.Page(Say("Devices")).To(Say("Choose a card or drive")));
        Shoot("DevicesEnd", screen => screen.Page(Say("Devices")).End());
        // Work and questions
        Shoot("LongTask", screen => screen.Page(Say("Long tasks")).Press(Say("Start copying")).Wait(6000), height: 900);
        Shoot("LongTaskFailed", screen => screen.Page(Say("Long tasks")).Press(Say("Show a failure too")).Press(Say("Start copying")).Wait(9500), height: 900);
        Shoot("TwoStops", screen => screen.Page(Say("Long tasks")).To(Say("Several parts, and two ways to stop")).Press(Say("Copy three folders")).Wait(3000), links: [("Equal names…", "EqualNames")]);
        Shoot("TwoStopsEnded", screen => screen.Page(Say("Long tasks")).To(Say("Several parts, and two ways to stop")).Press(Say("Copy three folders")).Wait(8000).Press(Say("Stop now")).Wait(500));
        Shoot("MustFinish", screen => screen.Page(Say("Long tasks")).To(Say("Work that has to finish")).Press(Say("Make the disk larger")).Wait(5500));
        Shoot("Waiting", screen => screen.Page(Say("Long tasks")).To(Say("Work that waits for something outside")).Press(Say("Wait for a device")).Wait(5000));
        Shoot("EqualNames", screen => screen.Page(Say("Long tasks")).Press(Say("Equal names…")).Wait(300), links: [("Close the panel", "<LongTask")]);
        Shoot("Question", screen => screen.Page(Say("Answers")).Press(Say("Let Git ask")));
        Shoot("QuestionPassword", screen => screen.Page(Say("Answers")).Press(Say("Let Git ask with a password")));
        Shoot("Leave", screen => { screen.Menu(2).Item(Say("Back up now")); screen.Window.Close(); });
        Shoot("Commands", screen => CommandSearch.Open((AppShell)screen.Window));
        return wrong;
    }
}
