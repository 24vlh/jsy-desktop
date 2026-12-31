using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Jsy.Desktop;

internal static partial class LiveChecks
{
    private static void Routes()
    {
        var route = new Route(new PanelLine("disk", "Data disk", "D:"), new PanelLine("usbDrive", "Portable drive", "E:"));
        var host = new Border { Child = route, Width = 380 };
        using var window = new Fixture(new StackPanel { Children = { host } });
        Point At(FrameworkElement part) => part.TranslatePoint(new Point(), route);
        Check(At(route.To).Y > At(route.From).Y + route.From.ActualHeight && At(route.To).X == At(route.From).X, "In a panel the ends should stand below each other.");
        host.Width = 800;
        window.Render();
        Check(At(route.To).X > At(route.From).X + route.From.ActualWidth && At(route.To).Y == At(route.From).Y && route.From.ActualHeight == route.To.ActualHeight, "With room the ends should stand beside each other, equally high.");
        Equal("Data disk to Portable drive · Ready", AutomationProperties.GetName(route), "The route has another name.");
        window.Heard();
        route.State = RouteState.Connected;
        window.Render();
        Check(window.Heard().Any(words => words.EndsWith("Connected")) && Parts<TextBlock>(route).Any(text => text.IsVisible && text.Text == "Connected"), "A new state should be said and shown in words.");
        var gate = new TaskCompletionSource();
        var job = new Job("Copy", async (job, stop) => { job.Report(40, 100); await gate.Task; });
        route.Follow(job, "Copying");
        job.Start();
        for (int i = 0; i < 40 && !route.Text.Contains("40"); i++) window.Wait(TimeSpan.FromMilliseconds(50));
        Check(route is { State: RouteState.Running, Text: "Copying, 40\u00a0%" }, $"The route should follow its job, not say {route.State} {route.Text}.");
        gate.SetResult();
        for (int i = 0; i < 40 && route.State != RouteState.Done; i++) window.Wait(TimeSpan.FromMilliseconds(50));
        Equal(RouteState.Done, route.State, "The route did not see the end of its job.");
    }

    private static void Summaries()
    {
        var size = new TextBox { Text = "42 GB" };
        var summary = new Summary("Size", () => size.Text, new Stack(new Field("_Size", size)));
        using var window = new Fixture(new StackPanel { Children = { summary } });
        Check(Parts<TextBlock>(summary).Any(text => text.IsVisible && text.Text == "42 GB") && !size.IsVisible, "The line should show the values and hide the fields.");
        var change = Parts<Button>(summary).Single(button => button.IsVisible);
        change.Focus();
        window.Press(Key.Enter);
        change.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.Render();
        Check(summary.IsOpen && size.IsKeyboardFocused, "Change should lead to the first field.");
        size.Text = "64 GB";
        summary.IsOpen = false;
        window.Render();
        Check(change.IsKeyboardFocused && Parts<TextBlock>(summary).Any(text => text.IsVisible && text.Text == "64 GB"), "Done should show the new values and give the keyboard back.");
        Summary.Reveal(size);
        window.Render();
        Check(summary.IsOpen, "A mistake in a hidden field should open it.");
    }

    private static void Timelines()
    {
        var line = new Timeline(
            new TimelinePoint(State.Normal, "Renew", "In 3 days") { IsAhead = true },
            new TimelinePoint(State.Active, "Issued", "2 December", "By Example CA", new Button { Content = "Open" }));
        using var window = new Fixture(new StackPanel { Children = { line } });
        var points = Parts<TimelinePoint>(line).ToArray();
        Equal("Renew · In 3 days · Still to come|Issued · 2 December · By Example CA", string.Join('|', points.Select(AutomationProperties.GetName)), "The points have other names.");
        Equal("1 of 2|2 of 2", string.Join('|', points.Select(point => $"{AutomationProperties.GetPositionInSet(point)} of {AutomationProperties.GetSizeOfSet(point)}")), "The points have no place.");
        Check(points.All(point => point.ActualHeight >= 36), "The points are too close.");
        line.Set([points[1]]);
        window.Render();
        Equal(1, Parts<TimelinePoint>(line).Count(), "Other points should replace the first ones.");

        // The time stands above the title at every width, and nothing takes room from the words. An ordinary point has a ring, because it is no note.
        const string words = "The state publishes the first list of the providers that it checked, and every other state of the union has to accept their signatures";
        var history = new Timeline(new TimelinePoint(State.Normal, "The first law", "19 January 2000", words), new TimelinePoint(State.Caution, "A list was late", "31 July 2001"), new TimelinePoint(State.Normal, "Without a time"));
        var host = new Border { Child = history };
        ((StackPanel)line.Parent).Children.Add(host);
        TextBlock Text(string shown) => Parts<TextBlock>(history).Single(block => block.Text == shown);
        foreach (double width in (double[])[260, 420, 760])
        {
            host.Width = width;
            window.Render();
            foreach (var (time, title) in ((string, string)[])[("19 January 2000", "The first law"), ("31 July 2001", "A list was late")])
            {
                Point above = Text(time).TranslatePoint(default, history), at = Text(title).TranslatePoint(default, history);
                Check(above.X == at.X && Math.Abs(above.Y + Text(time).ActualHeight - at.Y) < .1, $"At {width} the time stands at {above} and not right above its title at {at}.");
            }
            double left = Text(words).TranslatePoint(default, history).X, room = history.ActualWidth - left;
            Check(Text(words).ActualWidth > room - 60 || Text(words).ActualHeight < 25, $"At {width} the words have {Text(words).ActualWidth:0} of {room:0}.");
        }
        var all = Parts<TimelinePoint>(history).ToArray();
        bool Ring(TimelinePoint point) => Parts<System.Windows.Shapes.Ellipse>(point).Any(ring => ring.IsVisible && ring.Stroke == Colour("accent"));
        Check(Ring(all[0]) && !Ring(all[1]) && Ring(all[2]) && Parts<Symbol>(all[0]).All(sign => !sign.IsVisible || sign.Glyph.Length == 0), "An ordinary point should have a ring and no sign.");
        double Middle(FrameworkElement part, FrameworkElement of) => part.TranslatePoint(new Point(0, part.ActualHeight / 2), of).Y;
        foreach (var (point, first) in ((TimelinePoint, string)[])[(all[0], "19 January 2000"), (all[2], "Without a time")])
            Check(Math.Abs(Middle(Parts<System.Windows.Shapes.Ellipse>(point).Single(), history) - Middle(Text(first), history)) < 1, $"The ring does not stand beside \"{first}\".");
        Check(Lang.When(DateTime.Today.AddHours(7)) == "today at 07:00" && Lang.When(DateTime.Today.AddHours(7), alone: true) == "Today at 07:00", "A time that stands alone should begin with a capital.");
        Check(Lang.FromNow(DateTime.Now.AddDays(-3)) == "3 days ago" && Lang.FromNow(DateTime.Now.AddDays(3).AddMinutes(1), alone: true) == "In 3 days", "Time from now begins with the wrong letter.");
        // Five days away from today, in the direction that stays in this year.
        var near = DateTime.Today.AddDays(DateTime.Today.DayOfYear > 6 ? -5 : 5).AddHours(11).AddMinutes(5);
        var far = near.AddYears(-2);
        // The day and its month stay in one line.
        Equal($"{near.Day}\u00a0{near.ToString("MMM", Lang.Culture)}, 11:05", Lang.When(near), "A day of this year needs no year.");
        Equal($"{far.Day}\u00a0{far.ToString("MMM yyyy", Lang.Culture)}, 11:05", Lang.When(far), "A day of another year needs its year.");
        Check(Lang.Date(near).EndsWith(near.Year.ToString()), "A date by itself keeps its year.");
    }

    private static void Cards()
    {
        var first = Choice.Card("way", "copy", "Copy", "The old one stays.");
        var second = Choice.Card("way", "attachDisk", "Move", "It is only at the new place afterwards, and this line is longer than the other one.");
        first.IsChecked = true;
        var host = new Border { Width = 700, Child = Choice.Cards("How", first, second) };
        using var window = new Fixture(new StackPanel { Children = { host } });
        Check(first.ActualWidth == second.ActualWidth && first.ActualHeight == second.ActualHeight && first.TranslatePoint(new Point(), host).Y == second.TranslatePoint(new Point(), host).Y, "The cards should be equal and beside each other.");
        window.Click(second);
        Check(second.IsChecked == true && first.IsChecked == false, "A press anywhere on the card should choose it.");
        host.Width = 360;
        window.Render();
        Check(second.TranslatePoint(new Point(), host).Y > first.TranslatePoint(new Point(), host).Y + first.ActualHeight, "Narrow cards should stand below each other.");
        InEveryTheme(window, mode => Check(Parts<Border>(second).Any(edge => edge.BorderThickness.Top == 2 && edge.BorderBrush == Colour("accent")), $"The chosen card ignores {mode}."));
    }

    private static void Contents()
    {
        var words = Words.Body("Words");
        var room = new Meter(.5, "Half");
        var main = new Stack(words, room);
        var aside = new Stack(Words.Section("Aside"));
        var page = new ContentPage(main, aside);
        var host = new Border { Width = 1200, Height = 400, Child = page };
        using var window = new Fixture(new StackPanel { Children = { host } });
        Point At(FrameworkElement part) => part.TranslatePoint(new Point(), page);
        Check(At(main) == new Point(24, 16) && At(aside).Y == 16 && At(aside).X > At(main).X + main.ActualWidth && aside.ActualWidth >= 320, $"A wide page should have two columns from the top left, not {At(main)} and {At(aside)}.");
        double narrower = main.ActualWidth;
        foreach (double width in (double[])[1920, 2560])
        {
            (window.Window.Width, host.Width) = (width + 40, width);
            window.Render();
            Check(main.ActualWidth > narrower && room.ActualWidth == main.ActualWidth && main.ActualWidth <= 1120 && aside.ActualWidth == 420 && words.ActualWidth <= 760, $"At {width} the page should use its room and keep words readable. It has {main.ActualWidth} and {aside.ActualWidth}, words {words.ActualWidth}.");
        }
        page.FillsWidth = true;
        window.Render();
        Check(main.ActualWidth == 2560 - 48 - 40 - 420 && room.ActualWidth == main.ActualWidth && words.ActualWidth <= 760, $"A page that fills the width should leave no room beside its parts and keep words readable. It has {main.ActualWidth} and words of {words.ActualWidth}.");
        page.Show(new Border(), null);
        window.Render();
        Check(Parts<Border>(page).Any(part => part.IsVisible && part.ActualWidth == 2560 - 48), "Other sections should fill the width too.");
        page.Show(main, aside);
        page.FillsWidth = false;
        window.Render();
        Check(main.ActualWidth == 1120, $"Without it a line should end where it can be followed, not after {main.ActualWidth}.");
        host.Width = 760 + 40 + 320 + 48;
        window.Render();
        Check(main.ActualWidth == 760 && aside.ActualWidth == 320, $"An ordinary window has other columns: {main.ActualWidth} and {aside.ActualWidth}.");
        host.Width = 860;
        window.Render();
        Check(At(aside).X == 24 && At(aside).Y > At(main).Y + main.ActualHeight, "A narrow page should have one column.");
        page.Notices.Tell(Outcome.Failure, "It did not work.");
        window.Render();
        Check(At(main).Y > 40, "A message should stand above the sections.");
    }

    private static void Unfolding()
    {
        var link = new Button { Content = "Open" };
        var line = new LineDisclosure("warning", "No backup", "12 days ago", link) { DetailState = State.Caution };
        using var window = new Fixture(new StackPanel { Children = { line } });
        var head = Parts<LineButton>(line).Single();
        Check(!link.IsVisible, "The explanation should be folded at first.");
        window.Click(head);
        Check(line.IsExpanded && link.IsVisible, "A press should unfold it.");
        link.Focus();
        line.IsExpanded = false;
        Check(head.IsKeyboardFocused, "The line should take the keyboard back.");
        var meter = new Meter(.8, "A") { More = .4 };
        Check(meter.IsTooMuch && AutomationProperties.GetName(meter) == "A, 80\u00a0% full, There is not enough room for this.", "A meter should say that something does not fit.");
        meter.More = -.2;
        Check(!meter.IsTooMuch, "Room that is freed always fits.");
    }

    private static void PanelHeader()
    {
        var list = new RecordList<Folder>("Files", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.SetItems(Folders(3000));
        var menu = new MenuButton("More", () => [new MenuItem { Header = "Remove" }]);
        var panel = new SidePanel { Title = "Photos", Status = new StateLabel("Ready", State.Active), Menu = menu, FillsHeight = true, Body = list };
        var layout = new PanelLayout(new Border()) { Height = 500, NarrowBelow = 600 };
        using var window = new Fixture(layout);
        layout.Open(panel);
        window.Render();
        Check(Parts<ListBoxItem>(panel).Count() is > 3 and < 60, "The list in the panel should be as high as the panel and make only its visible rows.");
        var leave = Parts<Button>(panel).Single(button => AutomationProperties.GetName(button) == panel.CloseText);
        Check(menu.IsVisible && menu.TranslatePoint(new Point(), panel).X < leave.TranslatePoint(new Point(), panel).X && menu.TranslatePoint(new Point(), panel).Y == leave.TranslatePoint(new Point(), panel).Y, "The menu should stand beside the button that closes.");
        Check(Parts<StateLabel>(panel).Single().IsVisible, "The state beside the title is missing.");
    }

    /// <summary>Title bar, tabs and side panel stand on the soft ground, the work lies on one light sheet, and a group stands out by its ground alone.</summary>
    private static void GroundAndSheet()
    {
        var group = new PanelLine("folder", "Documents") { IsBoxed = true };
        var other = new PanelLine("folder", "Pictures") { IsBoxed = true };
        var search = new SearchField("Find");
        var shell = new AppShell("Test") { Width = 1100, Height = 600 };
        foreach (string name in (string[])["First", "Second"]) shell.AddPage(name, () => new ListPage(name == "First" ? new Stack(group) : new Stack()) { Tools = name == "First" ? search : null });
        using var window = new Fixture(shell);
        var sheet = Parts<Sheet>(shell).First(part => part.IsVisible);
        var panel = new SidePanel { Title = "Details", Body = new Stack(other) };
        shell.Open(panel);
        window.Render();
        double At(FrameworkElement part) => part.TranslatePoint(new Point(), shell).X;
        double word = At(Parts<TextBlock>(Parts<TabItem>(shell).First()).First(text => text.Text == "First")), mark = At(Parts<Image>(shell.Header).First());
        Check(Near(At(search), 24) && Near(word, 24) && Near(mark, 24), $"The mark, the first tab and the work should begin at the same place, not at {mark}, {word} and {At(search)}.");
        InEveryTheme(window, mode =>
        {
            Check(shell.Background == Colour("surface-soft") && shell.Header.Background == Colour("surface-soft") && sheet.Background == Colour("canvas") && sheet.BorderBrush == Colour("border"), $"The ground or the sheet ignores {mode}.");
            Check(group.Background == Colour("surface-soft") && other.Background == Colour("canvas") && panel.Background == Colour("surface-soft"), $"A group should be soft on the sheet and light in the panel in {mode}.");
            Check(((SolidColorBrush)group.BorderBrush).Color.A == (mode == Appearance.Contrast ? 255 : 0), $"A group should have a frame only in contrast, not in {mode}.");
        });
        shell.Width = 620;
        window.Render();
        Check(shell.Layout.IsNarrow && other.Background == Colour("surface-soft") && panel.Background == Colour("canvas") && panel.CornerRadius.TopLeft == 12, "A panel over the page should be the sheet itself.");
        shell.ClosePanel();
        window.Render();
        Check(Near(At(search), 16), $"A narrow window should keep less room at its edges than {At(search)}.");
        shell.Front = new TaskPage(new Stack(Words.Title("Open"), new TextBox()));
        window.Render();
        Check(Parts<Sheet>(shell).Any(part => part.IsVisible && part != sheet), "One thing in place of the pages should lie on a sheet too.");
        shell.Front = null;
        window.Render();
        Check(sheet.IsVisible && Parts<Sheet>(shell).Count(part => part.IsVisible) == 1, "The sheet of the front stayed.");
    }

    /// <summary>The second button is light with a pale line in light, a soft fill in dark and only its line in contrast. Nothing else gets that line. Red words get full red under the pointer.</summary>
    private static void SecondButtons()
    {
        var second = new Button { Content = "Change…" };
        var off = new Button { Content = "Remove", IsEnabled = false };
        var danger = MenuButton.Item("delete", "Remove", () => { }, danger: true);
        var more = new MenuButton("More", () => [MenuButton.Item("copy", "Copy", () => { }), danger]);
        // With words it is an ordinary button. With its three dots alone it has no frame.
        var add = new MenuButton("Add", () => [MenuButton.Item("copy", "Copy", () => { })]) { Content = "Add" };
        Button[] others = [.. new[] { Jsy.Desktop.Look.Main, Jsy.Desktop.Look.Danger, Jsy.Desktop.Look.Quiet }.Select(look => new Command("Go", () => { }).Button(look))];
        var all = new StackPanel { Children = { second, off, add, more } };
        foreach (var other in others) all.Children.Add(other);
        using var window = new Fixture(all);
        Border Named(DependencyObject part, string name) => Part<Border>(part, name);
        InEveryTheme(window, mode =>
        {
            bool strict = mode == Appearance.Contrast;
            // The numbers of the look that the owner chose, not read from the file that the control reads too.
            string wanted = mode switch { Appearance.Light => "#FFFFFFFF #FFA9ACA8 #0F1D1E1C #1F1D1E1C", Appearance.Dark => "#24F2F4F1 #00FFFFFF #12F2F4F1 #24F2F4F1", _ => "#00FFFFFF line #00FFFFFF #00FFFFFF" };
            Equal(wanted.Replace("line", Colour("border").ToString()), $"{Named(second, "Surface").Background} {Named(second, "Frame").BorderBrush} {Colour("button-hover")} {Colour("button-pressed")}", $"The second button should have its own look in {mode}.");
            Check(Named(add, "Frame").BorderBrush == Colour("button-line") && Named(add, "Surface").Background == Colour("button") && second.FontWeight == FontWeights.SemiBold, $"A button with a menu should look like every second one in {mode}.");
            Check(Named(off, "Surface").Background == Colour("button-off") && off.Foreground == Colour("disabled") && ((SolidColorBrush)Named(off, "Frame").BorderBrush).Color.A == 0, $"A button that is off ignores {mode}.");
            foreach (var other in others) Check(((SolidColorBrush)Named(other, "Frame").BorderBrush).Color.A == (strict ? 255 : 0), $"Only the second button has a line of its own, in {mode}.");
        });
        // Windows tells a window about its pointer when it gets to it. So this waits for the state, at most a second, and says what it saw.
        var since = System.Diagnostics.Stopwatch.StartNew();
        window.Point(second);
        bool over, shaded, lined;
        while (true)
        {
            (over, shaded, lined) = (second.IsMouseOver, Named(second, "Wash").Background == Colour("button-hover"), Named(second, "Frame").BorderBrush == Colour("button-line"));
            if (over && shaded && lined || since.ElapsedMilliseconds >= 1000) break;
            window.Wait(TimeSpan.FromMilliseconds(20));
        }
        string saw = $"After {since.ElapsedMilliseconds} ms: the pointer is {(over ? "" : "not ")}over the button, its shade is {(shaded ? "" : "not ")}there, its line is {(lined ? "" : "not ")}there.";
        Console.WriteLine("  " + saw);
        Check(over && shaded && lined, "Under the pointer the second button should be shaded inside its line. " + saw);
        second.Focus();
        window.Press(Key.Space, up: false);
        Check(second.IsPressed && Named(second, "Wash").Background == Colour("button-pressed"), "While it is pressed the second button should be darker.");
        window.Press(Key.Space, down: false);
        more.Open();
        window.Render();
        Check(danger.Foreground == Colour("negative"), "An entry that removes something should be red.");
        danger.Focus();
        window.Render();
        Check(danger.IsHighlighted && danger.Foreground == Colour("on-negative") && Named(danger, "Wash").Background == Colour("negative"), "Under the pointer it should be filled with red.");
    }

    private static void ManyPages()
    {
        var shell = new AppShell("Test") { Width = 1100, Height = 600 };
        foreach (string name in (string[])["Overview", "Certificates", "Authorities", "Requests", "History", "Reports"]) shell.AddPage(name, () => new ListPage(new Stack(Words.Section(name))));
        using var window = new Fixture(shell);
        MenuButton More() => Parts<MenuButton>(shell).Single(button => AutomationProperties.GetName(button) == "More pages");
        string Shown() => string.Join('|', Parts<TabItem>(shell).Where(tab => tab.TranslatePoint(new Point(), shell).X > 0).Select(tab => tab.Header));
        Check(!More().IsVisible && Shown().EndsWith("Reports"), "With room all pages should show.");
        shell.Width = 520;
        window.Render();
        Check(More().IsVisible && Shown().StartsWith("Overview") && !Shown().Contains("Reports"), "Pages without room should go into the menu, not " + Shown() + ".");
        shell.Page = shell.Pages[5];
        window.Render();
        Check(Shown().StartsWith("Overview") && Shown().EndsWith("Reports"), "The open page should always show.");
        shell.Page = shell.Pages[0];
        window.Render();
        More().Open();
        window.Render();
        var item = OpenMenu()!.Items.OfType<MenuItem>().Single(item => (string)item.Header == "Reports");
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.Render();
        Check(shell.Page == shell.Pages[5], "The menu should open the page.");
        More().Close();
    }

    private static void AskedFromOutside()
    {
        var first = new Question("Git wants to use the key GitHub", "It asked just now.", "Deny", "Allow once") { Within = TimeSpan.FromSeconds(3), Part = () => new Fact("Program", "git.exe") };
        using var window = new Fixture(new StackPanel());
        var one = first.Ask();
        var two = (first with { Title = "Another key" }).Ask();
        window.Render();
        Window[] Open() => [.. app.Windows.OfType<Window>().Where(open => open.IsVisible && open != window.Window)];
        Check(Open().Length == 1 && Parts<TextBlock>(Open()[0]).Any(text => text.IsVisible && text.Text == "1 more question waits."), "Questions should come one after the other.");
        var allow = Parts<Button>(Open()[0]).Single(button => button.Content as string == "Allow once");
        Check(Parts<Button>(Open()[0]).Single(button => button.Content as string == "Deny").IsKeyboardFocused, "The safe answer should have the keyboard.");
        window.Click(allow);
        Check(!one.IsCompleted, "A press that was on its way already should not answer.");
        window.Wait(TimeSpan.FromMilliseconds(700));
        window.Click(allow);
        Check(one is { IsCompleted: true, Result: 1 } && Open().Length == 1, "The answer did not arrive, or the next question did not come.");
        window.Until(() => two.IsCompleted, "The time of a question never ends.");
        Check(two.Result == 0 && Open().Length == 0, "Without an answer the safe one should count.");
        var three = (first with { Part = null, TimeWords = left => $"This window closes in {left}, and Git stops." }).Ask();
        window.Render();
        Check(Parts<TextBlock>(Open()[0]).Any(text => text.IsVisible && text.Text is "This window closes in 3 seconds, and Git stops." or "This window closes in 2 seconds, and Git stops."), "The own words about the time do not show.");
        window.Until(() => three.IsCompleted, "With own words the time never ends.");
    }

    private static Window Asked(Fixture window)
    {
        window.Render();
        return app.Windows.OfType<Window>().Single(open => open.IsVisible && open != window.Window);
    }

    private static Button Offered(Window question, string words) => Parts<Button>(question).Single(button => button.Content as string == words);

    /// <summary>The person types in this program while the question appears, and goes on typing.</summary>
    private static void TypedMeanwhile()
    {
        using var window = new Fixture(new TextBox());
        var answer = new Question("Git wants to use the key GitHub", "", "Deny", "Allow once").Ask();
        var question = Asked(window);
        question.Close();
        window.Render();
        Check(!answer.IsCompleted && question.IsVisible, "The cross was pressed at the first moment and that was taken as an answer.");
        for (int i = 0; i < 12; i++)
        {
            window.Press(new[] { Key.Space, Key.Enter, Key.Escape, Key.A }[i % 4]);
            window.Wait(TimeSpan.FromMilliseconds(150));
        }
        Check(!answer.IsCompleted, "Somebody who went on typing answered the question.");
        window.Wait(TimeSpan.FromMilliseconds(700));
        window.Press(Key.Space);
        window.Wait(TimeSpan.FromMilliseconds(100));
        Check(answer is { IsCompleted: true, Result: 0 }, "After a pause a key should answer.");
    }

    /// <summary>The person types in another program while the question appears.</summary>
    private static void KeepsTheKeyboard()
    {
        string typed = System.IO.Path.GetTempFileName();
        using var window = new Fixture(new TextBox());
        using var other = Again("--other", typed);
        try
        {
            nint theirs = 0;
            window.Until(() =>
            {
                other.Refresh();
                return (theirs = other.MainWindowHandle) != 0;
            }, "The other program did not start.");
            SetForegroundWindow(theirs);
            window.Until(() => GetForegroundWindow() == theirs, "The other program did not come to the front.");
            window.Wait(TimeSpan.FromMilliseconds(400));
            var answer = new Question("Git wants to use the key GitHub", "", "Deny", "Allow once").Ask();
            var question = Asked(window);
            foreach (byte key in "A B\rC\u001bD"u8)
            {
                keybd_event(key, 0, 0, 0);
                keybd_event(key, 0, 2, 0);
                window.Wait(TimeSpan.FromMilliseconds(130));
            }
            Check(GetForegroundWindow() == theirs && !question.IsActive, "The question took the keyboard away from another program.");
            Check(question.IsVisible && question.Topmost && !answer.IsCompleted, "The question is not there, or something that was typed elsewhere answered it.");
            window.Until(() => System.IO.File.ReadAllText(typed).Replace("\r", "").Replace("\n", "") == "a bcd", "The other program did not get everything that was typed.");
            window.Click(Parts<TextBlock>(question).First(text => text.Text == "Git wants to use the key GitHub"));
            Check(question.IsActive && Offered(question, "Deny").IsKeyboardFocused, "When the person comes to the question, the keyboard should be on the safe answer.");
            window.Click(Offered(question, "Allow once"));
            window.Wait(TimeSpan.FromMilliseconds(100));
            Check(answer is { IsCompleted: true, Result: 1 }, "A press on the question should answer it.");
        }
        finally
        {
            other.Kill();
            other.WaitForExit();
            System.IO.File.Delete(typed);
        }
    }

    private static void Devices()
    {
        Device disk = new("disk", "System disk") { Blocked = "Windows runs from this disk." }, old = new("old", "Backup drive", "E:"), card = new("card", "New card", "F:"), other = new("other", "Second card");
        var choice = new DeviceChoice("Put the card in.");
        int changed = 0;
        choice.Changed += () => changed++;
        using var window = new Fixture(new StackPanel { Children = { choice } }, 400);
        Check(Line(choice, "Put the card in.").IsVisible, "Nothing says what to do.");
        choice.Show([disk, old]);
        window.Render();
        Check(choice.Chosen is null && !Parts<RadioButton>(choice).First().IsEnabled && Line(choice, "Windows runs from this disk.").IsVisible, "What was there from the start should not be chosen, and the disk of Windows never.");
        window.Heard();
        choice.Show([disk, old, card]);
        window.Render();
        Check(choice.Chosen == card && changed == 1 && window.Heard().Any(words => words.Contains("New card")), "The new card should be chosen and named.");
        window.Click(Parts<RadioButton>(choice).ElementAt(1));
        Check(choice.Chosen == old && changed == 2, "A press should choose another one.");
        choice.Show([disk, old, card, other]);
        window.Render();
        Check(choice.Chosen == old, "What the person chose should stay when another one comes.");
        choice.Show([disk, card, other]);
        window.Render();
        Check(choice.Chosen is null && changed == 3 && Parts<RadioButton>(choice).All(row => row.IsChecked != true), "The chosen one is gone, so nothing should be chosen.");
        // Two at once, for example from a reader that was plugged in with its cards. Erasing the wrong one can't be undone.
        choice.Show([disk]);
        choice.Show([disk, card, other]);
        window.Render();
        Check(choice.Chosen is null && changed == 3 && Line(choice, "Several were plugged in. Choose one.").IsVisible, "When two come at once, the person should choose.");
        window.Click(Parts<RadioButton>(choice).ElementAt(2));
        Check(choice.Chosen == other && changed == 4, "A press should choose one of the two.");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, int flags, nint extra);

    /// <summary>A second program with one field. It keeps in a file what somebody types.</summary>
    internal static int Other(string file)
    {
        var field = new TextBox { AcceptsReturn = true };
        field.TextChanged += (_, _) => System.IO.File.WriteAllText(file, field.Text);
        var window = new Window { Title = "Another program", Width = 420, Height = 260, Left = 40, Top = 40, WindowStartupLocation = WindowStartupLocation.Manual, Content = field };
        window.Loaded += (_, _) => field.Focus();
        return new Application().Run(window);
    }

    /// <summary>An answer needs the password. Every way around it is closed.</summary>
    private static void AskedForSecret()
    {
        using var window = new Fixture(new StackPanel());
        SecretField field = null!;
        int looked = 0;
        bool broken = false;
        Question ask = new("Git wants to use the key GitHub", "The keys are locked.", "Deny", "Allow once", "Allow until locked")
        {
            Secret = () => field = new SecretField("_Password") { IsOptional = true },
            Check = async (answer, given, stop) =>
            {
                looked++;
                await Task.Delay(40, stop);
                if (broken) throw new System.IO.IOException("The vault is on a drive that is gone.");
                using var right = new Secret("synthetic");
                return given.Is(right) ? null : "";
            }
        };
        var pause = TimeSpan.FromMilliseconds(700);
        void Enter(string secret)
        {
            ((PasswordBox)field.Input).Password = secret;
            window.Press(Key.Enter);
            window.Wait(TimeSpan.FromMilliseconds(150));
        }

        var one = ask.Ask();
        var question = Asked(window);
        Check(field.Input.IsKeyboardFocused, "The keyboard should begin in the field.");
        window.Wait(pause);
        Enter("");
        Check(!one.IsCompleted && looked == 0 && field.Error.Length > 0, "An empty field was taken as a yes.");
        window.Click(Offered(question, "Allow once"));
        Check(!one.IsCompleted && looked == 0, "An empty field was taken as a yes with the pointer.");
        broken = true;
        Enter("synthetic");
        Check(!one.IsCompleted && looked == 1 && field.Error.Contains("a drive that is gone") && !field.IsEmpty, "An error of the check should show in the field and keep the entry.");
        broken = false;
        for (int i = 0; i < 3; i++)
        {
            Enter("wrong");
            Check(!one.IsCompleted && looked == 2 + i && field.IsEmpty && field.Error.Length > 0 && field.Input.IsKeyboardFocused, "A wrong password should leave the question open, with the keyboard in the empty field.");
        }
        Check(field.Error.Contains("seconds"), "The third wrong password brings no pause.");
        Enter("synthetic");
        Check(!one.IsCompleted && looked == 4, "The pause does not hold the answer back.");
        window.Press(Key.Escape);
        window.Wait(TimeSpan.FromMilliseconds(100));
        Check(one is { IsCompleted: true, Result: 0 } && field.IsEmpty, "Escape should be the safe answer, and the field empty afterwards.");

        var two = ask.Ask();
        Asked(window);
        window.Wait(pause);
        Enter("synthetic");
        Check(!two.IsCompleted && looked == 4 && field.Error.Contains("second"), "A new question should not end the pause after wrong passwords.");
        window.Wait(TimeSpan.FromSeconds(5));
        Enter("synthetic");
        Check(two is { IsCompleted: true, Result: 2 } && looked == 5 && field.IsEmpty, "The right password with Enter should be the main answer, and the field empty afterwards.");

        // The program that asked is gone while the password is still being checked.
        using var stop = new CancellationTokenSource();
        var three = ask.Ask(stop.Token);
        Asked(window);
        window.Wait(pause);
        ((PasswordBox)field.Input).Password = "synthetic";
        window.Press(Key.Enter);
        stop.Cancel();
        window.Until(() => three.IsCompleted, "The question stays although nobody waits for it.");
        Check(three.Result == 0 && field.IsEmpty, "A question that nobody waits for should end with the safe answer.");
        // An answer that trusts somebody needs its button.
        var trust = new Question("A new server", "", "Deny", "Trust it") { IsDeliberate = true, Secret = () => new SecretField("_Password"), Check = (_, _, _) => Task.FromResult<string?>(null) }.Ask();
        var asked = Asked(window);
        window.Wait(TimeSpan.FromMilliseconds(800));
        Parts<PasswordBox>(asked).Single().Password = "right";
        Parts<PasswordBox>(asked).Single().Focus();
        window.Press(Key.Enter);
        window.Wait(TimeSpan.FromMilliseconds(200));
        Check(!trust.IsCompleted, "Enter in the secret gave an answer that trusts somebody.");
        Offered(asked, "Trust it").Focus();
        window.Press(Key.Enter);
        window.Until(() => trust.IsCompleted, "Enter on the button should answer.");
        Equal(1, trust.Result, "The answer is wrong.");
        Throws<ArgumentException>(() => _ = new Question("Title", "", "No", "Yes") { Secret = () => new SecretField("_Password") }.Ask(), "A secret without a check was accepted.");
    }

    private static void BesideTheClock()
    {
        var shell = new AppShell("Test") { Width = 800, Height = 500 };
        shell.AddPage("Page", () => new ListPage(new Stack(Words.Section("Page"))));
        using var window = new Fixture(shell);
        shell.Sign = new TraySign("Test", new System.Windows.Media.Imaging.RenderTargetBitmap(32, 32, 96, 96, System.Windows.Media.PixelFormats.Pbgra32), () => [new Command("Quit", shell.Quit)]) { Words = "Open", State = State.Active };
        shell.Close();
        window.Render();
        Check(!shell.IsVisible, "Closing should hide the window while the sign is there.");
        shell.BringBack();
        window.Render();
        Check(shell.IsVisible && shell.Pages[0].Content is not null, "The sign should bring the window back as it was.");
        bool closed = false;
        shell.Closed += (_, _) => closed = true;
        shell.Quit();
        Check(closed && shell.Sign is null, "Quit should end the window and its sign.");
    }

    private static void Padlock()
    {
        var keys = new KeyTime();
        int asked = 0;
        var shell = new AppShell("Test") { Width = 1000, Height = 600 };
        shell.AddPage("Page", () => new ListPage(new Stack(Words.Section("Page"))));
        shell.Header.SetCommands(new Command("Settings", () => { }, "adjustments"));
        shell.Header.Keys = new KeyButton(keys, new Command("Unlock", () => { asked++; }));
        using var window = new Fixture(shell);
        Check(window.Find("Locked", ControlType.Button) is not null, "The padlock does not say that the keys are locked.");
        window.Invoke("Locked");
        window.Render();
        Equal(1, asked, "A press should ask for the secret.");
        keys.Open(TimeSpan.FromMinutes(15));
        window.Render();
        string words = "Keys open until " + keys.Until!.Value.ToString("t", Lang.Culture);
        Check(window.Find(words, ControlType.Button) is not null && window.Heard().Any(heard => heard.Contains("Keys open until")), "The padlock does not say how long the keys are open.");
        window.Invoke(words);
        window.Render();
        Check(!keys.IsOpen && asked == 1 && window.Find("Locked", ControlType.Button) is not null, "A press should lock the open keys.");
        shell.Width = 420;
        window.Render();
        Check(window.Find("Locked", ControlType.Button) is not null, "A narrow header should keep the name of the padlock.");
        keys.Open(TimeSpan.FromMinutes(15));
        window.Render();
        Check(window.Find("Keys open until " + keys.Until!.Value.ToString("t", Lang.Culture), ControlType.Button) is not null, "In a narrow header a screen reader should hear the whole sentence.");
        Check(!Parts<TextBlock>(shell.Header).Any(text => text.IsVisible && text.ActualWidth > 0 && text.Text.StartsWith("Keys open", StringComparison.Ordinal)), "A narrow header should show only the padlock.");
    }

    private static void FormInSummary()
    {
        var size = new NumberField("_Size", 1, 100, "GB") { Value = 64 };
        var summary = new Summary("Size", () => $"{size.Value} GB", new Stack(size));
        var form = new Form(new Field("_Name", new TextBox()), summary);
        int saved = 0;
        var save = form.Submit("Save", () => { saved++; });
        using var window = new Fixture(new StackPanel { Children = { form, save.Button() } }, 400);
        ((TextBox)size.Input).Text = "500";
        summary.IsOpen = false;
        window.Render();
        _ = save.Run();
        window.Render();
        Check(saved == 0 && summary.IsOpen && size.Input.IsKeyboardFocusWithin && size.Error.Length > 0, "A wrong field in a closed summary should open it and have the keyboard.");
        ((TextBox)size.Input).Text = "32";
        _ = save.Run();
        window.Until(() => saved == 1, "The corrected form was not saved.");
    }

    private static void Outside()
    {
        bool there = false;
        var job = new Job("Start the board", async (job, stop) => await job.WaitFor(_ => Task.FromResult(there), stop, (0, "Is the cable in?"), (600, "Too late"))) { StopWords = "Stop waiting" };
        var view = new JobView(job);
        using var window = new Fixture(new StackPanel { Children = { view } }, 400);
        job.Start();
        window.Until(() => Parts<TextBlock>(view).Any(text => text.IsVisible && text.Text == "Is the cable in?"), "The hint does not show.");
        there = true;
        window.Until(() => job.State == JobState.Done, "The work should go on when the device is there.");
        Check(job.Hint.Length == 0, "The hint should go away.");
    }

    /// <summary>The app was closed in the middle of its second step, or the person stopped it there.</summary>
    private static void BrokenOff()
    {
        JobStep? second = null;
        var job = new Job("Move the system", async (job, stop) =>
        {
            JobStep first = job.AddStep("Save it"), next = second = job.AddStep("Load it");
            next.StoppedWords = "Begins again when you continue.";
            await first.Run(() => Task.Delay(1100, stop));
            await next.Run(() => Task.Delay(Timeout.Infinite, stop));
        }) { StopWords = "Stop moving" };
        var view = new JobView(job);
        using var window = new Fixture(new StackPanel { Children = { view } }, 400);
        job.Start();
        window.Until(() => second?.State == StepState.Running && Parts<ProgressStep>(view).Any(step => step.State == StepState.Running && step.Title == second.Title), "The second step does not begin.");
        window.Render();
        var steps = Parts<StepList>(view).Single();
        TextBlock Time() => Parts<TextBlock>(view).Single(text => text.IsVisible && (text.Text.EndsWith("so far", StringComparison.Ordinal) || text.Text.StartsWith("Took", StringComparison.Ordinal)));
        Check(Bottom(Time(), view) <= Top(steps, view), "The time of the whole job should stand above its steps.");
        job.Stop();
        window.Until(() => !job.IsActive && ShowsEnd(view), "The job does not stop.");
        window.Render();
        var line = steps.Steps[1];
        Check(line.State == StepState.Cancelled && Parts<TextBlock>(line).Any(text => text.IsVisible && text.Text == "Stopped") && Parts<TextBlock>(line).Any(text => text.IsVisible && text.Text == "Begins again when you continue."), "The step that broke off should say so and what becomes of it.");
        Check(Bottom(Time(), view) <= Top(steps, view), "The time should stay where it was.");
        Check(!Parts<TextBlock>(steps.Steps[0]).Any(text => text.IsVisible && text.Text == "Stopped"), "Only the step that broke off should say so.");

        var left = new Job("Move the system", (_, _) => Task.CompletedTask);
        left.EndAs(JobState.Unfinished, "The app was closed.");
        var other = new JobView(left);
        ((StackPanel)view.Parent).Children.Add(other);
        window.Render();
        bool Says() => Parts<TextBlock>(other).Any(text => text.IsVisible && text.Text == "Not finished");
        Check(Says(), "The result should say its state.");
        other.SaysState = false;
        window.Render();
        Check(!Says() && Parts<TextBlock>(other).Any(text => text.IsVisible && text.Text == "The app was closed."), "The page says the state already, so only the reason should stay.");
    }

    private static void NoWayBack()
    {
        int written = 0;
        var guide = new Guide(new Command("Finish", () => { }));
        guide.AddStep("Card", new Stack(Words.Body("Choose")));
        var write = guide.AddStep("Write", new Stack(Words.Body("Write it")), () => { written++; return null; });
        (write.NoReturn, write.NextWords) = ("The card is written then.", "Write the card");
        guide.AddStep("Start", new Stack(Words.Body("Start it")));
        using var window = new Fixture(new Border { Child = guide, Height = 420 }, 800);
        window.Invoke("Next");
        window.Render();
        Check(Parts<TextBlock>(guide).Any(text => text.IsVisible && text.Text == "The card is written then."), "The step does not say that there is no way back.");
        window.Invoke("Write the card");
        window.Render();
        Check(guide.Step == 2 && window.Find("Back", ControlType.Button) is null, "Nobody should go back behind a written card.");
        window.Invoke("Next");
        window.Render();
        Equal(1, written, "The card was written again");
    }

    private static void CodesAndPictures()
    {
        var code = new QrFrame(new bool[25, 25], "Scan it.", "https://example.net", "Address");
        var picture = new NumberedPicture(new System.Windows.Media.Imaging.RenderTargetBitmap(300, 100, 96, 96, System.Windows.Media.PixelFormats.Pbgra32), "The back", 300, new PicturePlace(.1, .5, "Power", "USB-C"), new PicturePlace(.9, .5, "Network"));
        var host = new StackPanel { Children = { code, picture }, HorizontalAlignment = HorizontalAlignment.Left, Width = 700 };
        using var window = new Fixture(new StackPanel { Children = { host } }, 720);
        Check(window.Find("Scan it.") is not null && window.Find("Copy Address", ControlType.Button) is not null, "The code has no name or cannot be copied.");
        Check(window.Find("1 · Power · USB-C") is not null && window.Find("The back") is not null, "The numbers are not read out with their words.");
        double Top(string words) => Line(picture, words).TranslatePoint(new Point(), picture).Y;
        Check(Top("Power") < 40, "With room the words should stand beside the picture.");
        host.Width = 340;
        window.Render();
        Check(Top("Power") >= 100, "Without room the words should stand below the picture.");
    }
}
