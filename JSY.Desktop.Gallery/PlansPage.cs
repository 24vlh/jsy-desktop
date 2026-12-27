using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>Moving a disk: what goes where, whether it fits, what was chosen, and what happened before.</summary>
public sealed class PlansPage
{
    private readonly AppShell shell;
    private readonly Route route;
    private readonly Command move, connect;
    private readonly Cluster buttons;

    public PlansPage(AppShell shell)
    {
        this.shell = shell;
        route = new Route(new PanelLine("disk", Lang.Say("Data disk"), Lang.Say(@"D:\Disks\data.vhdx")), new PanelLine("usbDrive", Lang.Say("Portable drive"), "E: · 256 GB", new Button { Content = Lang.Say("Choose…") }));
        var loop = new Route(new PanelLine("terminal", "Ubuntu 24.04", Lang.Say("Port 22")), new PanelLine("server", Lang.Say("Build server"), "builds.example")) { State = RouteState.NotConnected };
        move = new Command(Lang.Say("Move the disk"), Move, "attachDisk");
        buttons = new Cluster(move.Button(Look.Main));
        connect = new Command(Lang.Say("Connect"), () =>
        {
            bool open = loop.State == RouteState.Connected;
            loop.State = open ? RouteState.NotConnected : RouteState.Connected;
            connect!.Words = Lang.Say(open ? "Connect" : "Disconnect");
        }, "connection");

        var room = new Meter(118d / 256, Lang.Say("118 GB now, {0} GB more, of 256 GB", 42)) { More = 42d / 256 };
        var format = new ComboBox { ItemsSource = (string[])["ext4", "btrfs", "xfs"], SelectedIndex = 0 };
        var size = new ComboBox { ItemsSource = (string[])["42 GB", "128 GB", "256 GB"], SelectedIndex = 0 };
        var values = new Summary(Lang.Say("Size and format"), () => Lang.Say("{0}, {1}, grows with its content", size.SelectedItem, format.SelectedItem), new Stack(new Field(Lang.Say("_Size"), size), new Field(Lang.Say("_Format"), format)));
        size.SelectionChanged += (_, _) =>
        {
            int gigabytes = int.Parse(((string)size.SelectedItem).Split(' ')[0]);
            (room.More, room.Text) = (gigabytes / 256d, Lang.Say("118 GB now, {0} GB more, of 256 GB", gigabytes));
        };
        var whole = Choice.Card("way", "attachDisk", Lang.Say("Move"), Lang.Say("The disk is only at the new place afterwards."));
        whole.IsChecked = true;

        Content = new ContentPage(
            new Stack(
                Words.Heading(Lang.Say("Move a disk")),
                route,
                Choice.Cards(Lang.Say("How"), whole, Choice.Card("way", "copy", Lang.Say("Copy"), Lang.Say("The old one stays as it is.")), Choice.Card("way", "link", Lang.Say("Leave it there"), Lang.Say("Only the entry in the list changes."))),
                room,
                values,
                buttons,
                Words.Heading(Lang.Say("Connection")),
                loop,
                connect.Button(),
                Words.Section(Lang.Say("Good to know")),
                new LineDisclosure("information", Lang.Say("What happens while it moves"), Lang.Say("Linux has to be stopped"), Words.Body(Lang.Say("Programs that use the disk must be closed first. The disk is read and written once, and then compared. The old file goes away only after that."))),
                new LineDisclosure("information", Lang.Say("What else is on the drive"), Lang.Say("It stays as it is"), Words.Body(Lang.Say("The backup holds only this disk. Copy other files yourself if you need them twice.")))) { Gap = Gap.Wide },
            new Stack(
                Words.Section(Lang.Say("History")),
                new Timeline(
                    new TimelinePoint(State.Normal, Lang.Say("Next backup"), Lang.Say("Tomorrow at 09:00"), Lang.Say("Into the folder Backups")) { IsAhead = true },
                    new TimelinePoint(State.Active, Lang.Say("Backup saved"), Lang.When(DateTime.Today.Add(new(9, 2, 0)), alone: true), Lang.Say("{0}, compared", Lang.Size(41.8 * (1 << 30))), ShowLink(Lang.Say("Open"))),
                    new TimelinePoint(State.Caution, Lang.Say("Backup skipped"), Lang.When(DateTime.Today.AddHours(-15), alone: true), Lang.Say("The drive was not connected")),
                    new TimelinePoint(State.Active, Lang.Say("Disk connected"), Lang.Say("2 Dec"), Lang.Say("By Ubuntu 24.04")) { Glyph = "connection" },
                    new TimelinePoint(State.Normal, Lang.Say("Plan created"), Lang.Say("1 Dec"))),
                Words.Section(Lang.Say("In use by")),
                new PanelLine("terminal", "Ubuntu 24.04", Lang.Say("Loaded"), ShowLink(Lang.Say("Unload"))) { DetailState = State.Active },
                new PanelLine("terminal", "Debian", Lang.Say("Not loaded"), ShowLink(Lang.Say("Load"))) { DetailState = State.Inactive },
                Words.Section(Lang.Say("Room on both drives")),
                new Meter(.64, Lang.Say("C: 164 GB used, 38 GB can be freed, of 256 GB")) { More = -38d / 256 },
                new Meter(.81, Lang.Say("E: 207 GB used, 61 GB more needed, of 256 GB")) { More = 61d / 256 }));
    }

    public UIElement Content { get; }

    private static Button ShowLink(string words)
    {
        var link = new Button { Content = words };
        link.SetResourceReference(FrameworkElement.StyleProperty, "Link");
        return link;
    }

    private async Task Free(Job job)
    {
        await job.Ended;
        move.Off = null;
    }

    private void Move()
    {
        var job = new Job(Lang.Say("Move the data disk"), async (work, stop) =>
        {
            for (int part = 0; part <= 420; part += 7)
            {
                work.Report(part * 100_000_000L, 42_000_000_000, "bytes");
                await Task.Delay(120, stop);
            }
        }) { StopWords = Lang.Say("Stop moving") };
        route.Follow(job, Lang.Say("Moving"));
        while (buttons.Children.Count > 1) buttons.Children.RemoveAt(1);
        buttons.Children.Add(new JobView(job).StopButton());
        move.Off = Lang.Say("The disk is already moving.");
        shell.Jobs.Start(job);
        _ = Free(job);
    }
}
