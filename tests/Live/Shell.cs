using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Jsy.Desktop;

/// <summary>The window of an application, its commands, questions, messages and languages.</summary>
internal static partial class LiveChecks
{
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, int message, nint wide, nint exact);

    private static (AppShell Shell, List<string> Made) TestShell()
    {
        var made = new List<string>();
        var shell = new AppShell("Test") { Width = 1000, Height = 700 };
        foreach (string name in (string[])["First", "Second"])
            shell.AddPage(name, () =>
            {
                made.Add(name);
                var list = new RecordList<Folder>(name + " list", folder => folder.Id, folder => folder.Name);
                list.AddText("Name", folder => folder.Name);
                list.SetItems(Folders(20));
                return new ListPage(list) { Tools = new SearchField("Search " + name) };
            });
        return (shell, made);
    }

    private static Fixture Show(AppShell shell) => new(shell);

    private static void ShellPages()
    {
        var (shell, made) = TestShell();
        using var window = Show(shell);
        Equal("First", string.Join('|', made), "Only the page that shows should be made.");
        Equal("TabItem", window.Find("Second")?.Type, "The page has no tab.");
        shell.Page = shell.Pages[1];
        window.Render();
        shell.Page = shell.Pages[0];
        window.Render();
        shell.Page = shell.Pages[1];
        window.Render();
        Equal("First|Second", string.Join('|', made), "A page was made again.");
        shell.Pages[1].Count = "3";
        Equal("3", window.Find("Second")?.Status, "The number of the page cannot be read.");
        shell.Page = shell.Pages[0];
        shell.Pages[1].IsHidden = true;
        window.Render();
        Check(!Parts<TabItem>(shell).Any(tab => tab.IsVisible), "One page alone should have no tab.");
    }

    private static void ShellPanels()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var name = new TextBox();
        int closed = 0;
        var form = new SidePanel { Title = "Form", Body = new Field("_Name", name) };
        form.Closed += (_, _) => closed++;
        shell.Open(form);
        name.Text = "Studio";
        shell.Page = shell.Pages[1];
        window.Render();
        Check(shell.Panel is null && closed == 0, "The panel of one page shows on another one.");
        shell.Page = shell.Pages[0];
        window.Render();
        Check(shell.Panel == form && name is { IsVisible: true, Text: "Studio" } && closed == 0, "The panel did not come back with what was typed.");
        window.Press(Key.Escape);
        Check(shell.Panel is null && closed == 1, "Escape did not close the panel.");
    }

    /// <summary>The application locks. What the person typed on another page has to go too, and no panel is asked.</summary>
    private static void PanelsOfEveryPage()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var closed = new List<string>();
        SidePanel Make(string title, UIElement body, SidePanel? previous = null)
        {
            var panel = new SidePanel { Title = title, Body = body, Previous = previous };
            panel.Closing += (_, e) => e.Cancel = true;
            panel.Closed += (_, _) => closed.Add(title);
            return panel;
        }
        SecretField hidden = new("_Password"), shown = new("_Password"), alone = new("_Password"), earlier = new("_Password");
        // This one stands in no form.
        var behind = Make("Behind", alone);
        shell.Open(behind);
        ((PasswordBox)alone.Input).Password = "synthetic";
        shell.Open(Make("Hidden", new Form(hidden), behind));
        // The lock comes at once, so this form never showed before its page went away.
        ((PasswordBox)hidden.Input).Password = "synthetic";
        shell.Page = shell.Pages[1];
        window.Render();
        var before = Make("Shown", new Form(shown));
        shell.Open(before);
        ((PasswordBox)shown.Input).Password = "synthetic";
        window.Render();
        // The person went on from the step with the password, so that step is not in the window.
        var guide = new Guide(new Command("Finish", () => { }));
        guide.AddStep("Password", new Stack(earlier));
        guide.AddStep("Place", new TextBox());
        var steps = Make("Steps", new TextBlock(), before);
        guide.PutInto(steps);
        shell.Open(steps);
        ((PasswordBox)earlier.Input).Password = "synthetic";
        guide.Step = 1;
        window.Render();
        Check(!earlier.IsEmpty && !earlier.IsVisible, "A guide keeps what was entered in a step before.");
        shell.ClosePanels();
        window.Render();
        Equal("Hidden|Behind|Steps|Shown", string.Join('|', closed), "Every panel should close once.");
        string[] kept = [.. new (SecretField Field, string Where)[] { (hidden, "on another page"), (shown, "on this page"), (alone, "without a form"), (earlier, "in another step of a guide") }.Where(one => !one.Field.IsEmpty).Select(one => one.Where)];
        Check(kept.Length == 0, $"A password stayed in a panel: {string.Join(", ", kept)}.");
        Check(shell.Page == shell.Pages[1] && shell.Panel is null, "The open page should stay, without its panel.");
        shell.Page = shell.Pages[0];
        window.Render();
        Check(shell.Panel is null, "The panel of the other page came back.");
    }

    /// <summary>What closes keeps no password. An application that takes it afterwards gets an error, because an empty password would protect nothing and nobody would notice.</summary>
    private static void ClosedSecrets()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var password = new SecretField("_New password", SecretMode.New) { IsOptional = true };
        string Taken()
        {
            try
            {
                using var secret = password.Take();
                return secret.IsEmpty ? "empty" : "taken";
            }
            catch (InvalidOperationException late) { return late.Message; }
        }
        var panel = new SidePanel { Title = "Key", Body = new Form(password) };
        shell.Open(panel);
        window.Render();
        Equal("empty", Taken(), "A person who wants no password leaves the field empty.");
        ((PasswordBox)password.Input).Password = "synthetic";
        shell.ClosePanel();
        window.Render();
        string answer = Taken();
        Check(password.IsEmpty && answer is not ("empty" or "taken"), $"After its panel closed, a password that somebody had typed was {answer}.");
        // The panel comes back, and this time the person leaves it empty.
        shell.Open(panel);
        window.Render();
        Equal("empty", Taken(), "The panel opened again, and the field still speaks about the entry from before.");
        ((PasswordBox)password.Input).Password = "synthetic";
        Equal("taken", Taken(), "A password in an open panel was not taken.");
        shell.ClosePanel();

        ConfirmPanel Ask() => new("Remove the key?", "Remove the key", "No backup has it.");
        foreach (var part in (UIElement[])[new SecretField("_Password"), new Stack(new TextBlock(), new SecretField("_Password")), new PaperCodeField("_Code")])
        {
            bool refused = false;
            try { Ask().With(part); }
            catch (ArgumentException) { refused = true; }
            Check(refused, $"A question took a {part.GetType().Name} with a secret, which is gone with its answer.");
        }
        Ask().With(new CheckBox { Content = "Also from the servers" });
    }

    private static void ShellFront()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var search = Parts<SearchField>(shell).Single();
        search.Focus();
        var password = new PasswordBox();
        shell.Front = new TaskPage(new Stack(new Field("_Password", password)));
        window.Render();
        Check(password.IsKeyboardFocused && !search.IsVisible, "What stands in place of the pages does not have the keyboard.");
        Equal(null, window.Find("Second"), "A page can still be reached.");
        window.Press(Key.K, with: ModifierKeys.Control);
        Check(password.IsKeyboardFocused, "A shortcut led behind the lock.");
        shell.Front = null;
        window.Render();
        Check(search.IsKeyboardFocused, "The keyboard did not return to where it was.");
    }

    private static void ShellKeys()
    {
        var (shell, _) = TestShell();
        var ran = new List<string>();
        shell.Commands.Add(new Command("Everywhere", () => ran.Add("window"), keys: "Ctrl+N"));
        shell.Header.SetCommands(new Command("Settings", () => ran.Add("settings"), "adjustments"));
        using var window = Show(shell);
        shell.Pages[0].Commands.Add(new Command("Here", () => ran.Add("page"), keys: "Ctrl+N"));
        shell.Pages[0].Refresh = new Command("Refresh", () => ran.Add("refresh"));
        (shell.Pages[0].HelpSubject, string asked) = ("lists", "");
        shell.HelpRequested += subject => asked = subject;
        window.Press(Key.K, with: ModifierKeys.Control);
        var search = Parts<SearchField>(shell).Single();
        Check(search.IsKeyboardFocused, "Ctrl+K does not lead to the search.");
        window.Press(Key.N, with: ModifierKeys.Control);
        window.Press(Key.F5);
        window.Press(Key.F1);
        Equal("page|refresh lists", string.Join('|', ran) + " " + asked, "A shortcut did not reach the page.");
        window.Press(Key.D2, with: ModifierKeys.Control);
        Check(shell.Page == shell.Pages[1], "Ctrl+2 does not open the second page.");
        window.Press(Key.N, with: ModifierKeys.Control);
        Equal("window", ran[^1], "The shortcut of the window does not work on another page.");
        shell.Open(new SidePanel { Title = "Details", Body = new TextBox() });
        window.Render();
        var stops = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            window.Press(Key.F6);
            stops.Add(shell.Panel!.IsKeyboardFocusWithin ? "panel" : shell.Header.IsKeyboardFocusWithin ? "header" : "page");
        }
        Equal("header|page|panel", string.Join('|', stops), "F6 does not go through the parts of the window.");
    }

    private static void Commands()
    {
        var ends = new TaskCompletionSource();
        int runs = 0;
        var command = new Command("Check", async () => { runs++; await ends.Task; }, "check", "Ctrl+Shift+C");
        var button = command.Button(Jsy.Desktop.Look.Main);
        var symbol = command.SymbolButton();
        var next = new Button { Content = "Next" };
        var around = new StackPanel { Children = { button, symbol, next } };
        using var window = new Fixture(around);
        Equal("Button", window.Find("Check")?.Type, "The button has no name.");
        window.Invoke("Check");
        window.Invoke("Check");
        window.Render();
        Check(runs == 1 && button.IsBusy && symbol.IsBusy, "Both buttons should be busy, and the work should run once.");
        ends.SetResult();
        window.Wait(TimeSpan.FromMilliseconds(80));
        Check(!button.IsBusy && !symbol.IsBusy, "The buttons stayed busy.");
        button.Focus();
        command.Off = "No file is open.";
        Check(!button.IsEnabled && !symbol.IsEnabled && button.ToolTip as string == "No file is open.", "The buttons do not say why the command is off.");
        window.Render();
        Check(around.IsKeyboardFocusWithin, "A button turned off, and the keyboard fell out of its place.");
        window.Press(Key.Tab);
        Check(next.IsKeyboardFocused, "Tab should go on after the button that turned off.");
        var item = MenuButton.Item(command);
        Check(!item.IsEnabled && item.InputGestureText == "Ctrl+Shift+C", "The menu shows another state.");
        window.Client(() =>
        {
            // The end of some work, which came in another thread.
            (command.Words, command.Off) = ("Check again", null);
            return true;
        });
        window.Render();
        Check(button.IsEnabled && window.Find("Check again")?.Type == "Button", "A change from another thread does not reach the buttons.");
        button.Focus();
        command.IsHidden = true;
        Check(!button.IsVisible && !MenuButton.Items([command, null]).Any(), "A hidden command still shows.");
        window.Render();
        Check(around.IsKeyboardFocusWithin && !next.IsKeyboardFocused, "A button went away, and the keyboard fell out of its place.");
        Throws<ArgumentException>(() => _ = new Command("Wrong", () => { }, keys: "Ctrl+Nothing"), "A key that does not exist was accepted.");
    }

    private static void CommandErrors()
    {
        var (shell, _) = TestShell();
        var fails = new Command("Save", () => throw new InvalidOperationException("The drive is gone."));
        var button = fails.Button();
        shell.Pages[0].Opened += () => { };
        using var window = Show(shell);
        ((ListPage)shell.Pages[0].Content!).Tools = button;
        window.Render();
        window.Invoke("Save");
        window.Render();
        Check(window.Find("Failed · “Save” did not work · The drive is gone.") is not null, "The page does not show the error.");
        var panel = new SidePanel { Title = "Form", Body = new TextBox() };
        panel.SetCommands(new Command("Store", () => throw new InvalidOperationException("The name is taken.")));
        shell.Open(panel);
        window.Render();
        window.Invoke("Store");
        window.Render();
        var notice = Parts<Notice>(panel).Single();
        Check(notice.IsVisible && notice.Message == "The name is taken.", "The error does not show in the panel that the button is in.");
        window.Ask("Form", form => form.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "Show details")).GetCurrentPattern(InvokePattern.Pattern) is InvokePattern press && Press(press));
        window.Render();
        Check(Parts<TextBox>(notice).Single() is { IsVisible: true } exact && exact.Text.Contains("InvalidOperationException"), "The exact message does not show.");
        static bool Press(InvokePattern press) { press.Invoke(); return true; }
    }

    private static void Questions()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var question = new ConfirmPanel("Remove Ubuntu?", "Remove Ubuntu", "It is deleted from this PC.").Goes("12 GB").Stays("The backup").Type("Ubuntu");
        var answer = shell.Ask(question);
        window.Render();
        var red = Parts<Button>(question).Single(button => button.Content as string == "Remove Ubuntu");
        var typed = Parts<TextBox>(question).Single(box => box is { IsReadOnly: false });
        Check(!red.IsEnabled && typed.IsKeyboardFocused, "The red button should wait for the name.");
        typed.Text = "ubuntu";
        window.Render();
        Check(red.IsEnabled, "The typed name was not accepted.");
        window.Press(Key.Enter);
        Check(!answer.IsCompleted, "Enter pressed a red button.");
        window.Invoke("Remove Ubuntu");
        window.Wait(TimeSpan.FromMilliseconds(60));
        Check(answer is { IsCompleted: true, Result: true } && shell.Panel is null, "The answer did not arrive.");
        var second = shell.Ask(new ConfirmPanel("Remove Debian?", "Remove Debian", "It is deleted."));
        window.Render();
        window.Press(Key.Escape);
        window.Wait(TimeSpan.FromMilliseconds(60));
        Check(second is { IsCompleted: true, Result: false }, "Leaving the question should mean no.");
        var third = new ConfirmPanel("Remove the key?", "Remove the key", "No backup has it.").Tick("I have the recovery key");
        _ = shell.Ask(third);
        window.Render();
        var last = Parts<Button>(third).Single(button => button.Content as string == "Remove the key");
        bool before = last.IsEnabled;
        window.Toggle("I have the recovery key");
        bool ticked = last.IsEnabled;
        window.Toggle("I have the recovery key");
        Check(!before && ticked && !last.IsEnabled, "The button should follow the tick of a screen reader.");
        window.Press(Key.Escape);
        window.Wait(TimeSpan.FromMilliseconds(60));
    }

    private static void Leaving()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        bool gone = false;
        shell.Closed += (_, _) => gone = true;
        var job = new Job("Copy the files", (_, stop) => Task.Delay(-1, stop)) { StopWords = "Stop copying" };
        shell.Jobs.Start(job);
        window.Wait(TimeSpan.FromMilliseconds(150));
        shell.Close();
        window.Render();
        Check(!gone && shell.Panel is { Title: "Work is still running" }, "The window closed while work was running, or asked nothing.");
        window.Invoke("Keep the window open");
        window.Render();
        Check(shell.Panel is null && job.IsActive, "The question did not go away.");
        var second = new Job("Check them", (_, stop) => Task.Delay(-1, stop)) { StopWords = "Stop checking" };
        shell.Jobs.Start(second);
        window.Wait(TimeSpan.FromMilliseconds(150));
        shell.Close();
        window.Render();
        Check(window.Find("Stop the work and close", ControlType.Button) is not null, "With two works the button should speak of both.");
        second.Stop();
        window.Until(() => !second.IsActive, "The second work did not stop.");
        window.Render();
        Check(window.Find("Stop copying and close", ControlType.Button) is not null, "The button should name the only work that is left.");
        window.Invoke("Keep the window open");
        window.Render();
        shell.Close();
        window.Render();
        window.Invoke("Stop copying and close");
        window.Wait(TimeSpan.FromMilliseconds(500));
        Check(gone && job.State == JobState.Stopped, "The window did not close after the work ended.");
    }

    /// <summary>
    /// Work with a percentage runs, and the window is closed at every moment of it: before the first number, in the middle, while the work is stopping,
    /// and through every answer of the question. The person never waits, so every round has little time.
    /// Forty windows need a minute and a half, so two checks share them.
    /// </summary>
    private static void ClosedManyTimes() => ClosedTwentyTimes(0);

    private static void ClosedAtOtherMoments() => ClosedTwentyTimes(20);

    private static void ClosedTwentyTimes(int first)
    {
        for (int round = first; round < first + 20; round++)
        {
            int way = round % 8;
            var (shell, _) = TestShell();
            using var window = Show(shell);
            bool gone = false;
            shell.Closed += (_, _) => gone = true;
            var job = new Job("Write the card", async (job, stop) =>
            {
                try
                {
                    for (int done = 0; done <= 40_000; done += 20)
                    {
                        job.Report(done * 1_000_000d, 40_000_000_000);
                        job.Say("Part " + done);
                        await Task.Delay(5, stop);
                    }
                }
                // What a program does that has to finish its last block.
                finally { await Task.Delay(round % 3 * 60, CancellationToken.None); }
            }) { StopWords = "Stop writing", Records = ["card"] };
            var view = new JobView(job);
            var panel = new SidePanel { Title = "Write a card", Body = view };
            var stopping = view.StopButton();
            panel.SetButtons(stopping);
            if (round % 2 == 0) shell.Open(panel);
            long from = Environment.TickCount64;
            shell.Jobs.Start(job);
            window.Wait(TimeSpan.FromMilliseconds(1 + round * 13 % 230));
            if (way == 7) job.Stop();
            shell.Close();
            window.Render();
            string when = $"Round {round}, {job.State}: ";
            Check(way == 7 || shell.Panel is { Title: "Work is still running" }, when + "nothing asked about the running work.");
            switch (way)
            {
                case 1:
                    window.Invoke("Keep the window open");
                    window.Until(() => shell.Panel is null or { Title: "Write a card" }, when + "the question did not go away.");
                    Check(job.IsActive, when + "the work ended although it should go on.");
                    shell.Close();
                    window.Render();
                    window.Invoke("Stop writing and close");
                    break;
                case 2:
                    // Someone stops it from elsewhere while the question is open. Then there is nothing to ask any more.
                    job.Stop();
                    window.Until(() => shell.Panel is null or { Title: "Write a card" }, when + "the question stayed without any work.");
                    shell.Close();
                    break;
                case 3:
                    window.Invoke("Close when the work is done");
                    window.Wait(TimeSpan.FromMilliseconds(120));
                    job.Stop();
                    break;
                case 4:
                    shell.Close();
                    shell.Close();
                    window.Invoke("Stop writing and close");
                    break;
                case 7:
                    window.Until(() => !job.IsActive, when + "the work did not stop.");
                    if (!gone) shell.Close();
                    break;
                default:
                    window.Invoke("Stop writing and close");
                    break;
            }
            window.Until(() => gone, when + "the window did not close.");
            Check(!job.IsActive && job.State == JobState.Stopped, when + "the work is " + job.State + ".");
            long took = Environment.TickCount64 - from;
            Check(took < 5000, when + $"it took {took} ms.");
        }
    }

    /// <summary>The same work is stopped and started again in one window, with its panel open, in a row and in the taskbar.</summary>
    /// <summary>A slow computer needs longer for a picture than there is until the next one. Work, clocks and locks still have their turn then.</summary>
    private static void SlowPictures()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var job = new Job("Copy", async (job, stop) =>
        {
            for (int done = 0; done < 1000; done++)
            {
                job.Report(done, 1000, "files");
                await Task.Delay(5, stop);
            }
        });
        var log = new LogView { Height = 120 };
        var output = new OutputText { Height = 80 };
        shell.Open(new SidePanel { Title = "Copy", Body = new Stack(new JobView(job), log, output) });
        window.Render();
        var keys = new KeyTime();
        int shown = 0, locked = 0;
        job.Changed += () => shown++;
        keys.Changed += () => locked += keys.Until is null ? 1 : 0;
        EventHandler slow = (_, _) => Thread.Sleep(40);
        CompositionTarget.Rendering += slow;
        try
        {
            shell.Jobs.Start(job);
            keys.Open(TimeSpan.FromMilliseconds(300));
            SafeClipboard.Copy("synthetic", TimeSpan.FromMilliseconds(300));
            log.AddLine("One line");
            output.AddLine("One line");
            // The clock of this check is on time too.
            var frame = new DispatcherFrame();
            var clock = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Normal, (_, _) => frame.Continue = false, window.Window.Dispatcher);
            Dispatcher.PushFrame(frame);
            clock.Stop();
            Check(shown >= 2 && job.Percent > 0, $"The work was shown {shown} times in three seconds, last with {job.Percent} percent.");
            Equal(1, locked, "The keys did not lock in time.");
            Check(!Clipboard.ContainsText(), "The secret stayed in the clipboard.");
            Check(log.Lines.Count == 1 && output.Text.Contains("One line"), "The lines did not arrive.");
        }
        finally
        {
            CompositionTarget.Rendering -= slow;
            job.Stop();
        }
        window.Until(() => !job.IsActive, "The work did not stop.");
    }

    private static void StoppedManyTimes()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var job = new Job("Write the card", async (job, stop) =>
        {
            var step = job.AddStep("Write");
            await step.Run(async () =>
            {
                for (int done = 0; done <= 40_000; done += 20)
                {
                    job.Report(done, 40_000, "files");
                    await Task.Delay(3, stop);
                }
            });
        }) { StopWords = "Stop writing" };
        var route = new Route(new PanelLine("file", "Image"), new PanelLine("sdCard", "Card"));
        var row = new RowState();
        route.Follow(job, "Writing");
        row.Follow(job, "Writing");
        var view = new JobView(job);
        var panel = new SidePanel { Title = "Write a card", Body = new Stack(route, row, view) };
        panel.SetButtons(view.StopButton());
        shell.Open(panel);
        shell.Jobs.Start(job);
        for (int round = 0; round < 40; round++)
        {
            window.Wait(TimeSpan.FromMilliseconds(1 + round * 17 % 210));
            job.Stop();
            if (round % 3 == 0) window.Render();
            window.Until(() => !job.IsActive, $"Round {round}: the work did not stop.");
            Equal(JobState.Stopped, job.State, $"Round {round}: the work ended another way.");
            _ = job.Retry();
        }
        job.Stop();
        window.Until(() => !job.IsActive, "The work did not stop at the end.");
        window.Until(() => route.State == RouteState.Stopped, "The route does not show that the work was stopped.");
    }

    private static void ShellPlace()
    {
        string place;
        var (first, _) = TestShell();
        using (var window = Show(first))
        {
            (first.Left, first.Top, first.Width, first.Height) = (40, 50, 820, 560);
            first.Layout.PanelWidth = 460;
            window.Render();
            place = first.Place;
        }
        var (second, _) = TestShell();
        second.Place = place;
        using (var window = Show(second))
        {
            Equal(place, second.Place, "The window opened at another place.");
            Check(Near(second.Left, 40) && Near(second.Width, 820) && Near(second.Layout.PanelWidth, 460), "The window has another size.");
        }
        var (third, _) = TestShell();
        third.Place = "90000 90000 90800 90600 0 400";
        using (var window = Show(third))
            Check(third.Left >= SystemParameters.VirtualScreenLeft && third.Left < SystemParameters.VirtualScreenWidth && Near(third.Width, 1000), "A window whose screen is gone should open in its usual size on one that exists.");
        var (fourth, _) = TestShell();
        fourth.Place = "nonsense";
        using (var window = Show(fourth)) Check(Near(fourth.Width, 1000), "A damaged place should be ignored.");
    }

    private static void ShellFrame()
    {
        var (shell, _) = TestShell();
        shell.Header.SetCommands(new Command("Settings", () => { }, "adjustments"));
        using var window = Show(shell);
        nint handle = new WindowInteropHelper(shell).Handle;
        nint At(FrameworkElement element, Point point)
        {
            var spot = element.PointToScreen(point);
            return SendMessageW(handle, 0x84, 0, (int)spot.Y << 16 | (int)spot.X & 0xFFFF);
        }
        Button Caption(string name) => Parts<Button>(shell).Single(button => AutomationProperties.GetName(button) == name);
        var size = Caption("Maximise");
        const int client = 1, caption = 2, maximise = 9;
        Equal(maximise, (int)At(size, new Point(20, 20)), "Windows does not know the button that maximises, so it offers no layouts.");
        Check(WindowFrame.GetIsOver(size), "The button does not show the pointer.");
        Equal(client, (int)At(Caption("Close"), new Point(20, 20)), "The button that closes the window cannot be pressed.");
        Check(!WindowFrame.GetIsOver(size), "The button still shows the pointer.");
        Equal(caption, (int)At(shell.Header, new Point(400, 30)), "The header does not move the window.");
        Equal(client, (int)At(Parts<BusyButton>(shell.Header).First(), new Point(10, 10)), "A button in the header moves the window.");
        Equal(0d, ((FrameworkElement)shell.Content).PointToScreen(default).Y - shell.PointToScreen(default).Y, "There is a second title bar.");
        SendMessageW(handle, 0xA1, maximise, 0);
        SendMessageW(handle, 0xA2, maximise, 0);
        window.Wait(TimeSpan.FromMilliseconds(400));
        Equal(WindowState.Maximized, shell.WindowState, "The button did not maximise the window.");
        var corner = shell.Header.PointToScreen(default);
        Check(corner.X >= 0 && corner.Y >= 0 && corner.Y <= 2, $"The maximised header begins at {corner}.");
        Check(Caption("Restore down").IsVisible, "The button still says that it maximises.");
    }

    /// <summary>A tab lights up under the pointer. Over its page it does not, although WPF counts the page as a part of the tab.</summary>
    private static void TabUnderPointer()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var tabs = Parts<TabItem>(shell).Where(tab => tab.IsVisible).ToArray();
        string Lit() => string.Join(", ", tabs.Where(tab => Part<Border>(tab, "Wash").Background == Colour("hover")).Select(tab => tab.Header));
        window.Point(tabs[1]);
        window.Render();
        Equal(tabs[1].Header.ToString(), Lit(), "The tab under the pointer should show it.");
        var page = Parts<RecordList<Folder>>(shell).First(list => list.IsVisible);
        window.Point(page);
        window.Render();
        Check(page.IsMouseOver && Lit() == "", $"The pointer is over the page, and the tab {Lit()} looks touched.");
        shell.WindowState = WindowState.Maximized;
        window.Wait(TimeSpan.FromMilliseconds(400));
        window.Point(page);
        window.Render();
        Check(page.IsMouseOver && Lit() == "", $"In the whole screen the tab {Lit()} looks touched.");
    }

    /// <summary>Two jobs want the same drive. The row of the second one waits, and it looks different from work that moves.</summary>
    private static void RowsWait()
    {
        var (shell, _) = TestShell();
        Job New(string title) => new(title, (_, stop) => Task.Delay(Timeout.Infinite, stop)) { Records = [title, "drive"], StopWords = "Stop" };
        Job one = New("One"), two = New("Two");
        RowState first = new(), second = new();
        first.Follow(one, "Saving");
        second.Follow(two, "Saving");
        using var window = Show(shell);
        shell.Open(new SidePanel { Title = "Work", Body = new Stack(first, second) });
        shell.Jobs.Start(one);
        shell.Jobs.Start(two);
        window.Render();
        bool Moves(RowState row) => Parts<Control>(row).Any(part => part.IsVisible && part.GetType().Name == "Spinner");
        string Sign(RowState row) => Parts<Symbol>(row).First() is { IsVisible: true } sign ? sign.Glyph : "";
        Check(Moves(first) && Sign(first) == "", "Work that runs should show a ring.");
        Check(!Moves(second) && Sign(second) == "pending" && second.IsRunning, $"Work that waits should show the sign for it, not \"{Sign(second)}\".");
        Check(Parts<BusyButton>(second).Any(button => button.IsVisible), "Work that waits can be taken back.");
        one.Stop();
        window.Until(() => Moves(second) && Sign(second) == "", "The second job should run after the first one.");
        two.Stop();
        window.Until(() => !two.IsActive && !second.IsRunning, "The work did not stop.");
    }

    private static void TextSizes()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        Theme.Follow(app.Resources, Appearance.Light);
        double header = shell.Header.PointToScreen(new Point(0, shell.Header.ActualHeight)).Y - shell.Header.PointToScreen(default).Y;
        try
        {
            Theme.TextSize = 1.5;
            window.Render();
            double larger = shell.Header.PointToScreen(new Point(0, shell.Header.ActualHeight)).Y - shell.Header.PointToScreen(default).Y;
            Check(Near(larger, header * 1.5), $"The header is {larger} high, not one and a half times {header}.");
            Equal(TextFormattingMode.Ideal, TextOptions.GetTextFormattingMode(shell), "Enlarged letters are drawn for the usual size.");
            Check(Near(shell.MinWidth, Math.Min(720, SystemParameters.WorkArea.Width)), "The least width did not grow.");
            var more = new MenuButton("More", () => (IEnumerable<Control>)[MenuButton.Item("add", "Add", () => { })]);
            ((ListPage)shell.Page!.Content!).Tools = more;
            window.Render();
            more.Open();
            window.Render();
            var menu = PresentationSource.CurrentSources.OfType<HwndSource>().Select(source => source.RootVisual).Select(root => Parts<MenuItem>(root).FirstOrDefault()).First(item => item is not null)!;
            double line = menu.PointToScreen(new Point(0, menu.ActualHeight)).Y - menu.PointToScreen(default).Y;
            Check(line >= menu.ActualHeight * 1.5 - 1, "The menu did not grow with the text.");
            var button = more.PointToScreen(new Point(0, more.ActualHeight));
            Check(menu.PointToScreen(default).Y - button.Y is > 0 and < 40, "The menu is not at its button.");
            more.Close();
            window.Render();
        }
        finally
        {
            Theme.TextSize = 0;
            Theme.Unfollow(app.Resources);
        }
    }

    private static void NoticeOrder()
    {
        var bar = new NoticeBar();
        using var window = new Fixture(new StackPanel { Children = { bar } });
        Equal(0d, bar.ActualHeight, "An empty bar takes room.");
        bar.Add(new Notice { Outcome = Outcome.Information, Message = "One" });
        bar.Add(new Notice { Outcome = Outcome.Failure, Message = "Two" });
        bar.Add(new Notice { Outcome = Outcome.Warning, Message = "Three" });
        window.Render();
        string Shown() => string.Join('|', Parts<Notice>(bar).Where(notice => notice.IsVisible).Select(notice => notice.Message));
        Equal("Two|Three", Shown(), "The two most important messages should show first.");
        window.Invoke("1 more message");
        window.Render();
        Equal("Two|Three|One", Shown(), "The other message does not show.");
        bar.Tell(Outcome.Failure, "First try");
        bar.Tell(Outcome.Failure, "Second try");
        window.Render();
        Check(Shown().Contains("Second try") && !Shown().Contains("First try"), "Two results of the same action piled up.");
    }

    /// <summary>A part that is new is not loaded yet when it is asked to speak. A screen reader has to read it all the same, and only once.</summary>
    private static void NewsIsSaid()
    {
        var bar = new NoticeBar();
        var host = new StackPanel { Children = { bar } };
        using var window = new Fixture(host);
        void Once(string end, string what)
        {
            string[] heard = window.Heard();
            Check(heard.Length == 1 && heard[0].EndsWith(end, StringComparison.Ordinal), $"{what} should be read once. It was read {heard.Length} times: {string.Join('|', heard)}");
            Equal(0, window.Heard().Length, $"{what} was read again later.");
        }
        bar.Tell(Outcome.Verified, "Copied.");
        Once("Copied.", "The first message of a bar");
        bar.Tell(Outcome.Failure, "The drive is full.", new Command("Try again", () => { }), subject: "drive");
        Once("The drive is full.", "A new message with a button");
        bar.Tell(Outcome.Failure, "The drive is missing.", subject: "drive");
        Once("The drive is missing.", "A message that changes");
        bar.Clear("drive");
        bar.Tell(Outcome.Failure, "The drive is missing.", subject: "drive");
        Once("The drive is missing.", "The same message after it was taken back");
        bar.Clear("drive");
        bar.Add(new Notice { Outcome = Outcome.Warning, Message = "The key ends soon." });
        Once("The key ends soon.", "A notice that is added to an open page");

        // Not only a notice. The part comes into the open page and gets its words there.
        var label = new StateLabel { Label = "Waiting" };
        AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        host.Children.Add(label);
        (label.Label, label.State) = ("Connected", State.Active);
        Once("Connected", "A new state in an open page");

        // Somebody tells it before the page is there, for example while the application starts.
        var early = new NoticeBar();
        early.Tell(Outcome.Failure, "The last backup failed.");
        Equal(0, window.Heard().Length, "A message was read before anybody could see it.");
        host.Children.Add(early);
        Once("The last backup failed.", "A message from before the page was there");
        host.Children.Remove(early);
        window.Render();
        host.Children.Add(early);
        Equal(0, window.Heard().Length, "A page that comes back read its old message again.");
    }

    /// <summary>What a page brings with it is no news. The person reads it when they get there.</summary>
    private static void PagesArriveQuietly()
    {
        var (shell, _) = TestShell();
        var records = new ListPage(new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name));
        shell.AddPage("Parts", () => new Stack(
            new Notice { Outcome = Outcome.Warning, Message = "The key ends soon." },
            new ResultHeader(Answer.Yes, "All are valid"),
            new ProgressStep("Copy files") { State = StepState.Complete, Message = "42 files" },
            new Route(new PanelLine("disk", "Data", "D:"), new PanelLine("server", "Server", "example")) { State = RouteState.Connected },
            new ConsentPanel(new CheckBox { Content = "Allow copying" }, "Nothing is copied.", "Files are copied."),
            new FingerprintComparison("One", new string('a', 64), "Two", new string('b', 64)),
            new ListEditor("Names"), new SettingsPage()));
        shell.AddPage("Records", () => records);
        using var window = Show(shell);
        window.Heard();
        foreach (string page in (string[])["Parts", "Records", "Parts"])
        {
            shell.Page = shell.Pages.First(each => each.Name == page);
            Equal("", string.Join('|', window.Heard()), $"The page \"{page}\" read its content by itself.");
        }
        shell.Page = shell.Pages.First(page => page.Name == "Records");
        window.Heard();
        records.Show(ListState.Empty, "Add the first one.");
        Equal(1, window.Heard().Length, "The words in place of a list should be read once.");
    }

    private static void NoticeTime()
    {
        var notice = new Notice { Message = "Removed.", Lasts = TimeSpan.FromMilliseconds(400) };
        using var window = new Fixture(new StackPanel { Children = { notice } });
        // The client of this test listens like a screen reader, and then nothing goes away by itself.
        window.Wait(TimeSpan.FromMilliseconds(1200));
        Check(notice.IsVisible, "The message left while a screen reader could still be reading it.");
    }

    private static void EnterKey()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        int saved = 0, removed = 0;
        var name = new TextBox();
        var panel = new SidePanel { Title = "Form", Body = new Field("_Name", name) };
        panel.SetCommands(new Command("Cancel", () => { }), new Command("Save", () => saved++));
        shell.Open(panel);
        window.Render();
        window.Press(Key.Enter);
        window.Render();
        Check(saved == 1 && name.IsKeyboardFocused, "Enter in a field should press the main button and stay in the field.");
        panel.SetCommands(new Command("Cancel", () => { }), new Command("Remove", () => removed++) { IsDanger = true });
        window.Render();
        window.Press(Key.Enter);
        window.Render();
        Equal(0, removed, "Enter pressed a red button.");
    }

    /// <summary>A question belongs to the person. Until the answer nothing works, so the button that asked shows no ring and keeps its words.</summary>
    /// <summary>A command that has no place now, and nothing open beside the name. Both were measured without getting a place, and then the layout of the window never ended.</summary>
    private static void HiddenInHeader()
    {
        var (shell, _) = TestShell();
        var sign = new Command("Sign the document", () => { }, "edit") { IsHidden = true };
        var open = new Button { Content = "Contract.pdf", Visibility = Visibility.Collapsed };
        shell.Header.SetCommands(sign, new Command("Help", () => { }, "help"));
        shell.Header.Context = open;
        using var window = Show(shell);
        double help = Right("Help");
        foreach (bool hidden in (bool[])[true, false, true])
        {
            (sign.IsHidden, open.Visibility) = (hidden, hidden ? Visibility.Collapsed : Visibility.Visible);
            Equal("", string.Join(" | ", Widths(shell, width => ((FrameworkElement)shell.Content).Width = width, 340, 1240, 24)), $"The header with the button {(hidden ? "hidden" : "there")}:");
        }
        // At the width from before.
        ((FrameworkElement)shell.Content).Width = double.NaN;
        window.Render();
        Equal(help, Right("Help"), "A hidden button should take no room.");
        double Right(string name)
        {
            var button = Parts<BusyButton>(shell.Header).Single(part => part.IsVisible && AutomationProperties.GetName(part) is var said && (said == name || part.Content is SymbolText words && words.Text == name));
            return button.TranslatePoint(new Point(button.ActualWidth, 0), shell).X;
        }
    }

    /// <summary>Every kind of page shows its messages at the same edge as its content.</summary>
    private static void PageMessages()
    {
        var shell = new AppShell("Test") { Width = 1000, Height = 700 };
        TextBlock heading = Words.Heading("Sections"), tools = Words.Heading("Tools");
        var own = new ContentPage(new Stack(heading));
        shell.AddPage("Sections", () => own);
        shell.AddPage("List", () => new ListPage(new Stack(Words.Body("One"))) { Tools = tools });
        shell.AddPage("Other", () => new StackPanel { Children = { Words.Body("Something of the application") } });
        using var window = Show(shell);
        double Left(FrameworkElement part) => part.TranslatePoint(default, shell).X;
        foreach (double width in (double[])[1000, 480])
        {
            shell.Width = width;
            var lefts = new List<double>();
            foreach (var page in shell.Pages)
            {
                shell.Page = page;
                window.Render();
                var notice = shell.Tell(Outcome.Failure, "It did not work.")!;
                window.Render();
                Check(notice.IsVisible, $"The message of the page {page.Name} does not show.");
                lefts.Add(Left(notice));
                if (page.Name == "Sections") Check(page.Notices == own.Notices && Left(notice) == Left(heading), $"At {width} the message begins at {Left(notice)} and the page at {Left(heading)}.");
                if (page.Name == "List") Equal(Left(tools), Left(notice), $"At {width} the message of a list page has another edge.");
            }
            Equal(1, lefts.Distinct().Count(), $"At {width} the messages of the pages begin at {string.Join(", ", lefts)}.");
        }
    }

    private static void AskingIsNoWork()
    {
        var (shell, _) = TestShell();
        shell.Width = 1200;
        using var window = Show(shell);
        var end = new TaskCompletionSource();
        ConfirmPanel question = null!;
        int asked = 0, removed = 0;
        var remove = new Command("Remove Ubuntu…", async () =>
        {
            asked++;
            if (!await shell.Ask(question = new ConfirmPanel("Remove Ubuntu?", "Remove Ubuntu", "It is deleted."))) return;
            await end.Task;
            removed++;
        });
        shell.Header.SetCommands(remove);
        window.Render();
        var button = Parts<BusyButton>(shell.Header).Single();
        double width = button.ActualWidth;
        bool wasBusy = false;
        remove.Changed += () => wasBusy |= remove.IsBusy;
        button.Focus();
        window.Press(Key.Enter);
        window.Until(() => shell.Panel == question, "The question does not open.");
        Check(!wasBusy && !button.IsBusy && button.IsEnabled && button.ActualWidth == width && LayoutInformation.GetLayoutClip(Line(button, "Remove Ubuntu…")) is null, "The button that asked should not look busy.");
        button.Focus();
        window.Press(Key.Enter);
        window.Render();
        Check(asked == 1 && question.IsKeyboardFocusWithin, "Another press should lead back to the open question and not ask again.");
        window.Click(Parts<Button>(question).Last(part => part.IsVisible && part.Style == app.TryFindResource("Danger")));
        window.Until(() => shell.Panel is null, "The answer does not close the question.");
        window.Until(() => button.IsBusy, "After the answer the work should show.");
        end.SetResult();
        window.Until(() => removed == 1 && !button.IsBusy, "The button stays busy after the work.");
        // A refusal ends the command, and it can be used again.
        var refused = remove.Run();
        window.Until(() => shell.Panel == question && asked == 2, "The command cannot be used again.");
        shell.ClosePanel();
        window.Until(() => refused.IsCompleted, "The refusal does not end the command.");
        Check(removed == 1 && !remove.IsBusy, "The refusal leaves the command busy.");
        _ = remove.Run();
        window.Until(() => asked == 3, "After a refusal the command cannot be used again.");
    }

    /// <summary>A press that trusts somebody needs the button itself. Whoever pastes a fingerprint and presses Enter has agreed to nothing.</summary>
    private static void DeliberateButton()
    {
        int trusted = 0, saved = 0;
        // Paste, Enter: nothing. Then Tab to the button and Enter.
        void Try(Fixture window, TextBoxBase field, Func<Button> main, string where)
        {
            int before = trusted;
            window.Render();
            field.Focus();
            Clipboard.SetText("SHA256:4f9d");
            window.Press(Key.V, with: ModifierKeys.Control);
            window.Render();
            Check(field is not TextBox { Text: not "SHA256:4f9d" }, where + ": the field did not take what was pasted.");
            window.Press(Key.Enter);
            window.Render();
            Check(trusted == before && field.IsKeyboardFocused, where + ": Enter in the field trusted somebody.");
            Check(main().Style == app.TryFindResource("Primary"), where + ": the button should look like every main button.");
            for (int i = 0; i < 9 && !main().IsKeyboardFocused; i++) window.Press(Key.Tab);
            Check(main().IsKeyboardFocused, where + ": Tab does not lead to the button.");
            window.Press(Key.Enter);
            window.Until(() => trusted == before + 1, where + ": Enter on the button should press it.");
        }

        var (shell, _) = TestShell();
        using (var window = Show(shell))
        {
            var mark = new TextBox();
            var trust = new Command("This is my server", () => trusted++) { IsDeliberate = true };
            var panel = new SidePanel { Title = "New server", Body = new Field("_Fingerprint", mark) };
            panel.SetCommands(new Command("Cancel", () => { }), trust);
            shell.Open(panel);
            Button Main() => Parts<Button>(shell.Panel!).Last(button => button.IsVisible && button.Style == app.TryFindResource("Primary"));
            Try(window, mark, Main, "In a panel");
            trust.IsDeliberate = false;
            window.Render();
            mark.Focus();
            window.Press(Key.Enter);
            window.Until(() => trusted == 2, "The usual main button should still answer Enter in a field.");
            trusted = 1;

            var typed = new TextBox();
            var form = new Form(new Field("_Fingerprint", typed));
            var accept = form.Submit("Trust the root", () => trusted++);
            accept.IsDeliberate = true;
            var second = new SidePanel { Title = "Root", Body = form };
            second.SetCommands(accept);
            shell.Open(second);
            Try(window, typed, Main, "In a form in a panel");

            var question = new ConfirmPanel("Trust this company?", "Trust it", "Its signatures count from now on.", danger: false) { IsDeliberate = true }.Type("SHA256:4f9d");
            var answer = shell.Ask(question);
            var box = Parts<TextBox>(question).Single();
            box.Focus();
            box.Text = "SHA256:4f9d";
            window.Render();
            window.Press(Key.Enter);
            window.Render();
            Check(!answer.IsCompleted, "In a question: Enter in the field trusted somebody.");
            Main().Focus();
            window.Press(Key.Enter);
            window.Until(() => answer.IsCompleted, "In a question: Enter on the button should press it.");
            Check(answer.Result, "The answer of the question is wrong.");
        }

        foreach (bool usual in (bool[])[true, false])
        {
            var line = new TextBox();
            var form = new Form(new Field("_Fingerprint", line));
            var go = form.Submit(usual ? "Save" : "Accept the key", () => { _ = usual ? saved++ : trusted++; });
            go.IsDeliberate = !usual;
            var button = go.Button(Jsy.Desktop.Look.Main);
            var dialog = new Window { Title = "Dialog", Width = 420, Height = 260, Content = new Stack(form, button) { Margin = new Thickness(20) } };
            dialog.SetResourceReference(FrameworkElement.StyleProperty, "JsyWindow");
            using var window = new Fixture(dialog);
            if (!usual)
            {
                Try(window, line, () => button, "In a dialog");
                continue;
            }
            line.Focus();
            window.Press(Key.Enter);
            window.Until(() => saved == 1, "In a dialog the usual main button should answer Enter in a field.");
        }

        // A red button outside a panel belongs to the same rule, whoever made it red.
        var last = new TextBox();
        var erase = new Form(new Field("_Name", last));
        int erased = 0;
        var red = erase.Submit("Erase", () => erased++).Button(Jsy.Desktop.Look.Danger);
        using (var window = new Fixture(new Stack(erase, red)))
        {
            last.Focus();
            window.Press(Key.Enter);
            window.Render();
            Equal(0, erased, "Enter in a field pressed a red button outside a panel.");
        }

        var guide = new Guide(new Command("Finish", () => { })) { StepsAbove = true, HasSummary = false };
        var entry = new TextBox();
        guide.AddStep("Check", new Stack(new Field("Fingerprint", entry))).IsDeliberate = true;
        guide.AddStep("Done", new Stack(Words.Body("Done.")));
        using (var window = new Fixture(guide, 700))
        {
            entry.Focus();
            window.Press(Key.Enter);
            window.Render();
            Equal(0, guide.Step, "Enter in a field went on from a step that trusts somebody.");
            window.Invoke("Next");
            window.Until(() => guide.Step == 1, "The button should still go on.");
        }
    }

    private static void PanelEdge()
    {
        var (shell, _) = TestShell();
        shell.Width = 1200;
        using var window = Show(shell);
        var panel = new SidePanel { Title = "Details", Body = new TextBox() };
        shell.Open(panel);
        window.Render();
        Check(Near(panel.ActualWidth, 400), "The panel has not its usual width.");
        var edge = Parts<Thumb>(shell.Layout).Single(thumb => thumb.Cursor == Cursors.SizeWE && thumb.Name.Length == 0 && thumb.Parent == shell.Layout);
        edge.RaiseEvent(new DragDeltaEventArgs(-80, 0));
        window.Render();
        Check(Near(panel.ActualWidth, 480), "The panel did not become wider.");
        edge.RaiseEvent(new DragDeltaEventArgs(-4000, 0));
        window.Render();
        Check(panel.ActualWidth <= shell.Layout.ActualWidth - 480 + 1, "The panel left no room for the list.");
        edge.RaiseEvent(new DragDeltaEventArgs(4000, 0));
        window.Render();
        Check(Near(panel.ActualWidth, 340), "The panel became too narrow.");
    }

    private static void Words2()
    {
        Equal("", string.Join(", ", Lang.Differences()), "Words are missing in one language.");
        try
        {
            Lang.Use("ro");
            Equal("1 minut|2 minute|19 minute|20 de minute|101 minute|0 minute", string.Join('|', new long[] { 1, 2, 19, 20, 101, 0 }.Select(n => Lang.Count("time.minutes", n))), "A Romanian plural is wrong.");
            Equal("42,1\u00a0GB", Lang.Size(42.1 * 1024 * 1024 * 1024), "A size is not written as in Romanian.");
            Equal("Închide", new SidePanel().CloseText, "A part ignores the language.");
        }
        finally { Lang.Use("en"); }
        Equal("1 minute|20 minutes|1\u00a0KB|2 hours 10 minutes", string.Join('|', Lang.Count("time.minutes", 1), Lang.Count("time.minutes", 20), Lang.Size(1024), Lang.Duration(new TimeSpan(2, 10, 0))), "An English form is wrong.");
        Equal(0, Lang.Unknown.Count, "Words were asked for that do not exist: " + string.Join(", ", Lang.Unknown));
    }
}
