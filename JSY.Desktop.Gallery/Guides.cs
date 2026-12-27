using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>
/// Two guides: one makes something from what the person says, the other leads through work. Each has the main button of its page, so they stand on different pages. All data is made up.
/// </summary>
internal static class Guides
{
    /// <summary>The page with nothing but the guide.</summary>
    public static UIElement Page(AppShell shell) => new ListPage(new Stack(
        Words.Heading(Lang.Say("A guide on a page")),
        new Border { Child = Plan(shell, () => shell.Tell(Outcome.Information, Lang.Say("On a page the guide stays where it is."))), Height = 420 }));

    /// <summary>The second step takes a moment to check, and the third is left out for a copy on this computer.</summary>
    /// <param name="later">What "Do it later" does. In a panel it closes the panel.</param>
    public static Guide Plan(AppShell shell, Action later)
    {
        var name = new TextBox();
        var nameField = new Field(Lang.Say("_Name"), name, Lang.Say("It names the folder too."));
        var path = new TextBox { Text = Lang.Say(@"D:\Backups") };
        var pathField = new Field(Lang.Say("_Folder"), path, Lang.Say("Type \"full\" to see a check that fails."));
        var server = Choice.Tick(Lang.Say("Send a second copy to a server"));
        var address = new TextBox();
        var addressField = new Field(Lang.Say("_Address"), address);
        var made = new Guide(new Command(Lang.Say("Create the backup plan"), async () =>
        {
            await Task.Delay(1500);
            shell.Tell(Outcome.Verified, Lang.Say("The plan \"{0}\" was created. This is an example.", name.Text));
        })) { Later = later };
        made.AddStep(Lang.Say("Name"), new Stack(nameField), () => nameField.Error = name.Text.Trim().Length > 0 ? "" : Lang.Say("Give the plan a name.")).Summary = () => name.Text;
        made.AddStep(Lang.Say("Place"), new Stack(pathField, server), async () =>
        {
            await Task.Delay(700);
            return pathField.Error = path.Text.Contains(Lang.Say("full"), StringComparison.OrdinalIgnoreCase) ? Lang.Say("This drive has no room for the backup.") : "";
        }).Summary = () => path.Text;
        var second = made.AddStep(Lang.Say("Server"), new Stack(addressField), () => addressField.Error = address.Text.Trim().Length > 0 ? "" : Lang.Say("Say where the second copy goes."));
        second.Summary = () => address.Text;
        second.IsHidden = true;
        server.Checked += (_, _) => second.IsHidden = false;
        server.Unchecked += (_, _) => second.IsHidden = true;
        var daily = Choice.Pick("when", Lang.Say("Every day"));
        daily.IsChecked = true;
        made.AddStep(Lang.Say("Time"), new Stack(Choice.Group(Lang.Say("When"), daily, Choice.Pick("when", Lang.Say("Every week"))))).Summary = () => Lang.Say(daily.IsChecked == true ? "Every day" : "Every week");
        return made;
    }

    /// <summary>The steps stand above, one button is red, one step goes on by itself, and the last page is the result.</summary>
    public static Guide Card()
    {
        Guide? made = null;
        made = new Guide(new Command(Lang.Say("Write another card"), () => { made!.Step = 0; })) { StepsAbove = true, HasSummary = false };
        var bar = new ProgressStep(Lang.Say("Write the card"), StepState.Waiting);
        var card = made.AddStep(Lang.Say("Card"), new Stack(new PanelLine("sdCard", "SanDisk Ultra, 64 GB", Lang.Say("F:, 12 files from a camera")) { IsBoxed = true }, new Fact(Lang.Say("Goes onto the card"), Lang.Say("Home server 1.2, {0}", Lang.Size(2.1 * (1 << 30)))), Words.Body(Lang.Say("The 12 files on this card will be erased. No other disk is touched."))));
        (card.IsDanger, card.NextWords) = (true, Lang.Say("Erase and write"));
        var write = made.AddStep(Lang.Say("Write"), new Stack(bar, Words.Body(Lang.Say("You can go on working. Leave the card in the reader."), muted: true)));
        write.GoesOnByItself = true;
        made.AddStep(Lang.Say("Done"), new Stack(new StateLabel(Lang.Say("The card is ready"), State.Active), Words.Body(Lang.Say("Every part of it was read again and compared. Put it into the board and connect the power."))));
        bool stop = false;
        write.Command = new Command(Lang.Say("Stop writing"), () => { stop = true; });
        write.Opened += async () =>
        {
            stop = false;
            bar.State = StepState.Running;
            for (int percent = 0; percent <= 100; percent += 4)
            {
                if (stop)
                {
                    bar.State = StepState.Waiting;
                    made.Step = 0;
                    return;
                }
                bar.Report(percent * 0.64 * (1 << 20), 64 << 20);
                await Task.Delay(80);
            }
            bar.State = StepState.Complete;
            await made.GoOn();
        };
        return made;
    }
}
