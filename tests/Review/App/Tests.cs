using System.IO;
using System.Windows;
using FolderGuard;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>Photographs the example for a review. Usage: FolderGuard.Tests FOLDER [IDS or PART/OF]</summary>
internal static class Tests
{
    [STAThread]
    private static int Main(string[] arguments) => Steady.Run(() => Take(arguments));

    private static int Take(string[] arguments)
    {
        // The settings show this place, so it is one that a person would choose.
        var place = Directory.CreateDirectory(@"C:\Apps\Folder Guard");
        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var started = AppStart.Begin(app, FolderGuard.Program.Options with { DataFolder = Path.Combine(place.FullName, "Data"), LanguageCode = "en", ShowError = Checks.Unexpected }, [])!;
            (string, string)[] header = [("Get files back…", "BackAll"), ("Settings", "Settings")], all = [("History", "History"), .. header];
            MainWindow Make(Story story, string? hold = null) => new(started, new SampleGuard(story, hold), story == Story.First);
            var makers = new Dictionary<string, Func<MainWindow>>
            {
                ["Start"] = () => Make(Story.First), ["FirstSaving"] = () => Make(Story.First, "pictures"), ["FirstSaved"] = () => Make(Story.First), ["Saving"] = () => Make(Story.Well, "photos"), ["Stopped"] = () => Make(Story.Well, "photos"),
                ["Failed"] = () => Make(Story.Full), ["MakeRoom"] = () => Make(Story.Full), ["MakeRoomReady"] = () => Make(Story.Full), ["SavedAgain"] = () => Make(Story.Full)
            };
            string part = arguments.Length > 1 ? arguments[1] : "";
            int wrong = 0, number = 0;
            void Shoot(string id, Action<Screen> open, params (string, string)[] links)
            {
                if (!Record.IsWanted(id, number++, part)) return;
                // The first page looks different on a whole screen, and it shows best what large text does. With the settings and the buttons of the Gallery it also shows every colour.
                var sizes = id == "Home" ? Sizes.All : Sizes.Wide | Sizes.Narrow;
                wrong += new Record(makers.GetValueOrDefault(id, () => Make(Story.Well)), Say).Add(id, open, sizes, links, inEveryColour: id is "Home" or "Settings").Run(arguments[0], id);
            }
            static void Save(Screen screen) => screen.Press(Say("Save now")).Wait(4500);
            // Every tick box of the panel has the name of its file or folder.
            const string drawings = "Drawings for the new studio", portrait = "Portrait for the exhibition.jpg";
            // A button leads to another screen only where both tell the same story, with the same numbers.
            const string yesterday = "Get files from the copy of {0}", deleteFour = "Delete {0} old copies and save", getOne = "Get {0} files back";
            // The words as the window says them now. The English ones are the key.
            static string Say(string words) => words switch
            {
                yesterday => Lang.Say(words, Lang.When(Lang.Now.Date.AddDays(-1).AddHours(7.5))), deleteFour => Lang.Count(words, 4), getOne => Lang.Count(words, 1), _ => Lang.Say(words)
            };
            void Yesterday(Screen screen) => screen.Row(2).Wait(400).Press(Say(yesterday)).Wait(700);

            Shoot("Start", _ => { }, ("Start saving", "FirstSaving"));
            Shoot("FirstSaving", screen => screen.Press(Say("Start saving")).Wait(3500));
            Shoot("FirstSaved", screen => screen.Press(Say("Start saving")).Wait(6500));
            Shoot("Home", _ => { }, [("Save now", "Saving"), ("Photos", "Folder"), .. all]);
            Shoot("Saving", Save, ("Stop saving", "Stopped"));
            Shoot("Stopped", screen => { Save(screen); screen.Press(Say("Stop saving")).Wait(500); });
            Shoot("Failed", _ => { }, ("Make room…", "MakeRoom"));
            Shoot("MakeRoom", screen => screen.Press(Say("Make room…")).Wait(400), ("Tick " + drawings, "MakeRoomReady"), ("Cancel", "<Failed"), ("Close the panel", "<Failed"));
            Shoot("MakeRoomReady", screen => { screen.Press(Say("Make room…")).Wait(400); screen.Press(Say(drawings)).Wait(200); }, (deleteFour, "SavedAgain"), ("Cancel", "<Failed"), ("Close the panel", "<Failed"));
            Shoot("SavedAgain", screen => { screen.Press(Say("Make room…")).Wait(400); screen.Press(Say(drawings)).Wait(200); screen.Press(Say(deleteFour)).Wait(3500); });
            Shoot("Folder", screen => screen.Row(2).Wait(400), (yesterday, "Back"), ("Close the panel", "<Home"));
            Shoot("BackAll", screen => screen.Press(Say("Get files back…")).Wait(700), ("Cancel", "<Home"), ("Close the panel", "<Home"));
            Shoot("Back", screen => { Yesterday(screen); screen.Press(Say(portrait)).Wait(200); }, (getOne, "BroughtBack"), ("Cancel", "<Folder"), ("Close the panel", "<Folder"));
            Shoot("BroughtBack", screen => { Yesterday(screen); screen.Press(Say(portrait)).Wait(200); screen.Press(Say(getOne)).Wait(500); });
            Shoot("History", screen => screen.Page(Say("History")), [("Folders", "Home"), .. header]);
            Shoot("Settings", screen => screen.Press(Say("Settings")).Wait(400), ("Close the panel", "<Home"));
            return wrong;
        }
        finally { try { place.Delete(true); } catch (IOException) { } }
    }
}
