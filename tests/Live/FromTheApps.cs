using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Jsy.Desktop;
using Jsy.Desktop.Testing;

/// <summary>Faults that applications found while they used the library.</summary>
internal static partial class LiveChecks
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowExW(nint parent, nint after, string kind, string? title);
    [DllImport("user32.dll", EntryPoint = "IsWindowVisible")] private static extern bool IsSeen(nint window);

    private static void MenuSaysItsRow()
    {
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name);
        list.AddText("Name", folder => folder.Name);
        list.AddMenu(folder => "More for " + folder.Name, folder => folder.Files == 1 ? [] : (IEnumerable<Command?>)[new Command("Rename", () => { }), new Command("Remove", () => { }) { IsDanger = true }]);
        list.SetItems([new("a", "Photos", 5), new("b", "Letters", 1)]);
        using var window = new Fixture(list);
        var dots = Parts<MenuButton>(list).ToArray();
        dots[0].Open();
        window.Render();
        var menu = OpenMenu()!;
        Equal("Photos", AutomationProperties.GetName((UIElement)menu.Items[0]!), "The menu should begin with the name of its row.");
        Check(Parts<TextBlock>((UIElement)menu.Items[0]!).Any(text => text is { Text: "Photos", IsVisible: true }), "The name of the row cannot be seen.");
        Equal("Rename|Remove", string.Join('|', menu.Items.OfType<MenuItem>().Select(item => item.Header)), "The name became an action.");
        dots[0].Close();
        dots[1].Open();
        window.Render();
        Check(!dots[1].IsOpen, "A row without actions opened a menu with nothing but its name.");
    }

    /// <summary>The menu closes with the press, so without this nothing on the screen says that something began. An application waited 41 seconds that way.</summary>
    private static void MenuShowsItsWork()
    {
        var ends = new Dictionary<string, TaskCompletionSource>();
        Command Long(string name) => new("Read " + name, () => (ends[name] = new()).Task);
        Folder[] folders = [.. Enumerable.Range(0, 300).Select(i => new Folder("f" + i, $"Folder {i:00}", i))];
        var list = new RecordList<Folder>("Folders", folder => folder.Id, folder => folder.Name) { Height = 400 };
        list.AddText("Name", folder => folder.Name);
        list.AddText("Files", folder => folder.Files.ToString());
        list.AddMenu(folder => "More for " + folder.Name, folder => (IEnumerable<Command?>)[Long(folder.Name), Long(folder.Name + " again"), new Command("Fail", async () => { await Task.Yield(); throw new OperationCanceledException(); })]);
        list.SetItems(folders);
        var words = new MenuButton("Page", () => (IEnumerable<Command?>)[Long("page")]) { Content = "Page", HorizontalAlignment = HorizontalAlignment.Left };
        using var window = new Fixture(new Stack(words, list));
        MenuButton? Dots(string name) => Parts<MenuButton>(list).SingleOrDefault(button => AutomationProperties.GetName(button) == "More for " + name);
        static bool Turns(MenuButton? button) => button is not null && Parts<Control>(button).Any(part => part.IsVisible && part.GetType().Name == "Spinner");
        void Choose(MenuButton button, string item)
        {
            button.Open();
            window.Render();
            OpenMenu()!.Items.OfType<MenuItem>().Single(one => AutomationProperties.GetName(one) == item).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            button.Close();
            window.Render();
        }

        var first = Dots("Folder 00")!;
        var size = first.RenderSize;
        Check(!Turns(first), "The ring turns before anything began.");
        Choose(first, "Read Folder 00");
        Check(Turns(first) && !Turns(Dots("Folder 01")), "The menu closed and nothing says that its command works, or another row says it.");
        Equal(size, first.RenderSize, "The ring moved the row.");
        Equal("Busy", AutomationProperties.GetItemStatus(first), "A screen reader doesn't learn that it works.");
        // The list draws its rows again with every look.
        list.SetItems(folders = [.. folders.Select(folder => folder with { Files = folder.Files + 1 })]);
        window.Render();
        Check(Turns(Dots("Folder 00")), "The ring is gone after the row changed.");
        var scroll = Parts<ScrollViewer>(list).First(part => part.ScrollableHeight > 0);
        // WPF keeps the row that has the keyboard, and any other one until there are more than two pages of them out of view. So this goes down page by page until the row is taken away.
        words.Focus();
        window.Until(() =>
        {
            scroll.PageDown();
            window.Render();
            return Dots("Folder 00") is null;
        }, "The list kept the first row after many pages, so nothing shows what a row that is made again says.");
        scroll.ScrollToTop();
        window.Until(() => Dots("Folder 00") is not null, "The first row did not come back.");
        Check(Turns(Dots("Folder 00")), "The ring is gone after the row scrolled away and came back.");
        // Two at once: the ring stays until both have ended.
        Choose(Dots("Folder 00")!, "Read Folder 00 again");
        ends["Folder 00"].SetResult();
        window.Render();
        Check(Turns(Dots("Folder 00")), "The first one ended, the second still works, and the ring is gone.");
        ends["Folder 00 again"].SetException(new OperationCanceledException());
        window.Until(() => !Turns(Dots("Folder 00")), "The ring goes on turning when nothing works any more.");
        Equal("", AutomationProperties.GetItemStatus(Dots("Folder 00")!), "A screen reader still hears that it works.");
        // This row was made while the ring turned, so its points are laid out for the first time now.
        window.Render();
        Check(Parts<Symbol>(Dots("Folder 00")!).SingleOrDefault() is { IsVisible: true }, "The three points did not come back.");
        Choose(Dots("Folder 02")!, "Fail");
        window.Until(() => !Turns(Dots("Folder 02")), "The ring stays after the work was left.");

        Choose(words, "Read page");
        Check(Turns(words) && Parts<TextBlock>(words).Any(text => text is { Text: "Page", IsVisible: true }), "A menu button with words shows the ring beside them.");
        words.Open();
        window.Render();
        Check(words.IsOpen, "While something works the menu cannot be opened.");
        words.Close();
        ends["page"].SetResult();
        window.Until(() => !Turns(words), "The ring beside the words stays.");
    }

    private static void ErrorAfterThePanel()
    {
        var (shell, _) = TestShell();
        using var window = Show(shell);
        SidePanel Failing(string title, bool closes)
        {
            var panel = new SidePanel { Title = title, Body = Words.Body("Something") };
            panel.SetCommands(new Command("Save " + title, async () =>
            {
                if (closes) shell.ClosePanel();
                await Task.Yield();
                throw new InvalidOperationException($"No room for {title}.");
            }));
            return panel;
        }
        bool Says(DependencyObject place, string words) => Parts<TextBlock>(place).Any(text => text.IsVisible && text.Text.Contains(words));
        var closed = Failing("one", closes: true);
        shell.Open(closed);
        window.Invoke("Save one");
        window.Until(() => Says(shell, "No room for one."), "Nobody could see the error of a panel that is closed.");
        var open = Failing("two", closes: false);
        shell.Open(open);
        window.Invoke("Save two");
        window.Until(() => Says(open, "No room for two."), "The error of an open panel belongs into it.");
        // An application throws codes and has the words for them in one place, for its jobs and for its commands.
        Job.Explain = error => error.Message.StartsWith("No room", StringComparison.Ordinal) ? "The drive is full." : null;
        try
        {
            var third = Failing("three", closes: false);
            shell.Open(third);
            window.Invoke("Save three");
            window.Until(() => Says(third, "The drive is full."), "The error of a command has other words than that of a job.");
            Check(!Says(third, "No room for three."), "The code of the application stands in the message.");
        }
        finally { Job.Explain = null; }
    }

    /// <summary>A record is written before its job has ended, so the list draws the row for the last time while the job still runs. One stood there with "In progress, 37 %" beside a damaged backup.</summary>
    private static void RowsAfterTheJob()
    {
        TaskCompletionSource read = new();
        var job = new Job("Check the backup", async (job, stop) => await job.AddStep("Read it").Run(async () =>
        {
            job.Report(37, 100, "bytes");
            await read.Task.WaitAsync(stop);
            throw new IOException("It is damaged.");
        }));
        var row = new RowState { Label = "Not checked yet", State = State.Inactive, Detail = "Made by another program" };
        var (shell, _) = TestShell();
        using var window = Show(shell);
        shell.Open(new SidePanel { Title = "A backup", Body = new Stack(row) });
        row.Follow(job);
        shell.Jobs.Start(job);
        window.Until(() => row.IsRunning && row.Label.Contains("37", StringComparison.Ordinal), "The row does not show how far the work is.");
        // The list draws the record again: the application says what is true, and follows the same job.
        (row.Label, row.State, row.Detail) = ("Damaged", State.Error, "Seen today");
        row.Follow(job);
        Check(row.IsRunning && row.Label.Contains("37", StringComparison.Ordinal), "While it runs, the row shows the work.");
        read.SetResult();
        window.Until(() => !job.IsActive && !row.IsRunning, "The work does not end.");
        Equal("Damaged · Seen today", $"{row.Label} · {row.Detail}", "After the work the row should say what the application said last.");
        // What the application says after the end stays.
        row.Label = "Repaired";
        row.Follow(null);
        Equal("Repaired", row.Label, "The newer words of the application were replaced.");
    }

    /// <summary>A panel that opens with a choice made beforehand gives the keyboard to that one, and not to the one above it.</summary>
    private static void ChosenFirst()
    {
        RadioButton small = Choice.Card("size", "file", "Small", "Only what is needed"), usual = Choice.Card("size", "folder", "Usual", "What most people take");
        usual.IsChecked = true;
        var (shell, _) = TestShell();
        using var window = Show(shell);
        shell.Open(new SidePanel { Title = "Set it up", Body = new Stack(Choice.Cards("How much", small, usual)) });
        window.Until(() => usual.IsKeyboardFocused, "The keyboard should come to the chosen one, not to " + Keyboard.FocusedElement + ".");
    }

    /// <summary>At some sizes of the text the last name of a path was cut although the line was empty beside it: "proje…" for "projects".</summary>
    private static void PathSaidWhole()
    {
        var picker = new ContentPicker("projects", "", (_, _) => Task.FromResult<IReadOnlyList<ContentEntry>>([new("shop", "shop", true, 1, null, 1)]));
        using var window = new Fixture(picker, 900, 500);
        for (double scale = 1; scale < 2.01; scale += .05)
        {
            picker.LayoutTransform = new ScaleTransform(scale, scale);
            window.Render();
            var name = Parts<TextBlock>(picker).First(text => text.Text == "projects" && text.IsVisible);
            var whole = new TextBlock { Text = name.Text, FontFamily = name.FontFamily, FontSize = name.FontSize, FontWeight = name.FontWeight };
            whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Check(name.ActualWidth > whole.DesiredSize.Width + 20, $"With {scale:0.00} times the size the name has only its own width, so a rounding cuts it.");
        }
    }

    /// <summary>A line near the lower edge unfolded where nobody saw it, so it looked as if nothing had happened.</summary>
    private static void UnfoldedInView()
    {
        var inside = new Border { Height = 90 };
        var line = new LineDisclosure("edit", "Another name", "Only for the list", inside);
        var above = new Border { Height = 330 };
        var view = new ScrollViewer { Content = new Stack(above, line, new Border { Height = 600 }) };
        using var window = new Fixture(view, 500, 400);
        // The line itself is in sight, whatever the frame of the window takes. Only what it unfolds is not.
        above.Height = view.ActualHeight - line.ActualHeight - 4;
        window.Render();
        double Lowest() => inside.TranslatePoint(new Point(0, inside.ActualHeight), view).Y;
        line.IsExpanded = true;
        window.Render();
        Check(view.VerticalOffset == 0, "Unfolding from code should leave the page where it is.");
        line.IsExpanded = false;
        window.Render();
        window.Click(Parts<LineButton>(line).First());
        window.Render();
        Check(line.IsExpanded && Lowest() <= view.ActualHeight && view.VerticalOffset > 0, $"What unfolded ends at {Lowest():0} of {view.ActualHeight:0}.");
    }

    /// <summary>
    /// The button of a panel stands below what scrolls. A press on it seemed to do nothing, because the reason stood at the end of the form, below the visible part of a low window.
    /// Everything that can go wrong after a press is tried, and the message names each one that nobody sees.
    /// </summary>
    private static void RefusedInView()
    {
        var faults = new List<string>();
        void Seen(string what, SidePanel panel, Func<FrameworkElement?> find)
        {
            var part = find();
            if (part is not { IsVisible: true }) { faults.Add($"{what} is not there"); return; }
            var view = Parts<ScrollViewer>(panel).First(view => view.IsAncestorOf(part));
            double top = part.TranslatePoint(new Point(), view).Y, end = top + part.ActualHeight;
            if (top < -1 || end > view.ViewportHeight + 1) faults.Add($"{what} stands from {top:0} to {end:0} of {view.ViewportHeight:0}");
        }
        FrameworkElement? Saying(DependencyObject inside, string words) => Parts<TextBlock>(inside).FirstOrDefault(text => text.IsVisible && text.Text == words);

        var (shell, _) = TestShell();
        shell.Height = 420;
        using var window = Show(shell);

        TextBox first = new(), last = new();
        Field high = new("First", first), low = new("Last", last);
        var form = new Form(high, new Border { Height = 700 }, low);
        var panel = new SidePanel { Title = "A long form", Body = form };
        string wrongWith = "all";
        panel.SetCommands(form.Submit("Do it", () =>
        {
            if (wrongWith == "all") form.Error = "Nothing works here";
            else high.Error = "This one is wrong";
        }));
        shell.Open(panel);
        window.Render();
        window.Steps.Press("Do it");
        window.Render();
        Seen("The reason of the form", panel, () => Saying(form, "Nothing works here"));
        // The same reason once more, after the person went up again.
        Parts<ScrollViewer>(panel).First(view => view.IsAncestorOf(form)).ScrollToTop();
        window.Render();
        window.Steps.Press("Do it");
        window.Render();
        Seen("The reason of the form at the second press", panel, () => Saying(form, "Nothing works here"));
        wrongWith = "first";
        window.Steps.Press("Do it");
        window.Render();
        Seen("The reason of the first field", panel, () => Saying(form, "This one is wrong"));

        // A job whose steps fill the room, with the keyboard on the panel, as after a press on its button.
        var job = new Job("Copy", async (job, stop) =>
        {
            for (int i = 0; i < 12; i++) job.AddStep("Step " + i);
            await Task.Delay(50, stop);
            throw new InvalidDataException("The drive went away");
        });
        var works = new SidePanel { Title = "A long job", Body = new Stack(new JobView(job)) };
        shell.Open(works);
        shell.Jobs.Start(job);
        window.Until(() => job.State == JobState.Failed && ShowsEnd(works), "The job did not end.");
        window.Render();
        Seen("The reason of the job", works, () => Parts<Notice>(works).FirstOrDefault(notice => notice.IsVisible));
        // The buttons of a panel come after the result and take room from it.
        Command next = new("Another way", () => { });
        works.SetCommands(next);
        window.Render();
        Seen("The reason of the job above new buttons", works, () => Parts<Notice>(works).FirstOrDefault(notice => notice.IsVisible));
        // A person who went up to read the steps stays there.
        var steps = Parts<ScrollViewer>(works).First(view => view.IsAncestorOf(Parts<JobView>(works).First()));
        works.SetCommands();
        window.Render();
        steps.ScrollToTop();
        window.Render();
        works.SetCommands(next);
        window.Render();
        if (steps.VerticalOffset != 0) faults.Add($"The steps moved by {steps.VerticalOffset:0} although the person had scrolled to them");
        Equal("", string.Join(" | ", faults), "The person does not see what went wrong:");
    }

    private static void AmountInGroups()
    {
        string before = Lang.Current;
        try
        {
            foreach (var (language, amount) in new[] { ("en", "From 101 to 65,536 GB."), ("ro", "De la 101 la 65.536 GB.") })
            {
                Lang.Use(language);
                Equal(amount, new NumberField("_Size", 101, 65536, "GB").Help, "An amount is said without groups.");
                Check(new NumberField("_Port", 1, 65535).Help.Contains("65535", StringComparison.Ordinal), "A port is a name and has no groups.");
            }
        }
        finally { Lang.Use(before); }
    }

    /// <summary>What a screen reader hears when a finger or the pointer is on something.</summary>
    private static void PageUnderTheFinger()
    {
        foreach (int pages in (int[])[1, 2])
        {
            var button = new Button { Content = "Press me", HorizontalAlignment = HorizontalAlignment.Left };
            var shell = new AppShell("Test") { Width = 900, Height = 600 };
            for (int i = 0; i < pages; i++) shell.AddPage("Page " + i, () => i == 0 || button.Parent is null ? new ContentPage(new Stack(Words.Body("Words"), button)) : new Stack());
            using var window = Show(shell);
            window.Render();
            var found = UIElementAutomationPeer.CreatePeerForElement(shell).GetPeerFromPoint(button.PointToScreen(new Point(20, 10)));
            Equal("Press me", found?.GetName(), $"With {pages} pages the button is not found under the finger.");
        }
    }

    private static void QuietInContrast()
    {
        var words = new Command("Leave it", () => { }).Button(Jsy.Desktop.Look.Quiet);
        var symbol = new Command("Close", () => { }, "close").SymbolButton();
        using var window = new Fixture(new StackPanel { Children = { words, symbol } });
        try
        {
            Theme.Apply(Application.Current.Resources, Appearance.Light);
            window.Render();
            Check(((SolidColorBrush)words.BorderBrush).Color.A == 0, "A quiet button should have no frame in light.");
            Theme.Apply(Application.Current.Resources, Appearance.Contrast);
            window.Render();
            Check(((SolidColorBrush)words.BorderBrush).Color.A == 255 && words.BorderThickness.Left > 0, "In contrast a button of words looks like text.");
            Check(symbol.BorderThickness.Left == 0, "A symbol needs no frame.");
        }
        finally { Theme.Apply(Application.Current.Resources, Appearance.Light); }
    }

    private const string AsksFirst = "--asks-first";

    private static void SignOfASlowStart()
    {
        bool Shows()
        {
            for (nint window = 0; (window = FindWindowExW(0, window, "JsyStartSign", null)) != 0;) if (IsSeen(window)) return true;
            return false;
        }
        // An application can ask something before its first window. The person thinks about it, and the sign would stand in front of the question.
        InAFolder((folder, begin) =>
        {
            var asks = begin([AsksFirst]);
            Wait(() => WindowsOf(asks).Length > 0, "The question of the application does not show.");
            for (int i = 0; i < 40; i++, Thread.Sleep(100)) Check(!Shows(), "The sign of the start shows together with a question.");
            PostMessage(WindowsOf(asks)[0], 0x10, 0, 0);
            Wait(() => Logged(folder, "The window shows after "), "After the question the window should show, and the log should say how long that took.");
        });
        var sign = typeof(AppStart).Assembly.GetType("Jsy.Desktop.StartSign")!;
        sign.GetMethod("Begin")!.Invoke(null, ["Folder Guard"]);
        Thread.Sleep(1000);
        Check(!Shows(), "A usual start should show no sign.");
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        nint main = process.MainWindowHandle;
        for (int i = 0; i < 40 && !Shows(); i++) Thread.Sleep(100);
        Check(Shows(), "A slow start shows nothing.");
        process.Refresh();
        Equal(main, process.MainWindowHandle, "Windows takes the sign for the main window.");
        sign.GetMethod("End")!.Invoke(null, null);
        for (int i = 0; i < 20 && Shows(); i++) Thread.Sleep(100);
        Check(!Shows(), "The sign stays when the window is there.");
    }

    private static void WordsInXaml()
    {
        const string page = """<TextBlock xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:jsy="clr-namespace:Jsy.Desktop;assembly=JSY.Desktop.Wpf" Text="{jsy:Say 'panel.close'}"/>""";
        string before = Lang.Current;
        try
        {
            Lang.Use("en");
            Equal("Close", ((TextBlock)XamlReader.Parse(page)).Text, "The words in XAML are wrong.");
            Lang.Use("ro");
            Equal("Închide", ((TextBlock)XamlReader.Parse(page)).Text, "XAML does not speak the language in use.");
        }
        finally { Lang.Use(before); }
    }
}
