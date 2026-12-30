using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Jsy.Desktop;

/// <summary>What opens shows from its beginning, with the keyboard where the person sees it. The strip at the lower end is there only with something in it.</summary>
internal static partial class LiveChecks
{
    /// <summary>
    /// Every place where something opens, in the narrowest window with the largest text. All of them are tried, and the message names each one that is wrong.
    /// </summary>
    private static void OpensAtItsBeginning()
    {
        var faults = new List<string>();
        Theme.Follow(app.Resources, Appearance.Light);
        try
        {
            Theme.TextSize = 2.25;
            OpenedGuides(faults);
            OpenedHelp(faults);
            OpenedPanel(faults);
            OpenedFront(faults);
            OpenedPages(faults);
            OpenedFolder(faults);
            OpenedResult(faults);
        }
        finally
        {
            Theme.TextSize = 0;
            Theme.Unfollow(app.Resources);
        }
        Equal("", string.Join(" | ", faults), "In the narrow window with the largest text:");
    }

    /// <summary>The narrowest window. The largest pictures are as high.</summary>
    private static Fixture ShowNarrow(AppShell shell)
    {
        (shell.Width, shell.Height) = (shell.MinWidth, 980);
        var window = Show(shell);
        shell.Width = shell.MinWidth;
        window.Render();
        return window;
    }

    private static UIElement Far(double height = 420) => new Border { Height = height };

    /// <summary>The place of a part in what scrolls around it, from the inside. Empty when all of it shows, or the first lines of a tall one.</summary>
    private static string Hidden(FrameworkElement part)
    {
        if (!part.IsVisible) return "is not there";
        // On a low screen what scrolls can be lower than one row. Then the row has to begin at its top.
        double edge = IsLowScreen ? 2 : 1;
        for (DependencyObject? parent = part; parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
            if (parent is ScrollViewer view && view != part)
            {
                double top = part.TranslatePoint(default, view).Y;
                if (IsLowScreen && view.ActualHeight < 50 && top >= -edge && top <= 5) continue;
                if (top < -edge || top + Math.Min(part.ActualHeight, 44) > view.ActualHeight + 1) return $"stands at {top:0} of {view.ActualHeight:0}";
            }
        return "";
    }

    /// <summary>A screen of 1080 lines at 300 % has room for 312. No window that a check asks for gets its height there.</summary>
    private static bool IsLowScreen => SystemParameters.WorkArea.Height < 480;

    /// <summary>The same for the row with the keyboard.</summary>
    private static string AwayFromKeyboard() => Keyboard.FocusedElement is ListBoxItem row ? Hidden(row) : $"is none but {Keyboard.FocusedElement?.GetType().Name ?? "nothing"}";

    /// <summary>The same for an input. It shows only with its label, its ring and the line below.</summary>
    private static string HiddenField(FrameworkElement input)
    {
        FrameworkElement field = input;
        for (DependencyObject? parent = input; parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent)) if (parent is Field found) field = found;
        for (DependencyObject? parent = field; parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
            if (parent is ScrollViewer view && field.TranslatePoint(default, view).Y is var top && (top < -1 || top + field.ActualHeight + 4 > view.ActualHeight + 1 && view.VerticalOffset < view.ScrollableHeight - 1))
                return $"reaches from {top:0} to {top + field.ActualHeight:0} of {view.ActualHeight:0}";
        return "";
    }

    /// <summary>The beginning shows, and the keyboard is on the wanted part, which shows too. Without a wanted part it is on none that is out of sight.</summary>
    private static void Look(List<string> faults, string where, FrameworkElement beginning, FrameworkElement? wanted, FrameworkElement around)
    {
        if (Hidden(beginning) is { Length: > 0 } hidden) faults.Add($"{where}: the beginning {hidden}");
        var focused = Keyboard.FocusedElement as FrameworkElement;
        if (wanted is not null)
        {
            if (!wanted.IsKeyboardFocusWithin) faults.Add($"{where}: the keyboard is on {Keyboard.FocusedElement?.GetType().Name ?? "nothing"} and not in the field");
            else if (HiddenField(wanted) is { Length: > 0 } away) faults.Add($"{where}: the field {away}");
        }
        else if (!around.IsKeyboardFocusWithin || focused is null) faults.Add($"{where}: the keyboard is on {Keyboard.FocusedElement?.GetType().Name ?? "nothing"} outside");
        else if (focused is Control && focused is not (SidePanel or Window) && Hidden(focused) is { Length: > 0 } away) faults.Add($"{where}: the keyboard is on a {focused.GetType().Name} that {away}");
    }

    /// <summary>Tab leads to the field that waited further down, and it shows then.</summary>
    private static void TabLeadsTo(List<string> faults, string where, Fixture window, FrameworkElement field)
    {
        for (int i = 0; i < 8 && !field.IsKeyboardFocusWithin; i++) window.Press(Key.Tab);
        window.Render();
        if (!field.IsKeyboardFocusWithin) faults.Add($"{where}: Tab does not lead to the field");
        else if (HiddenField(field) is { Length: > 0 } away) faults.Add($"{where}: after Tab the field {away}");
    }

    private static void ToTheEnd(DependencyObject part)
    {
        foreach (var view in Parts<ScrollViewer>(part).Where(view => view is { IsVisible: true, ScrollableHeight: > 0, CanContentScroll: false })) view.ScrollToEnd();
    }

    /// <summary>In a panel, which scrolls the whole guide, and on a page with something above it.</summary>
    private static void OpenedGuides(List<string> faults)
    {
        foreach (bool inPanel in (bool[])[true, false])
        {
            string where = inPanel ? "guide in a panel" : "guide on a page";
            TextBox far = new(), near = new(), wrong = new();
            var guide = new Guide(new Command("Finish", () => { })) { StepsAbove = true, HasSummary = false };
            guide.AddStep("Read", new Stack(Words.Body("Long."), Far(900)));
            guide.AddStep("Far", new Stack(Words.Title("Your board is there"), Far(), new Field("Place", far)));
            var name = new Field("Name", wrong);
            guide.AddStep("Near", new Stack(new Field("Size", near), name, Far(900)), () => name.Error = wrong.Text.Length == 0 ? "Enter a name." : "");
            guide.AddStep("Done", new Stack(Words.Body("Done.")));
            var shell = new AppShell("Test");
            shell.AddPage("Page", () => inPanel ? new ContentPage(new Stack(Words.Body("Page"))) : new ContentPage(new Stack(Far(300), guide)));
            using var window = ShowNarrow(shell);
            if (inPanel)
            {
                var panel = new SidePanel { Title = "Write a card" };
                guide.PutInto(panel);
                shell.Open(panel);
                window.Render();
            }
            FrameworkElement Rail() => Parts<Button>(guide).First(button => button.IsVisible);
            Button Next() => Parts<Button>(shell).Last(button => button.IsVisible && button.Style == app.TryFindResource("Primary"));
            void GoOn(int to)
            {
                ToTheEnd(shell);
                window.Render();
                Next().Focus();
                window.Press(Key.Enter);
                window.Until(() => guide.Step == to, "Next did not lead on.");
                window.Render();
            }
            GoOn(1);
            Look(faults, where + ", a field further down", Rail(), null, guide);
            if (far.IsKeyboardFocused) faults.Add(where + ": the field out of sight has the keyboard");
            TabLeadsTo(faults, where, window, far);
            GoOn(2);
            Look(faults, where + ", a field at the top", Rail(), near, guide);
            ToTheEnd(shell);
            window.Render();
            Next().Focus();
            window.Press(Key.Enter);
            window.Until(() => name.Error.Length > 0, "The step was not checked.");
            window.Render();
            Look(faults, where + ", a wrong field", Parts<Label>(name).First(), wrong, guide);
        }
    }

    private static void OpenedHelp(List<string> faults)
    {
        string filler = string.Join("\n\n", Enumerable.Repeat("A sentence that makes this subject as long as a law, so that it has to scroll.", 16));
        var subjects = new HelpSubjects(typeof(LiveChecks).Assembly)
            .Add("en", "one", $"# The first subject\n{filler}\n## Here\n{filler}\n## There\n{filler}\n## Then\n{filler}\n## Now\n{filler}").Add("en", "two", $"# The second subject\n{filler}\n{filler}");
        var (shell, _) = TestShell();
        shell.Help = () => subjects;
        using var window = ShowNarrow(shell);
        shell.ShowHelp("one");
        window.Render();
        var help = (HelpPanel)shell.Panel!;
        TextBlock Title(string words) => Parts<TextBlock>(help).First(text => text.IsVisible && text.Text == words);
        Parts<TextBlock>(help).Where(text => text.IsVisible).SelectMany(text => text.Inlines.OfType<Hyperlink>()).Single(link => ((Run)link.Inlines.FirstInline).Text == "There").DoClick();
        window.Render();
        Look(faults, "a heading of the help", Title("There"), Title("There"), help);
        help.Subject = "two";
        window.Render();
        Look(faults, "a subject after another one", Title("The second subject"), null, help);
        ToTheEnd(help);
        window.Render();
        shell.ClosePanel();
        window.Render();
        shell.ShowHelp("one");
        window.Render();
        help = (HelpPanel)shell.Panel!;
        Look(faults, "the help again", Title("The first subject"), Parts<SearchField>(help).First(), help);
    }

    private static void OpenedPanel(List<string> faults)
    {
        var (shell, _) = TestShell();
        using var window = ShowNarrow(shell);
        TextBox far = new(), near = new();
        var words = Words.Body("What this is for.");
        var tall = new SidePanel { Title = "New key", Body = new Stack(words, Far(), new Field("Name", far)) };
        shell.Open(tall);
        window.Render();
        Look(faults, "a panel with a field further down", words, null, tall);
        TabLeadsTo(faults, "a panel", window, far);
        var field = new Field("Name", near);
        tall.Body = new Stack(field, Far(900));
        window.Render();
        Look(faults, "other content in a panel", Parts<Label>(field).First(), near, tall);
    }

    private static void OpenedFront(List<string> faults)
    {
        var (shell, _) = TestShell();
        using var window = ShowNarrow(shell);
        Parts<SearchField>(shell).First().Focus();
        PasswordBox far = new(), near = new();
        PageTitle one = new("Open your keys", "They are locked."), two = new("Open your keys", "They are locked."), three = new("Choose another password");
        var page = new TaskPage(new Stack(one, Far(), new Field("Password", far)));
        shell.Front = page;
        window.Render();
        Look(faults, "a page in place of all, a field further down", one, null, shell);
        TabLeadsTo(faults, "a page in place of all", window, far);
        page.Content = new Stack(three, Far(), new Field("Password", new PasswordBox()), Far(900));
        window.Render();
        Look(faults, "other content in its place", three, null, page);
        shell.Front = new TaskPage(new Stack(two, new Field("Password", near), Far(900)));
        window.Render();
        Look(faults, "a page in place of all", two, near, shell);
    }

    private static void OpenedPages(List<string> faults)
    {
        var (shell, _) = TestShell();
        var last = new TextBox();
        var sections = new ContentPage(new Stack(Far(900), new Field("Last", last)));
        shell.AddPage("Sections", () => sections);
        using var window = ShowNarrow(shell);
        // A list that has nothing any more says so in its place.
        var list = (ListPage)shell.Page!.Content!;
        Parts<ListBoxItem>(list).First().Focus();
        list.Show(ListState.Empty, string.Join(' ', Enumerable.Repeat("Add the folders that are saved every day.", 5)), new Command("Add a folder", () => { }));
        window.Render();
        var nothing = Parts<EmptyPage>(list).Single(page => page.IsVisible);
        Look(faults, "an empty list", Parts<TextBlock>(nothing).First(text => text.IsVisible && text.Text == nothing.Title), null, list);
        shell.Page = shell.Pages[^1];
        window.Render();
        last.Focus();
        window.Render();
        var heading = Words.Heading("Another disk");
        sections.Show(new Stack(heading, Far(900), new Field("Last", new TextBox())));
        window.Render();
        Look(faults, "other sections of a page", heading, null, sections);
    }

    private static void OpenedFolder(List<string> faults)
    {
        var picker = new ContentPicker("Backup", "", (folder, _) => Task.FromResult<IReadOnlyList<ContentEntry>>([.. Enumerable.Range(1, 9).Select(i => new ContentEntry($"{folder}/{i}", $"Folder {i}", true, 1, null, 1))]));
        var (shell, _) = TestShell();
        using var window = ShowNarrow(shell);
        shell.Open(new SidePanel { Title = "Get files back", Body = new Stack(Words.Body("Tick what you need."), picker) });
        window.Render();
        window.Until(() => Parts<ListBoxItem>(picker).Any(), "The folder was not read.");
        var row = Parts<ListBoxItem>(picker).Last();
        row.Focus();
        window.Render();
        window.Press(Key.Enter);
        window.Until(() => picker.Folder.Length > 0, "Enter did not open the folder.");
        window.Render();
        Look(faults, "another folder", Parts<Button>(picker).First(button => button.IsVisible), Parts<ListBoxItem>(picker).First(), picker);
    }

    /// <summary>The person stops work with many steps. How it ended stands below them.</summary>
    private static void OpenedResult(List<string> faults)
    {
        var job = new Job("Copy", async (job, stop) =>
        {
            for (int i = 1; i < 12; i++) await job.AddStep("Step " + i).Run(() => Task.Delay(1, stop));
            await job.AddStep("Copy the files").Run(() => Task.Delay(Timeout.Infinite, stop));
        }) { StopWords = "Stop copying" };
        var view = new JobView(job);
        var panel = new SidePanel { Title = "Copy", Body = new Stack(view) };
        var stop = view.StopButton();
        panel.SetButtons(stop);
        var (shell, _) = TestShell();
        using var window = ShowNarrow(shell);
        shell.Open(panel);
        job.Start();
        window.Until(() => job.Steps.Count == 12 && stop.IsVisible, "The work does not run.");
        window.Render();
        stop.Focus();
        window.Press(Key.Enter);
        window.Until(() => !job.IsActive && ShowsEnd(view), "The work did not stop.");
        window.Render();
        Look(faults, "the end of the work", Parts<Notice>(view).First(), null, view);
    }

    /// <summary>
    /// The strip with a line at the lower end of a panel or a guide. A panel without buttons once kept its messages for itself, because the strip waited for them to show inside it.
    /// </summary>
    private static void StripOnlyWithContent()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var panel = new SidePanel { Title = "Details", Body = new Stack(Words.Body("Nothing to press here.")) };
        shell.Open(panel);
        window.Render();
        double Rest(FrameworkElement part) => part.ActualHeight - Bottom(Parts<ScrollViewer>(part).First(view => view.IsVisible), part);
        Check(Rest(panel) < 2, $"A panel without buttons leaves {Rest(panel):0} below its content.");
        panel.Notices.Tell(Outcome.Failure, "The drive was full.");
        window.Render();
        Check(Parts<Notice>(panel).Any(notice => notice is { IsVisible: true, ActualHeight: > 30 } && notice.Message == "The drive was full.") && Rest(panel) > 40, "A panel without buttons has to show its messages.");
        panel.Notices.Clear();
        window.Render();
        Check(Rest(panel) < 2, "The strip should go with its last message.");
        // An error of a command that was used in the panel comes the same way.
        var broken = new Command("Read it", () => throw new InvalidOperationException("The disk does not answer."));
        panel.Body = new Stack(broken.Button());
        window.Render();
        window.Invoke("Read it");
        window.Render();
        Check(Parts<Notice>(panel).Any(notice => notice.IsVisible && notice.Message == "The disk does not answer."), "An error in a panel without buttons has to reach the person.");
        // The button that stops the work goes with the work.
        var job = new Job("Copy", (_, _) => Task.CompletedTask) { StopWords = "Stop copying" };
        var view = new JobView(job);
        panel.Body = new Stack(view);
        panel.Notices.Clear();
        panel.Notices.Visibility = Visibility.Collapsed;
        panel.SetButtons(view.StopButton());
        job.Start();
        window.Until(() => job.State == JobState.Done && ShowsEnd(view), "The work does not end.");
        window.Render();
        Check(Rest(panel) < 2, $"After the work an empty strip of {Rest(panel):0} stays.");
        shell.ClosePanel();

        var guide = new Guide(new Command("Again", () => { })) { StepsAbove = true, HasSummary = false };
        guide.AddStep("Wait", new Stack(Words.Body("It is being written."))).GoesOnByItself = true;
        guide.AddStep("Done", new Stack(Words.Body("The card is ready.")));
        using var second = new Fixture(guide, 900);
        second.Render();
        Check(Rest(guide) < 2, $"A step without a button leaves a strip of {Rest(guide):0}.");
        guide.Step = 1;
        second.Render();
        Check(Rest(guide) > 40, "The last step should have its button.");
    }

    /// <summary>
    /// A first field at every height of a panel. The keyboard goes to it only when it shows whole, and Tab always brings the whole field into view. Half of it once stood under the buttons.
    /// </summary>
    private static void WholeFields()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var faults = new List<string>();
        int given = 0, waited = 0;
        for (int height = 330; height <= 560; height += 9)
        {
            var input = new TextBox();
            var panel = new SidePanel { Title = "Lost or stolen", Body = new Stack(Far(height), new Field("Password of your vault", input, "It opens the vault for this one time."), Far(80)) };
            panel.SetCommands(new Command("Make them new", () => { }));
            shell.Open(panel);
            window.Render();
            if (input.IsKeyboardFocused) given++;
            else waited++;
            if (input.IsKeyboardFocused && HiddenField(input) is { Length: > 0 } cut) faults.Add($"Below {height} the field with the keyboard {cut}");
            for (int i = 0; i < 6 && !input.IsKeyboardFocused; i++) window.Press(Key.Tab);
            window.Render();
            if (!input.IsKeyboardFocused || HiddenField(input) is { Length: > 0 }) faults.Add($"Below {height}, after Tab, the field {HiddenField(input)}");
            shell.ClosePanel();
        }
        Equal("", string.Join(" | ", faults), "At every height:");
        Check(given > 2 && waited > 2, $"The heights prove nothing: {given} with the keyboard, {waited} without.");
    }

    /// <summary>
    /// A list below an answer, a message and the search. With the largest text nothing was left for its rows. At every size three rows show together now, and the keyboard reaches all of them.
    /// </summary>
    private static void RowsAtEverySize()
    {
        var faults = new List<string>();
        Theme.Follow(app.Resources, Appearance.Light);
        try
        {
            foreach (int count in (int[])[400, 12])
            foreach (double text in (double[])[1, 1.5, 2.25])
                foreach (var size in (Size[])[new(1090, 750), new(1500, 980), new(480, 700)])
                {
                    bool isLong = count > 50;
                    Theme.TextSize = text;
                    string where = $"{count} rows, {size.Width:0} by {size.Height:0} at {text:P0}";
                    var list = new RecordList<Folder>("Certificates", folder => folder.Id, folder => folder.Name);
                    list.AddColumn("Certificate", folder => new RecordTitle("folder", folder.Name, "server.home, 192.168.1.20"));
                    list.AddText("Until", folder => folder.Files + " days left");
                    list.SetItems(Folders(count));
                    var search = new SearchField("Search");
                    var answer = new ResultHeader(Answer.NeedsYou, "My server at home ends in 12 days, on 6 January 2027.", "After that, browsers and phones refuse server.home.", new Command("Renew", () => { }));
                    var page = new ListPage(list) { Tools = new Stack(answer, new Ends(search, new Command("New certificate", () => { }).Button())), Foot = count + " certificates" };
                    var shell = new AppShell("Test") { Width = size.Width, Height = size.Height };
                    shell.AddPage("Certificates", () => page);
                    shell.AddPage("Vault", () => new ContentPage(new Stack(Words.Body("Vault"))));
                    using var window = Show(shell);
                    page.Notices.Tell(Outcome.Information, "Your vault has no backup and no recovery code yet. If this disk breaks, your keys are gone.", new Command("Look at it", () => { })).Lasts = null;
                    window.Render();
                    var outer = Parts<ScrollViewer>(page).First();
                    var inner = Parts<ScrollViewer>(Parts<ListBox>(list).First()).First();
                    // The usual window with the usual text stays as it was: only the list scrolls.
                    if (text == 1 && shell.ActualHeight > 900 && outer.ScrollableHeight > .5) faults.Add(where + ": the page scrolls although there is room");
                    ListBoxItem Row(int number) => Parts<ListBoxItem>(list).First(row => Parts<RecordTitle>(row).FirstOrDefault()?.Title == list.Items[number].Name);
                    Row(0).Focus();
                    for (int i = 0; i < 2; i++) window.Press(Key.Down);
                    window.Render();
                    string[] away = [.. Enumerable.Range(0, 3).Skip(IsLowScreen ? 2 : 0).Select(i => Hidden(Row(i))).Where(hidden => hidden.Length > 0)];
                    if (away.Length > 0) faults.Add($"{where}: of three rows {away.Length} are hidden, one {away[0]}");
                    if (!Row(2).IsKeyboardFocused) faults.Add(where + ": the keyboard does not reach the third row");
                    for (int i = 0; i < 9; i++) window.Press(Key.Down);
                    window.Render();
                    if (AwayFromKeyboard() is { Length: > 0 } hides) faults.Add($"{where}: the row with the keyboard {hides}");
                    // A bar beside another one is never over the rows, and a short list has none of its own.
                    if (outer.ScrollableHeight > 1)
                    {
                        if (!isLong && inner.ScrollableHeight > .5) faults.Add(where + ": a short list has a scroll bar of its own");
                        var bars = Parts<ScrollBar>(page).Where(bar => bar is { IsVisible: true, Orientation: Orientation.Vertical }).OrderBy(bar => Left(bar, page)).ToArray();
                        // Where the edge is narrow, the bar reaches a little into the free end of the rows, and the three dots stay free.
                        double free = Right(list, page) - (page.ActualWidth < 640 ? 8 : 0);
                        if (isLong && size.Width > 600 && (bars.Length != 2 || Left(bars[0], page) + 5 < free || Right(bars[0], page) > Left(bars[1], page) + 1)) faults.Add($"{where}: {bars.Length} bars, the one of the list from {Left(bars[0], page):0} beside rows to {Right(list, page):0}");
                    }
                    // The wheel shows the whole page first, and then more of the list.
                    if (outer.ScrollableHeight > 1)
                    {
                        outer.ScrollToTop();
                        inner.ScrollToTop();
                        window.Render();
                        Wheel(-120);
                        if (outer.VerticalOffset == 0 || inner.VerticalOffset > 0) faults.Add($"{where}: the wheel moves the list ({inner.VerticalOffset:0}) before the page ({outer.VerticalOffset:0})");
                        for (int i = 0; i < (IsLowScreen ? 60 : 30); i++) Wheel(-120);
                        if (isLong ? inner.VerticalOffset == 0 : outer.VerticalOffset < outer.ScrollableHeight - 1) faults.Add(where + ": the wheel does not reach the list");
                        // A result that is told now stands above, and it has to come into view.
                        var told = page.Notices.Tell(Outcome.Failure, "The server did not answer.", subject: "server");
                        window.Render();
                        if (Hidden(told) is { Length: > 0 } hidden) faults.Add($"{where}: a new message {hidden}");
                        search.Focus();
                        window.Render();
                        if (Hidden(search) is { Length: > 0 } gone) faults.Add($"{where}: the search with the keyboard {gone}");
                    }
                    if (isLong && text > 1 && size.Width > 1400) faults.AddRange(Widths(shell, width => ((FrameworkElement)shell.Content).Width = width, 480, 660, 20).Select(fault => where + ": " + fault));

                    void Wheel(int turn)
                    {
                        // Windows sends the second one only when nobody took the first.
                        var row = Parts<ListBoxItem>(list).First(item => item.IsVisible);
                        foreach (var when in (RoutedEvent[])[Mouse.PreviewMouseWheelEvent, Mouse.MouseWheelEvent])
                        {
                            var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, turn) { RoutedEvent = when };
                            row.RaiseEvent(wheel);
                            if (wheel.Handled) break;
                        }
                        window.Render();
                    }
                }
        }
        finally
        {
            Theme.TextSize = 0;
            Theme.Unfollow(app.Resources);
        }
        Equal("", string.Join(" | ", faults), "The rows of a list:");
    }

    /// <summary>The picture of a window has one quiet ground around it, whatever lies on the desktop, and an open menu that reaches over the edge is in it. The keyboard stays where it was.</summary>
    private static void PictureOnQuietGround()
    {
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jsy-ground.png");
        // Something loud lies behind, as the symbols of the desktop do.
        var behind = new Window { Background = Brushes.Red, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0, Width = 1200, Height = 900, ShowActivated = false, ShowInTaskbar = false };
        behind.Show();
        var menu = new MenuButton("Add", () => (IEnumerable<Control>)[MenuButton.Item("server", "A server with a long name", () => { }), MenuButton.Item("code", "GitHub or another Git", () => { })]);
        var shell = new AppShell("Test") { Width = 500, Height = 300, WindowStartupLocation = WindowStartupLocation.Manual, Left = 60, Top = 60 };
        shell.AddPage("Page", () => new ListPage(new Stack(Words.Body("Page"))) { Tools = new Ends(new TextBox(), menu) });
        try
        {
            using var window = Show(shell);
            shell.Activate();
            menu.Focus();
            window.Render();
            int windows = Application.Current.Windows.Count;
            Jsy.Desktop.Testing.Pictures.Save(shell, file);
            Check(menu.IsKeyboardFocused && shell.IsActive, "The ground took the keyboard.");
            int[] seen = Pixels(out int wide, out int high);
            int ground = seen[wide * (high - 3) + 3];
            foreach (var (x, y) in ((int, int)[])[(3, 3), (wide - 4, 3), (3, high / 2), (wide - 4, high - 4)])
                // The shadow of the window reaches a little way over the ground.
                Check(((int[])[0, 8, 16]).All(colour => Math.Abs((seen[wide * y + x] >> colour & 255) - (ground >> colour & 255)) < 32), $"The ground differs at {x}, {y}: {seen[wide * y + x]:x6} and {ground:x6}.");
            Check(!seen.Contains(0xFF0000), "What lies behind the window shows in its picture.");
            Equal(windows, Application.Current.Windows.Count, "The ground counts as a window of the application.");
        }
        finally
        {
            behind.Close();
            System.IO.File.Delete(file);
        }

        int[] Pixels(out int wide, out int high)
        {
            using var stream = System.IO.File.OpenRead(file);
            var picture = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad), PixelFormats.Bgr32, null, 0);
            (wide, high) = (picture.PixelWidth, picture.PixelHeight);
            int[] all = new int[wide * high];
            picture.CopyPixels(all, wide * 4, 0);
            return [.. all.Select(pixel => pixel & 0xFFFFFF)];
        }
    }

    /// <summary>The picture of a window with the title bar of Windows has that bar in it.</summary>
    private static void PictureOfAQuestion()
    {
        using var window = new Fixture(new TextBox());
        using var gone = new CancellationTokenSource();
        var answer = new Question("My server at home ends in 12 days", "Renewing takes a minute.", "Later", "Renew it").Ask(gone.Token);
        var question = Asked(window);
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jsy-question.png");
        try
        {
            Jsy.Desktop.Testing.Pictures.Save(question, file);
            using var picture = System.IO.File.OpenRead(file);
            int height = System.Windows.Media.Imaging.BitmapFrame.Create(picture, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).PixelHeight;
            Check(height >= question.ActualHeight + 70, $"The picture is {height} high and the window with its title bar {question.ActualHeight:0}. There is no room for the bar.");
        }
        finally
        {
            // Its cross does nothing in the first moment, so the question ends as it does when nobody needs the answer any more.
            gone.Cancel();
            window.Until(() => answer.IsCompleted && !question.IsVisible, "The question stays although nobody needs its answer.");
            System.IO.File.Delete(file);
        }
    }

    /// <summary>One wrong sign costs one group. The boxes keep the code until it was right or its page closes.</summary>
    private static void CodeStaysAfterAMistake()
    {
        const string right = "aaaabbbbcccc";
        var (shell, _) = TestShell();
        using var window = Show(shell);
        int opened = 0;
        var code = new PaperCodeField("_Recovery code", 3) { Signs = "abcd" };
        var form = new Form(code);
        var submit = form.Submit("Open", () =>
        {
            using var given = code.Take();
            if (given.ToText() == right) opened++;
            else code.Wrong();
        });
        var panel = new SidePanel { Title = "Open with the code", Body = form };
        panel.SetCommands(submit);
        shell.Open(panel);
        window.Render();
        TextBox[] boxes = [.. Parts<TextBox>(code)];
        (boxes[0].Text, boxes[1].Text, boxes[2].Text) = ("aaaa", "bbbd", "cccc");
        _ = submit.Run();
        window.Render();
        Check(opened == 0 && code.Error.Length > 0 && string.Concat(boxes.Select(box => box.Text)) == "aaaabbbdcccc", "After a wrong code its groups should stay.");
        boxes[1].Text = "bbbb";
        _ = submit.Run();
        window.Until(() => opened == 1, "The corrected code does not open.");
        Check(code.IsEmpty, "The right code should be wiped.");
        // Without a form the panel around it decides.
        var alone = new PaperCodeField("_Recovery code", 3) { Signs = "abcd" };
        var second = new SidePanel { Title = "Try the code", Body = new Stack(alone) };
        shell.Open(second);
        window.Render();
        Parts<TextBox>(alone).First().Text = "aaaa";
        shell.Page = shell.Pages[1];
        window.Render();
        shell.Page = shell.Pages[0];
        window.Render();
        Check(!alone.IsEmpty, "Another page should not cost the code.");
        shell.ClosePanel();
        window.Render();
        Check(alone.IsEmpty, "The code should be wiped with its panel.");
        // In a guide on a page the last step checks the first one again.
        var first = new PaperCodeField("_Recovery code", 3) { Signs = "abcd" };
        var guide = new Guide(new Command("Open", () => { }));
        guide.AddStep("Code", new Stack(first));
        guide.AddStep("Name", new Stack(new Field("Name", new TextBox())));
        ((ListPage)shell.Pages[0].Content!).Content = guide;
        window.Render();
        foreach (var box in Parts<TextBox>(first).ToArray()) box.Text = "aaaa";
        window.Invoke("Next");
        window.Until(() => guide.Step == 1, "Next did not lead on.");
        window.Render();
        Check(first.IsComplete, "Another step of the guide should not cost the code.");
        ((ListPage)shell.Pages[0].Content!).Content = new Stack();
        window.Render();
        Check(first.IsEmpty, "The code should be wiped with its guide.");
    }

    /// <summary>A menu with words at the right edge of the window, while the screen has more room.</summary>
    private static void MenuStaysInTheWindow()
    {
        var menu = new MenuButton("Add", () => (IEnumerable<Control>)[MenuButton.Item("server", "A server with a long name", () => { }), MenuButton.Item("code", "GitHub or another Git", () => { })]) { Content = "Add" };
        var first = new MenuButton("Open", () => (IEnumerable<Control>)[MenuButton.Item("server", "A server with a long name", () => { })]) { Content = "Open", HorizontalAlignment = HorizontalAlignment.Left };
        var shell = new AppShell("Test") { Width = 700, Height = 500, WindowStartupLocation = WindowStartupLocation.Manual, Left = Math.Clamp(SystemParameters.WorkArea.Width - 700, 0, 20), Top = 0 };
        shell.AddPage("Page", () => new ListPage(new Stack(Words.Body("Page"))) { Tools = new Ends(first, menu) });
        using var window = Show(shell);
        // The shadow of a menu needs 12 points, also at the edge of a screen that the window fills.
        double edge = shell.PointToScreen(new Point(shell.ActualWidth, 0)).X, last = (SystemParameters.WorkArea.Right - 12) * System.Windows.Media.VisualTreeHelper.GetDpi(shell).DpiScaleX;
        foreach (var (button, name) in ((MenuButton, string)[])[(menu, "at the right"), (first, "at the left")])
        {
            button.Open();
            window.Render();
            var frame = Frame(OpenMenu()!);
            double left = frame.PointToScreen(default).X, right = frame.PointToScreen(new Point(frame.ActualWidth, 0)).X, start = button.PointToScreen(default).X, end = button.PointToScreen(new Point(button.ActualWidth, 0)).X;
            Check(right <= edge + 1, $"The menu {name} ends at {right:0} and the window at {edge:0}.");
            Check(button == menu ? Math.Abs(right - Math.Min(end, last)) < 2 : Math.Abs(left - start) < 2, $"The menu {name} should meet its button: from {left:0} to {right:0}, the button from {start:0} to {end:0}.");
            button.Close();
            window.Render();
        }
    }

    /// <summary>A line to type has signs of the same width, so quotes and spaces can be told apart.</summary>
    private static void LineToType()
    {
        var steps = new Instructions().Add("Open Debian and type this line", copy: "printf '[boot]\\nsystemd=true' | sudo tee -a /etc/wsl.conf", what: "Command");
        using var window = new Fixture(new StackPanel { Children = { steps } }, 420);
        var line = Parts<TextBlock>(steps).First(text => text.Text.StartsWith("printf", StringComparison.Ordinal));
        Check(line.FontFamily.Source.Contains("Mono", StringComparison.Ordinal), $"The line stands in {line.FontFamily.Source}.");
    }

    /// <summary>An address and a path in a list, at every width: whole in the next line, or parted after one of their own signs.</summary>
    private static void AddressesInLines()
    {
        const string address = "deploy@build-01.example", among = "web-1 and GitHub in D:\\Code\\Client", name = "client-north-reporting-and-invoices";
        var list = new RecordList<Folder>("Servers", folder => folder.Id, folder => folder.Name);
        list.AddColumn("Where", _ => new RecordTitle("server", name, address));
        list.AddText("Opens", _ => among);
        list.SetItems(Folders(1));
        using var window = new Fixture(list, 1000);
        var faults = new List<string>();
        int parted = 0, whole = 0;
        for (double width = 260; width <= 900; width += 8)
        {
            list.Width = width;
            window.Render();
            var title = Parts<RecordTitle>(list).First();
            if (title.Detail != address || title.Title != name) faults.Add($"{width}: the words themselves changed");
            foreach (var text in Parts<TextBlock>(Parts<ListBoxItem>(list).First()).Where(text => text.IsVisible && text.Text.Length > 3))
            {
                string[] lines = text.Text.Split('\n');
                string together = AutomationProperties.GetName(text);
                if (lines.Length > 1) parted++;
                else whole++;
                if (together is not (address or among or name)) faults.Add($"{width}: a screen reader hears “{together}”");
                // Without a line of its own from WPF, what it shows is what was decided.
                if (text.ActualHeight > lines.Length * text.LineHeight + 1) faults.Add($"{width}: WPF parts “{text.Text.Replace("\n", " / ")}” once more");
                if (lines.Skip(1).Any(line => line.StartsWith('\\'))) faults.Add($"{width}: a line begins with a slash: {text.Text.Replace("\n", " / ")}");
                if (together == address && lines.SkipLast(1).Any(line => !"@.-".Contains(line[^1])) && text.ActualWidth > 90) faults.Add($"{width}: the address is parted inside a word: {text.Text.Replace("\n", " / ")}");
            }
        }
        Equal("", string.Join(" | ", faults.Take(8)), "The lines of a list:");
        Check(parted > 3 && whole > 3, $"The widths prove nothing: {parted} parted, {whole} whole.");
    }

    /// <summary>A whole page as the content of a panel stands where the title of the panel does, with its scroll bar in the free edge.</summary>
    private static void PageInAPanel()
    {
        foreach (bool wide in (bool[])[true, false])
        {
            var (shell, _) = TestShell();
            shell.Width = 1300;
            using var window = Show(shell);
            var list = new RecordList<Folder>("Uses", folder => folder.Id, folder => folder.Name);
            list.AddText("Name", folder => folder.Name);
            list.SetItems(Folders(60));
            var search = new SearchField("Search");
            var panel = new SidePanel { Title = "Who used your keys", IsWide = wide, FillsHeight = true, Body = new ListPage(list) { Tools = search, Foot = "60 times" } };
            panel.SetCommands(new Command("Close", () => { }));
            shell.Open(panel);
            window.Render();
            double edge = wide ? 24 : 21;
            Check(Near(Left(search, panel), edge) && Near(Left(list, panel), edge), $"The page in the panel begins at {Left(search, panel):0} and its list at {Left(list, panel):0}, not at {edge}.");
            var bar = Parts<ScrollBar>(list).First(part => part is { IsVisible: true, Orientation: Orientation.Vertical });
            Check(Left(bar, panel) >= Right(Parts<ListBoxItem>(list).First(), panel) - 1, "The scroll bar stands over the rows.");
            panel.FillsHeight = false;
            panel.Body = new Stack(new Field("Name", new TextBox()));
            window.Render();
            Check(Near(Left(Parts<TextBox>(panel).First(), panel), edge), "Other content should begin at the same edge.");
        }
    }

    /// <summary>A number and its unit stand in one line, and a row keeps its height while it works. "58 %" once took two lines, and the bar a third.</summary>
    private static void UnitsStayTogether()
    {
        Equal("58\u00a0%|4\u00a0GB|5\u00a0% full", string.Join('|', Lang.Percent(58), Lang.Size(4L << 30), Lang.Say("meter.full", 5)), "The unit can part from its number.");
        var row = new RowState { StopText = "Stop", Label = "In progress, " + Lang.Percent(58), Percent = 58, IsRunning = true };
        using var window = new Fixture(new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { row } });
        TextBlock words = Parts<TextBlock>(row).First();
        var seen = new HashSet<string>();
        foreach (string detail in (string[])["", "about 2 minutes left"])
            for (int width = 110; width <= 420; width += 10)
            {
                (row.Width, row.Detail) = (width, detail);
                window.Render();
                var lines = Parts<TextBlock>(row).Where(text => text.IsVisible && text.Text.Length > 0 && Parts<BusyButton>(row).All(button => !button.IsAncestorOf(text))).ToArray();
                Check(lines.All(line => line.ActualHeight <= 21), $"At {width} the words {string.Join(" / ", lines.Select(line => line.Text))} need more than a line each.");
                Check(row.ActualHeight <= (lines.Length > 1 ? 52 : 40), $"At {width} the row is {row.ActualHeight:0} high.");
                Check(words.Text.EndsWith("58\u00a0%", StringComparison.Ordinal), $"At {width} the row says {words.Text}.");
                seen.Add(words.Text);
            }
        Check(seen.Count == 2 && window.Find("In progress, 58 % · about 2 minutes left") is not null, "With room the row should say all of it, and a screen reader hears it always: " + string.Join(" / ", seen));
    }

    /// <summary>What did not run and does not come any more has another sign than what still waits. The hourglass let a person wait for nothing.</summary>
    private static void StepsThatNeverRan()
    {
        bool works = false;
        var hold = new TaskCompletionSource();
        var job = new Job("Go back to the backup", async (job, stop) =>
        {
            JobStep first = job.AddStep("Bring back the earlier state"), next = job.AddStep("Put it in place"), last = job.AddStep("Remove the old disk");
            await first.Run(async () => { await Task.Delay(1100, stop); if (!works) throw new InvalidOperationException("Linux doesn't start."); });
            await next.Run(() => hold.Task);
            await last.Run(() => Task.CompletedTask);
        }) { CanRetry = true };
        var view = new JobView(job);
        using var window = new Fixture(new StackPanel { Children = { view } }, 400);
        job.Start();
        window.Until(() => Parts<TextBlock>(view).Any(text => text.IsVisible && text.Text is "1 second so far" or "0 seconds so far"), "The time so far has no unit.");
        window.Until(() => job.State == JobState.Failed && ShowsEnd(view), "The job does not fail.");
        window.Render();
        ProgressStep[] steps = [.. Parts<ProgressStep>(view)];
        string Sign(ProgressStep step) => Parts<Symbol>(step).First() is { IsVisible: true } sign ? sign.Glyph : "";
        Equal("error|neverDone|neverDone", string.Join('|', steps.Select(Sign)), "The signs after a failure are wrong.");
        Check(steps[1..].All(step => step.State == StepState.NotRun && Parts<TextBlock>(step).Any(text => text.IsVisible && text.Text == "Not started")), "A step that never ran should say so.");
        Check(!window.Heard().Any(heard => heard.Contains("Not started", StringComparison.Ordinal)), "Only the failure is news, not every step that follows from it.");
        works = true;
        _ = job.Retry();
        // The view follows its job at most ten times in a second.
        string Signs() => string.Join('|', Parts<ProgressStep>(view).Select(Sign));
        window.Until(() => job.Steps[1].State == StepState.Running && Signs() == "check||pending", "In the second attempt the first step is done, the second one runs and the last one waits again.");
        hold.SetResult();
        window.Until(() => job.State == JobState.Done && Signs() == "check|check|check", "At the end every step is done.");
    }

    /// <summary>A tick in a guide says that the step is done. Work that failed had one, because its step was open.</summary>
    private static void TicksOnlyForDone()
    {
        bool goesWell = false;
        Guide guide = null!;
        guide = new Guide(new Command("Write another", () => { })) { StepsAbove = true, HasSummary = false };
        guide.AddStep("Card", new Stack(Words.Body("Choose the card.")));
        var write = guide.AddStep("Write", new EmptyPage("refresh", "The card is being written", "Leave it in.") { IsRunning = true });
        write.GoesOnByItself = true;
        guide.AddStep("Into the NanoPi", new Stack(Words.Body("Put it in.")));
        guide.AddStep("Done", new Stack(Words.Body("It works.")));
        var both = new StackPanel { Children = { guide } };
        using var window = new Fixture(both, 900);
        string Ticks() => string.Concat(((string[])["Card", "Write", "Into the NanoPi", "Done"]).Select(name =>
            Parts<Button>(guide).First(button => AutomationProperties.GetName(button) == name) is var step && Parts<Symbol>(step).Any(sign => sign.IsVisible) ? "+" : "-"));
        bool Opens(string name) => Parts<Button>(guide).First(button => AutomationProperties.GetName(button) == name).IsEnabled;
        write.Opened += () => window.Window.Dispatcher.BeginInvoke(() => { if (goesWell) _ = guide.GoOn(); }, DispatcherPriority.Background);
        Equal("----", Ticks(), "At the beginning:");
        window.Invoke("Next");
        window.Until(() => guide.Step == 1, "Next did not lead on.");
        window.Render();
        Equal("+---", Ticks(), "While it writes:");
        var alone = Parts<TextBlock>(guide).First(text => text.IsVisible && text.Text == "It goes on by itself.");
        var title = Parts<TextBlock>(guide).First(text => text.IsVisible && text.Text == "The card is being written");
        double Middle(FrameworkElement part) => (Left(part, guide) + Right(part, guide)) / 2;
        Check(Math.Abs(Middle(alone) - Middle(title)) < 2, $"The line below centred content stands at {Middle(alone):0} and not at {Middle(title):0}.");
        // The work fails, and the application leads back.
        guide.Step = 0;
        window.Render();
        Equal("----", Ticks(), "After the work failed:");
        Check(!Opens("Write"), "A press on the name of the step would write without the red button.");
        goesWell = true;
        window.Invoke("Next");
        window.Until(() => guide.Step == 2, "The work does not lead on.");
        window.Render();
        Equal("++--", Ticks(), "After it was written:");
        window.Invoke("Back");
        window.Render();
        Equal("----", Ticks(), "On the way back:");
        Check(Opens("Into the NanoPi"), "The card is written, so the way there is open.");
        window.Invoke("Into the NanoPi");
        window.Until(() => guide.Step == 2, "The name does not lead there.");
        window.Render();
        Equal("++--", Ticks(), "There again:");

        // From a summary the person corrects one step, and the others stay done.
        var form = new Guide(new Command("Create it", () => { }));
        foreach (string name in (string[])["Name", "Place", "Time"]) form.AddStep(name, new Stack(Words.Body(name + " of it.")));
        both.Children.Add(form);
        window.Render();
        string Done() => string.Concat(((string[])["Name", "Place", "Time"]).Select(name => Parts<Symbol>(Parts<Button>(form).First(button => AutomationProperties.GetName(button) == name)).Any(sign => sign.IsVisible) ? "+" : "-"));
        form.Step = 3;
        window.Render();
        Equal("+++", Done(), "At the summary:");
        Parts<Button>(form).First(button => AutomationProperties.GetName(button) == "Place").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.Until(() => form.Step == 1, "The name does not lead to its step.");
        window.Render();
        Equal("+-+", Done(), "While one step is corrected:");
    }

    private static void OwnWordsToCancel()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        var answer = shell.Ask(new ConfirmPanel("Stop writing?", "Stop writing", "The card can't be used then.") { CancelText = "Keep writing" });
        window.Render();
        Check(window.Find("Keep writing") is not null && window.Find("Cancel") is null, "The button that changes nothing should have the words of the application.");
        window.Invoke("Keep writing");
        window.Until(() => answer.IsCompleted, "The question did not end.");
        Check(!answer.Result && shell.Panel is null, "Its press should mean no.");
    }
}
