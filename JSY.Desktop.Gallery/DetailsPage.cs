using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>The parts of a panel on one page: facts, lines and choices. Nothing on this computer is read or changed.</summary>
public sealed class DetailsPage : Grid
{
    private readonly TextBlock said = Words.Small(Lang.Say("Press a button to see what it does."));

    public DetailsPage() => Children.Add(new ContentPage(new Stack(Words.Title(Lang.Say("Details")), said, Begin(), Choices()) { Gap = Gap.Wide }, Facts()));

    private Button Link(string text, string name = "")
    {
        var button = new Button { Content = text };
        if (name.Length > 0) AutomationProperties.SetName(button, name);
        button.SetResourceReference(StyleProperty, "Link");
        button.Click += (_, _) => said.Text = Lang.Say("{0}. Example only, nothing changed.", name.Length > 0 ? name : text);
        return button;
    }

    /// <summary>Four ways of the same rank that act at once, and what a person wants to know before.</summary>
    private Stack Begin()
    {
        LineButton Way(string glyph, string words, string detail) => new(new Command(words, () => said.Text = Lang.Say("{0}. Example only, nothing changed.", words), glyph), detail);
        return new Stack(
            Words.Section(Lang.Say("Begin with one press")),
            new ActionCards(
                Way("attachDisk", Lang.Say("Open a disk…"), Lang.Say("One or several files that exist.")),
                Way("add", Lang.Say("Create a disk…"), Lang.Say("An empty one, in a folder of your choice.")),
                Way("search", Lang.Say("Find disks…"), Lang.Say("In a folder and everything below it.")),
                Way("restore", Lang.Say("Restore a backup…"), Lang.Say("As a new disk. The old one stays."))),
            Words.Section(Lang.Say("At a glance")),
            new FactGrid(
                new Fact(Lang.Say("State"), new RowState { State = State.Active, Label = Lang.Say("Ready") }),
                new Fact(Lang.Say("Size"), Lang.Size(64d * (1 << 30))),
                new Fact(Lang.Say("Free"), Lang.Size(37d * (1 << 30))),
                new Fact(Lang.Say("Last backup"), new RowState { State = State.Caution, Label = Lang.Say("Never") }),
                new Fact(Lang.Say("Format"), "VHDX"),
                new Fact(Lang.Say("Opens with Windows"), Lang.Say("No"))));
    }

    private Stack Facts()
    {
        var used = new Fact(Lang.Say("Last used"), Lang.Say("Never"));
        used.SetButtons(Link(Lang.Say("Test the key")));
        var log = new OutputText { Height = 120 };
        AutomationProperties.SetName(log, Lang.Say("Log"));
        log.AddLine(Lang.Say("10:02  The key was read.\n10:02  The server accepted it."));
        var place = new LineButton("openFolder", Lang.Say("Show the file"), Lang.Say(@"D:\Keys\studio"));
        place.Click += (_, _) => said.Text = Lang.Say("{0}. Example only, nothing changed.", Lang.Say("Show the file"));
        var old = new LineButton("restore", Lang.Say("Earlier versions"), Lang.Say("Every change keeps a copy of the file before it."), Lang.Count("files", 3));
        old.Click += (_, _) => said.Text = Lang.Say("{0}. Example only, nothing changed.", Lang.Say("Earlier versions"));
        return new Stack(
            Words.Section(Lang.Say("A key")),
            new Fact(Lang.Say("Fingerprint"), "SHA256:uW1x0mVd3Yb8q5nJp7Zr2sTk9LcAeHf4GiQoBvCwXyU") { CanCopy = true },
            new Fact(Lang.Say("Comment"), "studio@example") { CanCopy = true },
            new Fact(Lang.Say("Passphrase"), new RowState { State = State.Caution, Label = Lang.Say("None"), Detail = Lang.Say("Anyone with the file can use the key.") }),
            used,
            Words.Section(Lang.Say("Used by")),
            new PanelLine("server", Lang.Say("Build server"), Lang.Say("builds.example, port 22"), Link(Lang.Say("Unload"), Lang.Say("Unload Build server"))),
            new PanelLine("laptop", Lang.Say("Laptop in the studio"), Lang.Say("Connected"), new RowState { State = State.Active, Label = Lang.Say("Ready") }),
            new PanelLine("warning", Lang.Say("Old server"), Lang.Say("It answers with another key than before."), Link(Lang.Say("Compare both keys and choose one of them"))) { State = State.Caution },
            place, old,
            Words.Section(Lang.Say("Outside this window")),
            new LineButton(new Command(Lang.Say("The folder of the Gallery"), () => Outside.Folder(AppData.ProgramFolder), "openFolder"), Lang.Say("Opens in File Explorer")),
            new LineButton(new Command(Lang.Say("What starts with Windows"), () => Outside.WindowsPage("ms-settings:startupapps"), "adjustments"), Lang.Say("Opens the settings of Windows")),
            new LineButton(new Command(Lang.Say("Copy the address"), () => Command.Copy("builds.example:22", Lang.Say("The address is copied.")), "copy"), "builds.example:22"),
            new Disclosure(Lang.Say("Show the log"), Lang.Say("Hide the log"), log));
    }

    private static Stack Choices()
    {
        var folder = new TextBox { Text = Lang.Say(@"D:\Backups") };
        var ticked = Choice.Tick(Lang.Say("Contracts"), Lang.Count("files", 312));
        ticked.IsChecked = true;
        // The first try is refused, so the switch goes back by itself and says why.
        bool keeps = false, tried = false;
        var keep = Choice.Switch(Lang.Say("Keep deleted files for 30 days"), Lang.Say("The server decides. Its first answer is No."), () => keeps, async on =>
        {
            await Task.Delay(1500);
            if (!tried)
            {
                tried = true;
                throw new InvalidOperationException(Lang.Say("The server refused it, because another change was running. Try again."));
            }
            keeps = on;
        });
        return new Stack(
            Words.Section(Lang.Say("Where the copy goes")),
            Choice.Group(Lang.Say("Place"),
                Choice.Pick("place", Lang.Say("Next to the original"), Lang.Say("Fast, but a broken disk takes both.")),
                Choice.With(Choose(Choice.Pick("place", Lang.Say("Another folder"), Lang.Say("For example on a second disk."))),
                    new PathField(Lang.Say("Folder"), folder, now => Lang.Say(now == Lang.Say(@"D:\Backups") ? @"E:\Archive" : @"D:\Backups"))),
                Choice.Pick("place", Lang.Say("A server"))),
            Choice.Tick(Lang.Say("Check the copy"), Lang.Say("Reads every file again. It takes as long as the copy.")),
            Choice.Tick(Lang.Say("Shut down after it")),
            keep,
            Words.Section(Lang.Say("Room on the disks")),
            new Meter(.42, Lang.Say("Card: 26.9 of 64 GB used")),
            new Meter(.96, Lang.Say("Stick: 61.4 of 64 GB used")),
            Words.Section(Lang.Say("What the copy contains")),
            new PanelLine(Choice.Tick(Lang.Say("Documents"), Lang.Count("files", 1284)), Lang.Size(2.1 * (1 << 30))),
            new PanelLine(Choice.Tick(Lang.Say("Pictures"), Lang.Count("files", 9310)), Lang.Size(48d * (1 << 30))),
            new PanelLine(ticked, new RowState { SymbolName = "lock", Label = Lang.Say("Needs a password") }, new Field(Lang.Say("_Password of Contracts"), new PasswordBox())),
            Words.Section(Lang.Say("Which disks to connect")),
            Disk(Lang.Say("Data disk"), "/mnt/data", ticked: true), Disk(Lang.Say("Archive 2019"), "/mnt/archive", ticked: true), Disk(Lang.Say("Photos"), "/mnt/photos", ticked: false));

        // Two values for each of several disks. They are there only while the disk is ticked.
        static PanelLine Disk(string name, string folder, bool ticked)
        {
            var tick = Choice.Tick(name);
            tick.IsChecked = ticked;
            var linux = new ComboBox { ItemsSource = (string[])["Ubuntu 24.04", "Debian"], SelectedIndex = 0 };
            return new PanelLine(tick, Lang.Size(48d * (1 << 30)), new FieldPair(new Field("Linux", linux), new Field(Lang.Say("Folder"), new TextBox { Text = folder }), threshold: 280));
        }
    }

    private static RadioButton Choose(RadioButton button)
    {
        button.IsChecked = true;
        return button;
    }
}
