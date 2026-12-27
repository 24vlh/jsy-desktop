using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Jsy.Desktop;

/// <summary>Settings and Help in the header, and parts that come and go.</summary>
internal static partial class LiveChecks
{
    private static void HeadOfEveryApplication()
    {
        var (shell, _) = TestShell();
        int made = 0;
        SidePanel Settings()
        {
            made++;
            return new SidePanel { Title = "Settings", Body = new TextBox { Text = "of today" } };
        }
        List<string> done = [];
        shell.SetCommands(Settings, new Command("Lock now", () => done.Add("lock"), "lock", "Ctrl+L"));
        using var window = Show(shell);
        BusyButton? Button(string name) => Parts<BusyButton>(shell).FirstOrDefault(button => button.IsVisible && System.Windows.Automation.AutomationProperties.GetName(button) == name);
        Check(Button("Lock now") is { } own && Button("Settings") is { } settings && Left(own, shell) < Left(settings, shell), "What the application does stands before Settings.");
        Check(Button("Help") is null, "Without help there should be no button for it.");
        string subject = "none";
        shell.HelpRequested += asked => subject = asked;
        window.Render();
        Check(Button("Help") is { } help && Left(Button("Settings")!, shell) < Left(help, shell), "Help should be the last one.");
        window.Press(Key.F1);
        Check(subject != "none", "F1 does not ask for help.");

        window.Press(Key.OemComma, with: ModifierKeys.Control);
        window.Render();
        Check(shell.Panel is { Title: "Settings" } && made == 1, "Ctrl+Comma does not open the settings.");
        var open = shell.Panel!;
        window.Click(Button("Settings")!);
        window.Render();
        Check(shell.Panel == open && made == 1, "Settings that are open should stay as they are.");
        // It comes along, with what stands in it.
        ((TextBox)open.Body!).Text = "typed";
        shell.Page = shell.Pages[1];
        window.Render();
        shell.OpenSettings();
        window.Render();
        Check(shell.Panel == open && ((TextBox)open.Body!).Text == "typed", "The same settings should come along to another page.");
        shell.Page = shell.Pages[0];
        window.Render();
        Check(shell.Panel != open, "The settings should not be open on two pages.");
        shell.Page = shell.Pages[1];
        window.Render();
        shell.ClosePanel();
        window.Render();
        shell.OpenSettings();
        window.Render();
        Check(shell.Panel is { Title: "Settings" } && shell.Panel != open && made == 2, "Settings that were closed should be read again.");
        shell.ClosePanel();

        shell.Front = new TextBox { Text = "The vault is locked." };
        window.Render();
        Check(Button("Settings") is null && Button("Help") is null && Button("Lock now") is not null, "What would open behind the front should not be offered.");
        shell.OpenSettings();
        window.Press(Key.OemComma, with: ModifierKeys.Control);
        window.Render();
        Equal(2, made, "Settings were opened where nobody can see them.");
        shell.Front = null;
        window.Render();
        Check(Button("Settings") is not null && Button("Help") is not null, "Settings and Help did not come back.");

        // Something was opened from the settings, and something is typed into it. It is asked where it stands before the settings show without it.
        shell.OpenSettings();
        window.Render();
        var settled = shell.Panel!;
        bool stays = true;
        SidePanel Form(string title)
        {
            var form = new SidePanel { Title = title, Body = new TextBox { Text = "half a name" } };
            form.Closing += (_, e) => e.Cancel = stays;
            return form;
        }
        var server = Form("A new server");
        server.Previous = settled;
        shell.Open(server);
        shell.Page = shell.Pages[0];
        window.Render();
        shell.OpenSettings();
        window.Render();
        Check(shell.Page == shell.Pages[1] && shell.Panel == server, "A form with something typed in it was taken away without a question.");
        stays = false;
        shell.Page = shell.Pages[0];
        window.Render();
        shell.OpenSettings();
        window.Render();
        Check(shell.Page == shell.Pages[1] && shell.Panel == settled && made == 3, "When the form agrees, the same settings should show in its place.");
        // A form of this page does not want to go. The settings stay where they are.
        stays = true;
        shell.Page = shell.Pages[0];
        var key = Form("A new key");
        shell.Open(key);
        window.Render();
        shell.OpenSettings();
        window.Render();
        Check(shell.Page == shell.Pages[0] && shell.Panel == key, "A form that stays should stay.");
        shell.Page = shell.Pages[1];
        window.Render();
        Check(shell.Panel == settled, "The settings left their page although they could not open on the other one.");
        stays = false;
        shell.ClosePanels();

        shell.SetCommands(null);
        window.Render();
        Check(Button("Lock now") is null && Button("Settings") is null && shell.Commands.Count == 1, "Other buttons should replace the earlier ones.");
        Equal(0, done.Count, "Nobody pressed Lock.");
    }

    private static void PartsThatComeAndGo()
    {
        var kind = new CheckBox { Content = "Remote" };
        var address = new TextBox();
        var path = new TextBox();
        var last = new TextBox();
        bool heardFirst = false, order = false;
        kind.Checked += (_, _) => heardFirst = true;
        var shown = new Shown();
        FrameworkElement remote = shown.When(new Field("_Address", address), () => { order |= kind.IsChecked == true && heardFirst; return kind.IsChecked == true; });
        FrameworkElement local = shown.When(new Field("_Path", path), () => kind.IsChecked != true);
        shown.Follows(kind);
        // The application hears the change after the parts were told to follow it, and still they see the finished state.
        using var window = new Fixture(new Stack(kind, remote, local, new Field("_Name", last)));
        Check(!remote.IsVisible && local.IsVisible, "The first look is wrong.");
        path.Text = @"D:\Photos";
        window.Toggle("Remote");
        window.Until(() => remote.IsVisible && !local.IsVisible, "The parts did not follow the tick.");
        Check(order, "The parts were asked before the application had heard of it.");
        address.Text = "nas";
        window.Toggle("Remote");
        window.Until(() => local.IsVisible && !remote.IsVisible, "The parts did not follow back.");
        Equal(@"D:\Photos", path.Text, "What was typed is gone.");

        // The keyboard is in the part that goes.
        path.Focus();
        kind.IsChecked = true;
        window.Until(() => remote.IsVisible, "The parts did not follow.");
        window.Render();
        Check(address.IsKeyboardFocused && address.Text == "nas", $"The keyboard should be in the part that took the place, and is in {Keyboard.FocusedElement}.");

        // One place with content for each value.
        int made = 0;
        string state = "empty";
        var note = new TextBox();
        var other = new Shown();
        var place = other.Place(() => state, now =>
        {
            made++;
            return now switch { "empty" => null, "found" => note, _ => new Button { Content = now } };
        });
        using var second = new Fixture(new Stack(place, new TextBox()));
        Check(place.ActualHeight == 0 && made == 1, "An empty place should take no room.");
        state = "found";
        other.Refresh();
        note.Text = "half a sen";
        other.Refresh();
        other.Refresh();
        Check(note.Text == "half a sen" && made == 2, "The same value should not make the content again.");
        state = "Done";
        other.Refresh();
        second.Render();
        Check(second.Find("Done") is not null && !note.IsVisible, "Another value should bring its content.");

        // Something else fails in the moment when the place should change. The next look still brings its content.
        string wanted = "one", brought = "";
        bool fails = false;
        var broken = new Shown();
        broken.Place(() => wanted, now =>
        {
            brought = now;
            return new TextBlock { Text = now };
        });
        broken.When(new Border(), () => fails ? throw new InvalidOperationException("The disk does not answer.") : true);
        (wanted, fails) = ("two", true);
        Throws<InvalidOperationException>(broken.Refresh, "Whoever asks for a look should hear its error.");
        fails = false;
        broken.Refresh();
        Equal("two", brought, "After an error elsewhere the place kept its old content.");

        // A part that changes something while it is asked.
        int asked = 0;
        bool also = false;
        var nested = new Shown();
        nested.When(new Border(), () =>
        {
            if (++asked == 2)
            {
                also = true;
                nested.Refresh();
            }
            return true;
        });
        var follows = nested.When(new Border(), () => also);
        Equal(Visibility.Visible, follows.Visibility, "A change during the question was lost.");
    }
}
